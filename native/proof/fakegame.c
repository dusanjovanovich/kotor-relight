/* fakegame.exe: a 32-bit program that, like the game, loads a DLL through its import table.
 * From milestone M3 it grows into the stand-in "game" that patches are tried on under Wine or a VM. */
#include "proof.h"

__declspec(dllimport) int __cdecl RelightProofAnswer(void);
/* Forwarded by the proxy to kernel32.GetTickCount. It takes no arguments, so the two calling
 * conventions are the same; the import library names it without the stdcall suffix. */
__declspec(dllimport) DWORD __cdecl RelightProofTick(void);

void __cdecl Entry(void)
{
    static const char ok[] = "fakegame: proxy answered 42\r\n";
    static const char bad[] = "fakegame: proxy gave a wrong answer\r\n";
    DWORD written;
    int good = RelightProofAnswer() == 42;
    (void)RelightProofTick();
    WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), good ? ok : bad, good ? sizeof ok - 1 : sizeof bad - 1, &written, 0);
    ExitProcess(good ? 0 : 1);
}
