/* The interface's functions (ui.c) and the small log ring they write to.
 *
 * Three parts share the same two hooks (a layout starts loading; a panel has loaded):
 *   - the HUD pinning (M5h, docs/adr/0018): the game's HUD layout, laid out for 800x600, is
 *     spread to the screen's edges. Active since 1.0.0-rc.9.
 *   - the interface scaler (docs/adr/0019, loader 11): every panel of the game's census is
 *     enlarged by one whole number, 2 or 3, and the HUD with it before it is pinned. Experimental,
 *     off unless relight.cfg asks for it.
 *   - observe (loader 11): every panel is written to the log as it loads, and nothing changes.
 * See patches.c ("The interface") for what is patched. */
#ifndef RELIGHT_UI_H
#define RELIGHT_UI_H
#include "rl.h"

/* What the scaler needs to know. Filled in by the loader before any hook can run. */
struct rl_ui_config {
    u32 scale;                  /* the scaler: 2 or 3; 1 when it is off (the HUD pinned, or observing) */
    u32 width, height;          /* the screen size the scale was chosen for */
    u32 image_start, image_end; /* the game's image in memory */
    u32 code_start, code_end;   /* its first code section */
    int fonts;                  /* scale font measurements too */
    int hud;                    /* pin the HUD to the screen's edges (scale may then be 1) */
    int observe;                /* write every panel to the log as it loads; change nothing of it */
};

/* Called by the loader's thread. After rl_ui_start nothing in the config changes. */
void rl_ui_start(const struct rl_ui_config *config);
void rl_ui_stop(void);

/* The three functions the call-site wrappers call, on the game's thread. They never touch a
 * file, never allocate, never wait. When anything looks unexpected they do nothing. */
void __cdecl rl_ui_panel_loaded(struct rl_frame *frame);
void __cdecl rl_ui_font_loaded(struct rl_frame *frame);
void __cdecl rl_ui_layout_started(struct rl_frame *frame);

/* ---- The ring: notes from the hooks, written to the log later by the loader's thread. */
#define RL_NOTE_SCALED 1        /* a panel was scaled */
#define RL_NOTE_LEFT 2          /* a panel was left alone; reason says why */
#define RL_NOTE_FONT 3          /* a font's measurements were scaled */
#define RL_NOTE_LAYOUT 4        /* a panel started loading the named layout */
#define RL_NOTE_HUD 5           /* the HUD was pinned: rect = layout w, h, screen W, H; count = moved,
                                   kept = left where they were, more = stretched */
#define RL_NOTE_HUD_CONTROL 6   /* one HUD control moved: rect = old left, top, new left, top */
#define RL_NOTE_HUD_LEFT 7      /* the HUD was not pinned; why says why. When it stopped at a control
                                   while moving them: kept = which one (1-based), count = of how many, both
                                   among the controls it found (empty list slots left out) */
#define RL_NOTE_HUD_STRETCH 8   /* one HUD control stretched: rect as for a move; count, kept = its new
                                   width and height */
#define RL_NOTE_SEEN 9          /* observe: a panel loaded. rect = its rectangle, count = controls, kept =
                                   its flags byte (+0x44), more = the census's word: 0 not listed, else
                                   the kind (RL_UI_MENU ...), plus 16 when its rectangle is not the census's */
#define RL_NOTE_SEEN_CONTROL 10 /* observe: the panel's first control. object = the control (0: none
                                   readable), rect = its rectangle, count, kept = the manager's screen size */
#define RL_NOTE_UI_STOPPED 11   /* the scaler stopped for the run; why says why, at which panel (rect,
                                   count, name). kept = fonts set back to their own size */

#define RL_WHY_NOT_640 1        /* its rectangle is not 0,0,640,480 */
#define RL_WHY_SCREEN 2         /* the game is not running at the size the scale was chosen for */
#define RL_WHY_COUNT 3          /* an implausible number of controls */
#define RL_WHY_CONTROL 4        /* a control did not look as documented */
#define RL_WHY_MEMORY 5         /* something that should be readable (or writable) was not */
#define RL_WHY_CALL 6           /* the game's set-rectangle function did not behave as documented:
                                   the hooks stop for this run. The controls moved before it were put
                                   back; the one it misbehaved on is as that function left it */
#define RL_WHY_HUD_RECT 7       /* the HUD panel is not at 0,0 or has an implausible size */
#define RL_WHY_PART 8           /* stopped part-way, and some moved controls could not be put back
                                   (loader 10 said this of the HUD only; loader 11 of any panel) */
#define RL_WHY_CHANGED 9        /* a control changed while the panel was being moved; every control
                                   moved so far was put back (loader 11, M10) */
#define RL_WHY_CALL_PART 10     /* a set-rectangle call misbehaved, while moving or while putting back,
                                   and some controls stay moved; the hooks stop for this run (loader 11, M10) */
#define RL_WHY_UNLISTED 11      /* the panel's layout is not on the census list, or its name was not seen */
#define RL_WHY_RECT 12          /* the panel's rectangle is not the one the census has for its layout */
#define RL_WHY_KIND 13          /* a HUD layout that the HUD pinning did not take */
#define RL_WHY_LEAVE 14         /* the census leaves this layout alone (no font, or listed by name) */
#define RL_WHY_HUD 15           /* the HUD could not be pinned (its own line says why) */
#define RL_WHY_HUD_FIT 16       /* the enlarged HUD layout is larger than the screen: pinned at its own size */
#define RL_WHY_MISSED 17        /* a panel loaded on another thread, or inside a hook, was not seen by the scaler */
/* The words the log has for a why code: what follows "hud not pinned: " (hud = 1), or a scaler
 * panel's "left: " and "ui stopped: " (hud = 0). "?" for a code that has no words there. */
const char *rl_ui_why(u8 code, int hud);

struct rl_note {
    u8 kind;
    u8 why;
    u16 count;      /* controls (moved controls for RL_NOTE_HUD) */
    u16 kept;       /* RL_NOTE_HUD: controls left where they were */
    u16 more;       /* RL_NOTE_HUD: controls stretched (rule v2, loader 9) */
    u32 object;     /* the panel or texture */
    int rect[4];
    char name[17];
};
#define RL_RING 256
/* Copies out notes not yet taken, oldest first, at most max. Returns how many; *dropped counts
 * notes lost because the ring was full. */
u32 rl_ui_take(struct rl_note *out, u32 max, u32 *dropped);
/* 1 from the moment the HUD pinning is about to change the game's HUD for the first time in this
 * run (set on the game's thread before the first change; never cleared while the hooks are in).
 * The loader's thread turns it into the log's "applying hud" within a moment, and DllEntry does
 * at exit, so the crash guard can tell a death after the HUD was changed (M6). */
u32 rl_ui_hud_touched(void);
/* What the loader says at "healthy" about the HUD when the pinning is in (M6/L6). lines = HUD
 * result lines ("hud pinned ...", "hud not pinned: ...") it has written to the log so far, taken =
 * HUD result notes it has taken from the ring (a note taken with the log full is not a line). */
#define RL_HUD_SAY_NOTHING 0    /* a result line is in the log, or its note is still waiting in the ring */
#define RL_HUD_SAY_UNSEEN 1     /* no HUD layout has loaded yet: "hud: no HUD layout seen" */
#define RL_HUD_SAY_LOST 2       /* a HUD layout loaded and was pinned or left, but no line says so: its note
                                   found the ring full, or the log had no room */
int rl_ui_hud_report(u32 lines, u32 taken);

/* ---- What ui.c needs from its surroundings. The loader provides these for the game; the unit
 * tests provide their own over a pretend memory. */
u8 *rl_ui_at(u32 address);                          /* a pointer to game memory at an address */
int rl_ui_readable(u32 address, u32 len);           /* may that memory be read? */
int rl_ui_writable(u32 address, u32 len);           /* ... and written? */
/* Calls the game's function. Returns 0 when it behaved as documented (took its one argument off
 * the stack), anything else when it did not. */
int rl_ui_set_extent(u32 function, u32 control, const int rect[4]);
u32 rl_ui_thread(void);                             /* which thread is this? */

#endif
