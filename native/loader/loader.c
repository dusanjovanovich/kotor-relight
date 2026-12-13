/* Relight's loader. It is built as binkw32.dll, the video library the game loads at start.
 *
 *   game starts -> Windows loads this DLL -> every Bink call is forwarded (proxy.def) to the
 *   game's own library, kept as relight_bink.dll
 *
 *   DllEntry      reads relight\relight.cfg and the previous log (two small files): the CRASH
 *                 GUARD decides whether this start does anything. Then, only if widescreen is
 *                 on, it sets the START GATE; starts one thread and returns.
 *
 *   the thread    1. crash guard said no?                                         yes -> stop
 *                 2. is this the Steam game we know?                              no  -> stop
 *                 3. graphics fix: fingerprint the file, load it only if it is the pinned one
 *                 4. wait until Steam has unwrapped the game's code (or the gate is reached)
 *                 5. apply each group of patches, all of its sites or none
 *                 6. after half a minute, note that the game is still running
 *
 * THE START GATE. Widescreen must be in place before the game reads its settings, and the game
 * reads them almost as soon as its code is unwrapped. So DllEntry points a few of the game's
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
#include "win.h"
#include "rl.h"
#include "ui.h"
#ifdef RELIGHT_TEST_PIN
#include "test_pin.h"   /* tests only: the fingerprint of the stand-in built by eng/native.ps1 */
#else
#include "k1dc_pin.h"
#endif

/* The loader's own version. It changes only when this file's behaviour or log format does, so
 * that the DLL's fingerprint stays the same from one release of the tool to the next. */
#define RELIGHT_LOADER_VERSION "3"

#define PATH_MAX_CHARS 600
#define POLL_MS 5
#define WAIT_LIMIT_MS 10000
#define GAME_BASE 0x00400000u
#define GAME_SIZE_OF_IMAGE 0x004C3000u
#define GATE_GRACE_MS 250       /* how long after the code is unwrapped the gate may still be reached */
#define GATE_HOLD_MS 3000       /* the longest the game's thread is ever held */
#define HEALTHY_MS 30000        /* still running after this: the start counts as good */

static HANDLE self_module;
static HANDLE log_file = INVALID_HANDLE_VALUE;
static WCHAR game_dir[PATH_MAX_CHARS];   /* this DLL's folder, with the trailing backslash */
static u32 game_dir_len;
static WCHAR path_buffer[PATH_MAX_CHARS + 80];
static u8 read_buffer[65536];
static char cfg_buffer[512];
static struct rl_cfg config;
static int config_found;
static u32 code_start, code_end;         /* the game's first code section */

/* Gate states. Written by the thread and by the game's thread inside a wrapper; each is a
 * single aligned word, and only one of them waits on the other. */
#define GATE_OFF 0          /* not set */
#define GATE_SET 1          /* slots point at the wrappers */
#define GATE_REACHED 2      /* the game's code called a wrapper and waits, for a limited time */
#define GATE_PATCHING 3     /* the thread has seen it and is patching; the game waits until done */
#define GATE_OPEN 4         /* the thread is done; the game may go on */
#define GATE_CLOSED 5       /* missed or given up: wrappers pass straight through */
/* Every change of state is a compare-and-swap, so for each step exactly one side wins:
 *   SET -> REACHED       the game's thread (and it alone then puts the slots back)
 *   SET -> CLOSED        the loader's thread (and it alone then puts the slots back)
 *   REACHED -> PATCHING  the loader's thread: only now may anything "early" be applied
 *   REACHED -> CLOSED    the game's thread, when it has waited long enough: nothing early any more
 *   REACHED -> OPEN      the loader's thread, when it has nothing to apply
 *   PATCHING -> OPEN     the loader's thread, when it is done */
static volatile u32 gate_state;
static volatile u32 gate_reached_at;
static int guard_skip;      /* the crash guard says: apply nothing on this start */
static u32 guard_strikes;
static int guard_ui_off;    /* the crash guard says: leave the interface scaler off */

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

static void log_size(u32 width, u32 height)
{
    log_number(width);
    log_text("x");
    log_number(height);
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
    code_start = GAME_BASE + read32(section + 12);
    code_end = code_start + read32(section + 8);
    for (i = 0; i < sections; i++) {
        const u8 *name = section + i * 40;
        if (name[0] == '.' && name[1] == 'b' && name[2] == 'i' && name[3] == 'n' && name[4] == 'd' && name[5] == 0) {
            bind = 1;
        }
    }
    return bind ? 0 : "no .bind section";
}

/* ------------------------------------------------------------------ step 2: the config */

static int read_config(void)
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
    rl_cfg_parse(cfg_buffer, got, &config);
    return 1;
}

static int readable(u32 va, u32 len);

/* ------------------------------------------------------------------ the start gate */

#if defined(_MSC_VER) && !defined(__clang__)
void *_ReturnAddress(void);
#pragma intrinsic(_ReturnAddress)
#define RETURN_ADDRESS() ((u32)_ReturnAddress())
#else
#define RETURN_ADDRESS() ((u32)__builtin_return_address(0))
#endif

/* Changes the gate from one state to another only if it is still in the first: one processor
 * instruction, so the game's thread and ours can never both win. */
#if defined(_MSC_VER) && !defined(__clang__)
long _InterlockedCompareExchange(long volatile *, long, long);
#pragma intrinsic(_InterlockedCompareExchange)
#define GATE_MOVE(from, to) (_InterlockedCompareExchange((long volatile *)&gate_state, (long)(to), (long)(from)) == (long)(from))
#else
#define GATE_MOVE(from, to) __sync_bool_compare_and_swap(&gate_state, (u32)(from), (u32)(to))
#endif

struct gate_hook {
    const char *name;
    u32 wrapper;
    volatile u32 real;      /* what the slot held before (kernel32's function, or a Windows shim) */
    u32 *slot;              /* 0: the game does not import this one by name */
};
static struct gate_hook hooks[4];

static void set_slot(u32 *slot, u32 value)
{
    DWORD old, ignored;
    if (VirtualProtect(slot, 4, PAGE_READWRITE, &old)) {
        *slot = value;
        VirtualProtect(slot, 4, old, &ignored);
    }
}

/* Puts back every slot that still points at us. Called by exactly one thread: whichever moved
 * the gate out of SET. */
static void restore_slots(void)
{
    int i;
    for (i = 0; i < 4; i++) {
        if (hooks[i].slot != 0 && *hooks[i].slot == hooks[i].wrapper) {
            set_slot(hooks[i].slot, hooks[i].real);
        }
    }
}

/* Called at the top of every wrapper. Only a call from the game's own code, the first one,
 * while the gate is set, is held; everything else passes straight through. */
static void gate(u32 caller)
{
    u32 began;
    if (caller < code_start || caller >= code_end) {
        return;
    }
    began = GetTickCount();
    gate_reached_at = began;
    if (!GATE_MOVE(GATE_SET, GATE_REACHED)) {
        return;
    }
    restore_slots();
    while (gate_state == GATE_REACHED && GetTickCount() - began < GATE_HOLD_MS) {
        Sleep(1);
    }
    /* Waited long enough with nobody answering: close the gate ourselves. From this moment the
     * thread can no longer treat this start as "early". */
    if (GATE_MOVE(GATE_REACHED, GATE_CLOSED)) {
        return;
    }
    /* The thread is patching. That is memory writes only and takes milliseconds; wait it out,
     * with a generous limit so that nothing here can hold the game for good. */
    while (gate_state == GATE_PATCHING && GetTickCount() - began < GATE_HOLD_MS * 4) {
        Sleep(1);
    }
}

static DWORD WINAPI wrap_GetVersion(void)
{
    gate(RETURN_ADDRESS());
    return ((DWORD (WINAPI *)(void))hooks[0].real)();
}

static BOOL WINAPI wrap_GetVersionExA(void *info)
{
    gate(RETURN_ADDRESS());
    return ((BOOL (WINAPI *)(void *))hooks[1].real)(info);
}

static void WINAPI wrap_GetStartupInfoA(void *info)
{
    gate(RETURN_ADDRESS());
    ((void (WINAPI *)(void *))hooks[2].real)(info);
}

static char *WINAPI wrap_GetCommandLineA(void)
{
    gate(RETURN_ADDRESS());
    return ((char *(WINAPI *)(void))hooks[3].real)();
}

/* Runs in DllEntry. A few pointer reads and writes; nothing that can wait. */
static int set_gate(void)
{
    const u8 *base = (const u8 *)GetModuleHandleW(0);
    int i, set = 0;
    hooks[0].name = "GetVersion";       hooks[0].wrapper = (u32)wrap_GetVersion;
    hooks[1].name = "GetVersionExA";    hooks[1].wrapper = (u32)wrap_GetVersionExA;
    hooks[2].name = "GetStartupInfoA";  hooks[2].wrapper = (u32)wrap_GetStartupInfoA;
    hooks[3].name = "GetCommandLineA";  hooks[3].wrapper = (u32)wrap_GetCommandLineA;
    if (check_game() != 0) {
        return 0;
    }
    for (i = 0; i < 4; i++) {
        u32 at = rl_find_import(base, GAME_SIZE_OF_IMAGE, "kernel32.dll", hooks[i].name);
        if (at != 0 && readable(GAME_BASE + at, 4)) {
            hooks[i].slot = (u32 *)(GAME_BASE + at);
            hooks[i].real = *hooks[i].slot;
        }
    }
    gate_state = GATE_SET; /* before the first slot changes: a wrapper may be called at once */
    for (i = 0; i < 4; i++) {
        if (hooks[i].slot != 0 && hooks[i].real != 0) {
            set_slot(hooks[i].slot, hooks[i].wrapper);
            set += *hooks[i].slot == hooks[i].wrapper;
        } else {
            hooks[i].slot = 0;
        }
    }
    if (set == 0) {
        gate_state = GATE_OFF;
    }
    return set;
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

/* ------------------------------------------------------------------ patching */

/* May len bytes at va be read (and, if asked, written)? Leaves the thread's "last error" as it
 * found it: this is also called in the middle of the game's own functions. */
static int accessible(u32 va, u32 len, int to_write)
{
    struct rl_memory_info info;
    DWORD error = GetLastError();
    int ok = 0;
    if (va + len >= va && VirtualQuery((const void *)va, &info, sizeof info) != 0
        && info.state == MEM_COMMIT && (info.protect & (PAGE_NOACCESS | PAGE_GUARD)) == 0
        && (u32)info.base + info.region_size >= va + len) {
        DWORD kind = info.protect & 0xFF;
        ok = !to_write || kind == PAGE_READWRITE || kind == PAGE_WRITECOPY || kind == PAGE_EXECUTE_READWRITE || kind == PAGE_EXECUTE_WRITECOPY;
    }
    SetLastError(error);
    return ok;
}

static int readable(u32 va, u32 len)
{
    return accessible(va, len, 0);
}

static int site_is_stock(const struct rl_site *site)
{
    return readable(site->va, site->orig_len) && rl_equal((const u8 *)site->va, site->orig, site->orig_len);
}

static int group_is_stock(const struct rl_group *group)
{
    u32 i;
    for (i = 0; i < group->count; i++) {
        if (!site_is_stock(&group->sites[i])) {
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

static void log_bad_sites(const struct rl_group *group)
{
    u32 i;
    for (i = 0; i < group->count; i++) {
        const struct rl_site *site = &group->sites[i];
        if (!site_is_stock(site)) {
            log_text("  0x");
            log_hex(site->va, 8);
            if (readable(site->va, site->orig_len)) {
                log_text(" holds ");
                log_bytes((const u8 *)site->va, site->orig_len);
            } else {
                log_text(" is not readable");
            }
            log_text("\r\n");
        }
    }
}

/* Applies one group: every site of it, or none. Returns 1 when it is in. The caller logs success;
 * failure is logged here, starting with "<name> not applied: ". */
static int apply_group(const struct rl_group *group, const struct rl_values *values)
{
    struct rl_patch patches[RL_GROUP_MAX];
    u8 *page = 0;
    DWORD old;
    u32 used, i, written = 0;
    int needs_stubs = 0;

    for (i = 0; i < group->count; i++) {
        needs_stubs |= group->sites[i].kind != RL_INPLACE;
    }
    if (needs_stubs) {
        page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (page == 0) {
            log_text(group->name);
            log_text(" not applied: no memory for the stubs\r\n");
            return 0;
        }
    }
    used = rl_build_group(group, values, page, page == 0 ? 0 : 4096, (u32)page, patches);
    if (used == RL_BUILD_FAILED || (page != 0 && !VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old))) {
        if (page != 0) {
            VirtualFree(page, 0, MEM_RELEASE);
        }
        log_text(group->name);
        log_text(" not applied: could not prepare the patch\r\n");
        return 0;
    }
    if (page != 0) {
        FlushInstructionCache(GetCurrentProcess(), page, used);
    }

    /* Last look before writing, then every site. If any write fails, the ones already made are
     * put back, so the game is never left with part of a group. */
    if (!group_is_stock(group)) {
        if (page != 0) {
            VirtualFree(page, 0, MEM_RELEASE);
        }
        log_text(group->name);
        log_text(" not applied: these places do not hold the expected code:\r\n");
        log_bad_sites(group);
        return 0;
    }
    for (i = 0; i < group->count; i++) {
        if (!write_code(group->sites[i].va, patches[i].bytes, patches[i].len)) {
            break;
        }
        written++;
    }
    if (written != group->count) {
        int restored = 1;
        u32 n;
        log_text(group->name);
        log_text(" not applied: write failed at 0x");
        log_hex(group->sites[written].va, 8);
        for (n = written + 1; n-- > 0;) {
            const struct rl_site *site = &group->sites[n];
            if (!site_is_stock(site) && !write_code(site->va, site->orig, site->orig_len)) {
                restored = 0;
            }
        }
        log_text(restored ? "; original code put back\r\n" : "; ORIGINAL CODE NOT FULLY PUT BACK\r\n");
        /* The stub page is left in place on purpose: if a jump could not be removed it must
         * still lead somewhere valid. */
        return 0;
    }
    return 1;
}

#ifdef RELIGHT_DIAG
/* ------------------------------------------------------------------ diagnostic build only
 *
 * NOT part of the loader that ships. eng/native.ps1 builds this variant separately and checks
 * that the shipped DLL does not contain it. See native/diag/README.md.
 *
 * Question it helps answer: is it safe to free the buffer that the game seems to forget in
 * CERFFile::WriteResource (0x005DDBC0..0x005DDF30) when it saves? To judge, one has to read
 * that function, the two "free" routines, and the code around every place that calls it. The
 * code only exists unwrapped in the running game, so this build writes those few pieces, as
 * text, to relight\diag-saveleak.txt in the game folder, for the owner to send back. */
static HANDLE diag_file = INVALID_HANDLE_VALUE;

static void diag_text(const char *text)
{
    DWORD done;
    u32 len = 0;
    while (text[len] != 0) {
        len++;
    }
    WriteFile(diag_file, text, len, &done, 0);
}

static void diag_region(const char *what, u32 va, u32 len)
{
    static const char hex[] = "0123456789ABCDEF";
    char line[16 * 3 + 16];
    u32 i;
    diag_text("\r\n# ");
    diag_text(what);
    diag_text("\r\n");
    if (!readable(va, len)) {
        diag_text("(not readable)\r\n");
        return;
    }
    for (i = 0; i < len; i += 16) {
        u32 n, at = 0, a = va + i;
        int shift;
        for (shift = 28; shift >= 0; shift -= 4) {
            line[at++] = hex[(a >> shift) & 15];
        }
        line[at++] = ':';
        for (n = 0; n < 16 && i + n < len; n++) {
            u8 b = *(const u8 *)(va + i + n);
            line[at++] = ' ';
            line[at++] = hex[b >> 4];
            line[at++] = hex[b & 15];
        }
        line[at++] = '\r';
        line[at++] = '\n';
        line[at] = 0;
        diag_text(line);
    }
}

static void diag_dump(void)
{
    const u32 function = 0x005DDBC0;
    const WCHAR *path = path_to(L"relight\\diag-saveleak.txt");
    u32 at, callers = 0;
    if (path == 0) {
        return;
    }
    diag_file = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    if (diag_file == INVALID_HANDLE_VALUE) {
        return;
    }
    diag_text("relight diagnostic 1: save-leak question. Bytes of the running game, for analysis only.\r\n");
    diag_region("CERFFile::WriteResource 0x005DDBC0..0x005DDF30", function, 0x370);
    diag_region("free routine A 0x006FB7B2", 0x006FB7B2, 0x80);
    diag_region("free routine B 0x006FA390", 0x006FA390, 0x80);
    /* Every direct call to the function: E8 followed by the distance to it. */
    for (at = code_start; at + 5 <= code_end && callers < 16; at++) {
        const u8 *p = (const u8 *)at;
        if (p[0] == 0xE8 && at + 5 + read32(p + 1) == function) {
            diag_region("around a call to WriteResource", at >= code_start + 0x100 ? at - 0x100 : code_start, 0x200);
            callers++;
        }
    }
    diag_text("\r\n# end\r\n");
    CloseHandle(diag_file);
    log_text("diag: wrote relight\\diag-saveleak.txt\r\n");
}
#endif

/* ------------------------------------------------------------------ the thread */

/* ------------------------------------------------------------------ the interface scaler's surroundings
 * (what native/loader/ui.c asks of its host; the unit tests have their own versions) */

u8 *rl_ui_at(u32 address)
{
    return (u8 *)address;
}

int rl_ui_readable(u32 address, u32 len)
{
    return address >= 0x10000 && accessible(address, len, 0);
}

int rl_ui_writable(u32 address, u32 len)
{
    return address >= 0x10000 && accessible(address, len, 1);
}

u32 rl_ui_thread(void)
{
    return GetCurrentThreadId();
}

/* The game's "set rectangle" is a member function: the object in ECX, one argument on the
 * stack, removed by the function itself. So say the notes. It is called through a few bytes of
 * generated code (rl_build_call_thunk) that put the stack back themselves and report whether
 * the function took off what was expected, so a wrong note here cannot derail the game. */
static u32 call_thunk;

int rl_ui_set_extent(u32 function, u32 control, const int rect[4])
{
    return ((int (__cdecl *)(u32, u32, const int *))call_thunk)(function, control, rect);
}

static int make_call_thunk(void)
{
    u8 *page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    DWORD old;
    if (page == 0) {
        return 0;
    }
    rl_build_call_thunk(page);
    if (!VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old)) {
        VirtualFree(page, 0, MEM_RELEASE);
        return 0;
    }
    FlushInstructionCache(GetCurrentProcess(), page, RL_THUNK_BYTES);
    call_thunk = (u32)page;
    return 1;
}

/* Is the game's settings file asking for the size the scaler was set up for? If the player has
 * picked another size since, the scaler stays out: its centring numbers and font sizes would be
 * wrong for every menu. Looks for the first "Width=" and "Height=" at the start of a line. */
static int settings_match(void)
{
    const WCHAR *path = path_to(L"swkotor.ini");
    HANDLE file;
    DWORD got = 0;
    u32 i, width = 0, height = 0;
    if (path == 0) {
        return 0;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | 2 /* FILE_SHARE_WRITE */, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    if (!ReadFile(file, read_buffer, sizeof read_buffer - 1, &got, 0)) {
        got = 0;
    }
    CloseHandle(file);
    for (i = 0; i < got; i++) {
        const u8 *p = read_buffer + i;
        u32 *into = 0, n = 0, value = 0;
        if (i != 0 && p[-1] != '\n') {
            continue;
        }
        if (width == 0 && got - i > 6 && p[0] == 'W' && p[1] == 'i' && p[2] == 'd' && p[3] == 't' && p[4] == 'h' && p[5] == '=') {
            into = &width;
            n = 6;
        } else if (height == 0 && got - i > 7 && p[0] == 'H' && p[1] == 'e' && p[2] == 'i' && p[3] == 'g' && p[4] == 'h' && p[5] == 't' && p[6] == '=') {
            into = &height;
            n = 7;
        }
        if (into != 0) {
            while (i + n < got && p[n] >= '0' && p[n] <= '9' && value < 100000) {
                value = value * 10 + (u32)(p[n] - '0');
                n++;
            }
            *into = value;
        }
    }
    return width == config.width && height == config.height;
}

/* Writes the scaler's notes to the log. Only ever called by the loader's thread. */
static void flush_notes(void)
{
    static struct rl_note notes[32];
    static const char *const why[] = { "", "not 640x480", "the game is not at the configured size", "implausible number of controls",
        "a control is not as documented", "memory not readable or writable", "the set-rectangle function is not as documented; scaler stopped" };
    static u32 written;
    u32 n, i, dropped = 0;
    while ((n = rl_ui_take(notes, 32, &dropped)) != 0) {
        for (i = 0; i < n; i++) {
            const struct rl_note *note = &notes[i];
            /* A long session loads thousands of panels. The log keeps the first few thousand lines. */
            if (written >= 3000) {
                if (written == 3000) {
                    written++;
                    log_text("notes: limit reached, no more panel lines in this log\r\n");
                }
                continue;
            }
            written++;
            if (note->kind == RL_NOTE_FONT) {
                log_text("font ");
                log_text(note->name);
                log_text(" scaled\r\n");
            } else if (note->kind == RL_NOTE_LAYOUT) {
                log_text("layout 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_text(note->name);
                log_text("\r\n");
            } else {
                log_text("panel 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_number((u32)note->rect[0]); log_text(","); log_number((u32)note->rect[1]); log_text(",");
                log_number((u32)note->rect[2]); log_text(","); log_number((u32)note->rect[3]);
                log_text(" controls=");
                log_number(note->count);
                if (note->kind == RL_NOTE_SCALED) {
                    log_text(" scaled\r\n");
                } else {
                    log_text(" left: ");
                    log_text(note->why < 7 ? why[note->why] : "?");
                    log_text("\r\n");
                }
            }
        }
    }
    if (dropped != 0) {
        static u32 told;
        if (told != dropped) {
            told = dropped;
            log_text("notes dropped so far: ");
            log_number(dropped);
            log_text("\r\n");
        }
    }
}

/* The interface scaler: four small groups, each all-or-nothing. Only ever reached when the
 * start gate was reached and widescreen went in, i.e. while the game's thread is held. */
static void apply_interface(void)
{
    struct rl_values values;
    struct rl_ui_config ui;
    u32 i;

    values.width = config.width;
    values.height = config.height;
    values.scale = config.ui;
    values.handlers[RL_HANDLER_PANEL] = (u32)rl_ui_panel_loaded;
    values.handlers[RL_HANDLER_FONT] = (u32)rl_ui_font_loaded;
    values.handlers[RL_HANDLER_NAME] = (u32)rl_ui_layout_started;
    ui.scale = config.ui;
    ui.width = config.width;
    ui.height = config.height;
    ui.image_start = GAME_BASE;
    ui.image_end = GAME_BASE + GAME_SIZE_OF_IMAGE;
    ui.code_start = code_start;
    ui.code_end = code_end;
    ui.fonts = config.uifonts;

    if (!settings_match()) {
        log_text("ui not applied: swkotor.ini does not ask for ");
        log_size(config.width, config.height);
        log_text("\r\n");
        return;
    }
    if (!make_call_thunk()) {
        log_text("ui not applied: no memory\r\n");
        return;
    }
    log_text("applying ui\r\n");
    /* Our functions must be ready before the first site points at them; if the group does not
     * go in, they are switched off again. No hook can run in between: the game is held. */
    rl_ui_start(&ui);
    if (!apply_group(&rl_ui, &values)) {
        rl_ui_stop();
        return;
    }
    log_text("ui applied s=");
    log_number(config.ui);
    log_text("\r\n");

    if (!config.uifonts) {
        log_text("uifonts off\r\n");
    } else if (apply_group(&rl_uifonts, &values)) {
        log_text("uifonts applied\r\n");
    }
    if (!config.uirows) {
        log_text("uirows off\r\n");
    } else {
        /* What stands just before each number, for tightening these checks later. */
        for (i = 0; i < rl_uirows.count; i++) {
            u32 va = rl_uirows.sites[i].va;
            if (readable(va - 8, 12)) {
                log_text("uirows context 0x");
                log_hex(va, 8);
                log_text(": ");
                log_bytes((const u8 *)(va - 8), 12);
                log_text("\r\n");
            }
        }
        if (apply_group(&rl_uirows, &values)) {
            log_text("uirows applied 16/16\r\n");
        }
    }
    if (apply_group(&rl_uinames, &values)) {
        log_text("uinames applied\r\n");
    }
}

/* Reads what the previous start left in the log, before this start replaces it. */
static int crash_guard(const WCHAR *log_path, u32 *strikes)
{
    HANDLE file = CreateFileW(log_path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    struct rl_guard_seen seen;
    u32 carried = 0, pieces = 0;
    *strikes = 0;
    guard_ui_off = 0;
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    /* The whole log, in pieces cut at line ends: it can be long, and the lines that matter
     * ("healthy", "exit") are near its end. */
    rl_guard_begin(&seen);
    for (;;) {
        DWORD got = 0;
        u32 have, whole;
        if (!ReadFile(file, read_buffer + carried, sizeof read_buffer - carried, &got, 0) || got == 0) {
            break;
        }
        have = carried + got;
        whole = rl_guard_whole_lines((const char *)read_buffer, have);
        if (whole == 0) {
            whole = have;       /* one line longer than the buffer: take it as it comes */
        }
        rl_guard_feed(&seen, (const char *)read_buffer, whole);
        carried = have - whole;
        rl_copy(read_buffer, read_buffer + whole, carried);
        if (++pieces > 4096) {
            break;              /* a quarter of a gigabyte: not a log of ours */
        }
    }
    if (carried != 0) {
        rl_guard_feed(&seen, (const char *)read_buffer, carried);
    }
    CloseHandle(file);
    return rl_guard_decide(&seen, strikes, &guard_ui_off);
}

/* Ends the gate from the thread's side, whatever state it is in. */
static void release_gate(void)
{
    if (GATE_MOVE(GATE_PATCHING, GATE_OPEN)) {
        return;                     /* we were patching: done, the game goes on */
    }
    if (GATE_MOVE(GATE_SET, GATE_CLOSED)) {
        restore_slots();            /* never reached: the slots are the game's again */
        return;
    }
    (void)GATE_MOVE(GATE_REACHED, GATE_OPEN); /* the game arrived just now: nothing to wait for */
}

static DWORD WINAPI loader_thread(void *unused)
{
    const char *problem;
    const WCHAR *log_path;
    u32 strikes = 0, waited = 0, stock_at = 0;
    int skip, early = 0, wide_wanted, applied = 0, wide_in = 0;
    (void)unused;

    log_path = path_to(L"relight\\relight.log");
    if (log_path == 0) {
        release_gate();
        return 0;
    }
    skip = guard_skip;
    strikes = guard_strikes;
    /* Kept open, and readable by others, for as long as the game runs. */
    log_file = CreateFileW(log_path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    log_text("relight-loader " RELIGHT_LOADER_VERSION " strikes=");
    log_number(strikes);
    log_text(guard_ui_off ? " ui=off\r\n" : " ui=on\r\n");

    wide_wanted = config.width != 0;
    problem = check_game();
    if (skip) {
        log_text(strikes >= 2
            ? "stopped: two starts in a row did not finish; switched off until 'relight install' is run\r\n"
            : "stopped: the last start did not finish; nothing is applied this time\r\n");
    } else if (problem != 0) {
        log_text("stopped: this is not the Steam game Relight knows (");
        log_text(problem);
        log_text(")\r\n");
    } else if (!config_found) {
        log_text("stopped: relight\\relight.cfg is missing\r\n");
    } else if (!config.enabled) {
        log_text("stopped: switched off in relight.cfg\r\n");
    } else {
        if (config.k1dc) {
            load_graphics_fix();
        } else {
            log_text("k1dc off in relight.cfg\r\n");
        }

        /* Wait for the game's code. On Steam it is still wrapped when this DLL loads. With the
         * gate set, the best moment is when the game's own first call arrives; without it (or
         * if that call never comes) it is when the places to patch show the expected code. */
        for (;;) {
            if (gate_state == GATE_REACHED) {
                /* Only if we win this step is the game still waiting for us. */
                early = GATE_MOVE(GATE_REACHED, GATE_PATCHING);
                break;
            }
            if (group_is_stock(&rl_memfix)) {
                if (gate_state != GATE_SET) {
                    break;
                }
                if (stock_at == 0) {
                    stock_at = waited + 1;
                } else if (waited + 1 - stock_at >= GATE_GRACE_MS) {
                    break;
                }
            }
            if (waited >= WAIT_LIMIT_MS) {
                break;
            }
            Sleep(POLL_MS);
            waited += POLL_MS;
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
        }

        log_text("applying\r\n");
        applied = 1;
        if (!config.memfix) {
            log_text("memfix off in relight.cfg\r\n");
        } else if (!group_is_stock(&rl_memfix)) {
            log_text("memfix not applied: after ");
            log_number(waited);
            log_text(" ms these places did not hold the expected code:\r\n");
            log_bad_sites(&rl_memfix);
        } else if (apply_group(&rl_memfix, 0)) {
            log_text("memfix applied ");
            log_number(rl_memfix.count);
            log_text("/");
            log_number(rl_memfix.count);
            log_text(" waited=");
            log_number(waited);
            log_text(" ms\r\n");
        }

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
            values.width = config.width;
            values.height = config.height;
            values.scale = 0;
            if (apply_group(&rl_wide, &values)) {
                log_text("wide applied ");
                log_size(config.width, config.height);
                log_text("\r\n");
                wide_in = 1;
            }
        }

        /* The interface scaler needs the size to be in, and only then makes sense. */
        if (config.ui == 0) {
            log_text("ui off\r\n");
        } else if (guard_ui_off) {
            log_text("ui skipped: the game did not survive a start with it; off until 'relight install' is run\r\n");
        } else if (!wide_in) {
            log_text("ui not applied: widescreen is not in\r\n");
        } else {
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
        /* Stay around: note that the game is still running after half a minute, and write
         * the scaler's notes to the log every few seconds. */
        u32 alive = 0;
        for (;;) {
            Sleep(5000);
            alive += 5000;
            flush_notes();
            if (alive == HEALTHY_MS) {
                log_text("healthy\r\n");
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
        /* The gate is only set when widescreen is switched on and the crash guard allows this
         * start. Without it this DLL behaves exactly as it did before the gate existed. */
        if (config_found && config.enabled && config.width != 0 && !guard_skip) {
            set_gate();
        }
        thread = CreateThread(0, 0, loader_thread, 0, 0, 0);
        if (thread != 0) {
            CloseHandle(thread);
        } else {
            release_gate();
        }
    } else if (reason == DLL_PROCESS_DETACH && log_file != INVALID_HANDLE_VALUE) {
        /* The game is closing in an orderly way: the crash guard reads this line next time. */
        /* On a line of its own even if the thread was stopped in the middle of writing one. */
        log_text("\r\nexit\r\n");
    }
    return 1;
}
