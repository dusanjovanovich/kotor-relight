/* What the interface code (ui.c: the HUD pinning, and the scaler) needs from the running
 * game; switching it on; and writing its notes to the log. */
#include "loader.h"

/* ------------------------------------------------------------------ the interface scaler's surroundings
 * (what native/loader/ui.c asks of its host; the unit tests have their own versions) */

u8 *rl_ui_at(u32 address)
{
    return (u8 *)address;
}

int rl_ui_readable(u32 address, u32 len)
{
    return address >= 0x10000 && accessible(address, len, 0);
}

int rl_ui_writable(u32 address, u32 len)
{
    return address >= 0x10000 && accessible(address, len, 1);
}

u32 rl_ui_thread(void)
{
    return GetCurrentThreadId();
}

/* The game's "set rectangle" is a member function: the object in ECX, one argument on the
 * stack, removed by the function itself. So say the notes. It is called through a few bytes of
 * generated code (rl_build_call_thunk) that put the stack and the registers our C code relies on
 * back themselves and report whether the function took off what was expected, so a wrong
 * address or calling convention in the notes is noticed and survived (it still runs that
 * function once). */
static u32 call_thunk;

int rl_ui_set_extent(u32 function, u32 control, const int rect[4])
{
    return ((int (__cdecl *)(u32, u32, const int *))call_thunk)(function, control, rect);
}

static int make_call_thunk(void)
{
    u32 page = make_thunk(rl_build_call_thunk, RL_THUNK_BYTES);     /* apply.c: one maker for this and the save fix's (M6/IMP-08) */
    if (page == 0) {
        return 0;
    }
    call_thunk = page;
    return 1;
}

/* Is the game's settings file asking for the size the scaler was set up for? If the player has
 * picked another size since, the scaler stays out: its centring numbers and font sizes would be
 * wrong for every menu. The file is read as the game reads it (rl_ini_size in cfg.c). */
static int settings_match(void)
{
    const WCHAR *path = path_to(L"swkotor.ini");
    HANDLE file;
    DWORD got = 0;
    u32 width = 0, height = 0;
    if (path == 0) {
        return 0;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    if (!ReadFile(file, read_buffer, sizeof read_buffer - 1, &got, 0)) {
        got = 0;
    }
    CloseHandle(file);
    rl_ini_size((const char *)read_buffer, got, &width, &height);
    return width == config.width && height == config.height;
}

static u32 hud_results;     /* HUD result notes (pinned or refused) taken from the ring */
static u32 hud_lines;       /* ... of which written to the log: the log had room */
static int hud_applied;

/* "applying hud t=<ms>": from this line on the game runs with a changed HUD, and a death is the
 * HUD's (guard.c, the interface step). Written once per start, as soon as the HUD pinning has
 * begun to change the game's HUD: the loader's thread asks every quarter of a second, and
 * DllEntry asks when the game ends (M6; before, the line came with the notes, up to five seconds
 * late and not at all when the game died first). "hud held" follows about five seconds later,
 * from the loader's thread only: the next start reads the first line without the second as "the
 * game ended within five seconds of the HUD's first change" and leaves the HUD pinning off, also
 * when that was long after "healthy". Both are written whatever the log's size: the crash guard
 * needs them. */
static int hud_said, hud_held;
static u32 hud_ticks;

void say_applying_hud(void)
{
    if (!hud_said && rl_ui_hud_touched()) {
        /* Marked as said only once the whole line is written: if this thread is stopped in the
         * middle (the game is ending), DllEntry writes the line again, on a line of its own. */
        log_text("applying hud t=");
        log_number(since_loaded());
        log_text("\r\n");
        hud_said = 1;
    }
}

/* Every TICK_MS, on the loader's thread. */
void hud_tick(void)
{
    say_applying_hud();
    if (hud_said && !hud_held && ++hud_ticks > HUD_HELD_MS / TICK_MS) {
        hud_held = 1;
        log_text("hud held\r\n");
    }
}

/* At "healthy", once, when the HUD pinning went in: no HUD layout has loaded yet; or one has, and
 * the line that says what became of it will never come (its note found the ring full, or the log
 * had no room): before loader 10 that case was written as "no HUD layout seen" too, or not at all
 * (M6/L6). ui.c decides (rl_ui_hud_report), from its own count of HUD loads. */
void report_hud_unseen(void)
{
    int say = hud_applied ? rl_ui_hud_report(hud_lines, hud_results) : RL_HUD_SAY_NOTHING;
    if (say == RL_HUD_SAY_UNSEEN) {
        log_text("hud: no HUD layout seen\r\n");
    } else if (say == RL_HUD_SAY_LOST) {
        log_text("hud: a HUD layout was seen; the line that says what became of it was lost\r\n");
    }
}

/* A number that may be negative (a HUD control moved up or left). */
static void log_signed(int value)
{
    if (value < 0) {
        log_text("-");
        log_number((u32)(-(value + 1)) + 1u);
    } else {
        log_number((u32)value);
    }
}

/* "l,t,w,h", each may be negative. */
static void log_rect(const int rect[4])
{
    log_signed(rect[0]); log_text(","); log_signed(rect[1]); log_text(",");
    log_signed(rect[2]); log_text(","); log_signed(rect[3]);
}

/* What the census says of a panel observe saw (RL_NOTE_SEEN's "more"). */
static void log_census(u32 word)
{
    static const char *const kinds[] = { "not listed", "menu", "popup", "main menu", "hud", "tooltip", "left alone" };
    u32 kind = word & 15;
    log_text(kind < sizeof kinds / sizeof kinds[0] ? kinds[kind] : "?");
    if ((word & 16) != 0) {
        log_text(" (rectangle differs)");
    }
}

void flush_notes(void)
{
    static struct rl_note notes[32];
    static u32 written;
    u32 n, i, dropped = 0;
    say_applying_hud();     /* before any line that tells of a change to the HUD */
    while ((n = rl_ui_take(notes, 32, &dropped)) != 0) {
        for (i = 0; i < n; i++) {
            const struct rl_note *note = &notes[i];
            /* A long session loads thousands of panels. The log keeps the first few thousand lines,
             * and none once it has reached its size budget (log.c). What became of the HUD is
             * always written while there is room (M5h review): it is one line per HUD load. */
            if (note->kind == RL_NOTE_HUD || note->kind == RL_NOTE_HUD_LEFT) {
                hud_results++;
                if (!log_has_room()) {
                    continue;
                }
                hud_lines++;
            } else if (note->kind == RL_NOTE_UI_STOPPED) {
                /* Once a run at most, and what 'relight verify' reads: written while there is room. */
                if (!log_has_room()) {
                    continue;
                }
            } else if (written >= 3000 || !log_has_room()) {
                if (written < 3001) {
                    written = 3001;
                    log_text("notes: limit reached, no more panel lines in this log\r\n");
                }
                continue;
            }
            if (note->kind != RL_NOTE_HUD && note->kind != RL_NOTE_HUD_LEFT && note->kind != RL_NOTE_UI_STOPPED) {
                written++;
            }
            if (note->kind == RL_NOTE_UI_STOPPED) {
                log_text("ui stopped: ");      /* the tool reads this start of the line */
                log_text(rl_ui_why(note->why, 0));
                log_text(" (panel ");
                log_text(note->name[0] != 0 ? note->name : "?");
                log_text(" ");
                log_rect(note->rect);
                log_text(" controls=");
                log_number(note->count);
                log_text("); fonts set back: ");
                log_number(note->kept);
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_SEEN) {
                log_text("ui seen ");
                log_text(note->name[0] != 0 ? note->name : "?");
                log_text(" 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_rect(note->rect);
                log_text(" controls=");
                log_number(note->count);
                log_text(" flags=0x");
                log_hex(note->kept, 2);
                log_text(" census=");
                log_census(note->more);
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_SEEN_CONTROL) {
                log_text("ui seen control 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_rect(note->rect);
                log_text(" screen=");
                log_size(note->count, note->kept);
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_FONT) {
                log_text("font ");
                log_text(note->name);
                log_text(" scaled\r\n");
            } else if (note->kind == RL_NOTE_HUD) {
                log_text("hud pinned ");
                log_text(note->name);
                log_text(" ");
                log_size((u32)note->rect[0], (u32)note->rect[1]);
                log_text(" to ");
                log_size((u32)note->rect[2], (u32)note->rect[3]);
                log_text(": moved=");
                log_number(note->count);
                log_text(" kept=");
                log_number(note->kept);
                log_text(" stretched=");
                log_number(note->more);
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_HUD_CONTROL || note->kind == RL_NOTE_HUD_STRETCH) {
                log_text(note->kind == RL_NOTE_HUD_CONTROL ? "hud control " : "hud stretch ");
                log_signed(note->rect[0]); log_text(","); log_signed(note->rect[1]);
                log_text(" -> ");
                log_signed(note->rect[2]); log_text(","); log_signed(note->rect[3]);
                if (note->kind == RL_NOTE_HUD_STRETCH) {
                    log_text(" ");
                    log_size(note->count, note->kept);
                }
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_HUD_LEFT) {
                log_text("hud not pinned: ");      /* the tool reads this start of the line */
                log_text(rl_ui_why(note->why, 1));
                if (note->kept != 0) {
                    /* Where a HUD that was being moved stopped (loader 11, M10): a PC log names it. */
                    log_text(" (at control ");
                    log_number(note->kept);
                    log_text(" of ");
                    log_number(note->count);
                    log_text(")");
                }
                log_text("\r\n");
            } else if (note->kind == RL_NOTE_LAYOUT) {
                log_text("layout 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_text(note->name);
                log_text("\r\n");
            } else {
                log_text("panel 0x");
                log_hex(note->object, 8);
                log_text(" ");
                log_text(note->name[0] != 0 ? note->name : "?");
                log_text(" ");
                log_rect(note->rect);
                log_text(" controls=");
                log_number(note->count);
                if (note->kind == RL_NOTE_SCALED) {
                    log_text(" scaled\r\n");
                } else {
                    log_text(" left: ");
                    log_text(rl_ui_why(note->why, 0));
                    log_text("\r\n");
                }
            }
        }
    }
    if (dropped != 0 && written <= 3000) {
        static u32 told;
        if (told != dropped) {
            told = dropped;
            log_text("notes dropped so far: ");
            log_number(dropped);
            log_text("\r\n");
        }
    }
}

/* The interface (loader 11): the HUD pinning (M5h, docs/adr/0018), the scaler (ui=2 or 3, docs/adr/0019)
 * and observe (ui=1) share one set of hooks: the layout-name call and the panel-loaded call. The scaler
 * also needs the six centring numbers (its group "ui" holds them with the panel-loaded call), and then,
 * all-or-nothing each, the row heights, the line-breaker's cure and, last, the fonts. Only ever reached
 * when the start gate was reached and widescreen went in, i.e. while the game's thread is held. */
static void say_not(int hud, int ui, const char *why)
{
    if (hud) {
        log_text("hud not pinned: ");
        log_text(why);
    }
    if (ui) {
        log_text("ui not applied: ");
        log_text(why);
    }
}

void apply_interface(void)
{
    struct rl_values values;
    struct rl_ui_config ui;
    int scaler = config.ui == 2 || config.ui == 3;
    int observe = config.ui == 1;
    int rows = 0;
    u32 i;

    values.width = config.width;
    values.height = config.height;
    values.scale = scaler ? config.ui : 1;
    values.handlers[RL_HANDLER_SAVE] = 0;       /* not this group's; never left as the stack had it (C review F-4) */
    values.handlers[RL_HANDLER_PANEL] = (u32)rl_ui_panel_loaded;
    values.handlers[RL_HANDLER_FONT] = (u32)rl_ui_font_loaded;
    values.handlers[RL_HANDLER_NAME] = (u32)rl_ui_layout_started;
    ui.scale = scaler ? config.ui : 1;
    ui.width = config.width;
    ui.height = config.height;
    ui.image_start = GAME_BASE;
    ui.image_end = GAME_BASE + GAME_SIZE_OF_IMAGE;
    ui.code_start = code_start;
    ui.code_end = code_end;
    ui.fonts = scaler && config.uifonts;
    ui.hud = config.hud;
    ui.observe = observe;

    /* If the player has picked another size since, the centring numbers, the font sizes and the
     * HUD's edges would be wrong for every screen. */
    if (!settings_match()) {
        if (config.hud) {
            log_text("hud not pinned: swkotor.ini does not ask for ");
            log_size(config.width, config.height);
            log_text("\r\n");
        }
        if (config.ui != 0) {
            log_text("ui not applied: swkotor.ini does not ask for ");
            log_size(config.width, config.height);
            log_text("\r\n");
        }
        return;
    }
    if (!make_call_thunk()) {
        say_not(config.hud, config.ui != 0, "no memory\r\n");
        return;
    }
    /* Not "applying hud" yet: nothing of the game changes until the HUD loads, which comes much
     * later (in a game, after the main menu). The crash guard must not blame the HUD for a death
     * before that (M5h C# review), so "applying hud" is written when the HUD is first pinned
     * (say_applying_hud). The scaler changes the game's centring numbers as its group goes in:
     * from "applying ui" on, a death is the interface's (guard.c). Observe changes nothing, but its
     * hooks run on every panel, so it writes "applying ui" too. */
    if (config.hud) {
        log_text("hud hooks in\r\n");
    }
    if (scaler || observe) {
        /* From here a death is the interface's (guard.c), for the whole session: observe's hooks
         * are code of ours the game calls too, though they change nothing. */
        log_text("applying ui\r\n");
    }
    /* Our functions must be ready before the first site points at them; if a group does not go
     * in, they are switched off again. No hook can run in between: the game is held. */
    rl_ui_start(&ui);
    /* The names first: a panel is known by its layout's name when it has loaded. */
    if (!apply_group(&rl_uinames, &values)) {
        rl_ui_stop();
        say_not(config.hud, config.ui != 0, "the layout-name call did not go in\r\n");
        return;
    }
    if (!apply_group(scaler ? &rl_ui : &rl_hud, &values)) {
        rl_ui_stop();   /* the names call stays in, harmless: its function does nothing once stopped */
        /* apply_group has said which place; these are the lines 'relight status' and 'verify' read. */
        say_not(config.hud, config.ui != 0, "the panel-loaded call did not go in\r\n");
        return;
    }
    if (config.hud) {
        hud_applied = 1;
        log_text("hud applied\r\n");
    }
    if (observe) {
        log_text("ui observing\r\n");
    }
    if (!scaler) {
        return;
    }
    log_text("ui applied s=");
    log_number(config.ui);
    log_text("\r\n");

    if (!config.uirows) {
        log_text("uirows off\r\n");
    } else {
        /* What stands just before each number, for tightening these checks later. */
        for (i = 0; i < rl_uirows.count; i++) {
            u32 va = rl_uirows.sites[i].va;
            if (readable(va - 8, 12)) {
                log_text("uirows context 0x");
                log_hex(va, 8);
                log_text(": ");
                log_bytes((const u8 *)(va - 8), 12);
                log_text("\r\n");
            }
        }
        if (apply_group(&rl_uirows, &values)) {
            log_text("uirows applied 16/16\r\n");
            rows = 1;
        }
    }
    /* The fonts last, and only when everything before them went in: larger text in a box or a row
     * that kept its size is what goes blank (the rc.8 test), and what sends the game's line-breaker
     * into an endless loop (patches.c, "uiwrap"): the cure goes in first; without it, no cause. */
    if (!config.uifonts) {
        log_text("uifonts off\r\n");
    } else if (!config.uirows) {
        log_text("uifonts not applied: uirows is off\r\n");     /* larger text in rows of their own height: the rc.8 blank rows */
    } else if (!rows) {
        log_text("uifonts not applied: the row heights did not go in\r\n");
    } else if (!apply_group(&rl_uiwrap, 0)) {
        log_text("uifonts not applied: the line-breaker fix did not go in\r\n");
    } else {
        log_text("uiwrap applied\r\n");
        if (apply_group(&rl_uifonts, &values)) {
            log_text("uifonts applied\r\n");
        }
    }
}
