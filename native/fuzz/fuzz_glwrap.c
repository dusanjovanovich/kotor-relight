/* libFuzzer target: the workaround for Intel's OpenGL driver (native/loader/glwrap.c), the part
 * that runs on the game's render thread: the two wrappers of glProgramStringARB and the copy they
 * hand to the driver. Set up once as the loader does it (a pretend graphics fix image, the real
 * slot search and write, the lookups the fix makes); then every input is one call.
 *   - the caller's text lies in a heap block of exactly `len` bytes: reading source[len], the
 *     very bug of the driver this works around, stops the run;
 *   - every block the wrapper asks for is exactly the size it asked for, and is given back;
 *   - the pretend driver reads to the first zero byte, as Intel's does: it must stop exactly at
 *     len and find the caller's bytes; what is not a fragment program in text form must arrive
 *     as the very pointer that was passed;
 *   - the driver sees the caller's last error and the caller the driver's;
 *   - every call is counted once, under exactly one of its outcomes.
 * Built by eng/fuzz.ps1; its own stand-ins, nothing shared with the unit tests. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "../loader/glwrap.h"

static rl_uptr slot;
static u32 last_error, allocs, frees;
static int fail_alloc;

rl_uptr rl_glwrap_slot_read(u32 offset) { (void)offset; return slot; }
int rl_glwrap_slot_write(u32 offset, rl_uptr value) { (void)offset; slot = value; return 1; }
u8 *rl_glwrap_alloc(u32 bytes)
{
    if (fail_alloc) {
        return 0;
    }
    allocs++;
    return (u8 *)malloc(bytes);     /* exactly what was asked for: one byte more written stops the run */
}
void rl_glwrap_free(u8 *block) { frees++; free(block); }
u32 rl_glwrap_error(void) { return last_error; }
void rl_glwrap_set_error(u32 error) { last_error = error; }

static const void *want_string;
static int want_len, copy_expected, nested;
static u32 want_target, want_format, driver_calls, error_seen;
static rl_progstr_fn again;

static void RL_GLAPI driver(u32 target, u32 format, int len, const void *string)
{
    driver_calls++;
    error_seen = last_error;
    if (target != want_target || format != want_format || len != want_len) {
        __builtin_trap();       /* the call was changed on its way */
    }
    if (copy_expected) {
        const char *s = (const char *)string;
        int n = 0;
        if (string == want_string) {
            __builtin_trap();   /* must be a copy that ends in a zero byte */
        }
        while (s[n] != 0) {     /* like Intel's driver: to the first zero byte, whatever the length says */
            n++;
        }
        if (n != len || memcmp(s, want_string, (size_t)len) != 0) {
            __builtin_trap();
        }
        if (nested) {
            nested = 0;
            again(target, format, len, want_string);    /* a second call while the kept buffer is in use */
        }
    } else if (string != want_string) {
        __builtin_trap();       /* passed on unchanged means: the very same pointer */
    }
    last_error = 0x77;
}

static rl_uptr RL_GLAPI wgl(const char *name)
{
    last_error = 999;           /* a lookup may change the last error; the caller must not see it */
    return strcmp(name, "glProgramStringARB") == 0 ? (rl_uptr)driver : 0;
}

static rl_uptr RL_GLAPI getproc(rl_uptr module, const char *name)
{
    (void)module;
    if ((rl_uptr)name <= 0xFFFF) {
        return 0;
    }
    if (strcmp(name, "wglGetProcAddress") == 0) {
        return (rl_uptr)wgl;
    }
    if (strcmp(name, "glProgramStringARB") == 0) {
        return (rl_uptr)driver;
    }
    return 0;
}

static u8 image[0x1000];
static rl_progstr_fn f_wgl, f_export;

static void put32(u32 at, u32 v)
{
    image[at] = (u8)v; image[at + 1] = (u8)(v >> 8); image[at + 2] = (u8)(v >> 16); image[at + 3] = (u8)(v >> 24);
}

static void setup(void)
{
    u32 pe = 0x80, opt = pe + 24, table = 0x400;
    rl_getproc_fn g;
    rl_wglproc_fn w;
    image[0] = 'M'; image[1] = 'Z';
    image[0x3C] = (u8)pe;
    memcpy(image + pe, "PE\0\0", 4);
    image[opt] = 0x0B; image[opt + 1] = 1;
    put32(opt + 0x68, table);
    put32(table, 0x500); put32(table + 12, 0x600); put32(table + 16, 0x700);
    memcpy(image + 0x600, "KERNEL32.dll", 13);
    put32(0x500, 0x800);
    memcpy(image + 0x802, "GetProcAddress", 15);
    slot = (rl_uptr)getproc;
    if (rl_glwrap_install(image, sizeof image) != RL_GLWRAP_IN) {
        __builtin_trap();
    }
    g = (rl_getproc_fn)slot;
    w = (rl_wglproc_fn)g(1, "wglGetProcAddress");
    f_wgl = (rl_progstr_fn)w("glProgramStringARB");
    f_export = (rl_progstr_fn)g(1, "glProgramStringARB");
    if ((rl_uptr)w == (rl_uptr)wgl || (rl_uptr)f_wgl == (rl_uptr)driver || (rl_uptr)f_export == (rl_uptr)driver) {
        __builtin_trap();       /* the fix must get wrappers, not the driver */
    }
    if (g(1, (const char *)7) != 0 || g(1, "other") != 0) {
        __builtin_trap();
    }
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    static int ready;
    static const int edges[] = { 0, 1, 32766, 32767, 32768, 32769, 1048575, 1048576, 1048577, -1, -2147483647 - 1, 2147483647 };
    struct rl_glwrap_counts before, after;
    rl_progstr_fn f;
    u8 *text;
    int len, was_nested;
    u32 calls_before = driver_calls, a0 = allocs, f0 = frees, made;

    if (!ready) {
        setup();
        ready = 1;
    }
    if (size < 4) {
        return 0;
    }
    f = (data[0] & 1) ? f_wgl : f_export;
    want_target = (data[0] & 2) ? RL_GL_FRAGMENT_PROGRAM : 0x8620u;
    want_format = (data[0] & 4) ? RL_GL_PROGRAM_ASCII : 0x1234u;
    fail_alloc = (data[0] & 8) != 0;
    nested = (data[0] & 16) != 0;
    again = f;
    len = (data[1] & 0x80) ? edges[data[1] % 12] : (int)(size - 4);
    want_len = len;
    if (len >= 0 && len <= 1048577) {
        size_t i;
        text = (u8 *)malloc(len == 0 ? 1 : (size_t)len);    /* exactly len bytes: text[len] is out of bounds */
        for (i = 0; i < (size_t)len; i++) {
            text[i] = (u8)((size > 4 ? data[4 + i % (size - 4)] : 65) | 1);    /* no zero byte inside */
        }
    } else {
        text = (u8 *)malloc(8);
    }
    want_string = (data[2] & 1) ? 0 : text;
    copy_expected = want_target == RL_GL_FRAGMENT_PROGRAM && want_format == RL_GL_PROGRAM_ASCII && want_string != 0
        && len >= 0 && (u32)len <= RL_GLWRAP_MAX && !(fail_alloc && (u32)len + 1 > RL_GLWRAP_STATIC);
    if (nested && (!copy_expected || fail_alloc)) {
        nested = 0;     /* the inner call would be passed on unchanged: the driver here checks one kind per input */
    }
    was_nested = nested;
    rl_glwrap_counts_now(&before);
    last_error = 5;
    f(want_target, want_format, len, want_string);
    rl_glwrap_counts_now(&after);
    made = was_nested ? 2 : 1;
    if (driver_calls - calls_before != made) {
        __builtin_trap();       /* the driver was not called, or more often than the fix called */
    }
    if (allocs - a0 != frees - f0) {
        __builtin_trap();       /* a block was not given back */
    }
    if (last_error != 0x77 || error_seen != 5) {
        __builtin_trap();       /* the last error did not pass through in both directions */
    }
    if (after.calls - before.calls != made || after.missing != before.missing || after.declined != before.declined || after.handed != before.handed) {
        __builtin_trap();
    }
    if (copy_expected ? (after.terminated - before.terminated != made || after.passed != before.passed || after.nomem != before.nomem)
                      : (after.terminated != before.terminated || (after.passed - before.passed) + (after.nomem - before.nomem) != 1)) {
        __builtin_trap();       /* each call under exactly one outcome */
    }
    free(text);
    return 0;
}
