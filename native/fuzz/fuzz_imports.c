/* libFuzzer target: rl_find_import (native/loader/imports.c), which reads the game's import
 * table under the loader lock. Every image it is given lies in a heap block of exactly the size
 * it is told, so one byte read past the end stops the run. Two kinds of input:
 *   first byte even: the bytes are the image;
 *   first byte odd:  a small valid image (two DLLs, three imports) with the input applied to it
 *                    as (offset, value) pairs and cut to a length the input chooses, so the
 *                    fuzzer starts from tables that pass the first checks.
 * A slot it returns must lie inside the image. Built by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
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
        free(copy);
    }
    return 0;
}
