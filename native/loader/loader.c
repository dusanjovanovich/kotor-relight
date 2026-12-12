/* Relight's loader. It is built as binkw32.dll, the video library the game loads at start.
 *
 *   game starts -> Windows loads this DLL -> every Bink call is forwarded (proxy.def) to the
 *   game's own library, kept as relight_bink.dll
 *        |
 *        +-> DllEntry starts one thread and returns. Nothing else happens while Windows holds
 *            its loader lock.
 *        |
 *        +-> the thread:  1. is this the Steam game we know?          no -> log, stop
 *                         2. read relight\relight.cfg                 off -> log, stop
 *                         3. graphics fix: fingerprint the file, load it only if it is the
 *                            pinned one
 *                         4. crash guards: wait until Steam has unwrapped the code, then apply
 *                            all four or none
 *
 * Whatever goes wrong, the game keeps running as if Relight were not there, and the reason is
 * written to relight\relight.log, which `relight status` and `relight verify` read.
 *
 * Rules this file keeps (each answers a fault found in the loaders it replaces):
 *   - no work under the loader lock;
 *   - never a partly applied set of patches;
 *   - every outcome is logged to a file, not to a debugger;
 *   - files are opened by full path built from this DLL's own location, never by search;
 *   - the working directory is never changed (the graphics fix writes its files relative to it);
 *   - exactly one file can be loaded, and only if its SHA-256 equals the one compiled in. */
#include "win.h"
#include "rl.h"
#ifdef RELIGHT_TEST_PIN
#include "test_pin.h"   /* tests only: the fingerprint of the stand-in built by eng/native.ps1 */
#else
#include "k1dc_pin.h"
#endif

/* The loader's own version. It changes only when this file's behaviour or log format does, so
 * that the DLL's fingerprint stays the same from one release of the tool to the next. */
#define RELIGHT_LOADER_VERSION "1"

#define PATH_MAX_CHARS 600
#define POLL_MS 5
#define WAIT_LIMIT_MS 10000
#define GAME_BASE 0x00400000u
#define GAME_SIZE_OF_IMAGE 0x004C3000u

static HANDLE self_module;
static HANDLE log_file = INVALID_HANDLE_VALUE;
static WCHAR game_dir[PATH_MAX_CHARS];   /* this DLL's folder, with the trailing backslash */
static u32 game_dir_len;
static WCHAR path_buffer[PATH_MAX_CHARS + 80];
static u8 read_buffer[65536];
static char cfg_buffer[512];

/* ------------------------------------------------------------------ logging */

static void log_text(const char *text)
{
    DWORD done;
    u32 len = 0;
    if (log_file == INVALID_HANDLE_VALUE) {
        return;
    }
    while (text[len] != 0) {
        len++;
    }
    WriteFile(log_file, text, len, &done, 0);
}

static void log_number(u32 value)
{
    char digits[12];
    int at = 11;
    digits[at] = 0;
    do {
        digits[--at] = (char)('0' + value % 10);
        value /= 10;
    } while (value != 0);
    log_text(digits + at);
}

static void log_hex(u32 value, int nibbles)
{
    static const char table[] = "0123456789ABCDEF";
    char out[9];
    int i;
    for (i = 0; i < nibbles; i++) {
        out[i] = table[(value >> ((nibbles - 1 - i) * 4)) & 15];
    }
    out[nibbles] = 0;
    log_text(out);
}

static void log_bytes(const u8 *bytes, u32 len)
{
    u32 i;
    for (i = 0; i < len; i++) {
        log_hex(bytes[i], 2);
        if (i + 1 < len) {
            log_text(" ");
        }
    }
}

/* ------------------------------------------------------------------ paths */

/* Fills path_buffer with <game folder>\<relative>. Returns 0 if it would not fit. */
static const WCHAR *path_to(const WCHAR *relative)
{
    u32 i, n = 0;
    while (relative[n] != 0) {
        n++;
    }
    if (game_dir_len == 0 || game_dir_len + n + 1 > PATH_MAX_CHARS + 80) {
        return 0;
    }
    for (i = 0; i < game_dir_len; i++) {
        path_buffer[i] = game_dir[i];
    }
    for (i = 0; i <= n; i++) {
        path_buffer[game_dir_len + i] = relative[i];
    }
    return path_buffer;
}

static int find_game_dir(void)
{
    u32 n = GetModuleFileNameW(self_module, game_dir, PATH_MAX_CHARS);
    if (n == 0 || n >= PATH_MAX_CHARS - 1) {
        return 0;
    }
    while (n > 0 && game_dir[n - 1] != '\\' && game_dir[n - 1] != '/') {
        n--;
    }
    game_dir[n] = 0;
    game_dir_len = n;
    return n > 0;
}

/* ------------------------------------------------------------------ step 1: the game */

static u32 read32(const u8 *p)
{
    return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24);
}

/* The Steam build, as loaded: at 0x00400000, five sections, one of them Steam's ".bind", and an
 * image size of 0x4C3000. The installer has already checked the file's SHA-256; this is the
 * loader's own, cheaper check that it has not been put next to some other program. */
static const char *check_game(void)
{
    const u8 *base = (const u8 *)GetModuleHandleW(0);
    const u8 *nt, *section;
    u32 pe, sections, optional_size, i;
    int bind = 0;

    if ((u32)base != GAME_BASE) {
        return "not at 0x00400000";
    }
    if (base[0] != 'M' || base[1] != 'Z') {
        return "no MZ header";
    }
    pe = read32(base + 0x3C);
    if (pe > 0x800) {
        return "odd PE offset";
    }
    nt = base + pe;
    if (read32(nt) != 0x00004550) {
        return "no PE header";
    }
    sections = (u32)nt[6] | ((u32)nt[7] << 8);
    optional_size = (u32)nt[20] | ((u32)nt[21] << 8);
    if (sections != 5) {
        return "not five sections";
    }
    if (read32(nt + 24 + 56) != GAME_SIZE_OF_IMAGE) {
        return "unexpected image size";
    }
    section = nt + 24 + optional_size;
    for (i = 0; i < sections; i++) {
        const u8 *name = section + i * 40;
        if (name[0] == '.' && name[1] == 'b' && name[2] == 'i' && name[3] == 'n' && name[4] == 'd' && name[5] == 0) {
            bind = 1;
        }
    }
    return bind ? 0 : "no .bind section";
}

/* ------------------------------------------------------------------ step 2: the config */

static int read_config(struct rl_cfg *cfg)
{
    const WCHAR *path = path_to(L"relight\\relight.cfg");
    HANDLE file;
    DWORD got = 0;
    if (path == 0) {
        return 0;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    if (!ReadFile(file, cfg_buffer, sizeof cfg_buffer, &got, 0)) {
        got = 0;
    }
    CloseHandle(file);
    rl_cfg_parse(cfg_buffer, got, cfg);
    return 1;
}

/* ------------------------------------------------------------------ step 3: the graphics fix */

static void load_graphics_fix(void)
{
    const WCHAR *path = path_to(L"relight\\k1-modern-driver-compatibility.asi");
    struct rl_sha256 sha;
    u8 digest[32];
    HANDLE file;
    DWORD got;

    if (path == 0) {
        log_text("k1dc refused: path too long\r\n");
        return;
    }
    /* Opened without write sharing and kept open until after the load, so the bytes that were
     * fingerprinted are the bytes that get loaded. */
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
    if (LoadLibraryW(path) == 0) {
        log_text("k1dc refused: Windows could not load it (error ");
        log_number(GetLastError());
        log_text(")\r\n");
    } else {
        log_text("k1dc loaded\r\n");
    }
    CloseHandle(file);
}

/* ------------------------------------------------------------------ step 4: the crash guards */

static int readable(u32 va, u32 len)
{
    struct rl_memory_info info;
    if (VirtualQuery((const void *)va, &info, sizeof info) == 0) {
        return 0;
    }
    if (info.state != MEM_COMMIT || (info.protect & (PAGE_NOACCESS | PAGE_GUARD)) != 0) {
        return 0;
    }
    return (u32)info.base + info.region_size >= va + len;
}

static int site_is_stock(const struct rl_site *site)
{
    return readable(site->va, site->orig_len) && rl_equal((const u8 *)site->va, site->orig, site->orig_len);
}

static int all_sites_stock(void)
{
    int i;
    for (i = 0; i < RL_SITE_COUNT; i++) {
        if (!site_is_stock(&rl_sites[i])) {
            return 0;
        }
    }
    return 1;
}

/* Writes len bytes over game code and checks they arrived. */
static int write_code(u32 va, const u8 *bytes, u32 len)
{
    DWORD old, ignored;
    if (!VirtualProtect((void *)va, len, PAGE_EXECUTE_READWRITE, &old)) {
        return 0;
    }
    rl_copy((u8 *)va, bytes, len);
    /* Put the page's protection back. Game code must stay executable whatever we were told it
     * was before, so anything else, or a failed restore, becomes "read and execute". */
    if ((old != PAGE_EXECUTE_READ && old != PAGE_EXECUTE_READWRITE) || !VirtualProtect((void *)va, len, old, &ignored)) {
        VirtualProtect((void *)va, len, PAGE_EXECUTE_READ, &ignored);
    }
    FlushInstructionCache(GetCurrentProcess(), (const void *)va, len);
    return rl_equal((const u8 *)va, bytes, len);
}

static void apply_crash_guards(void)
{
    struct rl_patch patches[RL_SITE_COUNT];
    u8 *page;
    DWORD old;
    u32 waited = 0, used;
    int i, written = 0;

    /* On Steam the game's code is still wrapped when this DLL loads. Wait until every site
     * shows the bytes of the unwrapped game. */
    while (!all_sites_stock()) {
        if (waited >= WAIT_LIMIT_MS) {
            log_text("memfix not applied: after ");
            log_number(waited);
            log_text(" ms these sites did not hold the expected code:\r\n");
            for (i = 0; i < RL_SITE_COUNT; i++) {
                if (!site_is_stock(&rl_sites[i])) {
                    log_text("  0x");
                    log_hex(rl_sites[i].va, 8);
                    if (readable(rl_sites[i].va, rl_sites[i].orig_len)) {
                        log_text(" holds ");
                        log_bytes((const u8 *)rl_sites[i].va, rl_sites[i].orig_len);
                    } else {
                        log_text(" is not readable");
                    }
                    log_text("\r\n");
                }
            }
            return;
        }
        Sleep(POLL_MS);
        waited += POLL_MS;
    }

    page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (page == 0) {
        log_text("memfix not applied: no memory for the stubs\r\n");
        return;
    }
    used = rl_build_stubs(page, 4096, (u32)page, patches);
    if (used == 0 || !VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old)) {
        VirtualFree(page, 0, MEM_RELEASE);
        log_text("memfix not applied: could not prepare the stubs\r\n");
        return;
    }
    FlushInstructionCache(GetCurrentProcess(), page, used);

    /* Last look before writing, then all four. If any write fails, the ones already made are
     * put back, so the game is never left with some guards and not others. */
    if (!all_sites_stock()) {
        VirtualFree(page, 0, MEM_RELEASE);
        log_text("memfix not applied: a site changed while preparing\r\n");
        return;
    }
    for (i = 0; i < RL_SITE_COUNT; i++) {
        if (!write_code(rl_sites[i].va, patches[i].bytes, patches[i].len)) {
            break;
        }
        written++;
    }
    if (written != RL_SITE_COUNT) {
        int restored = 1;
        log_text("memfix not applied: write failed at 0x");
        log_hex(rl_sites[written].va, 8);
        for (i = written; i >= 0; i--) {
            if (!site_is_stock(&rl_sites[i]) && !write_code(rl_sites[i].va, rl_sites[i].orig, rl_sites[i].orig_len)) {
                restored = 0;
            }
        }
        log_text(restored ? "; original code put back\r\n" : "; ORIGINAL CODE NOT FULLY PUT BACK\r\n");
        /* The stub page is left in place on purpose: if a jump could not be removed it must
         * still lead somewhere valid. */
        return;
    }
    log_text("memfix applied 4/4 waited=");
    log_number(waited);
    log_text(" ms\r\n");
}

/* ------------------------------------------------------------------ the thread */

static DWORD WINAPI loader_thread(void *unused)
{
    struct rl_cfg cfg;
    const char *problem;
    const WCHAR *log_path;
    (void)unused;

    if (!find_game_dir()) {
        return 0;
    }
    log_path = path_to(L"relight\\relight.log");
    if (log_path != 0) {
        log_file = CreateFileW(log_path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    }
    log_text("relight-loader " RELIGHT_LOADER_VERSION "\r\n");

    problem = check_game();
    if (problem != 0) {
        log_text("stopped: this is not the Steam game Relight knows (");
        log_text(problem);
        log_text(")\r\n");
    } else if (!read_config(&cfg)) {
        log_text("stopped: relight\\relight.cfg is missing\r\n");
    } else if (!cfg.enabled) {
        log_text("stopped: switched off in relight.cfg\r\n");
    } else {
        if (cfg.k1dc) {
            load_graphics_fix();
        } else {
            log_text("k1dc off in relight.cfg\r\n");
        }
        if (cfg.memfix) {
            apply_crash_guards();
        } else {
            log_text("memfix off in relight.cfg\r\n");
        }
    }
    log_text("done\r\n");
    if (log_file != INVALID_HANDLE_VALUE) {
        CloseHandle(log_file);
        log_file = INVALID_HANDLE_VALUE;
    }
    return 0;
}

/* The marker export. Its value is the loader's interface version. */
__declspec(dllexport) int __cdecl RelightLoader(void)
{
    return 1;
}

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        HANDLE thread;
        self_module = module;
        thread = CreateThread(0, 0, loader_thread, 0, 0, 0);
        if (thread != 0) {
            CloseHandle(thread);
        }
    }
    return 1;
}
