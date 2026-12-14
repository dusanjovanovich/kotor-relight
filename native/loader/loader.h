/* What the loader's own files share. The loader is one program in several files:
 *   loader.c     DllEntry and the thread: the order of everything (start reading there)
 *   log.c        the log and the paths
 *   gate.c       the start gate
 *   apply.c      applying a group of patches, all or nothing
 *   interface.c  the interface's surroundings: the HUD pinning and the dormant scaler (ui.c holds their logic)
 *   save.c       the save fix's surroundings (savefix.c holds its logic)
 *   k1dc.c       the graphics fix's surroundings: the workaround for Intel's driver (glwrap.c holds its logic)
 *   diag.c       the diagnostic variant only
 * The portable parts (rl.h: sha256, cfg, patches, imports, guard, ui; savefix.h, glwrap.h) know nothing of Windows
 * and are unit-tested on the build machine. */
#ifndef RELIGHT_LOADER_H
#define RELIGHT_LOADER_H

#include "win.h"
#include "rl.h"
#include "ui.h"

/* The loader's own version. It changes only when the loader's behaviour or log format does, so
 * that the DLL's fingerprint stays the same from one release of the tool to the next. */
#define RELIGHT_LOADER_VERSION "10"
#define PATH_MAX_CHARS 600
#define POLL_MS 5
#define WAIT_LIMIT_MS 10000
#define GAME_BASE 0x00400000u
#define GAME_SIZE_OF_IMAGE 0x004C3000u
#define GATE_GRACE_MS 250       /* how long after the code is unwrapped the gate may still be reached */
#define GATE_HOLD_MS 3000       /* the longest the game's thread is ever held */
#define HEALTHY_MS 30000        /* still running after this: the start counts as good */
#define K1DC_MAX_BYTES (64u * 1024u * 1024u)   /* the graphics fix is never this large */
#define TICK_MS 250             /* how often the loader's thread looks whether the HUD has been changed */
#define HUD_HELD_MS 5000        /* the game still running this long after the HUD's first change: "hud held" */

/* ---- state (defined in loader.c). One writer: see the rules at the top of loader.c. */
extern HANDLE self_module;
extern HANDLE log_file;
extern WCHAR game_dir[PATH_MAX_CHARS];   /* this DLL's folder, with the trailing backslash */
extern u32 game_dir_len;
extern WCHAR path_buffer[PATH_MAX_CHARS + 80];
extern u8 read_buffer[65536];
extern struct rl_cfg config;
#define CONFIG_MISSING 0
#define CONFIG_READ 1
#define CONFIG_UNREADABLE 2
extern int config_found;         /* one of the three above (read_config in loader.c) */
extern DWORD config_error;       /* why it could not be read */
extern u32 code_start, code_end;         /* the game's first code section */
extern u32 scan_start, scan_end;         /* where the game's functions are looked for (the same, in the real game) */

/* Gate states. Written by the thread and by the game's thread inside a wrapper; each is a
 * single aligned word, and only one of them waits on the other. */
#define GATE_OFF 0          /* not set */
#define GATE_SET 1          /* slots point at the wrappers */
#define GATE_REACHED 2      /* the game's code called a wrapper and waits, for a limited time */
#define GATE_PATCHING 3     /* the thread has seen it and is patching; the game waits until done */
#define GATE_OPEN 4         /* the thread is done; the game may go on */
#define GATE_CLOSED 5       /* missed or given up: wrappers pass straight through */
/* Every change of state is a compare-and-swap, so for each step exactly one side wins:
 *   SET -> REACHED       the game's thread (and it alone then puts the slots back)
 *   SET -> CLOSED        the loader's thread (and it alone then puts the slots back)
 *   REACHED -> PATCHING  the loader's thread: only now may anything "early" be applied
 *   REACHED -> CLOSED    the game's thread, when it has waited long enough: nothing early any more
 *   REACHED -> OPEN      the loader's thread, when it has nothing to apply
 *   PATCHING -> OPEN     the loader's thread, when it is done */
extern volatile u32 gate_state;
extern volatile u32 gate_reached_at;
extern int guard_skip;      /* the crash guard says: apply nothing on this start */
extern u32 guard_strikes;
extern int guard_ui_off;    /* the crash guard says: leave the interface step off (the HUD pinning; the dormant scaler) */

/* Changes the gate from one state to another only if it is still in the first: one processor
 * instruction, so the game's thread and ours can never both win. */
#if defined(_MSC_VER) && !defined(__clang__)
long _InterlockedCompareExchange(long volatile *, long, long);
#pragma intrinsic(_InterlockedCompareExchange)
#define GATE_MOVE(from, to) (_InterlockedCompareExchange((long volatile *)&gate_state, (long)(to), (long)(from)) == (long)(from))
#else
#define GATE_MOVE(from, to) __sync_bool_compare_and_swap(&gate_state, (u32)(from), (u32)(to))
#endif

/* ---- k1dc.c */
void wrap_graphics_fix(HANDLE module);   /* right after the fix is loaded; logs one line */
void flush_glwrap(int at_exit);          /* the workaround's counts, when they have changed */

/* ---- loader.c */
u32 read32(const u8 *p);
u32 since_loaded(void);      /* milliseconds since Windows loaded the loader: the log's times */
const char *check_game(void);      /* 0 when this is the game we know; otherwise why not */

/* ---- log.c */
void log_text(const char *text);
int log_broken(void);        /* a write to the log failed */
int log_has_room(void);            /* may a line that repeats still be written? (the log's size budget) */
void log_number(u32 value);
void log_hex(u32 value, int nibbles);
void log_bytes(const u8 *bytes, u32 len);
void log_size(u32 width, u32 height);
const WCHAR *path_to(const WCHAR *relative);
int find_game_dir(void);

/* ---- gate.c */
int set_gate(void);
void restore_slots(void);
void release_gate(void);

/* ---- apply.c */
int accessible(u32 va, u32 len, int to_write);
int readable(u32 va, u32 len);
int group_is_stock(const struct rl_group *group);
int group_is_ready(const struct rl_group *group);
void log_bad_sites(const struct rl_group *group);
int apply_group(const struct rl_group *group, const struct rl_values *values);

/* ---- interface.c */
void apply_hud(void);         /* the HUD pinning (M5h) */
void report_hud_unseen(void); /* at "healthy": no HUD layout loaded yet */
void apply_scaler(void);      /* the interface scaler: DORMANT since 1.0.0-rc.9, never called (docs/adr/0018) */
void flush_notes(void);
void say_applying_hud(void);  /* writes "applying hud t=<ms>" once the HUD has been changed (M6) */
void hud_tick(void);          /* the same, and "hud held" five seconds later; the loader's thread, every TICK_MS */

/* ---- save.c */
void apply_savefix(void);
void flush_savefix(int at_exit);

/* ---- diag.c (the diagnostic variant only) */
#ifdef RELIGHT_DIAG
void diag_dump(void);
#endif

#endif
