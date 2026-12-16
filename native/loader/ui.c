/* The interface: what happens inside the two call sites. Since loader 12 that is the HUD pinning
 * alone (pin_hud, M5h, docs/adr/0018), active since 1.0.0-rc.9. Loader 11's interface scaler and
 * its observe mode (docs/adr/0019) shared these hooks; they were removed with loader 12.
 *
 * The game lays its HUD out for one of four 4:3 sizes and draws it from the screen's top-left
 * corner. When the HUD's panel has loaded, every control is moved to where it belongs on the wider
 * screen (hud_place), each through its own set-rectangle function, all of them or none (move_all).
 *
 * These functions run on the game's own thread, in the middle of the game's own functions.
 * The rules they keep:
 *   - read first, check everything, and only then change anything;
 *   - when something is not as documented, do nothing and leave a note;
 *   - no files, no memory allocation, no waiting, no floating point;
 *   - the same panel is never pinned twice.
 *
 * Structure offsets (32-bit Windows, game version 1.03), from KMRP's notes:
 *   panel    +0x04 rectangle (left, top, width, height: four 32-bit integers)
 *            +0x18 the interface manager   +0x20 control list   +0x24 number of controls
 *            +0x44 flags (bit 2: a layout has just been loaded)
 *   control  +0x00 table of its functions (slot 1 = set rectangle)
 *            +0x04 rectangle               +0x34 the panel it belongs to
 *   manager  +0x6C / +0x6E the screen size the interface is laid out for (two 16-bit numbers) */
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
    /* The last slot is kept for a HUD's result, what the tool reads to say what happened
     * (M8/N-RING): layout and control notes leave it free. Loader 11 kept a second one, for the
     * interface scaler's stop. */
    u32 room = kind == RL_NOTE_HUD || kind == RL_NOTE_HUD_LEFT ? RL_RING : RL_RING - 1;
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
    cfg = *config;
    owner = 0;
    busy = 0;
    hud_panel = 0;
    hud_told = 0;
    hud_stretch_told = 0;
    hud_touched = 0;
    hud_seen = 0;
    hud_lost = 0;
    ready = cfg.hud != 0;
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

static int lower(int c)
{
    return c >= 'A' && c <= 'Z' ? c + 32 : c;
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
 * set-rectangle function, its rectangle as read then, and where it goes. Only the owner thread,
 * one hook at a time, comes here. */
static u32 move_control[MAX_CONTROLS], move_function[MAX_CONTROLS];
static int move_was[MAX_CONTROLS][4], move_to[MAX_CONTROLS][4];

/* A control's numbers must be small enough that moving them cannot overflow. A control may stand
 * a little left of or above its panel (negative). */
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
 * rectangle `to`: all of it or none of it (M10). Each control must still be as pass 1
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

/* The words for a why code (ui.h), by its number. 1 was the interface scaler's alone, and so were
 * 11 to 17 (loader 11): they have none here. */
const char *rl_ui_why(u8 code)
{
    static const char *const why[] = { "", "?", "the game is not at the configured size", "implausible number of controls",
        "a control is not as documented", "memory not readable or writable",
        "the set-rectangle function is not as documented; HUD pinning stopped",
        "the HUD panel is not at 0,0 or has an implausible size",
        "stopped part-way: some controls could not be put back and stay moved",
        "a control changed while the panel was being moved; every control was put back",
        "the set-rectangle function is not as documented; HUD pinning stopped, some controls stay moved" };
    return code < sizeof why / sizeof why[0] ? why[code] : "?";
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
 * width other than 1024, 1280 and 1600: 800x600) and draws it from the top-left corner; hud_place
 * says where each control goes. Read everything first, change nothing unless every control
 * passes, each control moved by its own set-rectangle function, all of them or none (move_all).
 * Every outcome leaves one result note. */
static void pin_hud(u32 panel)
{
    u32 manager, list, count, i, found = 0, moved = 0, kept = 0, stretched = 0, stop;
    int rect[4], dx, dy, sizes[4], screen[4];
    u8 why;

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
    if (!rl_ui_writable(panel + 0x04, 16)) {
        hud_left(panel, RL_WHY_MEMORY, rect, count);
        return;
    }
    list = get32(panel + 0x20);
    if (count > MAX_CONTROLS || (count != 0 && !rl_ui_readable(list, count * 4))) {
        hud_left(panel, RL_WHY_COUNT, rect, count);
        return;
    }
    /* Bounded by the check above (at most 4096) and the screen sizes on the list. */
    dx = (int)cfg.width - rect[2];
    dy = (int)cfg.height - rect[3];
    for (i = 0; i < count; i++) {
        u32 control = get32(list + i * 4);
        u32 table, function, k;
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
        for (k = 0; k < 4; k++) {
            move_was[found][k] = (int)get32(control + 0x04 + (u32)k * 4);
        }
        if (!in_code(function) || get32(control + 0x34) != panel
            || !plausible(move_was[found][0], move_was[found][1], move_was[found][2], move_was[found][3])) {
            hud_left(panel, RL_WHY_CONTROL, rect, count);
            return;
        }
        hud_place(move_was[found], rect[2], rect[3], dx, dy, move_to[found]);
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
        return;
    }
    /* The panel was moved whole: now tell what moved, at most 64 moves and 8 stretches a run (the
     * log's budget). Nothing is told of a panel that was put back. A control counts as kept, moved
     * or stretched against its place in the layout. */
    for (i = 0; i < found; i++) {
        int where[4];
        const int *was = move_was[i], *at = move_to[i];
        if (same_rect(was, at)) {
            kept++;
            continue;
        }
        where[0] = was[0]; where[1] = was[1]; where[2] = at[0]; where[3] = at[1];
        if (at[2] != was[2] || at[3] != was[3]) {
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
    sizes[0] = rect[2];
    sizes[1] = rect[3];
    sizes[2] = (int)cfg.width;
    sizes[3] = (int)cfg.height;
    hud_result(RL_NOTE_HUD, 0, panel, sizes, moved, kept, stretched);
}

/* ------------------------------------------------------------------ a panel has loaded */

void __cdecl rl_ui_panel_loaded(struct rl_frame *frame)
{
    u32 panel = frame->ecx;

    if (!enter()) {
        return;
    }
    if (!rl_ui_readable(panel, 0x48) || (rl_ui_at(panel + 0x44)[0] & 2) == 0) {
        busy = 0;       /* not a panel that has just loaded (this function also runs on other occasions) */
        return;
    }
    if (panel != 0 && panel == hud_panel) {
        hud_panel = 0;  /* once: a second call for the same panel changes nothing */
        pin_hud(panel);
    }
    busy = 0;
}

/* ------------------------------------------------------------------ a panel starts loading */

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
            if (i >= 4 && lower(name[0]) == 'm' && lower(name[1]) == 'i' && lower(name[2]) == 'p' && lower(name[3]) == 'c') {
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
