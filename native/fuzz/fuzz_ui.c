/* libFuzzer target: the interface hooks (native/loader/ui.c), which run on the game's own thread
 * in the middle of the game's functions: rl_ui_layout_started, rl_ui_panel_loaded (the HUD pinning,
 * the scaler and observe, in any mix) and rl_ui_font_loaded. They work over a pretend game memory of 16 KB:
 *   - an address outside it that is used at all stops the run (rl_ui_at);
 *   - part of it is "unreadable": the hooks are told so when they ask (rl_ui_readable) and the
 *     address checker is told too, so a read or write that was not asked about first stops the run;
 *   - the game's set-rectangle function (rl_ui_set_extent here) changes other memory, moves the
 *     unreadable window (a free) and calls a hook again, as the real game may.
 * What must hold whatever the input says:
 *   - no access outside the memory or inside the window, no undefined arithmetic;
 *   - a control is never given a negative width or height, nor a number out of all proportion;
 *   - every note has a kind and a reason the log has words for, and a name that ends in a zero
 *     byte within its seventeen characters and is printable;
 *   - a HUD the loader has a result note for is never reported as "no HUD layout seen";
 *   - each part speaks only when it is on, and once the scaler has stopped nothing more is scaled.
 * The input: 12 bytes that set the world up (which screen, which layout, how many controls, what
 * is damaged), then a stream the events and the game's function draw from. Built by eng/fuzz.ps1; its own stand-ins, nothing shared with the unit tests. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <sanitizer/asan_interface.h>
#include "../loader/ui.h"

#define BASE 0x00700000u
#define SIZE 0x4000u
#define PANEL (BASE + 0x1000)
#define MANAGER (BASE + 0x1100)
#define LIST (BASE + 0x1200)
#define NAME (BASE + 0x1800)
#define LONG_NAME (BASE + 0x1840)   /* a layout name longer than a note holds */
#define TEXTURE (BASE + 0x1900)
#define FONT (BASE + 0x1A00)
#define VTABLE (BASE + 0x800)
#define CONTROL(i) (BASE + 0x2000 + (u32)(i) * 0x40)

static u8 *mem;
static u32 un_from, un_to, uw_from, uw_to;     /* the unreadable window, and one that can be read but not written */
static const uint8_t *feed;
static size_t feed_left;
static int misbehave_at;
static u32 misbehaved_function;    /* the function that misbehaved in this input, or 0 */
static int has_misbehaved;
static u32 calls, thread_now, depth;

static u8 next(void)
{
    if (feed_left == 0) {
        return 0;
    }
    feed_left--;
    return *feed++;
}

static u32 next16(void)
{
    u32 low = next();
    return low | ((u32)next() << 8);
}

static u32 next32(void)
{
    u32 low = next16();
    return low | (next16() << 16);
}

/* Moves the unreadable window. The address checker works in steps of 8 bytes, so the window is
 * widened to them, and the hooks are told about the widened one. */
static void window(u32 from, u32 len)
{
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
    un_from = (BASE + from) & ~7u;
    un_to = (un_from + len + 7u) & ~7u;
    if (un_to > BASE + SIZE) {
        un_to = BASE + SIZE;
    }
    if (un_to > un_from) {
        ASAN_POISON_MEMORY_REGION(mem + (un_from - BASE), un_to - un_from);
    }
}

static int in_window(u32 address, u32 len)
{
    return address < un_to && address + len > un_from;
}

u8 *rl_ui_at(u32 address)
{
    if (address < BASE || address >= BASE + SIZE) {
        abort();        /* an address the hook never asked about */
    }
    return mem + (address - BASE);
}

int rl_ui_readable(u32 address, u32 len)
{
    if (address < BASE || address + len > BASE + SIZE || address + len < address) {
        return 0;
    }
    return !in_window(address, len);
}

int rl_ui_writable(u32 address, u32 len)
{
    return rl_ui_readable(address, len) && !(address < uw_to && address + len > uw_from);
}

u32 rl_ui_thread(void)
{
    return thread_now;
}

/* The game changes a byte somewhere (never inside the window: that memory is gone). */
static void poke(void)
{
    u32 at = next16() % SIZE;
    u8 value = next();
    if (!in_window(BASE + at, 1)) {
        mem[at] = value;
    }
}

int rl_ui_set_extent(u32 function, u32 control, const int rect[4])
{
    int i;
    if (has_misbehaved && function == misbehaved_function) {
        __builtin_trap();       /* a function that misbehaved was called again (native review of M10) */
    }
    if (!rl_ui_readable(control, 0x14)) {
        abort();        /* the hook called the game for a control it had not looked at */
    }
    for (i = 0; i < 4; i++) {
        if (rect[i] < -32768 || rect[i] > 32768) {
            __builtin_trap();   /* out of all proportion: something overflowed or was not checked (8192 x 3, and a screen) */
        }
    }
    if (rect[2] < 0 || rect[3] < 0) {
        __builtin_trap();       /* a control with a negative size */
    }
    if ((int)calls++ == misbehave_at) {
        has_misbehaved = 1;
        misbehaved_function = function;
        return 12;
    }
    memcpy(mem + (control + 4 - BASE), rect, 16);
    for (i = 0; i < 3; i++) {
        poke();                 /* the game's function changes other things */
    }
    if (next() & 1) {
        u32 from = next16() % SIZE;
        window(from, next());   /* ... or frees something */
    }
    if ((next() & 1) && depth < 4) {
        struct { struct rl_frame f; u32 stack[2]; } e;
        memset(&e, 0, sizeof e);
        e.f.ecx = PANEL;
        e.stack[1] = NAME;
        depth++;
        rl_ui_panel_loaded(&e.f);       /* ... or loads a panel from inside */
        rl_ui_layout_started(&e.f);
        depth--;
    }
    return 0;
}

static void w32(u32 a, u32 v)
{
    memcpy(mem + (a - BASE), &v, 4);
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    static const u32 sizes[7][2] = { { 1600, 900 }, { 1680, 1050 }, { 1920, 1080 }, { 1920, 1200 }, { 2560, 1440 }, { 2560, 1600 }, { 3840, 2160 } };
    /* The HUD's layout: the game's four, and two larger than any screen (dx or dy below zero). */
    static const u32 layouts[6][2] = { { 800, 600 }, { 1024, 768 }, { 1280, 960 }, { 1600, 1200 }, { 4096, 4096 }, { 2000, 3000 } };
    /* Panels for the scaler and observe: four of the census at its rectangle, and one it does not have. */
    static const struct { const char *name; u32 rect[4]; } panels[5] = { { "inventory", { 0, 0, 640, 480 } }, { "confirm", { 174, 210, 290, 87 } },
        { "mainmenu8x6", { 0, 0, 800, 600 } }, { "fade", { 0, 0, 1600, 1200 } }, { "nosuchpanel", { 0, 0, 640, 480 } } };
    u32 which, stopped = 0;
    static struct rl_note notes[64];
    struct rl_ui_config c;
    struct { struct rl_frame f; u32 stack[2]; } e;
    u32 i, n, controls, dropped = 0, events, sz, results = 0, changes = 0, fbits, lw, lh;
    float one = 0.16f;

    if (size < 12) {
        return 0;
    }
    if (mem == 0) {
        mem = (u8 *)malloc(SIZE);
    }
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
    memset(mem, 0, SIZE);
    un_from = un_to = uw_from = uw_to = 0;
    calls = 0;
    depth = 0;
    thread_now = 7;
    sz = data[1] % 7;
    memset(&c, 0, sizeof c);
    c.hud = (data[0] & 1) != 0;
    c.scale = (data[0] & 2) ? ((data[0] & 4) ? 3 : 2) : 1;
    c.observe = (data[0] & 8) != 0;
    c.fonts = c.scale > 1 && (data[0] & 16) != 0;  /* as the loader sets it: fonts only with the scaler */
    which = (u32)(data[0] >> 5) % 5;
    c.width = sizes[sz][0];
    c.height = sizes[sz][1];
    c.image_start = BASE;
    c.image_end = BASE + 0x1000;
    c.code_start = BASE;
    c.code_end = BASE + 0x400;
    controls = data[2] % 100;
    misbehave_at = (data[3] & 0x80) ? (int)(data[3] & 0x7F) : -1;
    has_misbehaved = 0;
    misbehaved_function = 0;

    /* A HUD (or a panel of the census) as the notes describe it ... */
    lw = c.hud ? layouts[(data[4] >> 5) % 6][0] : panels[which].rect[2];
    lh = c.hud ? layouts[(data[4] >> 5) % 6][1] : panels[which].rect[3];
    w32(PANEL + 0x04, c.hud ? 0 : panels[which].rect[0]);
    w32(PANEL + 0x08, c.hud ? 0 : panels[which].rect[1]);
    w32(PANEL + 0x0C, lw);
    w32(PANEL + 0x10, lh);
    w32(PANEL + 0x18, MANAGER);
    w32(PANEL + 0x20, LIST);
    w32(PANEL + 0x24, controls);
    mem[0x1000 + 0x44] = 2;
    mem[0x1100 + 0x6C] = (u8)c.width; mem[0x1100 + 0x6D] = (u8)(c.width >> 8);
    mem[0x1100 + 0x6E] = (u8)c.height; mem[0x1100 + 0x6F] = (u8)(c.height >> 8);
    w32(VTABLE + 4, BASE + 0x100);
    for (i = 0; i < controls; i++) {
        w32(LIST + i * 4, CONTROL(i));
        w32(CONTROL(i), VTABLE);
        if (c.hud && (i % 9) == 0) {
            /* some reach across the layout and lie on its middle line, a few pixels high: stretched */
            w32(CONTROL(i) + 4, lw / 16);
            w32(CONTROL(i) + 8, lh / 2 - 8 - (i % 5));
            w32(CONTROL(i) + 0x0C, lw * 7 / 8);
            w32(CONTROL(i) + 0x10, 20 + (i % 7));
        } else {
            w32(CONTROL(i) + 4, (i * 37) % (lw * 3 / 4));
            w32(CONTROL(i) + 8, (i * 53) % (lh * 3 / 4));
            w32(CONTROL(i) + 0x0C, 30);
            w32(CONTROL(i) + 0x10, 20);
        }
        w32(CONTROL(i) + 0x34, PANEL);
    }
    strcpy((char *)mem + 0x1800, c.hud ? "mipc28x6" : panels[which].name);
    strcpy((char *)mem + 0x1840, c.hud ? "mipcabcdefghijklmnopqrstuvwxyz0123456789" : "abcdefghijklmnopqrstuvwxyz0123456789");
    w32(TEXTURE + 0x38, FONT);
    memcpy(mem + 0x1900 + 0x98, "fnt_d16x16b", 12);
    memcpy(&fbits, &one, 4);
    for (i = 1; i <= 5; i++) {
        w32(FONT + i * 4, fbits);
    }

    /* ... and then not quite: bytes changed, a window that cannot be read, one that cannot be written. */
    feed = data + 12;
    feed_left = size - 12;
    n = data[4] % 24;
    for (i = 0; i < n; i++) {
        poke();
    }
    if (data[5] & 1) {
        window(((u32)data[6] | ((u32)data[7] << 8)) % SIZE, data[8]);
    }
    if (data[5] & 2) {
        uw_from = BASE + (((u32)data[9] | ((u32)data[10] << 8)) % SIZE);
        uw_to = uw_from + data[11];
    }

    rl_ui_start(&c);
    while (rl_ui_take(notes, 64, 0) != 0) {
        /* notes an earlier input left in the ring are not this one's: every input starts the same */
    }
    if (rl_ui_hud_touched() != 0 || rl_ui_hud_report(0, 0) != RL_HUD_SAY_UNSEEN) {
        __builtin_trap();       /* a fresh start has seen nothing */
    }
    events = 1 + (data[5] >> 4);
    for (i = 0; i < events; i++) {
        u8 what = next();
        memset(&e, 0, sizeof e);
        thread_now = (what & 0x40) ? 9 : 7;
        e.f.ecx = (what & 0x20) ? next32() : PANEL;
        e.f.edi = (what & 0x10) ? e.f.ecx : TEXTURE;
        e.stack[1] = (what & 0x08) ? next32() : (what & 0x04) ? LONG_NAME : NAME;
        switch (what & 3) {
        case 0: rl_ui_layout_started(&e.f); rl_ui_panel_loaded(&e.f); break;
        case 1: rl_ui_layout_started(&e.f); break;
        case 2: rl_ui_panel_loaded(&e.f); break;
        default: rl_ui_font_loaded(&e.f); break;
        }
        if (what & 0x80) {
            continue;           /* the loader's thread does not get round to the ring this time */
        }
        while ((n = rl_ui_take(notes, 64, &dropped)) != 0) {
            u32 k, j;
            if (n > 64) {
                __builtin_trap();
            }
            for (k = 0; k < n; k++) {
                const struct rl_note *note = &notes[k];
                for (j = 0; j < 17 && note->name[j] != 0; j++) {
                    if (note->name[j] < 0x21 || note->name[j] > 0x7E) {
                        __builtin_trap();   /* would reach the log as it is */
                    }
                }
                if (j == 17) {
                    __builtin_trap();       /* a name without its zero byte */
                }
                if (note->kind == 0 || note->kind > RL_NOTE_UI_STOPPED || note->why > RL_WHY_MISSED) {
                    __builtin_trap();
                }
                if (rl_ui_why(note->why, note->kind == RL_NOTE_HUD_LEFT)[0] == '?') {
                    __builtin_trap();       /* a reason the log has no words for */
                }
                if ((note->kind == RL_NOTE_HUD || note->kind == RL_NOTE_HUD_LEFT || note->kind == RL_NOTE_HUD_CONTROL || note->kind == RL_NOTE_HUD_STRETCH) && !c.hud) {
                    __builtin_trap();       /* a HUD note with the HUD pinning off */
                }
                if ((note->kind == RL_NOTE_SCALED || note->kind == RL_NOTE_FONT || note->kind == RL_NOTE_UI_STOPPED || note->kind == RL_NOTE_LEFT) && c.scale == 1) {
                    __builtin_trap();       /* the scaler spoke while it is off */
                }
                if ((note->kind == RL_NOTE_SCALED || note->kind == RL_NOTE_FONT) && stopped) {
                    __builtin_trap();       /* something was scaled after the scaler stopped */
                }
                if (note->kind == RL_NOTE_UI_STOPPED && stopped++ != 0) {
                    __builtin_trap();       /* it stops once a run */
                }
                if ((note->kind == RL_NOTE_SEEN || note->kind == RL_NOTE_SEEN_CONTROL) && !c.observe) {
                    __builtin_trap();       /* observe spoke while it is off */
                }
                if (note->kind == RL_NOTE_HUD) {
                    if (note->rect[0] <= 0 || note->rect[1] <= 0 || (u32)note->rect[2] != c.width || (u32)note->rect[3] != c.height
                        || (u32)note->count + note->kept + note->more > 1024) {
                        __builtin_trap();
                    }
                }
                if (note->kind == RL_NOTE_HUD_STRETCH && ((int)note->count < 0 || (int)note->kept < 0)) {
                    __builtin_trap();
                }
                results += note->kind == RL_NOTE_HUD || note->kind == RL_NOTE_HUD_LEFT;
                changes += note->kind == RL_NOTE_HUD || note->kind == RL_NOTE_HUD_CONTROL || note->kind == RL_NOTE_HUD_STRETCH;
            }
        }
        /* What the loader would say at "healthy" now (M6/L6). */
        if (changes != 0 && rl_ui_hud_touched() != 1) {
            __builtin_trap();   /* the HUD was changed and the crash guard would not be told */
        }
        if ((results != 0 || rl_ui_hud_touched() != 0) && rl_ui_hud_report(0, 0) == RL_HUD_SAY_UNSEEN) {
            __builtin_trap();   /* a HUD that loaded, called "not seen" */
        }
        if (results != 0 && (rl_ui_hud_report(1, results) != RL_HUD_SAY_NOTHING || rl_ui_hud_report(0, results) != RL_HUD_SAY_LOST)) {
            __builtin_trap();
        }
    }
    rl_ui_stop();
    ASAN_UNPOISON_MEMORY_REGION(mem, SIZE);
    return 0;
}
