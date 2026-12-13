/* The few Windows declarations the loader needs, written out by hand. No Windows SDK and no C
 * runtime are used, so the same sources build with clang on macOS and with Microsoft's compiler
 * in CI, and the DLL's only dependency is kernel32.dll (checked by eng/native.ps1). */
#ifndef RELIGHT_WIN_H
#define RELIGHT_WIN_H

#define WINAPI __stdcall
typedef void *HANDLE;
typedef unsigned long DWORD;
typedef int BOOL;
typedef unsigned short WCHAR;

#define IMPORT __declspec(dllimport)

IMPORT HANDLE WINAPI CreateThread(void *security, DWORD stack, DWORD (WINAPI *start)(void *), void *arg, DWORD flags, DWORD *id);
IMPORT BOOL WINAPI CloseHandle(HANDLE handle);
IMPORT DWORD WINAPI GetModuleFileNameW(HANDLE module, WCHAR *buffer, DWORD size);
IMPORT HANDLE WINAPI GetModuleHandleW(const WCHAR *name);
IMPORT HANDLE WINAPI CreateFileW(const WCHAR *path, DWORD access, DWORD share, void *security, DWORD creation, DWORD flags, HANDLE template_file);
IMPORT BOOL WINAPI ReadFile(HANDLE file, void *buffer, DWORD count, DWORD *done, void *overlapped);
IMPORT BOOL WINAPI WriteFile(HANDLE file, const void *buffer, DWORD count, DWORD *done, void *overlapped);
IMPORT HANDLE WINAPI LoadLibraryW(const WCHAR *path);
IMPORT void *WINAPI VirtualAlloc(void *address, DWORD size, DWORD type, DWORD protect);
IMPORT BOOL WINAPI VirtualFree(void *address, DWORD size, DWORD type);
IMPORT BOOL WINAPI VirtualProtect(void *address, DWORD size, DWORD protect, DWORD *old);
IMPORT BOOL WINAPI FlushInstructionCache(HANDLE process, const void *address, DWORD size);
IMPORT HANDLE WINAPI GetCurrentProcess(void);
IMPORT void WINAPI Sleep(DWORD milliseconds);
IMPORT DWORD WINAPI GetTickCount(void);
IMPORT DWORD WINAPI GetCurrentThreadId(void);
IMPORT DWORD WINAPI GetLastError(void);
IMPORT void WINAPI SetLastError(DWORD error);

/* The 32-bit layout of MEMORY_BASIC_INFORMATION. */
struct rl_memory_info {
    void *base;
    void *allocation_base;
    DWORD allocation_protect;
    DWORD region_size;
    DWORD state;
    DWORD protect;
    DWORD type;
};
IMPORT DWORD WINAPI VirtualQuery(const void *address, struct rl_memory_info *info, DWORD size);

#define INVALID_HANDLE_VALUE ((HANDLE)(long)-1)
#define GENERIC_READ 0x80000000UL
#define GENERIC_WRITE 0x40000000UL
#define FILE_SHARE_READ 1
#define FILE_SHARE_WRITE 2
#define ERROR_FILE_NOT_FOUND 2
#define ERROR_PATH_NOT_FOUND 3
#define OPEN_EXISTING 3
#define CREATE_ALWAYS 2
#define FILE_ATTRIBUTE_NORMAL 0x80
#define MEM_COMMIT 0x1000
#define MEM_RESERVE 0x2000
#define MEM_RELEASE 0x8000
#define PAGE_NOACCESS 0x01
#define PAGE_READWRITE 0x04
#define PAGE_WRITECOPY 0x08
#define PAGE_EXECUTE_WRITECOPY 0x80
#define PAGE_EXECUTE_READ 0x20
#define PAGE_EXECUTE_READWRITE 0x40
#define PAGE_GUARD 0x100
#define DLL_PROCESS_ATTACH 1
#define DLL_PROCESS_DETACH 0

#endif
