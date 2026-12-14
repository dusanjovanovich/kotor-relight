/* Reads the import table of a program as Windows has mapped it into memory, to find where the
 * program keeps its pointer to one function of one DLL. Every offset is checked against the
 * image size: this runs inside the game on data we did not write. */
#include "rl.h"

static u32 get32(const u8 *p)
{
    return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24);
}

/* The image and, when not every page of it may be readable, the question to ask first (H-N16). */
struct view {
    const u8 *image;
    u32 size;
    rl_page_fn readable;    /* 0: all of it can be read */
    u32 known;              /* the page last found readable (its number), so each page is asked about once in a row */
};

/* May len bytes at this offset be read? Inside the image, and on pages that can be read. */
static int can_read(struct view *v, u32 at, u32 len)
{
    u32 page, last;
    if (len == 0 || at >= v->size || len > v->size - at) {
        return 0;
    }
    if (v->readable == 0) {
        return 1;
    }
    last = (at + len - 1) >> 12;
    for (page = at >> 12; page <= last; page++) {
        if (page != v->known) {
            if (!v->readable(page << 12)) {
                return 0;
            }
            v->known = page;
        }
    }
    return 1;
}

/* Compares a zero-ended name inside the image with a wanted name. DLL names ignore case. */
static int same_name(struct view *v, u32 at, const char *want, int ignore_case)
{
    u32 i = 0;
    for (;;) {
        char a, b = want[i];
        if (at + i < at || !can_read(v, at + i, 1)) {
            return 0;
        }
        a = (char)v->image[at + i];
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

u32 rl_find_import_checked(const u8 *image, u32 image_size, const char *dll, const char *name, rl_page_fn readable)
{
    struct view v;
    u32 pe, optional, table, d;
    v.image = image;
    v.size = image_size;
    v.readable = readable;
    v.known = 0xFFFFFFFFu;
    if (image == 0 || image_size < 0x200 || !can_read(&v, 0, 0x40) || image[0] != 'M' || image[1] != 'Z') {
        return 0;
    }
    pe = get32(image + 0x3C);
    /* The signature and the optional header as far as the import directory: 0x100 bytes from pe. */
    if (pe > image_size - 0x100 || !can_read(&v, pe, 0x100) || get32(image + pe) != 0x00004550) {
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
        if (record > image_size - 20 || !can_read(&v, record, 20)) {
            return 0;
        }
        names = get32(image + record);          /* the list of names (kept as built) */
        dll_name = get32(image + record + 12);
        slots = get32(image + record + 16);     /* the list of pointers (filled in by Windows) */
        if (dll_name == 0 && slots == 0) {
            return 0;
        }
        if (names == 0 || !same_name(&v, dll_name, dll, 1)) {
            continue;
        }
        for (i = 0; i < 4096; i++) {
            u32 entry;
            if (names + i * 4 > image_size - 4 || slots + i * 4 > image_size - 4 || !can_read(&v, names + i * 4, 4)) {
                return 0;
            }
            entry = get32(image + names + i * 4);
            if (entry == 0) {
                break;
            }
            if ((entry & 0x80000000u) != 0) {
                continue; /* imported by number, not by name */
            }
            if (entry < image_size - 2 && same_name(&v, entry + 2, name, 0)) {
                return slots + i * 4;
            }
        }
    }
    return 0;
}

u32 rl_find_import(const u8 *image, u32 image_size, const char *dll, const char *name)
{
    return rl_find_import_checked(image, image_size, dll, name, 0);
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

/* The Steam build's headers, as loaded (rl.h). Every offset is checked against len before it is
 * used: the file says where its own headers are (the PE offset, the size of the optional header),
 * and a file that says something odd must be refused, not followed (M6/FR INT-001). */
const char *rl_game_headers(const u8 *page, u32 len, u32 size_of_image, u32 *code_rva, u32 *code_size)
{
    u32 pe, sections, section, rva, size, i;
    int bind = 0;
    if (page == 0 || code_rva == 0 || code_size == 0 || len < 0x40 || page[0] != 'M' || page[1] != 'Z') {
        return "no MZ header";
    }
    pe = get32(page + 0x3C);
    /* The signature, the file header (20 bytes) and the optional header up to SizeOfImage (+56). */
    if (pe > 0x800 || len < pe + 24 + 60) {
        return "odd PE offset";
    }
    if (get32(page + pe) != 0x00004550) {
        return "no PE header";
    }
    sections = (u32)page[pe + 6] | ((u32)page[pe + 7] << 8);
    if (sections != 5) {
        return "not five sections";
    }
    if (get32(page + pe + 24 + 56) != size_of_image) {
        return "unexpected image size";
    }
    /* The section table follows the optional header, whose size the file gives: five records of
     * 40 bytes, all of which must lie in what was given. */
    section = pe + 24 + ((u32)page[pe + 20] | ((u32)page[pe + 21] << 8));
    if (section > len || len - section < 5 * 40) {
        return "odd optional header size";
    }
    for (i = 0; i < 5; i++) {
        const u8 *name = page + section + i * 40;
        if (name[0] == '.' && name[1] == 'b' && name[2] == 'i' && name[3] == 'n' && name[4] == 'd' && name[5] == 0) {
            bind = 1;
        }
    }
    if (!bind) {
        return "no .bind section";
    }
    /* The first section is the game's code: it must lie inside the image, end included. */
    rva = get32(page + section + 12);
    size = get32(page + section + 8);
    if (rva == 0 || rva >= size_of_image || size == 0 || size > size_of_image - rva) {
        return "odd code section";
    }
    *code_rva = rva;
    *code_size = size;
    return 0;
}
