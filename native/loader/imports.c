/* Reads the import table of a program as Windows has mapped it into memory, to find where the
 * program keeps its pointer to one function of one DLL. Every offset is checked against the
 * image size: this runs inside the game on data we did not write. */
#include "rl.h"

static u32 get32(const u8 *p)
{
    return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24);
}

/* Compares a zero-ended name inside the image with a wanted name. DLL names ignore case. */
static int same_name(const u8 *image, u32 size, u32 at, const char *want, int ignore_case)
{
    u32 i = 0;
    for (;;) {
        char a, b = want[i];
        if (at + i >= size) {
            return 0;
        }
        a = (char)image[at + i];
        if (ignore_case) {
            if (a >= 'A' && a <= 'Z') {
                a = (char)(a + 32);
            }
            if (b >= 'A' && b <= 'Z') {
                b = (char)(b + 32);
            }
        }
        if (a != b) {
            return 0;
        }
        if (b == 0) {
            return 1;
        }
        i++;
    }
}

u32 rl_find_import(const u8 *image, u32 image_size, const char *dll, const char *name)
{
    u32 pe, optional, table, d;
    if (image_size < 0x200 || image[0] != 'M' || image[1] != 'Z') {
        return 0;
    }
    pe = get32(image + 0x3C);
    if (pe > image_size - 0x100 || get32(image + pe) != 0x00004550) {
        return 0;
    }
    optional = pe + 24;
    if (image[optional] != 0x0B || image[optional + 1] != 0x01) {
        return 0; /* not a 32-bit image */
    }
    table = get32(image + optional + 0x68); /* data directory 1: imports */
    if (table == 0) {
        return 0;
    }
    /* One 20-byte record per DLL, ended by an empty one. */
    for (d = 0; d < 256; d++) {
        u32 record = table + d * 20;
        u32 names, slots, dll_name, i;
        if (record > image_size - 20) {
            return 0;
        }
        names = get32(image + record);          /* the list of names (kept as built) */
        dll_name = get32(image + record + 12);
        slots = get32(image + record + 16);     /* the list of pointers (filled in by Windows) */
        if (dll_name == 0 && slots == 0) {
            return 0;
        }
        if (names == 0 || !same_name(image, image_size, dll_name, dll, 1)) {
            continue;
        }
        for (i = 0; i < 4096; i++) {
            u32 entry;
            if (names + i * 4 > image_size - 4 || slots + i * 4 > image_size - 4) {
                return 0;
            }
            entry = get32(image + names + i * 4);
            if (entry == 0) {
                break;
            }
            if ((entry & 0x80000000u) != 0) {
                continue; /* imported by number, not by name */
            }
            if (entry < image_size - 2 && same_name(image, image_size, entry + 2, name, 0)) {
                return slots + i * 4;
            }
        }
    }
    return 0;
}

u32 rl_image_size(const u8 *image, u32 len)
{
    u32 pe;
    if (image == 0 || len < 0x40 || image[0] != 'M' || image[1] != 'Z') {
        return 0;
    }
    pe = get32(image + 0x3C);
    /* The signature, the file header (20 bytes) and the optional header up to SizeOfImage (+56). */
    if (pe > len || len - pe < 24 + 60 || get32(image + pe) != 0x00004550) {
        return 0;
    }
    if (image[pe + 24] != 0x0B || image[pe + 25] != 0x01) {
        return 0;   /* not a 32-bit image */
    }
    return get32(image + pe + 24 + 56);
}
