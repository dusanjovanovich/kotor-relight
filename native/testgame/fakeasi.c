/* A stand-in for the graphics fix: when loaded it leaves a file behind, so the test can tell
 * whether the loader loaded it. Synchro's real file is never run in tests.
 *
 * For the workaround for Intel's driver (M5g, docs/adr/0017) it also does what the real fix does
 * when the game sets up its renderer: through its own import of GetProcAddress (the slot the
 * loader points at its workaround) it finds wglGetProcAddress in the GL module, asks it for
 * glProgramStringARB, and hands over its programs with a length and no zero byte, each followed
 * by leftover bytes. The stand-in game calls FakeAsiInstall after the start gate, as the real
 * fix's install comes seconds after it was loaded. */
#include "../loader/win.h"
#include "../loader/rl.h"

IMPORT void *WINAPI GetProcAddress(HANDLE module, const char *name);

typedef void *(WINAPI *wgl_fn)(const char *name);
typedef void (WINAPI *progstr_fn)(u32 target, u32 format, int len, const char *text);
typedef void (WINAPI *current_fn)(int context);
typedef void (WINAPI *integerv_fn)(u32 name, int *value);

static const char program[] = "!!ARBfp1.0\nTEMP t;\nMOV t, fragment.color;\nMOV result.color, t;\nEND\n";

/* Hands over `count` programs: the bytes, no zero byte, then leftover bytes, then a zero. */
static void compile(progstr_fn f, int count)
{
    int i;
    u32 len = sizeof program - 1;
    for (i = 0; i < count; i++) {
        char *heap = (char *)VirtualAlloc(0, len + 16, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        u32 n;
        if (heap == 0) {
            return;
        }
        for (n = 0; n < len; n++) {
            heap[n] = program[n];
        }
        for (n = 0; n < 11; n++) {
            heap[len + n] = "sTerminated"[n];
        }
        f(0x8804u, 0x8875u, (int)len, heap);
        VirtualFree(heap, 0, MEM_RELEASE);
    }
}

/* Returns 0 when everything was found and handed over; otherwise the step that failed. */
__declspec(dllexport) int __cdecl FakeAsiInstall(HANDLE gl);
__declspec(dllexport) int __cdecl FakeAsiInstall(HANDLE gl)
{
    integerv_fn integerv = (integerv_fn)(u32)GetProcAddress(gl, "glGetIntegerv");
    wgl_fn wgl = (wgl_fn)(u32)GetProcAddress(gl, "wglGetProcAddress");
    current_fn make_current = (current_fn)(u32)GetProcAddress(gl, "FakeGlMakeCurrent");
    progstr_fn f;
    u32 p;
    int value = 0;
    if (integerv == 0 || wgl == 0 || make_current == 0) {
        return 1;
    }
    integerv(0x864B, &value);
    /* Context A, then B, then A again, all through the one function the fix was given: the
     * workaround must reach the function of the context that is current at each call. */
    make_current(0);
    p = (u32)wgl("glProgramStringARB");
    if (p <= 3 || p == 0xFFFFFFFFu) {
        p = (u32)GetProcAddress(gl, "glProgramStringARB");     /* the fix's fallback */
    }
    if (p == 0) {
        return 2;
    }
    f = (progstr_fn)p;
    compile(f, 10);
    make_current(1);
    compile(f, 10);
    make_current(0);
    compile(f, 10);
    return 0;
}

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)module;
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        HANDLE file = CreateFileW(L"fake-asi-loaded.txt", GENERIC_WRITE, 0, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
        if (file != INVALID_HANDLE_VALUE) {
            CloseHandle(file);
        }
    }
    return 1;
}
