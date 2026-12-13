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

static int site_is_stock(const struct rl_site *site)
{
    return readable(site->va, site->orig_len) && rl_equal((const u8 *)site->va, site->orig, site->orig_len);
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

/* Writes len bytes over game code and checks they arrived. */
static int write_code(u32 va, const u8 *bytes, u32 len)
{
    DWORD old, ignored;
    if (!VirtualProtect((void *)va, len, PAGE_EXECUTE_READWRITE, &old)) {
        return 0;
    }
    rl_copy((u8 *)va, bytes, len);
    /* Put the page's protection back. Game code must stay executable whatever we were told it
     * was before, so anything else, or a failed restore, becomes "read and execute". */
    if ((old != PAGE_EXECUTE_READ && old != PAGE_EXECUTE_READWRITE) || !VirtualProtect((void *)va, len, old, &ignored)) {
        VirtualProtect((void *)va, len, PAGE_EXECUTE_READ, &ignored);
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
    for (i = 0; i < group->count; i++) {
        if (!write_code(group->sites[i].va, patches[i].bytes, patches[i].len)) {
            break;
        }
        written++;
    }
    if (written != group->count) {
        int restored = 1;
        u32 n;
        log_text(group->name);
        log_text(" not applied: write failed at 0x");
        log_hex(group->sites[written].va, 8);
        for (n = written + 1; n-- > 0;) {
            const struct rl_site *site = &group->sites[n];
            if (!site_is_stock(site) && !write_code(site->va, site->orig, site->orig_len)) {
                restored = 0;
            }
        }
        log_text(restored ? "; original code put back\r\n" : "; ORIGINAL CODE NOT FULLY PUT BACK\r\n");
        /* The stub page is left in place on purpose: if a jump could not be removed it must
         * still lead somewhere valid. */
        return 0;
    }
    return 1;
}
