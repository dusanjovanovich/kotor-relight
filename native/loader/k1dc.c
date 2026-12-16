/* The graphics fix's surroundings: the workaround for Intel's OpenGL driver goes in right after the
 * fix is loaded (glwrap.c holds its logic; docs/adr/0017). Everything here runs on the loader's
 * thread, except the four small functions glwrap.c calls from the game's render thread
 * (memory and the thread's last error), which never touch a file and never wait. */
#include "loader.h"
#include "glwrap.h"

static u8 *fix_image;   /* the fix in memory; 0 until wrap_graphics_fix has found it */
static int glwrap_in;
static int slot_left_writable;  /* the slot was written, but its page's protection could not be put back */

rl_uptr rl_glwrap_slot_read(u32 offset)
{
    return *(volatile rl_uptr *)(fix_image + offset);
}

int rl_glwrap_slot_write(u32 offset, rl_uptr value)
{
    volatile rl_uptr *slot = (volatile rl_uptr *)(fix_image + offset);
    /* write_slot (apply.c): one aligned 4-byte write, and the restoring of the page's protection
     * is checked (M6/FR LOGIC-003); wrap_graphics_fix says so in the log when it failed. */
    int result = write_slot((volatile u32 *)slot, (u32)value);
    if (result == RL_SLOT_LEFT_WRITABLE) {
        slot_left_writable = 1;
    }
    return result != RL_SLOT_NOT_WRITTEN && *slot == value;
}

u8 *rl_glwrap_alloc(u32 bytes)
{
    return (u8 *)VirtualAlloc(0, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
}

void rl_glwrap_free(u8 *block)
{
    VirtualFree(block, 0, MEM_RELEASE);
}

u32 rl_glwrap_error(void)
{
    return GetLastError();
}

void rl_glwrap_set_error(u32 error)
{
    SetLastError(error);
}

#ifndef RELIGHT_TEST_NO_GLWRAP
/* Every page of the image must be readable before its imports are walked. */
static int image_readable(const u8 *image, u32 size)
{
    u32 at;
    for (at = 0; at < size; at += 4096) {
        if (!readable((u32)image + at, size - at < 4096 ? size - at : 4096)) {
            return 0;
        }
    }
    return size != 0;
}
#endif

/* Puts the workaround in for the fix that was just loaded, and says so in the log: one line,
 * "k1dc nul guard in" or "k1dc nul guard not in: <why>". */
void wrap_graphics_fix(HANDLE module)
{
#ifdef RELIGHT_TEST_NO_GLWRAP
    (void)module;
    (void)slot_left_writable;   /* nothing writes the slot in this build */
    log_text("k1dc nul guard off (test build)\r\n");
}
#else
    const u8 *image = (const u8 *)module;
    u32 size;
    int result;
    size = image != 0 && readable((u32)image, 4096) ? rl_image_size(image, 4096) : 0;
    if (size == 0 || !image_readable(image, size)) {
        log_text("k1dc nul guard not in: the fix's image cannot be read\r\n");
        return;
    }
    fix_image = (u8 *)image;
    result = rl_glwrap_install(image, size);
    if (result == RL_GLWRAP_IN) {
        glwrap_in = 1;
        log_text("k1dc nul guard in\r\n");
        if (slot_left_writable) {
            log_text("k1dc nul guard: the protection of the fix's import page could not be put back\r\n");
        }
    } else if (result == RL_GLWRAP_NO_IMPORT) {
        log_text("k1dc nul guard not in: the fix does not import GetProcAddress by name\r\n");
    } else if (result == RL_GLWRAP_EMPTY_SLOT) {
        log_text("k1dc nul guard not in: its GetProcAddress slot is empty\r\n");
    } else if (result == RL_GLWRAP_NOT_WRITTEN) {
        log_text("k1dc nul guard not in: its GetProcAddress slot could not be written\r\n");
    } else if (result == RL_GLWRAP_UNALIGNED) {
        log_text("k1dc nul guard not in: its GetProcAddress slot is not aligned\r\n");
    } else {
        log_text("k1dc nul guard not in: the fix's image cannot be read\r\n");
    }
}
#endif

/* Writes the counts when they have changed: every few seconds from the loader's thread, and once
 * more at exit (as flush_savefix does, with the same rule for the log's size budget). */
void flush_glwrap(int at_exit)
{
    static struct rl_glwrap_counts last;    /* all zero: nothing is written before anything happened */
    struct rl_glwrap_counts n;
    if (!glwrap_in) {
        return;
    }
    rl_glwrap_counts_now(&n);
    /* Every count compared, so a flush that came in the middle of a call (calls counted, terminated
     * not yet) is followed by one with the final numbers (M5g native review). */
    if (n.handed == last.handed && n.calls == last.calls && n.terminated == last.terminated
        && n.passed == last.passed && n.nomem == last.nomem && n.missing == last.missing && n.declined == last.declined) {
        return;
    }
    if (!at_exit && !log_has_room()) {
        return;
    }
    last = n;
    log_text("k1dc nul guard handed=");
    log_number(n.handed);
    log_text(" calls=");
    log_number(n.calls);
    log_text(" terminated=");
    log_number(n.terminated);
    log_text(" passed=");
    log_number(n.passed);
    log_text(" nomem=");
    log_number(n.nomem);
    log_text(" missing=");
    log_number(n.missing);
    log_text(" declined=");     /* a new last field in loader 10 */
    log_number(n.declined);
    log_text("\r\n");
}
