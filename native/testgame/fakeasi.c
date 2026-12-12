/* A stand-in for the graphics fix: when loaded it leaves a file behind, so the test can tell
 * whether the loader loaded it. Synchro's real file is never run in tests. */
#include "../loader/win.h"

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
