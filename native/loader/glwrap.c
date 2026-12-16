/* The workaround for Intel's OpenGL driver: see glwrap.h. Portable; unit-tested on the build
 * machine as a whole chain (native/tests/host_tests.c, test_glwrap_e2e). */
#include "glwrap.h"

/* RL_SWAP and RL_COUNT (rl.h): the counts are raised on the game's threads, more than one at a
 * time for all we know, so each is raised in one instruction and none is lost (M5g/R4). */

/* The real functions, as the fix would have got them. Written by the loader's thread (install)
 * or once, on first sight, by whichever thread looks the name up first. */
static volatile rl_uptr real_getproc;
static volatile rl_uptr real_wgl;
static volatile rl_uptr real_export;    /* glProgramStringARB as the GL module exports it (the fix's fallback) */
static volatile rl_uptr last_seen;      /* the last glProgramStringARB wglGetProcAddress gave */

static volatile u32 busy;               /* 1 while copy_buffer is in use */
static u8 copy_buffer[RL_GLWRAP_STATIC];
static struct rl_glwrap_counts counts;

static rl_uptr RL_GLAPI wrap_wgl(const char *name);
static void RL_GLAPI wrap_progstr_wgl(u32 target, u32 format, int len, const void *string);
static void RL_GLAPI wrap_progstr_export(u32 target, u32 format, int len, const void *string);

static int same_name(const char *a, const char *b)
{
    u32 i;
    for (i = 0; a[i] == b[i]; i++) {
        if (a[i] == 0) {
            return 1;
        }
    }
    return 0;
}

/* What wglGetProcAddress gives back for a failure: 0, but several drivers have used 1, 2, 3 and
 * -1 as well (the graphics fix refuses the same values, gl-sys is_real). */
static int real_address(rl_uptr p)
{
    return p > 3 && p != (rl_uptr)-1;
}

static int ours(rl_uptr p)
{
    return p == (rl_uptr)rl_glwrap_get_proc || p == (rl_uptr)wrap_wgl
        || p == (rl_uptr)wrap_progstr_wgl || p == (rl_uptr)wrap_progstr_export;
}

/* Keeps the first real value seen for a name; a wrapper is handed out only for that value. */
static int keep(volatile rl_uptr *place, rl_uptr value)
{
    if (*place == 0) {
        (void)RL_SWAP(place, (rl_uptr)0, value);
    }
    return *place == value;
}

rl_uptr RL_GLAPI rl_glwrap_get_proc(rl_uptr module, const char *name)
{
    rl_getproc_fn real = (rl_getproc_fn)real_getproc;
    rl_uptr p;
    if (real == 0) {
        return 0;   /* cannot happen: the slot points here only after real_getproc was kept */
    }
    p = real(module, name);
    /* A number instead of a name (an ordinal), a failure (its last error left as it was), or a
     * value that is already ours: given back unchanged. */
    if ((rl_uptr)name <= 0xFFFF || p == 0 || ours(p)) {
        return p;
    }
    /* One of the two names with another address than the first seen for it (keep): the fix gets
     * the driver's own function, as before, and now the count says so (M5g/R5). */
    if (same_name(name, "wglGetProcAddress")) {
        if (keep(&real_wgl, p)) {
            RL_COUNT(&counts.handed);
            return (rl_uptr)wrap_wgl;
        }
        RL_COUNT(&counts.declined);
        return p;
    }
    if (same_name(name, "glProgramStringARB")) {
        if (keep(&real_export, p)) {
            RL_COUNT(&counts.handed);
            return (rl_uptr)wrap_progstr_export;
        }
        RL_COUNT(&counts.declined);
        return p;
    }
    return p;
}

static rl_uptr RL_GLAPI wrap_wgl(const char *name)
{
    rl_uptr p = ((rl_wglproc_fn)real_wgl)(name);
    if ((rl_uptr)name > 0xFFFF && real_address(p) && !ours(p) && same_name(name, "glProgramStringARB")) {
        last_seen = p;
        RL_COUNT(&counts.handed);
        return (rl_uptr)wrap_progstr_wgl;
    }
    return p;
}

/* Hands the call to the driver function f, with a copy of the text that ends in a zero byte when
 * it is a fragment program in text form. error: the caller's last error, as it was on entry. */
static void hand_over(rl_progstr_fn f, u32 target, u32 format, int len, const void *string, u32 error)
{
    u8 *copy;
    u32 bytes, after;
    int own;
    RL_COUNT(&counts.calls);
    if (f == 0) {
        RL_COUNT(&counts.missing);
        rl_glwrap_set_error(error);
        return;
    }
    if (target != RL_GL_FRAGMENT_PROGRAM || format != RL_GL_PROGRAM_ASCII || string == 0 || len < 0
        || (u32)len > RL_GLWRAP_MAX) {
        RL_COUNT(&counts.passed);
        rl_glwrap_set_error(error);
        f(target, format, len, string);
        return;
    }
    /* Never look at string[len]: reading past the length is the very bug this works around. */
    bytes = (u32)len + 1;
    own = bytes <= RL_GLWRAP_STATIC && RL_SWAP(&busy, 0u, 1u);
    copy = own ? copy_buffer : rl_glwrap_alloc(bytes);
    if (copy == 0) {
        RL_COUNT(&counts.nomem);
        rl_glwrap_set_error(error);
        f(target, format, len, string);
        return;
    }
    rl_copy(copy, (const u8 *)string, (u32)len);
    copy[len] = 0;
    RL_COUNT(&counts.terminated);
    rl_glwrap_set_error(error);
    f(target, format, len, copy);
    after = rl_glwrap_error();      /* what the driver left, for the caller */
    if (own) {
        busy = 0;
    } else {
        rl_glwrap_free(copy);
    }
    rl_glwrap_set_error(after);
}

/* The program-string function of the context that is current now: each context may have its own
 * (the fix sets up several), so it is asked for on every call, not remembered. */
static void RL_GLAPI wrap_progstr_wgl(u32 target, u32 format, int len, const void *string)
{
    u32 error = rl_glwrap_error();
    rl_uptr f = ((rl_wglproc_fn)real_wgl)("glProgramStringARB");
    if (!real_address(f) || ours(f)) {
        f = last_seen;
    }
    hand_over((rl_progstr_fn)f, target, format, len, string, error);
}

static void RL_GLAPI wrap_progstr_export(u32 target, u32 format, int len, const void *string)
{
    hand_over((rl_progstr_fn)real_export, target, format, len, string, rl_glwrap_error());
}

int rl_glwrap_install(const u8 *image, u32 image_size)
{
    u32 at;
    rl_uptr was;
    if (image == 0 || image_size == 0) {
        return RL_GLWRAP_NO_IMAGE;
    }
    at = rl_find_import(image, image_size, "kernel32.dll", "GetProcAddress");
    if (at == 0) {
        return RL_GLWRAP_NO_IMPORT;
    }
    if ((at & 3) != 0) {
        return RL_GLWRAP_UNALIGNED;     /* read and written as one 32-bit value: never across a boundary */
    }
    was = rl_glwrap_slot_read(at);
    if (was == 0) {
        return RL_GLWRAP_EMPTY_SLOT;
    }
    if (ours(was)) {
        return RL_GLWRAP_IN;    /* already: the slot's value must never become our own "real" one */
    }
    real_getproc = was;
    real_wgl = 0;
    real_export = 0;
    last_seen = 0;
    busy = 0;
    counts.handed = counts.calls = counts.terminated = counts.passed = counts.nomem = counts.missing = counts.declined = 0;
    return rl_glwrap_slot_write(at, (rl_uptr)rl_glwrap_get_proc) ? RL_GLWRAP_IN : RL_GLWRAP_NOT_WRITTEN;
}

void rl_glwrap_counts_now(struct rl_glwrap_counts *out)
{
    *out = counts;
}
