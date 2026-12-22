/* The portable parts of the Relight loader: fingerprinting, the config file and the crash-fix
 * stubs. Nothing here touches Windows, so the same code is unit-tested on the build machine
 * (native/tests/host_tests.c) before it is ever linked into the 32-bit DLL. */
#ifndef RELIGHT_RL_H
#define RELIGHT_RL_H

typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;

/* A point the compiler may not move memory stores or loads across. Used where one thread fills
 * something in and then publishes it to another by raising a count (the note ring, finding H-N5):
 * the processor keeps the order of stores on x86; this keeps the compiler from changing it. */
#if defined(_MSC_VER) && !defined(__clang__)
void _ReadWriteBarrier(void);
#pragma intrinsic(_ReadWriteBarrier)
#define RL_BARRIER() _ReadWriteBarrier()
#else
#define RL_BARRIER() __asm__ __volatile__("" : : : "memory")
#endif

/* Two steps that are one processor instruction each, so that two threads can never both win the
 * first or lose a count in the second (the start gate, the hooks' owner thread in ui.c, the
 * workaround's copy buffer and counts in glwrap.c). For both compilers; plain C on the build machine.
 *   RL_SWAP(place, from, to)  puts `to` in *place only if it still holds `from`; 1 when it did
 *   RL_COUNT(place)           adds one to *place */
#if defined(_MSC_VER) && !defined(__clang__)
long _InterlockedCompareExchange(long volatile *, long, long);
long _InterlockedIncrement(long volatile *);
#pragma intrinsic(_InterlockedCompareExchange)
#pragma intrinsic(_InterlockedIncrement)
#define RL_SWAP(place, from, to) (_InterlockedCompareExchange((long volatile *)(place), (long)(to), (long)(from)) == (long)(from))
#define RL_COUNT(place) ((void)_InterlockedIncrement((long volatile *)(place)))
#else
#define RL_SWAP(place, from, to) __sync_bool_compare_and_swap((place), (from), (to))
#define RL_COUNT(place) ((void)__sync_fetch_and_add((place), 1u))
#endif

/* ---- SHA-256 (FIPS 180-4). Lengths are 32-bit: no file Relight reads is near 4 GB, and 64-bit
 * arithmetic on 32-bit x86 would need helper routines from the C runtime, which is not linked. */
struct rl_sha256 {
    u32 state[8];
    u32 total;      /* bytes fed so far */
    u32 used;       /* bytes waiting in block */
    u8 block[64];
};
void rl_sha256_init(struct rl_sha256 *s);
void rl_sha256_update(struct rl_sha256 *s, const u8 *data, u32 len);
void rl_sha256_final(struct rl_sha256 *s, u8 out[32]);

/* ---- relight.cfg: "key=value" lines.
 * Switches are on only when the value is exactly 1. Numbers are plain digits, at most five.
 * Anything missing, unknown or malformed is off / zero. The interface scaler's keys of loader 11
 * (ui, uifonts, uirows) are unknown since loader 12, which has no scaler. */
struct rl_cfg {
    int enabled;    /* master switch */
    int k1dc;       /* load Synchro's graphics fix */
    int memfix;     /* apply the four crash guards */
    u32 width;      /* widescreen: the size the game should accept; 0 = off */
    u32 height;
    u32 savefix;    /* the save-buffer fix: 0 = off, 1 = free the buffer, 2 = only observe */
    int hud;        /* pin the game's HUD to the screen's edges (M5h, docs/adr/0018) */
};

void rl_cfg_parse(const char *text, u32 len, struct rl_cfg *out);
/* The loader reads this much of relight.cfg and no more (the tool's LoaderConfig does the same). */
#define RL_CFG_MAX 4096

/* Width and Height from the [Graphics Options] section of the game's swkotor.ini, read the way
 * the game reads them; 0 for one that is not there. */
void rl_ini_size(const char *text, u32 len, u32 *width, u32 *height);

/* The sizes the loader will make the game accept: a fixed list (cfg.c), the same one the tool
 * offers. At each of them the game's HUD is pinned to the screen's edges (ui.c, pin_hud). */
int rl_size_allowed(u32 width, u32 height);

/* ---- Patch sites: where, what must be there now, and what goes there instead. */
#define RL_STUB 0       /* a jump to new code kept elsewhere, which ends by jumping back */
#define RL_INPLACE 1    /* same-length bytes written over the site */
#define RL_CALL 2       /* a jump to a wrapper that calls one of our C functions, then runs the
                           site's original bytes and jumps back (see rl_frame) */

#define RL_FIX_NONE 0
#define RL_FIX_WIDTH 1  /* a 32-bit little-endian width written at an offset of the new bytes */
#define RL_FIX_HEIGHT 2
/* 3 was RL_FIX_SCALE, the interface scaler's (loader 11). Any kind but these two builds nothing. */

/* Which of our functions a call site calls. The numbers stay as they were: 1 was the interface
 * scaler's font call (loader 11), and no site of loader 12 uses it. */
#define RL_HANDLER_PANEL 0  /* a panel has finished loading */
#define RL_HANDLER_FONT 1   /* unused since loader 12 */
#define RL_HANDLER_NAME 2   /* a panel starts loading a layout (the HUD's name) */
#define RL_HANDLER_SAVE 3   /* the game has written one resource of a save (savefix.c) */
#define RL_HANDLER_COUNT 4

/* What a call-site wrapper hands to our function: the registers as they were at the site, in
 * the order the processor's "push all" stores them, then the flags. The game's own stack
 * starts right behind this structure. Our function may read all of it and must change none. */
struct rl_frame {
    u32 edi, esi, ebp, esp_unused, ebx, edx, ecx, eax, eflags;
};
#define RL_WRAPPER_BYTES 16     /* the wrapper's own instructions, before the replayed bytes */

struct rl_fix {
    u8 kind;
    u8 offset;
};

struct rl_site {
    u32 va;             /* address in the game */
    u8 kind;            /* RL_STUB or RL_INPLACE */
    u8 orig_len;        /* bytes at the site (stub: >= 5) */
    u8 repl_len;        /* bytes of the new code (in place: == orig_len) */
    const u8 *orig;     /* what the site must hold before we touch it */
    const u8 *repl;     /* the new bytes (stub: position-independent code; call: unused) */
    struct rl_fix fix[2];
    u8 handler;         /* call: which of our functions (RL_HANDLER_*) */
};

/* A group is applied together or not at all. */
struct rl_group {
    const char *name;
    const struct rl_site *sites;
    u32 count;
};
#define RL_SITE_MAX 16          /* longest site, in bytes */
#define RL_GROUP_MAX 24         /* most sites in one group */
extern const struct rl_group rl_memfix;
extern const struct rl_group rl_wide;
extern const struct rl_group rl_uinames;    /* which layout a panel loads (the HUD's name) */
extern const struct rl_group rl_hud;        /* the HUD pinning: the panel-loaded call (M5h) */
extern const struct rl_group rl_savefix;    /* the save-buffer call site (docs/adr/0016) */

struct rl_values {
    u32 width;
    u32 height;
    u32 handlers[RL_HANDLER_COUNT];     /* where our functions are in memory */
};

/* What is written over one site. */
struct rl_patch {
    u8 bytes[RL_SITE_MAX];
    u8 len;
};

/* Works out what to write for every site of a group. Stub code is laid out in buf (which will
 * live at address buf_va); in-place sites need no buffer. Returns the number of bytes of buf
 * used, or RL_BUILD_FAILED if the group is malformed, a value is not allowed or buf is too small. */
#define RL_BUILD_FAILED 0xFFFFFFFFu
u32 rl_build_group(const struct rl_group *group, const struct rl_values *values, u8 *buf, u32 cap, u32 buf_va, struct rl_patch out[RL_GROUP_MAX]);

/* The same for a plain C function of the game's that takes one argument and leaves it on the
 * stack for its caller: int __cdecl thunk(function, argument), 24 bytes. Returns how many bytes
 * the function left on the stack: 4 when it behaved as expected. */
#define RL_CDECL_THUNK_BYTES 24
void rl_build_cdecl_thunk(u8 *buf);

/* ---- The import table of a program as mapped in memory.
 * Finds where the program keeps its pointer to dll!name. Returns the offset of that slot from
 * the start of the image, or 0 if the program does not import it by name. */
u32 rl_find_import(const u8 *image, u32 image_size, const char *dll, const char *name);
/* A question about memory that may not all be readable: can the page that holds this place be
 * read? (An offset into the image for rl_find_import_checked, an address for rl_save_callers.) */
typedef int (*rl_page_fn)(u32 at);
/* The same search in an image of which not every page may be readable (the game's own, walked
 * under the loader lock: H-N16). readable is asked about the page of everything that is read,
 * before it is read, once per page; a page that cannot be read gives 0, "not found". With no
 * question (0) it is rl_find_import. */
u32 rl_find_import_checked(const u8 *image, u32 image_size, const char *dll, const char *name, rl_page_fn readable);
/* The headers of the game as loaded: page = the first len bytes of the image (the loader gives
 * one readable page). 0 when they are the known game's (five sections, one called ".bind", an
 * image of size_of_image bytes), with the first section's place in *code_rva and *code_size,
 * both inside the image (M6/FR INT-001); otherwise why not, and the two are left alone. Reads
 * nothing past len, wherever the file says its section table is. */
const char *rl_game_headers(const u8 *page, u32 len, u32 size_of_image, u32 *code_rva, u32 *code_size);
/* The SizeOfImage a 32-bit image's own headers give, from its first len bytes; 0 if they are not
 * those of a 32-bit image (M5g: the graphics fix's size in memory, before its imports are read). */
u32 rl_image_size(const u8 *image, u32 len);

/* ---- Crash guard: what the previous start's log says about how that start ended.
 * strikes counts starts in a row that began applying and never reported "healthy" or "exit", or
 * reported "exit" less than RL_QUICK_EXIT_MS after "applying" (both with their times, loader 6)
 * with "gate reached" in between (the game's own code ran; else a Steam relaunch).
 * Returns 1 when this start should apply nothing. ui_off is set when the interface step is to
 * stay off: a start that died after "applying hud" (the HUD pinning; "applying ui" in a log of
 * loader 11 or older, the interface scaler's) counts against that step alone, and so does a start whose log has
 * "applying hud t=N" (loader 9) with no "hud held" after it, whatever else it says: the game
 * ended within five seconds of the HUD's first change (M6). */
#define RL_QUICK_EXIT_MS 10000u
int rl_guard(const char *previous_log, u32 len, u32 *strikes, int *ui_off);

/* The same, for a log read in pieces (it can be long). The pieces may be cut anywhere. */
struct rl_guard_seen {
    int applying, applying_ui, healthy, exit;   /* lines seen whole so far */
    int applying_timed, exit_timed;             /* "applying t=N" and "exit t=N" seen (loader 6) */
    u32 applying_at, exit_at;                   /* their times, in ms since the loader was loaded */
    int gate_since_applying;                    /* "gate reached" seen since the last "applying" line */
    int gate_at_exit;                           /* ... as it was at the last "exit t=N" line */
    int hud_watch;                              /* "applying hud t=N" seen (loader 9) and no "hud held" since */
    int ui_session;                             /* "applying ui" seen (the scaler or observe of loader 11; loader
                                                   12 never writes it): the session is the interface's until its "exit" */
    u32 strikes;
    int ui_off;
    int first;          /* still in the first line */
    u32 first_len;      /* characters of it so far (counted up to sizeof tail) */
    char tail[9];       /* its last characters */
    u32 line_len;       /* characters of the current line before a carriage return (counted up to 26) */
    int line_done;      /* a carriage return has ended the part of the line that counts */
    char line[25];      /* its first characters */
};
void rl_guard_begin(struct rl_guard_seen *seen);
void rl_guard_feed(struct rl_guard_seen *seen, const char *text, u32 len);
u32 rl_guard_whole_lines(const char *text, u32 len);    /* no longer used by the loader (M6/IMP-04); kept, tested */
/* The read loop, the same one for the loader, the unit tests and the fuzzer (M6/IMP-04). next
 * reads the next piece of the log into buffer (room bytes at most), says in *got how many bytes
 * came (0: the end of the log) and returns 0 when the read failed. rl_guard_read begins seen
 * afresh, feeds every piece as it comes and returns 1 when the log was read to its end (or given
 * up on after RL_GUARD_PIECES pieces: not a log of ours), 0 when a read failed: then the log is
 * there but what it says is unknown, and the loader applies nothing on this start. */
#define RL_GUARD_PIECES 4096u
typedef int (*rl_guard_next_fn)(void *from, u8 *buffer, u32 room, u32 *got);
int rl_guard_read(struct rl_guard_seen *seen, rl_guard_next_fn next, void *from, u8 *buffer, u32 cap);
/* 1 when the log describes a start that died with Relight's changes in (the rule above). */
int rl_guard_died(const struct rl_guard_seen *seen);
int rl_guard_decide(const struct rl_guard_seen *seen, u32 *strikes, int *ui_off);

/* ---- The log of a start that died (loader 13, M13). The start after it applies nothing, and its
 * own log would replace the evidence. So the loader's thread copies the previous log to
 * relight\relight.died.log first, before it creates the new log; never under the loader lock.
 * rl_guard_keep_died: only when that start died (rl_guard_died) AND this start applies nothing
 * because of it (rl_guard_decide said skip). Not after a start that died with the HUD changed while
 * the count is below two (this start runs, without the HUD), nor on a start the guard keeps off
 * after a start that applied nothing (that log has no "applying": the copy of the start that died
 * stays as it is), nor when the previous log could not be read (died is not known: 0).
 * rl_copy_log: copies through one buffer what next reads to put, at most limit bytes: what fits,
 * from the start (a partial copy is accepted). *copied says how many bytes put took. put is called
 * only with bytes in hand, so a source that gives nothing creates no copy. A failed read or put
 * ends the copy there (at the limit, a failed read of the one byte that tells whole from cut is
 * a failed read too: the copy is in, its length is not known to be the log's). */
#define RL_DIED_LOG_MAX (1024u * 1024u)
#define RL_COPY_WHOLE 0         /* the whole source, to its end */
#define RL_COPY_CUT 1           /* limit bytes copied, and the source goes on */
#define RL_COPY_READ_FAILED 2
#define RL_COPY_PUT_FAILED 3
typedef int (*rl_put_fn)(void *to, const u8 *bytes, u32 len);     /* 1: all len bytes were taken */
int rl_guard_keep_died(int died, int skip);
int rl_copy_log(rl_guard_next_fn next, void *from, rl_put_fn put, void *to, u8 *buffer, u32 cap, u32 limit, u32 *copied);

/* A call into the game that survives the game's function taking more or less off the stack than
 * expected, or changing EBX, EDI or EBP. Lays 26 bytes of code in buf: int __cdecl thunk(function,
 * object, argument), which calls function with the object in ECX and one argument on the stack,
 * puts the stack and those registers back itself, and returns by how many bytes the function left
 * the stack off (0 = as expected). */
#define RL_THUNK_BYTES 27
void rl_build_call_thunk(u8 *buf);

int rl_equal(const u8 *a, const u8 *b, u32 len);

/* Page protection, as VirtualQuery and VirtualProtect give it (M5f, crash 1 of the rc.5 PC test).
 * Steam unwraps the game's code with the code pages writable and NOT executable (PAGE_READWRITE),
 * and makes them PAGE_EXECUTE_READ when it has finished. A page is ready for a patch only when it
 * is executable again: patching earlier, and putting the page back as read-only, made Steam's next
 * write fault. */
#define RL_PAGE_READONLY 0x02
#define RL_PAGE_READWRITE 0x04
#define RL_PAGE_WRITECOPY 0x08
#define RL_PAGE_EXECUTE 0x10
#define RL_PAGE_EXECUTE_READ 0x20
#define RL_PAGE_EXECUTE_READWRITE 0x40
#define RL_PAGE_EXECUTE_WRITECOPY 0x80
#define RL_PAGE_NOACCESS 0x01
#define RL_PAGE_GUARD 0x100
int rl_code_settled(u32 protect);   /* 1: an executable, accessible page (Steam has finished) */
u32 rl_protect_after(u32 old);      /* the protection to put back after a patch was written */
/* One import slot (four aligned bytes) written through a page that may not be writable: the
 * gate's slots in the game (gate.c) and the graphics fix's GetProcAddress slot (k1dc.c).
 * rl_protect_to_write: the protection to write under, given the page's protection now. A page
 * that runs code keeps running it ("execute, read and write": H-N3; plain "read and write" took
 * execute off it for an instant); any other page becomes "read and write", as before.
 * rl_write_slot: makes the page writable through protect (which gives the protection it
 * replaced), writes, puts back exactly what was there, and says what happened: a protection that
 * could not be put back leaves the value in and is reported (M6/FR ERR-001, LOGIC-003). */
#define RL_SLOT_NOT_WRITTEN 0       /* the page could not be made writable; nothing was changed */
#define RL_SLOT_WRITTEN 1
#define RL_SLOT_LEFT_WRITABLE 2     /* written, but the page's protection could not be put back */
typedef int (*rl_protect_fn)(void *at, u32 protect, u32 *old);     /* 0: the protection was not changed */
u32 rl_protect_to_write(u32 now);
int rl_write_slot(volatile u32 *slot, u32 value, u32 now, rl_protect_fn protect);
/* A code page's protection put back after a patch was written over it (write_code in apply.c):
 * one request, for what it was (rl_protect_after). When Windows refuses it, the page stays
 * "execute, read and write", never with fewer rights than it had, and the caller says so in the
 * log (M13/ERR-001; loader 14, M14/N1: no "read and execute" fallback, which took write away from
 * a page that had it). Modifiers such as PAGE_GUARD are not rights and are not put back
 * (rl_protect_after keeps the low byte only; native review, M15). protect gives the protection it
 * replaced; 0: not changed. */
#define RL_BACK_AS_BEFORE 0
#define RL_BACK_LEFT_WRITABLE 2     /* refused; the page is still "execute, read and write" */
typedef int (*rl_protect_range_fn)(void *at, u32 len, u32 protect, u32 *old);
int rl_protect_back(void *at, u32 len, u32 old, rl_protect_range_fn protect);
void rl_copy(u8 *to, const u8 *from, u32 len);

#endif
