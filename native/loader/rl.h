/* The portable parts of the Relight loader: fingerprinting, the config file and the crash-fix
 * stubs. Nothing here touches Windows, so the same code is unit-tested on the build machine
 * (native/tests/host_tests.c) before it is ever linked into the 32-bit DLL. */
#ifndef RELIGHT_RL_H
#define RELIGHT_RL_H

typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;

/* ---- SHA-256 (FIPS 180-4). Lengths are 32-bit: no file Relight reads is near 4 GB, and 64-bit
 * arithmetic on 32-bit x86 would need helper routines from the C runtime, which is not linked. */
struct rl_sha256 {
    u32 state[8];
    u32 total;      /* bytes fed so far */
    u32 used;       /* bytes waiting in block */
    u8 block[64];
};
void rl_sha256_init(struct rl_sha256 *s);
void rl_sha256_update(struct rl_sha256 *s, const u8 *data, u32 len);
void rl_sha256_final(struct rl_sha256 *s, u8 out[32]);

/* ---- relight.cfg: "key=value" lines.
 * Switches are on only when the value is exactly 1. Numbers are plain digits, at most five.
 * Anything missing, unknown or malformed is off / zero. */
struct rl_cfg {
    int enabled;    /* master switch */
    int k1dc;       /* load Synchro's graphics fix */
    int memfix;     /* apply the four crash guards */
    u32 width;      /* widescreen: the size the game should accept; 0 = off */
    u32 height;
};
void rl_cfg_parse(const char *text, u32 len, struct rl_cfg *out);

/* The sizes the loader will make the game accept. Until the interface is rescaled (M4) the list
 * is short on purpose: the game's own HUD file is known to fit these. */
int rl_size_allowed(u32 width, u32 height);

/* ---- Patch sites: where, what must be there now, and what goes there instead. */
#define RL_STUB 0       /* a jump to new code kept elsewhere, which ends by jumping back */
#define RL_INPLACE 1    /* same-length bytes written over the site */

#define RL_FIX_NONE 0
#define RL_FIX_WIDTH 1  /* a 32-bit little-endian width written at an offset of the new bytes */
#define RL_FIX_HEIGHT 2

struct rl_fix {
    u8 kind;
    u8 offset;
};

struct rl_site {
    u32 va;             /* address in the game */
    u8 kind;            /* RL_STUB or RL_INPLACE */
    u8 orig_len;        /* bytes at the site (stub: >= 5) */
    u8 repl_len;        /* bytes of the new code (in place: == orig_len) */
    const u8 *orig;     /* what the site must hold before we touch it */
    const u8 *repl;     /* the new bytes (stub: position-independent code) */
    struct rl_fix fix[2];
};

/* A group is applied together or not at all. */
struct rl_group {
    const char *name;
    const struct rl_site *sites;
    u32 count;
};
#define RL_SITE_MAX 16          /* longest site, in bytes */
#define RL_GROUP_MAX 12         /* most sites in one group */
extern const struct rl_group rl_memfix;
extern const struct rl_group rl_wide;

struct rl_values {
    u32 width;
    u32 height;
};

/* What is written over one site. */
struct rl_patch {
    u8 bytes[RL_SITE_MAX];
    u8 len;
};

/* Works out what to write for every site of a group. Stub code is laid out in buf (which will
 * live at address buf_va); in-place sites need no buffer. Returns the number of bytes of buf
 * used, or RL_BUILD_FAILED if the group is malformed, a value is not allowed or buf is too small. */
#define RL_BUILD_FAILED 0xFFFFFFFFu
u32 rl_build_group(const struct rl_group *group, const struct rl_values *values, u8 *buf, u32 cap, u32 buf_va, struct rl_patch out[RL_GROUP_MAX]);

/* ---- The import table of a program as mapped in memory.
 * Finds where the program keeps its pointer to dll!name. Returns the offset of that slot from
 * the start of the image, or 0 if the program does not import it by name. */
u32 rl_find_import(const u8 *image, u32 image_size, const char *dll, const char *name);

/* ---- Crash guard: what the previous start's log says about how that start ended.
 * strikes counts starts in a row that began applying and never reported "healthy" or "exit".
 * Returns 1 when this start should apply nothing. */
int rl_guard(const char *previous_log, u32 len, u32 *strikes);

int rl_equal(const u8 *a, const u8 *b, u32 len);
void rl_copy(u8 *to, const u8 *from, u32 len);

#endif
