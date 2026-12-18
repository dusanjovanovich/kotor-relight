/* Relight's loader. It is built as binkw32.dll, the video library the game loads at start.
 *
 *   game starts -> Windows loads this DLL -> every Bink call is forwarded (proxy.def) to the
 *   game's own library, kept as relight_bink.dll
 *
 *   DllEntry      reads relight\relight.cfg and the previous log (two small files): the CRASH
 *                 GUARD decides whether this start does anything. Then, if this start is to
 *                 change anything, it sets the START GATE; starts one thread and returns.
 *
 *   the thread    0. the last start died and this one is skipped for it? keep its log as
 *                    relight\relight.died.log, then begin the new log
 *                 1. crash guard said no?                                         yes -> stop
 *                 2. is this the Steam game we know?                              no  -> stop
 *                    "applying t=<ms>" goes to the log: from here on a crash is a strike
 *                 3. graphics fix: fingerprint the file, load it only if it is the pinned one,
 *                    and put in the workaround for Intel's OpenGL driver (k1dc.c)
 *                 4. wait until Steam has unwrapped the game's code (or the gate is reached)
 *                 5. apply each group of patches, all of its sites or none
 *                 6. every five seconds "alive t=<ms>", and after half a minute "healthy": the
 *                    loader's own thread is still running (not a sign that the game's window answers)
 *
 * THE START GATE. Widescreen must be in place before the game reads its settings, and the game
 * reads them almost as soon as its code is unwrapped. Every patch must also wait until Steam has
 * finished unwrapping: Steam's last pass writes over pages that already look right (M5f). So DllEntry points a few of the game's
 * kernel32 import slots at small wrappers here. The first time the game's own code calls one,
 * the wrapper puts the slots back and holds that thread (the only one the game has then) until
 * this DLL's thread has finished step 5. Nothing is paused from outside; the game simply waits
 * inside an ordinary function call, for a few milliseconds. If the gate is never reached, the
 * thread carries on as before and widescreen is reported as "too late", not applied.
 *
 * Whatever goes wrong, the game keeps running as if Relight were not there, and the reason is
 * written to relight\relight.log, which `relight status` and `relight verify` read.
 *
 * Rules this file keeps (each answers a fault found in the loaders it replaces):
 *   - under the loader lock: no waiting, no library loading; two small file reads and a few
 *     pointer writes only;
 *   - one writer: only the thread reads files, logs, checks and patches;
 *   - never a partly applied group of patches;
 *   - every outcome is logged to a file, not to a debugger;
 *   - files are opened by full path built from this DLL's own location, never by search;
 *   - the working directory is never changed (the graphics fix writes its files relative to it);
 *   - exactly one file can be loaded, and only if its SHA-256 equals the one compiled in;
 *   - a size is written into the game only if it is on the list in cfg.c. */
#include "loader.h"
#ifdef RELIGHT_TEST_PIN
#include "test_pin.h"   /* tests only: the fingerprint of the stand-in built by eng/native.ps1 */
#else
#include "k1dc_pin.h"
#endif

HANDLE self_module;
HANDLE log_file = INVALID_HANDLE_VALUE;
WCHAR game_dir[PATH_MAX_CHARS];
u32 game_dir_len;
WCHAR path_buffer[PATH_MAX_CHARS + 80];
u8 read_buffer[65536];
static char cfg_buffer[RL_CFG_MAX];
struct rl_cfg config;
int config_found;
DWORD config_error;
u32 code_start, code_end;
u32 scan_start, scan_end;
volatile u32 gate_state;
volatile u32 gate_reached_at;
int guard_skip;
u32 guard_strikes;
int guard_ui_off;
static u32 guard_unreadable;    /* the previous log exists but could not be read: Windows' error (top bit: while reading) */
static int guard_died;          /* the previous log is of a start that died with Relight's changes in (rl_guard_died) */
static int died_kept = -1;      /* the copy of that log: -1 not tried, else RL_COPY_* (rl.h) */
static u32 died_bytes;          /* ... how many bytes of it are in relight\relight.died.log */
static DWORD died_error;        /* ... and Windows' reason when it stopped short */
static u32 loaded_at;      /* GetTickCount when Windows loaded this DLL: the log's times count from here */

u32 since_loaded(void)
{
    return GetTickCount() - loaded_at;
}

/* ------------------------------------------------------------------ step 1: the game */

u32 read32(const u8 *p)
{
    return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24);
}

/* The Steam build, as loaded: at 0x00400000, five sections, one of them Steam's ".bind", and an
 * image size of 0x4C3000. The installer has already checked the file's SHA-256; this is the
 * loader's own, cheaper check that it has not been put next to some other program. The first
 * page is asked about before it is read (H-N16), and rl_game_headers (imports.c) reads nothing
 * outside it and gives a code section only when it lies inside the image (M6/FR INT-001). */
const char *check_game(void)
{
    const u8 *base = (const u8 *)GetModuleHandleW(0);
    const char *problem;
    u32 rva = 0, size = 0;

    if ((u32)base != GAME_BASE) {
        return "not at 0x00400000";
    }
    if (!readable(GAME_BASE, 4096)) {
        return "headers not readable";
    }
    problem = rl_game_headers(base, 4096, GAME_SIZE_OF_IMAGE, &rva, &size);
    if (problem != 0) {
        return problem;
    }
    code_start = GAME_BASE + rva;
    code_end = code_start + size;
#ifdef RELIGHT_TEST_PIN
    /* The stand-in game keeps its pretend game code in a section of its own, not in the first. */
    scan_start = GAME_BASE + 0x1000;
    scan_end = GAME_BASE + GAME_SIZE_OF_IMAGE;
#else
    scan_start = code_start;
    scan_end = code_end;
#endif
    return 0;
}

/* ------------------------------------------------------------------ step 2: the config */

/* CONFIG_READ when the file was read; CONFIG_MISSING when it is not there; CONFIG_UNREADABLE when
 * it is there but could not be opened or read (config_error says why). Either of the last two
 * means: everything off. The file may be open in an editor or in the tool at this moment, so
 * others may read and write it while it is read here (finding H-N6). */
static int read_config(void)
{
    const WCHAR *path = path_to(L"relight\\relight.cfg");
    HANDLE file;
    DWORD got = 0;
    rl_cfg_parse(cfg_buffer, 0, &config);      /* all off, whatever happens below */
    if (path == 0) {
        return CONFIG_MISSING;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        config_error = GetLastError();
        return config_error == ERROR_FILE_NOT_FOUND || config_error == ERROR_PATH_NOT_FOUND ? CONFIG_MISSING : CONFIG_UNREADABLE;
    }
    if (!ReadFile(file, cfg_buffer, sizeof cfg_buffer, &got, 0)) {
        config_error = GetLastError();
        CloseHandle(file);
        return CONFIG_UNREADABLE;
    }
    CloseHandle(file);
    rl_cfg_parse(cfg_buffer, got, &config);
    return CONFIG_READ;
}

/* ------------------------------------------------------------------ step 3: the graphics fix */

static void load_graphics_fix(void)
{
    const WCHAR *path = path_to(L"relight\\k1-modern-driver-compatibility.asi");
    struct rl_sha256 sha;
    u8 digest[32];
    HANDLE file, module;
    DWORD got;
    u32 total = 0;

    if (path == 0) {
        log_text("k1dc refused: path too long\r\n");
        return;
    }
    /* Opened without write sharing and kept open until after the load: no other program can
     * open this file for writing, delete it or put another in its place meanwhile. That holds
     * for the file, not for the path: LoadLibraryW looks the path up again, so someone who can
     * already write to the game's folder (and could replace this loader itself) could still
     * swap the folder in between. No boundary is crossed there, and nothing here can close it
     * (C review F-3). */
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        log_text("k1dc refused: file missing or unreadable (error ");
        log_number(GetLastError());
        log_text(")\r\n");
        return;
    }
    rl_sha256_init(&sha);
    for (;;) {
        if (!ReadFile(file, read_buffer, sizeof read_buffer, &got, 0)) {
            CloseHandle(file);
            log_text("k1dc refused: read error\r\n");
            return;
        }
        if (got == 0) {
            break;
        }
        /* The real file is well under a megabyte. A huge one is not it, would hold the game's
         * start for as long as it takes to read, and past 4 GiB the fingerprint's own byte count
         * would wrap (formal C review, M6). */
        total += got;
        if (total > K1DC_MAX_BYTES) {
            CloseHandle(file);
            log_text("k1dc refused: file too large\r\n");
            return;
        }
        rl_sha256_update(&sha, read_buffer, got);
    }
    rl_sha256_final(&sha, digest);
    if (!rl_equal(digest, rl_k1dc_sha256, 32)) {
        CloseHandle(file);
        log_text("k1dc refused: fingerprint mismatch, file is ");
        log_bytes(digest, 32);
        log_text("\r\n");
        return;
    }
    module = LoadLibraryW(path);
    if (module == 0) {
        log_text("k1dc refused: Windows could not load it (error ");
        log_number(GetLastError());
        log_text(")\r\n");
    } else {
        log_text("k1dc loaded\r\n");
        /* When the fix's own start-up (its DllMain, inside LoadLibraryW) was over; a line of its
         * own, since "k1dc loaded" is read as a whole line (guard.c, the tool). */
        log_text("k1dc t=");
        log_number(since_loaded());
        log_text("\r\n");
        /* Before the fix looks up any GL function (it does that seconds later, when the game sets
         * up its renderer): the workaround for Intel's driver (k1dc.c, docs/adr/0017). */
        wrap_graphics_fix(module);
    }
    CloseHandle(file);
}

/* One read of the previous log, for rl_guard_read (guard.c). */
static int read_log_piece(void *file, u8 *buffer, u32 room, u32 *got)
{
    DWORD done = 0;
    if (!ReadFile((HANDLE)file, buffer, room, &done, 0)) {
        return 0;
    }
    *got = done;
    return 1;
}

/* Reads what the previous start left in the log, before this start replaces it. */
static int crash_guard(const WCHAR *log_path, u32 *strikes)
{
    HANDLE file = CreateFileW(log_path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    struct rl_guard_seen seen;
    *strikes = 0;
    guard_ui_off = 0;
    guard_unreadable = 0;
    guard_died = 0;     /* a log that cannot be read says nothing: not "died" either, so nothing is copied */
    if (file == INVALID_HANDLE_VALUE) {
        DWORD error = GetLastError();
        if (error == 2 || error == 3) {
            return 0;       /* no log (file or folder not found): the first start, or after 'relight install' */
        }
        /* There is a log and it cannot be opened: what the last start left is unknown. Not knowing
         * is not "all was well": this one start applies nothing (formal C review, M6). What that
         * log carried (a count, ui=off) is lost with it all the same: the new log starts afresh. */
        guard_unreadable = error;
        return 1;
    }
    /* The whole log, in pieces as they come: it can be long, and the lines that matter ("healthy",
     * "exit") are near its end. The loop is rl_guard_read's (guard.c), the one the unit tests and
     * the fuzzer run (M6/IMP-04). */
    if (!rl_guard_read(&seen, read_log_piece, file, read_buffer, sizeof read_buffer)) {
        guard_unreadable = GetLastError() | 0x80000000u;   /* never 0: a failed read counts as unreadable too */
        CloseHandle(file);
        return 1;
    }
    CloseHandle(file);
    guard_died = rl_guard_died(&seen);
    return rl_guard_decide(&seen, strikes, &guard_ui_off);
}

/* ------------------------------------------------------------------ the log of a start that died */

/* Where the copy goes. The file is created only when the first bytes are in hand (rl_copy_log), so
 * a previous log that gives nothing leaves an earlier copy as it was. */
struct died_copy {
    HANDLE file;
    const WCHAR *path;
};

static int put_died_piece(void *to, const u8 *bytes, u32 len)
{
    struct died_copy *copy = (struct died_copy *)to;
    DWORD done = 0;
    if (copy->file == INVALID_HANDLE_VALUE) {
        copy->file = CreateFileW(copy->path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
        if (copy->file == INVALID_HANDLE_VALUE) {
            died_error = GetLastError();
            return 0;
        }
    }
    if (!WriteFile(copy->file, bytes, len, &done, 0)) {
        died_error = GetLastError();
        return 0;
    }
    if (done != len) {
        died_error = 0;     /* written short without an error: Windows' last error would be an old one */
        return 0;
    }
    return 1;
}

/* The start before this one died with Relight's changes in, and this one applies nothing because of
 * it: its log would be replaced by this start's, and with it the evidence of what went wrong. So
 * it is copied first, as it is, to relight\relight.died.log (its first RL_DIED_LOG_MAX bytes: a
 * longer log is not one this loader wrote, its writer has a budget of 512 KB). On the loader's
 * thread, never in DllEntry (the loader lock); the game is not held meanwhile, as the gate is not
 * set on a start the crash guard skips. Whatever goes wrong here, the start goes on and the new log
 * is written: the result is only said in it (loader_thread). */
static void keep_died_log(void)
{
    const WCHAR *path = path_to(L"relight\\relight.log");
    struct died_copy copy;
    HANDLE file;
    died_bytes = 0;
    died_error = 0;
    if (path == 0) {
        return;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        died_error = GetLastError();
        died_kept = RL_COPY_READ_FAILED;
        return;
    }
    copy.file = INVALID_HANDLE_VALUE;
    copy.path = path_to(L"relight\\relight.died.log");     /* path_buffer again: the log is open already */
    if (copy.path == 0) {
        CloseHandle(file);
        return;
    }
    died_kept = rl_copy_log(read_log_piece, file, put_died_piece, &copy, read_buffer, sizeof read_buffer, RL_DIED_LOG_MAX, &died_bytes);
    if (died_kept == RL_COPY_READ_FAILED) {
        died_error = GetLastError();
    }
    if (copy.file != INVALID_HANDLE_VALUE) {
        CloseHandle(copy.file);
    }
    CloseHandle(file);
}

/* ------------------------------------------------------------------ the thread */

static DWORD WINAPI loader_thread(void *unused)
{
    const char *problem;
    const WCHAR *log_path;
    u32 strikes = 0, waited = 0, stock_at = 0, began;
    int skip, early = 0, wide_wanted, applied = 0, wide_in = 0;
    (void)unused;

    log_path = path_to(L"relight\\relight.log");
    if (log_path == 0) {
        release_gate();
        return 0;
    }
    skip = guard_skip;
    strikes = guard_strikes;
    if (rl_guard_keep_died(guard_died, skip)) {
        keep_died_log();
        log_path = path_to(L"relight\\relight.log");   /* path_buffer held the copy's paths meanwhile */
    }
    /* Kept open, and readable by others, for as long as the game runs. */
    log_file = CreateFileW(log_path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    if (log_file == INVALID_HANDLE_VALUE) {
        /* No log (a folder that may not be written, an antivirus, a second copy of the game
         * holding it): then nobody could tell afterwards what was done, and the crash guard
         * would be blind on the next start. So nothing is done: the game runs as it is. */
        release_gate();
        return 0;
    }
    log_text("relight-loader " RELIGHT_LOADER_VERSION " strikes=");
    log_number(strikes);
    log_text(guard_ui_off ? " ui=off\r\n" : " ui=on\r\n");

    if (log_broken()) {
        /* The first line did not reach the file: as with no log at all, nothing is done. */
        release_gate();
        return 0;
    }
    if (died_kept == RL_COPY_WHOLE && died_bytes == 0) {
        /* The last log was emptied after DllEntry read it: no copy was made, an earlier one stays. */
        log_text("died log not kept: the last log is empty now\r\n");
    } else if (died_kept >= 0) {
        /* What became of the copy of the last start's log (keep_died_log). */
        log_text(died_kept == RL_COPY_WHOLE || died_kept == RL_COPY_CUT ? "died log kept: " : "died log not kept whole: ");
        log_number(died_bytes);
        log_text(died_kept == RL_COPY_WHOLE ? " bytes\r\n" : died_kept == RL_COPY_CUT ? " bytes, the start of a longer log\r\n" : " bytes (error ");
        if (died_kept != RL_COPY_WHOLE && died_kept != RL_COPY_CUT) {
            log_number(died_error);
            log_text(")\r\n");
        }
    }

    wide_wanted = config.width != 0;
    problem = check_game();
    if (skip && guard_unreadable != 0) {
        log_text("stopped: the last start's log could not be read (error ");
        log_number(guard_unreadable & 0x7FFFFFFFu);
        log_text("); nothing is applied this time\r\n");
    } else if (skip) {
        log_text(strikes >= 2
            ? "stopped: two starts in a row did not finish; switched off until 'relight install' is run\r\n"
            : "stopped: the last start did not finish; nothing is applied this time\r\n");
    } else if (problem != 0) {
        log_text("stopped: this is not the Steam game Relight knows (");
        log_text(problem);
        log_text(")\r\n");
    } else if (config_found == CONFIG_MISSING) {
        log_text("stopped: relight\\relight.cfg is missing\r\n");
    } else if (config_found == CONFIG_UNREADABLE) {
        log_text("stopped: relight\\relight.cfg cannot be read (error ");
        log_number(config_error);
        log_text(")\r\n");
    } else if (!config.enabled) {
        log_text("stopped: switched off in relight.cfg\r\n");
    } else {
        /* From here on the game may die because of something Relight did: Synchro's fix applies
         * its own changes inside LoadLibraryW, and the game runs with them during the wait below.
         * So "applying" comes first, before any of it, and the crash guard counts a start that
         * dies anywhere past this line (finding H-N1). From here on "healthy" is written too.
         * Its time lets the next start tell an "exit" a few seconds later from a real close: the
         * game's C runtime turns a crash into an orderly exit (guard.c, M5f). */
        log_text("applying t=");
        log_number(GetTickCount() - loaded_at);
        log_text("\r\n");
        if (log_broken()) {
            /* A line has not reached the file since the first one was checked (a full disk, a
             * handle gone bad): the next start's crash guard could not see this one. Asked again
             * here, before the graphics fix is loaded or anything is patched: nothing is done,
             * and no "healthy" follows (CR-LOW 2, M11). */
            release_gate();
            return 0;
        }
        applied = 1;
        if (config.k1dc) {
            load_graphics_fix();
        } else {
            log_text("k1dc off in relight.cfg\r\n");
        }

        /* Wait for the game's code. On Steam it is still wrapped when this DLL loads. With the
         * gate set, the best moment is when the game's own first call arrives; without it (or
         * if that call never comes) it is when the places to patch show the expected code.
         * Time is read from the clock, as in gate.c: Sleep(5) may sleep for a whole timer tick
         * (15.6 ms by default), so adding up what was asked for would make every limit here
         * about three times longer than meant (finding H-N12). */
        began = GetTickCount();
        for (;;) {
            waited = GetTickCount() - began;
            if (gate_state == GATE_REACHED) {
                /* Only if we win this step is the game still waiting for us. */
                early = GATE_MOVE(GATE_REACHED, GATE_PATCHING);
                break;
            }
            if (group_is_ready(&rl_memfix)) {
                if (gate_state != GATE_SET) {
                    break;
                }
                /* Only widescreen needs an early start, so only widescreen gives up on the gate
                 * shortly after the code looks unwrapped. Everything else waits for the game's
                 * own first call (or the wait limit): looking unwrapped is not proof that Steam
                 * has finished (M5f native review). */
                if (stock_at == 0) {
                    stock_at = waited + 1;
                } else if (wide_wanted && waited + 1 - stock_at >= GATE_GRACE_MS) {
                    break;
                }
            } else {
                stock_at = 0;   /* readiness went away again: the grace starts over */
            }
            if (waited >= WAIT_LIMIT_MS) {
                break;
            }
            Sleep(POLL_MS);
        }
        if (!early && gate_state != GATE_OFF) {
            /* Not reached in time. Close it; if the game's call arrives at this very moment,
             * take it after all. */
            if (GATE_MOVE(GATE_SET, GATE_CLOSED)) {
                restore_slots();
            } else {
                early = GATE_MOVE(GATE_REACHED, GATE_PATCHING);
            }
        }
        if (gate_state != GATE_OFF) {
            log_text(early ? "gate reached\r\n" : "gate missed\r\n");
            /* When: reached, the moment the game's own first call arrived (gate.c); missed, the
             * moment this thread stopped waiting for it. A line of its own: "gate reached" is read
             * as a whole line (guard.c, the tool). */
            log_text("gate t=");
            log_number((early ? gate_reached_at : GetTickCount()) - loaded_at);
            log_text("\r\n");
        }
        if (gate_pages_left_writable() != 0) {
            /* The gate works all the same; the game's import page is left writable (H-N3). */
            log_text("gate: the protection of ");
            log_number(gate_pages_left_writable());
            log_text(" import slot(s) could not be put back\r\n");
        }

        if (!config.memfix) {
            log_text("memfix off in relight.cfg\r\n");
        } else if (!group_is_stock(&rl_memfix)) {
            log_text("memfix not applied: after ");
            log_number(waited);
            log_text(" ms these places did not hold the expected code:\r\n");
            log_bad_sites(&rl_memfix);
        } else if (!group_is_ready(&rl_memfix)) {
            log_text("memfix not applied: after ");
            log_number(waited);
            log_text(" ms Steam was still unwrapping the game's code\r\n");
        } else if (apply_group(&rl_memfix, 0)) {
            log_text("memfix applied ");
            log_number(rl_memfix.count);
            log_text("/");
            log_number(rl_memfix.count);
            log_text(" waited=");
            log_number(waited);
            log_text(" ms\r\n");
        }

        /* The save fix needs no early start: the game does not save in its first moments. */
        apply_savefix();

        if (!wide_wanted) {
            log_text("wide off\r\n");
        } else if (!early) {
            /* The game has probably read its settings already. Changing the check now would do
             * nothing for this session, so it is left alone and said plainly. */
            log_text("wide not applied: too late, the game had already started (");
            log_size(config.width, config.height);
            log_text(")\r\n");
        } else {
            struct rl_values values;
            u32 slot;
            values.width = config.width;
            values.height = config.height;
            for (slot = 0; slot < RL_HANDLER_COUNT; slot++) {
                values.handlers[slot] = 0;      /* this group calls nothing of ours; never left as the stack had it */
            }
            if (apply_group(&rl_wide, &values)) {
                log_text("wide applied ");
                log_size(config.width, config.height);
                log_text("\r\n");
                wide_in = 1;
            }
        }

        /* The interface step: the HUD pinning (hud=). It needs the size to be in, and only then
         * makes sense. One start that died with the HUD changed, or (a log of loader 11) a session
         * with the interface scaler that ended without "exit", keeps it off (guard.c, the
         * interface step). Loader 12 has no interface scaler: a ui= line in relight.cfg is ignored. */
        if (!config.hud) {
            if (wide_wanted) {
                log_text("hud off in relight.cfg\r\n");
            }
        } else if (guard_ui_off) {
            log_text("hud skipped: a start or session with the HUD or the interface changed did not end normally; off until 'relight install' is run\r\n");
        } else if (!wide_in) {
            log_text("hud not pinned: widescreen is not in\r\n");
        }
        if (config.hud && !guard_ui_off && wide_in) {
            apply_interface();
        }
    }

    /* Let the game go on. */
    if (early) {
        u32 held = GetTickCount() - gate_reached_at;
        release_gate();
        log_text("gate released held=");
        log_number(held);
        log_text(" ms\r\n");
    } else {
        release_gate();
    }
#ifdef RELIGHT_DIAG
    if (applied) {
        diag_dump(); /* the diagnostic build only; after the game has been let go */
    }
#endif
    log_text("done\r\n");

    if (applied) {
        /* Stay around: note that the game is still running after half a minute, write the
         * interface's notes and the counts to the log every five seconds, and say within a
         * quarter of a second that the HUD has been changed, and five seconds later that it
         * held (the crash guard reads both). Until "healthy", every five seconds "alive t=<ms>":
         * this thread still ran then, so the process was alive. It is the loader's thread, not the
         * game's window: a game that hangs or shows a black screen keeps writing it. Five lines at
         * most, so they need no room in the log's budget. */
        u32 alive = 0, ticks = 0;
        for (;;) {
            Sleep(TICK_MS);
            hud_tick();
            if (++ticks < 5000 / TICK_MS) {
                continue;
            }
            ticks = 0;
            if (alive <= HEALTHY_MS) {
                alive += 5000;      /* only counted up to "healthy": it can never wrap */
            }
            flush_notes();
            flush_savefix(0);
            flush_glwrap(0);
            if (alive == HEALTHY_MS) {
                log_text("healthy\r\n");
                report_hud_unseen();
            } else if (alive < HEALTHY_MS) {
                log_text("alive t=");
                log_number(since_loaded());
                log_text("\r\n");
            }
        }
    }
    return 0;
}

/* The marker export. Its value is the loader's interface version. */
__declspec(dllexport) int __cdecl RelightLoader(void)
{
    return 2;
}

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        HANDLE thread;
        loaded_at = GetTickCount();
        self_module = module;
        if (!find_game_dir()) {
            return 1;
        }
        const WCHAR *log_path;
        config_found = read_config();
        /* What the last start left in the log decides whether this one does anything at all,
         * the gate included. (Read here, before path_buffer is used for anything else.) */
        log_path = path_to(L"relight\\relight.log");
        guard_skip = log_path != 0 && crash_guard(log_path, &guard_strikes);
        /* The gate is set on every start that changes anything, when the crash guard allows it.
         * Patching only when the places "look right" was too early on the real game: Steam was
         * still writing the code (M5f, crash 1 of the rc.5 PC test). And "gate reached" in the
         * log is the proof that the game's own code ran, which the crash guard's quick-exit rule
         * needs (a Steam relaunch exits before that and is not a crash; guard.c). */
        if (config_found == CONFIG_READ && config.enabled && !guard_skip) {
            set_gate();
        }
        thread = CreateThread(0, 0, loader_thread, 0, 0, 0);
        if (thread != 0) {
            CloseHandle(thread);
        } else {
            release_gate();
        }
    } else if (reason == DLL_PROCESS_DETACH && log_file != INVALID_HANDLE_VALUE) {
        /* The game is closing in an orderly way, or its C runtime is ending it after a crash: the
         * crash guard reads this line next time, and its time tells the two apart in the first ten
         * seconds. On a line of its own even if the thread was stopped in the middle of writing one. */
        u32 lived = GetTickCount() - loaded_at;
        log_text("\r\n");
        say_applying_hud();     /* a HUD changed in the last moments: the crash guard must know */
        flush_notes();          /* ... and what became of it, while the log has room */
        flush_savefix(1);       /* the counts of a save made in the last few seconds, whatever the log's size */
        flush_glwrap(1);        /* the same for the workaround for Intel's driver */
        log_text("exit t=");
        log_number(lived);
        log_text("\r\n");
    }
    return 1;
}
