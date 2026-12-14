/* The start gate: holds the game's first thread, inside an ordinary function call, until the
 * early patches are in. The idea and its rules are explained at the top of loader.c. */
#include "loader.h"

/* ------------------------------------------------------------------ the start gate */

#if defined(_MSC_VER) && !defined(__clang__)
void *_ReturnAddress(void);
#pragma intrinsic(_ReturnAddress)
#define RETURN_ADDRESS() ((u32)_ReturnAddress())
#else
#define RETURN_ADDRESS() ((u32)__builtin_return_address(0))
#endif

struct gate_hook {
    const char *name;
    u32 wrapper;
    volatile u32 real;      /* what the slot held before (kernel32's function, or a Windows shim) */
    u32 *slot;              /* 0: the game does not import this one by name */
};
static struct gate_hook hooks[4];

/* Slots written whose page could not be given its protection back: the game's import page stays
 * writable there. Counted (by either thread), and said in the log by the loader's thread. */
static volatile u32 left_writable;

u32 gate_pages_left_writable(void)
{
    return left_writable;
}

/* Writes one of the game's import slots (write_slot in apply.c: the page keeps execute if it had
 * it, H-N3). 1 when the value is in and the page is as it was; 0 when the slot could not be
 * written, or was written but its page could not be put back (M6/FR ERR-001): that one is counted. */
static int set_slot(u32 *slot, u32 value)
{
    int result = write_slot(slot, value);
    if (result == RL_SLOT_LEFT_WRITABLE) {
        RL_COUNT(&left_writable);
    }
    return result == RL_SLOT_WRITTEN;
}

/* Puts back every slot that still points at us. Called by exactly one thread: whichever moved
 * the gate out of SET. */
void restore_slots(void)
{
    int i;
    for (i = 0; i < 4; i++) {
        if (hooks[i].slot != 0 && *hooks[i].slot == hooks[i].wrapper) {
            (void)set_slot(hooks[i].slot, hooks[i].real);   /* a failure is counted there; nothing more can be done here */
        }
    }
}

/* Called at the top of every wrapper. Only a call from the game's own code, the first one,
 * while the gate is set, is held; everything else passes straight through. */
static void gate(u32 caller)
{
    u32 began;
    if (caller < code_start || caller >= code_end) {
        return;
    }
    if (gate_state != GATE_SET) {
        return;     /* not the first call: it must not move the time the first one arrived (finding H-N9) */
    }
    began = GetTickCount();
    /* Before the step below, not after it: the loader's thread may read the time as soon as it
     * sees the gate reached. */
    gate_reached_at = began;
    if (!GATE_MOVE(GATE_SET, GATE_REACHED)) {
        return;
    }
    restore_slots();
    while (gate_state == GATE_REACHED && GetTickCount() - began < GATE_HOLD_MS) {
        Sleep(1);
    }
    /* Waited long enough with nobody answering: close the gate ourselves. From this moment the
     * thread can no longer treat this start as "early". */
    if (GATE_MOVE(GATE_REACHED, GATE_CLOSED)) {
        return;
    }
    /* The thread is patching. That is memory writes only and takes milliseconds; wait it out,
     * with a generous limit so that nothing here can hold the game for good. */
    while (gate_state == GATE_PATCHING && GetTickCount() - began < GATE_HOLD_MS * 4) {
        Sleep(1);
    }
}

static DWORD WINAPI wrap_GetVersion(void)
{
    gate(RETURN_ADDRESS());
    return ((DWORD (WINAPI *)(void))hooks[0].real)();
}

static BOOL WINAPI wrap_GetVersionExA(void *info)
{
    gate(RETURN_ADDRESS());
    return ((BOOL (WINAPI *)(void *))hooks[1].real)(info);
}

static void WINAPI wrap_GetStartupInfoA(void *info)
{
    gate(RETURN_ADDRESS());
    ((void (WINAPI *)(void *))hooks[2].real)(info);
}

static char *WINAPI wrap_GetCommandLineA(void)
{
    gate(RETURN_ADDRESS());
    return ((char *(WINAPI *)(void))hooks[3].real)();
}

/* For rl_find_import_checked: may this page of the game's image be read? (H-N16: the import
 * table is walked under the loader lock, where a fault would end the game's start.) */
static int game_page_readable(u32 offset)
{
    return readable(GAME_BASE + offset, 1);
}

/* Runs in DllEntry. A few pointer reads and writes; nothing that can wait. */
int set_gate(void)
{
    const u8 *base = (const u8 *)GetModuleHandleW(0);
    int i, set = 0;
    hooks[0].name = "GetVersion";       hooks[0].wrapper = (u32)wrap_GetVersion;
    hooks[1].name = "GetVersionExA";    hooks[1].wrapper = (u32)wrap_GetVersionExA;
    hooks[2].name = "GetStartupInfoA";  hooks[2].wrapper = (u32)wrap_GetStartupInfoA;
    hooks[3].name = "GetCommandLineA";  hooks[3].wrapper = (u32)wrap_GetCommandLineA;
    if (check_game() != 0) {
        return 0;
    }
    for (i = 0; i < 4; i++) {
        u32 at = rl_find_import_checked(base, GAME_SIZE_OF_IMAGE, "kernel32.dll", hooks[i].name, game_page_readable);
        if (at != 0 && readable(GAME_BASE + at, 4)) {
            hooks[i].slot = (u32 *)(GAME_BASE + at);
            hooks[i].real = *hooks[i].slot;
        }
    }
    gate_state = GATE_SET; /* before the first slot changes: a wrapper may be called at once */
    for (i = 0; i < 4; i++) {
        if (hooks[i].slot != 0 && hooks[i].real != 0) {
            /* Counted by what the slot holds: a wrapper that is in works, also when its page
             * could not be put back (that is counted by set_slot and said in the log). */
            (void)set_slot(hooks[i].slot, hooks[i].wrapper);
            set += *hooks[i].slot == hooks[i].wrapper;
        } else {
            hooks[i].slot = 0;
        }
    }
    if (set == 0) {
        gate_state = GATE_OFF;
    }
    return set;
}


/* Ends the gate from the thread's side, whatever state it is in. */
void release_gate(void)
{
    if (GATE_MOVE(GATE_PATCHING, GATE_OPEN)) {
        return;                     /* we were patching: done, the game goes on */
    }
    if (GATE_MOVE(GATE_SET, GATE_CLOSED)) {
        restore_slots();            /* never reached: the slots are the game's again */
        return;
    }
    (void)GATE_MOVE(GATE_REACHED, GATE_OPEN); /* the game arrived just now: nothing to wait for */
}
