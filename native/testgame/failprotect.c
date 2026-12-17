/* failprotect.c: for one test loader only, binkw32-test-failprotect.dll (eng/native.ps1). Never in
 * the shipped binkw32.dll, nor in the other test loaders.
 *
 * It stands in for VirtualProtect in apply.c, where the loader writes one import slot at a time
 * (write_slot: the start gate's slots in the game, the graphics fix's slot for the workaround for
 * Intel's driver). eng/native.ps1 compiles apply.c a second time with
 * -DVirtualProtect=rl_test_VirtualProtect, so its calls go through the pointer below; nothing in
 * native/loader changes. Every 4-byte request for a protection that cannot write fails;
 * everything else goes on to Windows' own VirtualProtect. In the stand-in that is only the putting
 * back of a slot's page: write_code's 4-byte patches lie in the stand-in's writable arena, so their
 * put-back asks for a protection that can write (on a page that cannot, they would be refused too).
 * That is the failed restore eng/loader-run.ps1 needs: the slot is written, its page stays
 * writable, and the loader must say so in its log and go on (gate.c, k1dc.c; finding H-N3).
 * Built with clang only (an asm label names the import pointer): native/CMakeLists.txt builds
 * none of the stand-in game. */
#include "../loader/win.h"

static int writes(DWORD protect)
{
    DWORD kind = protect & 0xFF;
    return kind == 0x04 || kind == 0x08 || kind == 0x40 || kind == 0x80;   /* READWRITE, WRITECOPY, EXECUTE_READWRITE, EXECUTE_WRITECOPY */
}

static BOOL WINAPI refuse_slot_restore(void *address, DWORD size, DWORD protect, DWORD *old)
{
    if (size == 4 && !writes(protect)) {
        SetLastError(87);   /* ERROR_INVALID_PARAMETER, as Windows says it */
        return 0;
    }
    return VirtualProtect(address, size, protect, old);
}

/* What the renamed import in apply.c reads: the address of the function above. */
BOOL (WINAPI *const rl_test_virtual_protect)(void *, DWORD, DWORD, DWORD *) __asm__("__imp__rl_test_VirtualProtect@16") = refuse_slot_restore;
