/* The interface: what happens inside the three call sites.
 *
 * Three parts. The HUD pinning (pin_hud, M5h, docs/adr/0018) is active since 1.0.0-rc.9. The
 * interface scaler (scale_panel and the font hook; docs/adr/0019, loader 11) enlarges every panel
 * of the census (ui_census.h, from the game's own files) by one whole number, and the HUD with it
 * before it is pinned. The rc.8 scaler enlarged the text everywhere but only the 640x480 screens,
 * so labels that no longer fitted vanished: this one stops for the run at the first panel it does
 * not know, and sets the fonts back, so that text is never larger than its box. Observe
 * (observe_panel) writes each panel to the log and changes nothing.
 *
 * Where a panel goes: the game draws its menus and popups in a 640x480 frame that it centres
 * itself (the six numbers of the "ui" group become 640s and 480s), so every panel and every
 * control is multiplied by s from the frame's corner. That holds whether a control's rectangle is
 * kept relative to its panel or to the frame: both are multiplied alike. The HUD is drawn from the
 * screen's corner; it is multiplied by s and then pinned (hud_place). Observe shows which is which.
 *
 * These functions run on the game's own thread, in the middle of the game's own functions.
 * The rules they keep:
 *   - read first, check everything, and only then change anything;
 *   - when something is not as documented, do nothing and leave a note;
 *   - no files, no memory allocation, no waiting, no floating point;
 *   - the same panel or font is never scaled twice.
 *
 * Structure offsets (32-bit Windows, game version 1.03), from KMRP's notes:
 *   panel    +0x04 rectangle (left, top, width, height: four 32-bit integers)
 *            +0x18 the interface manager   +0x20 control list   +0x24 number of controls
 *            +0x44 flags (bit 2: a layout has just been loaded)
 *   control  +0x00 table of its functions (slot 1 = set rectangle)
 *            +0x04 rectangle               +0x34 the panel it belongs to
 *   manager  +0x6C / +0x6E the screen size the interface is laid out for (two 16-bit numbers)
 *   texture  +0x38 font measurements, or 0  +0x98 (or +0x78) its name, 16 characters
 *   font     +0x04 fontheight  +0x08 baselineheight  +0x0C texturewidth  +0x10 spacingR  +0x14 spacingB
 *            (32-bit floating-point numbers) */
#include "ui.h"
#include "ui_census.h"

static struct rl_ui_config cfg;
static volatile u32 ready;      /* set last by rl_ui_start; every hook checks it first */
static volatile u32 busy;       /* a hook is at work: a call that arrives from inside it is ignored */
static volatile u32 owner;      /* the first thread to call a hook; others are ignored */
static volatile u32 scaling;    /* the scaler is at work; cleared for the run when it stops (stop_scaling) */
static volatile u32 missed;     /* a panel load the hooks had to ignore while scaling (finding: native review M10) */

static volatile u32 hud_panel;  /* the panel that started loading a HUD layout, until it has loaded */
static char hud_name[17];
static u32 hud_told;            /* HUD control notes written this run: at most 64 in all (the log's budget) */
static u32 hud_stretch_told;    /* ... and at most 8 stretch notes */
static volatile u32 hud_touched; /* the HUD pinning has started to change the game's HUD (rl_ui_hud_touched) */
static volatile u32 hud_seen;   /* HUD loads that ended in a result, pinned or left (rl_ui_hud_report) */
static volatile u32 hud_lost;   /* ... whose result note found the ring full */

static struct rl_note ring[RL_RING];
static volatile u32 ring_written, ring_taken, ring_dropped;

#define MAX_CONTROLS 1024
#define MAX_FONTS 32
static u32 font_seen[MAX_FONTS][2];     /* a font's address and its scaled height: scaled already */
static u32 font_was[MAX_FONTS][5];      /* its five measurements as the game set them ... */
static u32 font_now[MAX_FONTS][5];      /* ... and as the scaler left them (restore_fonts) */
static u32 font_count;

/* Layouts that started loading and whose panel has not finished: the panel and the layout's name.
 * The name is taken when the panel has loaded, so a panel is looked at once per layout. */
#define MAX_PENDING 8
static u32 pending_panel[MAX_PENDING];
static char pending_name[MAX_PENDING][17];
static u32 pending_next;

/* Panels the scaler has looked at under a name this run, newest last: the game may call the
 * panel-loaded function for one of them again without a new layout (that call is ignored). */
#define MAX_HANDLED 16
static u32 handled[MAX_HANDLED];
static u32 handled_next;

/* Observe: the layouts written to the log so far, each at most twice a run. */
#define MAX_SEEN 96
static char seen_name[MAX_SEEN][17];
static u8 seen_times[MAX_SEEN];
static u32 seen_count;

static int lower(int c);

static u32 get32(u32 address)
{
    const u8 *p = rl_ui_at(address);
    return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24);
}

static void set32(u32 address, u32 value)
{
    u8 *p = rl_ui_at(address);
    p[0] = (u8)value; p[1] = (u8)(value >> 8); p[2] = (u8)(value >> 16); p[3] = (u8)(value >> 24);
}

static int note_more(u8 kind, u8 why, u32 object, const int *rect, u32 count, u32 kept, u32 more, const char *name);

static void note(u8 kind, u8 why, u32 object, const int *rect, u32 count, const char *name)
{
    (void)note_more(kind, why, object, rect, count, 0, 0, name);
}

static u16 small(u32 value)
{
    return (u16)(value > 0xFFFF ? 0xFFFF : value);
}

/* Every field is filled before the note is published (ring_written++), so the loader's thread
 * never copies a half-written note (M5h review). The processor keeps the order of the stores;
 * RL_BARRIER keeps the compiler from moving them past the count (finding H-N5). Returns 0 when
 * the ring was full and the note was dropped. */
static int note_more(u8 kind, u8 why, u32 object, const int *rect, u32 count, u32 kept, u32 more, const char *name)
{
    struct rl_note *n;
    u32 i;
    /* The last two slots are kept for what the tool reads to say what happened (M8/N-RING): one
     * for a HUD's result, the last for the scaler's stop. Panel and layout notes leave both free. */
    u32 room = kind == RL_NOTE_UI_STOPPED ? RL_RING : kind == RL_NOTE_HUD || kind == RL_NOTE_HUD_LEFT ? RL_RING - 1 : RL_RING - 2;
    if (ring_written - ring_taken >= room) {
        ring_dropped++;
        return 0;
    }
    n = &ring[ring_written % RL_RING];
    n->kind = kind;
    n->why = why;
    n->count = small(count);
    n->kept = small(kept);
    n->more = small(more);
    n->object = object;
    for (i = 0; i < 4; i++) {
        n->rect[i] = rect == 0 ? 0 : rect[i];
    }
    for (i = 0; i < 16 && name != 0 && name[i] != 0; i++) {
        n->name[i] = name[i];
    }
    n->name[i] = 0;
    RL_BARRIER();
    ring_written++;     /* last: the reader only looks at notes below this count */
    return 1;
}

u32 rl_ui_take(struct rl_note *out, u32 max, u32 *dropped)
{
    u32 n = 0;
    while (n < max && ring_taken != ring_written) {
        out[n++] = ring[ring_taken % RL_RING];
        RL_BARRIER();   /* the copy is complete before the slot is given back to the writer */
        ring_taken++;
    }
    if (dropped != 0) {
        *dropped = ring_dropped;
    }
    return n;
}

void rl_ui_start(const struct rl_ui_config *config)
{
    u32 i;
    cfg = *config;
    font_count = 0;
    owner = 0;
    busy = 0;
    hud_panel = 0;
    hud_told = 0;
    hud_stretch_told = 0;
    hud_touched = 0;
    hud_seen = 0;
    hud_lost = 0;
    for (i = 0; i < MAX_PENDING; i++) {
        pending_panel[i] = 0;
    }
    pending_next = 0;
    for (i = 0; i < MAX_HANDLED; i++) {
        handled[i] = 0;
    }
    handled_next = 0;
    seen_count = 0;
    missed = 0;
    scaling = cfg.scale == 2 || cfg.scale == 3;
    ready = scaling || cfg.hud || cfg.observe;
}

u32 rl_ui_hud_touched(void)
{
    return hud_touched;
}

void rl_ui_stop(void)
{
    ready = 0;
}

/* One hook at a time, one thread only. Returns 0 when this call must be ignored. */
static int enter(void)
{
    u32 me;
    if (!ready || busy) {
        return 0;
    }
    me = rl_ui_thread();
    /* The first thread to call a hook becomes the owner, in one step: of two first callers that
     * arrive together exactly one gets in (H-N17 c; a check followed by a set let both in). */
    if (owner != me && !RL_SWAP(&owner, 0u, me)) {
        return 0;
    }
    busy = 1;           /* only the owner thread comes this far */
    return 1;
}

static int in_image(u32 address)
{
    return address >= cfg.image_start && address < cfg.image_end;
}

static int in_code(u32 address)
{
    return address >= cfg.code_start && address < cfg.code_end;
}

/* The game's own function ran for earlier controls since this control was first looked at, and it
 * may have changed anything: is the control's set-rectangle function still the one that was
 * checked and saved then? If not, the control is left alone (formal C review, M6; H-N17). */
static int same_function(u32 control, u32 saved)
{
    u32 table = get32(control);
    return in_image(table) && !in_code(table) && rl_ui_readable(table, 8) && get32(table + 4) == saved;
}

/* ------------------------------------------------------------------ moving a whole panel */

/* What pass 1 found for each control of the panel about to be moved: the control, its
 * set-rectangle function, its rectangle as read then, and where it goes. Shared by the HUD
 * pinning and the scaler; only the owner thread, one hook at a time, comes here. */
static u32 move_control[MAX_CONTROLS], move_function[MAX_CONTROLS];
static int move_was[MAX_CONTROLS][4], move_to[MAX_CONTROLS][4];

/* A control's numbers must be small enough that multiplying them by 3 and moving them cannot
 * overflow. A popup's controls may stand a little left of or above their panel (negative). */
static int plausible(int l, int t, int w, int h)
{
    return l >= -8192 && l <= 8192 && t >= -8192 && t <= 8192 && w >= 0 && w <= 8192 && h >= 0 && h <= 8192;
}

static int same_rect(const int a[4], const int b[4])
{
    return a[0] == b[0] && a[1] == b[1] && a[2] == b[2] && a[3] == b[3];
}

/* Is control i still as expected: readable, owned by the panel, the function saved in pass 1
 * still in its table, and standing at rect? */
static int as_expected(u32 panel, u32 i, const int rect[4])
{
    u32 control = move_control[i], k;
    int now[4];
    if (!rl_ui_readable(control, 0x38) || get32(control + 0x34) != panel || !same_function(control, move_function[i])) {
        return 0;
    }
    for (k = 0; k < 4; k++) {
        now[k] = (int)get32(control + 0x04 + k * 4);
    }
    return same_rect(now, rect);
}

/* Puts controls [0, upto) back where pass 1 found them, newest first. Only a control that still
 * stands where it was moved to is put back, and only through a function that has behaved: never
 * through `bad` (the one that just misbehaved, or 0). When a put-back call misbehaves, no further
 * call is made at all: the hooks stop for the run, and *misbehaved is set (native review, M10).
 * Returns how many moved controls could not be put back. */
static u32 put_back(u32 panel, u32 upto, u32 bad, int *misbehaved)
{
    u32 left = 0;
    while (upto-- > 0) {
        if (same_rect(move_was[upto], move_to[upto])) {
            continue;       /* never moved */
        }
        if (*misbehaved || move_function[upto] == bad || !as_expected(panel, upto, move_to[upto])) {
            left++;
            continue;
        }
        if (rl_ui_set_extent(move_function[upto], move_control[upto], move_was[upto]) != 0) {
            ready = 0;      /* as in move_all: never call into what we do not understand again */
            *misbehaved = 1;
            left++;
        }
    }
    return left;
}

/* The panel's rectangle (left, top, width, height) set to `to`. */
static void set_panel(u32 panel, const int to[4])
{
    u32 k;
    for (k = 0; k < 4; k++) {
        set32(panel + 0x04 + k * 4, (u32)to[k]);
    }
}

/* Moves the found controls to move_to, each through its own function, then gives the panel the
 * rectangle `to`: all of it or none of it (ADR 0019; M10). Each control must still be as pass 1
 * found it when its turn comes: the game's own code ran for the controls before it. When one is
 * not, when a function misbehaves, or when the panel can no longer be written at the end, the
 * controls already moved are put back (put_back). Returns 0 when the panel was moved whole,
 * otherwise the why code:
 *   RL_WHY_CHANGED   a control changed on the way; every moved control was put back
 *   RL_WHY_MEMORY    the panel could no longer be written at the end; every control was put back
 *   RL_WHY_CALL      a function misbehaved: the hooks stop for this run. The controls before it
 *                    were put back; the one it misbehaved on is as that function left it
 *   RL_WHY_CALL_PART a function misbehaved (moving, or putting back) and some controls stay moved
 *   RL_WHY_PART      it stopped for another reason and some controls could not be put back
 * *stop is the index of the control it stopped at (found when the end could not be written).
 * When controls may stay moved (a misbehaving call, or one that could not be put back) the panel
 * still gets the rectangle `to` if it can, so that none of them is left outside it (C review E-1). */
#if defined(_MSC_VER) && !defined(__clang__)
/* C4701 "why may be used uninitialised": every path to `return why` passes a break that sets it.
 * Initialising it would change the locked loader's bytes (clang keeps the store), so only
 * Microsoft's compiler, which is not the one that ships, is told (PR #4's CI, 2026-12-16). */
#pragma warning(push)
#pragma warning(disable : 4701)
#endif
static u8 move_all(u32 panel, u32 found, const int to[4], u32 *stop)
{
    u32 i, left;
    int misbehaved = 0;
    u8 why;
    for (i = 0; i < found; i++) {
        if (same_rect(move_was[i], move_to[i])) {
            continue;
        }
        if (!as_expected(panel, i, move_was[i])) {
            left = put_back(panel, i, 0, &misbehaved);
            why = misbehaved ? RL_WHY_CALL_PART : left != 0 ? RL_WHY_PART : RL_WHY_CHANGED;
            break;
        }
        if (rl_ui_set_extent(move_function[i], move_control[i], move_to[i]) != 0) {
            /* The function is not what the notes say: stop for good, and never call it again. */
            ready = 0;
            left = put_back(panel, i, move_function[i], &misbehaved);
            why = left == 0 ? RL_WHY_CALL : RL_WHY_CALL_PART;
            break;
        }
    }
    *stop = i;
    if (i == found) {
        /* Looked at again: the game's function ran for each control since the panel was last
         * looked at (C review F-1). */
        if (rl_ui_writable(panel + 0x04, 16)) {
            set_panel(panel, to);
            return 0;
        }
        left = put_back(panel, found, 0, &misbehaved);
        return misbehaved ? RL_WHY_CALL_PART : left != 0 ? RL_WHY_PART : RL_WHY_MEMORY;
    }
    if (why != RL_WHY_CHANGED && rl_ui_writable(panel + 0x04, 16)) {
        set_panel(panel, to);
    }
    return why;
}
#if defined(_MSC_VER) && !defined(__clang__)
#pragma warning(pop)
#endif

/* ------------------------------------------------------------------ names, the census, fonts */

/* A layout started loading for this panel under this name (at most 16 characters). */
static void remember_layout(u32 panel, const char *name)
{
    u32 i, slot = MAX_PENDING;
    for (i = 0; i < MAX_PENDING && slot == MAX_PENDING; i++) {
        if (pending_panel[i] == panel) {
            slot = i;
        }
    }
    for (i = 0; i < MAX_PENDING && slot == MAX_PENDING; i++) {
        if (pending_panel[i] == 0) {
            slot = i;
        }
    }
    if (slot == MAX_PENDING) {
        slot = pending_next++ % MAX_PENDING;   /* eight layouts at once: one of them gives way */
    }
    for (i = 0; i < 16 && name[i] != 0; i++) {
        pending_name[slot][i] = name[i];
    }
    pending_name[slot][i] = 0;
    pending_panel[slot] = panel;
}

/* The name this panel's layout started under, taken: a second call for the panel finds none.
 * Returns 0 when there is none. */
static int take_layout(u32 panel, char name[17])
{
    u32 i, k;
    for (i = 0; panel != 0 && i < MAX_PENDING; i++) {
        if (pending_panel[i] == panel) {
            for (k = 0; k < 17; k++) {
                name[k] = pending_name[i][k];
            }
            pending_panel[i] = 0;
            return 1;
        }
    }
    return 0;
}

/* The census's rule for a layout name (any case), or 0. Both names end within 17 characters:
 * ours is a 17-byte buffer ended by a zero, the census's are at most 16 (eng/gui-census.py). */
static const struct rl_ui_rule *find_rule(const char *name)
{
    u32 i, k;
    for (i = 0; name != 0 && i < RL_UI_CENSUS_COUNT; i++) {
        const char *want = rl_ui_census[i].name;
        for (k = 0; k < 16 && want[k] != 0 && lower(name[k]) == want[k]; k++) {
        }
        if (want[k] == 0 && name[k] == 0) {
            return &rl_ui_census[i];
        }
    }
    return 0;
}

static int same_as_rule(const int rect[4], const struct rl_ui_rule *rule)
{
    return rect[0] == rule->left && rect[1] == rule->top && rect[2] == rule->width && rect[3] == rule->height;
}

/* A 32-bit floating-point number times three, without the floating-point unit (the game may be in
 * the middle of a calculation of its own): the 24-bit mantissa with its hidden one is multiplied,
 * then shifted back by one or two places, rounded to the nearest (to even on a tie) as the
 * processor would. The caller has checked that the exponent is between 100 and 140, so the result
 * is an ordinary number. */
static u32 times3(u32 bits)
{
    u32 exponent = (bits >> 23) & 0xFF;
    u32 product = ((bits & 0x7FFFFF) | 0x800000) * 3;  /* 3 * 2^23 .. 3 * 2^24: fits */
    u32 shift = product >= 0x2000000 ? 2 : 1;           /* 3m below 4: one place; else two */
    u32 rest = product & ((1u << shift) - 1), half = 1u << (shift - 1);
    product >>= shift;
    if (rest > half || (rest == half && (product & 1) != 0)) {
        product++;
    }
    exponent += shift;
    if (product == 0x1000000) {     /* rounding carried into a new place */
        product >>= 1;
        exponent++;
    }
    return (bits & 0x80000000u) | (exponent << 23) | (product & 0x7FFFFF);
}

/* Every font the scaler enlarged that still has the measurements it gave it gets the game's own
 * back. Returns how many. */
static u32 restore_fonts(void)
{
    u32 i, k, back = 0;
    for (i = 0; i < font_count; i++) {
        u32 font = font_seen[i][0];
        int same = rl_ui_readable(font, 0x18) && rl_ui_writable(font + 4, 0x14);
        for (k = 0; same && k < 5; k++) {
            same = get32(font + 4 + k * 4) == font_now[i][k];
        }
        if (same) {
            for (k = 0; k < 5; k++) {
                set32(font + 4 + k * 4, font_was[i][k]);
            }
            back++;
        }
    }
    font_count = 0;
    return back;
}

/* The scaler stops for the rest of the run: no further panel or font is enlarged, and the fonts
 * get their own size back, so that no text is larger than the box it is drawn in (the rc.8
 * blank labels). Panels already enlarged stay so, with text of the original size. The HUD
 * pinning and observe go on. */
static void stop_scaling(u8 why, u32 panel, const int *rect, u32 count, const char *name)
{
    if (!scaling) {
        return;
    }
    scaling = 0;
    (void)note_more(RL_NOTE_UI_STOPPED, why, panel, rect, count, restore_fonts(), 0, name);
}

/* Observe: may this layout be written to the log again? Each name at most twice a run. */
static int still_to_tell(const char *name)
{
    u32 i, k;
    for (i = 0; i < seen_count; i++) {
        for (k = 0; k < 16 && seen_name[i][k] != 0 && seen_name[i][k] == name[k]; k++) {
        }
        if (seen_name[i][k] == name[k]) {
            return seen_times[i] < 2 ? (int)++seen_times[i] : 0;
        }
    }
    if (seen_count == MAX_SEEN) {
        return 0;
    }
    for (k = 0; k < 16 && name[k] != 0; k++) {
        seen_name[seen_count][k] = name[k];
    }
    seen_name[seen_count][k] = 0;
    seen_times[seen_count++] = 1;
    return 1;
}

/* Observe: what the game has made of a panel, as it is, for the log: its rectangle, flags and
 * number of controls, the census's word on it, its first readable control's rectangle and the
 * interface manager's screen size. Reads only; changes nothing. */
static void observe_panel(u32 panel, const char *name)
{
    static const char none[1] = { 0 };
    const struct rl_ui_rule *rule = find_rule(name);
    u32 manager, list, count, i, k, first = 0, w = 0, h = 0, word = 0;
    int rect[4], at[4] = { 0, 0, 0, 0 };
    if (!still_to_tell(name != 0 ? name : none)) {
        return;
    }
    for (i = 0; i < 4; i++) {
        rect[i] = (int)get32(panel + 0x04 + i * 4);
    }
    count = get32(panel + 0x24);
    if (rule != 0) {
        word = rule->kind + (same_as_rule(rect, rule) ? 0u : 16u);
    }
    (void)note_more(RL_NOTE_SEEN, 0, panel, rect, count, rl_ui_at(panel + 0x44)[0], word, name);
    manager = get32(panel + 0x18);
    if (rl_ui_readable(manager, 0x70)) {
        w = (u32)rl_ui_at(manager + 0x6C)[0] | ((u32)rl_ui_at(manager + 0x6C)[1] << 8);
        h = (u32)rl_ui_at(manager + 0x6E)[0] | ((u32)rl_ui_at(manager + 0x6E)[1] << 8);
    }
    list = get32(panel + 0x20);
    if (count != 0 && count <= MAX_CONTROLS && rl_ui_readable(list, count * 4)) {
        for (i = 0; i < count && first == 0; i++) {
            u32 control = get32(list + i * 4);
            if (control != 0 && rl_ui_readable(control, 0x14)) {
                first = control;
                for (k = 0; k < 4; k++) {
                    at[k] = (int)get32(control + 0x04 + k * 4);
                }
            }
        }
    }
    (void)note_more(RL_NOTE_SEEN_CONTROL, 0, first, at, w, h, 0, name);
}

/* ------------------------------------------------------------------ the HUD (M5h) */


/* What became of one HUD load: one note, RL_NOTE_HUD or RL_NOTE_HUD_LEFT. Counted here, and
 * counted again when the ring had no room for it, so that the loader never takes a HUD whose
 * note was dropped for a HUD that never loaded (rl_ui_hud_report; M6/L6). Only the owner thread
 * comes here. */
static void hud_result(u8 kind, u8 why, u32 panel, const int *rect, u32 count, u32 kept, u32 more)
{
    hud_seen++;
    if (!note_more(kind, why, panel, rect, count, kept, more, hud_name)) {
        hud_lost++;
    }
}

static void hud_left(u32 panel, u8 why, const int *rect, u32 count)
{
    hud_result(RL_NOTE_HUD_LEFT, why, panel, rect, count, 0, 0);
}

int rl_ui_hud_report(u32 lines, u32 taken)
{
    u32 seen = hud_seen, lost = hud_lost;
    if (seen == 0) {
        return RL_HUD_SAY_UNSEEN;
    }
    if (lines != 0) {
        return RL_HUD_SAY_NOTHING;      /* the log has a line about the HUD */
    }
    /* No line yet. Lost for good when a note was dropped at the ring or taken without room in
     * the log; otherwise the note is still in the ring and the next flush writes it. */
    return lost != 0 || taken != 0 ? RL_HUD_SAY_LOST : RL_HUD_SAY_NOTHING;
}

/* The words for a why code (ui.h). One table, so that the HUD's reasons and the scaler's cannot
 * drift apart. The two "set-rectangle" reasons name what stopped: the HUD pinning or the scaler
 * (both, in fact: the hooks stop for the run). RL_WHY_HUD_RECT is the HUD's alone. */
const char *rl_ui_why(u8 code, int hud)
{
    static const char *const why[] = { "", "not 640x480", "the game is not at the configured size", "implausible number of controls",
        "a control is not as documented", "memory not readable or writable", "", "the HUD panel is not at 0,0 or has an implausible size",
        "stopped part-way: some controls could not be put back and stay moved",
        "a control changed while the panel was being moved; every control was put back", "",
        "its layout is not on the census list", "its rectangle is not the census's", "a HUD layout the HUD pinning did not take",
        "the census leaves it alone", "the HUD could not be pinned", "the enlarged HUD is larger than the screen",
        "a panel loaded where the scaler could not see it" };
    if (code == RL_WHY_CALL) {
        return hud ? "the set-rectangle function is not as documented; HUD pinning stopped"
                   : "the set-rectangle function is not as documented; scaler stopped";
    }
    if (code == RL_WHY_CALL_PART) {
        return hud ? "the set-rectangle function is not as documented; HUD pinning stopped, some controls stay moved"
                   : "the set-rectangle function is not as documented; scaler stopped, some controls stay moved";
    }
    if (code > RL_WHY_MISSED || (code == RL_WHY_HUD_RECT && !hud) || (code > RL_WHY_CALL_PART && hud)) {
        return "?";
    }
    return why[code];
}

/* Where one HUD control goes (rule v2, M6). The layout is w by h, the screen wider by dx and
 * taller by dy. Across, the layout has three columns: a control whose middle is in the left
 * third stays, in the right third it moves by dx, and in the middle third by half of dx, so what
 * the game put in the middle of the bottom row (the combat queue: frame, slots, icon and
 * buttons, 131 wide) stays together and centred. Down, there are two halves: a control whose
 * top is in the lower half moves by dy. A control that reaches across the layout (from the left
 * third into the right third: the combat message, the box the target arrows move in) is not
 * moved across but made wider by dx, and when it also lies across the middle line, taller by dy.
 *
 * This is how the game's own HUD layouts for 1024x768, 1280x960 and 1600x1200 differ from its
 * 800x600 one: applied to the 800x600 layout, the rule puts all 108 controls within a few pixels
 * of where the game's own larger layouts have them (checked against the game's files, M6). The
 * rc.9 rule had two columns (halves) and no stretching: the combat queue's icon, right of the
 * middle, went to the right edge alone, and the arrow box stayed 800 wide (the rc.9 PC test).
 *
 * The numbers are bounded by plausible() and the panel check, so nothing here can overflow. A
 * size that would become negative (a screen smaller than the layout) is left as it is. */
static void hud_place(const int now[4], int w, int h, int dx, int dy, int at[4])
{
    int below = 2 * now[1] >= h;
    at[0] = now[0];
    at[1] = now[1];
    at[2] = now[2];
    at[3] = now[3];
    if (3 * now[0] <= w && 3 * (now[0] + now[2]) >= 2 * w) {
        if (now[2] + dx >= 0) {
            at[2] = now[2] + dx;
        }
        if (!below && 2 * (now[1] + now[3]) > h) {
            if (now[3] + dy >= 0) {
                at[3] = now[3] + dy;
            }
        } else if (below) {
            at[1] = now[1] + dy;
        }
    } else {
        int middle6 = 3 * (2 * now[0] + now[2]);    /* six times the control's middle */
        if (middle6 > 4 * w) {
            at[0] = now[0] + dx;
        } else if (middle6 >= 2 * w) {
            at[0] = now[0] + dx / 2;
        }
        if (below) {
            at[1] = now[1] + dy;
        }
    }
}

/* Spreads the HUD over the screen. The game lays its HUD out for one of four 4:3 sizes (at any
 * width other than 1024, 1280 and 1600: 800x600) and draws it from the top-left corner. With the
 * scaler at work the layout is first multiplied by s (an 800x600 HUD becomes 1600x1200 at x2);
 * hud_place then says where each control goes. Same checks as the scaler: read everything first,
 * change nothing unless every control passes, each control moved by its own set-rectangle
 * function. Returns 0 when the HUD was pinned, else the why code its note carries. */
static u8 pin_hud(u32 panel)
{
    u32 manager, list, count, i, found = 0, moved = 0, kept = 0, stretched = 0, stop;
    int rect[4], dx, dy, sizes[4], screen[4];
    int s = scaling ? (int)cfg.scale : 1;
    u8 why;

    for (i = 0; i < 4; i++) {
        rect[i] = (int)get32(panel + 0x04 + i * 4);
    }
    count = get32(panel + 0x24);
    if (rect[0] != 0 || rect[1] != 0 || rect[2] <= 0 || rect[3] <= 0 || rect[2] > 4096 || rect[3] > 4096) {
        hud_left(panel, RL_WHY_HUD_RECT, rect, count);
        return RL_WHY_HUD_RECT;
    }
    if (s > 1 && (rect[2] * s > (int)cfg.width || rect[3] * s > (int)cfg.height)) {
        /* Enlarged, this layout would not fit the screen (at most 4096 * 3): the scaler stops,
         * and the HUD is pinned at its own size. */
        stop_scaling(RL_WHY_HUD_FIT, panel, rect, count, hud_name);
        s = 1;
    }
    manager = get32(panel + 0x18);
    if (!rl_ui_readable(manager, 0x70)) {
        hud_left(panel, RL_WHY_MEMORY, rect, count);
        return RL_WHY_MEMORY;
    }
    if (((u32)rl_ui_at(manager + 0x6C)[0] | ((u32)rl_ui_at(manager + 0x6C)[1] << 8)) != cfg.width
        || ((u32)rl_ui_at(manager + 0x6E)[0] | ((u32)rl_ui_at(manager + 0x6E)[1] << 8)) != cfg.height) {
        hud_left(panel, RL_WHY_SCREEN, rect, count);
        return RL_WHY_SCREEN;
    }
    if (!rl_ui_writable(panel + 0x04, 16)) {
        hud_left(panel, RL_WHY_MEMORY, rect, count);
        return RL_WHY_MEMORY;
    }
    list = get32(panel + 0x20);
    if (count > MAX_CONTROLS || (count != 0 && !rl_ui_readable(list, count * 4))) {
        hud_left(panel, RL_WHY_COUNT, rect, count);
        return RL_WHY_COUNT;
    }
    /* Bounded by the check above (at most 4096) and s (at most 3). */
    dx = (int)cfg.width - rect[2] * s;
    dy = (int)cfg.height - rect[3] * s;
    for (i = 0; i < count; i++) {
        u32 control = get32(list + i * 4);
        u32 table, function, k;
        int scaled[4];
        if (control == 0) {
            continue;
        }
        if (!rl_ui_readable(control, 0x38)) {
            hud_left(panel, RL_WHY_MEMORY, rect, count);
            return RL_WHY_MEMORY;
        }
        table = get32(control);
        if (!in_image(table) || in_code(table) || !rl_ui_readable(table, 8)) {
            hud_left(panel, RL_WHY_CONTROL, rect, count);
            return RL_WHY_CONTROL;
        }
        function = get32(table + 4);
        for (k = 0; k < 4; k++) {
            move_was[found][k] = (int)get32(control + 0x04 + (u32)k * 4);
        }
        if (!in_code(function) || get32(control + 0x34) != panel
            || !plausible(move_was[found][0], move_was[found][1], move_was[found][2], move_was[found][3])) {
            hud_left(panel, RL_WHY_CONTROL, rect, count);
            return RL_WHY_CONTROL;
        }
        for (k = 0; k < 4; k++) {
            scaled[k] = move_was[found][k] * s;     /* plausible(): at most 8192, so at most 24576 */
        }
        hud_place(scaled, rect[2] * s, rect[3] * s, dx, dy, move_to[found]);
        move_function[found] = function;
        move_control[found++] = control;
    }

    /* From here on the game's HUD is changed. Said first, so that a death in the middle of it is
     * still known to be after it (rl_ui_hud_touched). */
    hud_touched = 1;
    screen[0] = 0;
    screen[1] = 0;
    screen[2] = (int)cfg.width;
    screen[3] = (int)cfg.height;
    why = move_all(panel, found, screen, &stop);
    if (why != 0) {
        /* Where it stopped, for the log (M10 review): kept = which control, count = of how many,
         * both counted among the controls pass 1 found (the list's empty slots left out). */
        hud_result(RL_NOTE_HUD_LEFT, why, panel, rect, found, stop < found ? stop + 1 : 0, 0);
        return why;
    }
    /* The panel was moved whole: now tell what moved, at most 64 moves and 8 stretches a run (the
     * log's budget). Nothing is told of a panel that was put back. A control counts as kept, moved
     * or stretched against its place in the layout multiplied by s. */
    for (i = 0; i < found; i++) {
        int where[4], now[4], k;
        const int *at = move_to[i];
        for (k = 0; k < 4; k++) {
            now[k] = move_was[i][k] * s;
        }
        if (same_rect(now, at)) {
            kept++;
            continue;
        }
        where[0] = move_was[i][0]; where[1] = move_was[i][1]; where[2] = at[0]; where[3] = at[1];
        if (at[2] != now[2] || at[3] != now[3]) {
            stretched++;
            if (hud_stretch_told < 8) {
                (void)note_more(RL_NOTE_HUD_STRETCH, 0, move_control[i], where, (u32)at[2], (u32)at[3], 0, 0);
                hud_stretch_told++;
            }
        } else {
            moved++;
            if (hud_told < 64) {
                note(RL_NOTE_HUD_CONTROL, 0, move_control[i], where, 0, 0);
                hud_told++;
            }
        }
    }
    sizes[0] = rect[2] * s;
    sizes[1] = rect[3] * s;
    sizes[2] = (int)cfg.width;
    sizes[3] = (int)cfg.height;
    hud_result(RL_NOTE_HUD, 0, panel, sizes, moved, kept, stretched);
    return 0;
}

/* ------------------------------------------------------------------ a panel has loaded */

/* The scaler and one panel: the census must know its layout's name and rectangle, and then every
 * control and the panel itself are multiplied by s from the 640x480 frame's corner, all or none
 * (move_all). A panel the census leaves alone is noted and left. Anything else stops the scaler for
 * the run (stop_scaling): a panel it does not know would keep its size while its text grew. */
static void scale_panel(u32 panel, const char *name)
{
    const struct rl_ui_rule *rule = find_rule(name);
    u32 manager, list, count, i, k, found = 0, stop;
    int rect[4], to[4];
    int s = (int)cfg.scale;
    u8 why;

    for (i = 0; i < 4; i++) {
        rect[i] = (int)get32(panel + 0x04 + i * 4);
    }
    count = get32(panel + 0x24);
    if (rule == 0) {
        stop_scaling(RL_WHY_UNLISTED, panel, rect, count, name);
        return;
    }
    if (rule->kind == RL_UI_LEAVE) {
        note(RL_NOTE_LEFT, RL_WHY_LEAVE, panel, rect, count, name);
        return;
    }
    if (!same_as_rule(rect, rule)) {
        stop_scaling(RL_WHY_RECT, panel, rect, count, name);
        return;
    }
    if (rule->kind == RL_UI_HUD) {
        stop_scaling(RL_WHY_KIND, panel, rect, count, name);
        return;
    }
    manager = get32(panel + 0x18);
    if (!rl_ui_readable(manager, 0x70)) {
        stop_scaling(RL_WHY_MEMORY, panel, rect, count, name);
        return;
    }
    if (((u32)rl_ui_at(manager + 0x6C)[0] | ((u32)rl_ui_at(manager + 0x6C)[1] << 8)) != cfg.width
        || ((u32)rl_ui_at(manager + 0x6E)[0] | ((u32)rl_ui_at(manager + 0x6E)[1] << 8)) != cfg.height) {
        stop_scaling(RL_WHY_SCREEN, panel, rect, count, name);
        return;
    }
    if (!rl_ui_writable(panel + 0x04, 16)) {
        stop_scaling(RL_WHY_MEMORY, panel, rect, count, name);
        return;
    }
    list = get32(panel + 0x20);
    if (count > MAX_CONTROLS || (count != 0 && !rl_ui_readable(list, count * 4))) {
        stop_scaling(RL_WHY_COUNT, panel, rect, count, name);
        return;
    }

    /* First pass: look at every control. Nothing is changed unless all of them pass. */
    for (i = 0; i < count; i++) {
        u32 control = get32(list + i * 4);
        u32 table, function;
        if (control == 0) {
            continue;
        }
        if (!rl_ui_readable(control, 0x38)) {
            stop_scaling(RL_WHY_MEMORY, panel, rect, count, name);
            return;
        }
        table = get32(control);
        if (!in_image(table) || in_code(table) || !rl_ui_readable(table, 8)) {
            stop_scaling(RL_WHY_CONTROL, panel, rect, count, name);
            return;
        }
        function = get32(table + 4);
        for (k = 0; k < 4; k++) {
            move_was[found][k] = (int)get32(control + 0x04 + k * 4);
        }
        if (!in_code(function) || get32(control + 0x34) != panel
            || !plausible(move_was[found][0], move_was[found][1], move_was[found][2], move_was[found][3])) {
            stop_scaling(RL_WHY_CONTROL, panel, rect, count, name);
            return;
        }
        for (k = 0; k < 4; k++) {
            move_to[found][k] = move_was[found][k] * s;     /* plausible(): at most 8192 * 3 */
        }
        move_function[found] = function;
        move_control[found++] = control;
    }

    /* Second pass: each control lays itself out again in a rectangle s times larger, and the
     * panel's own rectangle is multiplied too (a census rectangle is at most 1600 across); all or
     * nothing (move_all). Its rectangle is then no longer the census's, so it is never scaled
     * twice, and the list was copied first, so a control that changes the panel's list cannot
     * mislead the loop. */
    to[0] = rule->left * s;
    to[1] = rule->top * s;
    to[2] = rule->width * s;
    to[3] = rule->height * s;
    why = move_all(panel, found, to, &stop);
    if (why != 0) {
        stop_scaling(why, panel, rect, found, name);
        return;
    }
    note(RL_NOTE_SCALED, 0, panel, rect, found, name);
}

void __cdecl rl_ui_panel_loaded(struct rl_frame *frame)
{
    u32 panel = frame->ecx;
    char name[17];
    int named;
    u8 why;

    if (!enter()) {
        /* A panel that has just loaded, ignored here (another thread, or a call from inside a
         * hook), would keep its size while the fonts are enlarged: the owner stops the scaler at
         * its next call. Reading only; one store. */
        if (ready && scaling && rl_ui_readable(panel, 0x48) && (rl_ui_at(panel + 0x44)[0] & 2) != 0) {
            missed = 1;
        }
        return;
    }
    if (missed) {
        stop_scaling(RL_WHY_MISSED, 0, 0, 0, 0);
    }
    if (!rl_ui_readable(panel, 0x48) || (rl_ui_at(panel + 0x44)[0] & 2) == 0) {
        busy = 0;       /* not a panel that has just loaded (this function also runs on other occasions) */
        return;
    }
    named = take_layout(panel, name);
    if (cfg.observe) {
        observe_panel(panel, named ? name : 0);
    }
    if (cfg.hud && panel != 0 && panel == hud_panel) {
        hud_panel = 0;  /* once: a second call for the same panel changes nothing ... */
        handled[handled_next++ % MAX_HANDLED] = panel;  /* ... nor stops the scaler */
        if (scaling) {
            /* Enlarged, the HUD must be the census's: a mod's HUD is pinned at its own size. */
            const struct rl_ui_rule *rule = find_rule(hud_name);
            int rect[4];
            u32 i;
            for (i = 0; i < 4; i++) {
                rect[i] = (int)get32(panel + 0x04 + i * 4);
            }
            if (rule == 0 || rule->kind != RL_UI_HUD || !same_as_rule(rect, rule)) {
                stop_scaling(rule == 0 ? RL_WHY_UNLISTED : rule->kind != RL_UI_HUD ? RL_WHY_KIND : RL_WHY_RECT,
                    panel, rect, get32(panel + 0x24), hud_name);
            }
        }
        why = pin_hud(panel);
        if (why != 0) {
            stop_scaling(RL_WHY_HUD, panel, 0, 0, hud_name);
        }
        busy = 0;
        return;
    }
    if (scaling) {
        u32 i, again = 0;
        for (i = 0; i < MAX_HANDLED; i++) {
            again |= handled[i] == panel;
        }
        if (named) {
            handled[handled_next++ % MAX_HANDLED] = panel;
            scale_panel(panel, name);
        } else if (!again) {
            scale_panel(panel, 0);      /* a panel loaded without a name the hooks saw: it stops the scaler */
        }
    }
    busy = 0;
}

/* ------------------------------------------------------------------ a font's settings were read */

static int lower(int c)
{
    return c >= 'A' && c <= 'Z' ? c + 32 : c;
}

static int starts(const char *text, const char *with)
{
    u32 i;
    for (i = 0; with[i] != 0; i++) {
        if (lower(text[i]) != with[i]) {
            return 0;
        }
    }
    return 1;
}

/* Reads a 16-character name. Returns 1 only for a font that should be scaled. */
static int wanted_font(u32 address, char name[17])
{
    u32 i;
    if (!rl_ui_readable(address, 16)) {
        return 0;
    }
    for (i = 0; i < 16; i++) {
        int c = rl_ui_at(address + i)[0];
        if (c == 0) {
            break;
        }
        if (c < 0x21 || c > 0x7E) {
            return 0;       /* not a name */
        }
        name[i] = (char)c;
    }
    name[i] = 0;
    if (i < 5) {
        return 0;
    }
    /* The credits fonts are left alone: the game enlarges them itself on bigger screens. */
    return (starts(name, "dialogfont") || starts(name, "fnt_")) && !starts(name, "fnt_credits");
}

void __cdecl rl_ui_font_loaded(struct rl_frame *frame)
{
    u32 texture = frame->edi;
    u32 font, i, slot = MAX_FONTS;
    u32 bits[6];
    char name[17];

    if (!cfg.fonts || !scaling || !enter()) {
        return;
    }
    if (missed) {
        /* A panel was loaded where the hooks could not see it: no font is enlarged after that,
         * even when this thread never calls the panel hook (native review M10). */
        stop_scaling(RL_WHY_MISSED, 0, 0, 0, 0);
        busy = 0;
        return;
    }
    if (!rl_ui_readable(texture, 0xA8) || (font = get32(texture + 0x38)) == 0 || !rl_ui_readable(font, 0x18) || !rl_ui_writable(font + 4, 0x14)
        || (!wanted_font(texture + 0x98, name) && !wanted_font(texture + 0x78, name))) {
        busy = 0;
        return;
    }
    for (i = 0; i < font_count; i++) {
        if (font_seen[i][0] == font) {
            if (font_seen[i][1] == get32(font + 0x04)) {
                busy = 0;
                return;     /* this very font, already scaled */
            }
            slot = i;       /* the same place in memory, new measurements: remember them here */
        }
    }
    if (slot == MAX_FONTS && font_count == MAX_FONTS) {
        busy = 0;
        return;             /* no room to remember it, so it cannot be scaled safely */
    }
    /* A floating-point number is doubled by adding one to its exponent, the eight bits from bit
     * 23 up, and tripled by times3. So no floating-point instruction is needed here, where the
     * game may be in the middle of a calculation of its own. Zero stays zero. Anything unusual (a
     * number too small, too large or not a number) means: do not touch this font at all. */
    for (i = 1; i <= 5; i++) {
        u32 exponent;
        bits[i] = get32(font + i * 4);
        exponent = (bits[i] >> 23) & 0xFF;
        if ((bits[i] & 0x7FFFFFFF) == 0) {
            continue;
        }
        if (exponent < 100 || exponent > 140) {     /* outside about 1e-8 .. 16000 */
            busy = 0;
            return;
        }
    }
    /* The height must be a sensible positive size (between about 0.01 and 8). */
    if ((bits[1] >> 31) != 0 || ((bits[1] >> 23) & 0xFF) < 120 || ((bits[1] >> 23) & 0xFF) > 129) {
        busy = 0;
        return;
    }
    if (slot == MAX_FONTS) {
        slot = font_count++;
    }
    for (i = 1; i <= 5; i++) {
        u32 scaled = bits[i];
        if ((bits[i] & 0x7FFFFFFF) != 0) {
            scaled = cfg.scale == 3 ? times3(bits[i]) : bits[i] + (1u << 23);
        }
        font_was[slot][i - 1] = bits[i];
        font_now[slot][i - 1] = scaled;
        set32(font + i * 4, scaled);
    }
    font_seen[slot][0] = font;
    font_seen[slot][1] = get32(font + 0x04);
    note(RL_NOTE_FONT, 0, texture, 0, 0, name);
    busy = 0;
}

/* ------------------------------------------------------------------ a panel starts loading (logging only) */

void __cdecl rl_ui_layout_started(struct rl_frame *frame)
{
    const u32 *stack = (const u32 *)(frame + 1);    /* [0] return address, [1] the layout's name */
    char name[17];
    u32 i, text;
    if (!enter()) {
        return;
    }
    text = stack[1];
    /* This panel starts a new layout: whatever it was, it is not a HUD still to be pinned unless
     * this layout is one (a freed HUD's address reused by a menu must not be pinned; M5h review). */
    if (frame->ecx == hud_panel) {
        hud_panel = 0;
    }
    {
        /* A name of up to sixteen characters, ended by a zero when shorter. All sixteen at once when
         * they can be read; else one by one, as far as they can: a short name may lie at the very
         * end of readable memory (C review F-2). */
        int all = rl_ui_readable(text, 16);
        for (i = 0; i < 16; i++) {
            int c;
            if (!all && !rl_ui_readable(text + i, 1)) {
                break;
            }
            c = rl_ui_at(text + i)[0];
            if (c < 0x21 || c > 0x7E) {
                break;
            }
            name[i] = (char)c;
        }
        name[i] = 0;
        if (i > 0) {
            note(RL_NOTE_LAYOUT, 0, frame->ecx, 0, 0, name);
            /* The scaler and observe look a panel up by this name when it has loaded. */
            if (scaling || cfg.observe) {
                remember_layout(frame->ecx, name);
            }
            /* The HUD's layouts are called mipc...: the HUD panel is remembered until it has loaded. */
            if (cfg.hud && i >= 4 && lower(name[0]) == 'm' && lower(name[1]) == 'i' && lower(name[2]) == 'p' && lower(name[3]) == 'c') {
                u32 k;
                for (k = 0; k <= i; k++) {
                    hud_name[k] = name[k];
                }
                hud_panel = frame->ecx;
            }
        }
    }
    busy = 0;
}
