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
    { 0x0041FEB5, RL_STUB, sizeof o1, sizeof r1, o1, r1, { { 0, 0 }, { 0, 0 } }, 0 },
    { 0x0046BE64, RL_STUB, sizeof o2, sizeof r2, o2, r2, { { 0, 0 }, { 0, 0 } }, 0 },
    { 0x004A847C, RL_STUB, sizeof o3, sizeof r3, o3, r3, { { 0, 0 }, { 0, 0 } }, 0 },
    { 0x004A8380, RL_STUB, sizeof o4, sizeof r4, o4, r4, { { 0, 0 }, { 0, 0 } }, 0 },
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
    { 0x005F0C64, RL_INPLACE, sizeof ov, sizeof ov, ov, ov, { { RL_FIX_WIDTH, 1 }, { RL_FIX_HEIGHT, 11 } }, 0 },
};
const struct rl_group rl_wide = { "wide", wide_sites, 1 };

/* The interface ("ui", "uifonts", "uirows", "uinames"). First wave; see docs/adr/0014.
 *
 * Dormant from 1.0.0-rc.9 to 1.0.0 (docs/adr/0018); applied again by loader 11 as an experiment
 * (docs/adr/0019, interface.c, apply_interface). The HUD pinning alone uses "uinames" and its own
 * group "hud" (the same panel-loaded call site as "ui").
 *
 * The game's menus are laid out for a 640x480 screen and drawn in the middle of a larger one.
 * Relight enlarges them by a whole number s (2 or 3 since loader 11; 2 or 4 up to 1.0.0-rc.8):
 *
 *   - when a panel has finished loading (StopLoadFromLayout, 0x0040B8F0), our function gives
 *     every control of a 640x480 panel a rectangle s times larger, through the control's own
 *     "set rectangle" function, so each control lays out its own parts;
 *   - the six numbers by which the game centres a 640x480 block (and maps the mouse back into
 *     it) become 640s and 480s;
 *   - when a font's settings have been read (0x00422CC1), our function multiplies its five
 *     measurements by s;
 *   - a handful of row heights and popup limits that live in the game's code, not in its layout
 *     files, are multiplied by s.
 *
 * Addresses, original bytes and structure offsets are from KMRP's reverse-engineering notes
 * (GPL-3, RaymanGT) and the macOS widescreen patch in KotOR Patch Manager (MIT; FTD, RaymanGT,
 * J, Vriff). The code is our own. None of it has been run in the game. */
#define NOFIX { { 0, 0 }, { 0, 0 } }
#define SCALED { { RL_FIX_SCALE, 0 }, { 0, 0 } }

static const u8 p640[] = { 0x80, 0x02, 0x00, 0x00 };    /*  640 */
static const u8 p480[] = { 0xE0, 0x01, 0x00, 0x00 };    /*  480 */
static const u8 n640[] = { 0x80, 0xFD, 0xFF, 0xFF };    /* -640 */
static const u8 n480[] = { 0x20, 0xFE, 0xFF, 0xFF };    /* -480 */
static const u8 stop_load[] = { 0x56, 0x8B, 0xF1, 0xF6, 0x46, 0x44, 0x02 };    /* push esi / mov esi,ecx / test byte [esi+44h],2 */
static const struct rl_site ui_sites[] = {
    { 0x0040AA65, RL_INPLACE, 4, 4, p640, p640, SCALED, 0 },   /* where a panel is drawn: across */
    { 0x0040AA85, RL_INPLACE, 4, 4, p480, p480, SCALED, 0 },   /*                         down   */
    { 0x0040B6C7, RL_INPLACE, 4, 4, n640, n640, SCALED, 0 },   /* which control the mouse is over */
    { 0x0040B6DA, RL_INPLACE, 4, 4, n480, n480, SCALED, 0 },
    { 0x0040BA6C, RL_INPLACE, 4, 4, n640, n640, SCALED, 0 },   /* mouse position inside a panel */
    { 0x0040BA83, RL_INPLACE, 4, 4, n480, n480, SCALED, 0 },
    { 0x0040B8F0, RL_CALL, sizeof stop_load, 0, stop_load, 0, NOFIX, RL_HANDLER_PANEL },
};
const struct rl_group rl_ui = { "ui", ui_sites, 7 };

/* The HUD pinning (M5h, docs/adr/0018): only the panel-loaded call site, no scaled numbers. It
 * shares the site with "ui" (the scaler, which pins the HUD itself); the two are never applied together. */
static const struct rl_site hud_sites[] = {
    { 0x0040B8F0, RL_CALL, sizeof stop_load, 0, stop_load, 0, NOFIX, RL_HANDLER_PANEL },
};
const struct rl_group rl_hud = { "hud", hud_sites, 1 };

static const u8 txi_done[] = { 0x8B, 0x8C, 0x24, 0x14, 0x20, 0x00, 0x00 };     /* mov ecx,[esp+2014h] */
static const struct rl_site uifonts_sites[] = {
    { 0x00422CC1, RL_CALL, sizeof txi_done, 0, txi_done, 0, NOFIX, RL_HANDLER_FONT },
};
const struct rl_group rl_uifonts = { "uifonts", uifonts_sites, 1 };

static const u8 start_load[] = { 0x64, 0xA1, 0x00, 0x00, 0x00, 0x00 };          /* mov eax,fs:[0] */
static const struct rl_site uinames_sites[] = {
    { 0x0040A680, RL_CALL, sizeof start_load, 0, start_load, 0, NOFIX, RL_HANDLER_NAME },
};
const struct rl_group rl_uinames = { "uinames", uinames_sites, 1 };

static const u8 v56[] = { 56, 0, 0, 0 }, v42[] = { 42, 0, 0, 0 }, v40[] = { 40, 0, 0, 0 }, v440[] = { 0xB8, 0x01, 0, 0 };
static const u8 v280[] = { 0x18, 0x01, 0, 0 }, v32[] = { 32, 0, 0, 0 }, v25[] = { 25, 0, 0, 0 };
static const struct rl_site uirows_sites[] = {
    { 0x006B4FA9, RL_INPLACE, 4, 4, v56, v56, SCALED, 0 },     /* item, store and workbench rows */
    { 0x006B527F, RL_INPLACE, 4, 4, v56, v56, SCALED, 0 },
    { 0x006B55E3, RL_INPLACE, 4, 4, v56, v56, SCALED, 0 },
    { 0x006C265F, RL_INPLACE, 4, 4, v56, v56, SCALED, 0 },
    { 0x006C2A23, RL_INPLACE, 4, 4, v56, v56, SCALED, 0 },
    { 0x006AB8EF, RL_INPLACE, 4, 4, v42, v42, SCALED, 0 },     /* skill rows */
    { 0x006ACB20, RL_INPLACE, 4, 4, v42, v42, SCALED, 0 },
    { 0x006CD8D9, RL_INPLACE, 4, 4, v40, v40, SCALED, 0 },     /* power and feat chart rows */
    { 0x006CDB79, RL_INPLACE, 4, 4, v40, v40, SCALED, 0 },
    { 0x006256DC, RL_INPLACE, 4, 4, v440, v440, SCALED, 0 },   /* widest a message box grows */
    { 0x006256F6, RL_INPLACE, 4, 4, v440, v440, SCALED, 0 },
    { 0x006256E3, RL_INPLACE, 4, 4, v280, v280, SCALED, 0 },   /* tallest */
    { 0x00625759, RL_INPLACE, 4, 4, v280, v280, SCALED, 0 },
    { 0x0062540D, RL_INPLACE, 4, 4, v32, v32, SCALED, 0 },     /* message box icon and text inset */
    { 0x00626F95, RL_INPLACE, 4, 4, v32, v32, SCALED, 0 },
    { 0x006DE012, RL_INPLACE, 4, 4, v25, v25, SCALED, 0 },     /* check box circle */
};
const struct rl_group rl_uirows = { "uirows", uirows_sites, 16 };

/* The text line-breaker ("uiwrap"). See docs/adr/0016.
 *
 * The game's line-breaker (0x0045A2F0) breaks a line that has no space in it by stepping back
 * one character and starting the line again there. It only stops when it is back at the start
 * of the whole string:
 *
 *   0045A5E0  8B 46 14           mov eax,[esi+14]     ; start of the STRING
 *   0045A5E3  4B                 dec ebx              ; back one character
 *   0045A5E4  3B D8              cmp ebx,eax
 *   0045A5E6  89 4C 24 10        mov [esp+10],ecx
 *   0045A5EA  0F 84 44 02 00 00  je  0045A834         ; give up only at the string's start
 *
 * When it lands on the start of the current LINE instead, the line restarts where it began and
 * the loop never ends: it adds a line-break entry on every turn until memory runs out, and the
 * game dies. It takes a label narrower than its text with no space to break at, which the
 * original fonts avoid by one pixel and enlarged fonts do not. So this goes in with enlarged
 * text. The cause and the cure are documented by KMRP (tools/build_wrap_progress_fix.py); the
 * bytes below are ours, laid out for our stub mechanism. They start with the original's own first
 * instruction, unchanged, so EAX holds the string's start on both ways out, as the game left it
 * (finding H-N18; KMRP's stub leaves it out too):
 *
 *   8B 46 14           mov eax,[esi+14]     ; as the original: start of the STRING
 *   4B                 dec ebx
 *   3B 5C 24 18        cmp ebx,[esp+18]     ; the LINE's start
 *   89 4C 24 10        mov [esp+10],ecx     ; the original's side effect
 *   77 12              ja  +18              ; progressed: on to the jump back (0045A5F0)
 *   8B 5C 24 18        mov ebx,[esp+18]     ; no progress: take the rest as ONE line
 *   80 3B 00     scan: cmp byte [ebx],0
 *   74 03              je  done
 *   43                 inc ebx
 *   EB F8              jmp scan
 *   68 85 A7 45 00 done: push 0045A785      ; the game's own "append this line and go on"
 *   C3                 ret
 *
 * Absolute addresses only, so it runs wherever the stub page is. KMRP also removes two earlier
 * checks so that very short texts still show in a too-narrow label; that is about looks, not
 * about the crash, and is not taken. */
static const u8 ow[] = { 0x8B, 0x46, 0x14, 0x4B, 0x3B, 0xD8, 0x89, 0x4C, 0x24, 0x10, 0x0F, 0x84, 0x44, 0x02, 0x00, 0x00 };
static const u8 rw[] = {
    0x8B, 0x46, 0x14,
    0x4B, 0x3B, 0x5C, 0x24, 0x18, 0x89, 0x4C, 0x24, 0x10, 0x77, 0x12,
    0x8B, 0x5C, 0x24, 0x18, 0x80, 0x3B, 0x00, 0x74, 0x03, 0x43, 0xEB, 0xF8,
    0x68, 0x85, 0xA7, 0x45, 0x00, 0xC3,
};
static const struct rl_site uiwrap_sites[] = {
    { 0x0045A5E0, RL_STUB, sizeof ow, sizeof rw, ow, rw, { { 0, 0 }, { 0, 0 } }, 0 },
};
const struct rl_group rl_uiwrap = { "uiwrap", uiwrap_sites, 1 };

/* The save-buffer call site ("savefix"). See docs/adr/0016 and savefix.c.
 *
 * CERFFile::WriteResource (0x005DDBC0) hands a buffer to the file writer and then forgets it.
 * At 0x005DDE32, just after that call, the pointer is still in ESI:
 *
 *   005DDE32  8B 8B C0 00 00 00   mov ecx,[ebx+0C0]
 *
 * (address, bytes and register as documented by KotOR Patch Manager's SaveGameMemoryLeak patch
 * and KMRP's hook table). Our function is called there with the registers; the instruction is
 * then run from the wrapper, unchanged. It has no relative part, so it runs anywhere. */
static const u8 osv[] = { 0x8B, 0x8B, 0xC0, 0x00, 0x00, 0x00 };
static const struct rl_site savefix_sites[] = {
    { 0x005DDE32, RL_CALL, sizeof osv, 0, osv, 0, { { 0, 0 }, { 0, 0 } }, RL_HANDLER_SAVE },
};
const struct rl_group rl_savefix = { "savefix", savefix_sites, 1 };

int rl_code_settled(u32 protect)
{
    u32 kind = protect & 0xFF;
    if ((protect & (RL_PAGE_GUARD | RL_PAGE_NOACCESS)) != 0) {
        return 0;
    }
    return kind == RL_PAGE_EXECUTE || kind == RL_PAGE_EXECUTE_READ || kind == RL_PAGE_EXECUTE_READWRITE
        || kind == RL_PAGE_EXECUTE_WRITECOPY;
}

/* What a page goes back to after a patch: what it was, if that is a protection the page can be
 * given back (executable, or writable: a writable page stays writable, finding H-N4); anything
 * else (read-only, no access, a value we do not know) becomes "read and execute", because game
 * code must stay executable. */
u32 rl_protect_after(u32 old)
{
    u32 kind = old & 0xFF;
    if (kind == RL_PAGE_EXECUTE_READ || kind == RL_PAGE_EXECUTE_READWRITE || kind == RL_PAGE_EXECUTE_WRITECOPY
        || kind == RL_PAGE_READWRITE || kind == RL_PAGE_WRITECOPY) {
        return kind;
    }
    return RL_PAGE_EXECUTE_READ;
}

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

/* Both thunks below call a function of the game's that the notes describe but nothing here can
 * prove. They put the stack back themselves, and they also save and restore every register the
 * C code that calls them keeps its own values in (EBX, ESI, EDI, EBP): a function that is not
 * what the notes say may change those, and the caller would then go on with wrong values
 * (finding H-N15). They also clear the direction flag when the function is back: the C code
 * that runs next assumes it is clear, as every calling convention promises, and a struct copy
 * would run backwards over memory if the function had left it set (finding H-N22). They rely on
 * the function keeping ESI, as every x86 calling convention requires; one that does not cannot
 * be survived from here. */
void rl_build_call_thunk(u8 *buf)
{
    /*   53 57 55 56   push ebx / push edi / push ebp / push esi
     *   8B F4         mov  esi, esp          ; remember the stack: [esi+14h] function, +18h object, +1Ch argument
     *   FF 76 1C      push dword [esi+1Ch]   ; the argument
     *   8B 4E 18      mov  ecx, [esi+18h]    ; the object
     *   FF 56 14      call dword [esi+14h]   ; the game's function
     *   FC            cld                    ; whatever it left the direction flag at
     *   8B C6         mov  eax, esi
     *   2B C4         sub  eax, esp          ; 0 if it took exactly its one argument off
     *   8B E6         mov  esp, esi          ; whatever it did, the stack is ours again
     *   5E 5D 5F 5B   pop esi / pop ebp / pop edi / pop ebx
     *   C3            ret */
    static const u8 code[RL_THUNK_BYTES] = {
        0x53, 0x57, 0x55, 0x56, 0x8B, 0xF4, 0xFF, 0x76, 0x1C, 0x8B, 0x4E, 0x18, 0xFF, 0x56, 0x14,
        0xFC, 0x8B, 0xC6, 0x2B, 0xC4, 0x8B, 0xE6, 0x5E, 0x5D, 0x5F, 0x5B, 0xC3,
    };
    rl_copy(buf, code, RL_THUNK_BYTES);
}

void rl_build_cdecl_thunk(u8 *buf)
{
    /*   53 57 55 56   push ebx / push edi / push ebp / push esi
     *   8B F4         mov  esi, esp          ; remember the stack: [esi+14h] function, +18h argument
     *   FF 76 18      push dword [esi+18h]   ; the argument
     *   FF 56 14      call dword [esi+14h]   ; the game's function
     *   FC            cld
     *   8B C6         mov  eax, esi
     *   2B C4         sub  eax, esp          ; 4 if it left its one argument for us to remove
     *   8B E6         mov  esp, esi          ; whatever it did, the stack is ours again
     *   5E 5D 5F 5B   pop esi / pop ebp / pop edi / pop ebx
     *   C3            ret */
    static const u8 code[RL_CDECL_THUNK_BYTES] = {
        0x53, 0x57, 0x55, 0x56, 0x8B, 0xF4, 0xFF, 0x76, 0x18, 0xFF, 0x56, 0x14,
        0xFC, 0x8B, 0xC6, 0x2B, 0xC4, 0x8B, 0xE6, 0x5E, 0x5D, 0x5F, 0x5B, 0xC3,
    };
    rl_copy(buf, code, RL_CDECL_THUNK_BYTES);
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
                if (values == 0 || (u32)site->fix[f].offset + 4 > site->repl_len
                    || (site->fix[f].kind != RL_FIX_SCALE && !rl_size_allowed(values->width, values->height))) {
                    return RL_BUILD_FAILED;
                }
                if (site->fix[f].kind == RL_FIX_SCALE) {
                    /* The number that is there, times the scale: 2 or 3 (rl_scale_for, loader 11). */
                    const u8 *was = site->repl + site->fix[f].offset;
                    if (values->scale != 2 && values->scale != 3) {
                        return RL_BUILD_FAILED;
                    }
                    value = ((u32)was[0] | ((u32)was[1] << 8) | ((u32)was[2] << 16) | ((u32)was[3] << 24)) * values->scale;
                } else {
                    value = site->fix[f].kind == RL_FIX_WIDTH ? values->width : values->height;
                }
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
        } else if (site->kind == RL_CALL) {
            /* The wrapper. It saves the flags and every register, calls our function with one
             * argument (where the saved registers are), restores everything, and only then runs
             * the site's own instructions, so they see exactly the registers, flags and stack
             * they would have seen. The call goes through a register because the distance to
             * our DLL is not known until run time.
             *
             *   9C            pushfd
             *   60            pushad
             *   FC            cld
             *   54            push esp          ; the argument: struct rl_frame *
             *   B8 xx xx xx xx  mov eax, handler
             *   FF D0         call eax
             *   83 C4 04      add esp, 4
             *   61            popad
             *   9D            popfd
             *   ...           the site's original bytes
             *   E9 xx xx xx xx  jmp back to just after the site */
            u32 at = buf_va + used;
            u8 *w;
            u32 handler;
            if (site->orig_len < 5 || buf == 0 || values == 0 || site->handler >= RL_HANDLER_COUNT
                || used + RL_WRAPPER_BYTES + site->orig_len + 5 > cap) {
                return RL_BUILD_FAILED;
            }
            handler = values->handlers[site->handler];
            if (handler == 0) {
                return RL_BUILD_FAILED;
            }
            w = buf + used;
            w[0] = 0x9C; w[1] = 0x60; w[2] = 0xFC; w[3] = 0x54;
            w[4] = 0xB8; put32(w + 5, handler);
            w[9] = 0xFF; w[10] = 0xD0;
            w[11] = 0x83; w[12] = 0xC4; w[13] = 0x04;
            w[14] = 0x61; w[15] = 0x9D;
            rl_copy(w + RL_WRAPPER_BYTES, site->orig, site->orig_len);
            put_jump(w + RL_WRAPPER_BYTES + site->orig_len, at + RL_WRAPPER_BYTES + site->orig_len, site->va + site->orig_len);
            used += RL_WRAPPER_BYTES + (u32)site->orig_len + 5;

            put_jump(out[i].bytes, site->va, at);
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

/* Writing one import slot (rl.h). */
u32 rl_protect_to_write(u32 now)
{
    u32 kind = now & 0xFF;
    if (kind == RL_PAGE_EXECUTE || kind == RL_PAGE_EXECUTE_READ || kind == RL_PAGE_EXECUTE_READWRITE || kind == RL_PAGE_EXECUTE_WRITECOPY) {
        return RL_PAGE_EXECUTE_READWRITE;
    }
    return RL_PAGE_READWRITE;
}

int rl_write_slot(volatile u32 *slot, u32 value, u32 now, rl_protect_fn protect)
{
    u32 old = 0, ignored = 0;
    if (slot == 0 || protect == 0 || !protect((void *)slot, rl_protect_to_write(now), &old)) {
        return RL_SLOT_NOT_WRITTEN;
    }
    *slot = value;      /* one aligned 4-byte write: never half written */
    return protect((void *)slot, old, &ignored) ? RL_SLOT_WRITTEN : RL_SLOT_LEFT_WRITABLE;
}
