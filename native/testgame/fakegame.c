/* fakegame.exe: a stand-in for the game, for testing the loader without the game.
 *
 * It looks to the loader like the Steam build (loaded at 0x00400000, five sections, a ".bind"
 * section, image size 0x4C3000) and behaves like it at start-up: the places the crash guards
 * patch hold nothing at first ("still wrapped by Steam"), and get their original bytes a moment
 * later ("unwrapped"). Around each of those places it puts a tiny function, so that after the
 * loader has had time to work, calling them shows whether the guards are in or not.
 *
 * It contains no byte of the real game except the four short original sequences the guards
 * replace, which are already public in the patches they come from.
 *
 * It also starts the way the Steam build does. Its entry point lives in the ".bind" section and
 * plays Steam's wrapper: it calls a couple of Windows functions itself (which the loader's start
 * gate must let through), "unwraps" the game, and only then enters the game's own code, whose
 * first act is to call GetCommandLineA. That call is where the gate holds the game.
 *
 * Usage:  fakegame.exe [words]
 *         patched   expects all four crash guards in place
 *         vanilla   expects none (loader off, file missing, wrong fingerprint...)
 *         corrupt   one site is one byte off: expects none, after the full wait
 *         wide      expects the size check to accept 1920x1200 (2560x1440 with qhd) and no longer 800x600
 *         qhd       the screen is 2560x1440: the size the interface scaler takes x2 at (loader 11)
 *         late      the game's first call comes long after unwrapping: the gate is missed
 *                   when widescreen is on (it gives up early); without it the guards still wait
 *         verylate  the first call comes 12 s after unwrapping, past the loader's wait limit (10 s): missed
 *                   also without widescreen
 *         observe   expects the save fix in its observing mode: the game's "save" function is
 *                   called, its own instruction still runs, and nothing is freed
 *         savefix   expects the save fix to free each buffer once through the pretend free()
 *         hud       expects the HUD pinned to the screen's edges (M5h): a pretend 800x600 HUD
 *                   layout named mipc28x6 is spread to 1920x1200
 *         ui        expects the interface scaler at x2 (loader 11; with qhd and hud): a pretend
 *                   640x480 panel named inventory, with three controls, is scaled by two exactly
 *                   once, a pretend font is doubled, the credits font is not, the line-breaker guard
 *                   runs (a line that progressed goes on, one that did not is taken whole, EAX as
 *                   the game's own first instruction leaves it), and the HUD is enlarged, then pinned
 *         badwrap   the line-breaker's place is one byte off: no guard, so no enlarged text
 *         badsave   the save fix's place is one byte off: the save fix stays out
 *         fewcallers  the pretend free() has only 49 callers: the save fix refuses to go in
 *         steamrw   plays Steam's unwrapper as the rc.5 dumps show it: the code pages are
 *                   writable and not executable while it works, its last pass writes over
 *                   pages that already hold the original code, then they become executable.
 *                   A loader that patches during that pass makes the page read-only and this
 *                   pass faults (M5f, crash 1); with the gate the guards go in afterwards.
 *         gl        after the gate, the stand-in fix hands 30 programs (contexts A, B, A) to a
 *                   stand-in GL driver that reads them like Intel's (to the first zero byte):
 *                   expects every one read exactly, each context's function reached (M5g)
 *         glfallback  the same, with wglGetProcAddress answering nothing: through the export
 *         glbug     the same, without the workaround (a loader built without it): expects misreads
 * Exit code: number of failed expectations. */
#include "../loader/win.h"
#include "../loader/rl.h"

IMPORT HANDLE WINAPI GetStdHandle(DWORD which);
IMPORT void WINAPI ExitProcess(unsigned int code);
IMPORT char *WINAPI GetCommandLineA(void);
IMPORT DWORD WINAPI GetVersion(void);
IMPORT const char *WINAPI BinkGetError(void);
IMPORT void *WINAPI GetProcAddress(HANDLE module, const char *name);

static u32 save_freed = 0xFFFFFFFF;
static u32 save_free_count;
static u32 save_flags;          /* the flags the pretend save function saw after its own instruction */
static u32 wrap_result[4];      /* the pretend line-breaker: way out, then EAX, EBX and [esp+10] there */

/* The pretend free() the save fix calls (0x006FB7B2 jumps here): it writes down what it was given
 * and changes the thread's last error, as a real function may; the loader must put it back. */
static void __cdecl fake_free(u32 pointer)
{
    save_freed = pointer;
    save_free_count++;
    SetLastError(0xBAD);
}

/* The arena: writable, executable memory inside the image that covers every address used below.
 * Its size is chosen so the whole image is exactly 0x4C3000, and it must start by 0x40A000 (the
 * lowest place used is 0x0040A680): eng/native.ps1 checks both. When the stand-in's own code grows
 * by a page, the arena moves up a page and shrinks by one. */
#define ARENA_SIZE 0x4B9000
#pragma section(".game", read, write, execute)
__declspec(allocate(".game")) volatile u8 arena[ARENA_SIZE] = { 0 };

/* Steam's wrapper adds a section called ".bind"; the loader looks for it. */
#pragma section(".bind", read, execute)
__declspec(allocate(".bind")) const char bind_marker[16] = "not really bind";

static u32 last_freed = 0xFFFFFFFF;
static u32 free_count;
static int failures;
static HANDLE out;

static void say(const char *text)
{
    DWORD done;
    u32 n = 0;
    while (text[n] != 0) {
        n++;
    }
    WriteFile(out, text, n, &done, 0);
}

static void put(u32 va, const u8 *bytes, u32 len)
{
    rl_copy((u8 *)va, bytes, len);
}

static void put32(u32 va, u32 value)
{
    u8 b[4];
    b[0] = (u8)value; b[1] = (u8)(value >> 8); b[2] = (u8)(value >> 16); b[3] = (u8)(value >> 24);
    put(va, b, 4);
}

/* One way out of the pretend line-breaker: note EAX, EBX and [esp+10], return which way it was.
 *   A3 xx           mov [wrap_result+4],eax
 *   89 1D xx        mov [wrap_result+8],ebx
 *   8B 4C 24 10     mov ecx,[esp+10]
 *   89 0D xx        mov [wrap_result+12],ecx
 *   B8 xx           mov eax,way
 *   83 C4 20        add esp,20h
 *   5F 5E 5B C3     pop edi / pop esi / pop ebx / ret */
static void put_wrap_exit(u32 va, u32 way)
{
    static const u8 tail[] = { 0x83, 0xC4, 0x20, 0x5F, 0x5E, 0x5B, 0xC3 };
    static const u8 b1[] = { 0xA3 }, b2[] = { 0x89, 0x1D }, b3[] = { 0x8B, 0x4C, 0x24, 0x10, 0x89, 0x0D }, b4[] = { 0xB8 };
    put(va, b1, 1); put32(va + 1, (u32)&wrap_result[1]);
    put(va + 5, b2, 2); put32(va + 7, (u32)&wrap_result[2]);
    put(va + 11, b3, 6); put32(va + 17, (u32)&wrap_result[3]);
    put(va + 21, b4, 1); put32(va + 22, way);
    put(va + 26, tail, sizeof tail);
}

static void expect(const char *what, u32 got, u32 want)
{
    say(got == want ? "  ok    " : "  FAIL  ");
    say(what);
    say("\r\n");
    if (got != want) {
        failures++;
    }
}

/* Is word one of the words after the program's own name on the command line? Whole words only,
 * and never the program's path: a folder called "native\build\selftest-run" or a user called
 * Douglas must not switch on "ui" or "gl" (M5g native review). */
static int has(const char *text, const char *word)
{
    const char *p = text;
    if (*p == '"') {
        for (p++; *p != 0 && *p != '"'; p++) {
        }
        if (*p == '"') {
            p++;
        }
    } else {
        while (*p != 0 && *p != ' ' && *p != '\t') {
            p++;
        }
    }
    for (;;) {
        u32 j;
        while (*p == ' ' || *p == '\t') {
            p++;
        }
        if (*p == 0) {
            return 0;
        }
        for (j = 0; word[j] != 0 && p[j] == word[j]; j++) {
        }
        if (word[j] == 0 && (p[j] == 0 || p[j] == ' ' || p[j] == '\t')) {
            return 1;
        }
        while (*p != 0 && *p != ' ' && *p != '\t') {
            p++;
        }
    }
}

/* The workaround for Intel's driver (M5g): the stand-in fix's install, as the real one comes
 * seconds after it was loaded, through the slot the loader patched. */
static void check_gl(const char *line)
{
    typedef int (__cdecl *install_fn)(HANDLE gl);
    typedef void (WINAPI *mode_fn)(int no_wgl);
    typedef void (WINAPI *results_fn)(u32 *out);
    HANDLE gl = LoadLibraryW(L"fakegl.dll");
    HANDLE asi = GetModuleHandleW(L"k1-modern-driver-compatibility.asi");
    install_fn install = asi == 0 ? 0 : (install_fn)(u32)GetProcAddress(asi, "FakeAsiInstall");
    mode_fn mode = gl == 0 ? 0 : (mode_fn)(u32)GetProcAddress(gl, "FakeGlMode");
    results_fn results = gl == 0 ? 0 : (results_fn)(u32)GetProcAddress(gl, "FakeGlResults");
    u32 r[5] = { 0, 0, 0, 0, 0 };
    int bug = has(line, "glbug"), fallback = has(line, "glfallback");
    if (install == 0 || mode == 0 || results == 0) {
        expect("the stand-in GL driver and graphics fix are there", 0, 1);
        return;
    }
    mode(fallback);
    expect("the stand-in fix found what it needs", (u32)install(gl), 0);
    results(r);
    if (bug) {
        expect("without the workaround the programs are misread", r[1] != 0, 1);
        return;
    }
    expect("every program was read exactly (the workaround)", r[1], 0);
    expect("all 30 programs reached the driver", r[0], 30);
    if (fallback) {
        expect("through the GL module's own export (the fallback)", r[4], 30);
    } else {
        expect("context A's function got its 20", r[2], 20);
        expect("context B's function got its 10", r[3], 10);
    }
}

/* The three pages the crash guards patch, as Steam's unwrapper sets them while it works
 * (PAGE_READWRITE) and afterwards (the arena's own protection, executable). */
static void steam_pages(DWORD protect)
{
    static const u32 pages[] = { 0x0041F000, 0x0046B000, 0x004A8000 };
    DWORD old;
    int i;
    for (i = 0; i < 3; i++) {
        VirtualProtect((void *)pages[i], 4096, protect, &old);
    }
}

/* Steam's last pass, played by us: it writes every byte of the three pages again, unchanged,
 * with plain stores, as the unwrapper's copy loop does. It faults on a page made read-only. */
static void steam_last_pass(void)
{
    static const u32 pages[] = { 0x0041F000, 0x0046B000, 0x004A8000 };
    int i;
    u32 n;
    for (i = 0; i < 3; i++) {
        volatile u8 *page = (volatile u8 *)pages[i];
        for (n = 0; n < 4096; n++) {
            page[n] = page[n];
        }
    }
}

/* "Steam unwraps the game": the original bytes appear at the four sites, each inside a small
 * callable function. */
static void unwrap(const char *line)
{
    int corrupt = has(line, "corrupt");
    static const u8 f1_head[] = { 0xB8, 0, 0, 0, 0 };                    /* mov eax, <set per call> */
    static const u8 f2_head[] = { 0x56, 0x8B, 0x44, 0x24, 0x08 };          /* push esi; mov eax,[esp+8] */
    static const u8 f2_tail[] = { 0x5E, 0xC3 };                            /* pop esi; ret */
    static const u8 f2_bail[] = { 0xB8, 0xEE, 0xEE, 0x00, 0x00, 0x5E, 0xC3 }; /* mov eax,0xEEEE; pop esi; ret */
    static const u8 g_head[] = { 0x56, 0x8B, 0x74, 0x24, 0x08, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 }; /* push esi; mov esi,[esp+8] */
    static const u8 g_tail[] = { 0x83, 0xC4, 0x04, 0x5E, 0xC3 };          /* add esp,4; pop esi; ret */
    static const u8 free_head[] = { 0x8B, 0x44, 0x24, 0x04, 0xA3 };        /* mov eax,[esp+4]; mov [last_freed],eax */
    static const u8 free_mid[] = { 0xFF, 0x05 };                           /* inc [free_count] */
    static const u8 ret[] = { 0xC3 };
    int i;

    if (has(line, "steamrw")) {
        steam_pages(PAGE_READWRITE);
    }
    put(0x0041FEB0, f1_head, sizeof f1_head);
    put(0x0046BE5F, f2_head, sizeof f2_head);
    put(0x0046BE6E, f2_tail, sizeof f2_tail);
    put(0x0046BEB1, f2_bail, sizeof f2_bail);
    put32(0x008194E8 + 5 * 12, 0x1234);
    put(0x004A8470, g_head, sizeof g_head);
    put(0x004A8485, g_tail, sizeof g_tail);
    put(0x004A8374, g_head, sizeof g_head);
    put(0x004A8389, g_tail, sizeof g_tail);
    put(0x006FA390, free_head, sizeof free_head);
    put32(0x006FA395, (u32)&last_freed);
    put(0x006FA399, free_mid, sizeof free_mid);
    put32(0x006FA39B, (u32)&free_count);
    put(0x006FA39F, ret, sizeof ret);

    /* The place the save fix hooks, inside a small function "write one resource":
     *   005DDE20  push esi / push ebx / mov esi,[esp+0C] (the buffer) / mov ebx,[esp+10] (the object)
     *   005DDE2A  stc / std               the carry and direction flags set, as the game might have them
     *   005DDE32  mov ecx,[ebx+0C0]     <- the site: the original six bytes
     *   005DDE38  pushfd / pop [save_flags] / cld   what the flags are after it (then cleared for C)
     *   005DDE40  mov eax,ecx / pop ebx / pop esi / ret
     * It returns what the original instruction loaded, so a caller can tell that the instruction
     * still ran, with its registers intact, after our function was called in front of it, and
     * it notes the flags, which our wrapper must give back as they were (finding H-N19). */
    {
        static const u8 save_head[] = { 0x56, 0x53, 0x8B, 0x74, 0x24, 0x0C, 0x8B, 0x5C, 0x24, 0x10, 0xF9, 0xFD, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 };
        static const u8 save_site[] = { 0x8B, 0x8B, 0xC0, 0x00, 0x00, 0x00 };
        static const u8 save_flags_head[] = { 0x9C, 0x8F, 0x05 };
        static const u8 save_tail[] = { 0xFC, 0x8B, 0xC1, 0x5B, 0x5E, 0xC3 };
        static const u8 wrap_site[] = { 0x8B, 0x46, 0x14, 0x4B, 0x3B, 0xD8, 0x89, 0x4C, 0x24, 0x10, 0x0F, 0x84, 0x44, 0x02, 0x00, 0x00 };
        /* push ebx / push esi / push edi / mov esi,[esp+10h] (an object whose +14h is the string)
         * / mov ebx,[esp+18h] (where the line-breaker stands) / mov eax,[esp+14h] / sub esp,20h
         * / mov [esp+18h],eax (the line's start, where the game keeps it) / mov ecx,1234h
         * / mov eax,0DEADh (EAX holds something else before the site): 32 bytes, up to 0045A5E0 */
        static const u8 wrap_head[] = { 0x53, 0x56, 0x57, 0x8B, 0x74, 0x24, 0x10, 0x8B, 0x5C, 0x24, 0x18, 0x8B, 0x44, 0x24, 0x14,
            0x83, 0xEC, 0x20, 0x89, 0x44, 0x24, 0x18, 0xB9, 0x34, 0x12, 0x00, 0x00, 0xB8, 0xAD, 0xDE, 0x00, 0x00 };
        static const u8 jump_to[] = { 0xB8, 0, 0, 0, 0, 0xFF, 0xE0 };      /* mov eax,<fake_free> / jmp eax */
        u32 callers = has(line, "fewcallers") ? 49 : 60;
        put(0x005DDE20, save_head, sizeof save_head);
        put(0x005DDE32, save_site, sizeof save_site);
        put(0x005DDE38, save_flags_head, sizeof save_flags_head);
        put32(0x005DDE3B, (u32)&save_flags);
        put(0x005DDE3F, save_tail, sizeof save_tail);
        if (has(line, "badsave")) {
            static const u8 off[] = { 0x8A };
            put(0x005DDE33, off, 1);
        }
        /* The pretend free() the save fix calls: on to fake_free. */
        put(0x006FB7B2, jump_to, sizeof jump_to);
        put32(0x006FB7B3, (u32)fake_free);
        /* A real free() is called from very many places; the loader counts them and wants at
         * least fifty. Sixty calls that are never run stand for that (49 with "fewcallers"). */
        for (i = 0; i < (int)callers; i++) {
            u32 at = 0x00500000 + (u32)i * 5;
            static const u8 call[] = { 0xE8 };
            put(at, call, 1);
            put32(at + 1, 0x006FB7B2 - (at + 5));
        }
        /* The line-breaker's back-step, inside a small callable function (check_wrap), with its
         * three ways on: 0045A5F0 (the line progressed), 0045A785 (append the line: where the
         * guard sends a line that did not progress), 0045A834 (the original's "give up"). */
        put(0x0045A5C0, wrap_head, sizeof wrap_head);
        put(0x0045A5E0, wrap_site, sizeof wrap_site);
        if (has(line, "badwrap")) {
            static const u8 off[] = { 0x47 };
            put(0x0045A5E1, off, 1);
        }
        put_wrap_exit(0x0045A5F0, 1);
        put_wrap_exit(0x0045A785, 2);
        put_wrap_exit(0x0045A834, 3);
    }

    /* The size check: IsValidResolution(width, height), reduced to its first test.
     *   005F0C60  mov eax,[esp+4]
     *   005F0C64  cmp eax,800 / jne 005F0C7D / cmp dword [esp+8],600     <- the real bytes
     *   005F0C73  jne 005F0C79 / return 1
     *   005F0C79  return 0        005F0C7D  return 0 */
    {
        static const u8 v_head[] = { 0x8B, 0x44, 0x24, 0x04 };
        static const u8 v_tail[] = { 0x75, 0x04, 0x33, 0xC0, 0x40, 0xC3, 0x33, 0xC0, 0xC3 };
        static const u8 v_no[] = { 0x33, 0xC0, 0xC3 };
        put(0x005F0C60, v_head, sizeof v_head);
        put(0x005F0C73, v_tail, sizeof v_tail);
        put(0x005F0C7D, v_no, sizeof v_no);
        put(rl_wide.sites[0].va, rl_wide.sites[0].orig, rl_wide.sites[0].orig_len);
    }

    for (i = 0; i < (int)rl_memfix.count; i++) {
        put(rl_memfix.sites[i].va, rl_memfix.sites[i].orig, rl_memfix.sites[i].orig_len);
    }

    /* The interface: every place the scaler patches gets its original bytes, and the three
     * places it hooks get just enough code around them to be called from C.
     *   0040B8F0  (panel finished loading)  <original 7 bytes> / pop esi / ret        ecx = panel
     *   0040A680  (panel starts loading)    <original 6 bytes> / ret 4                ecx = panel, [esp+4] = name
     *   00422CA1  push edi / mov edi,[esp+8] / sub esp,3000h in three probed steps / 00422CC1 <original 7 bytes>
     *             / add esp,3000h / pop edi / ret                                     the argument = texture
     *             (the original bytes read far up the stack, so the stack is made deep first) */
    {
        static const struct rl_group *const groups[4] = { &rl_ui, &rl_uifonts, &rl_uirows, &rl_uinames };
        static const u8 stop_tail[] = { 0x5E, 0xC3 };
        static const u8 start_tail[] = { 0xC2, 0x04, 0x00 };
        /* push edi / mov edi,[esp+8] / three times: sub esp,1000h / test [esp],esp
         * (the stack is deepened a page at a time, touching each page, as Windows requires) */
        static const u8 font_head[] = { 0x57, 0x8B, 0x7C, 0x24, 0x08,
            0x81, 0xEC, 0x00, 0x10, 0x00, 0x00, 0x85, 0x24, 0x24,
            0x81, 0xEC, 0x00, 0x10, 0x00, 0x00, 0x85, 0x24, 0x24,
            0x81, 0xEC, 0x00, 0x10, 0x00, 0x00, 0x85, 0x24, 0x24 };
        static const u8 font_tail[] = { 0x81, 0xC4, 0x00, 0x30, 0x00, 0x00, 0x5F, 0xC3 };
        int g;
        for (g = 0; g < 4; g++) {
            for (i = 0; i < (int)groups[g]->count; i++) {
                put(groups[g]->sites[i].va, groups[g]->sites[i].orig, groups[g]->sites[i].orig_len);
            }
        }
        put(0x0040B8F7, stop_tail, sizeof stop_tail);
        put(0x0040A686, start_tail, sizeof start_tail);
        put(0x00422CA1, font_head, sizeof font_head);
        put(0x00422CC8, font_tail, sizeof font_tail);
    }
    if (corrupt) {
        u8 wrong = (u8)(rl_memfix.sites[3].orig[1] ^ 0x01);
        put(rl_memfix.sites[3].va + 1, &wrong, 1);
    }
    if (has(line, "steamrw")) {
        Sleep(600);                         /* the original code is visible, the pages still writable */
        steam_last_pass();                  /* faults if a loader made a page read-only meanwhile */
        steam_pages(PAGE_EXECUTE_READWRITE);
    }
    FlushInstructionCache(GetCurrentProcess(), (const void *)arena, ARENA_SIZE);
}

/* ---- A pretend panel, three controls, a manager, and two pretend fonts, laid out as the notes
 * say the game's are (see native/loader/ui.c). */
static u8 panel[0x60], manager[0x80], control[3][0x40], texture[2][0xB0];
static u32 list[3], font[2][12];
static u32 set_calls;
static u32 screen_w = 1920, screen_h = 1200;    /* 2560x1440 with the word qhd */

static void __fastcall fake_set_extent(void *self, void *unused, const int *rect)
{
    (void)unused;
    rl_copy((u8 *)self + 4, (const u8 *)rect, 16);
    set_calls++;
}

static u32 table[2];    /* a control's function table: slot 1 = set rectangle */

static void word(u8 *at, u32 value)
{
    at[0] = (u8)value; at[1] = (u8)(value >> 8); at[2] = (u8)(value >> 16); at[3] = (u8)(value >> 24);
}

static u32 read(const u8 *at)
{
    return (u32)at[0] | ((u32)at[1] << 8) | ((u32)at[2] << 16) | ((u32)at[3] << 24);
}

static void make_panel(void)
{
    static const char name0[] = "fnt_d16x16b", name1[] = "fnt_creditsa";
    u32 i;
    table[1] = (u32)fake_set_extent;
    word(panel + 0x0C, 640); word(panel + 0x10, 480);
    word(panel + 0x18, (u32)manager); word(panel + 0x20, (u32)list); word(panel + 0x24, 3);
    panel[0x44] = 2;
    manager[0x6C] = (u8)screen_w; manager[0x6D] = (u8)(screen_w >> 8);
    manager[0x6E] = (u8)screen_h; manager[0x6F] = (u8)(screen_h >> 8);
    for (i = 0; i < 3; i++) {
        list[i] = (u32)control[i];
        word(control[i], (u32)table);
        word(control[i] + 0x04, 10 + i); word(control[i] + 0x08, 20); word(control[i] + 0x0C, 100); word(control[i] + 0x10, 30);
        word(control[i] + 0x34, (u32)panel);
    }
    for (i = 0; i < 2; i++) {
        word(texture[i] + 0x38, (u32)font[i]);
        font[i][0] = 256;
        font[i][1] = 0x3E23D70A;    /* 0.16 */
        font[i][3] = 0x4023D70A;    /* 2.56 */
    }
    rl_copy(texture[0] + 0x98, (const u8 *)name0, sizeof name0);
    rl_copy(texture[1] + 0x98, (const u8 *)name1, sizeof name1);
}

/* The pretend line-breaker (0x0045A5C0): the string "abcdef", the line starting at its third
 * character. Unpatched, a step back that lands on the line's start goes on as if it had
 * progressed (in the game: for ever); with the guard the rest is taken as one line. Either way
 * EAX must hold the string's start, as the game's own first instruction leaves it. */
static void check_wrap(int guarded)
{
    static char text[8] = "abcdef";
    static u32 object[8];
    u32 got;
    object[5] = (u32)text;
    wrap_result[1] = wrap_result[2] = wrap_result[3] = 0;
    got = ((u32 (__cdecl *)(u32, u32, u32))0x0045A5C0)((u32)object, (u32)(text + 2), (u32)(text + 5));
    expect("line-breaker, a line that progressed: goes on at 0x0045A5F0", got, 1);
    expect("... one character back", wrap_result[2], (u32)(text + 4));
    expect("... EAX holds the string's start, as the game's own instruction left it", wrap_result[1], (u32)text);
    expect("... the original's store at [esp+10] still happened", wrap_result[3], 0x1234);
    wrap_result[1] = wrap_result[2] = wrap_result[3] = 0;
    got = ((u32 (__cdecl *)(u32, u32, u32))0x0045A5C0)((u32)object, (u32)(text + 2), (u32)(text + 3));
    expect(guarded ? "line-breaker, no progress: the rest is taken as one line (0x0045A785)" : "line-breaker, no progress: the unpatched code goes on (in the game, for ever)",
        got, guarded ? 2u : 1u);
    expect(guarded ? "... up to the end of the text" : "... one character back", wrap_result[2], guarded ? (u32)(text + 6) : (u32)(text + 2));
    expect("... EAX holds the string's start", wrap_result[1], (u32)text);
}

static void check_interface(int ui, int fonts)
{
    static const char layout[16] = "inventory";
    make_panel();
    say(ui ? "fakegame: expecting the interface scaler\r\n" : "fakegame: expecting the interface untouched\r\n");
    expect(ui ? "the centring width is 1280" : "the centring width is 640", read((const u8 *)0x0040AA65), ui ? 1280u : 640u);
    expect(ui ? "the mouse offset is -960" : "the mouse offset is -480", read((const u8 *)0x0040B6DA), ui ? 0xFFFFFC40u : 0xFFFFFE20u);
    expect(ui ? "item rows are 112 high" : "item rows are 56 high", read((const u8 *)0x006B4FA9), ui ? 112u : 56u);

    ((void (__fastcall *)(void *, void *, const char *))0x0040A680)(panel, 0, layout);   /* must simply return */
    ((void (__fastcall *)(void *))0x0040B8F0)(panel);
    expect(ui ? "three controls were given new rectangles" : "no control was touched", set_calls, ui ? 3u : 0u);
    expect(ui ? "a control is twice as wide" : "a control keeps its width", read(control[2] + 0x0C), ui ? 200u : 100u);
    expect(ui ? "a control is twice as far from the left" : "a control keeps its place", read(control[2] + 0x04), ui ? 24u : 12u);
    expect(ui ? "the panel is 1280 wide" : "the panel is 640 wide", read(panel + 0x0C), ui ? 1280u : 640u);
    ((void (__fastcall *)(void *))0x0040B8F0)(panel);
    expect("a second call changes nothing more", set_calls, ui ? 3u : 0u);

    ((void (__cdecl *)(void *))0x00422CA1)(texture[0]);
    ((void (__cdecl *)(void *))0x00422CA1)(texture[1]);
    expect(fonts ? "the font is twice as high" : "the font keeps its height", font[0][1], fonts ? 0x3EA3D70Au : 0x3E23D70Au);
    expect(fonts ? "its texture width doubled with it" : "its texture width is unchanged", font[0][3], fonts ? 0x40A3D70Au : 0x4023D70Au);
    ((void (__cdecl *)(void *))0x00422CA1)(texture[0]);
    expect("the same font is not scaled again", font[0][1], fonts ? 0x3EA3D70Au : 0x3E23D70Au);
    expect("the credits font is left alone", font[1][1], 0x3E23D70A);
    if (ui) {
        Sleep(5600);    /* long enough for the loader's thread to write the scaler's notes to the log */
    }
}

/* The HUD pinning (M5h): a pretend HUD laid out for 800x600, named as the game's is, with a
 * control top left, one top right, one bottom right, one from the middle of the bottom row and
 * one that reaches across. Pinned at 1920x1200, the right ones move right by 1120, the middle one
 * by 560, the lower ones down by 600, and the last is stretched; the panel then covers the screen.
 * Enlarged x2 first (the scaler, at 2560x1440): every number doubles, the 1600x1200 layout is then
 * pinned with 960 to spare across and 240 down (hud_place in native/loader/ui.c). */
static u8 hud_panel[0x60], hud_manager[0x80], hud_control[5][0x40];
static u32 hud_list[5];

static void check_hud(int pinned, int scaled)
{
    static const char name[16] = "mipc28x6";
    /* A corner control, two that go to other corners, one from the middle of the bottom row (the
     * real HUD's combat queue icon) and one that reaches across the layout (its target-arrow box). */
    static const int at[5][4] = { { 10, 10, 50, 40 }, { 700, 10, 50, 40 }, { 700, 500, 50, 40 }, { 418, 521, 32, 32 }, { 3, 129, 794, 333 } };
    /* What is read afterwards (control 5 = the panel): as laid out, pinned at 1920x1200, and enlarged
     * x2, then pinned at 2560x1440 (one table, so that the stand-in's code stays below 0x40A000). */
    static const struct { u8 control, offset; u16 laid, pinned, scaled; const char *what; } rows[] = {
        { 0, 0x04, 10, 10, 20, "HUD: the top-left control's left (it stays; x2: doubled in place)" },
        { 0, 0x0C, 50, 50, 100, "HUD: the top-left control's width (x2: doubled)" },
        { 1, 0x04, 700, 1820, 2360, "HUD: the top-right control's left (moved right; x2: 1400 + 960)" },
        { 2, 0x08, 500, 1100, 1240, "HUD: the bottom-right control's top (moved down; x2: 1000 + 240)" },
        { 2, 0x0C, 50, 50, 100, "HUD: the bottom-right control's width" },
        { 3, 0x04, 418, 978, 1316, "HUD: the middle of the bottom row, left (moved right by half; x2: 836 + 480)" },
        { 3, 0x08, 521, 1121, 1282, "HUD: ... and its top (x2: 1042 + 240)" },
        { 4, 0x04, 3, 3, 6, "HUD: the control that reaches across, left (stays)" },
        { 4, 0x0C, 794, 1914, 2548, "HUD: ... its width (stretched; x2: 1588 + 960)" },
        { 4, 0x10, 333, 933, 906, "HUD: ... its height (stretched; x2: 666 + 240)" },
        { 5, 0x0C, 800, 1920, 2560, "HUD: the panel's width (pinned: the screen's)" },
    };
    u32 i;
    table[1] = (u32)fake_set_extent;
    word(hud_panel + 0x0C, 800); word(hud_panel + 0x10, 600);
    word(hud_panel + 0x18, (u32)hud_manager); word(hud_panel + 0x20, (u32)hud_list); word(hud_panel + 0x24, 5);
    hud_panel[0x44] = 2;
    hud_manager[0x6C] = (u8)screen_w; hud_manager[0x6D] = (u8)(screen_w >> 8);
    hud_manager[0x6E] = (u8)screen_h; hud_manager[0x6F] = (u8)(screen_h >> 8);
    for (i = 0; i < 5; i++) {
        hud_list[i] = (u32)hud_control[i];
        word(hud_control[i], (u32)table);
        word(hud_control[i] + 0x04, (u32)at[i][0]); word(hud_control[i] + 0x08, (u32)at[i][1]);
        word(hud_control[i] + 0x0C, (u32)at[i][2]); word(hud_control[i] + 0x10, (u32)at[i][3]);
        word(hud_control[i] + 0x34, (u32)hud_panel);
    }
    say(scaled ? "fakegame: expecting the HUD enlarged x2, then pinned to the screen's edges\r\n"
        : pinned ? "fakegame: expecting the HUD pinned to the screen's edges\r\n" : "fakegame: expecting the HUD as laid out\r\n");
    ((void (__fastcall *)(void *, void *, const char *))0x0040A680)(hud_panel, 0, name);
    ((void (__fastcall *)(void *))0x0040B8F0)(hud_panel);
    for (i = 0; i < sizeof rows / sizeof rows[0]; i++) {
        const u8 *base = rows[i].control == 5 ? hud_panel : hud_control[rows[i].control];
        expect(rows[i].what, read(base + rows[i].offset), scaled ? rows[i].scaled : pinned ? rows[i].pinned : rows[i].laid);
    }
    if (pinned) {
        Sleep(6600);    /* long enough for the loader's thread to write the HUD's notes and "hud held" to the log */
    }
}

/* The save fix: "saves" three resources and looks at what happened to their buffers. */
static void check_savefix(const char *line)
{
    int on = has(line, "savefix"), observe = has(line, "observe");
    u8 *heap;
    u32 object[64];
    u32 i, got, error;
    if (has(line, "badsave") || (on && has(line, "fewcallers"))) {
        /* The fix was refused: its place is as the game had it (and is not called: one byte off,
         * it is not an instruction this function can run). */
        say("fakegame: expecting the save fix to stay out\r\n");
        expect("the save site is untouched", (u32)*(const u8 *)0x005DDE32, 0x8B);
        expect("nothing was freed", save_free_count, 0);
        Sleep(5600);
        return;
    }
    if (!on && !observe) {
        expect("the save site is untouched", (u32)*(const u8 *)0x005DDE32, 0x8B);
        return;
    }
    say(on ? "fakegame: expecting the save fix to free each buffer\r\n" : "fakegame: expecting the save fix to observe only\r\n");
    /* Buffers as a heap would hand them out: far from this program's image and from its stack. */
    heap = (u8 *)VirtualAlloc((void *)0x20000000, 0x10000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (heap == 0) {
        heap = (u8 *)VirtualAlloc(0, 0x10000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    }
    expect("there is memory for the pretend buffers", heap != 0, 1);
    if (heap == 0) {
        return;
    }
    for (i = 0; i < 64; i++) {
        object[i] = 0;
    }
    object[0xC0 / 4] = 0x5AFE5AFE;
    expect("the save site has been redirected", (u32)*(const u8 *)0x005DDE32, 0xE9);
    for (i = 0; i < 3; i++) {
        save_flags = 0;
        SetLastError(0x1230 + i);
        got = ((u32 (__cdecl *)(u32, u32))0x005DDE20)((u32)(heap + 0x100 * (i + 1)), (u32)object);
        error = GetLastError();     /* at once: writing to the console below may change it */
        expect("the game's own instruction still ran, with its registers", got, 0x5AFE5AFE);
        expect("the thread's last error is as the game left it, though free() changed it", error, 0x1230 + i);
        expect("the carry and direction flags are as the game had them (our wrapper restores them)", save_flags & 0x401, 0x401);
    }
    if (on) {
        expect("free was called once for each buffer", save_free_count, 3);
        expect("the last buffer was the one freed last", save_freed, (u32)(heap + 0x300));
        got = ((u32 (__cdecl *)(u32, u32))0x005DDE20)(0, (u32)object);
        expect("a null buffer is not freed", save_free_count, 3);
        got = ((u32 (__cdecl *)(u32, u32))0x005DDE20)((u32)object, (u32)object);
        expect("something on the stack is not freed", save_free_count, 3);
        (void)got;
    } else {
        expect("observing frees nothing", save_free_count, 0);
    }
    Sleep(5600);    /* long enough for the loader's thread to write its counts to the log */
}

typedef u32 (__cdecl *fn1)(u32);
typedef u32 (__cdecl *fn2)(u32, u32);

/* Never inlined: the game's own code must stay in ".text", apart from the wrapper in ".bind",
 * or its first call would not come from where the start gate looks for it. */
__declspec(noinline) static void game_main(void);

/* Steam's wrapper, played by us: it runs from ".bind", uses Windows functions the game also
 * imports, unwraps the game and jumps into it. */
__declspec(code_seg(".bind")) void Entry(void)
{
    const char *line = GetCommandLineA();   /* from ".bind": the gate must let this through */
    (void)GetVersion();
    Sleep(300);
    unwrap(line);
    if (has(line, "late")) {
        Sleep(2000);                        /* far longer than the gate waits after unwrapping (250 ms) */
    }
    if (has(line, "verylate")) {
        Sleep(12000);                       /* past WAIT_LIMIT_MS (10 s), with room for the loader's own start */
    }
    game_main();
}

__declspec(noinline) static void game_main(void)
{
    const char *line = GetCommandLineA();   /* the game's own first call: the gate holds it here */
    int corrupt = has(line, "corrupt");
    int patched = has(line, "patched");
    int wide = has(line, "wide");
    int ui = has(line, "ui");
    u32 same[16], different[16];
    u32 i;

    out = GetStdHandle((DWORD)-11);
    say("fakegame: bink says \"");
    say(BinkGetError());
    say("\"\r\n");
    for (i = 0; i < 16; i++) {
        same[i] = 0;
        different[i] = 0;
    }
    same[14] = 0x00AAAA00; same[15] = 0x00AAAA00;             /* fields 0x38 and 0x3C hold one pointer */
    different[14] = 0x00BBBB00; different[15] = 0x00CCCC00;   /* ... or two */

    if (arena[0] != 0 || bind_marker[0] != 'n') {
        failures++;
    }
    if (has(line, "qhd")) {
        screen_w = 2560;
        screen_h = 1440;
    }
    Sleep(corrupt ? 11500 : 1500);
    say(wide ? "fakegame: expecting the configured size to be accepted\r\n" : "fakegame: expecting the size check untouched\r\n");
    expect(wide ? "the size check accepts the configured size" : "the size check rejects a wide size", ((fn2)0x005F0C60)(screen_w, screen_h), wide ? 1u : 0u);
    expect(wide ? "the size check no longer accepts 800x600" : "the size check accepts 800x600", ((fn2)0x005F0C60)(800, 600), wide ? 0u : 1u);
    expect("the size check rejects a size nobody asked for", ((fn2)0x005F0C60)(1366, 768), 0);
    say(patched ? "fakegame: expecting the crash guards\r\n" : "fakegame: expecting the game untouched\r\n");

    put32(0x0041FEB1, 100);
    expect("texture count below the limit is kept", ((fn1)0x0041FEB0)(0), 100);
    put32(0x0041FEB1, 6000);
    expect(patched ? "texture count above the limit is capped at 4999" : "texture count above the limit is passed through",
        ((fn1)0x0041FEB0)(0), patched ? 4999u : 6000u);

    expect("bucket insert in range reads the table", ((fn1)0x0046BE5F)(5), 0x1234);
    expect(patched ? "bucket insert out of range takes the safe exit" : "bucket insert out of range reads past the table",
        ((fn1)0x0046BE5F)(6000), patched ? 0xEEEEu : 0u);

    if (!corrupt) {
        ((fn1)0x004A8470)((u32)same);
        expect(patched ? "grass: second free of the same buffer becomes free(0)" : "grass: same buffer is freed again",
            last_freed, patched ? 0u : 0x00AAAA00u);
        ((fn1)0x004A8470)((u32)different);
        expect("grass: a different buffer is still freed", last_freed, 0x00CCCC00);
        ((fn1)0x004A8374)((u32)same);
        expect(patched ? "triangle bin: second free of the same buffer becomes free(0)" : "triangle bin: same buffer is freed again",
            last_freed, patched ? 0u : 0x00AAAA00u);
        ((fn1)0x004A8374)((u32)different);
        expect("triangle bin: a different buffer is still freed", last_freed, 0x00CCCC00);
        expect("free was called four times", free_count, 4);
    }
    {
        /* The interface scaler (loader 11) only with the word ui: otherwise menus, fonts, rows and
         * the line-breaker stay as the game has them, whatever else is on. */
        check_interface(ui, ui);
        if (!ui) {
            expect("the line-breaker is untouched", (u32)*(const u8 *)0x0045A5E0, 0x8Bu);
        }
        if (!has(line, "badwrap")) {
            check_wrap(ui);
        }
        check_hud(has(line, "hud"), ui);
    }
    check_savefix(line);
    if (has(line, "gl") || has(line, "glbug") || has(line, "glfallback")) {
        check_gl(line);
    }
    say(failures == 0 ? "fakegame: PASS\r\n" : "fakegame: FAIL\r\n");
    ExitProcess((unsigned int)failures);
}
