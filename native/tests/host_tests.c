/* Unit tests for the loader's portable parts, compiled and run on the build machine by
 * eng/native.ps1. The Windows-only part (loader.c) is not included here. */
#include <dirent.h>
#include <stdarg.h>
#include <pthread.h>
#include <sys/stat.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "../loader/rl.h"
#include "../loader/k1dc_pin.h"
#include "../loader/ui.h"
#include "../loader/savefix.h"
#include "../loader/glwrap.h"

static int failures;

#define CHECK(what, cond) do { if (!(cond)) { printf("  FAIL %s (line %d)\n", what, __LINE__); failures++; } } while (0)

static void hex(const u8 *in, u32 len, char *out)
{
    u32 i;
    for (i = 0; i < len; i++) {
        snprintf(out + i * 2, 3, "%02x", in[i]);
    }
}

static void sha_of(const char *text, u32 repeat, char out[65])
{
    struct rl_sha256 s;
    u8 digest[32];
    u32 i;
    rl_sha256_init(&s);
    for (i = 0; i < repeat; i++) {
        rl_sha256_update(&s, (const u8 *)text, (u32)strlen(text));
    }
    rl_sha256_final(&s, digest);
    hex(digest, 32, out);
}

static void test_sha256(void)
{
    char got[65];
    sha_of("", 1, got);
    CHECK("sha256 empty", strcmp(got, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855") == 0);
    sha_of("abc", 1, got);
    CHECK("sha256 abc", strcmp(got, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") == 0);
    sha_of("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq", 1, got);
    CHECK("sha256 two blocks", strcmp(got, "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1") == 0);
    sha_of("a", 1000000, got);
    CHECK("sha256 million a", strcmp(got, "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0") == 0);
}

static void test_sha256_of_file(const char *path)
{
    static u8 buffer[65536];
    struct rl_sha256 s;
    u8 digest[32];
    size_t n;
    FILE *f = fopen(path, "rb");
    if (f == NULL) {
        printf("  FAIL cannot open %s\n", path);
        failures++;
        return;
    }
    rl_sha256_init(&s);
    while ((n = fread(buffer, 1, sizeof buffer, f)) > 0) {
        rl_sha256_update(&s, buffer, (u32)n);
    }
    fclose(f);
    rl_sha256_final(&s, digest);
    CHECK("the pinned file hashes to the pin compiled into the loader", memcmp(digest, rl_k1dc_sha256, 32) == 0);
}

static struct rl_cfg parse(const char *text)
{
    struct rl_cfg c;
    rl_cfg_parse(text, (u32)strlen(text), &c);
    return c;
}

static void test_cfg(void)
{
    struct rl_cfg c = parse("enabled=1\r\nk1dc=1\r\nmemfix=1\r\n");
    CHECK("cfg all on (CRLF)", c.enabled && c.k1dc && c.memfix);
    c = parse("enabled=1\nk1dc=0\nmemfix=1");
    CHECK("cfg k1dc off, no final newline", c.enabled && !c.k1dc && c.memfix);
    c = parse("");
    CHECK("cfg empty is all off", !c.enabled && !c.k1dc && !c.memfix);
    c = parse("# enabled=1\nenabled=10\nk1dc=yes\nmemfix = 1\n");
    CHECK("cfg only exactly =1 counts", !c.enabled && !c.k1dc && !c.memfix);
    c = parse("enabledx=1\nxenabled=1\nENABLED=1\n");
    CHECK("cfg keys must match exactly", !c.enabled);
    c = parse("enabled=1  \nmemfix=1\t\r\n");
    CHECK("cfg trailing blanks allowed", c.enabled && c.memfix);
}

static u32 rel32_target(const u8 *jump, u32 jump_va)
{
    u32 distance = (u32)jump[1] | ((u32)jump[2] << 8) | ((u32)jump[3] << 16) | ((u32)jump[4] << 24);
    return jump_va + 5 + distance;
}

static void test_stubs(void)
{
    u8 buf[256];
    struct rl_patch patches[RL_GROUP_MAX];
    const u32 page = 0x02340000; /* any address: the result must be right wherever the page is */
    u32 used = rl_build_group(&rl_memfix, 0, buf, sizeof buf, page, patches);
    u32 offset = 0;
    u32 i;

    CHECK("memfix has four sites", rl_memfix.count == 4);
    CHECK("stubs fit and total 105 bytes", used == 105);
    for (i = 0; i < rl_memfix.count; i++) {
        const struct rl_site *site = &rl_memfix.sites[i];
        u32 n;
        CHECK("stub starts with the replacement code", memcmp(buf + offset, site->repl, site->repl_len) == 0);
        CHECK("stub ends with a jump", buf[offset + site->repl_len] == 0xE9);
        CHECK("stub jumps back to just after the site",
            rel32_target(buf + offset + site->repl_len, page + offset + site->repl_len) == site->va + site->orig_len);
        CHECK("site patch has the site's length", patches[i].len == site->orig_len);
        CHECK("site patch starts with a jump", patches[i].bytes[0] == 0xE9);
        CHECK("site jumps to its stub", rel32_target(patches[i].bytes, site->va) == page + offset);
        for (n = 5; n < site->orig_len; n++) {
            CHECK("rest of the site is no-ops", patches[i].bytes[n] == 0x90);
        }
        offset += (u32)site->repl_len + 5;
    }

    /* Golden bytes for the first site with the page at 0x02340000: jump from 0x0041FEB5 to the page. */
    {
        const u8 expect[5] = { 0xE9, 0x46, 0x01, 0xF2, 0x01 }; /* 0x02340000 - 0x0041FEBA = 0x01F20146 */
        CHECK("golden jump bytes for site 1", memcmp(patches[0].bytes, expect, 5) == 0);
    }
    /* A page below the game (distance wraps around) must work too. */
    used = rl_build_group(&rl_memfix, 0, buf, sizeof buf, 0x00010000, patches);
    CHECK("wrap-around jump is right", rel32_target(patches[1].bytes, rl_memfix.sites[1].va) == 0x00010000 + 18);
    CHECK("too small a buffer is refused", rl_build_group(&rl_memfix, 0, buf, 100, page, patches) == RL_BUILD_FAILED);
    CHECK("no buffer is refused for stubs", rl_build_group(&rl_memfix, 0, 0, 0, page, patches) == RL_BUILD_FAILED);
}

static void test_wide(void)
{
    struct rl_patch patches[RL_GROUP_MAX];
    struct rl_values v;
    /* cmp eax,W / jne +0x12 / cmp dword [esp+8],H  with the three sizes Relight accepts. */
    static const u8 w1920x1080[15] = { 0x3D, 0x80, 0x07, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0x38, 0x04, 0x00, 0x00 };
    static const u8 w1920x1200[15] = { 0x3D, 0x80, 0x07, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0xB0, 0x04, 0x00, 0x00 };
    static const u8 w3840x2160[15] = { 0x3D, 0x00, 0x0F, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0x70, 0x08, 0x00, 0x00 };

    CHECK("wide is one in-place site of 15 bytes at the validator", rl_wide.count == 1 && rl_wide.sites[0].kind == RL_INPLACE
        && rl_wide.sites[0].va == 0x005F0C64 && rl_wide.sites[0].orig_len == 15);

    v.width = 1920; v.height = 1080;
    CHECK("wide needs no stub buffer", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == 0);
    CHECK("golden bytes 1920x1080", patches[0].len == 15 && memcmp(patches[0].bytes, w1920x1080, 15) == 0);
    v.height = 1200;
    CHECK("builds 1920x1200", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == 0);
    CHECK("golden bytes 1920x1200", memcmp(patches[0].bytes, w1920x1200, 15) == 0);
    v.width = 3840; v.height = 2160;
    CHECK("builds 3840x2160", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == 0);
    CHECK("golden bytes 3840x2160", memcmp(patches[0].bytes, w3840x2160, 15) == 0);

    /* Only the two numbers differ from the original. */
    {
        u32 n, differ = 0;
        for (n = 0; n < 15; n++) {
            differ += patches[0].bytes[n] != rl_wide.sites[0].orig[n];
        }
        CHECK("only bytes of the two numbers change", differ <= 4 && patches[0].bytes[0] == 0x3D && patches[0].bytes[5] == 0x75);
    }

    /* The sizes M5f added build too, with their own two numbers (2560x1440: 0x0A00, 0x05A0). */
    {
        static const u32 added[4][2] = { { 1600, 900 }, { 1680, 1050 }, { 2560, 1440 }, { 2560, 1600 } };
        static const u8 w2560x1440[15] = { 0x3D, 0x00, 0x0A, 0x00, 0x00, 0x75, 0x12, 0x81, 0x7C, 0x24, 0x08, 0xA0, 0x05, 0x00, 0x00 };
        u32 k;
        for (k = 0; k < 4; k++) {
            v.width = added[k][0]; v.height = added[k][1];
            CHECK("builds an added size", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == 0
                && patches[0].bytes[1] == (u8)added[k][0] && patches[0].bytes[2] == (u8)(added[k][0] >> 8)
                && patches[0].bytes[11] == (u8)added[k][1] && patches[0].bytes[12] == (u8)(added[k][1] >> 8));
        }
        v.width = 2560; v.height = 1440;
        rl_build_group(&rl_wide, &v, 0, 0, 0, patches);
        CHECK("golden bytes 2560x1440", memcmp(patches[0].bytes, w2560x1440, 15) == 0);
    }

    /* A size that is not on the list is never written into the game. */
    v.width = 1366; v.height = 768;
    CHECK("a size off the list builds nothing", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);
    v.width = 1920; v.height = 0;
    CHECK("half a size builds nothing", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);
    CHECK("no values builds nothing", rl_build_group(&rl_wide, 0, 0, 0, 0, patches) == RL_BUILD_FAILED);
    CHECK("the list is exactly seven sizes", rl_size_allowed(1600, 900) && rl_size_allowed(1680, 1050) && rl_size_allowed(1920, 1080)
        && rl_size_allowed(1920, 1200) && rl_size_allowed(2560, 1440) && rl_size_allowed(2560, 1600) && rl_size_allowed(3840, 2160)
        && !rl_size_allowed(800, 600) && !rl_size_allowed(2560, 1080) && !rl_size_allowed(1366, 768) && !rl_size_allowed(1440, 2560)
        && !rl_size_allowed(1080, 1920) && !rl_size_allowed(0, 0));
}

static void test_cfg_numbers(void)
{
    struct rl_cfg c = parse("enabled=1\r\nwidth=1920\r\nheight=1200\r\n");
    CHECK("cfg size read", c.width == 1920 && c.height == 1200);
    c = parse("width=3840\nheight=2160");
    CHECK("cfg size without final newline", c.width == 3840 && c.height == 2160);
    c = parse("width=1920\n");
    CHECK("cfg half a size is no size", c.width == 0 && c.height == 0);
    c = parse("width=1366\nheight=768\n");
    CHECK("cfg size off the list is no size", c.width == 0 && c.height == 0);
    c = parse("width=1920x\nheight=1200\n");
    CHECK("cfg digits only", c.width == 0);
    c = parse("width=001920\nheight=1200\n");
    CHECK("cfg at most five digits", c.width == 0);
    c = parse("width=-1920\nheight=1200\n");
    CHECK("cfg no sign", c.width == 0);
    c = parse("width=\nheight=1200\n");
    CHECK("cfg empty number", c.width == 0);
    c = parse("widthx=1920\nheight=1200\nwidth =1920\n");
    CHECK("cfg key must match exactly", c.width == 0);
    c = parse("width=99999\nheight=99999\n");
    CHECK("cfg big numbers do not overflow into a valid size", c.width == 0);
    c = parse("enabled=1\nk1dc=1\nmemfix=1\n");
    CHECK("cfg without a size leaves wide off", c.enabled && c.width == 0 && c.height == 0);
}

/* Loader 12: the interface scaler is gone, and with it the ui, uifonts and uirows keys. A file
 * from 1.1.0-rc.1 (ui=2 uifonts=1 uirows=1 with its size and hud=1) or from rc.8 (ui=4) is read
 * exactly as the same file without those lines: every setting the same, nothing more taken. */
static void test_cfg_old_ui_keys(void)
{
    static const char *const with[] = {
        "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1\r\n",
        "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\nuifonts=1\r\nuirows=1\r\nsavefix=2\r\n",
        "enabled=1\nwidth=1920\nheight=1200\nui=4\nuifonts=1\nuirows=1\n",
        "ui=1\nenabled=1\nwidth=1600\nheight=900\nhud=1\nuifonts=1\n",
    };
    static const char *const without[] = {
        "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=2560\r\nheight=1440\r\nhud=1\r\n",
        "enabled=1\r\nk1dc=1\r\nmemfix=1\r\nwidth=3840\r\nheight=2160\r\nhud=1\r\nsavefix=2\r\n",
        "enabled=1\nwidth=1920\nheight=1200\n",
        "enabled=1\nwidth=1600\nheight=900\nhud=1\n",
    };
    u32 i;
    for (i = 0; i < sizeof with / sizeof with[0]; i++) {
        struct rl_cfg a, b;
        memset(&a, 0xA5, sizeof a);     /* a field the parser left unset would differ; rl_cfg is seven 4-byte fields, no padding */
        memset(&b, 0xA5, sizeof b);
        rl_cfg_parse(with[i], (u32)strlen(with[i]), &a);
        rl_cfg_parse(without[i], (u32)strlen(without[i]), &b);
        CHECK("cfg: old ui, uifonts and uirows lines change no setting (loader 12)", memcmp(&a, &b, sizeof a) == 0);
    }
    {
        struct rl_cfg c = parse("enabled=1\nwidth=2560\nheight=1440\nhud=1\nui=2\nuifonts=1\nuirows=1\n");
        CHECK("cfg: an rc.1 file keeps its size and the HUD pinning", c.enabled && c.width == 2560 && c.height == 1440 && c.hud && !c.k1dc && !c.memfix && c.savefix == 0);
    }
}

/* A fix kind the loader does not know builds nothing (loader 12: RL_FIX_SCALE, kind 3, is gone;
 * before, any kind but width wrote the height). Width and height still build. */
static void test_fix_kinds(void)
{
    static const u8 four[4] = { 0x80, 0x02, 0x00, 0x00 };
    struct rl_site site = { 0x0040AA65, RL_INPLACE, 4, 4, four, four, { { RL_FIX_WIDTH, 0 }, { 0, 0 } }, 0 };
    const struct rl_group group = { "test", &site, 1 };
    struct rl_patch patches[RL_GROUP_MAX];
    struct rl_values v;
    u8 kind;
    memset(&v, 0, sizeof v);
    v.width = 1920; v.height = 1080;
    CHECK("a width fix builds", rl_build_group(&group, &v, 0, 0, 0, patches) == 0 && memcmp(patches[0].bytes, "\x80\x07\x00\x00", 4) == 0);
    site.fix[0].kind = RL_FIX_HEIGHT;
    CHECK("a height fix builds", rl_build_group(&group, &v, 0, 0, 0, patches) == 0 && memcmp(patches[0].bytes, "\x38\x04\x00\x00", 4) == 0);
    for (kind = 3; kind != 0; kind++) {
        site.fix[0].kind = kind;
        memset(patches, 0x5A, sizeof patches);
        if (rl_build_group(&group, &v, 0, 0, 0, patches) != RL_BUILD_FAILED) {
            printf("  fix kind %u built\n", (unsigned)kind);
            CHECK("a fix kind the loader does not know builds nothing", 0);
            break;
        }
    }
    site.fix[0].kind = RL_FIX_WIDTH;
    site.fix[1].kind = 3;
    site.fix[1].offset = 0;
    CHECK("... also as the second fix of a site", rl_build_group(&group, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);
}

/* A tiny program image as Windows would map it: headers, then an import table for two DLLs. */
static u32 build_image(u8 *image, u32 size)
{
    u32 pe = 0x80, opt = pe + 24, table = 0x400, at;
    memset(image, 0, size);
    image[0] = 'M'; image[1] = 'Z';
    image[0x3C] = (u8)pe;
    memcpy(image + pe, "PE\0\0", 4);
    image[opt] = 0x0B; image[opt + 1] = 0x01;
    image[opt + 0x68] = (u8)table; image[opt + 0x69] = (u8)(table >> 8);
    /* record 0: user32.dll with one import; record 1: KERNEL32.dll with three (one by number) */
    #define PUT32(off, v) do { image[(off)] = (u8)(v); image[(off) + 1] = (u8)((v) >> 8); image[(off) + 2] = 0; image[(off) + 3] = (u8)((v) >> 24); } while (0)
    PUT32(table + 0, 0x500); PUT32(table + 12, 0x600); PUT32(table + 16, 0x700);
    PUT32(table + 20, 0x520); PUT32(table + 32, 0x610); PUT32(table + 36, 0x720);
    strcpy((char *)image + 0x600, "user32.dll");
    strcpy((char *)image + 0x610, "KERNEL32.dll");
    PUT32(0x500, 0x800);
    PUT32(0x520, 0x820); PUT32(0x524, 0x80000010u); PUT32(0x528, 0x840);
    at = 0x800; strcpy((char *)image + at + 2, "GetVersion");          /* in user32 on purpose */
    at = 0x820; strcpy((char *)image + at + 2, "GetCommandLineA");
    at = 0x840; strcpy((char *)image + at + 2, "GetStartupInfoA");
    #undef PUT32
    return size;
}

static void test_imports(void)
{
    static u8 image[0x1000];
    u32 size = build_image(image, sizeof image);
    u32 cut;

    CHECK("finds a kernel32 import by name, whatever the case of the dll name",
        rl_find_import(image, size, "kernel32.dll", "GetCommandLineA") == 0x720);
    CHECK("finds the entry after one imported by number", rl_find_import(image, size, "kernel32.dll", "GetStartupInfoA") == 0x728);
    CHECK("function names are case-sensitive", rl_find_import(image, size, "kernel32.dll", "getcommandlinea") == 0);
    CHECK("a name must match whole", rl_find_import(image, size, "kernel32.dll", "GetCommandLine") == 0);
    CHECK("not found in the wrong dll", rl_find_import(image, size, "kernel32.dll", "GetVersion") == 0);
    CHECK("absent import", rl_find_import(image, size, "kernel32.dll", "GetVersionExA") == 0);
    CHECK("not a program", rl_find_import((const u8 *)"hello", 5, "kernel32.dll", "GetVersion") == 0);

    /* Cut the image short at every length, and damage every byte: it must never read outside.
     * Each try gets a heap copy of exactly the length it is told, so the address checker stops
     * the run at the first byte read past the end (finding H-T7: the same 4 KB buffer for every
     * length could not show that). */
    for (cut = 0; cut <= size; cut++) {
        u8 *copy = (u8 *)malloc(cut == 0 ? 1 : cut);
        memcpy(copy, image, cut);
        (void)rl_find_import(copy, cut, "kernel32.dll", "GetStartupInfoA");
        free(copy);
    }
    for (cut = 0; cut < 0x900; cut++) {
        u8 *copy = (u8 *)malloc(size);
        u32 value;
        memcpy(copy, image, size);
        for (value = 0; value < 0x100; value += 0x7F) {
            copy[cut] = (u8)value;
            (void)rl_find_import(copy, size, "kernel32.dll", "GetStartupInfoA");
        }
        free(copy);
    }
    /* Names that run to the very end of the image, with no zero after them. */
    {
        u8 *copy = (u8 *)malloc(size);
        memcpy(copy, image, size);
        memset(copy + 0x610, 'K', size - 0x610);
        CHECK("a dll name without an end is no match", rl_find_import(copy, size, "kernel32.dll", "GetStartupInfoA") == 0);
        memcpy(copy, image, size);
        memset(copy + 0x842, 'G', size - 0x842);
        CHECK("a function name without an end is no match", rl_find_import(copy, size, "kernel32.dll", "GetStartupInfoA") == 0);
        free(copy);
    }
}

static int ui_off_seen;

static int guard(const char *log, u32 *strikes)
{
    return rl_guard(log, (u32)strlen(log), strikes, &ui_off_seen);
}

static void test_guard(void)
{
    u32 strikes = 99;
    CHECK("no earlier log: go", guard("", &strikes) == 0 && strikes == 0);
    CHECK("a healthy start: go", guard("relight-loader 2 strikes=0\r\napplying\r\nmemfix applied 4/4\r\nhealthy\r\nexit\r\n", &strikes) == 0 && strikes == 0);
    CHECK("closed normally within half a minute: go", guard("relight-loader 2 strikes=0\r\napplying\r\nexit\r\n", &strikes) == 0 && strikes == 0);
    CHECK("died after applying: skip, one strike", guard("relight-loader 2 strikes=0\r\napplying\r\nmemfix applied 4/4\r\n", &strikes) == 1 && strikes == 1);
    CHECK("the skipped start keeps the strike and the next one tries again",
        guard("relight-loader 2 strikes=1\r\nstopped: the last start did not finish\r\nexit\r\n", &strikes) == 0 && strikes == 1);
    CHECK("died again: two strikes, skip", guard("relight-loader 2 strikes=1\r\napplying\r\n", &strikes) == 1 && strikes == 2);
    CHECK("two strikes stay off", guard("relight-loader 2 strikes=2\r\nstopped: two starts\r\nexit\r\n", &strikes) == 1 && strikes == 2);
    CHECK("a good start after one strike clears it", guard("relight-loader 2 strikes=1\r\napplying\r\nhealthy\r\n", &strikes) == 0 && strikes == 0);
    CHECK("a start that never got to applying is not a strike", guard("relight-loader 2 strikes=0\r\nstopped: switched off in relight.cfg\r\n", &strikes) == 0 && strikes == 0);
    CHECK("an M2 log (no count) reads as zero", guard("relight-loader 1\r\nk1dc loaded\r\nmemfix applied 4/4 waited=3 ms\r\ndone\r\n", &strikes) == 0 && strikes == 0);
    CHECK("words inside other lines do not count", guard("relight-loader 2 strikes=0\r\nnot applying\r\nunhealthy\r\n", &strikes) == 0);
    CHECK("the count does not run away", guard("relight-loader 2 strikes=9\r\napplying\r\n", &strikes) == 1 && strikes == 9);
}

/* ---- Memory that is only partly readable, for the code that reads the game's own image (H-N16,
 * H-C36): a few pages, any of them "unreadable" for the question the loader asks and poisoned
 * for the address checker, so a read that was not asked about first stops the run. */
#if defined(__has_feature)
#if __has_feature(address_sanitizer)
#include <sanitizer/asan_interface.h>
#define PAGE_POISON(p, n) ASAN_POISON_MEMORY_REGION((p), (n))
#define PAGE_UNPOISON(p, n) ASAN_UNPOISON_MEMORY_REGION((p), (n))
#endif
#endif
#ifndef PAGE_POISON
#define PAGE_POISON(p, n) ((void)(p), (void)(n))
#define PAGE_UNPOISON(p, n) ((void)(p), (void)(n))
#endif
#define PAGES 3u
static _Alignas(4096) u8 paged[PAGES * 4096];
static u32 paged_base;      /* the address (or 0 for an offset) the questions are asked in */
static u32 paged_bad;       /* bit n: page n cannot be read */
static u32 paged_asks;

static int paged_readable(u32 at)
{
    paged_asks++;
    at -= paged_base;
    return at < sizeof paged && (paged_bad & (1u << (at >> 12))) == 0;
}

static void paged_set(u32 bad)
{
    u32 i;
    PAGE_UNPOISON(paged, sizeof paged);
    paged_bad = bad;
    paged_asks = 0;
    for (i = 0; i < PAGES; i++) {
        if (bad & (1u << i)) {
            PAGE_POISON(paged + i * 4096, 4096);
        }
    }
}

static void put32(u8 *p, u32 v)
{
    p[0] = (u8)v; p[1] = (u8)(v >> 8); p[2] = (u8)(v >> 16); p[3] = (u8)(v >> 24);
}

/* An image of three pages: the headers in the first, the import table, its lists and the DLL's
 * name in the second, the function names in the third; one name starts at the end of the second
 * page and runs into the third. */
static void build_paged_image_at(u32 pe, u32 table, u32 list, u32 dll, u32 names)
{
    u32 opt = pe + 24;
    paged_set(0);
    paged_base = 0;
    memset(paged, 0, sizeof paged);
    paged[0] = 'M'; paged[1] = 'Z';
    put32(paged + 0x3C, pe);
    memcpy(paged + pe, "PE\0\0", 4);
    paged[opt] = 0x0B; paged[opt + 1] = 0x01;
    put32(paged + opt + 0x68, table);
    put32(paged + table, list); put32(paged + table + 12, dll); put32(paged + table + 16, table + 0x300);
    strcpy((char *)paged + dll, "KERNEL32.dll");
    put32(paged + list, names); put32(paged + list + 4, names + 0x20); put32(paged + list + 8, 0x1FF6);
    strcpy((char *)paged + names + 2, "GetVersion");
    strcpy((char *)paged + names + 0x22, "GetCommandLineA");
    strcpy((char *)paged + 0x1FF8, "GetStartupInfoA");     /* eight characters in page 1, the rest in page 2 */
}

static void build_paged_image(void)
{
    build_paged_image_at(0x80, 0x1400, 0x1500, 0x1600, 0x2800);
}

/* H-N16: the game's import table is walked under the loader lock; a page of it that cannot be
 * read must give "not found", not a fault. */
static void test_imports_unreadable(void)
{
    static const char *const names[] = { "GetVersion", "GetCommandLineA", "GetStartupInfoA", "GetVersionExA" };
    u32 i, bad;
    build_paged_image();
    CHECK("three pages, all readable: found as without the question", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetVersion", paged_readable) == 0x1700
        && rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0x1704
        && rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetStartupInfoA", paged_readable) == 0x1708);
    CHECK("... and the question was asked", paged_asks != 0);
    for (i = 0; i < 4; i++) {
        CHECK("no question, or every page readable: the same answer", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", names[i], 0) == rl_find_import(paged, sizeof paged, "kernel32.dll", names[i])
            && rl_find_import_checked(paged, sizeof paged, "kernel32.dll", names[i], paged_readable) == rl_find_import(paged, sizeof paged, "kernel32.dll", names[i]));
    }
    /* Every set of unreadable pages: nothing in them is read (the address checker watches), and a
     * name is found only when every page on the way to it can be read. */
    for (bad = 1; bad < (1u << PAGES); bad++) {
        paged_set(bad);
        for (i = 0; i < 3; i++) {
            u32 got = rl_find_import_checked(paged, sizeof paged, "kernel32.dll", names[i], paged_readable);
            /* page 0 holds the headers, page 1 the table; page 2 the names (GetStartupInfoA is looked at
             * last, after the two names of page 2 were compared and found different) */
            CHECK("an unreadable page on the way: not found", got == 0);
        }
    }
    paged_set(4);
    CHECK("the headers and the table readable, the names not: the walk stops at the first name", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetVersion", paged_readable) == 0);
    /* The name that crosses into the unreadable page, as the first entry of the list. */
    put32(paged + 0x1500, 0x1FF6);
    CHECK("a name that runs into an unreadable page is no match, and is read no further", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetStartupInfoA", paged_readable) == 0);
    paged_set(0);
    CHECK("... and is found when that page can be read", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetStartupInfoA", paged_readable) == 0x1700);
    /* Each part on a page of its own, that page unreadable: the list of names ... */
    build_paged_image_at(0x80, 0x1400, 0x2900, 0x1600, 0x1800);
    CHECK("the list of names on the third page: found", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0x1704);
    paged_set(4);
    CHECK("... and not read when that page is unreadable", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0);
    /* ... the PE header ... */
    build_paged_image_at(0x1080, 0x2400, 0x2500, 0x2600, 0x2800);
    CHECK("the PE header on the second page: found", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0x2704);
    paged_set(2);
    CHECK("... and not read when that page is unreadable", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0);
    /* ... and the DLL's name. */
    build_paged_image_at(0x80, 0x1400, 0x1500, 0x2600, 0x1800);
    CHECK("the DLL's name on the third page: found", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0x1704);
    paged_set(4);
    CHECK("... and not read when that page is unreadable", rl_find_import_checked(paged, sizeof paged, "kernel32.dll", "GetCommandLineA", paged_readable) == 0);
    paged_set(0);
}

/* The game's headers (rl_game_headers: what check_game in loader.c reads from the first page of
 * the exe). One page as the Steam build has it, with knobs for what an odd file could say. */
#define GAME_IMAGE 0x004C3000u
static void game_page(u8 *page, u32 pe, u32 optional_size, u32 code_rva, u32 code_size)
{
    u32 section = pe + 24 + optional_size;
    memset(page, 0, 4096);
    page[0] = 'M'; page[1] = 'Z';
    put32(page + 0x3C, pe);
    if (pe > 4096 - 24 - 60) {
        return;
    }
    memcpy(page + pe, "PE\0\0", 4);
    page[pe + 6] = 5;
    page[pe + 20] = (u8)optional_size; page[pe + 21] = (u8)(optional_size >> 8);
    put32(page + pe + 24 + 56, GAME_IMAGE);
    if (section > 4096 - 5 * 40) {
        return;
    }
    memcpy(page + section, ".text", 5);
    put32(page + section + 8, code_size);
    put32(page + section + 12, code_rva);
    memcpy(page + section + 3 * 40, ".bind", 5);
}

static void test_game_headers(void)
{
    u8 *page = (u8 *)malloc(4096);      /* exactly a page: a read past it stops the run */
    u32 rva = 1, size = 1, cut, at;
    const char *why;
    game_page(page, 0x108, 0xE0, 0x1000, 0x334000);
    CHECK("the game's headers: known, and the code section's place", rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size) == 0 && rva == 0x1000 && size == 0x334000);
    #define REFUSED(what, change, text) do { game_page(page, 0x108, 0xE0, 0x1000, 0x334000); rva = size = 7; change; why = rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size); \
        CHECK(what, why != 0 && strcmp(why, text) == 0 && rva == 7 && size == 7); } while (0)
    REFUSED("no MZ", page[0] = 'X', "no MZ header");
    REFUSED("a PE offset past 0x800", put32(page + 0x3C, 0x801), "odd PE offset");
    REFUSED("a huge PE offset", put32(page + 0x3C, 0xFFFFFFF0u), "odd PE offset");
    REFUSED("no PE", page[0x108] = 'Q', "no PE header");
    REFUSED("six sections", page[0x108 + 6] = 6, "not five sections");
    REFUSED("another image size", put32(page + 0x108 + 24 + 56, GAME_IMAGE + 0x1000), "unexpected image size");
    REFUSED("no .bind", page[0x108 + 24 + 0xE0 + 3 * 40 + 1] = 'x', "no .bind section");
    /* M6/FR INT-001: SizeOfOptionalHeader is the file's word for where the section table is. */
    REFUSED("an optional header size that puts the section table past the page", (page[0x108 + 20] = 0xFF, page[0x108 + 21] = 0xFF), "odd optional header size");
    REFUSED("... by one byte", (page[0x108 + 20] = (u8)(4096 - 0x108 - 24 - 200 + 1), page[0x108 + 21] = (u8)((4096 - 0x108 - 24 - 200 + 1) >> 8)), "odd optional header size");
    game_page(page, 0x108, 4096 - 0x108 - 24 - 200, 0x1000, 0x334000);
    CHECK("a section table that ends exactly with the page is read", rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size) == 0 && rva == 0x1000);
    game_page(page, 0x800, 0xE0, 0x1000, 0x334000);
    CHECK("the largest PE offset still fits", rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size) == 0);
    /* ... and the code section it describes must lie inside the image. */
    REFUSED("a code section at 0", put32(page + 0x108 + 24 + 0xE0 + 12, 0), "odd code section");
    REFUSED("a code section that starts past the image", put32(page + 0x108 + 24 + 0xE0 + 12, GAME_IMAGE), "odd code section");
    REFUSED("an empty code section", put32(page + 0x108 + 24 + 0xE0 + 8, 0), "odd code section");
    REFUSED("a code section that reaches past the image", put32(page + 0x108 + 24 + 0xE0 + 8, GAME_IMAGE - 0x1000 + 1), "odd code section");
    REFUSED("a code section whose end wraps round", put32(page + 0x108 + 24 + 0xE0 + 8, 0xFFFFF000u), "odd code section");
    #undef REFUSED
    game_page(page, 0x108, 0xE0, 0x1000, GAME_IMAGE - 0x1000);
    CHECK("a code section up to the image's last byte is taken", rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size) == 0 && size == GAME_IMAGE - 0x1000);
    /* Fewer bytes than a page, and every byte damaged: never a read outside what it was given. */
    game_page(page, 0x108, 0xE0, 0x1000, 0x334000);
    for (cut = 0; cut < 4096; cut++) {
        u8 *copy = (u8 *)malloc(cut == 0 ? 1 : cut);
        memcpy(copy, page, cut);
        if (rl_game_headers(copy, cut, GAME_IMAGE, &rva, &size) == 0 && cut < 0x108 + 24 + 0xE0 + 200) {
            CHECK("headers cut short are not the game's", 0);
        }
        free(copy);
    }
    for (at = 0; at < 0x108 + 24 + 0xE0 + 200; at++) {
        u32 value;
        for (value = 0; value < 0x100; value += 0x55) {
            u8 was = page[at];
            page[at] = (u8)value;
            if (rl_game_headers(page, 4096, GAME_IMAGE, &rva, &size) == 0 && (rva == 0 || rva >= GAME_IMAGE || size == 0 || size > GAME_IMAGE - rva)) {
                CHECK("a damaged header never gives a code section outside the image", 0);
            }
            page[at] = was;
        }
    }
    CHECK("no page, no outputs: refused", rl_game_headers(0, 4096, GAME_IMAGE, &rva, &size) != 0 && rl_game_headers(page, 4096, GAME_IMAGE, 0, &size) != 0);
    free(page);
}

/* Synchro's 28 sites (third_party/k1dc/MANIFEST.json). Ours must not share a byte or a 4 KB page
 * with any of them: both patchers change page protection while they write. */
static const u32 k1dc_sites[28][2] = {
    { 0x004260D9, 6 }, { 0x004264A2, 9 }, { 0x00426529, 13 }, { 0x00428859, 5 }, { 0x0042BC21, 6 },
    { 0x0042BCB5, 6 }, { 0x0042BD3F, 6 }, { 0x0042BDD0, 6 }, { 0x0042BE3A, 6 }, { 0x004367D4, 5 },
    { 0x004373BD, 5 }, { 0x0043D0F2, 5 }, { 0x0044DF8E, 5 }, { 0x0045F7E7, 2 }, { 0x0045FA6C, 2 },
    { 0x00470D51, 5 }, { 0x00470EB6, 12 }, { 0x00474FCA, 5 }, { 0x004755A8, 5 }, { 0x0048741B, 5 },
    { 0x0048AB8F, 5 }, { 0x0048AD63, 5 }, { 0x0048AE0E, 5 }, { 0x0048B537, 5 }, { 0x0048B544, 5 },
    { 0x0048B5D4, 5 }, { 0x0048C59A, 5 }, { 0x00740968, 23 },
};

static void test_disjoint(void)
{
    /* Every group the loader applies (loader 12: the interface scaler's four are gone). */
    const struct rl_group *groups[5] = { &rl_memfix, &rl_wide, &rl_uinames, &rl_savefix, &rl_hud };
    u32 g, h, i, j;
    for (g = 0; g < 5; g++) {
        for (i = 0; i < groups[g]->count; i++) {
            const struct rl_site *a = &groups[g]->sites[i];
            u32 first = a->va >> 12;
            u32 last = (a->va + a->orig_len - 1) >> 12;
            for (j = 0; j < 28; j++) {
                u32 other_first = k1dc_sites[j][0] >> 12;
                u32 other_last = (k1dc_sites[j][0] + k1dc_sites[j][1] - 1) >> 12;
                CHECK("no page shared with the graphics fix", last < other_first || first > other_last);
            }
            for (h = 0; h < 5; h++) {
                for (j = 0; j < groups[h]->count; j++) {
                    const struct rl_site *b = &groups[h]->sites[j];
                    if (a != b) {
                        CHECK("our sites do not overlap each other", a->va + a->orig_len <= b->va || b->va + b->orig_len <= a->va);
                    }
                }
            }
        }
    }
}

static void test_guard_ui(void)
{
    u32 strikes = 0;
    /* Loader 12 never writes "applying ui"; a log of loader 11 or older that has it is judged as before. */
    CHECK("an old log, died after applying ui: only the interface step goes off", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\nmemfix applied 4/4\r\napplying ui\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("ui=off on the first line keeps it off", guard("relight-loader 3 strikes=0 ui=off\r\napplying\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 1);
    CHECK("an old log, a good start with the scaler leaves the step on (loader 3 wrote no exit)", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\napplying ui\r\nui applied s=2\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 0);
    CHECK("a loader 11 log, a good session with the scaler, closed normally, leaves the step on", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui applied s=2\r\nhealthy\r\nexit t=90000\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 0);
    CHECK("a loader 11 log, healthy, then ended without exit with the scaler in: the step goes off, no strike", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui applied s=2\r\nhealthy\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("a loader 11 log, observing, ended without exit: the step goes off too", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui observing\r\nhealthy\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("the HUD alone, healthy, ended without exit: nothing held against it (its five-second watch held)", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\nhud hooks in\r\nhud applied\r\nhealthy\r\napplying hud t=40000\r\nhud held\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 0);
    CHECK("died before the interface step: an ordinary strike, the step not blamed", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\n", &strikes) == 1 && strikes == 1 && ui_off_seen == 0);
    CHECK("ui=off does not appear from text further down", guard("relight-loader 3 strikes=0 ui=on\r\nui=off\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 0);
    CHECK("two earlier strikes still stay off", guard("relight-loader 3 strikes=2 ui=on\r\napplying\r\napplying ui\r\n", &strikes) == 1);
    CHECK("a loader 12 log, died after the HUD was changed: only the interface step goes off", guard("relight-loader 12 strikes=0 ui=on\r\napplying t=16\r\ngate reached\r\nhud hooks in\r\nhud applied\r\ndone\r\napplying hud t=40000\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("a loader 12 log, healthy, ended without exit, the HUD held: nothing held against it", guard("relight-loader 12 strikes=0 ui=on\r\napplying t=16\r\nhud hooks in\r\nhud applied\r\nhealthy\r\napplying hud t=40000\r\nhud held\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 0);
}

/* A pretend ReadFile over a log in memory, for the loader's own read loop (rl_guard_read in
 * guard.c, which crash_guard in loader.c calls with the real ReadFile): at most `most` bytes per
 * read; the read number fail_at (1 = the first) fails. */
struct log_reader {
    const char *log;
    u32 len, at, most, fail_at, calls, most_room;
};

static int read_log(void *from, u8 *buffer, u32 room, u32 *got)
{
    struct log_reader *r = (struct log_reader *)from;
    u32 n = r->len - r->at;
    r->calls++;
    if (room > r->most_room) {
        r->most_room = room;
    }
    if (r->calls == r->fail_at) {
        return 0;
    }
    if (n > room) {
        n = room;
    }
    if (n > r->most) {
        n = r->most;
    }
    memcpy(buffer, r->log + r->at, n);
    r->at += n;
    *got = n;
    return 1;
}

/* A log that never ends, and a ReadFile that claims more bytes than there was room for. */
static int read_endless(void *from, u8 *buffer, u32 room, u32 *got)
{
    ++*(u32 *)from;
    memset(buffer, 'x', room);
    buffer[room - 1] = '\n';
    *got = room;
    return 1;
}

static int read_lying(void *from, u8 *buffer, u32 room, u32 *got)
{
    u32 *calls = (u32 *)from;
    memset(buffer, 'y', room);
    *got = ++*calls == 1 ? room + 4096 : 0;
    return 1;
}

/* Appends to a test log and counts only what fits: a cut write fails the test instead of moving the
 * end past the buffer (CodeQL cpp/overflowing-snprintf). */
__attribute__((format(printf, 4, 5)))
static void append_log(char *buf, u32 cap, u32 *len, const char *fmt, ...)
{
    va_list args;
    int n;
    if (*len >= cap) {
        CHECK("the test log fits its buffer", 0);
        return;
    }
    va_start(args, fmt);
    n = vsnprintf(buf + *len, cap - *len, fmt, args);
    va_end(args);
    CHECK("the test log fits its buffer", n >= 0 && (u32)n < cap - *len);
    if (n > 0)
        *len += (u32)n < cap - *len ? (u32)n : cap - *len - 1;
}

static void test_guard_long_log(void)
{
    /* A healthy session with the scaler on (a log of an old loader: loader 12 has none) wrote far
     * more than four thousand characters before "healthy". Read in pieces, as the loader does, it
     * must still be seen as healthy. */
    static char log[60000];
    struct rl_guard_seen seen;
    u32 len = 0, strikes = 9, i;
    int ui_off = 1;
    char piece[512];
    append_log(log, sizeof log, &len, "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\napplying ui\r\nui applied s=2\r\n");
    for (i = 0; i < 400; i++) {
        append_log(log, sizeof log, &len, "layout 0x%08X inventory\r\npanel 0x%08X 0,0,640,480 controls=37 scaled\r\n", i, i);
    }
    CHECK("the test log is long", len > 20000);
    append_log(log, sizeof log, &len, "healthy\r\n");

    {
        struct log_reader from = { log, len, 0, 512, 0, 0, 0 };
        CHECK("a long log is read to its end", rl_guard_read(&seen, read_log, &from, (u8 *)piece, sizeof piece) == 1 && from.at == len);
    }
    CHECK("a long healthy log read in pieces is healthy", rl_guard_decide(&seen, &strikes, &ui_off) == 0 && strikes == 0 && ui_off == 0);

    /* The same log without the last line: the game died with the scaler in. */
    len -= 9;
    CHECK("the same log cut before healthy: the interface step goes off, nothing else", rl_guard(log, len, &strikes, &ui_off) == 0 && ui_off == 1 && strikes == 0);
    CHECK("whole lines", rl_guard_whole_lines("ab\ncd", 5) == 3 && rl_guard_whole_lines("abcd", 4) == 0 && rl_guard_whole_lines("ab\n", 3) == 3);
}

/* The loader reads the log as it comes from ReadFile (crash_guard in loader.c, through
 * rl_guard_read): every piece is fed as it is. ReadFile may return fewer bytes than asked, and a
 * line may be longer than the buffer: the answer must still be the one the whole log gives
 * (finding H-N20, found by fuzzing). This runs the loader's own loop, not a copy of it (M6/IMP-04). */
static int guard_in_reads(const char *log, u32 len, u32 cap, u32 most, u32 *strikes, int *ui_off)
{
    struct rl_guard_seen seen;
    struct log_reader from = { log, len, 0, most, 0, 0, 0 };
    u8 *buffer = (u8 *)malloc(cap);     /* exactly cap bytes: one byte more read or written stops the run */
    int read = rl_guard_read(&seen, read_log, &from, buffer, cap);
    free(buffer);
    CHECK("the read loop reads to the end and never asks for more than the buffer holds", read == 1 && from.at == len && from.most_room <= cap);
    return rl_guard_decide(&seen, strikes, ui_off);
}

/* The loop itself: a read that fails is told apart from the end of the log (the loader then
 * applies nothing: "exists but unreadable"), and a log without end is given up on. */
static void test_guard_read(void)
{
    static const char log[] = "relight-loader 9 strikes=1 ui=on\r\napplying t=40\r\ngate reached\r\nhealthy\r\n\r\nexit t=90000\r\n";
    struct rl_guard_seen seen;
    u8 buffer[16];
    u32 strikes = 9, calls = 0;
    int ui_off = 1;
    {
        struct log_reader from = { log, (u32)strlen(log), 0, 16, 0, 0, 0 };
        CHECK("read to the end: 1", rl_guard_read(&seen, read_log, &from, buffer, sizeof buffer) == 1);
        CHECK("... and the log says what it says", rl_guard_decide(&seen, &strikes, &ui_off) == 0 && strikes == 0 && ui_off == 0);
        CHECK("... one read past the last byte, which says the end", from.calls == ((u32)strlen(log) + 15) / 16 + 1);
    }
    {
        struct log_reader from = { log, (u32)strlen(log), 0, 16, 1, 0, 0 };
        CHECK("the first read fails: 0", rl_guard_read(&seen, read_log, &from, buffer, sizeof buffer) == 0 && from.calls == 1);
    }
    {
        struct log_reader from = { log, (u32)strlen(log), 0, 16, 3, 0, 0 };
        CHECK("a later read fails: 0, and no read after it", rl_guard_read(&seen, read_log, &from, buffer, sizeof buffer) == 0 && from.calls == 3);
    }
    {
        struct log_reader from = { "", 0, 0, 16, 0, 0, 0 };
        CHECK("an empty log: read, nothing seen", rl_guard_read(&seen, read_log, &from, buffer, sizeof buffer) == 1
            && rl_guard_decide(&seen, &strikes, &ui_off) == 0 && strikes == 0);
    }
    {
        /* Begun afresh on every call: what an earlier log said is not carried into this one. */
        struct log_reader died = { "relight-loader 9 strikes=0 ui=on\r\napplying\r\n", 44, 0, 5, 0, 0, 0 };
        struct log_reader none = { "", 0, 0, 5, 0, 0, 0 };
        CHECK("a died log", rl_guard_read(&seen, read_log, &died, buffer, sizeof buffer) == 1 && rl_guard_decide(&seen, &strikes, &ui_off) == 1 && strikes == 1);
        CHECK("... leaves nothing behind for the next", rl_guard_read(&seen, read_log, &none, buffer, sizeof buffer) == 1 && rl_guard_decide(&seen, &strikes, &ui_off) == 0 && strikes == 0);
    }
    CHECK("a log without end is given up on after 4096 pieces and one", rl_guard_read(&seen, read_endless, &calls, buffer, sizeof buffer) == 1 && calls == RL_GUARD_PIECES + 1);
    calls = 0;
    CHECK("a read that claims more than the room it was given is cut to the room", rl_guard_read(&seen, read_lying, &calls, buffer, sizeof buffer) == 1 && calls == 2);
    CHECK("no reader or no buffer: not read", rl_guard_read(&seen, 0, &calls, buffer, sizeof buffer) == 0 && rl_guard_read(&seen, read_lying, &calls, buffer, 0) == 0);
}

/* Loader 13 (M13): the log of a start that died is kept, as relight\relight.died.log, when the
 * start after it is skipped for it. The decision from whole logs, as crash_guard makes it. */
static int keep_for(const char *log)
{
    struct rl_guard_seen seen;
    u32 strikes = 0;
    int ui_off = 0, died, skip;
    rl_guard_begin(&seen);
    rl_guard_feed(&seen, log, (u32)strlen(log));
    died = rl_guard_died(&seen);
    skip = rl_guard_decide(&seen, &strikes, &ui_off);
    return rl_guard_keep_died(died, skip);
}

/* A pretend WriteFile into a buffer: takes at most `room` bytes, fails at the call it is told to,
 * and counts how often it was called (the loader creates the copy on the first call only). */
struct copy_sink {
    u8 *bytes;
    u32 room, len, calls, fail_at;
};

static int sink_put(void *to, const u8 *bytes, u32 len)
{
    struct copy_sink *sink = (struct copy_sink *)to;
    if (++sink->calls == sink->fail_at || len > sink->room - sink->len) {
        return 0;
    }
    memcpy(sink->bytes + sink->len, bytes, len);
    sink->len += len;
    return 1;
}

static void test_died_log(void)
{
    static const char died[] = "relight-loader 13 strikes=0 ui=on\r\napplying t=31\r\nk1dc loaded\r\nk1dc t=180\r\ngate reached\r\ngate t=212\r\ndone\r\nalive t=5031\r\n";
    static u8 big[3000], out[4096];
    u8 buffer[64];
    u32 copied = 7, i;

    CHECK("died, and this start skipped for it: kept", keep_for(died));
    CHECK("the second start in a row that died: kept too", keep_for("relight-loader 13 strikes=1 ui=on\r\napplying t=31\r\ngate reached\r\ngate t=200\r\ndone\r\n"));
    CHECK("a quick exit past the gate is a start that died: kept", keep_for("relight-loader 13 strikes=0 ui=on\r\napplying t=31\r\ngate reached\r\ngate t=60\r\ndone\r\n\r\nexit t=3000\r\n"));
    CHECK("the third start, switched off after a start that applied nothing: not kept (the copy of the one that died stays)",
        !keep_for("relight-loader 13 strikes=2 ui=on\r\nstopped: two starts in a row did not finish; switched off until 'relight install' is run\r\ndone\r\n\r\nexit t=8000\r\n"));
    CHECK("a start skipped after one that died: not kept, its log has no applying", !keep_for("relight-loader 13 strikes=1 ui=on\r\nstopped: the last start did not finish; nothing is applied this time\r\ndone\r\n"));
    CHECK("died with the HUD changed, count below two: this start runs, not kept",
        !keep_for("relight-loader 13 strikes=0 ui=on\r\napplying t=31\r\ngate reached\r\ndone\r\napplying hud t=41000\r\n"));
    CHECK("died with the HUD changed at two strikes: skipped for it, kept",
        keep_for("relight-loader 13 strikes=2 ui=on\r\napplying t=31\r\ngate reached\r\ndone\r\napplying hud t=41000\r\n"));
    CHECK("healthy: not kept", !keep_for("relight-loader 13 strikes=0 ui=on\r\napplying t=31\r\ngate reached\r\ngate t=212\r\ndone\r\nalive t=5031\r\nhealthy\r\n"));
    CHECK("an unreadable log (died unknown, skipped): not kept", !rl_guard_keep_died(0, 1));
    CHECK("the decision: died and skipped, nothing else", rl_guard_keep_died(1, 1) && !rl_guard_keep_died(1, 0) && !rl_guard_keep_died(0, 0));

    for (i = 0; i < sizeof big; i++) {
        big[i] = (u8)('a' + i % 26);
    }
    {
        struct log_reader from = { died, (u32)strlen(died), 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a short log is copied whole, byte for byte", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_WHOLE
            && copied == strlen(died) && sink.len == copied && memcmp(out, died, copied) == 0);
        CHECK("... and the buffer is never asked to hold more than it has", from.most_room <= sizeof buffer);
    }
    {
        /* ReadFile giving 7 bytes at most: the pieces are put as they come. */
        struct log_reader from = { (const char *)big, sizeof big, 0, 7, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("short reads: copied whole", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 4000, &copied) == RL_COPY_WHOLE
            && copied == sizeof big && memcmp(out, big, sizeof big) == 0);
    }
    {
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a log longer than the limit: its start is copied, up to the limit exactly, and it says cut",
            rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_CUT && copied == 1000 && sink.len == 1000
            && memcmp(out, big, 1000) == 0);
        CHECK("... the last read asks for no more than is left under the limit", from.at == 1001);
    }
    {
        struct log_reader from = { (const char *)big, 1000, 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a log of exactly the limit: whole", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_WHOLE && copied == 1000);
    }
    {
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 1, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("the first read fails: nothing is put, so no copy is created", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_READ_FAILED
            && copied == 0 && sink.calls == 0);
    }
    {
        struct log_reader from = { "", 0, 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("an empty log: nothing is put", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_WHOLE && copied == 0 && sink.calls == 0);
    }
    {
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 4, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a later read fails: what came before it is kept, and it says so", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 4000, &copied) == RL_COPY_READ_FAILED
            && copied == 3 * 64 && sink.len == copied && memcmp(out, big, copied) == 0);
    }
    {
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 1 };
        CHECK("the copy cannot be created or written: it stops at once", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 4000, &copied) == RL_COPY_PUT_FAILED
            && copied == 0 && from.calls == 1);
    }
    {
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 0, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 3 };
        CHECK("a later write fails: it stops there, the bytes written before are counted", rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 4000, &copied) == RL_COPY_PUT_FAILED
            && copied == 2 * 64 && from.calls == 3);
    }
    {
        u32 calls = 0;
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a read that claims more than it was given room for is cut to the room", rl_copy_log(read_lying, &calls, sink_put, &sink, buffer, sizeof buffer, 4000, &copied) == RL_COPY_WHOLE
            && copied == sizeof buffer && sink.len == sizeof buffer);
    }
    {
        /* At the limit, the read of the one byte that tells whole from cut fails. */
        struct log_reader from = { (const char *)big, sizeof big, 0, 64, 17, 0, 0 };
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("at the limit the read that tells whole from cut fails: a failed read, the bytes are in",
            rl_copy_log(read_log, &from, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_READ_FAILED && copied == 1000 && from.calls == 17);
    }
    {
        u32 calls = 0;
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        CHECK("a log without end stops at the limit", rl_copy_log(read_endless, &calls, sink_put, &sink, buffer, sizeof buffer, 1000, &copied) == RL_COPY_CUT && copied == 1000);
    }
    {
        struct copy_sink sink = { out, sizeof out, 0, 0, 0 };
        copied = 9;
        CHECK("no reader, no writer or no buffer: nothing is done", rl_copy_log(0, 0, sink_put, &sink, buffer, sizeof buffer, 10, &copied) == RL_COPY_READ_FAILED && copied == 0
            && rl_copy_log(read_lying, 0, 0, &sink, buffer, sizeof buffer, 10, &copied) == RL_COPY_READ_FAILED
            && rl_copy_log(read_lying, 0, sink_put, &sink, buffer, 0, 10, &copied) == RL_COPY_READ_FAILED
            && rl_copy_log(read_lying, 0, sink_put, &sink, buffer, sizeof buffer, 10, 0) == RL_COPY_READ_FAILED && sink.calls == 0);
    }
    CHECK("the loader keeps at most one MiB", RL_DIED_LOG_MAX == 1048576u);
}

static void test_guard_pieces(void)
{
    static const char *const logs[] = {
        "relight-loader 5 strikes=1 ui=off\r\nk1dc loaded\r\napplying\r\nmemfix applied 4/4\r\n",
        "relight-loader 5 strikes=0 ui=on\r\napplying\r\napplying ui\r\nui applied s=2\r\nhealthy\r\nexit\r\n",
        "relight-loader 5 strikes=2 ui=on\r\napplyingX\r\nhealthy-ish\r\nexit\r\n",
        "relight-loader 5 strikes=0 ui=on\r\nk1dc loaded\r\napplying\r\nhealthy",
        "relight-loader 5 strikes=1 ui=on\napplying\napplying ui\n",
        "applying",
    };
    u32 k, cap, most;
    for (k = 0; k < sizeof logs / sizeof logs[0]; k++) {
        u32 len = (u32)strlen(logs[k]), whole_strikes = 0, strikes = 0;
        int whole_ui = 0, ui = 0;
        int whole = rl_guard(logs[k], len, &whole_strikes, &whole_ui), all_same = 1;
        for (cap = 4; cap <= 64; cap++) {
            for (most = 1; most <= cap; most++) {
                int got = guard_in_reads(logs[k], len, cap, most, &strikes, &ui);
                all_same &= got == whole && strikes == whole_strikes && ui == whole_ui;
            }
        }
        CHECK("the log read in short pieces says what it says whole", all_same);
    }
    {
        u32 strikes = 0;
        int ui = 0;
        CHECK("short reads: the counts on the first line are still read",
            guard_in_reads(logs[0], (u32)strlen(logs[0]), 64, 7, &strikes, &ui) == 1 && strikes == 2 && ui == 1);
        CHECK("short reads: a word that is only the start of a line is not taken for the line",
            guard_in_reads(logs[2], (u32)strlen(logs[2]), 64, 8, &strikes, &ui) == 1 && strikes == 2);
    }
}

static void test_thunk(void)
{
    u8 t[RL_THUNK_BYTES];
    static const u8 expect[27] = {
        0x53, 0x57, 0x55, 0x56,             /* push ebx / push edi / push ebp / push esi */
        0x8B, 0xF4,                         /* mov esi,esp */
        0xFF, 0x76, 0x1C,                   /* push dword [esi+1Ch]  the argument */
        0x8B, 0x4E, 0x18,                   /* mov ecx,[esi+18h]     the object */
        0xFF, 0x56, 0x14,                   /* call dword [esi+14h]  the function */
        0xFC,                               /* cld */
        0x8B, 0xC6, 0x2B, 0xC4,             /* mov eax,esi / sub eax,esp */
        0x8B, 0xE6,                         /* mov esp,esi */
        0x5E, 0x5D, 0x5F, 0x5B, 0xC3,       /* pop esi / pop ebp / pop edi / pop ebx / ret */
    };
    rl_build_call_thunk(t);
    CHECK("the call thunk, byte for byte", RL_THUNK_BYTES == 27 && memcmp(t, expect, 27) == 0);
    /* Finding H-N22: a function that is not what the notes say may return with the direction flag
     * set; the C code that runs next assumes it is clear (a struct copy would run backwards). */
    CHECK("the direction flag is cleared right after the game's function returns", t[12] == 0xFF && t[13] == 0x56 && t[15] == 0xFC);
    /* Finding H-N15: a function that is not what the notes say may also change EBX, EDI or EBP,
     * which the C code that called the thunk keeps its own values in. */
    CHECK("it saves every register a C caller relies on, and puts them back in reverse order",
        t[0] == 0x53 && t[1] == 0x57 && t[2] == 0x55 && t[3] == 0x56 && t[22] == 0x5E && t[23] == 0x5D && t[24] == 0x5F && t[25] == 0x5B && t[26] == 0xC3);
    CHECK("the arguments are found above the four saved registers and the return address", t[8] == 4 * 4 + 4 + 8 && t[11] == 4 * 4 + 4 + 4 && t[14] == 4 * 4 + 4);
    CHECK("the stack is put back after the difference was taken", t[16] == 0x8B && t[17] == 0xC6 && t[18] == 0x2B && t[20] == 0x8B && t[21] == 0xE6);
}

static void test_call_sites(void)
{
    u8 buf[512];
    struct rl_patch patches[RL_GROUP_MAX];
    struct rl_values v;
    const u32 page = 0x03210000, panel_fn = 0x10001234;
    const struct rl_site *site = &rl_hud.sites[0];
    const u8 *w = buf;

    memset(&v, 0, sizeof v);
    v.handlers[RL_HANDLER_PANEL] = panel_fn;
    CHECK("the hud group is the panel-loaded call alone", rl_hud.count == 1 && site->va == 0x0040B8F0 && site->kind == RL_CALL
        && site->handler == RL_HANDLER_PANEL && site->orig_len == 7 && memcmp(site->orig, "\x56\x8B\xF1\xF6\x46\x44\x02", 7) == 0);
    memset(buf, 0xCC, sizeof buf);
    CHECK("the hud group builds: one wrapper of 16 + 7 + 5 bytes", rl_build_group(&rl_hud, &v, buf, sizeof buf, page, patches) == 28);

    /* The wrapper, byte for byte. */
    {
        const u8 head[16] = { 0x9C, 0x60, 0xFC, 0x54, 0xB8, 0x34, 0x12, 0x00, 0x10, 0xFF, 0xD0, 0x83, 0xC4, 0x04, 0x61, 0x9D };
        CHECK("wrapper: save flags and registers, call our function, restore both", memcmp(w, head, 16) == 0);
        CHECK("wrapper: then the site's own bytes, unchanged", memcmp(w + 16, site->orig, site->orig_len) == 0);
        CHECK("wrapper: then a jump", w[16 + site->orig_len] == 0xE9);
        CHECK("wrapper jumps back to just after the site", rel32_target(w + 16 + site->orig_len, page + 16 + site->orig_len) == site->va + site->orig_len);
        /* The order that matters: popad (61) and popfd (9D) come before the first original byte. */
        CHECK("original bytes run only after registers and flags are back", w[14] == 0x61 && w[15] == 0x9D && w[16] == site->orig[0]);
        CHECK("the saved state is popped in the reverse order it was pushed", w[0] == 0x9C && w[1] == 0x60 && w[14] == 0x61 && w[15] == 0x9D);
        CHECK("the one argument is removed again", w[11] == 0x83 && w[12] == 0xC4 && w[13] == 0x04);
    }
    CHECK("site jumps to the wrapper and pads with no-ops", patches[0].len == 7 && patches[0].bytes[0] == 0xE9
        && rel32_target(patches[0].bytes, site->va) == page && patches[0].bytes[5] == 0x90 && patches[0].bytes[6] == 0x90);

    v.handlers[RL_HANDLER_PANEL] = 0;
    CHECK("the hud group without a function to call builds nothing", rl_build_group(&rl_hud, &v, buf, sizeof buf, page, patches) == RL_BUILD_FAILED);
    v.handlers[RL_HANDLER_PANEL] = panel_fn;
    CHECK("too small a buffer builds nothing", rl_build_group(&rl_hud, &v, buf, 27, page, patches) == RL_BUILD_FAILED);
    CHECK("no values build nothing", rl_build_group(&rl_hud, 0, buf, sizeof buf, page, patches) == RL_BUILD_FAILED);

    /* The layout-name call replays bytes that read a segment register. */
    v.handlers[RL_HANDLER_NAME] = 0x10003000;
    CHECK("uinames is the layout-name call alone", rl_uinames.count == 1 && rl_uinames.sites[0].va == 0x0040A680 && rl_uinames.sites[0].kind == RL_CALL
        && rl_uinames.sites[0].handler == RL_HANDLER_NAME);
    CHECK("uinames wrapper", rl_build_group(&rl_uinames, &v, buf, sizeof buf, page, patches) == 27 && memcmp(buf + 16, "\x64\xA1\x00\x00\x00\x00", 6) == 0
        && buf[5] == 0x00 && buf[6] == 0x30 && buf[8] == 0x10 && patches[0].len == 6 && patches[0].bytes[5] == 0x90);
    v.handlers[RL_HANDLER_NAME] = 0;
    CHECK("uinames without a function to call builds nothing", rl_build_group(&rl_uinames, &v, buf, sizeof buf, page, patches) == RL_BUILD_FAILED);

    /* The handler numbers are as loader 11 had them: 1 was the scaler's font call, and no site uses it now. */
    CHECK("handler numbers unchanged", RL_HANDLER_PANEL == 0 && RL_HANDLER_FONT == 1 && RL_HANDLER_NAME == 2 && RL_HANDLER_SAVE == 3 && RL_HANDLER_COUNT == 4);
    CHECK("no site of the loader calls handler 1", rl_hud.sites[0].handler != RL_HANDLER_FONT && rl_uinames.sites[0].handler != RL_HANDLER_FONT
        && rl_savefix.sites[0].handler != RL_HANDLER_FONT);
}

/* ---- A pretend game memory for the HUD pinning: 64 KB that stands for addresses from MEM_BASE up. */
#define MEM_BASE 0x00700000u
#define MEM_SIZE 0x10000u
static _Alignas(4096) u8 mem[MEM_SIZE];
static u32 unreadable_from, unreadable_to;

/* What the pretend memory calls unreadable is also poisoned for the address checker, so code
 * that reads it without asking rl_ui_readable / rl_save_readable first stops the run (finding
 * H-T8). The checker works in steps of 8 bytes, so the range is widened to them. The tests' own
 * look at the whole memory (snapshot, same_as) goes round the poison. */
#if defined(__has_feature)
#if __has_feature(address_sanitizer)
#include <sanitizer/asan_interface.h>
#define POISON(p, n) ASAN_POISON_MEMORY_REGION((p), (n))
#define UNPOISON(p, n) ASAN_UNPOISON_MEMORY_REGION((p), (n))
#endif
#endif
#ifndef POISON
#define POISON(p, n) ((void)(p), (void)(n))
#define UNPOISON(p, n) ((void)(p), (void)(n))
#endif

static void set_unreadable(u32 from, u32 to)
{
    UNPOISON(mem, sizeof mem);
    unreadable_from = from & ~7u;
    unreadable_to = (to + 7u) & ~7u;
    if (unreadable_to > unreadable_from) {
        POISON(mem + (unreadable_from - MEM_BASE), unreadable_to - unreadable_from);
    }
}

static void snapshot(u8 *into)
{
    UNPOISON(mem, sizeof mem);
    memcpy(into, mem, sizeof mem);
    set_unreadable(unreadable_from, unreadable_to);
}

static int same_as(const u8 *before)
{
    int same;
    UNPOISON(mem, sizeof mem);
    same = memcmp(before, mem, sizeof mem) == 0;
    set_unreadable(unreadable_from, unreadable_to);
    return same;
}
static u32 calls, last_fn, last_control;
static int last_rect[4];
static u32 thread_now = 7;
static int reenter;

/* Two threads at once (test_ui_two_threads): each worker thread has its own number; the main
 * thread is thread_now. With race_meet on, a worker waits inside rl_ui_thread until the other one
 * is there too, so that both go on to claim the hooks in the same instant. A hook asks whether
 * memory is readable only after it got in: that is where a worker is seen to be inside. */
static _Thread_local u32 thread_self;
static volatile u32 race_meet, race_met, race_inside[2];

u8 *rl_ui_at(u32 address) { return mem + (address - MEM_BASE); }
int rl_ui_readable(u32 address, u32 len)
{
    if (thread_self != 0) { race_inside[thread_self - 1] = 1; }
    if (address < MEM_BASE || address + len > MEM_BASE + MEM_SIZE || address + len < address) { return 0; }
    return !(address < unreadable_to && address + len > unreadable_from);
}
u32 rl_ui_thread(void)
{
    u32 spins = 0;
    if (thread_self == 0) { return thread_now; }
    if (race_meet) {
        (void)__sync_fetch_and_add(&race_met, 1);
        while (race_met < 2 && ++spins < 2000000u) { }    /* never for ever: the other thread may not come */
    }
    return thread_self;
}
static void w32(u32 a, u32 v) { memcpy(mem + (a - MEM_BASE), &v, 4); }
static u32 r32(u32 a) { u32 v; memcpy(&v, mem + (a - MEM_BASE), 4); return v; }

#define PANEL 0x00701000u
#define MANAGER 0x00702000u
#define LIST 0x00703000u
#define VTABLE 0x00704000u      /* "data" of the image */
#define SETEXTENT 0x00700100u   /* "code" of the image */
#define CONTROL(i) (0x00705000u + (u32)(i) * 0x100)

static u32 unwritable_from, unwritable_to;
static int misbehave_at = -1;
static int misbehave_too_at = -1;   /* a second call that misbehaves (native review of M10) */
static int panel_gone_at = -1;  /* at this call the game's function takes the panel's memory away (C review F-1) */
static int swap_table_at = -1;  /* at this call the game's function gives the NEXT control another function table */
static int orphan_at = -1;      /* at this call it gives the NEXT control another owner */
static int hide_at = -1;        /* at this call it makes the NEXT control unreadable */
static u32 grow_next;   /* the game's function changes the next control to this width (0: no) */
static u32 grow_control = 1;    /* ... the control it changes (CONTROL(n)) */
static int writable_asks_left = -1;     /* after this many more questions the panel can no longer be written (-1: never) */
int rl_ui_writable(u32 address, u32 len)
{
    if (writable_asks_left == 0) {
        unwritable_from = PANEL;
        unwritable_to = PANEL + 0x100;
    } else if (writable_asks_left > 0) {
        writable_asks_left--;
    }
    return rl_ui_readable(address, len) && !(address < unwritable_to && address + len > unwritable_from);
}

int rl_ui_set_extent(u32 function, u32 control, const int rect[4])
{
    if ((int)calls == misbehave_at || (int)calls == misbehave_too_at) {
        calls++;
        return 12;                                       /* took the wrong amount off the stack */
    }
    calls++;
    last_fn = function;
    last_control = control;
    memcpy(last_rect, rect, sizeof last_rect);
    memcpy(mem + (control + 4 - MEM_BASE), rect, 16);   /* as the game's function would */
    if ((int)calls - 1 == swap_table_at) {
        w32(VTABLE + 0x40 + 4, SETEXTENT + 0x10);           /* another table, another function */
        w32(control + 0x100, VTABLE + 0x40);                /* CONTROL(i + 1) */
    }
    if ((int)calls - 1 == orphan_at) {
        w32(control + 0x100 + 0x34, PANEL + 0x1000);        /* CONTROL(i + 1) now belongs to another panel */
    }
    if ((int)calls - 1 == hide_at) {
        set_unreadable(control + 0x100, control + 0x100 + 0x38);
    }
    if ((int)calls - 1 == panel_gone_at) {
        unwritable_from = PANEL;
        unwritable_to = PANEL + 0x100;
    }
    if (grow_next != 0) {
        w32(CONTROL(grow_control) + 0x0C, grow_next);    /* ... and something else changes another control */
        grow_next = 0;
    }
    if (reenter) {
        struct rl_frame f;
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        rl_ui_panel_loaded(&f);                          /* a call from inside must be ignored */
    }
    return 0;
}

static void fake_panel(u32 controls)
{
    u32 i;
    set_unreadable(0, 0);
    memset(mem, 0, sizeof mem);
    calls = 0;
    reenter = 0;
    misbehave_at = -1;
    misbehave_too_at = -1;
    panel_gone_at = -1;
    writable_asks_left = -1;
    swap_table_at = -1;
    orphan_at = -1;
    hide_at = -1;
    grow_next = 0;
    grow_control = 1;
    unwritable_from = unwritable_to = 0;
    w32(PANEL + 0x04, 0); w32(PANEL + 0x08, 0); w32(PANEL + 0x0C, 640); w32(PANEL + 0x10, 480);
    w32(PANEL + 0x18, MANAGER); w32(PANEL + 0x20, LIST); w32(PANEL + 0x24, controls);
    mem[PANEL + 0x44 - MEM_BASE] = 2;
    mem[MANAGER + 0x6C - MEM_BASE] = 0x80; mem[MANAGER + 0x6D - MEM_BASE] = 0x07;   /* 1920 */
    mem[MANAGER + 0x6E - MEM_BASE] = 0x38; mem[MANAGER + 0x6F - MEM_BASE] = 0x04;   /* 1080 */
    w32(VTABLE + 4, SETEXTENT);
    for (i = 0; i < controls; i++) {
        w32(LIST + i * 4, CONTROL(i));
        w32(CONTROL(i), VTABLE);
        w32(CONTROL(i) + 0x04, 10 + i); w32(CONTROL(i) + 0x08, 20); w32(CONTROL(i) + 0x0C, 100); w32(CONTROL(i) + 0x10, 30);
        w32(CONTROL(i) + 0x34, PANEL);
    }
}

/* The hooks started with the HUD pinning on, at 1920x1080 (the fixture's manager), the ring emptied. */
static void start_ui(void)
{
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    memset(&c, 0, sizeof c);
    c.width = 1920; c.height = 1080; c.hud = 1;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
}

static void test_ring(void)
{
    struct rl_note n[RL_RING + 8];
    u32 i, dropped = 0;
    struct { struct rl_frame f; u32 stack[2]; } s;
    struct rl_frame f;
    fake_panel(0);      /* a HUD panel at 0,0 with no control: pinned at once */
    start_ui();
    memcpy(mem + 0x9000, "inventory", 10);
    memset(&s, 0, sizeof s);
    s.f.ecx = PANEL + 0x800;
    s.stack[1] = MEM_BASE + 0x9000;
    for (i = 0; i < RL_RING + 20; i++) {
        rl_ui_layout_started(&s.f);     /* a layout note each */
    }
    /* The last slot is kept for a HUD's result (M8/N-RING); loader 11 kept a second one for the
     * interface scaler's stop. */
    memcpy(mem + 0x9000, "mipc28x6", 9);
    s.f.ecx = PANEL;
    rl_ui_layout_started(&s.f);         /* its own layout note finds the ring full */
    memset(&f, 0, sizeof f);
    f.ecx = PANEL;
    rl_ui_panel_loaded(&f);
    i = rl_ui_take(n, RL_RING + 8, &dropped);
    CHECK("a full ring drops new layout notes and counts them, and keeps one slot", i == RL_RING && dropped == 22);
    CHECK("... which the HUD's result took", n[i - 1].kind == RL_NOTE_HUD && n[i - 2].kind == RL_NOTE_LAYOUT && strcmp(n[i - 1].name, "mipc28x6") == 0);
    CHECK("an empty ring gives nothing", rl_ui_take(n, 8, 0) == 0);
}

static void test_layout_names(void)
{
    struct { struct rl_frame f; u32 stack[2]; } s;
    struct rl_note n[2];
    fake_panel(0);
    start_ui();
    memset(&s, 0, sizeof s);
    memcpy(mem + 0x9000, "inventory", 10);
    s.f.ecx = PANEL;
    s.stack[1] = MEM_BASE + 0x9000;
    rl_ui_layout_started(&s.f);
    CHECK("a layout's name is noted", rl_ui_take(n, 2, 0) == 1 && n[0].kind == RL_NOTE_LAYOUT && strcmp(n[0].name, "inventory") == 0 && n[0].object == PANEL);
    memset(mem + 0x9000, 'a', 32);
    rl_ui_layout_started(&s.f);
    CHECK("a name without an end is cut at sixteen characters", rl_ui_take(n, 2, 0) == 1 && strlen(n[0].name) == 16);
    s.stack[1] = 0x12345678;
    rl_ui_layout_started(&s.f);
    CHECK("an unreadable name is ignored", rl_ui_take(n, 2, 0) == 0);
}

/* H-N17 (c): the first two calls of a hook arrive on two threads in the same instant. Exactly one
 * thread may become the owner and get in; with a check followed by a set, both could. */
static volatile u32 race_round, race_done[2], race_stop;

static void *race_worker(void *arg)
{
    u32 me = (u32)(size_t)arg, seen = 0;
    struct { struct rl_frame f; u32 stack[2]; } s;
    thread_self = me;
    memset(&s, 0, sizeof s);
    s.f.ecx = PANEL;
    s.stack[1] = MEM_BASE + 0x9000;
    for (;;) {
        while (race_round == seen && !race_stop) { }
        if (race_stop) {
            return 0;
        }
        seen = race_round;
        rl_ui_layout_started(&s.f);
        race_done[me - 1] = seen;
    }
}

static void test_ui_two_threads(void)
{
    pthread_t workers[2];
    u32 round, both = 0, none = 0, rounds = 20000;
    fake_panel(0);
    memcpy(mem + 0x9000, "inventory", 10);
    race_stop = 0;
    race_round = 0;
    race_done[0] = race_done[1] = 0;
    race_meet = 1;
    if (pthread_create(&workers[0], 0, race_worker, (void *)(size_t)1) != 0 || pthread_create(&workers[1], 0, race_worker, (void *)(size_t)2) != 0) {
        CHECK("two threads could be started", 0);
        return;
    }
    for (round = 1; round <= rounds; round++) {
        start_ui();         /* nobody owns the hooks; the ring is emptied */
        race_inside[0] = race_inside[1] = 0;
        race_met = 0;
        race_round = round;
        while (race_done[0] != round || race_done[1] != round) { }
        both += race_inside[0] && race_inside[1];
        none += !race_inside[0] && !race_inside[1];
    }
    race_stop = 1;
    pthread_join(workers[0], 0);
    pthread_join(workers[1], 0);
    race_meet = 0;
    if (both != 0 || none != 0) {
        printf("  two threads: both in %u times, neither %u times, of %u rounds\n", both, none, rounds);
    }
    CHECK("two first callers at once: never both in", both == 0);
    CHECK("two first callers at once: always one in", none == 0);
    rl_ui_stop();
}

/* ---- The save fix. A pretend heap inside the pretend memory; "free" is recorded, not done. */
static u32 freed[8], free_calls, free_function_seen, clock_now;
static int free_leaves = 4;

u8 *rl_save_at(u32 address) { return mem + (address - MEM_BASE); }
int rl_save_readable(u32 address, u32 len) { return rl_ui_readable(address, len); }
u32 rl_save_now(void) { return clock_now; }
static u32 save_error, save_error_at_free;
u32 rl_save_error(void) { return save_error; }
void rl_save_set_error(u32 error) { save_error = error; }
int rl_save_free(u32 function, u32 pointer)
{
    save_error_at_free = save_error;
    save_error = 0xBAD;     /* the game's free() may change the thread's last error */
    free_function_seen = function;
    if (free_calls < 8) {
        freed[free_calls] = pointer;
    }
    free_calls++;
    return free_leaves;
}

#define HEAP 0x00708000u    /* inside the pretend memory, outside the pretend image below */
static void save_hit(u32 pointer)
{
    struct rl_frame f;
    memset(&f, 0, sizeof f);
    f.esi = pointer;
    f.esp_unused = 0x0012F000;   /* a stack far from the heap */
    clock_now += 10;             /* resources of one save follow each other closely */
    rl_save_buffer_written(&f);
}

static void save_start(u32 mode)
{
    struct rl_save_config c;
    c.mode = mode;
    c.image_start = MEM_BASE;           /* the "game image": the first 4 KB of the pretend memory */
    c.image_end = MEM_BASE + 0x1000;
    c.free_function = 0x006FB7B2;
    free_calls = 0;
    free_leaves = 4;
    free_function_seen = 0;
    clock_now = 1000;
    set_unreadable(0, 0);
    memset(mem, 0xAB, sizeof mem);
    rl_save_start(&c);
}

static void test_savefix(void)
{
    struct rl_save_counts n;
    u32 i;

    CHECK("savefix is one call site where the buffer is still in ESI", rl_savefix.count == 1 && rl_savefix.sites[0].va == 0x005DDE32
        && rl_savefix.sites[0].kind == RL_CALL && rl_savefix.sites[0].orig_len == 6 && rl_savefix.sites[0].handler == RL_HANDLER_SAVE);
    {
        static const u8 original[6] = { 0x8B, 0x8B, 0xC0, 0x00, 0x00, 0x00 };
        CHECK("savefix: the bytes it expects are the documented ones", memcmp(rl_savefix.sites[0].orig, original, 6) == 0);
    }

    /* Off, or not started: nothing at all. */
    save_start(RL_SAVE_OFF);
    save_hit(HEAP);
    rl_save_counts_now(&n);
    CHECK("savefix off: not even counted", n.hits == 0 && free_calls == 0);

    /* H-T26: the handler runs in the middle of the game's code, so the thread's last error is the
     * game's: its free() sees it, and whatever free() leaves is put back to what it was. */
    save_start(RL_SAVE_ON);
    save_error = 77;
    save_hit(HEAP);
    CHECK("on: the game's free() ran with the game's last error, and the game's is left as it was", free_calls == 1 && save_error_at_free == 77 && save_error == 77);
    free_leaves = 8;
    save_error = 78;
    save_hit(HEAP + 0x100);
    CHECK("... also when the function did not behave like free()", free_calls == 2 && save_error == 78);
    save_start(RL_SAVE_OBSERVE);
    save_error = 79;
    save_hit(HEAP);
    CHECK("observe: the last error is not touched", save_error == 79);

    /* Observe never frees. */
    save_start(RL_SAVE_OBSERVE);
    for (i = 0; i < 5; i++) {
        save_hit(HEAP + i * 0x100);
    }
    rl_save_counts_now(&n);
    CHECK("observe: five buffers seen, none freed", n.hits == 5 && n.distinct == 5 && n.repeats == 0 && n.changed == 0 && n.freed == 0 && free_calls == 0);
    save_hit(HEAP + 0x200);
    rl_save_counts_now(&n);
    CHECK("observe: a pointer handed out again is counted (the game frees it itself)", n.repeats == 1 && n.distinct == 5);
    mem[HEAP + 0x300 - MEM_BASE] ^= 0xFF;   /* an earlier buffer's first byte changes */
    save_hit(HEAP + 0x900);
    save_hit(HEAP + 0xA00);
    rl_save_counts_now(&n);
    CHECK("observe: an earlier buffer that changed is counted once", n.changed == 1);
    set_unreadable(HEAP + 0x100, HEAP + 0x110);   /* an earlier buffer's memory is gone */
    save_hit(HEAP + 0xB00);
    rl_save_counts_now(&n);
    CHECK("observe: an earlier buffer that is gone counts as changed", n.changed == 2 && free_calls == 0);

    /* Separate saves are told apart by a pause between them; a buffer freed after the first
     * save shows as changed at the second. */
    save_start(RL_SAVE_OBSERVE);
    save_hit(HEAP + 0x100);
    save_hit(HEAP + 0x200);
    rl_save_counts_now(&n);
    CHECK("observe: two resources of one save are one save", n.saves == 1 && n.hits == 2);
    set_unreadable(HEAP + 0x200, HEAP + 0x210);     /* the game frees it after the save */
    clock_now += 60000;                                               /* a minute later, the next save */
    save_hit(HEAP + 0x300);
    rl_save_counts_now(&n);
    CHECK("observe: the next save is counted and shows the earlier buffer as changed", n.saves == 2 && n.changed == 1);

    /* Observe keeps going past its memory of 64 without harm. */
    save_start(RL_SAVE_OBSERVE);
    for (i = 0; i < 200; i++) {
        save_hit(HEAP + (i % 100) * 0x40);
    }
    rl_save_counts_now(&n);
    CHECK("observe: two hundred hits, nothing freed, counts add up", n.hits == 200 && n.distinct + n.repeats == 200 && free_calls == 0);

    /* On: frees what looks like a buffer, through the game's function. */
    save_start(RL_SAVE_ON);
    save_hit(HEAP + 0x40);
    save_hit(HEAP + 0x40);      /* the same address again is normal once it has been freed */
    rl_save_counts_now(&n);
    CHECK("on: both freed, by the configured function", n.freed == 2 && free_calls == 2 && freed[0] == HEAP + 0x40 && freed[1] == HEAP + 0x40 && free_function_seen == 0x006FB7B2);

    /* On: every doubt means "leave it". */
#define LEFT(what, pointer, stack) do { struct rl_frame f; save_start(RL_SAVE_ON); memset(&f, 0, sizeof f); f.esi = (pointer); f.esp_unused = (stack); \
        rl_save_buffer_written(&f); rl_save_counts_now(&n); CHECK(what, free_calls == 0 && n.refused == 1 && n.freed == 0); } while (0)
    LEFT("on: a null pointer is left", 0, 0x0012F000);
    LEFT("on: a pointer that is not aligned is left", HEAP + 0x41, 0x0012F000);
    LEFT("on: a pointer into the game's own image is left", MEM_BASE + 0x100, 0x0012F000);
    LEFT("on: a pointer near the stack is left", HEAP + 0x40, HEAP + 0x40 + 0x8000);
    LEFT("on: a pointer below the first 64 KB is left", 0x00000100, 0x0012F000);
    LEFT("on: a pointer outside any memory is left", 0x30000000, 0x0012F000);
    save_start(RL_SAVE_ON);
    set_unreadable(HEAP, HEAP + 0x1000);
    save_hit(HEAP + 0x40);
    rl_save_counts_now(&n);
    CHECK("on: memory that cannot be read is left", free_calls == 0 && n.refused == 1);
#undef LEFT

    /* On: a function that does not behave like free() is called once and never again. */
    save_start(RL_SAVE_ON);
    free_leaves = 0;            /* it took its argument off the stack itself: not a plain C function */
    save_hit(HEAP + 0x40);
    save_hit(HEAP + 0x80);
    save_hit(HEAP + 0xC0);
    rl_save_counts_now(&n);
    CHECK("on: disarmed after one misbehaving call", free_calls == 1 && n.disarmed == 1 && n.freed == 0 && n.hits == 3);

    /* Stopped: nothing. */
    save_start(RL_SAVE_ON);
    rl_save_stop();
    save_hit(HEAP + 0x40);
    CHECK("stopped: nothing is freed", free_calls == 0);
}

/* H-C36 and H-T26: the count of callers behind "does this look like the game's free()", over
 * code of which a page may not be readable, and the gate of fifty. */
static void put_call(u32 at, u32 target)
{
    paged[at] = 0xE8;
    put32(paged + at + 1, target - (paged_base + at + 5));
}

static void test_save_callers(void)
{
    const u32 base = 0x00401000u, target = 0x006FB7B2u, other = 0x006FA390u;
    u32 i;
    paged_set(0);
    paged_base = base;
    memset(paged, 0x90, sizeof paged);
    for (i = 0; i < 20; i++) {
        put_call(0x10 + i * 8, target);             /* twenty in the first page */
        put_call(0x1010 + i * 8, target);           /* twenty in the second */
    }
    for (i = 0; i < 9; i++) {
        put_call(0x2010 + i * 8, target);           /* nine in the third: 49 */
    }
    put_call(0x300, other);
    paged[0x400] = 0xE8;                            /* a call to somewhere else */
    CHECK("49 callers are counted as 49", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 49);
    CHECK("... and are not enough", !rl_save_looks_like_free(target, base, base + 0x400000, 49));
    put_call(0x0FFD, target);                       /* the fiftieth lies across the first page's end */
    CHECK("50 callers are counted as 50, one of them across two pages", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 50);
    CHECK("... and are enough", rl_save_looks_like_free(target, base, base + 0x400000, 50) && rl_save_looks_like_free(target, base, base + 0x400000, 5000));
    CHECK("the other function has its own count", rl_save_callers(paged, base, sizeof paged, other, paged_readable) == 1);
    CHECK("no question asked: the same count", rl_save_callers(paged, base, sizeof paged, target, 0) == 50);
    CHECK("a function outside the code is not free(), however many callers", !rl_save_looks_like_free(base - 1, base, base + 0x400000, 5000)
        && !rl_save_looks_like_free(base + 0x400000, base, base + 0x400000, 5000) && rl_save_looks_like_free(base, base, base + 0x400000, 50));
    CHECK("the gate is fifty", RL_SAVE_MIN_CALLERS == 50);
    /* A page that cannot be read is not read (the address checker watches): its callers, and the
     * one that reaches into it, do not count. */
    paged_set(2);
    CHECK("the second page unreadable: its 20 and the one across do not count", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 29);
    paged_set(1);
    CHECK("the first page unreadable", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 29);
    paged_set(4);
    CHECK("the last page unreadable", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 41);
    paged_set(7);
    CHECK("nothing readable: none", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 0);
    paged_set(5);
    CHECK("only the middle page readable: the one across its start does not count", rl_save_callers(paged, base, sizeof paged, target, paged_readable) == 20);
    paged_set(0);
    /* The last bytes: a call needs five, and nothing past the range is read (a heap copy of the exact size). */
    {
        u8 *exact = (u8 *)malloc(21);
        memset(exact, 0xE8, 21);
        CHECK("a range of E8 bytes to its very end reads nothing past it", rl_save_callers(exact, base, 21, target, 0) == 0);
        put32(exact + 17, target - (base + 16 + 5));
        CHECK("a call in the last five bytes counts", rl_save_callers(exact, base, 21, target, 0) == 1);
        CHECK("... not when the range ends one byte earlier", rl_save_callers(exact, base, 20, target, 0) == 0);
        CHECK("fewer than five bytes: none", rl_save_callers(exact, base, 4, target, 0) == 0 && rl_save_callers(exact, base, 0, target, 0) == 0);
        CHECK("no code, or a range that wraps: none", rl_save_callers(0, base, 21, target, 0) == 0 && rl_save_callers(exact, 0xFFFFFFF0u, 21, target, 0) == 0);
        free(exact);
    }
    paged_base = 0;
}

static void test_cdecl_thunk(void)
{
    u8 t[RL_CDECL_THUNK_BYTES];
    static const u8 expect[24] = {
        0x53, 0x57, 0x55, 0x56,             /* push ebx / push edi / push ebp / push esi */
        0x8B, 0xF4,                         /* mov esi,esp */
        0xFF, 0x76, 0x18,                   /* push dword [esi+18h]  the argument */
        0xFF, 0x56, 0x14,                   /* call dword [esi+14h]  the function */
        0xFC,                               /* cld */
        0x8B, 0xC6, 0x2B, 0xC4,             /* mov eax,esi / sub eax,esp */
        0x8B, 0xE6,                         /* mov esp,esi */
        0x5E, 0x5D, 0x5F, 0x5B, 0xC3,       /* pop esi / pop ebp / pop edi / pop ebx / ret */
    };
    rl_build_cdecl_thunk(t);
    CHECK("the C-call thunk, byte for byte", RL_CDECL_THUNK_BYTES == 24 && memcmp(t, expect, 24) == 0);
    CHECK("it pushes the argument found above the function, calls the function, and returns plainly", t[8] == 4 * 4 + 4 + 4 && t[11] == 4 * 4 + 4 && t[23] == 0xC3);
    CHECK("the direction flag is cleared right after the game's function returns (H-N22)", t[9] == 0xFF && t[10] == 0x56 && t[12] == 0xFC);
    CHECK("it saves and restores EBX, EDI, EBP and ESI like the member-call thunk", memcmp(t, expect, 6) == 0 && memcmp(t + 19, expect + 19, 5) == 0);
    CHECK("it differs from the member-call thunk only where it must (no object in ECX)", t[6] == 0xFF && t[7] == 0x76 && t[9] == 0xFF && t[10] == 0x56);
}

static void test_ini_size(void)
{
    u32 w = 9, h = 9;
#define INI(text) rl_ini_size(text, (u32)strlen(text), &w, &h)
    INI("[Graphics Options]\r\nWidth=1920\r\nHeight=1200\r\n");
    CHECK("ini: plain", w == 1920 && h == 1200);
    INI("[Sound Options]\r\nWidth=1\r\n[graphics options]\r\nwidth = 3840\r\nHEIGHT\t=\t2160  \r\n[Other]\r\nWidth=5\r\n");
    CHECK("ini: case, spaces around =, other sections ignored", w == 3840 && h == 2160);
    INI("Width=640\nHeight=480\n");
    CHECK("ini: keys outside the section do not count", w == 0 && h == 0);
    INI("[Graphics Options]\nWidth=1920\nWidth=800\nHeight=1080\n");
    CHECK("ini: the first line for a key counts, as in Windows", w == 1920 && h == 1080);
    INI("[Graphics Options]\nWidth=1920\n[Graphics Options]\nHeight=1080\n");
    CHECK("ini: only the first section of that name", w == 1920 && h == 0);
    INI("\xEF\xBB\xBF[Graphics Options]\nWidth=1920\nHeight=1200");
    CHECK("ini: byte-order mark, no final newline", w == 1920 && h == 1200);
    INI("[Graphics Options]\nWidthX=1\nWidth=abc\nHeight=1234567\n");
    CHECK("ini: junk values are no size", w == 0 && h == 0);
    INI("");
    CHECK("ini: empty", w == 0 && h == 0);
    INI("[ Graphics Options ]\nWidth=1920\nHeight=1200\n");
    CHECK("ini: spaces inside the brackets", w == 1920 && h == 1200);
    INI("[Graphics Options");
    CHECK("ini: a cut-off file", w == 0 && h == 0);
#undef INI
}

/* The agreement with the tool on how relight.cfg is read: every case in tests/contract/cfg
 * (see the README there), found by listing the folder, so a new case cannot be left out on this
 * side (finding H-T3). The folder comes on the command line. */
static int by_name(const void *a, const void *b)
{
    return strcmp((const char *)a, (const char *)b);
}

static void test_cfg_contract(const char *folder)
{
    static char names[256][128];
    unsigned count = 0, i;
    DIR *dir = opendir(folder);
    struct dirent *entry;
    if (dir == NULL) {
        printf("  FAIL cannot list the contract folder %s\n", folder);
        failures++;
        return;
    }
    while ((entry = readdir(dir)) != NULL) {
        size_t len = strlen(entry->d_name);
        if (len > 4 && len - 4 < sizeof names[0] && strcmp(entry->d_name + len - 4, ".cfg") == 0 && count < 256) {
            memcpy(names[count], entry->d_name, len - 4);
            names[count][len - 4] = 0;
            count++;
        }
    }
    closedir(dir);
    qsort(names, count, sizeof names[0], by_name);
    CHECK("the contract folder holds at least its 40 cases", count >= 40);   /* as ContractTests.cs: none may get lost */
    for (i = 0; i < count; i++) {
        char path[1024], text[8192], expect[256], got[256];
        struct rl_cfg c;
        size_t n, m;
        FILE *f;
        snprintf(path, sizeof path, "%s/%s.cfg", folder, names[i]);
        f = fopen(path, "rb");
        if (f == NULL) {
            printf("  FAIL contract case %s: no file %s\n", names[i], path);
            failures++;
            continue;
        }
        n = fread(text, 1, sizeof text, f);
        fclose(f);
        if (n == sizeof text) {   /* a case this long would be cut here without a word */
            printf("  FAIL contract case %s: longer than this test reads (%u bytes)\n", names[i], (unsigned)sizeof text);
            failures++;
            continue;
        }
        snprintf(path, sizeof path, "%s/%s.expect", folder, names[i]);
        f = fopen(path, "rb");
        if (f == NULL) {
            printf("  FAIL contract case %s: no file %s\n", names[i], path);
            failures++;
            continue;
        }
        m = fread(expect, 1, sizeof expect - 1, f);
        fclose(f);
        while (m > 0 && (expect[m - 1] == '\n' || expect[m - 1] == '\r' || expect[m - 1] == ' ')) {
            m--;
        }
        expect[m] = 0;
        rl_cfg_parse(text, (u32)(n > RL_CFG_MAX ? RL_CFG_MAX : n), &c);   /* the loader reads no more */
        snprintf(got, sizeof got, "enabled=%d k1dc=%d memfix=%d width=%u height=%u savefix=%u hud=%d",
            c.enabled, c.k1dc, c.memfix, c.width, c.height, c.savefix, c.hud);
        if (strcmp(got, expect) != 0) {
            printf("  FAIL contract case %s\n    expected %s\n    got      %s\n", names[i], expect, got);
            failures++;
        }
    }
}

/* The agreement with the tool on how a loader log ends a start: every case in tests/contract/guard
 * (see the README there), read whole and in short pieces. The tool's twin is
 * ContractTests.Every_guard_case_is_read_as_the_loader_reads_it. */
static void test_guard_contract(const char *cfg_folder)
{
    static char names[256][128];
    char folder[1024];
    unsigned count = 0, i;
    DIR *dir;
    struct dirent *entry;
    snprintf(folder, sizeof folder, "%s/../guard", cfg_folder);
    dir = opendir(folder);
    if (dir == NULL) {
        printf("  FAIL cannot list the contract folder %s\n", folder);
        failures++;
        return;
    }
    while ((entry = readdir(dir)) != NULL) {
        size_t len = strlen(entry->d_name);
        if (len > 4 && len - 4 < sizeof names[0] && strcmp(entry->d_name + len - 4, ".log") == 0 && count < 256) {
            memcpy(names[count], entry->d_name, len - 4);
            names[count][len - 4] = 0;
            count++;
        }
    }
    closedir(dir);
    qsort(names, count, sizeof names[0], by_name);
    CHECK("the guard contract folder holds at least its 52 cases", count >= 52);   /* as ContractTests.cs */
    for (i = 0; i < count; i++) {
        char path[1200], text[4096], expect[256], got[256];
        struct rl_guard_seen seen;
        u32 strikes = 0, piece_strikes = 0, cap, most;
        int ui_off = 0, piece_ui = 0, skip, died, same = 1;
        size_t n, m;
        FILE *f;
        snprintf(path, sizeof path, "%s/%s.log", folder, names[i]);
        f = fopen(path, "rb");
        if (f == NULL) {
            printf("  FAIL guard contract case %s: no file %s\n", names[i], path);
            failures++;
            continue;
        }
        n = fread(text, 1, sizeof text, f);
        fclose(f);
        if (n == sizeof text) {   /* a case this long would be cut here without a word */
            printf("  FAIL guard contract case %s: longer than this test reads (%u bytes)\n", names[i], (unsigned)sizeof text);
            failures++;
            continue;
        }
        snprintf(path, sizeof path, "%s/%s.expect", folder, names[i]);
        f = fopen(path, "rb");
        if (f == NULL) {
            printf("  FAIL guard contract case %s: no file %s\n", names[i], path);
            failures++;
            continue;
        }
        m = fread(expect, 1, sizeof expect - 1, f);
        fclose(f);
        while (m > 0 && (expect[m - 1] == '\n' || expect[m - 1] == '\r' || expect[m - 1] == ' ')) {
            m--;
        }
        expect[m] = 0;
        rl_guard_begin(&seen);
        rl_guard_feed(&seen, text, (u32)n);
        died = rl_guard_died(&seen);
        skip = rl_guard_decide(&seen, &strikes, &ui_off);
        snprintf(got, sizeof got, "died=%d strikes=%u ui_off=%d skip=%d", died, strikes, ui_off, skip);
        if (strcmp(got, expect) != 0) {
            printf("  FAIL guard contract case %s\n    expected %s\n    got      %s\n", names[i], expect, got);
            failures++;
        }
        for (cap = 4; cap <= 64; cap++) {
            for (most = 1; most <= cap; most++) {
                int piece_skip = guard_in_reads(text, (u32)n, cap, most, &piece_strikes, &piece_ui);
                same &= piece_skip == skip && piece_strikes == strikes && piece_ui == ui_off;
            }
        }
        if (!same) {
            printf("  FAIL guard contract case %s: read in short pieces it says something else\n", names[i]);
            failures++;
        }
    }
}

/* ---- Ten thousand made-up relight.cfg files, read by both sides (tests/contract/README.md,
 * "The random files"). The C# twin is ContractTests.Ten_thousand_made_up_files_are_read_as_the_loader_reads_them;
 * the two generators must stay identical, pick for pick. The lines this side reads go to
 * artifacts/contract/random-c.txt, so a mismatch can be found line by line. */
#define DIGEST_SEED 0x52454C4947485431ull     /* "RELIGHT1" */
#define DIGEST_FILES 10000u
static unsigned long long digest_state;

static unsigned long long splitmix64(void)
{
    unsigned long long z = (digest_state += 0x9E3779B97F4A7C15ull);
    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ull;
    z = (z ^ (z >> 27)) * 0x94D049BB133111EBull;
    return z ^ (z >> 31);
}

static u32 pick(u32 n)
{
    return (u32)(splitmix64() % n);
}

static u8 gen_out[131072];
static u32 gen_len;

static void emit(const char *text, u32 len)
{
    if (gen_len + len > sizeof gen_out) {
        printf("  FAIL a made-up file is too long for its buffer\n");
        failures++;
        return;
    }
    memcpy(gen_out + gen_len, text, len);
    gen_len += len;
}

static void emit_text(const char *text)
{
    emit(text, (u32)strlen(text));
}

static void gen_file(void)
{
    static const char *const keys[] = { "enabled", "k1dc", "memfix", "width", "height", "ui", "uifonts", "uirows", "savefix", "hud" };
    static const char *const near[] = { "Enabled", "enabledx", "xenabled", " enabled", "k1dc ", "ui2", "widt", "heightt", "savefix\t", "uiFonts", "MEMFIX", "" };
    static const char *const values[] = { "0", "1", "2", "4", "00001", "01", "1920", "1080", "1200", "3840", "2160", "99999", "123456", "1 ", "-1", "", "3", "2560", "1440", "1600" };
    static const char *const before_equals[] = { " ", "\t" };
    static const char *const trailing[] = { " ", "\t", "\r" };
    static const char *const good[10][3] = { { "1", "1", "1" }, { "1", "1", "1" }, { "1", "1", "1" }, { "2560", "2560", "3840" },
        { "1440", "1440", "2160" }, { "1", "2", "3" }, { "1", "1", "1" }, { "1", "1", "1" }, { "1", "2", "2" }, { "1", "1", "0" } };
    u32 lines, i, j, n;
    int big;
    gen_len = 0;
    if (pick(10) == 0) {
        emit("\xEF\xBB\xBF", 3);
    }
    big = pick(4) == 0;
    lines = 1 + pick(big ? 400 : 16);
    for (i = 0; i < lines; i++) {
        u32 kind = pick(10), end;
        if (kind < 6) {
            u32 key = 10, how;   /* 10: no key of ours */
            if (pick(4) == 0) {
                emit_text(near[pick(12)]);
            } else {
                key = pick(10);
                emit_text(keys[key]);
            }
            if (pick(8) == 0) {
                emit_text(before_equals[pick(2)]);
            }
            if (pick(16) != 0) {
                emit_text("=");
            }
            how = pick(4);
            if (how == 0) {
                n = pick(7);
                for (j = 0; j < n; j++) {
                    char digit = (char)('0' + pick(10));
                    emit(&digit, 1);
                }
            } else if (how == 1 || key == 10) {
                emit_text(values[pick(20)]);
            } else {
                emit_text(good[key][pick(3)]);  /* a value that makes sense for this key */
            }
            if (pick(8) == 0) {
                emit_text(trailing[pick(3)]);
            }
        } else if (kind < 8) {
            n = pick(12);
            for (j = 0; j < n; j++) {
                u32 token = pick(12);
                static const char *const junk[] = { "=", "#", ";", "x", "1", "", "", "\xEF\xBB\xBF", " ", "\t", "\r", "enabled" };
                if (token == 5) {
                    emit("\0", 1);
                } else if (token == 6) {
                    char high = (char)(0x80 + pick(128));
                    emit(&high, 1);
                } else {
                    emit_text(junk[token]);
                }
            }
        } else if (kind == 8) {
            emit_text("; ");
            n = pick(300);
            for (j = 0; j < n; j++) {
                emit_text("x");
            }
        } else if (pick(3) == 0) {
            /* A whole interface block as 1.1.0-rc.1's install wrote it (loader 11). The ui lines are
             * keys no reader takes any more (loader 12): the size and hud=1 around them still count. */
            emit_text(pick(2) == 0 ? "width=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1" : "width=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\nuifonts=1\r\nuirows=1");
        }
        end = pick(8);
        emit_text(end < 4 ? "\r\n" : end < 6 ? "\n" : end == 6 ? "\r\r\n" : "");
    }
}

/* True when a made-up file has a line that starts with a key of the removed scaler: HasLegacyLine in
 * ContractTests. Counted, not generated: a change to the generator would change the digest. */
static int has_legacy_line(const u8 *p, u32 n)
{
    u32 i = 0;
    while (i < n) {
        if ((n - i >= 3 && memcmp(p + i, "ui=", 3) == 0) || (n - i >= 8 && memcmp(p + i, "uifonts=", 8) == 0)
            || (n - i >= 7 && memcmp(p + i, "uirows=", 7) == 0)) {
            return 1;
        }
        while (i < n && p[i] != '\n') {
            i++;
        }
        i++;
    }
    return 0;
}

static void test_cfg_digest(const char *folder)
{
    struct rl_sha256 sha;
    u8 digest[32];
    char hexed[65], expect[80] = { 0 }, path[1024], line[256];
    u32 i, counts[7] = { 0 }, past = 0, marked = 0, legacy = 0;
    FILE *f, *mine, *theirs;
    size_t m;

    snprintf(path, sizeof path, "%s/../../../artifacts/contract", folder);
    (void)mkdir(path, 0755);
    snprintf(path, sizeof path, "%s/../../../artifacts/contract/random-c.txt", folder);
    mine = fopen(path, "wb");
    digest_state = DIGEST_SEED;
    rl_sha256_init(&sha);
    for (i = 0; i < DIGEST_FILES; i++) {
        struct rl_cfg c;
        gen_file();
        past += gen_len > RL_CFG_MAX;
        marked += gen_len >= 3 && gen_out[0] == 0xEF && gen_out[1] == 0xBB && gen_out[2] == 0xBF;
        legacy += (u32)has_legacy_line(gen_out, gen_len);
        rl_cfg_parse((const char *)gen_out, gen_len > RL_CFG_MAX ? RL_CFG_MAX : gen_len, &c);
        snprintf(line, sizeof line, "enabled=%d k1dc=%d memfix=%d width=%u height=%u savefix=%u hud=%d",
            c.enabled, c.k1dc, c.memfix, c.width, c.height, c.savefix, c.hud);
        if (i != 0) {
            rl_sha256_update(&sha, (const u8 *)"\n", 1);
        }
        rl_sha256_update(&sha, (const u8 *)line, (u32)strlen(line));
        if (mine != NULL) {
            fprintf(mine, "%s\n", line);
        }
        counts[0] += c.enabled != 0; counts[1] += c.k1dc != 0; counts[2] += c.memfix != 0; counts[3] += c.width != 0;
        counts[4] += c.savefix == 1; counts[5] += c.savefix == 2; counts[6] += c.hud != 0;
    }
    if (mine != NULL) {
        fclose(mine);
    }
    rl_sha256_final(&sha, digest);
    hex(digest, 32, hexed);

    /* Enough files of every kind, or agreeing on them proves little. */
    CHECK("made-up files: some go past 4096 bytes, some start with a byte-order mark", past >= 500 && marked >= 500);
    CHECK("made-up files: each setting is on in some", counts[0] >= 1000 && counts[1] >= 1000 && counts[2] >= 1000 && counts[4] >= 500 && counts[5] >= 500 && counts[6] >= 1000);
    CHECK("made-up files: a size in some", counts[3] >= 200);
    CHECK("made-up files: a line of the removed scaler (ui, uifonts, uirows) in some", legacy >= 3000);

    snprintf(path, sizeof path, "%s/random-digest.txt", folder);
    f = fopen(path, "rb");
    m = f == NULL ? 0 : fread(expect, 1, sizeof expect - 1, f);
    if (f != NULL) {
        fclose(f);
    }
    while (m > 0 && (expect[m - 1] == '\n' || expect[m - 1] == '\r' || expect[m - 1] == ' ')) {
        m--;
    }
    expect[m] = 0;
    if (strcmp(hexed, expect) != 0) {
        printf("  FAIL the made-up files read to %s; tests/contract/cfg/random-digest.txt says %s\n", hexed, expect);
        failures++;
        snprintf(path, sizeof path, "%s/../../../artifacts/contract/random-cs.txt", folder);
        theirs = fopen(path, "rb");
        snprintf(line, sizeof line, "%s/../../../artifacts/contract/random-c.txt", folder);
        mine = fopen(line, "rb");
        if (theirs != NULL && mine != NULL) {
            char a[256], b[256];
            for (i = 0; fgets(a, sizeof a, mine) != NULL && fgets(b, sizeof b, theirs) != NULL; i++) {
                if (strcmp(a, b) != 0) {
                    printf("    first file read differently by the C# side: number %u\n    C   %s    C#  %s", i, a, b);
                    break;
                }
            }
        }
        if (theirs != NULL) {
            fclose(theirs);
        }
        if (mine != NULL) {
            fclose(mine);
        }
    }
}

/* M5f crash 1: Steam unwraps the code with pages PAGE_READWRITE (not executable); a patch waits
 * until they are executable, and a page goes back to what it was (a writable one stays writable). */
/* A pretend VirtualProtect for rl_write_slot: it keeps the page's protection, notes every value
 * the page was given, and fails at the call it is told to. */
static u32 slot_page, slot_calls, slot_fail_at, slot_given[4];
static int slot_lost_execute;

static int slot_protect(void *at, u32 protect, u32 *old)
{
    (void)at;
    if (slot_calls < 4) {
        slot_given[slot_calls] = protect;
    }
    if (++slot_calls == slot_fail_at) {
        return 0;
    }
    *old = slot_page;
    slot_page = protect;
    if (!rl_code_settled(protect)) {
        slot_lost_execute = 1;
    }
    return 1;
}

static int slot_write(u32 page, u32 fail_at, volatile u32 *slot)
{
    slot_page = page;
    slot_calls = 0;
    slot_fail_at = fail_at;
    slot_lost_execute = 0;
    memset(slot_given, 0, sizeof slot_given);
    return rl_write_slot(slot, 0x11223344u, page, slot_protect);
}

/* H-N3 and M6/FR LOGIC-003: an import slot is written with the page as usable as it was (a page
 * that runs code keeps running it), and a protection that cannot be put back is reported. */
static void test_slot_write(void)
{
    volatile u32 slot = 5;
    CHECK("to write: an executable page stays executable", rl_protect_to_write(RL_PAGE_EXECUTE_READ) == RL_PAGE_EXECUTE_READWRITE
        && rl_protect_to_write(RL_PAGE_EXECUTE) == RL_PAGE_EXECUTE_READWRITE && rl_protect_to_write(RL_PAGE_EXECUTE_READWRITE) == RL_PAGE_EXECUTE_READWRITE
        && rl_protect_to_write(RL_PAGE_EXECUTE_WRITECOPY) == RL_PAGE_EXECUTE_READWRITE && rl_protect_to_write(RL_PAGE_EXECUTE_READ | RL_PAGE_GUARD) == RL_PAGE_EXECUTE_READWRITE);
    CHECK("to write: a data page becomes read-write, as before", rl_protect_to_write(RL_PAGE_READONLY) == RL_PAGE_READWRITE
        && rl_protect_to_write(RL_PAGE_READWRITE) == RL_PAGE_READWRITE && rl_protect_to_write(RL_PAGE_WRITECOPY) == RL_PAGE_READWRITE
        && rl_protect_to_write(RL_PAGE_NOACCESS) == RL_PAGE_READWRITE && rl_protect_to_write(0) == RL_PAGE_READWRITE);

    CHECK("a slot on a read-only data page: written, the protection put back", slot_write(RL_PAGE_READONLY, 0, &slot) == RL_SLOT_WRITTEN
        && slot == 0x11223344u && slot_calls == 2 && slot_given[0] == RL_PAGE_READWRITE && slot_given[1] == RL_PAGE_READONLY && slot_page == RL_PAGE_READONLY);
    slot = 5;
    CHECK("a slot on a page that runs code: written, and at no moment without execute", slot_write(RL_PAGE_EXECUTE_READ, 0, &slot) == RL_SLOT_WRITTEN
        && slot == 0x11223344u && !slot_lost_execute && slot_given[0] == RL_PAGE_EXECUTE_READWRITE && slot_page == RL_PAGE_EXECUTE_READ);
    slot = 5;
    CHECK("the page cannot be made writable: nothing written, nothing more asked", slot_write(RL_PAGE_READONLY, 1, &slot) == RL_SLOT_NOT_WRITTEN
        && slot == 5 && slot_calls == 1 && slot_page == RL_PAGE_READONLY);
    CHECK("the protection cannot be put back: the value is in and the caller is told", slot_write(RL_PAGE_READONLY, 2, &slot) == RL_SLOT_LEFT_WRITABLE
        && slot == 0x11223344u && slot_calls == 2 && slot_given[1] == RL_PAGE_READONLY && slot_page == RL_PAGE_READWRITE);
    slot = 5;
    CHECK("no way to change the protection: not written", rl_write_slot(&slot, 1, RL_PAGE_READWRITE, 0) == RL_SLOT_NOT_WRITTEN && slot == 5
        && rl_write_slot(0, 1, RL_PAGE_READWRITE, slot_protect) == RL_SLOT_NOT_WRITTEN);
}

/* M13/ERR-001: a code page's protection after a patch. A pretend VirtualProtect for
 * rl_protect_back that refuses the calls it is told to. */
static u32 back_page, back_calls, back_given[3], back_len;
static u32 back_refuse;     /* bit n: refuse call n + 1 */

static int back_protect(void *at, u32 len, u32 protect, u32 *old)
{
    (void)at;
    back_len = len;
    if (back_calls < 3) {
        back_given[back_calls] = protect;
    }
    if (back_refuse & (1u << back_calls++)) {
        return 0;
    }
    *old = back_page;
    back_page = protect;
    return 1;
}

static int back_after(u32 old, u32 refuse)
{
    back_page = RL_PAGE_EXECUTE_READWRITE;  /* as write_code leaves it while it writes */
    back_calls = 0;
    back_refuse = refuse;
    back_len = 0;
    memset(back_given, 0, sizeof back_given);
    return rl_protect_back((void *)0x1000, 6, old, back_protect);
}

/* What a protection lets a page do: bit 0 execute, bit 1 read, bit 2 write (write-copy counts as write). */
static u32 back_rights(u32 protect)
{
    switch (protect & 0xFF) {
    case RL_PAGE_READONLY: return 2;
    case RL_PAGE_READWRITE: case RL_PAGE_WRITECOPY: return 6;
    case RL_PAGE_EXECUTE: return 1;
    case RL_PAGE_EXECUTE_READ: return 3;
    case RL_PAGE_EXECUTE_READWRITE: case RL_PAGE_EXECUTE_WRITECOPY: return 7;
    default: return 0;
    }
}

/* M15 (M14/N1): one request, rl_protect_after(old). Refused, the page stays as write_code left it (execute,
 * read and write): loader 13 then asked for "read and execute", which for a page that could not write was the
 * same request again and for one that could took write away (the stand-in game crashed there, CI run
 * 50912275709). Whatever Windows answers, the page never ends with fewer rights than it had. */
static void test_protect_back(void)
{
    static const u32 olds[] = { RL_PAGE_EXECUTE_READ, RL_PAGE_EXECUTE_READWRITE, RL_PAGE_EXECUTE_WRITECOPY, RL_PAGE_READWRITE,
        RL_PAGE_WRITECOPY, RL_PAGE_EXECUTE, RL_PAGE_READONLY, RL_PAGE_NOACCESS, RL_PAGE_EXECUTE_READ | RL_PAGE_GUARD, 0 };
    u32 i, refuse;
    CHECK("put back as it was", back_after(RL_PAGE_EXECUTE_READ, 0) == RL_BACK_AS_BEFORE && back_calls == 1 && back_page == RL_PAGE_EXECUTE_READ && back_len == 6);
    CHECK("a page that was writable stays writable (H-N4)", back_after(RL_PAGE_READWRITE, 0) == RL_BACK_AS_BEFORE && back_page == RL_PAGE_READWRITE);
    for (i = 0; i < sizeof olds / sizeof olds[0]; i++) {
        u32 old = olds[i];
        CHECK("accepted: one request, the protection it had (or read and execute), as before",
            back_after(old, 0) == RL_BACK_AS_BEFORE && back_calls == 1 && back_given[0] == rl_protect_after(old) && back_page == rl_protect_after(old));
        CHECK("accepted: never fewer rights than it had", (back_rights(back_page) & back_rights(old)) == back_rights(old));
        for (refuse = 1; refuse != 0; refuse = refuse == 1 ? 0xFFFFFFFFu : 0) {
            CHECK("refused: one request only, and the caller is told the page stays writable",
                back_after(old, refuse) == RL_BACK_LEFT_WRITABLE && back_calls == 1 && back_given[0] == rl_protect_after(old));
            CHECK("refused: the page keeps execute, read and write, never fewer rights than it had",
                back_page == RL_PAGE_EXECUTE_READWRITE && (back_rights(back_page) & back_rights(old)) == back_rights(old));
        }
    }
    CHECK("no way to change the protection: left writable", rl_protect_back((void *)0x1000, 6, RL_PAGE_EXECUTE_READ, 0) == RL_BACK_LEFT_WRITABLE);
}

static void test_page_protection(void)
{
    CHECK("page protection", rl_code_settled(RL_PAGE_EXECUTE_READ));
    CHECK("page protection", rl_code_settled(RL_PAGE_EXECUTE_READWRITE));
    CHECK("page protection", rl_code_settled(RL_PAGE_EXECUTE_WRITECOPY));
    CHECK("page protection", rl_code_settled(RL_PAGE_EXECUTE));
    CHECK("page protection", !rl_code_settled(RL_PAGE_READWRITE));          /* what the rc.5 dumps show mid-unwrap */
    CHECK("page protection", !rl_code_settled(RL_PAGE_WRITECOPY));
    CHECK("page protection", !rl_code_settled(RL_PAGE_READONLY));
    CHECK("page protection", !rl_code_settled(RL_PAGE_NOACCESS));
    CHECK("page protection", !rl_code_settled(RL_PAGE_EXECUTE_READ | RL_PAGE_GUARD));
    CHECK("page protection", !rl_code_settled(0));
    CHECK("page protection", rl_protect_after(RL_PAGE_EXECUTE_READ) == RL_PAGE_EXECUTE_READ);
    CHECK("page protection", rl_protect_after(RL_PAGE_EXECUTE_READWRITE) == RL_PAGE_EXECUTE_READWRITE);
    CHECK("page protection", rl_protect_after(RL_PAGE_EXECUTE_WRITECOPY) == RL_PAGE_EXECUTE_WRITECOPY);
    CHECK("page protection", rl_protect_after(RL_PAGE_READWRITE) == RL_PAGE_READWRITE);    /* H-N4: stays writable */
    CHECK("page protection", rl_protect_after(RL_PAGE_WRITECOPY) == RL_PAGE_WRITECOPY);
    CHECK("page protection", rl_protect_after(RL_PAGE_READONLY) == RL_PAGE_EXECUTE_READ);
    CHECK("page protection", rl_protect_after(RL_PAGE_NOACCESS) == RL_PAGE_EXECUTE_READ);
    CHECK("page protection", rl_protect_after(RL_PAGE_EXECUTE_READ | RL_PAGE_GUARD) == RL_PAGE_EXECUTE_READ);
}

/* ---- The workaround for Intel's OpenGL driver (glwrap.c), as a whole chain on the build machine:
 * a pretend graphics fix with an import slot for GetProcAddress, the real slot finding and
 * patching, a pretend GetProcAddress and wglGetProcAddress with two GL contexts, and a pretend
 * driver that behaves like Intel's: it ignores the length and reads the text to the first zero
 * byte. Every program is handed over the way the real fix does it: a length, no zero byte, and
 * leftover bytes after it. (M5g, docs/adr/0017.) */

/* The surroundings glwrap.c needs: the slots of the pretend image, memory, the last error. */
static rl_uptr fake_slots[0x1000 / 4];
static int fake_slot_write_fails;
static int fake_alloc_fails;
static u32 fake_allocs, fake_frees;
static u32 fake_error;

rl_uptr rl_glwrap_slot_read(u32 offset)
{
    if ((offset & 3) != 0) {
        abort();        /* an unaligned slot must never be read (M6/DR-F5) */
    }
    return fake_slots[offset / 4];
}

int rl_glwrap_slot_write(u32 offset, rl_uptr value)
{
    if ((offset & 3) != 0) {
        abort();        /* ... nor written */
    }
    if (fake_slot_write_fails) {
        return 0;
    }
    fake_slots[offset / 4] = value;
    return 1;
}

u8 *rl_glwrap_alloc(u32 bytes)
{
    if (fake_alloc_fails) {
        return 0;
    }
    fake_allocs++;
    return (u8 *)malloc(bytes);
}

void rl_glwrap_free(u8 *block)
{
    fake_frees++;
    free(block);
}

u32 rl_glwrap_error(void)
{
    return fake_error;
}

void rl_glwrap_set_error(u32 error)
{
    fake_error = error;
}

/* The pretend GL world. */
#define FAKE_GL_MODULE ((rl_uptr)0x5100)
#define FAKE_KERNEL32 ((rl_uptr)0x7700)
#define FAKE_THREAD_DESCRIPTION ((rl_uptr)0x7712)
#define FAKE_ORDINAL_ANSWER ((rl_uptr)0x7799)
static int current_context;             /* 0 = context A, 1 = context B */
static rl_uptr wgl_answer_override;     /* nonzero: what wglGetProcAddress answers instead (failure values) */
static int wgl_override_on;
static const char *expect_text;         /* what the driver should be given */
static u32 expect_len;
static u32 driver_ok, driver_bad, driver_calls[3];  /* [0] context A, [1] context B, [2] the exported one */
static const void *driver_last_string;
static int driver_last_len;
static u32 driver_error_seen;
static int getproc_has_no_wgl;          /* 1: the GL module answers 0 for wglGetProcAddress */
static int getproc_other_answers;       /* 1: the GL module answers with other addresses for the two names (a reloaded GL) */
static rl_uptr RL_GLAPI fake_wgl_other(const char *name) { (void)name; return 0; }
static int driver_parses = 1;           /* 0: only note what came (for pass-through checks) */
static int driver_nested;               /* 1: call the wrapper again from inside, once */
static rl_progstr_fn nested_target;

static void fake_driver(int which, u32 target, u32 format, int len, const void *string)
{
    driver_calls[which]++;
    driver_last_string = string;
    driver_last_len = len;
    driver_error_seen = fake_error;
    (void)target;
    (void)format;
    if (driver_parses) {
        /* Like Intel's driver: the length is ignored, the text is read to the first zero byte. */
        size_t n = strlen((const char *)string);
        if (n == expect_len && memcmp(string, expect_text, n) == 0) {
            driver_ok++;
        } else {
            driver_bad++;
        }
    }
    if (driver_nested) {
        static const char inner[] = "!!ARBfp1.0\nMOV result.color, fragment.color;\nEND\n";
        char *unterminated = (char *)malloc(sizeof inner + 8);
        const char *outer_text = expect_text;
        u32 outer_len = expect_len;
        driver_nested = 0;
        memcpy(unterminated, inner, sizeof inner - 1);
        memcpy(unterminated + sizeof inner - 1, "LEFTOVR", 8);   /* leftover bytes, then a zero */
        expect_text = inner;
        expect_len = sizeof inner - 1;
        nested_target(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)(sizeof inner - 1), unterminated);
        expect_text = outer_text;
        expect_len = outer_len;
        free(unterminated);
    }
    fake_error = 0xD0D0;    /* what the driver leaves for its caller */
}

static void RL_GLAPI fake_progstr_a(u32 t, u32 f, int len, const void *s) { fake_driver(0, t, f, len, s); }
static void RL_GLAPI fake_progstr_b(u32 t, u32 f, int len, const void *s) { fake_driver(1, t, f, len, s); }
static void RL_GLAPI fake_progstr_export(u32 t, u32 f, int len, const void *s) { fake_driver(2, t, f, len, s); }
static void RL_GLAPI fake_get_integerv(u32 name, int *value) { (void)name; *value = -1; }

static rl_uptr RL_GLAPI fake_wgl(const char *name)
{
    fake_error = 999;   /* a lookup may change the thread's last error; the caller must not see it */
    if (strcmp(name, "glProgramStringARB") != 0) {
        return 0;
    }
    if (wgl_override_on) {
        return wgl_answer_override;
    }
    return current_context == 0 ? (rl_uptr)fake_progstr_a : (rl_uptr)fake_progstr_b;
}

static rl_uptr RL_GLAPI fake_getproc(rl_uptr module, const char *name)
{
    if ((rl_uptr)name <= 0xFFFF) {
        return FAKE_ORDINAL_ANSWER;
    }
    if (module == FAKE_GL_MODULE && strcmp(name, "glGetIntegerv") == 0) {
        return (rl_uptr)fake_get_integerv;
    }
    if (module == FAKE_GL_MODULE && strcmp(name, "wglGetProcAddress") == 0 && !getproc_has_no_wgl) {
        return getproc_other_answers ? (rl_uptr)fake_wgl_other : (rl_uptr)fake_wgl;
    }
    if (module == FAKE_GL_MODULE && strcmp(name, "glProgramStringARB") == 0) {
        return getproc_other_answers ? (rl_uptr)fake_progstr_b : (rl_uptr)fake_progstr_export;
    }
    if (module == FAKE_KERNEL32 && strcmp(name, "SetThreadDescription") == 0) {
        return FAKE_THREAD_DESCRIPTION;
    }
    fake_error = 127;   /* ERROR_PROC_NOT_FOUND */
    return 0;
}

/* The pretend graphics fix, as Windows maps it: KERNEL32 imports GetModuleHandleA, GetProcAddress
 * (unless left out) and LoadLibraryA, by name; SizeOfImage in its headers. */
#define ASI_SIZE 0x1000u
static u32 build_asi_image(u8 *image, int with_getproc)
{
    u32 pe = 0x80, opt = pe + 24, table = 0x400;
    memset(image, 0, ASI_SIZE);
    image[0] = 'M'; image[1] = 'Z';
    image[0x3C] = (u8)pe;
    memcpy(image + pe, "PE\0\0", 4);
    image[opt] = 0x0B; image[opt + 1] = 0x01;
    image[opt + 56] = (u8)ASI_SIZE; image[opt + 57] = (u8)(ASI_SIZE >> 8);    /* SizeOfImage */
    image[opt + 0x68] = (u8)table; image[opt + 0x69] = (u8)(table >> 8);
    #define PUT16(off, v) do { image[(off)] = (u8)(v); image[(off) + 1] = (u8)((v) >> 8); } while (0)
    PUT16(table + 0, 0x500); PUT16(table + 12, 0x600); PUT16(table + 16, 0x700);  /* names, dll, slots */
    strcpy((char *)image + 0x600, "KERNEL32.dll");
    PUT16(0x500, 0x800);
    PUT16(0x504, with_getproc ? 0x820 : 0x860);
    PUT16(0x508, 0x840);
    strcpy((char *)image + 0x802, "GetModuleHandleA");
    strcpy((char *)image + 0x822, "GetProcAddress");
    strcpy((char *)image + 0x842, "LoadLibraryA");
    strcpy((char *)image + 0x862, "GetProcAddressX");
    #undef PUT16
    return ASI_SIZE;
}
#define ASI_GETPROC_SLOT 0x704u

/* What the real fix does at install, through its slot: the module check, then the lookups, then
 * every program with a length and no zero byte, followed by leftover bytes. Returns the driver
 * failures it caused. */
static rl_progstr_fn asi_lookup_progstr(void)
{
    rl_getproc_fn getproc = (rl_getproc_fn)fake_slots[ASI_GETPROC_SLOT / 4];
    rl_wglproc_fn wgl;
    rl_uptr p;
    if (getproc(FAKE_GL_MODULE, "glGetIntegerv") == 0) {
        return 0;
    }
    wgl = (rl_wglproc_fn)getproc(FAKE_GL_MODULE, "wglGetProcAddress");
    p = wgl("glProgramStringARB");
    if (p <= 3 || p == (rl_uptr)-1) {
        p = getproc(FAKE_GL_MODULE, "glProgramStringARB");    /* the fix's fallback */
    }
    return (rl_progstr_fn)p;
}

static char *program_text(u32 n, u32 *len)
{
    char *text = (char *)malloc(512);
    int written = snprintf(text, 512, "!!ARBfp1.0\n# program %u\nTEMP t;\nMOV t, fragment.color;\n%sMOV result.color, t;\nEND\n",
        n, n % 3 == 0 ? "MUL t, t, fragment.color;\n" : "");
    *len = (u32)written;
    return text;
}

static u32 asi_compile_all(rl_progstr_fn f, u32 programs)
{
    u32 n, before = driver_bad;
    for (n = 0; n < programs; n++) {
        u32 len;
        char *text = program_text(n, &len);
        /* The program's bytes, no zero byte, then leftover heap bytes (a zero far behind them). */
        char *heap = (char *)malloc(len + 16);
        memcpy(heap, text, len);
        memcpy(heap + len, "sTerminated\x0b\x0c\x10J", 15);
        heap[len + 15] = 0;
        expect_text = text;
        expect_len = len;
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)len, heap);
        free(heap);
        free(text);
    }
    return driver_bad - before;
}

static void fake_world_reset(void)
{
    memset(fake_slots, 0, sizeof fake_slots);
    fake_slot_write_fails = 0;
    fake_alloc_fails = 0;
    fake_allocs = fake_frees = 0;
    fake_error = 0;
    current_context = 0;
    wgl_override_on = 0;
    wgl_answer_override = 0;
    driver_ok = driver_bad = 0;
    driver_calls[0] = driver_calls[1] = driver_calls[2] = 0;
    driver_parses = 1;
    driver_nested = 0;
    getproc_has_no_wgl = 0;
}

static void test_image_size(void)
{
    static u8 image[ASI_SIZE];
    u32 cut;
    build_asi_image(image, 1);
    CHECK("image size from the headers", rl_image_size(image, ASI_SIZE) == ASI_SIZE);
    CHECK("image size: only the headers needed", rl_image_size(image, 0x80 + 24 + 60) == ASI_SIZE);
    CHECK("image size: one byte short of SizeOfImage is no image", rl_image_size(image, 0x80 + 24 + 59) == 0);
    CHECK("image size: not a program", rl_image_size((const u8 *)"hello", 5) == 0);
    image[0x80 + 24] = 0x0B; image[0x80 + 25] = 0x02;
    CHECK("image size: a 64-bit image is refused", rl_image_size(image, ASI_SIZE) == 0);
    build_asi_image(image, 1);
    image[0x81] = 'X';
    CHECK("image size: no PE signature", rl_image_size(image, ASI_SIZE) == 0);
    CHECK("image size: no image at all", rl_image_size(0, ASI_SIZE) == 0);
    build_asi_image(image, 1);
    for (cut = 0; cut <= 0x100; cut++) {
        u8 *copy = (u8 *)malloc(cut == 0 ? 1 : cut);
        memcpy(copy, image, cut);
        (void)rl_image_size(copy, cut);     /* never reads past what it is told (address checker) */
        free(copy);
    }
}

/* One of two threads that call the wrapper at the same time with something that is passed on
 * unchanged (a vertex program): each call raises two counts. */
#define COUNT_CALLS 200000u
static void *count_worker(void *arg)
{
    rl_progstr_fn f = (rl_progstr_fn)(size_t)arg;
    u32 i;
    for (i = 0; i < COUNT_CALLS; i++) {
        f(0x8620u, RL_GL_PROGRAM_ASCII, 3, "abc");
    }
    return 0;
}

static void test_glwrap_e2e(void)
{
    static u8 image[ASI_SIZE];
    struct rl_glwrap_counts n;
    rl_progstr_fn f;
    rl_getproc_fn slot;
    u32 size = build_asi_image(image, 1);

    CHECK("the pretend fix's GetProcAddress slot is where rl_find_import finds it",
        rl_find_import(image, size, "kernel32.dll", "GetProcAddress") == ASI_GETPROC_SLOT);

    /* Without the workaround: every program reaches the driver with leftover bytes after it. This
     * is the crash of the maintainer's PC, and it must stay visible here. */
    fake_world_reset();
    fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
    f = asi_lookup_progstr();
    CHECK("without the workaround the fix talks to the driver directly", f == fake_progstr_a);
    CHECK("without the workaround all 67 programs are misread", asi_compile_all(f, 67) == 67);

    /* With it: the same calls, every program read exactly. */
    fake_world_reset();
    fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
    CHECK("the workaround goes in", rl_glwrap_install(image, size) == RL_GLWRAP_IN);
    CHECK("the slot now points at the workaround", fake_slots[ASI_GETPROC_SLOT / 4] == (rl_uptr)rl_glwrap_get_proc);
    f = asi_lookup_progstr();
    CHECK("the fix gets a wrapper, not the driver", f != 0 && f != fake_progstr_a && f != fake_progstr_b);
    CHECK("with the workaround no program is misread", asi_compile_all(f, 67) == 0 && driver_ok == 67);
    rl_glwrap_counts_now(&n);
    CHECK("counts: 67 calls, all terminated", n.calls == 67 && n.terminated == 67 && n.passed == 0 && n.nomem == 0 && n.missing == 0);
    CHECK("counts: two wrappers handed (wglGetProcAddress, glProgramStringARB)", n.handed == 2);
    CHECK("the static buffer was enough", fake_allocs == 0);

    /* Several contexts: the function of the context current now, asked for on every call. */
    driver_calls[0] = driver_calls[1] = 0;
    current_context = 1;
    asi_compile_all(f, 1);
    current_context = 0;
    asi_compile_all(f, 1);
    CHECK("context B's call reaches B's function, then A's reaches A's", driver_calls[1] == 1 && driver_calls[0] == 1);

    /* Last error: the driver sees the caller's, the caller sees the driver's. */
    fake_error = 0xABCD;
    expect_text = "";
    expect_len = 0;
    f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, 0, "X");
    CHECK("the driver sees the caller's last error, not the lookup's", driver_error_seen == 0xABCD);
    CHECK("the caller sees what the driver left", fake_error == 0xD0D0);
    CHECK("length 0: an empty text with its zero byte", driver_last_len == 0 && driver_ok >= 1);

    /* Names other than the two pass straight through; failures keep their last error. */
    slot = (rl_getproc_fn)fake_slots[ASI_GETPROC_SLOT / 4];
    CHECK("glGetIntegerv comes back unchanged", slot(FAKE_GL_MODULE, "glGetIntegerv") == (rl_uptr)fake_get_integerv);
    CHECK("another module's name comes back unchanged", slot(FAKE_KERNEL32, "SetThreadDescription") == FAKE_THREAD_DESCRIPTION);
    CHECK("an ordinal comes back unchanged", slot(FAKE_GL_MODULE, (const char *)(rl_uptr)5) == FAKE_ORDINAL_ANSWER);
    fake_error = 0;
    CHECK("an unknown name gives 0", slot(FAKE_GL_MODULE, "glNoSuchThing") == 0);
    CHECK("... with its own last error", fake_error == 127);


    /* What is not a fragment program in text form is passed on exactly as it came. */
    driver_parses = 0;
    {
        static const char vertex[] = "!!ARBvp1.0\nEND\n";
        f(0x8620u, RL_GL_PROGRAM_ASCII, (int)sizeof vertex - 1, vertex);
        CHECK("a vertex program is passed on unchanged", driver_last_string == vertex);
        f(RL_GL_FRAGMENT_PROGRAM, 0x1234u, (int)sizeof vertex - 1, vertex);
        CHECK("another format is passed on unchanged", driver_last_string == vertex);
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, 4, 0);
        CHECK("no text is passed on unchanged", driver_last_string == 0);
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, -1, vertex);
        CHECK("a negative length is passed on unchanged", driver_last_string == vertex && driver_last_len == -1);
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)RL_GLWRAP_MAX + 1, vertex);
        CHECK("a length past the limit is passed on unchanged", driver_last_string == vertex);
    }
    driver_parses = 1;

    /* Lengths at the edge of the kept buffer: 32767 still fits with its zero byte, 32768 does not. */
    {
        u32 len;
        for (len = RL_GLWRAP_STATIC - 1; len <= RL_GLWRAP_STATIC; len++) {
            char *text = (char *)malloc(len + 1);
            char *heap = (char *)malloc(len + 4);
            u32 allocs = fake_allocs;
            memset(text, 'A', len);
            text[len] = 0;
            memcpy(heap, text, len);
            memcpy(heap + len, "ZZ", 3);
            expect_text = text;
            expect_len = len;
            f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)len, heap);
            CHECK(len < RL_GLWRAP_STATIC ? "32767 bytes use the kept buffer" : "32768 bytes get their own copy",
                (fake_allocs - allocs) == (len < RL_GLWRAP_STATIC ? 0u : 1u));
            free(heap);
            free(text);
        }
        CHECK("every copy of its own is given back", fake_allocs == fake_frees);
    }

    /* No memory for a long copy: passed on unchanged and counted. */
    {
        u32 len = RL_GLWRAP_STATIC + 10;
        char *heap = (char *)calloc(len + 1, 1);
        memset(heap, 'B', len);
        rl_glwrap_counts_now(&n);
        fake_alloc_fails = 1;
        driver_parses = 0;
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)len, heap);
        driver_parses = 1;
        fake_alloc_fails = 0;
        {
            struct rl_glwrap_counts after;
            rl_glwrap_counts_now(&after);
            CHECK("no memory: passed on unchanged and counted", driver_last_string == heap && after.nomem == n.nomem + 1);
        }
        free(heap);
    }

    /* A call from inside the driver while the kept buffer is in use takes a copy of its own. */
    {
        u32 allocs = fake_allocs;
        u32 len;
        char *text = program_text(99, &len);
        char *heap = (char *)malloc(len + 4);
        memcpy(heap, text, len);
        memcpy(heap + len, "QQ", 3);
        expect_text = text;
        expect_len = len;
        nested_target = f;
        driver_nested = 1;
        driver_bad = 0;
        f(RL_GL_FRAGMENT_PROGRAM, RL_GL_PROGRAM_ASCII, (int)len, heap);
        CHECK("a nested call is read exactly too, from a copy of its own", driver_bad == 0 && fake_allocs == allocs + 1);
        free(heap);
        free(text);
    }

    /* wglGetProcAddress answering with one of the failure values: the fix falls back to the GL
     * module's own export, which is wrapped as well. */
    {
        static const rl_uptr failures_of_wgl[] = { 0, 1, 2, 3, (rl_uptr)-1 };
        u32 i;
        for (i = 0; i < 5; i++) {
            rl_progstr_fn g;
            fake_world_reset();
            fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
            rl_glwrap_install(image, size);
            wgl_override_on = 1;
            wgl_answer_override = failures_of_wgl[i];
            g = asi_lookup_progstr();
            CHECK("a failing wglGetProcAddress is not wrapped: the fallback is", g != 0 && g != fake_progstr_export);
            CHECK("the fallback's programs are read exactly", asi_compile_all(g, 5) == 0 && driver_calls[2] == 5);
        }
    }

    /* M5g/R5: a later lookup that answers with another address than the first (GL loaded again) is
     * not wrapped: the fix gets the driver's own function, and the count says so. */
    fake_world_reset();
    fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
    rl_glwrap_install(image, size);
    slot = (rl_getproc_fn)fake_slots[ASI_GETPROC_SLOT / 4];
    CHECK("the first lookups are wrapped", slot(FAKE_GL_MODULE, "wglGetProcAddress") != (rl_uptr)fake_wgl
        && slot(FAKE_GL_MODULE, "glProgramStringARB") != (rl_uptr)fake_progstr_export);
    rl_glwrap_counts_now(&n);
    CHECK("... two handed, none declined", n.handed == 2 && n.declined == 0);
    CHECK("the same answers again are wrapped again", slot(FAKE_GL_MODULE, "wglGetProcAddress") != (rl_uptr)fake_wgl);
    rl_glwrap_counts_now(&n);
    CHECK("... three handed, none declined", n.handed == 3 && n.declined == 0);
    getproc_other_answers = 1;
    CHECK("another wglGetProcAddress than the first comes back as it is", slot(FAKE_GL_MODULE, "wglGetProcAddress") == (rl_uptr)fake_wgl_other);
    rl_glwrap_counts_now(&n);
    CHECK("... and is counted as declined", n.handed == 3 && n.declined == 1);
    CHECK("another glProgramStringARB than the first comes back as it is", slot(FAKE_GL_MODULE, "glProgramStringARB") == (rl_uptr)fake_progstr_b);
    rl_glwrap_counts_now(&n);
    CHECK("... and is counted too", n.handed == 3 && n.declined == 2);
    CHECK("other names and failures are not 'declined'", slot(FAKE_GL_MODULE, "glGetIntegerv") == (rl_uptr)fake_get_integerv
        && slot(FAKE_GL_MODULE, "glNoSuchThing") == 0);
    rl_glwrap_counts_now(&n);
    CHECK("... the count stays", n.declined == 2);
    getproc_other_answers = 0;
    rl_glwrap_install(image, size);     /* already in: nothing is reset by a second install */

    /* M5g/R4: the counts are raised from the game's threads; two at once lose none. */
    fake_world_reset();
    fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
    rl_glwrap_install(image, size);
    {
        pthread_t workers[2];
        struct rl_glwrap_counts before, after;
        f = asi_lookup_progstr();
        driver_parses = 0;
        rl_glwrap_counts_now(&before);
        if (pthread_create(&workers[0], 0, count_worker, (void *)(size_t)f) == 0 && pthread_create(&workers[1], 0, count_worker, (void *)(size_t)f) == 0) {
            pthread_join(workers[0], 0);
            pthread_join(workers[1], 0);
        }
        rl_glwrap_counts_now(&after);
        if (after.calls - before.calls != 2 * COUNT_CALLS || after.passed - before.passed != 2 * COUNT_CALLS) {
            printf("  two threads: calls=%u passed=%u of %u\n", after.calls - before.calls, after.passed - before.passed, 2 * COUNT_CALLS);
        }
        CHECK("two threads calling at once: every call counted", after.calls - before.calls == 2 * COUNT_CALLS && after.passed - before.passed == 2 * COUNT_CALLS);
        driver_parses = 1;
    }

    /* A GL module without wglGetProcAddress (a fresh start, nothing kept yet): 0 back, never a
     * wrapper around nothing. */
    fake_world_reset();
    fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
    rl_glwrap_install(image, size);
    getproc_has_no_wgl = 1;
    slot = (rl_getproc_fn)fake_slots[ASI_GETPROC_SLOT / 4];
    CHECK("a wglGetProcAddress the module does not have gives 0, not a wrapper",
        slot(FAKE_GL_MODULE, "wglGetProcAddress") == 0 && fake_error == 127);
    getproc_has_no_wgl = 0;

    /* Installing: what can go wrong leaves the slot as it was. */
    {
        static u8 other[ASI_SIZE];
        u32 other_size = build_asi_image(other, 0);
        fake_world_reset();
        CHECK("no GetProcAddress import: not in", rl_glwrap_install(other, other_size) == RL_GLWRAP_NO_IMPORT);
        CHECK("no image: not in", rl_glwrap_install(0, 0) == RL_GLWRAP_NO_IMAGE);
        /* M6/DR-F5: the import table puts the slots at 0x702, so GetProcAddress's is at 0x706. */
        (void)build_asi_image(other, 1);
        other[0x410] = 0x02;
        other[0x411] = 0x07;
        fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
        CHECK("an unaligned slot: not in, and nothing read or written", rl_glwrap_install(other, other_size) == RL_GLWRAP_UNALIGNED
            && fake_slots[ASI_GETPROC_SLOT / 4] == (rl_uptr)fake_getproc);
        fake_slots[ASI_GETPROC_SLOT / 4] = 0;
        CHECK("an empty slot: not in", rl_glwrap_install(image, size) == RL_GLWRAP_EMPTY_SLOT);
        fake_slots[ASI_GETPROC_SLOT / 4] = (rl_uptr)fake_getproc;
        fake_slot_write_fails = 1;
        CHECK("a slot that cannot be written: not in", rl_glwrap_install(image, size) == RL_GLWRAP_NOT_WRITTEN);
        CHECK("... and the slot is as it was", fake_slots[ASI_GETPROC_SLOT / 4] == (rl_uptr)fake_getproc);
        fake_slot_write_fails = 0;
        CHECK("then it goes in", rl_glwrap_install(image, size) == RL_GLWRAP_IN);
        CHECK("a second install changes nothing", rl_glwrap_install(image, size) == RL_GLWRAP_IN
            && fake_slots[ASI_GETPROC_SLOT / 4] == (rl_uptr)rl_glwrap_get_proc);
        f = asi_lookup_progstr();
        CHECK("after a second install the chain still ends at the driver (no loop)", f != 0 && asi_compile_all(f, 3) == 0);
    }
}

/* ---- The HUD pinning (M5h, docs/adr/0018): the game's HUD layout spread to the screen's edges. */
static void hud_world(int w, int h, u32 W, u32 H)
{
    static const int at[6][2] = { { 10, 10 }, { 700, 10 }, { 10, 500 }, { 700, 500 }, { 399, 299 }, { 400, 300 } };
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    u32 i;
    fake_panel(6);
    w32(PANEL + 0x0C, (u32)w); w32(PANEL + 0x10, (u32)h);
    mem[MANAGER + 0x6C - MEM_BASE] = (u8)W; mem[MANAGER + 0x6D - MEM_BASE] = (u8)(W >> 8);
    mem[MANAGER + 0x6E - MEM_BASE] = (u8)H; mem[MANAGER + 0x6F - MEM_BASE] = (u8)(H >> 8);
    for (i = 0; i < 6; i++) {
        /* placed in the same quadrant of a layout of any size */
        w32(CONTROL(i) + 0x04, (u32)(at[i][0] * w / 800)); w32(CONTROL(i) + 0x08, (u32)(at[i][1] * h / 600));
        w32(CONTROL(i) + 0x0C, 50); w32(CONTROL(i) + 0x10, 40);
    }
    memset(&c, 0, sizeof c);
    c.width = W; c.height = H; c.hud = 1;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
}

/* The layout starts loading under a name, then the panel has loaded. Returns the notes. */
static u32 hud_load(const char *name, struct rl_note *notes, u32 max)
{
    struct { struct rl_frame f; u32 stack[2]; } s;
    struct rl_frame f;
    memset(&s, 0, sizeof s);
    memset(mem + 0x9000, 0, 32);
    memcpy(mem + 0x9000, name, strlen(name));
    s.f.ecx = PANEL;
    s.stack[1] = MEM_BASE + 0x9000;
    rl_ui_layout_started(&s.f);
    memset(&f, 0, sizeof f);
    f.ecx = PANEL;
    rl_ui_panel_loaded(&f);
    return rl_ui_take(notes, max, 0);
}

static const struct rl_note *hud_result(const struct rl_note *notes, u32 n)
{
    u32 i;
    for (i = 0; i < n; i++) {
        if (notes[i].kind == RL_NOTE_HUD || notes[i].kind == RL_NOTE_HUD_LEFT) {
            return &notes[i];
        }
    }
    return 0;
}

static int at_xy(u32 i, int x, int y)
{
    return (int)r32(CONTROL(i) + 0x04) == x && (int)r32(CONTROL(i) + 0x08) == y && r32(CONTROL(i) + 0x0C) == 50 && r32(CONTROL(i) + 0x10) == 40;
}

/* The shape of the game's real HUD (rule v2, M6). Sixteen of the 108 controls of the 800x600
 * layout, as rectangles (left, top, width, height), and where the game's OWN 1600x1200 layout has
 * the same controls: the rule must land within two pixels of the game's own answer. The rc.9 rule
 * (halves) sent the combat queue's icon and one of its buttons to the right edge, and left the
 * target-arrow box and the combat message at their 800x600 size (the rc.9 PC test). */
static const struct { const char *tag; int from[4], game[4]; } hud_shape[] = {
    { "combat message",           { 198,   6, 345,  50 }, {  198,    6, 1146,  50 } },
    { "combat message frame",     { 198,   6, 345,  50 }, {  198,    6, 1146,  50 } },
    { "target-arrow box",         {   3, 129, 794, 333 }, {    3,  129, 1594, 933 } },
    { "combat queue frame",       { 332, 508, 131,  77 }, {  732, 1107,  131,  77 } },
    { "combat queue icon",        { 418, 521,  32,  32 }, {  818, 1119,   32,  32 } },
    { "combat queue slot 1",      { 386, 541,  16,  16 }, {  786, 1140,   16,  16 } },
    { "combat queue slot 3",      { 350, 541,  16,  16 }, {  750, 1140,   16,  16 } },
    { "clear one (big)",          { 410, 511,  51,  53 }, {  810, 1110,   51,  53 } },
    { "clear all",                { 335, 563, 125,  35 }, {  735, 1163,  125,  35 } },
    { "map (512 wide, left)",     {   6,   6, 512, 512 }, {    6,    6,  512, 512 } },
    { "menu bar",                 { 548,   6, 245,  28 }, { 1349,    6,  245,  28 } },
    { "equip button",             { 547,   4,  32,  32 }, { 1347,    4,   32,  32 } },
    { "action description",       { 617, 512, 175,  26 }, { 1417, 1112,  177,  26 } },
    { "pause",                    {   6, 465,  35,  35 }, {    6, 1065,   35,  35 } },
    { "name bar",                 {   0,   0, 200,  26 }, {    0,    0,  200,  26 } },
    { "action button 3",          { 758, 537,  37,  60 }, { 1558, 1137,   37,  60 } },
};
#define HUD_SHAPE (sizeof hud_shape / sizeof hud_shape[0])

static void hud_shape_world(u32 W, u32 H)
{
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    u32 i;
    fake_panel(HUD_SHAPE);
    w32(PANEL + 0x0C, 800); w32(PANEL + 0x10, 600);
    mem[MANAGER + 0x6C - MEM_BASE] = (u8)W; mem[MANAGER + 0x6D - MEM_BASE] = (u8)(W >> 8);
    mem[MANAGER + 0x6E - MEM_BASE] = (u8)H; mem[MANAGER + 0x6F - MEM_BASE] = (u8)(H >> 8);
    for (i = 0; i < HUD_SHAPE; i++) {
        u32 k;
        for (k = 0; k < 4; k++) {
            w32(CONTROL(i) + 0x04 + k * 4, (u32)hud_shape[i].from[k]);
        }
    }
    memset(&c, 0, sizeof c);
    c.width = W; c.height = H; c.hud = 1;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
}

static int rect_is(u32 i, int l, int t, int w, int h)
{
    return (int)r32(CONTROL(i) + 0x04) == l && (int)r32(CONTROL(i) + 0x08) == t && (int)r32(CONTROL(i) + 0x0C) == w && (int)r32(CONTROL(i) + 0x10) == h;
}

static void test_hud_shape(void)
{
    struct rl_note notes[RL_RING];
    const struct rl_note *r;
    u32 n, i, off = 0, stretch_notes = 0;

    hud_shape_world(1600, 1200);
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    for (i = 0; i < HUD_SHAPE; i++) {
        u32 k;
        for (k = 0; k < 4; k++) {
            int d = (int)r32(CONTROL(i) + 0x04 + k * 4) - hud_shape[i].game[k];
            if (d < -2 || d > 2) {
                printf("    %s: field %u is %d, the game's own layout has %d\n", hud_shape[i].tag, k, (int)r32(CONTROL(i) + 0x04 + k * 4), hud_shape[i].game[k]);
                off++;
            }
        }
    }
    CHECK("at 1600x1200 every control lands where the game's own 1600x1200 layout has it", r != 0 && r->kind == RL_NOTE_HUD && off == 0);
    CHECK("three stretched, two kept, eleven moved", r != 0 && r->more == 3 && r->kept == 2 && r->count == 11);
    for (i = 0; i < n; i++) {
        if (notes[i].kind == RL_NOTE_HUD_STRETCH) {
            stretch_notes++;
            if (notes[i].rect[1] == 129) {
                CHECK("a stretch note says where the control is and how large it now is",
                    notes[i].rect[0] == 3 && notes[i].rect[2] == 3 && notes[i].rect[3] == 129 && notes[i].count == 1594 && notes[i].kept == 933);
            }
        }
    }
    CHECK("each stretched control is noted", stretch_notes == 3);

    /* The maintainer's screen: 2560x1440 (extra 1760 across, 840 down). */
    hud_shape_world(2560, 1440);
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("the combat queue stays together in the middle: frame, icon, slots and both buttons move by the same 880",
        rect_is(3, 1212, 1348, 131, 77) && rect_is(4, 1298, 1361, 32, 32) && rect_is(5, 1266, 1381, 16, 16)
        && rect_is(6, 1230, 1381, 16, 16) && rect_is(7, 1290, 1351, 51, 53) && rect_is(8, 1215, 1403, 125, 35));
    CHECK("the target-arrow box covers the screen between the top and bottom rows", rect_is(2, 3, 129, 2554, 1173));
    CHECK("the combat message spans the middle of the top row, short of the menu bar", rect_is(0, 198, 6, 2105, 50) && rect_is(10, 2308, 6, 245, 28));
    CHECK("the map and the name bar stay in the top-left corner", rect_is(9, 6, 6, 512, 512) && rect_is(14, 0, 0, 200, 26));
    CHECK("the action bar goes to the bottom-right corner", rect_is(15, 2518, 1377, 37, 60) && rect_is(12, 2377, 1352, 175, 26));

    /* A screen smaller than the layout in one direction never gives a control a negative size. */
    hud_world(1600, 1200, 1600, 900);
    w32(CONTROL(4) + 0x04, 10); w32(CONTROL(4) + 0x08, 590); w32(CONTROL(4) + 0x0C, 1500); w32(CONTROL(4) + 0x10, 100);
    n = hud_load("mipc216x12", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a spanning control that would get a negative height keeps its size",
        r != 0 && r->kind == RL_NOTE_HUD && rect_is(4, 10, 590, 1500, 100));
}

static void test_hud(void)
{
    struct rl_note notes[RL_RING];
    const struct rl_note *r;
    u32 n, i, moves = 0;

    /* 800x600 at 1920x1080: the right third moves right by 1120, the middle third by half of
     * that, the lower half down by 480. */
    CHECK("nothing of the HUD is touched before a HUD loads", (hud_world(800, 600, 1920, 1080), rl_ui_hud_touched() == 0));
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("the HUD is pinned", r != 0 && r->kind == RL_NOTE_HUD && strcmp(r->name, "mipc28x6") == 0
        && r->rect[0] == 800 && r->rect[1] == 600 && r->rect[2] == 1920 && r->rect[3] == 1080 && r->count == 5 && r->kept == 1 && r->more == 0);
    CHECK("... and from then on the HUD counts as touched (the crash guard's interface step)", rl_ui_hud_touched() == 1);
    CHECK("top left stays", at_xy(0, 10, 10));
    CHECK("top right moves right", at_xy(1, 1820, 10));
    CHECK("bottom left moves down", at_xy(2, 10, 980));
    CHECK("bottom right moves right and down", at_xy(3, 1820, 980));
    CHECK("the middle column moves right by half, and stays above the middle line", at_xy(4, 959, 299));
    CHECK("... and on the middle line it counts as below", at_xy(5, 960, 780));
    CHECK("the HUD panel now covers the screen", r32(PANEL + 0x04) == 0 && r32(PANEL + 0x08) == 0 && r32(PANEL + 0x0C) == 1920 && r32(PANEL + 0x10) == 1080);
    for (i = 0; i < n; i++) {
        moves += notes[i].kind == RL_NOTE_HUD_CONTROL;
    }
    CHECK("each moved control is noted", moves == 5);
    {
        u32 found_note = 0;
        for (i = 0; i < n; i++) {
            found_note += notes[i].kind == RL_NOTE_HUD_CONTROL && notes[i].rect[0] == 700 && notes[i].rect[1] == 10 && notes[i].rect[2] == 1820 && notes[i].rect[3] == 10;
        }
        CHECK("a note says where a control came from and went: 700,10 -> 1820,10", found_note == 1);
    }

    /* Loaded again (a second call for the same panel): nothing changes. */
    {
        struct rl_frame f;
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        mem[PANEL + 0x44 - MEM_BASE] = 2;
        rl_ui_panel_loaded(&f);
        CHECK("a second call changes nothing", rl_ui_take(notes, RL_RING, 0) == 0 && at_xy(1, 1820, 10));
    }

    /* 4K: by 3040 and 1560. */
    hud_world(800, 600, 3840, 2160);
    n = hud_load("MIPC28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("at 4K, any case of the name", r != 0 && r->kind == RL_NOTE_HUD && at_xy(3, 3740, 2060) && at_xy(0, 10, 10));

    /* The 1600x1200 layout (width 1600) on a 1600x900 screen: the lower half moves UP by 300. */
    hud_world(1600, 1200, 1600, 900);
    n = hud_load("mipc216x12", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a layout taller than the screen: the lower half moves up", r != 0 && r->kind == RL_NOTE_HUD
        && at_xy(3, 1400, 700) && at_xy(1, 1400, 20) && r->count == 3 && r->kept == 3);

    /* A HUD that started loading but never finished, its address then reused by a menu: the menu
     * starts its own layout, so it is not pinned (M5h review). */
    hud_world(800, 600, 1920, 1080);
    {
        struct { struct rl_frame f; u32 stack[2]; } s;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000, "mipc28x6", 9);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000;
        rl_ui_layout_started(&s.f);     /* the HUD starts... and is never finished */
    }
    n = hud_load("inventory", notes, RL_RING);
    CHECK("a reused address of an unfinished HUD is not pinned", hud_result(notes, n) == 0 && at_xy(1, 700, 10));

    /* Another layout: left alone, without a note (the HUD pinning alone touches only HUD layouts). */
    hud_world(800, 600, 1920, 1080);
    n = hud_load("mainmenu", notes, RL_RING);
    CHECK("another panel is left alone", hud_result(notes, n) == 0 && at_xy(1, 700, 10) && r32(PANEL + 0x0C) == 800);

    /* A control that is not as documented: nothing moves. */
    hud_world(800, 600, 1920, 1080);
    w32(CONTROL(4), CONTROL(4));
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("an odd control: not pinned, nothing moved", r != 0 && r->kind == RL_NOTE_HUD_LEFT && r->why == RL_WHY_CONTROL && at_xy(1, 700, 10) && calls == 0);
    CHECK("... and a HUD that was refused does not count as touched", rl_ui_hud_touched() == 0);

    /* The game is not at the configured size. */
    hud_world(800, 600, 1920, 1080);
    mem[MANAGER + 0x6C - MEM_BASE] = 0x00; mem[MANAGER + 0x6D - MEM_BASE] = 0x05;   /* 1280 */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("another screen size: not pinned", r != 0 && r->why == RL_WHY_SCREEN && at_xy(3, 700, 500));

    /* A panel not at 0,0. */
    hud_world(800, 600, 1920, 1080);
    w32(PANEL + 0x04, 5);
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a HUD panel not at 0,0: not pinned", r != 0 && r->why == RL_WHY_HUD_RECT && at_xy(3, 700, 500));

    /* The game's function misbehaves: stop for good. */
    hud_world(800, 600, 1920, 1080);
    misbehave_at = 0;
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a misbehaving set-rectangle stops the pinning", r != 0 && r->why == RL_WHY_CALL && calls == 1);
    CHECK("... and the HUD counts as touched: the game's function ran once", rl_ui_hud_touched() == 1);
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("... for the rest of the run", n == 0);

    /* What is left behind (C review E-1): the control moved before the failure shares the
     * misbehaving function, so it cannot be put back; it must not end up outside its panel, so
     * the panel still gets the screen's size, and the reason says some controls stay moved. */
    hud_world(800, 600, 1920, 1080);
    misbehave_at = 1;
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("stopped part-way: the control already moved stays moved, the others stay put, the panel covers the screen",
        r != 0 && r->why == RL_WHY_CALL_PART && calls == 2 && at_xy(1, 1820, 10) && at_xy(2, 10, 500) && at_xy(3, 700, 500)
        && r32(PANEL + 0x0C) == 1920 && r32(PANEL + 0x10) == 1080);
    /* With a function of its own that behaved, the control moved before is put back (M10). */
    hud_world(800, 600, 1920, 1080);
    w32(VTABLE + 0x40 + 4, SETEXTENT + 0x10);
    w32(CONTROL(1), VTABLE + 0x40);
    misbehave_at = 1;
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("... a control with a function that behaved is put back through it",
        r != 0 && r->why == RL_WHY_CALL && calls == 3 && last_fn == SETEXTENT + 0x10 && at_xy(1, 700, 10) && at_xy(2, 10, 500));

    /* The game's function takes the panel's memory away while the controls are moved (C review
     * F-1): the panel's size is not written without a second look, and (M10) every control is
     * put back, so nothing is left half pinned and the plain memory reason is true. */
    hud_world(800, 600, 1920, 1080);
    panel_gone_at = 0;
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a panel that is no longer writable after the game's calls is not written to",
        r != 0 && r->kind == RL_NOTE_HUD_LEFT && r32(PANEL + 0x0C) == 800 && r32(PANEL + 0x10) == 600);
    CHECK("... and every control is put back", r != 0 && r->why == RL_WHY_MEMORY && at_xy(1, 700, 10) && at_xy(2, 10, 500) && at_xy(3, 700, 500));
    /* M6/RV-WORD: when a moved control cannot be put back (something else changed it), the reason
     * must not read as if nothing had changed. */
    hud_world(800, 600, 1920, 1080);
    panel_gone_at = 0;
    grow_next = 77;         /* the first call also changes control 1's width after moving it */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("... a moved control that changed is not put back, and the reason says controls stay moved",
        r != 0 && r->why == RL_WHY_PART && r32(CONTROL(1) + 0x04) == 1820 && r32(CONTROL(1) + 0x0C) == 77 && at_xy(2, 10, 500) && at_xy(3, 700, 500));
    CHECK("... in words of its own", strcmp(rl_ui_why(RL_WHY_PART), "stopped part-way: some controls could not be put back and stay moved") == 0);

    /* H-N8: during the call for an earlier control, the game changes a control not yet moved
     * (control 3). It is not moved as pass 1 read it: every moved control is put back, the
     * changed one keeps the game's change, and the panel keeps its size (native review of M11). */
    hud_world(800, 600, 1920, 1080);
    grow_control = 3;
    grow_next = 77;         /* the first call (control 1) changes control 3's width */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a control changed before its turn: every moved control is put back, said so",
        r != 0 && r->kind == RL_NOTE_HUD_LEFT && r->why == RL_WHY_CHANGED && at_xy(1, 700, 10) && at_xy(2, 10, 500)
        && rect_is(3, 700, 500, 77, 40) && r32(PANEL + 0x0C) == 800 && r32(PANEL + 0x10) == 600 && rl_ui_hud_touched() == 1);

    /* Putting back after a change, when a moved control has changed too: it stays, the reason says
     * so, the panel covers the screen, and the note says where it stopped (control 3 of the list,
     * the fourth found: kept = 4). */
    hud_world(800, 600, 1920, 1080);
    grow_next = 77;         /* the first call (control 1) also changes control 1's width */
    swap_table_at = 1;      /* the second call (control 2) changes control 3's table */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a change, and a moved control that cannot be put back: part-way, said so",
        r != 0 && r->why == RL_WHY_PART && calls == 3 && r->kept == 4 && r32(CONTROL(1) + 0x04) == 1820 && r32(CONTROL(1) + 0x0C) == 77
        && at_xy(2, 10, 500) && r32(PANEL + 0x0C) == 1920 && r32(PANEL + 0x10) == 1080);

    /* A put-back call that misbehaves: no call into the game after it, and the reason names the
     * function, not a plain part-way stop (native review of M10, finding 2). */
    hud_world(800, 600, 1920, 1080);
    w32(VTABLE + 0x40 + 4, SETEXTENT + 0x10);
    w32(CONTROL(1), VTABLE + 0x40);     /* control 1 has a function of its own that behaved */
    swap_table_at = 1;      /* control 3 changes during control 2's call */
    misbehave_at = 2;       /* ... and putting control 2 back misbehaves */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a put-back call that misbehaves: no further call at all, the function named",
        r != 0 && r->why == RL_WHY_CALL_PART && calls == 3 && at_xy(1, 1820, 10) && r->kept == 4 && r->count == 6);
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("... and the hooks stay stopped", n == 0);

    /* Two functions misbehave: A moving control 3, then B putting control 2 back. Control 1 has A:
     * it must not be called again (native review of M10, finding 1). */
    hud_world(800, 600, 1920, 1080);
    w32(VTABLE + 0x40 + 4, SETEXTENT + 0x10);
    w32(CONTROL(2), VTABLE + 0x40);
    misbehave_at = 2;
    misbehave_too_at = 3;
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a function that misbehaved is never called again, whatever misbehaves after it",
        r != 0 && r->why == RL_WHY_CALL_PART && calls == 4 && at_xy(1, 1820, 10));
    /* The same loss of the panel when no control had to move (a screen of the layout's own size:
     * nothing was changed): the plain reason stands. */
    hud_world(800, 600, 800, 600);
    writable_asks_left = 1;     /* writable at the first look, gone at the second */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a panel lost with nothing moved: the plain memory reason", r != 0 && r->kind == RL_NOTE_HUD_LEFT && r->why == RL_WHY_MEMORY && calls == 0);
    writable_asks_left = -1;
    unwritable_from = unwritable_to = 0;

    /* The words for each reason (interface.c writes "hud not pinned: " and these). */
    CHECK("why: the call case", strcmp(rl_ui_why(RL_WHY_CALL), "the set-rectangle function is not as documented; HUD pinning stopped") == 0);
    CHECK("why: memory", strcmp(rl_ui_why(RL_WHY_MEMORY), "memory not readable or writable") == 0);
    CHECK("why: the other HUD reasons as before", strcmp(rl_ui_why(RL_WHY_SCREEN), "the game is not at the configured size") == 0
        && strcmp(rl_ui_why(RL_WHY_COUNT), "implausible number of controls") == 0 && strcmp(rl_ui_why(RL_WHY_CONTROL), "a control is not as documented") == 0
        && strcmp(rl_ui_why(RL_WHY_HUD_RECT), "the HUD panel is not at 0,0 or has an implausible size") == 0);
    CHECK("why: put back after a change (M10)", strcmp(rl_ui_why(RL_WHY_CHANGED), "a control changed while the panel was being moved; every control was put back") == 0
        && strcmp(rl_ui_why(RL_WHY_PART), "stopped part-way: some controls could not be put back and stay moved") == 0);
    CHECK("why: a misbehaving call with controls left moved names what stopped",
        strcmp(rl_ui_why(RL_WHY_CALL_PART), "the set-rectangle function is not as documented; HUD pinning stopped, some controls stay moved") == 0);
    CHECK("why: the numbers are loader 11's", RL_WHY_SCREEN == 2 && RL_WHY_COUNT == 3 && RL_WHY_CONTROL == 4 && RL_WHY_MEMORY == 5 && RL_WHY_CALL == 6
        && RL_WHY_HUD_RECT == 7 && RL_WHY_PART == 8 && RL_WHY_CHANGED == 9 && RL_WHY_CALL_PART == 10);
    CHECK("why: a code nobody knows is a question mark, never past the table (1 and 11 to 17 were the scaler's)",
        strcmp(rl_ui_why(1), "?") == 0 && strcmp(rl_ui_why(11), "?") == 0 && strcmp(rl_ui_why(17), "?") == 0 && strcmp(rl_ui_why(255), "?") == 0
        && strcmp(rl_ui_why(0), "") == 0);

    /* M6/L6: what the loader says at "healthy" about a HUD it has no result line for. Its two
     * numbers: HUD result lines written to the log, HUD result notes taken from the ring. */
    hud_world(800, 600, 1920, 1080);
    CHECK("no HUD has loaded: 'no HUD layout seen'", rl_ui_hud_report(0, 0) == RL_HUD_SAY_UNSEEN);
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("a HUD pinned and its line written: nothing more to say", hud_result(notes, n) != 0 && rl_ui_hud_report(1, 1) == RL_HUD_SAY_NOTHING);
    CHECK("... its note taken but the log had no room for the line: said as lost, not as unseen", rl_ui_hud_report(0, 1) == RL_HUD_SAY_LOST);
    hud_world(800, 600, 1920, 1080);
    {
        struct { struct rl_frame f; u32 stack[2]; } s;
        struct rl_frame f;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000, "mipc28x6", 9);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000;
        rl_ui_layout_started(&s.f);
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        rl_ui_panel_loaded(&f);
        CHECK("a HUD pinned, its note still waiting in the ring: nothing said yet (the next flush writes it)", rl_ui_hud_report(0, 0) == RL_HUD_SAY_NOTHING);
        CHECK("... and the note is there", (n = rl_ui_take(notes, RL_RING, 0)) != 0 && hud_result(notes, n) != 0);
    }
    hud_world(800, 600, 1920, 1080);
    {
        /* The ring is full of other notes when the HUD loads (a loading screen: 256 layouts within
         * the five seconds between two flushes): the HUD is pinned, and its result note still
         * finds the slot kept for it (M8/N-RING). A second result finds that slot used and is
         * dropped, and that is said. */
        struct { struct rl_frame f; u32 stack[2]; } s;
        struct rl_frame f;
        u32 k, dropped = 0;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000, "inventory", 10);
        s.f.ecx = PANEL + 0x800;
        s.stack[1] = MEM_BASE + 0x9000;
        for (k = 0; k < RL_RING; k++) {
            rl_ui_layout_started(&s.f);
        }
        memset(mem + 0x9000, 0, 32);
        memcpy(mem + 0x9000, "mipc28x6", 9);
        s.f.ecx = PANEL;
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        for (k = 0; k < 3; k++) {
            if (k == 1) {
                w32(PANEL + 0x04, 5);       /* the next two loads are refused: two more results */
            }
            rl_ui_layout_started(&s.f);
            mem[PANEL + 0x44 - MEM_BASE] = 2;
            rl_ui_panel_loaded(&f);
            if (k == 0) {
                CHECK("the ring was full of panel notes: the HUD was pinned, and its result note still came (a kept slot)", at_xy(1, 1820, 10)
                    && rl_ui_hud_touched() == 1 && rl_ui_hud_report(0, 0) == RL_HUD_SAY_NOTHING);
            }
        }
        CHECK("... once its kept slot is used, a result is lost: not 'no HUD layout seen' but a lost line", rl_ui_hud_report(0, 0) == RL_HUD_SAY_LOST);
        CHECK("... once a later HUD line is in the log there is nothing to say", rl_ui_hud_report(1, 1) == RL_HUD_SAY_NOTHING);
        n = rl_ui_take(notes, RL_RING, &dropped);
        CHECK("... the ring holds the layout notes and one result, and the drops were counted", n == RL_RING && notes[RL_RING - 1].kind == RL_NOTE_HUD
            && dropped != 0);
    }
    hud_world(800, 600, 1920, 1080);
    CHECK("a new start: nothing seen again", rl_ui_hud_report(0, 0) == RL_HUD_SAY_UNSEEN);
    w32(PANEL + 0x04, 5);
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("a HUD that was refused counts as seen too", hud_result(notes, n) != 0 && rl_ui_hud_report(1, 1) == RL_HUD_SAY_NOTHING && rl_ui_hud_report(0, 1) == RL_HUD_SAY_LOST);

    /* The game's function replaces the next control's function table while the controls are moved
     * (formal C review): the function saved in the first pass is not called for that control, and
     * (M10) the control moved before it is put back, so the HUD is never half pinned. */
    hud_world(800, 600, 1920, 1080);
    swap_table_at = 0;      /* the first call (control 1) changes control 2's table */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a control whose function table changed under us: the HUD is put back as it was",
        r != 0 && r->kind == RL_NOTE_HUD_LEFT && r->why == RL_WHY_CHANGED && calls == 2 && last_fn == SETEXTENT
        && at_xy(1, 700, 10) && at_xy(2, 10, 500) && at_xy(3, 700, 500) && r32(PANEL + 0x0C) == 800 && r32(PANEL + 0x10) == 600);

    /* The other two ways a control can change on the way (safety review of M10): another owner, or
     * memory that can no longer be read. Either puts the HUD back. */
    hud_world(800, 600, 1920, 1080);
    orphan_at = 0;          /* control 1's call gives control 2 another owner */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a control that changed owner on the way: the HUD is put back",
        r != 0 && r->why == RL_WHY_CHANGED && calls == 2 && at_xy(1, 700, 10) && r32(PANEL + 0x0C) == 800);
    hud_world(800, 600, 1920, 1080);
    hide_at = 0;            /* control 1's call makes control 2 unreadable */
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("a control that became unreadable on the way: the HUD is put back",
        r != 0 && r->why == RL_WHY_CHANGED && calls == 2 && at_xy(1, 700, 10) && r32(PANEL + 0x0C) == 800);
    set_unreadable(0, 0);

    /* A layout name shorter than sixteen characters at the very end of readable memory (C review
     * F-2): it is read up to its end, and no further. */
    hud_world(800, 600, 1920, 1080);
    {
        struct { struct rl_frame f; u32 stack[2]; } s;
        struct rl_frame f;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000 - 9, "mipc28x6", 9);
        set_unreadable(MEM_BASE + 0x9000, MEM_BASE + 0x9100);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000 - 9;
        rl_ui_layout_started(&s.f);
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        rl_ui_panel_loaded(&f);
        n = rl_ui_take(notes, RL_RING, 0);
        r = hud_result(notes, n);
        CHECK("a short name at the end of readable memory is read, and the HUD pinned", r != 0 && r->kind == RL_NOTE_HUD && strcmp(r->name, "mipc28x6") == 0 && at_xy(1, 1820, 10));
        set_unreadable(0, 0);
    }
    hud_world(800, 600, 1920, 1080);
    {
        struct { struct rl_frame f; u32 stack[2]; } s;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000 - 6, "mipc28", 6);   /* no end before memory stops being readable */
        set_unreadable(MEM_BASE + 0x9000, MEM_BASE + 0x9100);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000 - 6;
        rl_ui_layout_started(&s.f);     /* must not read past the readable part (the sanitizer watches) */
        n = rl_ui_take(notes, RL_RING, 0);
        CHECK("a name cut off by unreadable memory is taken as far as it can be read", n == 1 && notes[0].kind == RL_NOTE_LAYOUT && strcmp(notes[0].name, "mipc28") == 0);
        set_unreadable(0, 0);
    }

    /* With the HUD off, a mipc layout is not pinned. */
    {
        struct rl_ui_config c;
        hud_world(800, 600, 1920, 1080);
        memset(&c, 0, sizeof c);
        c.width = 1920; c.height = 1080; c.hud = 0;
        c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
        c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
        rl_ui_start(&c);
        n = hud_load("mipc28x6", notes, RL_RING);
        CHECK("hud off: the HUD is not pinned", hud_result(notes, n) == 0 && at_xy(1, 700, 10));
    }
}

/* Every way the HUD pinning refuses a HUD panel: nothing changes, and (but for a panel that has
 * not just loaded, which is no HUD load) a result note says why. Since loader 12 the HUD is the
 * only user of the move engine, so its refusals are tested here one by one, as the scaler's were. */
static void hud_layout(const char *name)
{
    struct { struct rl_frame f; u32 stack[2]; } s;
    memset(&s, 0, sizeof s);
    memset(mem + 0x9000, 0, 32);
    memcpy(mem + 0x9000, name, strlen(name));
    s.f.ecx = PANEL;
    s.stack[1] = MEM_BASE + 0x9000;
    rl_ui_layout_started(&s.f);
}

static u32 hud_loaded(struct rl_note *notes, u32 max)
{
    struct rl_frame f;
    memset(&f, 0, sizeof f);
    f.ecx = PANEL;
    rl_ui_panel_loaded(&f);
    return rl_ui_take(notes, max, 0);
}

static void test_hud_refusals(void)
{
    static u8 before[MEM_SIZE];
    struct rl_note notes[RL_RING];
    const struct rl_note *r;
    u32 n;

    #define HUD_REFUSED(what, setup, reason) do { hud_world(800, 600, 1920, 1080); hud_layout("mipc28x6"); (void)rl_ui_take(notes, RL_RING, 0); \
        setup; snapshot(before); n = hud_loaded(notes, RL_RING); r = hud_result(notes, n); \
        CHECK(what, calls == 0 && same_as(before) && rl_ui_hud_touched() == 0 \
            && (reason == 0 ? n == 0 : (r != 0 && r->kind == RL_NOTE_HUD_LEFT && r->why == reason && strcmp(r->name, "mipc28x6") == 0))); \
        set_unreadable(0, 0); unwritable_from = unwritable_to = 0; } while (0)
    HUD_REFUSED("not just loaded: ignored without a note", mem[PANEL + 0x44 - MEM_BASE] = 0, 0);
    HUD_REFUSED("an unreadable panel: ignored", set_unreadable(PANEL, PANEL + 4), 0);
    HUD_REFUSED("a HUD panel too large to be a HUD", w32(PANEL + 0x0C, 4097), RL_WHY_HUD_RECT);
    HUD_REFUSED("a HUD panel with no height", w32(PANEL + 0x10, 0), RL_WHY_HUD_RECT);
    HUD_REFUSED("a HUD panel not at the top", w32(PANEL + 0x08, 1), RL_WHY_HUD_RECT);
    HUD_REFUSED("too many controls", w32(PANEL + 0x24, 5000), RL_WHY_COUNT);
    HUD_REFUSED("an unreadable list", set_unreadable(LIST, LIST + 4), RL_WHY_COUNT);
    HUD_REFUSED("an unreadable manager", set_unreadable(MANAGER, MANAGER + 0x70), RL_WHY_MEMORY);
    HUD_REFUSED("an unreadable control", set_unreadable(CONTROL(1), CONTROL(1) + 4), RL_WHY_MEMORY);
    HUD_REFUSED("a control of another panel", w32(CONTROL(1) + 0x34, PANEL + 0x800), RL_WHY_CONTROL);
    HUD_REFUSED("a function table outside the game", w32(CONTROL(2), 0x12345678), RL_WHY_CONTROL);
    HUD_REFUSED("a function table inside code", w32(CONTROL(2), MEM_BASE + 0x200), RL_WHY_CONTROL);
    HUD_REFUSED("an unreadable function table", (w32(CONTROL(2), MEM_BASE + 0xB000), set_unreadable(MEM_BASE + 0xB000, MEM_BASE + 0xB008)), RL_WHY_CONTROL);
    HUD_REFUSED("a set-rectangle function outside code", w32(VTABLE + 4, MEM_BASE + 0x2000), RL_WHY_CONTROL);
    HUD_REFUSED("a control too wide to move safely", w32(CONTROL(0) + 0x0C, 9000), RL_WHY_CONTROL);
    HUD_REFUSED("a control too far left to move safely", w32(CONTROL(0) + 0x04, 0xFFFFDC00u), RL_WHY_CONTROL);
    HUD_REFUSED("a negative size", w32(CONTROL(1) + 0x10, 0xFFFFFFF0u), RL_WHY_CONTROL);
    HUD_REFUSED("a panel that cannot be written", (unwritable_from = PANEL, unwritable_to = PANEL + 0x40), RL_WHY_MEMORY);
    HUD_REFUSED("the screen's height is not the configured one", mem[MANAGER + 0x6E - MEM_BASE] = 0, RL_WHY_SCREEN);
    #undef HUD_REFUSED

    /* A layout whose name is not a HUD's, and a panel whose layout's name was not seen: left alone, no note. */
    hud_world(800, 600, 1920, 1080);
    hud_layout("mainmenu8x6");
    (void)rl_ui_take(notes, RL_RING, 0);
    snapshot(before);
    n = hud_loaded(notes, RL_RING);
    CHECK("a panel of another layout is left alone, without a note", n == 0 && calls == 0 && same_as(before));
    hud_world(800, 600, 1920, 1080);
    snapshot(before);
    n = hud_loaded(notes, RL_RING);
    CHECK("a panel whose layout's name was not seen is left alone, without a note", n == 0 && calls == 0 && same_as(before));
    hud_world(800, 600, 1920, 1080);
    hud_layout("mip");
    n = hud_loaded(notes, RL_RING);
    CHECK("a name shorter than mipc is no HUD's", hud_result(notes, n) == 0 && calls == 0);

    /* An empty slot in the control list is skipped. */
    hud_world(800, 600, 1920, 1080);
    w32(LIST + 4, 0);
    n = hud_load("mipc28x6", notes, RL_RING);
    r = hud_result(notes, n);
    CHECK("an empty slot in the list is skipped", r != 0 && r->kind == RL_NOTE_HUD && r->count == 4 && r->kept == 1 && calls == 4 && at_xy(3, 1820, 980));

    /* A call from inside the game's function is ignored: the HUD is pinned once. */
    hud_world(800, 600, 1920, 1080);
    reenter = 1;
    n = hud_load("mipc28x6", notes, RL_RING);
    reenter = 0;
    r = hud_result(notes, n);
    CHECK("a call from inside the game's function is ignored", r != 0 && r->kind == RL_NOTE_HUD && calls == 5 && at_xy(1, 1820, 10));

    /* Another thread is ignored: the first thread to call a hook owns them. */
    hud_world(800, 600, 1920, 1080);
    hud_layout("mipc28x6");
    (void)rl_ui_take(notes, RL_RING, 0);
    thread_now = 8;
    n = hud_loaded(notes, RL_RING);
    thread_now = 7;
    CHECK("another thread is ignored", n == 0 && calls == 0 && at_xy(1, 700, 10));
    n = hud_loaded(notes, RL_RING);
    CHECK("... and the owner thread's call still pins the HUD", hud_result(notes, n) != 0 && hud_result(notes, n)->kind == RL_NOTE_HUD && at_xy(1, 1820, 10));

    /* Nothing happens after stop, nor with the HUD pinning off (the hooks are never ready). */
    hud_world(800, 600, 1920, 1080);
    rl_ui_stop();
    n = hud_load("mipc28x6", notes, RL_RING);
    CHECK("nothing happens after stop", n == 0 && calls == 0 && at_xy(1, 700, 10));
}

int main(int argc, char **argv)
{
    test_sha256();
    test_cfg();
    test_cfg_numbers();
    test_cfg_old_ui_keys();
    test_ini_size();
    test_stubs();
    test_page_protection();
    test_protect_back();
    test_slot_write();
    test_wide();
    test_fix_kinds();
    test_imports();
    test_imports_unreadable();
    test_game_headers();
    test_guard();
    test_guard_ui();
    test_guard_long_log();
    test_guard_pieces();
    test_guard_read();
    test_died_log();
    test_thunk();
    test_call_sites();
    test_ring();
    test_layout_names();
    test_ui_two_threads();
    test_hud();
    test_hud_shape();
    test_hud_refusals();
    test_disjoint();
    test_cdecl_thunk();
    test_savefix();
    test_save_callers();
    test_image_size();
    test_glwrap_e2e();
    if (argc > 1) {
        test_sha256_of_file(argv[1]);
    } else {
        printf("  FAIL the pinned file was not given (first argument)\n");
        failures++;
    }
    if (argc > 2) {
        test_cfg_contract(argv[2]);
        test_cfg_digest(argv[2]);
        test_guard_contract(argv[2]);
    } else {
        printf("  FAIL the contract folder was not given (second argument)\n");
        failures++;
    }
    printf(failures == 0 ? "native host tests: all passed\n" : "native host tests: %d FAILED\n", failures);
    return failures == 0 ? 0 : 1;
}
