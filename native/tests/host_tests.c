/* Unit tests for the loader's portable parts, compiled and run on the build machine by
 * eng/native.ps1. The Windows-only part (loader.c) is not included here. */
#include <dirent.h>
#include <pthread.h>
#include <sys/stat.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "../loader/rl.h"
#include "../loader/k1dc_pin.h"
#include "../loader/ui.h"
#include "../loader/ui_census.h"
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
    /* rl_hud (the HUD pinning, active since 1.0.0-rc.9) shares its one site with rl_ui's panel
     * call; the two are never applied together, so it is checked against the graphics fix's
     * pages here and not against rl_ui (the test below says they are the same place). */
    const struct rl_group *groups[9] = { &rl_memfix, &rl_wide, &rl_ui, &rl_uifonts, &rl_uirows, &rl_uinames, &rl_uiwrap, &rl_savefix, &rl_hud };
    u32 g, h, i, j;
    for (g = 0; g < 9; g++) {
        for (i = 0; i < groups[g]->count; i++) {
            const struct rl_site *a = &groups[g]->sites[i];
            u32 first = a->va >> 12;
            u32 last = (a->va + a->orig_len - 1) >> 12;
            for (j = 0; j < 28; j++) {
                u32 other_first = k1dc_sites[j][0] >> 12;
                u32 other_last = (k1dc_sites[j][0] + k1dc_sites[j][1] - 1) >> 12;
                CHECK("no page shared with the graphics fix", last < other_first || first > other_last);
            }
            for (h = 0; h < 8; h++) {
                for (j = 0; j < groups[h]->count; j++) {
                    const struct rl_site *b = &groups[h]->sites[j];
                    if (a != b && !(g == 8 && h == 2 && j == 6)) {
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
    CHECK("died after applying ui: only the scaler goes off", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\nmemfix applied 4/4\r\napplying ui\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("ui=off on the first line keeps it off", guard("relight-loader 3 strikes=0 ui=off\r\napplying\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 1);
    CHECK("a good start with the scaler leaves it on (loader 3 wrote no exit)", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\napplying ui\r\nui applied s=2\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 0);
    CHECK("a good session with the scaler, closed normally, leaves it on", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui applied s=2\r\nhealthy\r\nexit t=90000\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 0);
    CHECK("healthy, then ended without exit with the scaler in: the interface goes off, no strike", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui applied s=2\r\nhealthy\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("observing, ended without exit: the interface goes off too", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\napplying ui\r\nui observing\r\nhealthy\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 1);
    CHECK("the HUD alone, healthy, ended without exit: nothing held against it (its five-second watch held)", guard("relight-loader 11 strikes=0 ui=on\r\napplying t=16\r\nhud hooks in\r\nhud applied\r\nhealthy\r\napplying hud t=40000\r\nhud held\r\n", &strikes) == 0 && strikes == 0 && ui_off_seen == 0);
    CHECK("died before the scaler: an ordinary strike, scaler not blamed", guard("relight-loader 3 strikes=0 ui=on\r\napplying\r\n", &strikes) == 1 && strikes == 1 && ui_off_seen == 0);
    CHECK("ui=off does not appear from text further down", guard("relight-loader 3 strikes=0 ui=on\r\nui=off\r\nhealthy\r\n", &strikes) == 0 && ui_off_seen == 0);
    CHECK("two earlier strikes still stay off", guard("relight-loader 3 strikes=2 ui=on\r\napplying\r\napplying ui\r\n", &strikes) == 1);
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

static void test_guard_long_log(void)
{
    /* A healthy session with the scaler on writes far more than four thousand characters before
     * "healthy". Read in pieces, as the loader does, it must still be seen as healthy. */
    static char log[60000];
    struct rl_guard_seen seen;
    u32 len = 0, strikes = 9, i;
    int ui_off = 1;
    char piece[512];
    len += (u32)snprintf(log + len, sizeof log - len, "relight-loader 3 strikes=0 ui=on\r\nk1dc loaded\r\ngate reached\r\napplying\r\napplying ui\r\nui applied s=2\r\n");
    for (i = 0; i < 400; i++) {
        len += (u32)snprintf(log + len, sizeof log - len, "layout 0x%08X inventory\r\npanel 0x%08X 0,0,640,480 controls=37 scaled\r\n", i, i);
    }
    CHECK("the test log is long", len > 20000);
    len += (u32)snprintf(log + len, sizeof log - len, "healthy\r\n");

    {
        struct log_reader from = { log, len, 0, 512, 0, 0, 0 };
        CHECK("a long log is read to its end", rl_guard_read(&seen, read_log, &from, (u8 *)piece, sizeof piece) == 1 && from.at == len);
    }
    CHECK("a long healthy log read in pieces is healthy", rl_guard_decide(&seen, &strikes, &ui_off) == 0 && strikes == 0 && ui_off == 0);

    /* The same log without the last line: the game died with the scaler in. */
    len -= 9;
    CHECK("the same log cut before healthy: the scaler goes off, nothing else", rl_guard(log, len, &strikes, &ui_off) == 0 && ui_off == 1 && strikes == 0);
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

static void test_cfg_ui(void)
{
    struct rl_cfg c = parse("enabled=1\nwidth=2560\nheight=1440\nhud=1\nui=2\nuifonts=1\nuirows=1\n");
    CHECK("cfg ui read", c.ui == 2 && c.uifonts && c.uirows);
    c = parse("width=3840\nheight=2160\nhud=1\nui=3\n");
    CHECK("cfg ui 3 at 4K, parts off unless asked", c.ui == 3 && !c.uifonts && !c.uirows);
    c = parse("width=3840\nheight=2160\nui=3\nuifonts=1\n");
    CHECK("cfg no factor without the HUD pinned", c.ui == 0 && !c.uifonts);
    c = parse("width=2560\nheight=1600\nhud=1\nui=3\nuifonts=1\n");
    CHECK("cfg a factor that does not go with the size is off, and so are its parts", c.ui == 0 && !c.uifonts);
    c = parse("ui=2\nuifonts=1\nhud=1\n");
    CHECK("cfg no factor without widescreen", c.ui == 0 && !c.uifonts);
    c = parse("width=3840\nheight=2160\nhud=1\nui=4\n");
    CHECK("cfg 4 is no longer a factor", c.ui == 0);
    c = parse("width=2560\nheight=1440\nhud=1\nui=2x\nuifonts=1\n");
    CHECK("cfg digits only for ui", c.ui == 0 && !c.uifonts);
    c = parse("width=1600\nheight=900\nui=1\nuifonts=1\nuirows=1\n");
    CHECK("cfg observe at any widescreen size, without the HUD, and it enlarges nothing", c.ui == 1 && !c.uifonts && !c.uirows);
    c = parse("ui=1\n");
    CHECK("cfg no observing without widescreen", c.ui == 0);
    CHECK("factor for size", rl_scale_for(2560, 1440) == 2 && rl_scale_for(2560, 1600) == 2 && rl_scale_for(3840, 2160) == 3 && rl_scale_for(800, 600) == 0);
    CHECK("the smaller sizes keep the original interface", rl_scale_for(1600, 900) == 0 && rl_scale_for(1680, 1050) == 0
        && rl_scale_for(1920, 1080) == 0 && rl_scale_for(1920, 1200) == 0 && rl_scale_for(2560, 1080) == 0);
}

static void test_call_sites(void)
{
    u8 buf[512];
    struct rl_patch patches[RL_GROUP_MAX];
    struct rl_values v;
    const u32 page = 0x03210000, panel_fn = 0x10001234;
    u32 used;
    const struct rl_site *site = &rl_ui.sites[6];
    const u8 *w = buf;

    memset(&v, 0, sizeof v);
    v.scale = 2;
    v.handlers[RL_HANDLER_PANEL] = panel_fn;
    used = rl_build_group(&rl_ui, &v, buf, sizeof buf, page, patches);
    CHECK("ui group builds: one wrapper of 16 + 7 + 5 bytes", used == 28);

    /* The six centring numbers, times two. */
    CHECK("640 -> 1280", memcmp(patches[0].bytes, "\x00\x05\x00\x00", 4) == 0 && patches[0].len == 4);
    CHECK("480 -> 960", memcmp(patches[1].bytes, "\xC0\x03\x00\x00", 4) == 0);
    CHECK("-640 -> -1280", memcmp(patches[2].bytes, "\x00\xFB\xFF\xFF", 4) == 0 && memcmp(patches[4].bytes, "\x00\xFB\xFF\xFF", 4) == 0);
    CHECK("-480 -> -960", memcmp(patches[3].bytes, "\x40\xFC\xFF\xFF", 4) == 0 && memcmp(patches[5].bytes, "\x40\xFC\xFF\xFF", 4) == 0);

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
    CHECK("site jumps to the wrapper and pads with no-ops", patches[6].len == 7 && patches[6].bytes[0] == 0xE9
        && rel32_target(patches[6].bytes, site->va) == page && patches[6].bytes[5] == 0x90 && patches[6].bytes[6] == 0x90);

    v.scale = 3;
    CHECK("builds at 3 (3840x2160, loader 11)", rl_build_group(&rl_ui, &v, buf, sizeof buf, page, patches) == 28);
    CHECK("640 -> 1920, -480 -> -1440", memcmp(patches[0].bytes, "\x80\x07\x00\x00", 4) == 0 && memcmp(patches[3].bytes, "\x60\xFA\xFF\xFF", 4) == 0);
    CHECK("uirows builds at 3: 56 -> 168", rl_build_group(&rl_uirows, &v, 0, 0, 0, patches) == 0 && memcmp(patches[0].bytes, "\xA8\x00\x00\x00", 4) == 0);

    v.scale = 4;
    CHECK("a scale other than 2 or 3 builds nothing (4 was rc.8's)", rl_build_group(&rl_ui, &v, buf, sizeof buf, page, patches) == RL_BUILD_FAILED
        && rl_build_group(&rl_uirows, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);

    /* The HUD pinning's group (active since 1.0.0-rc.9): the same panel-loaded call alone, built
     * with scale 1 as interface.c's apply_hud does. It has no number to scale, so the scale does
     * not stop it (test review T5: this group was built by no test). */
    v.scale = 1;
    CHECK("the hud group is the panel-loaded call of the ui group, alone",
        rl_hud.count == 1 && rl_hud.sites[0].va == site->va && rl_hud.sites[0].kind == site->kind && rl_hud.sites[0].handler == RL_HANDLER_PANEL
        && rl_hud.sites[0].orig_len == site->orig_len && memcmp(rl_hud.sites[0].orig, site->orig, site->orig_len) == 0);
    memset(buf, 0xCC, sizeof buf);
    CHECK("the hud group builds at scale 1: one wrapper", rl_build_group(&rl_hud, &v, buf, sizeof buf, page, patches) == 28);
    CHECK("... that calls our panel function and replays the site's bytes", buf[0] == 0x9C && buf[4] == 0xB8 && buf[5] == 0x34 && buf[6] == 0x12 && buf[8] == 0x10
        && memcmp(buf + 16, site->orig, site->orig_len) == 0 && rel32_target(buf + 16 + site->orig_len, page + 16 + site->orig_len) == site->va + site->orig_len);
    CHECK("... and the site jumps to it", patches[0].len == 7 && patches[0].bytes[0] == 0xE9 && rel32_target(patches[0].bytes, site->va) == page);
    v.handlers[RL_HANDLER_PANEL] = 0;
    CHECK("the hud group without a function to call builds nothing", rl_build_group(&rl_hud, &v, buf, sizeof buf, page, patches) == RL_BUILD_FAILED);
    v.handlers[RL_HANDLER_PANEL] = panel_fn;
    v.scale = 3;
    v.scale = 2;
    v.handlers[RL_HANDLER_PANEL] = 0;
    CHECK("no function to call builds nothing", rl_build_group(&rl_ui, &v, buf, sizeof buf, page, patches) == RL_BUILD_FAILED);
    v.handlers[RL_HANDLER_PANEL] = panel_fn;
    CHECK("too small a buffer builds nothing", rl_build_group(&rl_ui, &v, buf, 27, page, patches) == RL_BUILD_FAILED);

    /* Rows: sixteen plain numbers. */
    CHECK("uirows builds without a buffer", rl_build_group(&rl_uirows, &v, 0, 0, 0, patches) == 0 && rl_uirows.count == 16);
    CHECK("56 -> 112, 440 -> 880, 25 -> 50", memcmp(patches[0].bytes, "\x70\x00\x00\x00", 4) == 0 && memcmp(patches[9].bytes, "\x70\x03\x00\x00", 4) == 0
        && memcmp(patches[15].bytes, "\x32\x00\x00\x00", 4) == 0);

    /* The other two call sites replay bytes that read the stack and a segment register. */
    v.handlers[RL_HANDLER_FONT] = 0x10002000;
    v.handlers[RL_HANDLER_NAME] = 0x10003000;
    CHECK("uifonts wrapper", rl_build_group(&rl_uifonts, &v, buf, sizeof buf, page, patches) == 28 && memcmp(buf + 16, "\x8B\x8C\x24\x14\x20\x00\x00", 7) == 0);
    CHECK("uinames wrapper", rl_build_group(&rl_uinames, &v, buf, sizeof buf, page, patches) == 27 && memcmp(buf + 16, "\x64\xA1\x00\x00\x00\x00", 6) == 0
        && patches[0].len == 6 && patches[0].bytes[5] == 0x90);
}

/* ---- A pretend game memory for the scaler: 64 KB that stands for addresses from MEM_BASE up. */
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
static void wf(u32 a, float f) { memcpy(mem + (a - MEM_BASE), &f, 4); }
static float rf(u32 a) { float f; memcpy(&f, mem + (a - MEM_BASE), 4); return f; }

#define PANEL 0x00701000u
#define MANAGER 0x00702000u
#define LIST 0x00703000u
#define VTABLE 0x00704000u      /* "data" of the image */
#define SETEXTENT 0x00700100u   /* "code" of the image */
#define CONTROL(i) (0x00705000u + (u32)(i) * 0x100)
#define TEXTURE 0x00708000u
#define FONT 0x00709000u

static u32 unwritable_from, unwritable_to;
static int misbehave_at = -1;
static int misbehave_too_at = -1;   /* a second call that misbehaves (native review of M10) */
static int panel_gone_at = -1;  /* at this call the game's function takes the panel's memory away (C review F-1) */
static int swap_table_at = -1;  /* at this call the game's function gives the NEXT control another function table */
static int orphan_at = -1;      /* at this call it gives the NEXT control another owner */
static int hide_at = -1;        /* at this call it makes the NEXT control unreadable */
static u32 grow_next;   /* the game's function changes the next control to this width (0: no) */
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
        w32(CONTROL(1) + 0x0C, grow_next);               /* ... and something else changes another control */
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

static void start_ui(u32 scale, int fonts)
{
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    memset(&c, 0, sizeof c);
    c.scale = scale; c.width = 1920; c.height = 1080;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    c.fonts = fonts;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
}

static struct rl_note panel_event(void)
{
    struct rl_frame f;
    struct rl_note n[4];
    memset(&f, 0, sizeof f);
    memset(n, 0, sizeof n);
    f.ecx = PANEL;
    rl_ui_panel_loaded(&f);
    (void)rl_ui_take(n, 4, 0);
    return n[0];
}

/* The layout starts loading under a name, as the game's StartLoadFromLayout tells it; the note
 * it leaves is taken, so that the next note is the panel's. The name lies outside the fixture's
 * structures (0xE000), and the call itself changes nothing. */
static void start_layout(const char *name)
{
    struct { struct rl_frame f; u32 stack[2]; } s;
    struct rl_note drain[8];
    memset(&s, 0, sizeof s);
    memset(mem + 0xE000, 0, 32);
    memcpy(mem + 0xE000, name, strlen(name));
    s.f.ecx = PANEL;
    s.stack[1] = MEM_BASE + 0xE000;
    rl_ui_layout_started(&s.f);
    (void)rl_ui_take(drain, 8, 0);
}

static void popup_panel(void)
{
    fake_panel(3);
    w32(PANEL + 0x04, 174); w32(PANEL + 0x08, 210); w32(PANEL + 0x0C, 290); w32(PANEL + 0x10, 87);
    w32(CONTROL(0) + 0x04, 0xFFFFFFFCu); w32(CONTROL(0) + 0x08, 0xFFFFFFFAu); w32(CONTROL(0) + 0x0C, 298); w32(CONTROL(0) + 0x10, 99);
}

static int panel_is(int l, int t, int w, int h)
{
    return (int)r32(PANEL + 0x04) == l && (int)r32(PANEL + 0x08) == t && (int)r32(PANEL + 0x0C) == w && (int)r32(PANEL + 0x10) == h;
}

static int control_is(u32 i, int l, int t, int w, int h)
{
    return (int)r32(CONTROL(i) + 0x04) == l && (int)r32(CONTROL(i) + 0x08) == t && (int)r32(CONTROL(i) + 0x0C) == w && (int)r32(CONTROL(i) + 0x10) == h;
}

/* The interface scaler of loader 11 (docs/adr/0019): every panel of the census, by its layout's
 * name and rectangle, multiplied by s from the 640x480 frame's corner; the first panel it does not
 * know stops it for the run. */
static void test_panels(void)
{
    struct rl_note n;
    u8 before[MEM_SIZE];

    fake_panel(3);
    start_ui(2, 0);
    start_layout("equip");
    n = panel_event();
    CHECK("a menu of the census is scaled and noted under its name", n.kind == RL_NOTE_SCALED && n.count == 3 && calls == 3 && strcmp(n.name, "equip") == 0);
    CHECK("each control got its own function and a doubled rectangle", last_fn == SETEXTENT && last_control == CONTROL(2)
        && last_rect[0] == 24 && last_rect[1] == 40 && last_rect[2] == 200 && last_rect[3] == 60);
    CHECK("the panel is 1280x960 now", panel_is(0, 0, 1280, 960));
    n = panel_event();
    CHECK("the panel is looked at once per layout: a second call changes nothing, and stops nothing", n.kind == 0 && calls == 3);
    start_layout("equip");
    n = panel_event();
    CHECK("loaded again without its own rectangle: the scaler stops, nothing more is changed",
        n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_RECT && calls == 3 && panel_is(0, 0, 1280, 960));

    fake_panel(3);
    start_ui(3, 0);
    start_layout("EQUIP");
    n = panel_event();
    CHECK("x3, and the name in any letter case", n.kind == RL_NOTE_SCALED && control_is(2, 36, 60, 300, 90) && panel_is(0, 0, 1920, 1440));

    popup_panel();
    start_ui(2, 0);
    start_layout("confirm");
    n = panel_event();
    CHECK("a popup: the panel's place in the frame is doubled too", n.kind == RL_NOTE_SCALED && panel_is(348, 420, 580, 174));
    CHECK("... and a control a little outside its panel is doubled like the rest", control_is(0, -8, -12, 596, 198) && control_is(1, 22, 40, 200, 60));

    fake_panel(2);
    w32(PANEL + 0x0C, 800); w32(PANEL + 0x10, 600);
    start_ui(2, 0);
    start_layout("mainmenu8x6");
    n = panel_event();
    CHECK("the 800x600 main menu becomes 1600x1200", n.kind == RL_NOTE_SCALED && panel_is(0, 0, 1600, 1200) && control_is(1, 22, 40, 200, 60));

    fake_panel(1);
    w32(PANEL + 0x0C, 1600); w32(PANEL + 0x10, 1200);
    start_ui(2, 0);
    start_layout("fade");
    snapshot(before);
    n = panel_event();
    CHECK("a panel the census leaves alone is noted and left", n.kind == RL_NOTE_LEFT && n.why == RL_WHY_LEAVE && calls == 0 && same_as(before));
    fake_panel(1);
    start_layout("equip");
    n = panel_event();
    CHECK("... and the scaler goes on", n.kind == RL_NOTE_SCALED && calls == 1);

    /* Every refusal stops the scaler for the run, and changes nothing. */
    #define REFUSED(what, name, setup, reason) do { fake_panel(3); start_ui(2, 0); start_layout(name); setup; snapshot(before); n = panel_event(); \
        CHECK(what, calls == 0 && same_as(before) && (reason == 0 ? n.kind == 0 : (n.kind == RL_NOTE_UI_STOPPED && n.why == reason))); \
        if (reason != 0) { fake_panel(3); start_layout("equip"); n = panel_event(); CHECK(what " (and it stays stopped)", calls == 0 && n.kind == 0); } } while (0)
    REFUSED("not just loaded: ignored without a note", "equip", mem[PANEL + 0x44 - MEM_BASE] = 0, 0);
    REFUSED("an unreadable panel: ignored", "equip", set_unreadable(PANEL, PANEL + 4), 0);
    REFUSED("a layout not on the census list", "nosuchpanel", (void)0, RL_WHY_UNLISTED);
    REFUSED("a name that only begins like one on the list", "equipx", (void)0, RL_WHY_UNLISTED);
    REFUSED("a name that is only the start of one on the list", "equi", (void)0, RL_WHY_UNLISTED);
    REFUSED("a panel not at the census's rectangle", "equip", w32(PANEL + 0x04, 5), RL_WHY_RECT);
    REFUSED("an 800x600 panel under a 640x480 name", "equip", (w32(PANEL + 0x0C, 800), w32(PANEL + 0x10, 600)), RL_WHY_RECT);
    REFUSED("a HUD layout the HUD pinning did not take", "maininterface", (void)0, RL_WHY_KIND);
    REFUSED("not at the configured size", "equip", (mem[MANAGER + 0x6C - MEM_BASE] = 0x00, mem[MANAGER + 0x6D - MEM_BASE] = 0x0F), RL_WHY_SCREEN);
    REFUSED("too many controls", "equip", w32(PANEL + 0x24, 5000), RL_WHY_COUNT);
    REFUSED("an unreadable list", "equip", set_unreadable(LIST, LIST + 4), RL_WHY_COUNT);
    REFUSED("an unreadable manager", "equip", set_unreadable(MANAGER, MANAGER + 0x70), RL_WHY_MEMORY);
    REFUSED("an unreadable control", "equip", set_unreadable(CONTROL(1), CONTROL(1) + 4), RL_WHY_MEMORY);
    REFUSED("a control of another panel", "equip", w32(CONTROL(1) + 0x34, PANEL + 0x800), RL_WHY_CONTROL);
    REFUSED("a function table outside the game", "equip", w32(CONTROL(2), 0x12345678), RL_WHY_CONTROL);
    REFUSED("a function table inside code", "equip", w32(CONTROL(2), MEM_BASE + 0x200), RL_WHY_CONTROL);
    REFUSED("a set-rectangle function outside code", "equip", w32(VTABLE + 4, MEM_BASE + 0x2000), RL_WHY_CONTROL);
    REFUSED("a control too wide to multiply safely", "equip", w32(CONTROL(0) + 0x0C, 9000), RL_WHY_CONTROL);
    REFUSED("a control too far left to multiply safely", "equip", w32(CONTROL(0) + 0x04, 0xFFFFDC00u), RL_WHY_CONTROL);
    REFUSED("a negative size", "equip", w32(CONTROL(1) + 0x10, 0xFFFFFFF0u), RL_WHY_CONTROL);
    REFUSED("a panel that cannot be written", "equip", (unwritable_from = PANEL, unwritable_to = PANEL + 0x40), RL_WHY_MEMORY);
    #undef REFUSED

    fake_panel(3);
    start_ui(2, 0);
    snapshot(before);
    n = panel_event();
    CHECK("a panel whose layout's name was not seen stops the scaler, unchanged", n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_UNLISTED
        && n.name[0] == 0 && calls == 0 && same_as(before));

    fake_panel(3);
    start_ui(2, 0);
    w32(LIST + 4, 0);
    start_layout("equip");
    n = panel_event();
    CHECK("an empty slot in the list is skipped", n.kind == RL_NOTE_SCALED && n.count == 2 && calls == 2);

    fake_panel(2);
    start_ui(2, 0);
    start_layout("equip");
    reenter = 1;
    n = panel_event();
    CHECK("a call from inside the game's function is ignored", n.kind == RL_NOTE_SCALED && calls == 2 && r32(CONTROL(0) + 0x0C) == 200);

    /* Between the two passes the game's code ran: a control whose numbers changed is never
     * multiplied (finding H-N8), and since M10 the whole panel is put back: never half scaled. */
    {
        static const u32 absurd[] = { 0x40000100u, 0x7FFFFFFFu, 0x80000100u, 641u, 101u };
        u32 k;
        for (k = 0; k < sizeof absurd / sizeof absurd[0]; k++) {
            fake_panel(3);
            start_ui(2, 0);
            start_layout("equip");
            grow_next = absurd[k];
            n = panel_event();
            CHECK("a control changed meanwhile: the panel is put back, the changed control untouched, the scaler stopped",
                n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_CHANGED && calls == 2 && r32(CONTROL(0) + 0x04) == 10 && r32(CONTROL(0) + 0x0C) == 100
                && r32(CONTROL(1) + 0x0C) == absurd[k] && r32(CONTROL(2) + 0x0C) == 100 && panel_is(0, 0, 640, 480));
        }
    }

    /* The game's function turns out not to be what the notes say: stop, and stay stopped. The
     * control moved before it shares that function, so it is not called again to put it back. */
    fake_panel(3);
    start_ui(2, 0);
    start_layout("equip");
    misbehave_at = 1;
    n = panel_event();
    CHECK("a misbehaving function stops the scaler at once, never called again to put back",
        n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_CALL_PART && calls == 2 && r32(CONTROL(0) + 0x0C) == 200 && panel_is(0, 0, 1280, 960));
    fake_panel(3);
    start_layout("equip");
    n = panel_event();
    CHECK("and it stays stopped for the rest of the run", calls == 0 && n.kind == 0);
    /* The control moved before has a function of its own that behaved: it is put back through it. */
    fake_panel(3);
    w32(VTABLE + 0x40 + 4, SETEXTENT + 0x10);
    w32(CONTROL(0), VTABLE + 0x40);
    start_ui(2, 0);
    start_layout("equip");
    misbehave_at = 1;
    n = panel_event();
    CHECK("... a control with a function that behaved is put back through that function",
        n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_CALL && calls == 3 && last_fn == SETEXTENT + 0x10 && r32(CONTROL(0) + 0x0C) == 100);

    fake_panel(1);
    start_ui(2, 0);
    start_layout("equip");
    (void)panel_event();
    fake_panel(1);
    thread_now = 8;
    start_layout("equip");
    n = panel_event();
    CHECK("another thread is ignored", calls == 0 && n.kind == 0);
    thread_now = 7;
    fake_panel(1);
    start_layout("equip");
    n = panel_event();
    CHECK("... and the panel it loaded stops the scaler at the owner's next call (it kept its size)", n.kind == RL_NOTE_UI_STOPPED && n.why == RL_WHY_MISSED && calls == 0);
    CHECK("... which says so", strcmp(rl_ui_why(RL_WHY_MISSED, 0), "a panel loaded where the scaler could not see it") == 0
        && strcmp(rl_ui_why(RL_WHY_HUD_FIT, 0), "the enlarged HUD is larger than the screen") == 0 && strcmp(rl_ui_why(RL_WHY_MISSED + 1, 0), "?") == 0);

    fake_panel(1);
    rl_ui_stop();
    start_layout("equip");
    n = panel_event();
    CHECK("nothing happens before start or after stop", calls == 0 && n.kind == 0);
    start_ui(4, 0);
    start_layout("equip");
    n = panel_event();
    CHECK("nothing happens with a factor other than 2 or 3", calls == 0 && n.kind == 0);
}

/* The census list the scaler reads (generated by eng/gui-census.py): what ui.c relies on. */
static void test_census(void)
{
    u32 i, k, bad = 0, hud = 0;
    for (i = 0; i < RL_UI_CENSUS_COUNT; i++) {
        const struct rl_ui_rule *r = &rl_ui_census[i];
        for (k = 0; r->name[k] != 0; k++) {
            bad += r->name[k] < 0x21 || r->name[k] > 0x7E || (r->name[k] >= 'A' && r->name[k] <= 'Z');
        }
        bad += k == 0 || k > 16 || r->kind < RL_UI_MENU || r->kind > RL_UI_LEAVE || r->width <= 0 || r->height <= 0 || r->width > 1600 || r->height > 1200;
        hud += r->kind == RL_UI_HUD && r->name[0] == 'm' && r->name[1] == 'i' && r->name[2] == 'p' && r->name[3] == 'c';
    }
    CHECK("census: 86 panels, names of 1 to 16 lower-case characters, kinds and sizes in range", RL_UI_CENSUS_COUNT == 86 && bad == 0);
    CHECK("census: the HUD layouts the pinning takes are on it", hud >= 8);
}

/* The HUD's fixture, further down (test_hud). */
static void hud_world(int w, int h, u32 W, u32 H);
static u32 hud_load(const char *name, struct rl_note *notes, u32 max);
static const struct rl_note *hud_result(const struct rl_note *notes, u32 n);
static int at_xy(u32 i, int x, int y);
static int rect_is(u32 i, int l, int t, int w, int h);

/* Observe (ui=1, loader 11): each panel is written to the log as the game has it, and nothing
 * changes. */
static void start_observe(int hud)
{
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    memset(&c, 0, sizeof c);
    c.scale = 1; c.width = 1920; c.height = 1080; c.observe = 1; c.hud = hud;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
}

static u32 panel_notes(struct rl_note *n, u32 max)
{
    struct rl_frame f;
    memset(&f, 0, sizeof f);
    memset(n, 0, sizeof *n * max);
    f.ecx = PANEL;
    rl_ui_panel_loaded(&f);
    return rl_ui_take(n, max, 0);
}

static void test_observe(void)
{
    struct rl_note n[8];
    u8 before[MEM_SIZE];
    u32 got;

    popup_panel();
    start_observe(0);
    start_layout("confirm");
    snapshot(before);
    got = panel_notes(n, 8);
    CHECK("observe: two notes, and nothing is changed", got == 2 && calls == 0 && same_as(before));
    CHECK("observe: the panel as it is, its flags and the census's word", n[0].kind == RL_NOTE_SEEN && strcmp(n[0].name, "confirm") == 0
        && n[0].object == PANEL && n[0].rect[0] == 174 && n[0].rect[1] == 210 && n[0].rect[2] == 290 && n[0].rect[3] == 87
        && n[0].count == 3 && n[0].kept == 2 && n[0].more == RL_UI_POPUP);
    CHECK("observe: its first control and the manager's screen size", n[1].kind == RL_NOTE_SEEN_CONTROL && n[1].object == CONTROL(0)
        && n[1].rect[0] == -4 && n[1].rect[1] == -6 && n[1].rect[2] == 298 && n[1].rect[3] == 99 && n[1].count == 1920 && n[1].kept == 1080);
    start_layout("confirm");
    (void)panel_notes(n, 8);
    start_layout("confirm");
    got = panel_notes(n, 8);
    CHECK("observe: a layout is told twice a run at most", got == 0);

    fake_panel(2);
    start_observe(0);
    w32(PANEL + 0x04, 3);
    start_layout("equip");
    (void)panel_notes(n, 8);
    CHECK("observe: a rectangle that is not the census's is said so", n[0].kind == RL_NOTE_SEEN && n[0].more == RL_UI_MENU + 16);
    start_layout("nosuchpanel");
    (void)panel_notes(n, 8);
    CHECK("observe: a layout not on the list", n[0].kind == RL_NOTE_SEEN && n[0].more == 0 && strcmp(n[0].name, "nosuchpanel") == 0);
    got = panel_notes(n, 8);
    CHECK("observe: a panel whose layout's name was not seen is told without one", got == 2 && n[0].kind == RL_NOTE_SEEN && n[0].name[0] == 0);
    w32(LIST, 0); w32(LIST + 4, 0);
    start_layout("journal");
    (void)panel_notes(n, 8);
    CHECK("observe: no readable control: the control note says none", n[1].kind == RL_NOTE_SEEN_CONTROL && n[1].object == 0 && n[1].rect[2] == 0);

    /* Observe and the HUD pinning together: the HUD is told as the game made it, then pinned. */
    hud_world(800, 600, 1920, 1080);
    start_observe(1);
    {
        struct rl_note all[16];
        u32 k, seen = 0, pinned = 0;
        got = hud_load("mipc28x6", all, 16);
        for (k = 0; k < got; k++) {
            seen += all[k].kind == RL_NOTE_SEEN && all[k].rect[2] == 800;
            pinned += all[k].kind == RL_NOTE_HUD;
        }
        CHECK("observe with the HUD pinned: the HUD is told before it is pinned, and pinned", seen == 1 && pinned == 1 && at_xy(3, 1820, 980));
    }
}

/* The scaler and the HUD (loader 11): enlarged by s, then pinned to the screen's edges. */
static void test_scaled_hud(void)
{
    struct rl_note notes[16];
    const struct rl_note *r;
    struct rl_ui_config c;
    struct rl_note drain[RL_RING];
    u32 got, k, stopped = 0;

    hud_world(800, 600, 2560, 1440);
    memset(&c, 0, sizeof c);
    c.scale = 2; c.width = 2560; c.height = 1440; c.hud = 1;
    c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
    c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
    got = hud_load("mipc28x6", notes, 16);
    r = hud_result(notes, got);
    CHECK("x2 HUD: pinned, the layout said at its enlarged size", r != 0 && r->kind == RL_NOTE_HUD && r->rect[0] == 1600 && r->rect[1] == 1200
        && r->rect[2] == 2560 && r->rect[3] == 1440);
    CHECK("x2 HUD: a corner control doubled and kept", rect_is(0, 20, 20, 100, 80));
    CHECK("x2 HUD: the bottom-right control doubled, then moved by the rest of the screen", rect_is(3, 2360, 1240, 100, 80));
    CHECK("x2 HUD: the panel is the screen", r32(PANEL + 0x0C) == 2560 && r32(PANEL + 0x10) == 1440);
    {
        /* Loaded again (a second call for the same panel, flag still set): nothing changes, and
         * the scaler goes on (native review M10: it stopped and set the fonts back). */
        struct rl_frame f;
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        mem[PANEL + 0x44 - MEM_BASE] = 2;
        rl_ui_panel_loaded(&f);
        got = rl_ui_take(notes, 16, 0);
        CHECK("x2 HUD: a second call changes nothing and does not stop the scaler", got == 0 && rect_is(3, 2360, 1240, 100, 80));
    }

    /* A listed 800x600 HUD at x3 on a 2160-line screen would be 2400x1800: wider than 3840 is
     * fine, but at a 1600-line screen it does not fit. Made-up screen 2560x1600 at x3. */
    hud_world(800, 600, 2560, 1600);
    c.scale = 3; c.width = 2560; c.height = 1600;
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
    got = hud_load("mipc28x6", notes, 16);
    r = hud_result(notes, got);
    stopped = 0;
    for (k = 0; k < got; k++) {
        stopped += notes[k].kind == RL_NOTE_UI_STOPPED && notes[k].why == RL_WHY_HUD_FIT;
    }
    CHECK("an enlarged HUD larger than the screen: the scaler stops", stopped == 1);
    CHECK("... and the HUD is pinned at its own size", r != 0 && r->kind == RL_NOTE_HUD && r->rect[0] == 800 && r->rect[1] == 600 && rect_is(3, 2460, 1500, 50, 40));
    c.scale = 2; c.width = 2560; c.height = 1440;

    /* A HUD the census does not have (a mod's): the scaler stops, the HUD is pinned at its own size. */
    hud_world(800, 600, 2560, 1440);
    rl_ui_start(&c);
    (void)rl_ui_take(drain, RL_RING, 0);
    got = hud_load("mipcmod", notes, 16);
    r = hud_result(notes, got);
    stopped = 0;
    for (k = 0; k < got; k++) {
        stopped += notes[k].kind == RL_NOTE_UI_STOPPED && notes[k].why == RL_WHY_UNLISTED;
    }
    CHECK("a HUD not on the census list: the scaler stops first", stopped == 1);
    CHECK("... and the HUD is pinned at its own size", r != 0 && r->kind == RL_NOTE_HUD && r->rect[0] == 800 && rect_is(3, 2460, 1340, 50, 40));
}

/* Fonts go back to their own size when the scaler stops. */
static void test_fonts_set_back(void)
{
    struct rl_note n;
    struct rl_frame f;
    struct rl_note got[4];
    fake_panel(3);
    w32(TEXTURE + 0x38, FONT);
    memcpy(mem + (TEXTURE + 0x98 - MEM_BASE), "fnt_d16x16b", 11);
    wf(FONT + 0x04, 0.16f); wf(FONT + 0x08, 0.13f); wf(FONT + 0x0C, 2.56f); wf(FONT + 0x10, 0.0f); wf(FONT + 0x14, -0.01f);
    start_ui(2, 1);
    memset(&f, 0, sizeof f);
    f.edi = TEXTURE;
    rl_ui_font_loaded(&f);
    (void)rl_ui_take(got, 4, 0);
    CHECK("set back: the font was doubled first", rf(FONT + 0x04) == 0.32f);
    start_layout("nosuchpanel");
    n = panel_event();
    CHECK("set back: the scaler stops and says how many fonts it set back", n.kind == RL_NOTE_UI_STOPPED && n.kept == 1);
    CHECK("set back: the font has its own measurements again", rf(FONT + 0x04) == 0.16f && rf(FONT + 0x08) == 0.13f && rf(FONT + 0x0C) == 2.56f
        && rf(FONT + 0x10) == 0.0f && rf(FONT + 0x14) == -0.01f);
    rl_ui_font_loaded(&f);
    CHECK("set back: and no font is enlarged after the stop", rl_ui_take(got, 4, 0) == 0 && rf(FONT + 0x04) == 0.16f);

    fake_panel(3);
    w32(TEXTURE + 0x38, FONT);
    memcpy(mem + (TEXTURE + 0x98 - MEM_BASE), "fnt_d16x16b", 11);
    wf(FONT + 0x04, 0.16f); wf(FONT + 0x0C, 2.56f);
    start_ui(2, 1);
    rl_ui_font_loaded(&f);
    (void)rl_ui_take(got, 4, 0);
    wf(FONT + 0x04, 0.5f);      /* the game has set it again since */
    start_layout("nosuchpanel");
    n = panel_event();
    CHECK("set back: a font the game has changed since is left as the game has it", n.kind == RL_NOTE_UI_STOPPED && n.kept == 0
        && rf(FONT + 0x04) == 0.5f && rf(FONT + 0x0C) == 5.12f);

    /* The owner only ever loads fonts; a panel loads on another thread (native review M10): the
     * owner's next font call stops the scaler and sets the fonts back, enlarging nothing more. */
    fake_panel(3);
    w32(TEXTURE + 0x38, FONT);
    memcpy(mem + (TEXTURE + 0x98 - MEM_BASE), "fnt_d16x16b", 11);
    wf(FONT + 0x04, 0.16f); wf(FONT + 0x08, 0.13f); wf(FONT + 0x0C, 2.56f); wf(FONT + 0x10, 0.0f); wf(FONT + 0x14, -0.01f);
    start_ui(2, 1);
    rl_ui_font_loaded(&f);
    (void)rl_ui_take(got, 4, 0);
    CHECK("fonts-only owner: the font was doubled", rf(FONT + 0x04) == 0.32f);
    thread_now = 8;
    start_layout("equip");
    n = panel_event();
    thread_now = 7;
    CHECK("fonts-only owner: the panel on the other thread is ignored", n.kind == 0);
    rl_ui_font_loaded(&f);
    CHECK("fonts-only owner: the next font call stops the scaler and sets the font back", rl_ui_take(got, 4, 0) == 1 && got[0].kind == RL_NOTE_UI_STOPPED
        && got[0].why == RL_WHY_MISSED && got[0].kept == 1 && rf(FONT + 0x04) == 0.16f);
    rl_ui_font_loaded(&f);
    CHECK("fonts-only owner: and nothing is enlarged after", rl_ui_take(got, 4, 0) == 0 && rf(FONT + 0x04) == 0.16f);
}

static struct rl_note font_event(void)
{
    struct rl_frame f;
    struct rl_note n[4];
    memset(&f, 0, sizeof f);
    memset(n, 0, sizeof n);
    f.edi = TEXTURE;
    rl_ui_font_loaded(&f);
    (void)rl_ui_take(n, 4, 0);
    return n[0];
}

static void fake_font(const char *name, u32 name_offset)
{
    set_unreadable(0, 0);
    memset(mem, 0, sizeof mem);
    unwritable_from = unwritable_to = 0;
    w32(TEXTURE + 0x38, FONT);
    memcpy(mem + (TEXTURE + name_offset - MEM_BASE), name, strlen(name) > 16 ? 16 : strlen(name));
    w32(FONT, 256);
    wf(FONT + 0x04, 0.16f); wf(FONT + 0x08, 0.13f); wf(FONT + 0x0C, 2.56f); wf(FONT + 0x10, 0.0f); wf(FONT + 0x14, -0.01f);
}

static void test_fonts(void)
{
    struct rl_note n;
    u8 before[MEM_SIZE];

    fake_font("fnt_d16x16b", 0x98);
    start_ui(2, 1);
    n = font_event();
    CHECK("a font is doubled exactly", n.kind == RL_NOTE_FONT && rf(FONT + 0x04) == 0.32f && rf(FONT + 0x08) == 0.26f && rf(FONT + 0x0C) == 5.12f);
    CHECK("zero stays zero, a negative spacing keeps its sign", rf(FONT + 0x10) == 0.0f && rf(FONT + 0x14) == -0.02f);
    CHECK("the name is noted", strcmp(n.name, "fnt_d16x16b") == 0);
    CHECK("the character count is not touched", r32(FONT) == 256);
    n = font_event();
    CHECK("the same font is never scaled twice", n.kind == 0 && rf(FONT + 0x04) == 0.32f);

    fake_font("DialogFont16x16", 0x78);
    start_ui(3, 1);
    n = font_event();
    {
        volatile float h = 0.16f, b = 0.13f, w = 2.56f, s = -0.01f;
        CHECK("times three, name found at the other documented place, any letter case", n.kind == RL_NOTE_FONT
            && rf(FONT + 0x04) == h * 3.0f && rf(FONT + 0x08) == b * 3.0f && rf(FONT + 0x0C) == w * 3.0f && rf(FONT + 0x14) == s * 3.0f && rf(FONT + 0x10) == 0.0f);
    }
    /* Times three without the floating-point unit: the same number the processor gives, rounded to
     * the nearest, for many values, ties and the largest mantissa among them. */
    {
        static const u32 special[] = { 0x3F800000u, 0x3FFFFFFFu, 0x3FAAAAABu, 0x3F555555u, 0x3E4CCCCDu, 0xBC23D70Au, 0x3F7FFFFFu, 0x3FD55555u };
        u32 k, wrong = 0, state = 12345;
        for (k = 0; k < 4000; k++) {
            u32 bits;
            volatile float x, want;
            if (k < sizeof special / sizeof special[0]) {
                bits = special[k];
            } else {
                state = state * 1103515245u + 12345u;
                bits = (state & 0x807FFFFFu) | ((100u + (state >> 8) % 41u) << 23);
            }
            fake_font("fnt_d16x16b", 0x98);
            w32(FONT + 0x0C, bits);
            start_ui(3, 1);
            (void)font_event();
            memcpy((void *)&x, &bits, 4);
            want = x * 3.0f;
            wrong += memcmp(mem + (FONT + 0x0C - MEM_BASE), (const void *)&want, 4) != 0;
        }
        CHECK("times three is the processor's own answer for 4000 values", wrong == 0);
    }

    #define UNTOUCHED(what, setup) do { fake_font("fnt_d16x16b", 0x98); start_ui(2, 1); setup; snapshot(before); n = font_event(); \
        CHECK(what, n.kind == 0 && same_as(before)); } while (0)
    UNTOUCHED("the credits fonts are left alone", memcpy(mem + (TEXTURE + 0x98 - MEM_BASE), "fnt_creditsa\0", 13));
    UNTOUCHED("a texture that is not a font", w32(TEXTURE + 0x38, 0));
    UNTOUCHED("a name that is not a font's", memcpy(mem + (TEXTURE + 0x98 - MEM_BASE), "lbl_mapbg\0\0\0", 12));
    UNTOUCHED("a name that is not text", (mem[TEXTURE + 0x98 - MEM_BASE] = 0x07, mem[TEXTURE + 0x99 - MEM_BASE] = 0xFF));
    UNTOUCHED("unreadable measurements", set_unreadable(FONT, FONT + 4));
    UNTOUCHED("measurements that cannot be written", (unwritable_from = FONT, unwritable_to = FONT + 0x18));
    UNTOUCHED("a height of zero", wf(FONT + 0x04, 0.0f));
    UNTOUCHED("a negative height", wf(FONT + 0x04, -0.16f));
    UNTOUCHED("an absurdly large height", wf(FONT + 0x04, 500.0f));
    UNTOUCHED("a measurement that is not a number", w32(FONT + 0x0C, 0x7FC00000u));
    UNTOUCHED("a measurement that is infinite", w32(FONT + 0x10, 0x7F800000u));
    UNTOUCHED("a measurement too small to double safely", w32(FONT + 0x14, 0x00000001u));
    #undef UNTOUCHED

    /* The game reads the same font's settings again (same place, original numbers): scaled again, once. */
    fake_font("fnt_d16x16b", 0x98);
    start_ui(2, 1);
    (void)font_event();
    wf(FONT + 0x04, 0.16f); wf(FONT + 0x08, 0.13f); wf(FONT + 0x0C, 2.56f); wf(FONT + 0x14, -0.01f);
    n = font_event();
    CHECK("a font whose settings were read again is scaled again, once", n.kind == RL_NOTE_FONT && rf(FONT + 0x04) == 0.32f);
    n = font_event();
    CHECK("and then left", n.kind == 0 && rf(FONT + 0x04) == 0.32f);

    /* More fonts than can be remembered: the ones that do not fit are left alone, never scaled blind. */
    {
        u32 k, scaled = 0;
        fake_font("fnt_d16x16b", 0x98);
        start_ui(2, 1);
        for (k = 0; k < 40; k++) {
            u32 f2 = FONT + 0x100 + k * 0x20;
            w32(TEXTURE + 0x38, f2);
            wf(f2 + 0x04, 0.16f); wf(f2 + 0x0C, 2.56f);
            n = font_event();
            scaled += n.kind == RL_NOTE_FONT;
            n = font_event();
            scaled += n.kind == RL_NOTE_FONT;
        }
        CHECK("only as many fonts as can be remembered are scaled, each once", scaled == 32);
    }

    fake_font("fnt_d16x16b", 0x98);
    start_ui(2, 0);
    n = font_event();
    CHECK("fonts are left alone when that part is switched off", n.kind == 0 && rf(FONT + 0x04) == 0.16f);
}

static void test_ring(void)
{
    struct rl_note n[RL_RING + 8];
    u32 i, dropped = 0;
    fake_panel(0);
    start_ui(2, 0);
    w32(PANEL + 0x0C, 1600); w32(PANEL + 0x10, 1200);
    memcpy(mem + 0x9000, "fade", 5);
    for (i = 0; i < RL_RING + 20; i++) {
        struct { struct rl_frame f; u32 stack[2]; } s;
        struct rl_frame f;
        memset(&s, 0, sizeof s);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000;
        rl_ui_layout_started(&s.f);     /* a note of its own, and the panel's ("left alone") */
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        rl_ui_panel_loaded(&f);
    }
    {
        /* The last two slots are kept for a HUD result and the scaler's stop (M8/N-RING). */
        struct { struct rl_frame f; u32 stack[2]; } s;
        struct rl_frame f;
        memset(&s, 0, sizeof s);
        memcpy(mem + 0x9000, "nosuchpanel", 12);
        s.f.ecx = PANEL;
        s.stack[1] = MEM_BASE + 0x9000;
        rl_ui_layout_started(&s.f);
        memset(&f, 0, sizeof f);
        f.ecx = PANEL;
        rl_ui_panel_loaded(&f);
    }
    i = rl_ui_take(n, RL_RING + 8, &dropped);
    CHECK("a full ring drops new panel notes and counts them, and keeps two slots", i == RL_RING - 1 && dropped >= 20);
    CHECK("... one of which the scaler's stop took", n[i - 1].kind == RL_NOTE_UI_STOPPED && n[i - 1].why == RL_WHY_UNLISTED && n[i - 2].kind != RL_NOTE_UI_STOPPED);
    CHECK("an empty ring gives nothing", rl_ui_take(n, 8, 0) == 0);
}

static void test_layout_names(void)
{
    struct { struct rl_frame f; u32 stack[2]; } s;
    struct rl_note n[2];
    fake_panel(0);
    start_ui(2, 0);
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
        start_ui(2, 0);     /* nobody owns the hooks; the ring is emptied */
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

/* ---- The text line-breaker fix: one stub. Its inner jumps are checked by working out where they land. */
static void test_uiwrap(void)
{
    u8 buf[128];
    struct rl_patch patches[RL_GROUP_MAX];
    const u32 page = 0x03100000;
    const struct rl_site *site = &rl_uiwrap.sites[0];
    const u8 *code = site->repl;
    u32 used = rl_build_group(&rl_uiwrap, 0, buf, sizeof buf, page, patches);
    u32 n;

    CHECK("uiwrap is one site at the line-breaker's back-step", rl_uiwrap.count == 1 && site->va == 0x0045A5E0 && site->orig_len == 16 && site->kind == RL_STUB);
    CHECK("uiwrap: stub and its jump back fit", used == (u32)site->repl_len + 5 && site->repl_len == 32);
    CHECK("uiwrap: the stub is the new code", memcmp(buf, code, site->repl_len) == 0);
    CHECK("uiwrap: then a jump back to just after the site (0x0045A5F0, where a line that progressed goes on)",
        buf[32] == 0xE9 && rel32_target(buf + 32, page + 32) == 0x0045A5F0);
    /* Finding H-N18: the original's first instruction loads EAX, which the code after the site
     * may use; the stub runs it first, unchanged, on both ways out. */
    CHECK("uiwrap: first the original's own mov eax,[esi+14], byte for byte", memcmp(code, site->orig, 3) == 0 && code[0] == 0x8B && code[1] == 0x46 && code[2] == 0x14);
    CHECK("uiwrap: steps back, compares with the LINE's start, keeps the original's store", code[3] == 0x4B
        && code[4] == 0x3B && code[5] == 0x5C && code[6] == 0x24 && code[7] == 0x18
        && code[8] == 0x89 && code[9] == 0x4C && code[10] == 0x24 && code[11] == 0x10);
    CHECK("uiwrap: 'progressed' jumps to the jump back", code[12] == 0x77 && 14 + code[13] == site->repl_len);
    CHECK("uiwrap: otherwise back to the line's start", code[14] == 0x8B && code[15] == 0x5C && code[16] == 0x24 && code[17] == 0x18);
    CHECK("uiwrap: the scan compares one byte with zero", code[18] == 0x80 && code[19] == 0x3B && code[20] == 0x00);
    CHECK("uiwrap: 'found the end' skips the step and the loop jump", code[21] == 0x74 && 23 + code[22] == 26 && code[26] == 0x68);
    CHECK("uiwrap: the loop goes back to the compare", code[23] == 0x43 && code[24] == 0xEB && 26 + (signed char)code[25] == 18);
    CHECK("uiwrap: leaves through the game's own end-of-line code at 0x0045A785",
        code[26] == 0x68 && code[27] == 0x85 && code[28] == 0xA7 && code[29] == 0x45 && code[30] == 0x00 && code[31] == 0xC3);
    CHECK("uiwrap: the site becomes a jump to the stub and eleven no-ops", patches[0].len == 16 && patches[0].bytes[0] == 0xE9 && rel32_target(patches[0].bytes, site->va) == page);
    for (n = 5; n < 16; n++) {
        CHECK("uiwrap: no-op", patches[0].bytes[n] == 0x90);
    }
    {
        static const u8 original[16] = { 0x8B, 0x46, 0x14, 0x4B, 0x3B, 0xD8, 0x89, 0x4C, 0x24, 0x10, 0x0F, 0x84, 0x44, 0x02, 0x00, 0x00 };
        CHECK("uiwrap: the bytes it expects are the documented ones", memcmp(site->orig, original, 16) == 0);
    }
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
        snprintf(got, sizeof got, "enabled=%d k1dc=%d memfix=%d width=%u height=%u ui=%u uifonts=%d uirows=%d savefix=%u hud=%d",
            c.enabled, c.k1dc, c.memfix, c.width, c.height, c.ui, c.uifonts, c.uirows, c.savefix, c.hud);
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
            /* A whole interface block as install writes it (loader 11): a factor needs its size and hud=1. */
            emit_text(pick(2) == 0 ? "width=2560\r\nheight=1440\r\nhud=1\r\nui=2\r\nuifonts=1\r\nuirows=1" : "width=3840\r\nheight=2160\r\nhud=1\r\nui=3\r\nuifonts=1\r\nuirows=1");
        }
        end = pick(8);
        emit_text(end < 4 ? "\r\n" : end < 6 ? "\n" : end == 6 ? "\r\r\n" : "");
    }
}

static void test_cfg_digest(const char *folder)
{
    struct rl_sha256 sha;
    u8 digest[32];
    char hexed[65], expect[80] = { 0 }, path[1024], line[256];
    u32 i, counts[10] = { 0 }, past = 0, marked = 0;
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
        rl_cfg_parse((const char *)gen_out, gen_len > RL_CFG_MAX ? RL_CFG_MAX : gen_len, &c);
        snprintf(line, sizeof line, "enabled=%d k1dc=%d memfix=%d width=%u height=%u ui=%u uifonts=%d uirows=%d savefix=%u hud=%d",
            c.enabled, c.k1dc, c.memfix, c.width, c.height, c.ui, c.uifonts, c.uirows, c.savefix, c.hud);
        if (i != 0) {
            rl_sha256_update(&sha, (const u8 *)"\n", 1);
        }
        rl_sha256_update(&sha, (const u8 *)line, (u32)strlen(line));
        if (mine != NULL) {
            fprintf(mine, "%s\n", line);
        }
        counts[0] += c.enabled != 0; counts[1] += c.k1dc != 0; counts[2] += c.memfix != 0; counts[3] += c.width != 0;
        counts[4] += c.ui != 0; counts[5] += c.uifonts != 0; counts[6] += c.uirows != 0; counts[7] += c.savefix == 1; counts[8] += c.savefix == 2; counts[9] += c.hud != 0;
    }
    if (mine != NULL) {
        fclose(mine);
    }
    rl_sha256_final(&sha, digest);
    hex(digest, 32, hexed);

    /* Enough files of every kind, or agreeing on them proves little. */
    CHECK("made-up files: some go past 4096 bytes, some start with a byte-order mark", past >= 500 && marked >= 500);
    CHECK("made-up files: each setting is on in some", counts[0] >= 1000 && counts[1] >= 1000 && counts[2] >= 1000 && counts[7] >= 500 && counts[8] >= 500 && counts[9] >= 1000);
    CHECK("made-up files: a size, a scale and its parts in some", counts[3] >= 200 && counts[4] >= 50 && counts[5] >= 20 && counts[6] >= 20);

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
     * is the crash of the owner's PC, and it must stay visible here. */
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
    c.scale = 1; c.width = W; c.height = H; c.hud = 1;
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
    c.scale = 1; c.width = W; c.height = H; c.hud = 1;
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

    /* The owner's screen: 2560x1440 (extra 1760 across, 840 down). */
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
    CHECK("... in words of its own", strcmp(rl_ui_why(RL_WHY_PART, 1), "stopped part-way: some controls could not be put back and stay moved") == 0);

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
    CHECK("why: the call case keeps its HUD wording", strcmp(rl_ui_why(RL_WHY_CALL, 1), "the set-rectangle function is not as documented; HUD pinning stopped") == 0);
    CHECK("why: the scaler's call wording is its own", strcmp(rl_ui_why(RL_WHY_CALL, 0), "the set-rectangle function is not as documented; scaler stopped") == 0);
    CHECK("why: memory", strcmp(rl_ui_why(RL_WHY_MEMORY, 1), "memory not readable or writable") == 0 && strcmp(rl_ui_why(RL_WHY_MEMORY, 0), "memory not readable or writable") == 0);
    CHECK("why: the other HUD reasons as before", strcmp(rl_ui_why(RL_WHY_SCREEN, 1), "the game is not at the configured size") == 0
        && strcmp(rl_ui_why(RL_WHY_COUNT, 1), "implausible number of controls") == 0 && strcmp(rl_ui_why(RL_WHY_CONTROL, 1), "a control is not as documented") == 0
        && strcmp(rl_ui_why(RL_WHY_HUD_RECT, 1), "the HUD panel is not at 0,0 or has an implausible size") == 0 && strcmp(rl_ui_why(RL_WHY_NOT_640, 0), "not 640x480") == 0);
    CHECK("why: put back after a change (M10)", strcmp(rl_ui_why(RL_WHY_CHANGED, 1), "a control changed while the panel was being moved; every control was put back") == 0
        && strcmp(rl_ui_why(RL_WHY_CHANGED, 0), rl_ui_why(RL_WHY_CHANGED, 1)) == 0 && strcmp(rl_ui_why(RL_WHY_PART, 0), rl_ui_why(RL_WHY_PART, 1)) == 0);
    CHECK("why: a misbehaving call with controls left moved names what stopped",
        strcmp(rl_ui_why(RL_WHY_CALL_PART, 1), "the set-rectangle function is not as documented; HUD pinning stopped, some controls stay moved") == 0
        && strcmp(rl_ui_why(RL_WHY_CALL_PART, 0), "the set-rectangle function is not as documented; scaler stopped, some controls stay moved") == 0);
    CHECK("why: a code nobody knows is a question mark, never past the table", strcmp(rl_ui_why(11, 1), "?") == 0 && strcmp(rl_ui_why(255, 1), "?") == 0
        && strcmp(rl_ui_why(7, 0), "?") == 0 && strcmp(rl_ui_why(18, 0), "?") == 0 && strcmp(rl_ui_why(255, 0), "?") == 0
        && strcmp(rl_ui_why(15, 1), "?") == 0 && strcmp(rl_ui_why(0, 1), "") == 0);
    CHECK("why: the scaler's reasons of loader 11", strcmp(rl_ui_why(RL_WHY_UNLISTED, 0), "its layout is not on the census list") == 0
        && strcmp(rl_ui_why(RL_WHY_RECT, 0), "its rectangle is not the census's") == 0
        && strcmp(rl_ui_why(RL_WHY_KIND, 0), "a HUD layout the HUD pinning did not take") == 0
        && strcmp(rl_ui_why(RL_WHY_LEAVE, 0), "the census leaves it alone") == 0 && strcmp(rl_ui_why(RL_WHY_HUD, 0), "the HUD could not be pinned") == 0);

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
         * dropped, and that is said; the last slot stays for the scaler's stop. */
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
        CHECK("... the ring holds the panel notes and one result, and the drops were counted", n == RL_RING - 1 && notes[RL_RING - 2].kind == RL_NOTE_HUD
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
        c.scale = 2; c.width = 1920; c.height = 1080; c.hud = 0;
        c.image_start = MEM_BASE; c.image_end = MEM_BASE + MEM_SIZE;
        c.code_start = MEM_BASE; c.code_end = MEM_BASE + 0x1000;
        rl_ui_start(&c);
        n = hud_load("mipc28x6", notes, RL_RING);
        CHECK("hud off: the HUD is not pinned", hud_result(notes, n) == 0 && at_xy(1, 700, 10));
    }
}

int main(int argc, char **argv)
{
    test_sha256();
    test_cfg();
    test_cfg_numbers();
    test_ini_size();
    test_stubs();
    test_page_protection();
    test_slot_write();
    test_wide();
    test_imports();
    test_imports_unreadable();
    test_game_headers();
    test_guard();
    test_guard_ui();
    test_guard_long_log();
    test_guard_pieces();
    test_guard_read();
    test_thunk();
    test_cfg_ui();
    test_call_sites();
    test_census();
    test_panels();
    test_observe();
    test_scaled_hud();
    test_fonts_set_back();
    test_fonts();
    test_ring();
    test_layout_names();
    test_ui_two_threads();
    test_hud();
    test_hud_shape();
    test_disjoint();
    test_uiwrap();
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
