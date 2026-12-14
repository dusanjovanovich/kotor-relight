/* libFuzzer target: the save fix (native/loader/savefix.c). Two kinds of input, by the first byte:
 *
 *   even: the handler the game's thread runs when it has written one resource of a save
 *         (rl_save_buffer_written), in observe or in on mode, over a pretend heap of 8 KB with an
 *         unreadable window that moves between the hits (the game frees and reuses memory):
 *           - an address outside the heap that is used at all stops the run (rl_save_at), and so
 *             does a read inside the window (the address checker is told where it is);
 *           - observe never frees; on frees only what looks like a heap buffer (aligned, readable,
 *             outside the game's image, far from the stack), and a function that does not behave
 *             like free() is called once and never again;
 *           - the game's last error is the same after every hit as before it;
 *           - the counts add up.
 *   odd:  the count of callers behind "is this the game's free()" (rl_save_callers) over three
 *         pages of code, any of them unreadable (and poisoned): it must read none of those and
 *         give the count a plain reference gives for the readable part.
 * Built by eng/fuzz.ps1; its own stand-ins, nothing shared with the unit tests. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <sanitizer/asan_interface.h>
#include "../loader/savefix.h"

#define BASE 0x20000000u
#define SIZE 0x2000u
#define IMAGE_START 0x00400000u
#define IMAGE_END 0x008C3000u
#define FREE_FUNCTION 0x006FB7B2u

static u8 *mem;
static u32 un_from, un_to, now_ms, frees, last_error, stack_now;
static int leaves;

static void window(u32 from, u32 len)
{
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
    un_from = (BASE + from) & ~7u;      /* the address checker works in steps of 8 bytes */
    un_to = (un_from + len + 7u) & ~7u;
    if (un_to > BASE + SIZE) {
        un_to = BASE + SIZE;
    }
    if (un_to > un_from) {
        ASAN_POISON_MEMORY_REGION(mem + (un_from - BASE), un_to - un_from);
    }
}

u8 *rl_save_at(u32 address)
{
    if (address < BASE || address >= BASE + SIZE) {
        abort();        /* an address the handler never asked about */
    }
    return mem + (address - BASE);
}

int rl_save_readable(u32 address, u32 len)
{
    if (address < BASE || address + len > BASE + SIZE || address + len < address) {
        return 0;
    }
    return !(address < un_to && address + len > un_from);
}

int rl_save_free(u32 function, u32 pointer)
{
    u32 distance = pointer > stack_now ? pointer - stack_now : stack_now - pointer;
    if (function != FREE_FUNCTION || (pointer & 7) != 0 || !rl_save_readable(pointer, 16)
        || (pointer >= IMAGE_START && pointer < IMAGE_END) || distance < 0x00100000u) {
        __builtin_trap();   /* freed something that does not look like a heap buffer */
    }
    frees++;
    last_error = 0xBAD;     /* the game's free() may change the thread's last error */
    return leaves;
}

u32 rl_save_now(void) { return now_ms; }
u32 rl_save_error(void) { return last_error; }
void rl_save_set_error(u32 error) { last_error = error; }

static void hits(const uint8_t *data, size_t size)
{
    struct rl_save_config c;
    struct rl_save_counts n;
    size_t i;
    u32 made = 0;

    if (size < 4) {
        return;
    }
    if (mem == 0) {
        mem = (u8 *)malloc(SIZE);
    }
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
    memset(mem, 0, SIZE);
    un_from = un_to = 0;
    frees = 0;
    now_ms = 0;
    c.mode = (data[0] & 2) ? RL_SAVE_ON : RL_SAVE_OBSERVE;
    c.image_start = IMAGE_START;
    c.image_end = IMAGE_END;
    c.free_function = FREE_FUNCTION;
    leaves = (data[0] & 4) ? 4 : (int)data[1];
    rl_save_start(&c);
    for (i = 2; i + 6 <= size; i += 6) {
        struct rl_frame f;
        struct rl_save_counts before, after;
        u32 frees_before = frees;
        memset(&f, 0, sizeof f);
        f.esi = (data[i] & 1) ? BASE + ((((u32)data[i + 1] | ((u32)data[i + 2] << 8)) % SIZE) & ((data[i] & 2) ? ~0u : ~7u))
                              : ((u32)data[i + 1] | ((u32)data[i + 2] << 8) | ((u32)data[i + 3] << 16) | ((u32)data[i + 4] << 24));
        f.esp_unused = (data[i] & 4) ? f.esi + data[i + 5] * 4096u : 0x0019F000u;
        if (data[i] & 8) {
            window(((u32)data[i + 3] | ((u32)data[i + 4] << 8)) % SIZE, data[i + 5]);
        }
        if (data[i] & 16) {
            u32 at = ((u32)data[i + 3] | ((u32)data[i + 4] << 8)) % SIZE;
            if (!(BASE + at < un_to && BASE + at + 1 > un_from)) {
                mem[at] ^= data[i + 5];     /* the game writes into a buffer it reuses */
            }
        }
        now_ms += (u32)data[i + 5] * 40;
        stack_now = f.esp_unused;
        last_error = 0x1000 + (u32)i;
        rl_save_counts_now(&before);
        rl_save_buffer_written(&f);
        rl_save_counts_now(&after);
        made++;
        if (last_error != 0x1000 + (u32)i) {
            __builtin_trap();   /* the game's last error was changed under it */
        }
        if (after.hits != before.hits + 1 || after.saves < before.saves || after.saves > before.saves + 1
            || after.freed != before.freed + ((frees != frees_before && leaves == 4) ? 1u : 0u) || frees - frees_before > 1) {
            __builtin_trap();
        }
        if (after.refused != before.refused && frees != frees_before) {
            __builtin_trap();   /* refused and freed all the same */
        }
    }
    rl_save_counts_now(&n);
    if (n.hits != made || n.saves > n.hits || n.refused > n.hits) {
        __builtin_trap();
    }
    if (c.mode == RL_SAVE_OBSERVE && (frees != 0 || n.freed != 0 || n.disarmed != 0 || n.distinct + n.repeats + n.refused != n.hits || n.changed > n.distinct + n.repeats)) {
        __builtin_trap();       /* observe frees nothing, and every hit is one of three things */
    }
    if (c.mode == RL_SAVE_ON && (n.distinct != 0 || n.repeats != 0 || n.changed != 0 || n.freed + n.refused > n.hits
        || (leaves != 4 && (frees > 1 || n.freed != 0 || n.disarmed != (frees != 0 ? 1u : 0u))) || (leaves == 4 && (n.freed != frees || n.disarmed != 0)))) {
        __builtin_trap();       /* a function that is not free() is called once only; a real one once per buffer */
    }
    rl_save_stop();
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
}

/* ---- the caller count */
#define PAGES 3u
static _Alignas(4096) u8 code[PAGES * 4096];
static u32 code_va, code_bad;

static int code_readable(u32 at)
{
    at -= code_va;
    if (at >= sizeof code) {
        __builtin_trap();   /* asked about a page outside the code it was given */
    }
    return (code_bad & (1u << (at >> 12))) == 0;
}

static void callers(const uint8_t *data, size_t size)
{
    static const u32 bases[4] = { 0x00401000u, 0x00001000u, 0xFFFFC000u, 0x7FFFF000u };
    u32 target, len, i, want = 0, got;
    if (size < 8) {
        return;
    }
    ASAN_UNPOISON_MEMORY_REGION(code, sizeof code);
    code_bad = (data[0] >> 1) & 7;
    code_va = bases[(data[0] >> 4) & 3];
    target = (data[1] & 1) ? code_va + ((u32)data[2] | ((u32)data[3] << 8)) : 0x006FB7B2u;
    len = ((u32)data[4] | ((u32)data[5] << 8)) % (sizeof code + 1);
    /* The code: the input repeated, with a call to the target wherever the input says 0xE8 and
     * its neighbour is odd (so that some calls hit), also across the pages' ends. */
    for (i = 0; i < sizeof code; i++) {
        code[i] = data[6 + i % (size - 6)];
    }
    for (i = 0; i + 5 <= sizeof code; i++) {
        if (code[i] == 0xE8 && (code[i + 1] & 1) != 0) {
            u32 distance = target - (code_va + i + 5);
            code[i + 1] = (u8)distance; code[i + 2] = (u8)(distance >> 8); code[i + 3] = (u8)(distance >> 16); code[i + 4] = (u8)(distance >> 24);
            i += 4;
        }
    }
    /* The reference: every place whose five bytes all lie on readable pages. */
    for (i = 0; i + 5 <= len; i++) {
        if ((code_bad & (1u << (i >> 12))) == 0 && (code_bad & (1u << ((i + 4) >> 12))) == 0 && code[i] == 0xE8
            && code_va + i + 5 + ((u32)code[i + 1] | ((u32)code[i + 2] << 8) | ((u32)code[i + 3] << 16) | ((u32)code[i + 4] << 24)) == target) {
            want++;
        }
    }
    for (i = 0; i < PAGES; i++) {
        if (code_bad & (1u << i)) {
            ASAN_POISON_MEMORY_REGION(code + i * 4096, 4096);
        }
    }
    got = rl_save_callers(code, code_va, len, target, code_readable);
    if (got != want) {
        __builtin_trap();       /* another count than the plain one */
    }
    if (rl_save_looks_like_free(target, code_va, code_va + len, got) != (target >= code_va && target < code_va + len && got >= 50)) {
        __builtin_trap();
    }
    ASAN_UNPOISON_MEMORY_REGION(code, sizeof code);
    if (code_bad == 0 && rl_save_callers(code, code_va, len, target, 0) != want) {
        __builtin_trap();       /* with no question asked, the same */
    }
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    if (size == 0) {
        return 0;
    }
    if ((data[0] & 1) == 0) {
        hits(data, size);
    } else {
        callers(data, size);
    }
    return 0;
}
