/* The four crash guards ("memfix").
 *
 * The bytes below are copied verbatim from two patches in KotOR Patch Manager
 * (https://github.com/LaneDibello/Kotor-Patch-Manager, commit 760e9239, MIT licence,
 * Copyright (c) 2025 Lane Dibello and KotOR Patch Manager contributors):
 *   - Texture Bucket Memory Safety 1.0.0 by VexFlint
 *   - Grass Buffer Double Free 1.0.0 by VexFlint
 * The unchanged definitions are kept in third_party/kpm-patches/ for comparison.
 *
 * What each one does:
 *   0x0041FEB5  AurTextureGetMaxTexID returns a count used to walk three 5000-entry arrays.
 *               The guard caps it at 4999.
 *   0x0046BE64  AddPartToMeshBuckets indexes those arrays with a texture number chosen by the
 *               graphics driver. Modern drivers hand out numbers above 5000; the guard skips the
 *               insert for those and rejoins the function where it is safe (0x0046BEB1).
 *   0x004A847C  DestroyGrassPolys frees one buffer twice through two fields that hold the same
 *   0x004A8380  pointer; so does ~CAurTriangleBin. The guard passes 0 for the second one, which
 *               the game's free() ignores.
 *
 * All four replacements use absolute addresses only, so they run correctly wherever the stub
 * page happens to be. Our own addition is only the two jumps: site -> stub and stub -> back. */
#include "rl.h"

static const u8 o1[] = { 0xC3, 0x90, 0x90, 0x90, 0x90 };
static const u8 r1[] = { 0x3D, 0x88, 0x13, 0x00, 0x00, 0x72, 0x05, 0xB8, 0x87, 0x13, 0x00, 0x00, 0xC3 };

static const u8 o2[] = { 0x8D, 0x34, 0x40, 0x8B, 0x04, 0xB5, 0xE8, 0x94, 0x81, 0x00 };
static const u8 r2[] = {
    0x3D, 0x88, 0x13, 0x00, 0x00, 0x72, 0x13, 0xA1, 0xBC, 0xBF, 0x7F, 0x00, 0x8B, 0x0D, 0xB8, 0xBF,
    0x7F, 0x00, 0x3B, 0xC8, 0x68, 0xB1, 0xBE, 0x46, 0x00, 0xC3, 0x8D, 0x34, 0x40, 0x8B, 0x04, 0xB5,
    0xE8, 0x94, 0x81, 0x00,
};

static const u8 o3[] = { 0x8B, 0x56, 0x3C, 0x52, 0xE8, 0x0B, 0x1F, 0x25, 0x00 };
static const u8 r3[] = {
    0x8B, 0x56, 0x3C, 0x3B, 0x56, 0x38, 0x75, 0x02, 0x33, 0xD2, 0x52, 0xB8, 0x90, 0xA3, 0x6F, 0x00,
    0xFF, 0xD0,
};

static const u8 o4[] = { 0x8B, 0x46, 0x3C, 0x50, 0xE8, 0x07, 0x20, 0x25, 0x00 };
static const u8 r4[] = {
    0x8B, 0x46, 0x3C, 0x3B, 0x46, 0x38, 0x75, 0x02, 0x33, 0xC0, 0x50, 0xB9, 0x90, 0xA3, 0x6F, 0x00,
    0xFF, 0xD1,
};

const struct rl_site rl_sites[RL_SITE_COUNT] = {
    { 0x0041FEB5, sizeof o1, sizeof r1, o1, r1 },
    { 0x0046BE64, sizeof o2, sizeof r2, o2, r2 },
    { 0x004A847C, sizeof o3, sizeof r3, o3, r3 },
    { 0x004A8380, sizeof o4, sizeof r4, o4, r4 },
};

int rl_equal(const u8 *a, const u8 *b, u32 len)
{
    u32 i;
    for (i = 0; i < len; i++) {
        if (a[i] != b[i]) {
            return 0;
        }
    }
    return 1;
}

void rl_copy(u8 *to, const u8 *from, u32 len)
{
    u32 i;
    for (i = 0; i < len; i++) {
        to[i] = from[i];
    }
}

/* A near jump is E9 followed by a 32-bit distance, counted from the end of the 5-byte jump. */
static void put_jump(u8 *at, u32 at_va, u32 target_va)
{
    u32 distance = target_va - (at_va + 5);
    at[0] = 0xE9;
    at[1] = (u8)distance;
    at[2] = (u8)(distance >> 8);
    at[3] = (u8)(distance >> 16);
    at[4] = (u8)(distance >> 24);
}

u32 rl_build_stubs(u8 *buf, u32 cap, u32 buf_va, struct rl_patch out[RL_SITE_COUNT])
{
    u32 used = 0;
    int i;
    for (i = 0; i < RL_SITE_COUNT; i++) {
        const struct rl_site *site = &rl_sites[i];
        u32 stub_va = buf_va + used;
        u32 n;
        if (site->orig_len < 5 || site->orig_len > RL_SITE_MAX || used + site->repl_len + 5 > cap) {
            return 0;
        }
        rl_copy(buf + used, site->repl, site->repl_len);
        put_jump(buf + used + site->repl_len, stub_va + site->repl_len, site->va + site->orig_len);
        used += (u32)site->repl_len + 5;

        put_jump(out[i].bytes, site->va, stub_va);
        for (n = 5; n < site->orig_len; n++) {
            out[i].bytes[n] = 0x90;
        }
        out[i].len = site->orig_len;
    }
    return used;
}
