/* What the interface scaler (ui.c) needs from the running game, and switching it on. */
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
 * generated code (rl_build_call_thunk) that put the stack back themselves and report whether
 * the function took off what was expected, so a wrong note here cannot derail the game. */
static u32 call_thunk;

int rl_ui_set_extent(u32 function, u32 control, const int rect[4])
{
    return ((int (__cdecl *)(u32, u32, const int *))call_thunk)(function, control, rect);
}

static int make_call_thunk(void)
{
    u8 *page = (u8 *)VirtualAlloc(0, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    DWORD old;
    if (page == 0) {
        return 0;
    }
    rl_build_call_thunk(page);
    if (!VirtualProtect(page, 4096, PAGE_EXECUTE_READ, &old)) {
        VirtualFree(page, 0, MEM_RELEASE);
        return 0;
    }
    FlushInstructionCache(GetCurrentProcess(), page, RL_THUNK_BYTES);
    call_thunk = (u32)page;
    return 1;
}

/* Is the game's settings file asking for the size the scaler was set up for? If the player has
 * picked another size since, the scaler stays out: its centring numbers and font sizes would be
 * wrong for every menu. Looks for the first "Width=" and "Height=" at the start of a line. */
static int settings_match(void)
{
    const WCHAR *path = path_to(L"swkotor.ini");
    HANDLE file;
    DWORD got = 0;
    u32 i, width = 0, height = 0;
    if (path == 0) {
        return 0;
    }
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | 2 /* FILE_SHARE_WRITE */, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    if (!ReadFile(file, read_buffer, sizeof read_buffer - 1, &got, 0)) {
        got = 0;
    }
    CloseHandle(file);
    for (i = 0; i < got; i++) {
        const u8 *p = read_buffer + i;
        u32 *into = 0, n = 0, value = 0;
        if (i != 0 && p[-1] != '\n') {
            continue;
        }
        if (width == 0 && got - i > 6 && p[0] == 'W' && p[1] == 'i' && p[2] == 'd' && p[3] == 't' && p[4] == 'h' && p[5] == '=') {
            into = &width;
            n = 6;
        } else if (height == 0 && got - i > 7 && p[0] == 'H' && p[1] == 'e' && p[2] == 'i' && p[3] == 'g' && p[4] == 'h' && p[5] == 't' && p[6] == '=') {
            into = &height;
            n = 7;
        }
        if (into != 0) {
            while (i + n < got && p[n] >= '0' && p[n] <= '9' && value < 100000) {
                value = value * 10 + (u32)(p[n] - '0');
                n++;
            }
            *into = value;
        }
    }
    return width == config.width && height == config.height;
}

/* Writes the scaler's notes to the log. Only ever called by the loader's thread. */
void flush_notes(void)
{
    static struct rl_note notes[32];
    static const char *const why[] = { "", "not 640x480", "the game is not at the configured size", "implausible number of controls",
        "a control is not as documented", "memory not readable or writable", "the set-rectangle function is not as documented; scaler stopped" };
    static u32 written;
    u32 n, i, dropped = 0;
    while ((n = rl_ui_take(notes, 32, &dropped)) != 0) {
        for (i = 0; i < n; i++) {
            const struct rl_note *note = &notes[i];
            /* A long session loads thousands of panels. The log keeps the first few thousand lines. */
            if (written >= 3000) {
                if (written == 3000) {
                    written++;
                    log_text("notes: limit reached, no more panel lines in this log\r\n");
                }
                continue;
            }
            written++;
            if (note->kind == RL_NOTE_FONT) {
                log_text("font ");
                log_text(note->name);
                log_text(" scaled\r\n");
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
                log_number((u32)note->rect[0]); log_text(","); log_number((u32)note->rect[1]); log_text(",");
                log_number((u32)note->rect[2]); log_text(","); log_number((u32)note->rect[3]);
                log_text(" controls=");
                log_number(note->count);
                if (note->kind == RL_NOTE_SCALED) {
                    log_text(" scaled\r\n");
                } else {
                    log_text(" left: ");
                    log_text(note->why < 7 ? why[note->why] : "?");
                    log_text("\r\n");
                }
            }
        }
    }
    if (dropped != 0) {
        static u32 told;
        if (told != dropped) {
            told = dropped;
            log_text("notes dropped so far: ");
            log_number(dropped);
            log_text("\r\n");
        }
    }
}

/* The interface scaler: four small groups, each all-or-nothing. Only ever reached when the
 * start gate was reached and widescreen went in, i.e. while the game's thread is held. */
void apply_interface(void)
{
    struct rl_values values;
    struct rl_ui_config ui;
    u32 i;

    values.width = config.width;
    values.height = config.height;
    values.scale = config.ui;
    values.handlers[RL_HANDLER_PANEL] = (u32)rl_ui_panel_loaded;
    values.handlers[RL_HANDLER_FONT] = (u32)rl_ui_font_loaded;
    values.handlers[RL_HANDLER_NAME] = (u32)rl_ui_layout_started;
    ui.scale = config.ui;
    ui.width = config.width;
    ui.height = config.height;
    ui.image_start = GAME_BASE;
    ui.image_end = GAME_BASE + GAME_SIZE_OF_IMAGE;
    ui.code_start = code_start;
    ui.code_end = code_end;
    ui.fonts = config.uifonts;

    if (!settings_match()) {
        log_text("ui not applied: swkotor.ini does not ask for ");
        log_size(config.width, config.height);
        log_text("\r\n");
        return;
    }
    if (!make_call_thunk()) {
        log_text("ui not applied: no memory\r\n");
        return;
    }
    log_text("applying ui\r\n");
    /* Our functions must be ready before the first site points at them; if the group does not
     * go in, they are switched off again. No hook can run in between: the game is held. */
    rl_ui_start(&ui);
    if (!apply_group(&rl_ui, &values)) {
        rl_ui_stop();
        return;
    }
    log_text("ui applied s=");
    log_number(config.ui);
    log_text("\r\n");

    if (!config.uifonts) {
        log_text("uifonts off\r\n");
    } else if (apply_group(&rl_uifonts, &values)) {
        log_text("uifonts applied\r\n");
    }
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
        }
    }
    if (apply_group(&rl_uinames, &values)) {
        log_text("uinames applied\r\n");
    }
}
