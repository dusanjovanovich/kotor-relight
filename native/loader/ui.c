/* The interface: what happens inside the three call sites.
 *
 * Two parts. The HUD pinning (pin_hud, M5h, docs/adr/0018) is active since 1.0.0-rc.9. The
 * interface scaler (everything else in the panel hook, the font hook) is DORMANT since
 * 1.0.0-rc.9: it enlarged the text everywhere but only the 640x480 screens, so labels that no
 * longer fitted vanished (the rc.8 PC test). It is kept, built and unit-tested for a later
 * interface-scaling milestone; the loader no longer switches it on (interface.c).
 *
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

static struct rl_ui_config cfg;
static volatile u32 ready;      /* set last by rl_ui_start; every hook checks it first */
static volatile u32 busy;       /* a hook is at work: a call that arrives from inside it is ignored */
static volatile u32 owner;      /* the first thread to call a hook; others are ignored */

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
static u32 font_count;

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
    if (ring_written - ring_taken >= RL_RING) {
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
    ready = cfg.scale == 2 || cfg.scale == 4 || cfg.hud;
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

/* Is this rectangle inside a 640x480 panel? Checked before anything is multiplied, so the
 * numbers stay small and the arithmetic cannot overflow. */
static int fits(int l, int t, int w, int h)
{
    return l >= 0 && t >= 0 && w >= 0 && h >= 0 && l <= 640 && t <= 480 && w <= 640 && h <= 480 && l + w <= 640 && t + h <= 480;
}

/* The game's own function ran for earlier controls since this control was first looked at, and it
 * may have changed anything: is the control's set-rectangle function still the one that was
 * checked and saved then? If not, the control is left alone (formal C review, M6; H-N17). */
static int same_function(u32 control, u32 saved)
{
    u32 table = get32(control);
    return in_image(table) && !in_code(table) && rl_ui_readable(table, 8) && get32(table + 4) == saved;
}

/* ------------------------------------------------------------------ the HUD (M5h) */

/* A HUD control's numbers must be small enough that moving them cannot overflow. */
static int plausible(int l, int t, int w, int h)
{
    return l >= -8192 && l <= 8192 && t >= -8192 && t <= 8192 && w >= 0 && w <= 8192 && h >= 0 && h <= 8192;
}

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
 * drift apart; the last entry is the HUD's wording of RL_WHY_CALL. */
#define WHY_HUD_CALL 9
const char *rl_ui_why(u8 code, int hud)
{
    static const char *const why[] = { "", "not 640x480", "the game is not at the configured size", "implausible number of controls",
        "a control is not as documented", "memory not readable or writable", "the set-rectangle function is not as documented; scaler stopped",
        "the HUD panel is not at 0,0 or has an implausible size",
        "stopped after some controls were moved: the panel can no longer be written",
        "the set-rectangle function is not as documented; HUD pinning stopped" };
    if (hud && code == RL_WHY_CALL) {
        return why[WHY_HUD_CALL];
    }
    return code <= (hud ? RL_WHY_HUD_PART : RL_WHY_CALL) ? why[code] : "?";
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

/* Spreads the HUD over the screen, at its original size. The game lays its HUD out for one of
 * four 4:3 sizes (at any width other than 1024, 1280 and 1600: 800x600) and draws it from the
 * top-left corner; hud_place says where each control goes. Same checks as the scaler: read
 * everything first, change nothing unless every control passes, each control moved by its own
 * set-rectangle function. */
static void pin_hud(u32 panel)
{
    static u32 controls[MAX_CONTROLS], functions[MAX_CONTROLS];
    u32 manager, list, count, i, found = 0, moved = 0, kept = 0, stretched = 0;
    int rect[4], dx, dy, sizes[4];

    for (i = 0; i < 4; i++) {
        rect[i] = (int)get32(panel + 0x04 + i * 4);
    }
    count = get32(panel + 0x24);
    if (rect[0] != 0 || rect[1] != 0 || rect[2] <= 0 || rect[3] <= 0 || rect[2] > 4096 || rect[3] > 4096) {
        hud_left(panel, RL_WHY_HUD_RECT, rect, count);
        return;
    }
    manager = get32(panel + 0x18);
    if (!rl_ui_readable(manager, 0x70)) {
        hud_left(panel, RL_WHY_MEMORY, rect, count);
        return;
    }
    if (((u32)rl_ui_at(manager + 0x6C)[0] | ((u32)rl_ui_at(manager + 0x6C)[1] << 8)) != cfg.width
        || ((u32)rl_ui_at(manager + 0x6E)[0] | ((u32)rl_ui_at(manager + 0x6E)[1] << 8)) != cfg.height) {
        hud_left(panel, RL_WHY_SCREEN, rect, count);
        return;
    }
    if (!rl_ui_writable(panel + 0x0C, 8)) {
        hud_left(panel, RL_WHY_MEMORY, rect, count);
        return;
    }
    list = get32(panel + 0x20);
    if (count > MAX_CONTROLS || (count != 0 && !rl_ui_readable(list, count * 4))) {
        hud_left(panel, RL_WHY_COUNT, rect, count);
        return;
    }
    for (i = 0; i < count; i++) {
        u32 control = get32(list + i * 4);
        u32 table, function;
        if (control == 0) {
            continue;
        }
        if (!rl_ui_readable(control, 0x38)) {
            hud_left(panel, RL_WHY_MEMORY, rect, count);
            return;
        }
        table = get32(control);
        if (!in_image(table) || in_code(table) || !rl_ui_readable(table, 8)) {
            hud_left(panel, RL_WHY_CONTROL, rect, count);
            return;
        }
        function = get32(table + 4);
        if (!in_code(function) || get32(control + 0x34) != panel
            || !plausible((int)get32(control + 0x04), (int)get32(control + 0x08), (int)get32(control + 0x0C), (int)get32(control + 0x10))) {
            hud_left(panel, RL_WHY_CONTROL, rect, count);
            return;
        }
        functions[found] = function;
        controls[found++] = control;
    }

    dx = (int)cfg.width - rect[2];
    dy = (int)cfg.height - rect[3];
    /* From here on the game's HUD is changed. Said first, so that a death in the middle of it is
     * still known to be after it (rl_ui_hud_touched). */
    hud_touched = 1;
    for (i = 0; i < found; i++) {
        u32 control = controls[i];
        int now[4], k;
        if (!rl_ui_readable(control, 0x38) || get32(control + 0x34) != panel || !same_function(control, functions[i])) {
            continue;
        }
        for (k = 0; k < 4; k++) {
            now[k] = (int)get32(control + 0x04 + (u32)k * 4);
        }
        if (!plausible(now[0], now[1], now[2], now[3])) {
            continue;
        }
        {
            int at[4], where[4];
            hud_place(now, rect[2], rect[3], dx, dy, at);
            if (at[0] == now[0] && at[1] == now[1] && at[2] == now[2] && at[3] == now[3]) {
                kept++;
                continue;
            }
            if (rl_ui_set_extent(functions[i], control, at) != 0) {
                ready = 0;
                /* Controls moved before this one stay moved: give the panel the screen's size all
                 * the same, so none of them is left outside it (C review E-1). */
                if (rl_ui_writable(panel + 0x0C, 8)) {
                    set32(panel + 0x0C, cfg.width);
                    set32(panel + 0x10, cfg.height);
                }
                hud_left(panel, RL_WHY_CALL, rect, i);
                return;
            }
            where[0] = now[0]; where[1] = now[1]; where[2] = at[0]; where[3] = at[1];
            if (at[2] != now[2] || at[3] != now[3]) {
                stretched++;
                if (hud_stretch_told < 8) {
                    (void)note_more(RL_NOTE_HUD_STRETCH, 0, control, where, (u32)at[2], (u32)at[3], 0, 0);
                    hud_stretch_told++;
                }
            } else {
                moved++;
                if (hud_told < 64) {
                    note(RL_NOTE_HUD_CONTROL, 0, control, where, 0, 0);
                    hud_told++;
                }
            }
        }
    }
    /* The panel now covers the screen, so the moved controls are inside it (drawing and the mouse).
     * The game's own function ran for each control since the panel was last looked at: look again
     * before writing to it (C review F-1). */
    if (!rl_ui_writable(panel + 0x0C, 8)) {
        /* Controls moved by now stay moved: the reason says so, where "memory not readable or
         * writable" read as if nothing had been changed (M6/RV-WORD). */
        hud_left(panel, moved + stretched != 0 ? RL_WHY_HUD_PART : RL_WHY_MEMORY, rect, count);
        return;
    }
    set32(panel + 0x0C, cfg.width);
    set32(panel + 0x10, cfg.height);
    sizes[0] = rect[2];
    sizes[1] = rect[3];
    sizes[2] = (int)cfg.width;
    sizes[3] = (int)cfg.height;
    hud_result(RL_NOTE_HUD, 0, panel, sizes, moved, kept, stretched);
}

/* ------------------------------------------------------------------ a panel has loaded */

void __cdecl rl_ui_panel_loaded(struct rl_frame *frame)
{
    static u32 controls[MAX_CONTROLS], functions[MAX_CONTROLS];
    u32 panel = frame->ecx;
    u32 manager, list, count, i, found = 0;
    int rect[4];
    int s = (int)cfg.scale;

    if (!enter()) {
        return;
    }
    if (!rl_ui_readable(panel, 0x48) || (rl_ui_at(panel + 0x44)[0] & 2) == 0) {
        busy = 0;       /* not a panel that has just loaded (this function also runs on other occasions) */
        return;
    }
    if (cfg.hud && panel != 0 && panel == hud_panel) {
        hud_panel = 0;  /* once: a second call for the same panel changes nothing */
        pin_hud(panel);
        busy = 0;
        return;
    }
    if (cfg.scale != 2 && cfg.scale != 4) {
        busy = 0;       /* the scaler is dormant: other panels are left as they are, without a note */
        return;
    }
    for (i = 0; i < 4; i++) {
        rect[i] = (int)get32(panel + 0x04 + i * 4);
    }
    count = get32(panel + 0x24);
    if (rect[0] != 0 || rect[1] != 0 || rect[2] != 640 || rect[3] != 480) {
        note(RL_NOTE_LEFT, RL_WHY_NOT_640, panel, rect, count, 0);
        busy = 0;
        return;
    }
    manager = get32(panel + 0x18);
    if (!rl_ui_readable(manager, 0x70)) {
        note(RL_NOTE_LEFT, RL_WHY_MEMORY, panel, rect, count, 0);
        busy = 0;
        return;
    }
    if (((u32)rl_ui_at(manager + 0x6C)[0] | ((u32)rl_ui_at(manager + 0x6C)[1] << 8)) != cfg.width
        || ((u32)rl_ui_at(manager + 0x6E)[0] | ((u32)rl_ui_at(manager + 0x6E)[1] << 8)) != cfg.height) {
        note(RL_NOTE_LEFT, RL_WHY_SCREEN, panel, rect, count, 0);
        busy = 0;
        return;
    }
    if (!rl_ui_writable(panel + 0x0C, 8)) {
        note(RL_NOTE_LEFT, RL_WHY_MEMORY, panel, rect, count, 0);
        busy = 0;
        return;
    }
    list = get32(panel + 0x20);
    if (count > MAX_CONTROLS || (count != 0 && !rl_ui_readable(list, count * 4))) {
        note(RL_NOTE_LEFT, RL_WHY_COUNT, panel, rect, count, 0);
        busy = 0;
        return;
    }

    /* First pass: look at every control. Nothing is changed unless all of them pass. */
    for (i = 0; i < count; i++) {
        u32 control = get32(list + i * 4);
        u32 table, function;
        int l, t, w, h;
        if (control == 0) {
            continue;
        }
        if (!rl_ui_readable(control, 0x38)) {
            note(RL_NOTE_LEFT, RL_WHY_MEMORY, panel, rect, count, 0);
            busy = 0;
            return;
        }
        table = get32(control);
        if (!in_image(table) || in_code(table) || !rl_ui_readable(table, 8)) {
            note(RL_NOTE_LEFT, RL_WHY_CONTROL, panel, rect, count, 0);
            busy = 0;
            return;
        }
        function = get32(table + 4);
        l = (int)get32(control + 0x04);
        t = (int)get32(control + 0x08);
        w = (int)get32(control + 0x0C);
        h = (int)get32(control + 0x10);
        if (!in_code(function) || get32(control + 0x34) != panel || !fits(l, t, w, h)) {
            note(RL_NOTE_LEFT, RL_WHY_CONTROL, panel, rect, count, 0);
            busy = 0;
            return;
        }
        functions[found] = function;
        controls[found++] = control;
    }

    /* Second pass: each control lays itself out again in a rectangle s times larger. The list
     * was copied first, so a control that changes the panel's list cannot mislead the loop. */
    for (i = 0; i < found; i++) {
        u32 control = controls[i];
        int bigger[4], k;
        /* Earlier calls ran the game's code: look again before using this one, and check its
         * numbers again before multiplying them (finding H-N8). */
        if (!rl_ui_readable(control, 0x38) || get32(control + 0x34) != panel || !same_function(control, functions[i])) {
            continue;
        }
        for (k = 0; k < 4; k++) {
            bigger[k] = (int)get32(control + 0x04 + (u32)k * 4);
        }
        if (!fits(bigger[0], bigger[1], bigger[2], bigger[3])) {
            continue;
        }
        for (k = 0; k < 4; k++) {
            bigger[k] *= s;
        }
        if (rl_ui_set_extent(functions[i], control, bigger) != 0) {
            /* The function is not what the notes say. Stop for good: better small menus than
             * calling something we do not understand a second time. */
            ready = 0;
            note(RL_NOTE_LEFT, RL_WHY_CALL, panel, rect, i, 0);
            busy = 0;
            return;
        }
    }
    /* The panel itself: now 640s by 480s, so it is never seen as 640x480 again. Looked at again
     * first: the game's function ran for each control since the last look (C review F-1). */
    if (!rl_ui_writable(panel + 0x0C, 8)) {
        note(RL_NOTE_LEFT, RL_WHY_MEMORY, panel, rect, found, 0);
        busy = 0;
        return;
    }
    set32(panel + 0x0C, (u32)(640 * s));
    set32(panel + 0x10, (u32)(480 * s));
    note(RL_NOTE_SCALED, 0, panel, rect, found, 0);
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
    u32 font, i, shift, slot = MAX_FONTS;
    u32 bits[6];
    char name[17];

    if (!cfg.fonts || !enter()) {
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
     * 23 up. So no floating-point instruction is needed here, where the game may be in the
     * middle of a calculation of its own. Zero stays zero. Anything unusual (a number too small,
     * too large or not a number) means: do not touch this font at all. */
    shift = cfg.scale == 4 ? 2 : 1;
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
    for (i = 1; i <= 5; i++) {
        if ((bits[i] & 0x7FFFFFFF) != 0) {
            set32(font + i * 4, bits[i] + (shift << 23));
        }
    }
    if (slot == MAX_FONTS) {
        slot = font_count++;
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
