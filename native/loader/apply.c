/* Applying a group of patches to the game's code: all of its sites or none. */
#include "loader.h"

/* ------------------------------------------------------------------ patching */

/* May len bytes at va be read (and, if asked, written)? Leaves the thread's "last error" as it
 * found it: this is also called in the middle of the game's own functions. */
int accessible(u32 va, u32 len, int to_write)
{
    struct rl_memory_info info;
    DWORD error = GetLastError();
    int ok = 0;
    if (va + len >= va && VirtualQuery((const void *)va, &info, sizeof info) != 0
        && info.state == MEM_COMMIT && (info.protect & (PAGE_NOACCESS | PAGE_GUARD)) == 0
        && (u32)info.base + info.region_size >= va + len) {
        DWORD kind = info.protect & 0xFF;
        ok = !to_write || kind == PAGE_READWRITE || kind == PAGE_WRITECOPY || kind == PAGE_EXECUTE_READWRITE || kind == PAGE_EXECUTE_WRITECOPY;
    }
    SetLastError(error);
    return ok;
}

int readable(u32 va, u32 len)
{
    return accessible(va, len, 0);
}

/* For rl_write_slot (patches.c): the protection of the four bytes of a slot. */
static int protect_slot(void *at, u32 protect, u32 *old)
{
    DWORD was = 0;
    if (!VirtualProtect(at, 4, protect, &was)) {
        return 0;
    }
    *old = was;
    return 1;
}

/* Writes one import slot: in the game for the start gate (gate.c), in the graphics fix for the
 * workaround (k1dc.c). The page keeps whatever it could do before while it is written (H-N3), and
 * a protection that could not be put back is reported, not ignored: RL_SLOT_* (rl.h). Leaves the
 * thread's "last error" as it found it: the gate's slots are put back on the game's own thread. */
int write_slot(volatile u32 *slot, u32 value)
{
    struct rl_memory_info info;
    DWORD error = GetLastError();
    int result = RL_SLOT_NOT_WRITTEN;
    if (VirtualQuery((const void *)slot, &info, sizeof info) != 0 && info.state == MEM_COMMIT) {
        result = rl_write_slot(slot, value, info.protect, protect_slot);
    }
    SetLastError(error);
    return result;
}

/* A page of generated code, made executable: the few bytes through which a function of the game
 * is called (interface.c, save.c). build lays `bytes` bytes of code in it. Returns the page's
 * address, or 0 when there is no memory or it cannot be made executable. */
u32 make_thunk(void (*build)(u8 *buf), u32 bytes)
{
    u8 *page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    DWORD old;
    if (page == 0) {
        return 0;
    }
    build(page);
    if (!VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old)) {
        VirtualFree(page, 0, MEM_RELEASE);
        return 0;
    }
    FlushInstructionCache(GetCurrentProcess(), page, bytes);
    return (u32)page;
}

static int site_is_stock(const struct rl_site *site)
{
    return readable(site->va, site->orig_len) && rl_equal((const u8 *)site->va, site->orig, site->orig_len);
}

/* Is every page that len bytes at va span executable, i.e. has Steam finished unwrapping it?
 * (rl_code_settled; M5f crash 1.) Leaves the thread's "last error" as it found it. */
static int code_settled(u32 va, u32 len)
{
    struct rl_memory_info info;
    DWORD error = GetLastError();
    u32 at = va, end = va + len;
    int ok = len != 0 && end > va;
    while (ok && at < end) {
        ok = VirtualQuery((const void *)at, &info, sizeof info) != 0 && info.state == MEM_COMMIT
            && rl_code_settled(info.protect);
        at = (at & ~0xFFFu) + 0x1000;
    }
    SetLastError(error);
    return ok;
}

/* Ready for a patch: every site holds the expected code AND sits on a page Steam has finished
 * with. The expected code alone is not enough: Steam's last pass still writes over pages that
 * already hold it (the rc.5 dumps). */
int group_is_ready(const struct rl_group *group)
{
    u32 i;
    if (!group_is_stock(group)) {
        return 0;
    }
    for (i = 0; i < group->count; i++) {
        if (!code_settled(group->sites[i].va, group->sites[i].orig_len)) {
            return 0;
        }
    }
    return 1;
}

int group_is_stock(const struct rl_group *group)
{
    u32 i;
    for (i = 0; i < group->count; i++) {
        if (!site_is_stock(&group->sites[i])) {
            return 0;
        }
    }
    return 1;
}

/* For rl_protect_back (patches.c): the protection of len bytes of game code. A refusal keeps
 * Windows' reason for the log. */
static DWORD protect_error;

static int protect_code(void *at, u32 len, u32 protect, u32 *old)
{
    DWORD was = 0;
    if (!VirtualProtect(at, len, protect, &was)) {
        protect_error = GetLastError();
        return 0;
    }
    *old = was;
    return 1;
}

/* Writes len bytes over game code and checks they arrived. Never on a page Steam is still
 * unwrapping (not executable yet): that write would be undone or, worse, the page put back
 * read-only under Steam's feet (M5f crash 1). Page by page, because VirtualProtect reports only
 * the first page's old protection (H-N4). putting_back: the original bytes after a failed group.
 * name: the group's, for the log. */
static int write_code(u32 va, const u8 *bytes, u32 len, int putting_back, const char *name)
{
    u32 at = va, end = va + len;
    /* Putting the original back after a failed group is always allowed: it must not leave half a
     * group in place because a page changed in between (M5f native review). */
    if (!putting_back && !code_settled(va, len)) {
        return 0;
    }
    while (at < end) {
        u32 next = (at & ~0xFFFu) + 0x1000;
        u32 chunk = (next < end ? next : end) - at;
        DWORD old;
        int back;
        if (!VirtualProtect((void *)at, chunk, PAGE_EXECUTE_READWRITE, &old)) {
            return 0;
        }
        rl_copy((u8 *)at, bytes + (at - va), chunk);
        /* Put the page's protection back (rl_protect_after); a refused restore becomes "read and
         * execute", because game code must stay executable. When Windows refuses that too, the page
         * stays writable: the bytes are in all the same, and the log says so (M13/ERR-001). */
        back = rl_protect_back((void *)at, chunk, old, protect_code);
        if (back != RL_BACK_AS_BEFORE) {
            /* Not begun with the group's name: the tool takes the first line that begins with it
             * for the group's result (Verifier's Note). */
            log_text("code page 0x");
            log_hex(at & ~0xFFFu, 8);
            log_text(" (");
            log_text(name);
            log_text(back == RL_BACK_READ_EXECUTE ? "): the protection could not be put back; it is read and execute now (error "
                                                  : "): the protection could not be put back; it stays writable (error ");
            log_number(protect_error);
            log_text(")\r\n");
        }
        at += chunk;
    }
    FlushInstructionCache(GetCurrentProcess(), (const void *)va, len);
    return rl_equal((const u8 *)va, bytes, len);
}

void log_bad_sites(const struct rl_group *group)
{
    u32 i;
    for (i = 0; i < group->count; i++) {
        const struct rl_site *site = &group->sites[i];
        if (!site_is_stock(site)) {
            log_text("  0x");
            log_hex(site->va, 8);
            if (readable(site->va, site->orig_len)) {
                log_text(" holds ");
                log_bytes((const u8 *)site->va, site->orig_len);
            } else {
                log_text(" is not readable");
            }
            log_text("\r\n");
        }
    }
}

/* Applies one group: every site of it, or none. Returns 1 when it is in. The caller logs success;
 * failure is logged here, starting with "<name> not applied: ". */
int apply_group(const struct rl_group *group, const struct rl_values *values)
{
    struct rl_patch patches[RL_GROUP_MAX];
    u8 *page = 0;
    DWORD old;
    u32 used, i, written = 0;
    int needs_stubs = 0;

    for (i = 0; i < group->count; i++) {
        needs_stubs |= group->sites[i].kind != RL_INPLACE;
    }
    if (needs_stubs) {
        page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (page == 0) {
            log_text(group->name);
            log_text(" not applied: no memory for the stubs\r\n");
            return 0;
        }
    }
    used = rl_build_group(group, values, page, page == 0 ? 0 : 4096, (u32)page, patches);
    if (used == RL_BUILD_FAILED || (page != 0 && !VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old))) {
        if (page != 0) {
            VirtualFree(page, 0, MEM_RELEASE);
        }
        log_text(group->name);
        log_text(" not applied: could not prepare the patch\r\n");
        return 0;
    }
    if (page != 0) {
        FlushInstructionCache(GetCurrentProcess(), page, used);
    }

    /* Last look before writing, then every site. If any write fails, the ones already made are
     * put back, so the game is never left with part of a group. */
    if (!group_is_stock(group)) {
        if (page != 0) {
            VirtualFree(page, 0, MEM_RELEASE);
        }
        log_text(group->name);
        log_text(" not applied: these places do not hold the expected code:\r\n");
        log_bad_sites(group);
        return 0;
    }
    if (!group_is_ready(group)) {
        if (page != 0) {
            VirtualFree(page, 0, MEM_RELEASE);
        }
        log_text(group->name);
        log_text(" not applied: Steam is still unwrapping the game's code\r\n");
        return 0;
    }
    for (i = 0; i < group->count; i++) {
        if (!write_code(group->sites[i].va, patches[i].bytes, patches[i].len, 0, group->name)) {
            break;
        }
        written++;
    }
    if (written != group->count) {
        int restored = 1;
        u32 n;
        /* A whole line before anything is put back: if putting back ends the game, the log still
         * names the group and the site. It does not begin with the group's name, so the tool still
         * takes the line after the put-back, as loader 12 wrote it, for the group's result. A page
         * whose protection cannot be put back has a line of its own (write_code), which lands
         * between the two, never inside one. */
        log_text("putting back ");
        log_text(group->name);
        log_text(" after a failed write at 0x");
        log_hex(group->sites[written].va, 8);
        log_text("\r\n");
        for (n = written + 1; n-- > 0;) {
            const struct rl_site *site = &group->sites[n];
            if (!site_is_stock(site) && !write_code(site->va, site->orig, site->orig_len, 1, group->name)) {
                restored = 0;
            }
        }
        log_text(group->name);
        log_text(" not applied: write failed at 0x");
        log_hex(group->sites[written].va, 8);
        log_text(restored ? "; original code put back\r\n" : "; ORIGINAL CODE NOT FULLY PUT BACK\r\n");
        /* The stub page is left in place on purpose: if a jump could not be removed it must
         * still lead somewhere valid. */
        return 0;
    }
    return 1;
}
