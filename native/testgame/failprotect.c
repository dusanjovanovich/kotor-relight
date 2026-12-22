/* failprotect.c: for three test loaders only (eng/native.ps1), never in the shipped binkw32.dll nor in the other
 * test loaders. It stands in for VirtualProtect in apply.c: eng/native.ps1 compiles apply.c again with
 * -DVirtualProtect=rl_test_VirtualProtect, so its calls go through the pointer below; nothing in native/loader
 * changes. What it refuses is chosen when it is compiled, never at run time:
 *
 *   (no define)        binkw32-test-failprotect.dll. Every 4-byte request for a protection that cannot write
 *                      fails: the putting back of an import slot's page (write_slot: the start gate's slots in the
 *                      game, the graphics fix's slot for the workaround for Intel's driver). The slot is written,
 *                      its page stays writable, and the loader must say so and go on (gate.c, k1dc.c; H-N3).
 *   RL_FAIL_CODE       binkw32-test-failcode.dll. write_code asks twice for each piece of game code it patches:
 *                      first for write, then to put the protection back. In the stand-in both calls are the same
 *                      (its ".game" section is execute, read and write, so the put-back asks for that again). The
 *                      second of two such calls in a row is refused; whatever comes next for that piece goes
 *                      through. The loader must log the page, leave it writable and go on (M14/N1, N2; open
 *                      item 1.5). Loader 13 then asked for "read and execute", which took write away from a page
 *                      the stand-in writes to.
 *   RL_FAIL_WRITE      binkw32-test-failwrite.dll. The request for write at 0x004A847C, the third of the four
 *                      crash guards, is refused, so the group stops there and the two guards already written are
 *                      put back (apply_group; M14/N2). The protection of the first guard's page is then refused
 *                      once more, when that rollback puts it back (the fourth request there: the patch, its
 *                      put-back, the rollback's write, its put-back), so the page must stay writable on the
 *                      rollback path too (native review, M15). The stand-in's page is execute, read and write; a
 *                      page that is only read and write, as while Steam unwraps, is the host tests' case.
 *
 * Built with clang only (an asm label names the import pointer): native/CMakeLists.txt builds none of the stand-in
 * game. */
#include "../loader/win.h"

#if !defined(RL_FAIL_CODE)
static int writes(DWORD protect)
{
    DWORD kind = protect & 0xFF;
    return kind == 0x04 || kind == 0x08 || kind == 0x40 || kind == 0x80;   /* READWRITE, WRITECOPY, EXECUTE_READWRITE, EXECUTE_WRITECOPY */
}
#endif

#if defined(RL_FAIL_CODE) || defined(RL_FAIL_WRITE)
/* A piece of the stand-in's code: not a 4-byte slot, not a whole page (a stub or a thunk), inside its image. */
static int game_code(void *address, DWORD size)
{
    unsigned long at = (unsigned long)address;
    return size != 4 && size < 4096 && at >= 0x00400000ul && at < 0x008C3000ul;
}
#endif

#if defined(RL_FAIL_CODE)
static void *last_at;           /* the last piece of code given what it asked for */
static DWORD last_size, last_protect;

static BOOL WINAPI refuse(void *address, DWORD size, DWORD protect, DWORD *old)
{
    if (game_code(address, size)) {
        if (last_at == address && last_size == size && last_protect == protect) {
            last_at = 0;        /* the put-back: refused once, whatever comes next goes through */
            SetLastError(87);   /* ERROR_INVALID_PARAMETER, as Windows says it */
            return 0;
        }
        last_at = address;
        last_size = size;
        last_protect = protect;
    }
    return VirtualProtect(address, size, protect, old);
}
#elif defined(RL_FAIL_WRITE)
static int asked_first_guard;   /* requests at the first guard so far */

static BOOL WINAPI refuse(void *address, DWORD size, DWORD protect, DWORD *old)
{
    if (game_code(address, size) && writes(protect) && (unsigned long)address == 0x004A847Cul) {
        SetLastError(87);
        return 0;
    }
    if (game_code(address, size) && (unsigned long)address == 0x0041FEB5ul && ++asked_first_guard == 4) {
        SetLastError(87);
        return 0;
    }
    return VirtualProtect(address, size, protect, old);
}
#else
static BOOL WINAPI refuse(void *address, DWORD size, DWORD protect, DWORD *old)
{
    if (size == 4 && !writes(protect)) {
        SetLastError(87);
        return 0;
    }
    return VirtualProtect(address, size, protect, old);
}
#endif

/* What the renamed import in apply.c reads: the address of the function above. */
BOOL (WINAPI *const rl_test_virtual_protect)(void *, DWORD, DWORD, DWORD *) __asm__("__imp__rl_test_VirtualProtect@16") = refuse;
