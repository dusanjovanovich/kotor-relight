/* libFuzzer target: rl_find_import (native/loader/imports.c), which reads the game's import
 * table under the loader lock. Every image it is given lies in a heap block of exactly the size
 * it is told, so one byte read past the end stops the run. Two kinds of input:
 *   first byte even: the bytes are the image;
 *   first byte odd:  a small valid image (two DLLs, three imports) with the input applied to it
 *                    as (offset, value) pairs and cut to a length the input chooses, so the
 *                    fuzzer starts from tables that pass the first checks.
 * A slot it returns must lie inside the image.
 * The same image is then walked as the loader walks the game's own (rl_find_import_checked,
 * H-N16): spread over three pages, any of them unreadable and poisoned for the address checker.
 * Nothing on such a page may be read; what is found must be what the plain walk finds, or
 * nothing; and with every page readable, exactly what the plain walk finds.
 * And its first bytes are read as the game's headers (rl_game_headers, what check_game reads): a
 * code section it gives must lie inside the image. Built by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <sanitizer/asan_interface.h>
#include "../loader/rl.h"

#define BASE_SIZE 0x1000u

static void put32(u8 *image, u32 at, u32 value)
{
    image[at] = (u8)value;
    image[at + 1] = (u8)(value >> 8);
    image[at + 2] = (u8)(value >> 16);
    image[at + 3] = (u8)(value >> 24);
}

/* The same image as build_image in native/tests/host_tests.c. */
static void base_image(u8 *image)
{
    u32 pe = 0x80, opt = pe + 24, table = 0x400;
    memset(image, 0, BASE_SIZE);
    image[0] = 'M'; image[1] = 'Z';
    image[0x3C] = (u8)pe;
    memcpy(image + pe, "PE\0\0", 4);
    image[opt] = 0x0B; image[opt + 1] = 0x01;
    put32(image, opt + 0x68, table);
    put32(image, table + 0, 0x500); put32(image, table + 12, 0x600); put32(image, table + 16, 0x700);
    put32(image, table + 20, 0x520); put32(image, table + 32, 0x610); put32(image, table + 36, 0x720);
    memcpy(image + 0x600, "user32.dll", 11);
    memcpy(image + 0x610, "KERNEL32.dll", 13);
    put32(image, 0x500, 0x800);
    put32(image, 0x520, 0x820); put32(image, 0x524, 0x80000010u); put32(image, 0x528, 0x840);
    memcpy(image + 0x802, "GetVersion", 11);
    memcpy(image + 0x822, "GetCommandLineA", 16);
    memcpy(image + 0x842, "GetStartupInfoA", 16);
}

/* Three pages, any of them unreadable. */
#define PAGED 0x3000u
static _Alignas(4096) u8 paged[PAGED];
static u32 paged_bad, paged_size;

static int paged_readable(u32 at)
{
    if (at >= paged_size || (at & 0xFFFu) != 0) {
        __builtin_trap();   /* asked about a place outside the image, or not about a page */
    }
    return (paged_bad & (1u << (at >> 12))) == 0;
}

static void look_paged(const u8 *image, u32 size, u32 bad, u32 spread)
{
    static const char *const names[] = { "GetStartupInfoA", "GetCommandLineA", "GetVersion", "GetVersionExA", "GetProcAddress" };
    u32 i, plain[5];
    ASAN_UNPOISON_MEMORY_REGION(paged, PAGED);
    memset(paged, 0, PAGED);
    paged_size = size > PAGED ? PAGED : size;
    memcpy(paged, image, paged_size);
    if (spread != 0 && paged_size >= 0x1000) {
        /* The same tables one or two pages further on, and the headers pointing there: the walk
         * then crosses pages. (The offsets inside the tables stay as they are: most then lead
         * nowhere, some into another page.) */
        u32 shift = spread * 0x1000u, pe = (u32)paged[0x3C] | ((u32)paged[0x3D] << 8);
        memmove(paged + shift, paged + 0x400, 0x1000 - 0x400);
        if (pe < 0x300) {
            u32 at = pe + 24 + 0x68, table = (u32)paged[at] | ((u32)paged[at + 1] << 8);
            table += shift - 0x400;
            paged[at] = (u8)table; paged[at + 1] = (u8)(table >> 8);
        }
        paged_size = PAGED;
    }
    for (i = 0; i < 5; i++) {
        plain[i] = rl_find_import(paged, paged_size, "kernel32.dll", names[i]);
    }
    paged_bad = bad & 7;
    for (i = 0; i < 3; i++) {
        if (paged_bad & (1u << i)) {
            ASAN_POISON_MEMORY_REGION(paged + i * 0x1000, 0x1000);
        }
    }
    for (i = 0; i < 5; i++) {
        u32 slot = rl_find_import_checked(paged, paged_size, "kernel32.dll", names[i], paged_readable);
        if (slot != 0 && slot != plain[i]) {
            __builtin_trap();   /* found something the plain walk does not find */
        }
        if (paged_bad == 0 && slot != plain[i]) {
            __builtin_trap();   /* every page readable, and another answer */
        }
        if (slot != 0 && (paged_bad & 1) != 0) {
            __builtin_trap();   /* found without its headers */
        }
    }
    ASAN_UNPOISON_MEMORY_REGION(paged, PAGED);
}

/* The game's headers: the Steam build's first page (five sections, one of them ".bind", the code
 * at 0x1000), with the input applied to its first kilobyte as (offset, value) pairs and cut to a
 * length the input chooses. Whatever it then says, nothing outside it is read, and a code section
 * given back lies inside the image. */
static void look_headers(const u8 *bytes, u32 size)
{
    static u8 base[4096];
    const u32 pe = 0x108, section = pe + 24 + 0xE0;
    u32 len = 4096, rva = 0, code = 0, i;
    u8 *page;
    memset(base, 0, sizeof base);
    base[0] = 'M'; base[1] = 'Z';
    put32(base, 0x3C, pe);
    memcpy(base + pe, "PE\0\0", 4);
    base[pe + 6] = 5;
    base[pe + 20] = 0xE0;
    put32(base, pe + 24 + 56, 0x004C3000u);
    memcpy(base + section, ".text", 5);
    put32(base, section + 8, 0x00334000u);
    put32(base, section + 12, 0x1000);
    memcpy(base + section + 3 * 40, ".bind", 5);
    for (i = 0; i + 2 < size; i += 3) {
        base[((u32)bytes[i] | ((u32)bytes[i + 1] << 8)) % 0x400] = bytes[i + 2];
    }
    if (size >= 2 && (bytes[size - 1] & 1) != 0) {
        len = ((u32)bytes[size - 1] | ((u32)bytes[size - 2] << 8)) % 4097;
    }
    page = (u8 *)malloc(len == 0 ? 1 : len);    /* exactly len bytes */
    memcpy(page, base, len);
    if (rl_game_headers(page, len, 0x004C3000u, &rva, &code) == 0) {
        if (rva == 0 || rva >= 0x004C3000u || code == 0 || code > 0x004C3000u - rva) {
            __builtin_trap();   /* a code section outside the image */
        }
    } else if (rva != 0 || code != 0) {
        __builtin_trap();       /* refused, and something given all the same */
    }
    free(page);
}

static void look(const u8 *image, u32 size)
{
    static const char *const names[] = { "GetStartupInfoA", "GetCommandLineA", "GetVersion", "GetVersionExA", "GetProcAddress" };
    u32 i;
    (void)rl_image_size(image, size);   /* M5g: read from the graphics fix's headers in memory */
    for (i = 0; i < 5; i++) {
        u32 slot = rl_find_import(image, size, "kernel32.dll", names[i]);
        if (slot != 0 && (size < 4 || slot > size - 4)) {
            __builtin_trap();   /* a slot outside the image */
        }
    }
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    if (size == 0) {
        return 0;
    }
    if ((data[0] & 1) == 0) {
        look(data + 1, (u32)(size - 1));
        look_paged(data + 1, (u32)(size - 1), data[0] >> 1, 0);
        look_headers(data + 1, (u32)(size - 1));
    } else {
        static u8 image[BASE_SIZE];
        u32 cut = BASE_SIZE, i;
        u8 *copy;
        base_image(image);
        if (size >= 3) {
            cut = ((u32)data[1] | ((u32)data[2] << 8)) % (BASE_SIZE + 1);
        }
        for (i = 3; i + 2 < size; i += 3) {
            u32 at = ((u32)data[i] | ((u32)data[i + 1] << 8)) % BASE_SIZE;
            image[at] = data[i + 2];
        }
        copy = (u8 *)malloc(cut == 0 ? 1 : cut);
        memcpy(copy, image, cut);
        look(copy, cut);
        look_paged(copy, cut, data[0] >> 1, (data[0] >> 4) % 3);
        look_headers(copy, cut);
        free(copy);
    }
    return 0;
}
