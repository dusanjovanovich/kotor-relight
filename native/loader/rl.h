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

/* ---- relight.cfg: "key=1" lines. Anything missing, unknown or not exactly 1 is off. */
struct rl_cfg {
    int enabled;    /* master switch */
    int k1dc;       /* load Synchro's graphics fix */
    int memfix;     /* apply the four crash guards */
};
void rl_cfg_parse(const char *text, u32 len, struct rl_cfg *out);

/* ---- Crash-fix sites: where, what must be there now, and what runs instead. */
struct rl_site {
    u32 va;             /* address in the game */
    u8 orig_len;        /* bytes replaced at the site (>= 5) */
    u8 repl_len;        /* bytes of the replacement code */
    const u8 *orig;     /* what the site must hold before we touch it */
    const u8 *repl;     /* position-independent replacement */
};
#define RL_SITE_COUNT 4
#define RL_SITE_MAX 16
extern const struct rl_site rl_sites[RL_SITE_COUNT];

/* What is written over one site: a jump to its stub, then no-ops up to orig_len. */
struct rl_patch {
    u8 bytes[RL_SITE_MAX];
    u8 len;
};

/* Lays the stubs out in buf (which will live at address buf_va) and fills in the site patches.
 * Each stub is the replacement code followed by a jump back to just after the site.
 * Returns the number of bytes used, or 0 if cap is too small. */
u32 rl_build_stubs(u8 *buf, u32 cap, u32 buf_va, struct rl_patch out[RL_SITE_COUNT]);

int rl_equal(const u8 *a, const u8 *b, u32 len);
void rl_copy(u8 *to, const u8 *from, u32 len);

#endif
