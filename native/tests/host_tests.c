/* Unit tests for the loader's portable parts, compiled and run on the build machine by
 * eng/native.ps1. The Windows-only part (loader.c) is not included here. */
#include <stdio.h>
#include <string.h>
#include "../loader/rl.h"
#include "../loader/k1dc_pin.h"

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

    /* A size that is not on the list is never written into the game. */
    v.width = 1366; v.height = 768;
    CHECK("a size off the list builds nothing", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);
    v.width = 1920; v.height = 0;
    CHECK("half a size builds nothing", rl_build_group(&rl_wide, &v, 0, 0, 0, patches) == RL_BUILD_FAILED);
    CHECK("no values builds nothing", rl_build_group(&rl_wide, 0, 0, 0, 0, patches) == RL_BUILD_FAILED);
    CHECK("the list is exactly three sizes", rl_size_allowed(1920, 1080) && rl_size_allowed(1920, 1200) && rl_size_allowed(3840, 2160)
        && !rl_size_allowed(800, 600) && !rl_size_allowed(2560, 1440) && !rl_size_allowed(1080, 1920) && !rl_size_allowed(0, 0));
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

    /* Cut the image short at every length, and damage every byte: it must never read outside. */
    for (cut = 0; cut < size; cut += 3) {
        (void)rl_find_import(image, cut, "kernel32.dll", "GetStartupInfoA");
    }
    for (cut = 0; cut < 0x900; cut++) {
        u8 keep = image[cut];
        image[cut] = 0xFF;
        (void)rl_find_import(image, size, "kernel32.dll", "GetStartupInfoA");
        image[cut] = keep;
    }
}

static int guard(const char *log, u32 *strikes)
{
    return rl_guard(log, (u32)strlen(log), strikes);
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
    const struct rl_group *groups[2] = { &rl_memfix, &rl_wide };
    u32 g, h, i, j;
    for (g = 0; g < 2; g++) {
        for (i = 0; i < groups[g]->count; i++) {
            const struct rl_site *a = &groups[g]->sites[i];
            u32 first = a->va >> 12;
            u32 last = (a->va + a->orig_len - 1) >> 12;
            for (j = 0; j < 28; j++) {
                u32 other_first = k1dc_sites[j][0] >> 12;
                u32 other_last = (k1dc_sites[j][0] + k1dc_sites[j][1] - 1) >> 12;
                CHECK("no page shared with the graphics fix", last < other_first || first > other_last);
            }
            for (h = 0; h < 2; h++) {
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

int main(int argc, char **argv)
{
    test_sha256();
    test_cfg();
    test_cfg_numbers();
    test_stubs();
    test_wide();
    test_imports();
    test_guard();
    test_disjoint();
    if (argc > 1) {
        test_sha256_of_file(argv[1]);
    }
    printf(failures == 0 ? "native host tests: all passed\n" : "native host tests: %d FAILED\n", failures);
    return failures == 0 ? 0 : 1;
}
