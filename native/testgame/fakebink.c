/* A stand-in for the game's own video library, so the proxy has something to forward to. */
#include "../loader/win.h"

const char *WINAPI BinkGetError(void)
{
    return "forwarded to the original";
}

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)module;
    (void)reason;
    (void)reserved;
    return 1;
}
