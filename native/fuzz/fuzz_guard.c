/* libFuzzer target: the crash guard (native/loader/guard.c). The loader reads the previous log in
 * pieces (crash_guard in native/loader/loader.c, through rl_guard_read in guard.c: the same loop
 * runs here): a buffer, ReadFile filling it or less, every piece fed as it comes. The
 * answer must be the same as for the whole log in one piece, for any log, any buffer size and any
 * way ReadFile splits the reads. The first two bytes choose the buffer size (32 to 1055 bytes, so
 * long lines are reachable; the loader's is 64 KB) and how reads are split. The whole log is also
 * judged by a plain reference reader below, with its own copy of the decision rule. The same log
 * is also copied the way loader 13 keeps the log of a start that died (rl_copy_log, guard.c: the
 * loop keep_died_log in loader.c runs), through the same buffer and split reads, to a limit taken
 * from the first two bytes too (1 to 2048 bytes, so logs both shorter and longer than it come):
 * the copy must be the log's first bytes exactly, never more than the limit, and say whole or cut
 * rightly. Built by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "../loader/rl.h"

/* The meaning of a whole log, written the plain way (the reader of loader version 4, which read
 * each piece whole): a word counts at the start of a line when the line ends right after it (line
 * feed, carriage return or the end of the log), and "applying" and "exit" also with " t=" and a time
 * after them; the first line's last "strikes=N" and any "ui=off" count. The decision is written here too, from docs/safety.md rule 9 and guard.c's header, not by
 * calling rl_guard_decide: a mistake in the loader's own rule then shows as a disagreement (native
 * review, M5c). The loader's reader must agree with it, however the log is cut. */
static int word_at(const char *text, u32 len, u32 i, const char *word)
{
    u32 j;
    for (j = 0; word[j] != 0 && i + j < len && text[i + j] == word[j]; j++) {
    }
    return word[j] == 0 && (i + j == len || text[i + j] == '\r' || text[i + j] == '\n');
}

/* "word t=N" at the start of a line, then the line's end; N is one to ten digits, at most 4294967295. */
static int timed_at(const char *text, u32 len, u32 i, const char *word, u32 *at)
{
    u32 j, k, digits = 0;
    unsigned long long value = 0;
    for (j = 0; word[j] != 0 && i + j < len && text[i + j] == word[j]; j++) {
    }
    if (word[j] != 0 || i + j + 3 > len || text[i + j] != ' ' || text[i + j + 1] != 't' || text[i + j + 2] != '=') {
        return 0;
    }
    for (k = i + j + 3; k < len && text[k] >= '0' && text[k] <= '9'; k++) {
        digits++;
        value = value * 10 + (unsigned long long)(text[k] - '0');
        if (digits > 10) {
            return 0;
        }
    }
    if (digits == 0 || value > 4294967295ull || !(k == len || text[k] == '\r' || text[k] == '\n')) {
        return 0;
    }
    *at = (u32)value;
    return 1;
}

static int reference(const char *text, u32 len, u32 *strikes, int *ui_off)
{
    static const char mark[] = "strikes=";
    u32 i, j, before = 0, applying_at = 0, exit_at = 0, at = 0, exit_line = 0, applying_line = 0, hud_line = 0, held_line = 0;
    int applying = 0, applying_ui = 0, healthy = 0, exited = 0, applying_timed = 0, exit_timed = 0, gate = 0, quick, ended_well, died;
    int hud_timed = 0, held = 0, ui_session = 0;
    *ui_off = 0;
    for (i = 0; i < len && text[i] != '\n'; i++) {
        for (j = 0; mark[j] != 0 && i + j < len && text[i + j] == mark[j]; j++) {
        }
        if (mark[j] == 0 && i + j < len && text[i + j] >= '0' && text[i + j] <= '9') {
            before = (u32)(text[i + j] - '0');
        }
        if (i + 5 < len && text[i] == 'u' && text[i + 1] == 'i' && text[i + 2] == '=' && text[i + 3] == 'o' && text[i + 4] == 'f' && text[i + 5] == 'f') {
            *ui_off = 1;
        }
    }
    for (i = 0; i < len; i++) {
        if (i == 0 || text[i - 1] == '\n') {
            applying |= word_at(text, len, i, "applying");
            /* the interface step: the HUD pinning (M5h), or in a log of loader 11 or older the scaler */
            applying_ui |= word_at(text, len, i, "applying ui") || word_at(text, len, i, "applying hud");
            ui_session |= word_at(text, len, i, "applying ui");     /* loader 11 only: the scaler or observe */
            healthy |= word_at(text, len, i, "healthy");
            exited |= word_at(text, len, i, "exit");
            if (timed_at(text, len, i, "applying", &at)) {
                applying_timed = 1;
                applying_at = at;
            }
            if (timed_at(text, len, i, "exit", &at)) {
                exit_timed = 1;
                exit_at = at;
                exit_line = i;
            }
            /* loader 9: the HUD's first change, with its time, and "hud held" five seconds later */
            if (timed_at(text, len, i, "applying hud", &at)) {
                applying_ui = 1;
                hud_timed = 1;
                hud_line = i;
            }
            if (word_at(text, len, i, "hud held")) {
                held = 1;
                held_line = i;
            }
        }
    }
    /* "gate reached" between the last "applying" line (timed or not) before the last timed "exit"
     * and that "exit". */
    if (exit_timed) {
        int found = 0;
        for (i = 0; i < exit_line; i++) {
            if ((i == 0 || text[i - 1] == '\n') && (word_at(text, len, i, "applying") || timed_at(text, len, i, "applying", &at))) {
                applying_line = i;
                found = 1;
            }
        }
        for (i = found ? applying_line + 1 : exit_line; i < exit_line; i++) {
            if (text[i - 1] == '\n' && word_at(text, len, i, "gate reached")) {
                gate = 1;
            }
        }
    }

    /* Rule 9: a start that began applying and reported neither "healthy" nor "exit" died; so did
     * one whose "exit" came less than ten seconds after "applying", both with their times, with
     * "gate reached" in between (M5f; without the gate it is a Steam relaunch). */
    applying |= applying_timed;
    exited |= exit_timed;
    quick = applying_timed && exit_timed && gate && (u32)(exit_at - applying_at) < 10000u;
    ended_well = healthy || exited;
    died = applying && !healthy && (!exited || quick);
    /* M6: the last "applying hud t=N" with no "hud held" after it: the game ended within five
     * seconds of the HUD's first change. Only the HUD goes off, whatever else the log says. */
    if (hud_timed && !(held && held_line > hud_line)) {
        *ui_off = 1;
    }
    /* A log of loader 11 (loader 12 never writes "applying ui"): a session with the scaler or
     * observe in and a timed "applying" that has no "exit" of either kind ended badly at some
     * time: the interface goes off. */
    if (ui_session && applying_timed && !exited) {
        *ui_off = 1;
    }
    if (died && applying_ui) {
        /* Died with the interface step in (the HUD pinning, or an old loader's scaler): only that
         * step goes off; the count stands. */
        *ui_off = 1;
        *strikes = before;
        return before >= 2 ? 1 : 0;
    }
    if (died) {
        /* One more strike (the count stops at 9), and the next start runs without any change. */
        *strikes = before < 9 ? before + 1 : 9;
        return 1;
    }
    /* A start that applied and ended well clears the count; a start that applied nothing keeps it. */
    *strikes = applying && ended_well ? 0 : before;
    return *strikes >= 2 ? 1 : 0;
}

/* A pretend WriteFile for the copy: never past the limit's room (an overflow stops the run). */
struct sink {
    u8 *bytes;
    u32 room, len;
};

static int put_piece(void *to, const u8 *bytes, u32 len)
{
    struct sink *s = (struct sink *)to;
    if (len > s->room - s->len) {
        __builtin_trap();   /* rl_copy_log put more than the limit allows */
    }
    memcpy(s->bytes + s->len, bytes, len);
    s->len += len;
    return 1;
}

/* A pretend ReadFile: fills what it is asked, or at most `split` bytes per read. */
struct pieces {
    const char *log;
    u32 len, at, split, reads;
};

static int next_piece(void *from, u8 *buffer, u32 room, u32 *got)
{
    struct pieces *p = (struct pieces *)from;
    u32 n = p->len - p->at;
    if (n > room) {
        n = room;
    }
    if (p->split != 0 && n > p->split) {
        n = p->split;
    }
    memcpy(buffer, p->log + p->at, n);
    p->at += n;
    if (n != 0) {
        p->reads++;
    }
    *got = n;
    return 1;
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    struct rl_guard_seen seen;
    const char *log;
    u32 len, cap, pieces = 0, split;
    u32 whole_strikes = 0, piece_strikes = 0;
    int whole_ui = 0, piece_ui = 0, whole_skip, piece_skip;
    char *buffer;

    if (size < 2) {
        return 0;
    }
    cap = 32 + ((u32)data[0] | ((u32)(data[1] & 3) << 8));
    split = data[1] >> 2;   /* 0: ReadFile fills what it is asked; otherwise at most this many bytes per read */
    log = (const char *)data + 2;
    len = (u32)(size - 2);
    buffer = (char *)malloc(cap);

    whole_skip = rl_guard(log, len, &whole_strikes, &whole_ui);
    {
        u32 ref_strikes = 0;
        int ref_ui = 0, ref_skip = reference(log, len, &ref_strikes, &ref_ui);
        if (ref_skip != whole_skip || ref_strikes != whole_strikes || ref_ui != whole_ui) {
            __builtin_trap();   /* read whole, the log means something else than it should */
        }
    }

    /* As crash_guard does it: the loader's own loop (rl_guard_read), over a pretend ReadFile. */
    {
        struct pieces from = { log, len, 0, split, 0 };
        if (rl_guard_read(&seen, next_piece, &from, (u8 *)buffer, cap) != 1) {
            __builtin_trap();   /* no read failed */
        }
        pieces = from.reads;
        if (pieces <= RL_GUARD_PIECES && from.at != len) {
            __builtin_trap();   /* the end was reported before the log's last byte */
        }
    }
    piece_skip = rl_guard_decide(&seen, &piece_strikes, &piece_ui);

    /* As keep_died_log does it (loader 13): the log copied through the same buffer, to a limit. */
    {
        u32 limit = 1 + (((u32)data[0] * 7u + (u32)data[1]) % 2048u), copied = 0, want = len < limit ? len : limit;
        struct pieces from = { log, len, 0, split, 0 };
        struct sink to = { (u8 *)malloc(limit), limit, 0 };
        int result = rl_copy_log(next_piece, &from, put_piece, &to, (u8 *)buffer, cap, limit, &copied);
        if (copied != to.len || copied != want || memcmp(to.bytes, log, copied) != 0) {
            __builtin_trap();   /* the copy is not the log's first bytes, up to the limit */
        }
        if (result != (len <= limit ? RL_COPY_WHOLE : RL_COPY_CUT)) {
            __builtin_trap();   /* whole or cut, said wrongly (no read or write failed here) */
        }
        free(to.bytes);
    }
    free(buffer);

    if (pieces <= RL_GUARD_PIECES && (whole_skip != piece_skip || whole_strikes != piece_strikes || whole_ui != piece_ui)) {
        __builtin_trap();   /* read in pieces, the log says something else than read whole */
    }
    if (whole_strikes > 9) {
        __builtin_trap();
    }
    return 0;
}
