/* A stand-in for the OpenGL driver, for the workaround for Intel's driver (M5g, docs/adr/0017).
 * Its glProgramStringARB behaves like Intel's: it ignores the length it is given and reads the
 * text to the first zero byte. A program counts as read correctly only when that stops exactly
 * at the length. Two pretend contexts, each with its own function, as a real driver may have. */
#include "../loader/win.h"
#include "../loader/rl.h"

static int current;         /* 0 = context A, 1 = context B */
static int fallback;        /* 1: wglGetProcAddress has nothing (the fix then asks the module) */
static u32 results[5];      /* read correctly, misread, calls in A, calls in B, calls through the export */

static int same(const char *a, const char *b)
{
    while (*a != 0 && *a == *b) {
        a++;
        b++;
    }
    return *a == *b;
}

static void read_program(int which, int len, const char *text)
{
    int n = 0;
    results[2 + which]++;
    while (text[n] != 0) {      /* like Intel's driver: the length is not looked at */
        n++;
    }
    results[n == len ? 0 : 1]++;
}

void WINAPI ProgramA(u32 target, u32 format, int len, const char *text);
void WINAPI ProgramA(u32 target, u32 format, int len, const char *text)
{
    (void)target;
    (void)format;
    read_program(0, len, text);
}

void WINAPI ProgramB(u32 target, u32 format, int len, const char *text);
void WINAPI ProgramB(u32 target, u32 format, int len, const char *text)
{
    (void)target;
    (void)format;
    read_program(1, len, text);
}

/* glProgramStringARB as the module exports it: what the fix falls back to. */
void WINAPI ProgramExport(u32 target, u32 format, int len, const char *text);
void WINAPI ProgramExport(u32 target, u32 format, int len, const char *text)
{
    (void)target;
    (void)format;
    read_program(2, len, text);
}

void WINAPI GetIntegerv(u32 name, int *value);
void WINAPI GetIntegerv(u32 name, int *value)
{
    (void)name;
    *value = -1;
}

void *WINAPI GetProc(const char *name);
void *WINAPI GetProc(const char *name)
{
    if (fallback || !same(name, "glProgramStringARB")) {
        return 0;
    }
    return current == 0 ? (void *)(u32)ProgramA : (void *)(u32)ProgramB;
}

void WINAPI MakeCurrent(int context);
void WINAPI MakeCurrent(int context)
{
    current = context;
}

void WINAPI Mode(int no_wgl);
void WINAPI Mode(int no_wgl)
{
    fallback = no_wgl;
}

void WINAPI Results(u32 *out);
void WINAPI Results(u32 *out)
{
    int i;
    for (i = 0; i < 5; i++) {
        out[i] = results[i];
    }
}

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved);
BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)module;
    (void)reason;
    (void)reserved;
    return 1;
}
