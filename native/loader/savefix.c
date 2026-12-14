/* The save-buffer fix. Read docs/adr/0016 first: this is the one place where code of ours
 * gives memory back to the game, and a mistake here would damage a save while it is written.
 * So: off unless asked for; "observe" before "on"; and in "on" every doubt means "leave it".
 *
 * The site (patches.c, group "savefix") is inside the function that writes one resource into a
 * save file. When the game gets there it has finished with the buffer in ESI and, as far as the
 * published analysis goes, never frees it. */
#include "savefix.h"

#define SEEN 64
#define SNAPSHOT 16
#define STACK_GUARD 0x00100000u     /* nothing within a megabyte of the stack is a heap buffer */

static struct rl_save_config settings;
static volatile int ready;
static struct rl_save_counts counts;

/* observe: the last pointers, and what their first bytes were. */
static struct {
    u32 pointer;
    u8 bytes[SNAPSHOT];
    u8 used;
    u8 counted;     /* already counted as "changed" */
} seen[SEEN];
static u32 seen_next;
static u32 last_hit_at;
#define NEW_SAVE_MS 2000

void rl_save_start(const struct rl_save_config *config)
{
    u32 i, j;
    settings = *config;
    counts.hits = counts.saves = counts.distinct = counts.repeats = counts.changed = 0;
    last_hit_at = 0;
    counts.freed = counts.refused = counts.disarmed = 0;
    for (i = 0; i < SEEN; i++) {
        seen[i].pointer = 0;
        seen[i].used = 0;
        seen[i].counted = 0;
        for (j = 0; j < SNAPSHOT; j++) {
            seen[i].bytes[j] = 0;
        }
    }
    seen_next = 0;
    ready = config->mode == RL_SAVE_ON || config->mode == RL_SAVE_OBSERVE;
}

void rl_save_stop(void)
{
    ready = 0;
}

void rl_save_counts_now(struct rl_save_counts *out)
{
    *out = counts;  /* plain numbers that only grow: a torn read costs nothing */
}

/* Could this be a buffer from the game's heap at all? */
static int plausible(u32 pointer, u32 stack)
{
    u32 distance = pointer > stack ? pointer - stack : stack - pointer;
    return pointer >= 0x10000
        && (pointer & 7) == 0
        && !(pointer >= settings.image_start && pointer < settings.image_end)
        && distance >= STACK_GUARD
        && rl_save_readable(pointer, SNAPSHOT);
}

static void observe(u32 pointer)
{
    u32 i, j;
    int again = 0;
    /* First look at what was remembered: is each earlier buffer still as it was? */
    for (i = 0; i < SEEN; i++) {
        if (!seen[i].used) {
            continue;
        }
        if (seen[i].pointer == pointer) {
            again = 1;
        }
        if (!seen[i].counted) {
            int same = rl_save_readable(seen[i].pointer, SNAPSHOT);
            if (same) {
                const u8 *now = rl_save_at(seen[i].pointer);
                for (j = 0; j < SNAPSHOT; j++) {
                    if (now[j] != seen[i].bytes[j]) {
                        same = 0;
                        break;
                    }
                }
            }
            if (!same) {
                seen[i].counted = 1;
                counts.changed++;
            }
        }
    }
    if (again) {
        counts.repeats++;
    } else {
        counts.distinct++;
    }
    /* Remember this one (over the oldest). */
    {
        const u8 *now = rl_save_at(pointer);
        seen[seen_next].pointer = pointer;
        seen[seen_next].used = 1;
        seen[seen_next].counted = 0;
        for (j = 0; j < SNAPSHOT; j++) {
            seen[seen_next].bytes[j] = now[j];
        }
        seen_next = (seen_next + 1) % SEEN;
    }
}

void __cdecl rl_save_buffer_written(struct rl_frame *frame)
{
    u32 pointer;
    if (!ready) {
        return;
    }
    {
        u32 now = rl_save_now();
        if (counts.hits == 0 || now - last_hit_at > NEW_SAVE_MS) {
            counts.saves++;
        }
        last_hit_at = now;
    }
    counts.hits++;
    pointer = frame->esi;
    /* frame->esp_unused is the stack pointer as the processor saved it: inside the game's stack. */
    if (!plausible(pointer, frame->esp_unused)) {
        counts.refused++;
        return;
    }
    if (settings.mode == RL_SAVE_OBSERVE) {
        observe(pointer);
        return;
    }
    if (counts.disarmed) {
        return;
    }
    {
        /* This runs in the middle of the game's code: its thread's "last error" is left as it
         * was, whatever the function does to it (the rule was in save.c; here the unit tests
         * hold it: H-T26). */
        u32 error = rl_save_error();
        int left = rl_save_free(settings.free_function, pointer);
        rl_save_set_error(error);
        if (left != 4) {
            /* Whatever that function is, it is not the one-argument free() this fix was written
             * for. It has been called once; it is not called again. */
            counts.disarmed = 1;
            return;
        }
    }
    counts.freed++;
}

/* ------------------------------------------------------------------ is it the game's free()? */

/* Counts the "call" instructions (E8 and a 32-bit distance) in the code that go to target. The
 * code is the game's own section, read while the game runs: each page is asked about before it is
 * read, and an instruction counts only when all five of its bytes are on readable pages (H-C36). */
u32 rl_save_callers(const u8 *code, u32 va, u32 len, u32 target, rl_page_fn readable)
{
    u32 i = 0, count = 0, good = 0;     /* the bytes from i up to good are on pages known to be readable */
    if (code == 0 || len < 5 || va + len < va) {
        return 0;
    }
    while (i + 5 <= len) {
        if (good < i + 5) {
            /* The page that holds the first byte not asked about yet, and where it ends. */
            u32 page_end = ((va + good) | 0xFFFu) - va + 1;
            if (page_end <= good) {
                break;                  /* the top of the address space */
            }
            if (readable != 0 && !readable(va + good)) {
                i = page_end;           /* nothing on this page, and nothing that reaches into it */
            }
            good = page_end;
            continue;
        }
        if (code[i] == 0xE8
            && va + i + 5 + ((u32)code[i + 1] | ((u32)code[i + 2] << 8) | ((u32)code[i + 3] << 16) | ((u32)code[i + 4] << 24)) == target) {
            count++;
        }
        i++;
    }
    return count;
}

int rl_save_looks_like_free(u32 function, u32 scan_start, u32 scan_end, u32 callers)
{
    return function >= scan_start && function < scan_end && callers >= RL_SAVE_MIN_CALLERS;
}
