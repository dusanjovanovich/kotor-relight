/* The save-buffer fix (docs/adr/0016). One function that the game calls, through a call-site
 * wrapper, each time it has written one resource of a save and is about to forget the buffer
 * it used. Two modes: observe (change nothing, collect evidence) and on (free the buffer). */
#ifndef RELIGHT_SAVEFIX_H
#define RELIGHT_SAVEFIX_H
#include "rl.h"

#define RL_SAVE_OFF 0
#define RL_SAVE_ON 1        /* free the buffer */
#define RL_SAVE_OBSERVE 2   /* free nothing; remember what was seen */

struct rl_save_config {
    u32 mode;
    u32 image_start, image_end;     /* the game's image in memory: a buffer is never inside it */
    u32 free_function;              /* the game's own free() */
};

/* What has happened so far. All counts only ever grow. */
struct rl_save_counts {
    u32 hits;       /* times the game came by */
    u32 saves;      /* separate saves: a hit more than two seconds after the previous one starts a new one.
                       A buffer the game keeps and frees when a save is over only shows as "changed"
                       at the next save, so one save alone proves nothing */
    u32 distinct;   /* observe: different pointers seen (as far as the memory of 64 reaches) */
    u32 repeats;    /* observe: a pointer seen again. A buffer that is truly forgotten can never
                       be handed out again, so this means the game frees it somewhere itself */
    u32 changed;    /* observe: an earlier buffer whose first bytes are no longer what they were
                       (or which is gone): the same conclusion */
    u32 freed;      /* on: buffers given back */
    u32 refused;    /* a pointer that did not look like a buffer; left alone */
    u32 disarmed;   /* on: 1 once the game's function did not behave like free(); nothing is
                       freed after that */
};

/* Called by the loader's thread before the site is patched. */
void rl_save_start(const struct rl_save_config *config);
void rl_save_stop(void);
void rl_save_counts_now(struct rl_save_counts *out);

/* The function the wrapper calls, on the game's thread. Never touches a file, never waits. */
void __cdecl rl_save_buffer_written(struct rl_frame *frame);

/* ---- What savefix.c needs from its surroundings (the loader for the game, the unit tests for
 * a pretend memory). */
u8 *rl_save_at(u32 address);                    /* a pointer to game memory at an address */
int rl_save_readable(u32 address, u32 len);     /* may that memory be read? */
/* Calls function(pointer) as a plain C function and returns how many bytes it left on the
 * stack: 4 for a function that behaves like free(). */
int rl_save_free(u32 function, u32 pointer);
u32 rl_save_now(void);                          /* a millisecond clock */
u32 rl_save_error(void);                        /* the calling thread's last error */
void rl_save_set_error(u32 error);

/* ---- The evidence behind "this is the game's free()" (save.c asks before the fix goes in).
 * How many "call" instructions in len bytes of code, which lie at address va, go to target. A
 * function that really is the game's free() is called from very many places. readable is asked
 * about each page before it is read (0: all of it can be read); what lies on a page that cannot
 * be read, or reaches into one, is not counted (H-C36). */
u32 rl_save_callers(const u8 *code, u32 va, u32 len, u32 target, rl_page_fn readable);
/* The gate: the function lies in the code that was searched and has at least fifty callers. */
#define RL_SAVE_MIN_CALLERS 50u
int rl_save_looks_like_free(u32 function, u32 scan_start, u32 scan_end, u32 callers);

#endif
