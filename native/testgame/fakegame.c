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
 *         wide      expects the size check to accept 1920x1200 and no longer 800x600
 *         late      the game's first call comes long after unwrapping: the gate is missed
 * Exit code: number of failed expectations. */
#include "../loader/win.h"
#include "../loader/rl.h"

IMPORT HANDLE WINAPI GetStdHandle(DWORD which);
IMPORT void WINAPI ExitProcess(unsigned int code);
IMPORT char *WINAPI GetCommandLineA(void);
IMPORT DWORD WINAPI GetVersion(void);
IMPORT const char *WINAPI BinkGetError(void);

/* The arena: writable, executable memory inside the image that covers every address used below.
 * Its size is chosen so the whole image is exactly 0x4C3000 (eng/native.ps1 checks). */
#define ARENA_SIZE 0x4BE000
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

static void expect(const char *what, u32 got, u32 want)
{
    say(got == want ? "  ok    " : "  FAIL  ");
    say(what);
    say("\r\n");
    if (got != want) {
        failures++;
    }
}

static int has(const char *text, const char *word)
{
    u32 i, j;
    for (i = 0; text[i] != 0; i++) {
        for (j = 0; word[j] != 0 && text[i + j] == word[j]; j++) {
        }
        if (word[j] == 0) {
            return 1;
        }
    }
    return 0;
}

/* "Steam unwraps the game": the original bytes appear at the four sites, each inside a small
 * callable function. */
static void unwrap(int corrupt)
{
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
    if (corrupt) {
        u8 wrong = (u8)(rl_memfix.sites[3].orig[1] ^ 0x01);
        put(rl_memfix.sites[3].va + 1, &wrong, 1);
    }
    FlushInstructionCache(GetCurrentProcess(), (const void *)arena, ARENA_SIZE);
}

typedef u32 (__cdecl *fn1)(u32);
typedef u32 (__cdecl *fn2)(u32, u32);

static void game_main(void);

/* Steam's wrapper, played by us: it runs from ".bind", uses Windows functions the game also
 * imports, unwraps the game and jumps into it. */
__declspec(code_seg(".bind")) void Entry(void)
{
    const char *line = GetCommandLineA();   /* from ".bind": the gate must let this through */
    (void)GetVersion();
    Sleep(300);
    unwrap(has(line, "corrupt"));
    if (has(line, "late")) {
        Sleep(700);                         /* longer than the gate waits after unwrapping */
    }
    game_main();
}

static void game_main(void)
{
    const char *line = GetCommandLineA();   /* the game's own first call: the gate holds it here */
    int corrupt = has(line, "corrupt");
    int patched = has(line, "patched");
    int wide = has(line, "wide");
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
    Sleep(corrupt ? 11500 : 1500);
    say(wide ? "fakegame: expecting 1920x1200 to be accepted\r\n" : "fakegame: expecting the size check untouched\r\n");
    expect(wide ? "the size check accepts 1920x1200" : "the size check rejects 1920x1200", ((fn2)0x005F0C60)(1920, 1200), wide ? 1u : 0u);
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
    say(failures == 0 ? "fakegame: PASS\r\n" : "fakegame: FAIL\r\n");
    ExitProcess((unsigned int)failures);
}
