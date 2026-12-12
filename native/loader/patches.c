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

static const struct rl_site memfix_sites[] = {
    { 0x0041FEB5, RL_STUB, sizeof o1, sizeof r1, o1, r1, { { 0, 0 }, { 0, 0 } } },
    { 0x0046BE64, RL_STUB, sizeof o2, sizeof r2, o2, r2, { { 0, 0 }, { 0, 0 } } },
    { 0x004A847C, RL_STUB, sizeof o3, sizeof r3, o3, r3, { { 0, 0 }, { 0, 0 } } },
    { 0x004A8380, RL_STUB, sizeof o4, sizeof r4, o4, r4, { { 0, 0 }, { 0, 0 } } },
};
const struct rl_group rl_memfix = { "memfix", memfix_sites, 4 };

/* Widescreen ("wide").
 *
 * The game asks one small function, IsValidResolution at 0x005F0C60, whether a size is allowed.
 * It knows five sizes, all 4:3. The first one it tests is 800x600:
 *
 *   005F0C64  3D 20 03 00 00          cmp eax, 800
 *   005F0C69  75 12                   jne  (try the next size)
 *   005F0C6B  81 7C 24 08 58 02 00 00 cmp dword [esp+8], 600
 *
 * Writing the wanted width and height over those two numbers makes the game accept that size in
 * place of 800x600. Nothing else changes: same instructions, same length. With its own menus the
 * game then centres them itself. (The addresses and bytes are documented by the Widescreen Gaming
 * Forum's UniWS notes and by KMRP's reverse-engineering notes; the patch here is our own.) */
static const u8 ov[] = { 0x3D, 0x20, 0x03, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0x58, 0x02, 0x00, 0x00 };
static const struct rl_site wide_sites[] = {
    { 0x005F0C64, RL_INPLACE, sizeof ov, sizeof ov, ov, ov, { { RL_FIX_WIDTH, 1 }, { RL_FIX_HEIGHT, 11 } } },
};
const struct rl_group rl_wide = { "wide", wide_sites, 1 };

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

static void put32(u8 *at, u32 value)
{
    at[0] = (u8)value;
    at[1] = (u8)(value >> 8);
    at[2] = (u8)(value >> 16);
    at[3] = (u8)(value >> 24);
}

u32 rl_build_group(const struct rl_group *group, const struct rl_values *values, u8 *buf, u32 cap, u32 buf_va, struct rl_patch out[RL_GROUP_MAX])
{
    u32 used = 0;
    u32 i;
    if (group->count == 0 || group->count > RL_GROUP_MAX) {
        return RL_BUILD_FAILED;
    }
    for (i = 0; i < group->count; i++) {
        const struct rl_site *site = &group->sites[i];
        u32 n;
        if (site->orig_len == 0 || site->orig_len > RL_SITE_MAX) {
            return RL_BUILD_FAILED;
        }
        if (site->kind == RL_INPLACE) {
            int f;
            if (site->repl_len != site->orig_len) {
                return RL_BUILD_FAILED;
            }
            rl_copy(out[i].bytes, site->repl, site->repl_len);
            for (f = 0; f < 2; f++) {
                u32 value;
                if (site->fix[f].kind == RL_FIX_NONE) {
                    continue;
                }
                /* A size is only ever written into the game if it is on the list. */
                if (values == 0 || !rl_size_allowed(values->width, values->height) || (u32)site->fix[f].offset + 4 > site->repl_len) {
                    return RL_BUILD_FAILED;
                }
                value = site->fix[f].kind == RL_FIX_WIDTH ? values->width : values->height;
                put32(out[i].bytes + site->fix[f].offset, value);
            }
            out[i].len = site->orig_len;
        } else if (site->kind == RL_STUB) {
            u32 stub_va = buf_va + used;
            if (site->orig_len < 5 || buf == 0 || used + site->repl_len + 5 > cap) {
                return RL_BUILD_FAILED;
            }
            rl_copy(buf + used, site->repl, site->repl_len);
            put_jump(buf + used + site->repl_len, stub_va + site->repl_len, site->va + site->orig_len);
            used += (u32)site->repl_len + 5;

            put_jump(out[i].bytes, site->va, stub_va);
            for (n = 5; n < site->orig_len; n++) {
                out[i].bytes[n] = 0x90;
            }
            out[i].len = site->orig_len;
        } else {
            return RL_BUILD_FAILED;
        }
    }
    return used;
}
