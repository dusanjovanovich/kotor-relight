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
    struct rl_patch patches[RL_SITE_COUNT];
    const u32 page = 0x02340000; /* any address: the result must be right wherever the page is */
    u32 used = rl_build_stubs(buf, sizeof buf, page, patches);
    u32 offset = 0;
    int i;

    CHECK("stubs fit and total 105 bytes", used == 105);
    for (i = 0; i < RL_SITE_COUNT; i++) {
        const struct rl_site *site = &rl_sites[i];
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
    used = rl_build_stubs(buf, sizeof buf, 0x00010000, patches);
    CHECK("wrap-around jump is right", rel32_target(patches[1].bytes, rl_sites[1].va) == 0x00010000 + 18);
    CHECK("too small a buffer is refused", rl_build_stubs(buf, 100, page, patches) == 0);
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
    int i, j;
    for (i = 0; i < RL_SITE_COUNT; i++) {
        u32 first = rl_sites[i].va >> 12;
        u32 last = (rl_sites[i].va + rl_sites[i].orig_len - 1) >> 12;
        for (j = 0; j < 28; j++) {
            u32 other_first = k1dc_sites[j][0] >> 12;
            u32 other_last = (k1dc_sites[j][0] + k1dc_sites[j][1] - 1) >> 12;
            CHECK("no page shared with the graphics fix", last < other_first || first > other_last);
        }
        for (j = 0; j < RL_SITE_COUNT; j++) {
            if (i != j) {
                CHECK("our sites do not overlap each other",
                    rl_sites[i].va + rl_sites[i].orig_len <= rl_sites[j].va || rl_sites[j].va + rl_sites[j].orig_len <= rl_sites[i].va);
            }
        }
    }
}

int main(int argc, char **argv)
{
    test_sha256();
    test_cfg();
    test_stubs();
    test_disjoint();
    if (argc > 1) {
        test_sha256_of_file(argv[1]);
    }
    printf(failures == 0 ? "native host tests: all passed\n" : "native host tests: %d FAILED\n", failures);
    return failures == 0 ? 0 : 1;
}
