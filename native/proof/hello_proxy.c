/* hello-proxy.dll: the smallest possible stand-in for a proxy DLL.
 * It exports one function of its own and forwards a second one to another DLL (see hello_proxy.def),
 * which is exactly how the real proxy will pass the game's video calls on to the original library. */
#include "proof.h"

BOOL WINAPI DllEntry(HANDLE module, DWORD reason, void *reserved)
{
    (void)module;
    (void)reason;
    (void)reserved;
    return 1;
}

int __cdecl RelightProofAnswer(void)
{
    return 42;
}
