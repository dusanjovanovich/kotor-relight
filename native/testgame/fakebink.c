/* A stand-in for the game's own video library, so the proxy has something to forward to.
 * fakebink.def exports the real library's 85 names; only BinkGetError does anything. Every other
 * name points at the stub below with the same number of argument bytes (the @N of its name), so
 * a call to one would still leave the stack as the caller expects. */
#include "../loader/win.h"

const char *WINAPI BinkGetError(void)
{
    return "forwarded to the original";
}

int WINAPI RelightStub0(void);
int WINAPI RelightStub0(void)
{
    return 0;
}

/* A struct of N/4 ints passed by value takes exactly N bytes of stack, and the stub cleans them up. */
#define RELIGHT_STUB(bytes)                                     \
    struct relight_args##bytes                                  \
    {                                                           \
        int v[(bytes) / 4];                                     \
    };                                                          \
    int WINAPI RelightStub##bytes(struct relight_args##bytes a); \
    int WINAPI RelightStub##bytes(struct relight_args##bytes a)  \
    {                                                           \
        (void)a;                                                \
        return 0;                                               \
    }

RELIGHT_STUB(4)
RELIGHT_STUB(8)
RELIGHT_STUB(12)
RELIGHT_STUB(16)
RELIGHT_STUB(20)
RELIGHT_STUB(28)
RELIGHT_STUB(44)
RELIGHT_STUB(48)
RELIGHT_STUB(52)
RELIGHT_STUB(56)
RELIGHT_STUB(60)

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)module;
    (void)reason;
    (void)reserved;
    return 1;
}
