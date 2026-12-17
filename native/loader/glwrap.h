/* The workaround for Intel's OpenGL driver (M5g, docs/adr/0017).
 *
 * The graphics fix compiles its ARB fragment programs with glProgramStringARB(target, format,
 * len, string), giving the length and no zero byte at the end, which the OpenGL specification
 * allows. Intel's 32-bit driver ignores the length and reads to the first zero byte, so it reads
 * past the program into whatever follows, fails to compile, and crashes in its error handling
 * (the maintainer's crash dumps, M5f).
 *
 * So, right after loading the graphics fix, the loader points the fix's own import of
 * GetProcAddress at rl_glwrap_get_proc. Every name is answered by the real GetProcAddress as
 * before; only "wglGetProcAddress" and "glProgramStringARB" come back as wrappers, and each
 * fragment-program call reaches the driver with a copy of the text that ends in a zero byte.
 * The length passed is unchanged, so a driver that respects it sees exactly the same call.
 *
 *   graphics fix --GetProcAddress--> rl_glwrap_get_proc --> the real GetProcAddress
 *                --wglGetProcAddress--> wrap_wgl --> the real wglGetProcAddress
 *                --glProgramStringARB--> wrap_progstr --> copy + zero byte --> the driver
 *
 * Portable: nothing here touches Windows. The surroundings (the slot, memory, the thread's
 * last error) come from the loader (k1dc.c) or, in the unit tests, from a pretend process. */
#ifndef RELIGHT_GLWRAP_H
#define RELIGHT_GLWRAP_H
#include "rl.h"

/* The calling convention of GetProcAddress, wglGetProcAddress and the GL entry points: stdcall
 * in the 32-bit game; the build machine's own (one convention) in the unit tests. */
#if defined(_M_IX86) || defined(__i386__)
#define RL_GLAPI __stdcall
#else
#define RL_GLAPI
#endif

/* A pointer as an integer: function addresses move through this type, never through void *. */
#if defined(_MSC_VER) && !defined(__clang__)
typedef unsigned int rl_uptr;       /* the Microsoft build is 32-bit only */
#else
typedef __UINTPTR_TYPE__ rl_uptr;
#endif

typedef rl_uptr (RL_GLAPI *rl_getproc_fn)(rl_uptr module, const char *name);
typedef rl_uptr (RL_GLAPI *rl_wglproc_fn)(const char *name);
typedef void (RL_GLAPI *rl_progstr_fn)(u32 target, u32 format, int len, const void *string);

#define RL_GL_FRAGMENT_PROGRAM 0x8804u     /* GL_FRAGMENT_PROGRAM_ARB */
#define RL_GL_PROGRAM_ASCII 0x8875u        /* GL_PROGRAM_FORMAT_ASCII_ARB */
#define RL_GLWRAP_STATIC 32768u            /* the copy buffer kept ready; longer texts get their own */
#define RL_GLWRAP_MAX 1048576u             /* longer than this is not a program: passed on as it is */

/* What rl_glwrap_install reports. */
#define RL_GLWRAP_IN 0
#define RL_GLWRAP_NO_IMAGE 1        /* no image to look in */
#define RL_GLWRAP_NO_IMPORT 2       /* the fix does not import GetProcAddress from kernel32 by name */
#define RL_GLWRAP_EMPTY_SLOT 3      /* the slot holds nothing */
#define RL_GLWRAP_NOT_WRITTEN 4     /* the slot could not be written; it is left as it was */
#define RL_GLWRAP_UNALIGNED 5       /* the slot is not at a multiple of four: not a slot as Windows fills them
                                       (M6/DR-F5; the pinned file's is at 0x90288) */

/* What has happened so far. Counts only ever grow; they are read by the loader's thread. */
struct rl_glwrap_counts {
    u32 handed;         /* wrappers handed to the fix (one per lookup of the two names) */
    u32 calls;          /* glProgramStringARB calls that came through a wrapper */
    u32 terminated;     /* of those, handed to the driver as a copy ending in a zero byte */
    u32 passed;         /* passed on unchanged: another target or format, a negative length, no text, too long */
    u32 nomem;          /* no memory for a copy: passed on unchanged */
    u32 missing;        /* no driver function to call: nothing done (no context is current) */
    u32 declined;       /* lookups of the two names answered with another address than the first seen: not
                           wrapped, the fix got the driver's own function (M5g/R5; loader 10) */
};

/* Loader's thread, once, right after the fix is loaded: image = the fix in memory, image_size =
 * its SizeOfImage. Points the fix's GetProcAddress slot at rl_glwrap_get_proc (one aligned write,
 * read back; never undone). Returns RL_GLWRAP_IN or why not. */
int rl_glwrap_install(const u8 *image, u32 image_size);
void rl_glwrap_counts_now(struct rl_glwrap_counts *out);

/* The new value of the slot. */
rl_uptr RL_GLAPI rl_glwrap_get_proc(rl_uptr module, const char *name);

/* ---- What glwrap.c needs from its surroundings (k1dc.c in the loader, a pretend process in the
 * unit tests). Slots are addressed by their offset in the image, as rl_find_import gives it. */
rl_uptr rl_glwrap_slot_read(u32 offset);
int rl_glwrap_slot_write(u32 offset, rl_uptr value);   /* 1 = written and read back */
u8 *rl_glwrap_alloc(u32 bytes);                         /* 0 = no memory */
void rl_glwrap_free(u8 *block);
u32 rl_glwrap_error(void);                              /* the calling thread's last error */
void rl_glwrap_set_error(u32 error);

#endif
