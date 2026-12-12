/* Declarations for the toolchain proof. No C runtime and no Windows SDK headers are used here,
 * so the same files build with clang on macOS and with Microsoft's compiler in CI. */
#ifndef RELIGHT_PROOF_H
#define RELIGHT_PROOF_H

#define WINAPI __stdcall
typedef void *HANDLE;
typedef unsigned long DWORD;
typedef int BOOL;

__declspec(dllimport) HANDLE WINAPI GetStdHandle(DWORD which);
__declspec(dllimport) BOOL WINAPI WriteFile(HANDLE file, const void *buffer, DWORD count, DWORD *written, void *overlapped);
__declspec(dllimport) void WINAPI ExitProcess(unsigned int code);

#define STD_OUTPUT_HANDLE ((DWORD)-11)

#endif
