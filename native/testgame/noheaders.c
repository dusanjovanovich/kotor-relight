/* noheaders.c: for one test loader only, binkw32-test-noheaders.dll (eng/native.ps1). Never in the
 * shipped binkw32.dll, nor in the other test loaders.
 *
 * It stands in for VirtualQuery in apply.c, where the loader asks whether memory may be read
 * (accessible, readable). eng/native.ps1 compiles apply.c a second time with
 * -DVirtualQuery=rl_test_VirtualQuery, so its calls go through the pointer below; nothing in
 * native/loader changes. It answers as Windows does, except that the game's first page (its
 * headers, 0x00400000 to 0x00401000) is reported as "no access". The page itself is never changed:
 * Windows reads it too while a process starts and at every thread start, and a page that really
 * could not be read would end the process there. That is the refusal eng/loader-run.ps1 needs:
 * "stopped: this is not the Steam game Relight knows (headers not readable)".
 * Built with clang only (an asm label names the import pointer): native/CMakeLists.txt builds
 * none of the stand-in game. */
#include "../loader/win.h"

static DWORD WINAPI headers_unreadable(const void *address, struct rl_memory_info *info, DWORD size)
{
    DWORD got = VirtualQuery(address, info, size);
    if (got != 0 && (DWORD)address >= 0x00400000 && (DWORD)address < 0x00401000) {
        info->protect = PAGE_NOACCESS;
    }
    return got;
}

/* What the renamed import in apply.c reads: the address of the function above. */
DWORD (WINAPI *const rl_test_virtual_query)(const void *, struct rl_memory_info *, DWORD) __asm__("__imp__rl_test_VirtualQuery@12") = headers_unreadable;
