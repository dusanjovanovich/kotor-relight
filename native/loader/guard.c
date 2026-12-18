/* The crash guard.
 *
 * The loader's log starts with "relight-loader <version> strikes=N ui=on|off" (version 6 or later). Before it changes anything
 * in the game, and before it loads Synchro's graphics fix (which changes the game by itself), it
 * writes "applying t=<ms>"; half a minute later, if the game is still running, "healthy"; and when
 * the game closes normally, "exit t=<ms>". The times are milliseconds since Windows loaded the
 * loader, which it does as the game's process starts. (Loader 4 wrote "applying" only after the
 * graphics fix had been loaded and the wait for the game's code was over, so a crash in between
 * was no strike: H-N1. Loader 5 and older wrote the two words without times.)
 *
 * So the previous log tells how the previous start ended. "applying" with neither "healthy" nor
 * "exit" after it means the game died early with Relight's changes in. That is a strike. So is an
 * "exit" less than ten seconds after "applying" (both with their times) with "gate reached" in
 * between: the game's 2004 C runtime turns a crash into an orderly close, and nobody quits the
 * game before its opening logos are over (M5f: the maintainer's PC crashed 1 and 3-4 seconds in, and
 * each start ended in "exit"). "gate reached" proves the game's own code ran (the gate is set on
 * every start that changes anything); without it a quick exit is Steam's wrapper handing the
 * start on to Steam, or a DRM message closed at once, and no strike (M5f native review: else two
 * direct starts in a row would switch Relight off). A log without the times (loader 5 and older)
 * keeps the old meaning: any "exit" is a good end.
 *
 *   one strike           apply nothing this time (the game runs as if Relight were not there)
 *   then a clean start   try again
 *   two in a row         stay off until `relight install` is run, which removes the log
 *
 * A crash after the first half minute is not caught by this, nor one the C runtime turns into a
 * close after the first ten seconds or before the game's code reached the gate (verify still
 * reports such a crash from Windows' record).
 *
 * The interface step (the HUD pinning; up to loader 11 also the interface scaler) has its own, stricter rule: see
 * rl_guard_decide. For the HUD pinning it reaches past the first half minute, because the HUD
 * loads when a game is loaded, usually later than that: loader 9 writes "applying hud t=<ms>" the
 * moment it first changes the HUD and "hud held" five seconds later; the first without the second
 * means the game ended in those five seconds (M6). "Ended" is the process: a crash that keeps the
 * process alive for longer (an error window) is not seen by this rule, as it is not by "healthy";
 * and a game the player closes in those five seconds counts too ('relight install' resets it). Loader 8 wrote "applying hud" without a time,
 * together with its notes; that form keeps the old meaning only. The scaler and observe (loader 11,
 * "applying ui") reach the whole session: one that ended without "exit" keeps the step off. A crash
 * that the game's C runtime turns into an orderly close writes "exit" and is not caught so. Loader
 * 12 has no scaler and never writes "applying ui"; the line is still read, so that the log a loader
 * 11 left behind is judged as before when loader 12 starts after it.
 *
 * Loader 13 adds times on lines of their own: "k1dc t=<ms>" after "k1dc loaded", "gate t=<ms>"
 * after "gate reached" or "gate missed", and "alive t=<ms>" every five seconds until "healthy". None
 * of them is one of the words below, so the guard reads a log of loader 13 as one of loader 12
 * (contract cases 53 to 57: "gate t=" is not "gate reached"). "k1dc loaded" and "gate reached" stay
 * whole lines on purpose: the tool reads them as whole lines too. */
#include "rl.h"

/* A log can be long (loader 11's interface scaler wrote a line per panel), so it is read in pieces,
 * and a piece may end anywhere: in the middle of a line, even in the middle of a word, when
 * ReadFile returns less than was asked or a line is longer than the buffer (finding H-N20, found
 * by fuzzing). So the log is looked at one character at a time, and what matters is kept here as
 * the pieces go by:
 *   - the first line: its last nine characters, enough to see "strikes=N" and "ui=off" in it;
 *   - every line: its first characters up to a carriage return, compared with the words when the
 *     line ends (at a line feed, or at the end of the log in rl_guard_decide).
 * A word counts only as a whole line: "applying" followed by anything else is not "applying". The
 * one thing that may follow "applying" and "exit" is a time, " t=" and one to ten digits that make
 * at most 4294967295 (anything else after them is not the word, as before). */
#define LINE_KEEP 25    /* the longest line that counts: "applying hud t=" and ten digits */

void rl_guard_begin(struct rl_guard_seen *seen)
{
    u32 i;
    seen->applying = 0;
    seen->applying_ui = 0;
    seen->healthy = 0;
    seen->exit = 0;
    seen->applying_timed = 0;
    seen->ui_session = 0;
    seen->exit_timed = 0;
    seen->gate_since_applying = 0;
    seen->gate_at_exit = 0;
    seen->hud_watch = 0;
    seen->applying_at = 0;
    seen->exit_at = 0;
    seen->strikes = 0;
    seen->ui_off = 0;
    seen->first = 1;
    seen->first_len = 0;
    seen->line_len = 0;
    seen->line_done = 0;
    for (i = 0; i < sizeof seen->tail; i++) {
        seen->tail[i] = 0;
    }
    for (i = 0; i < sizeof seen->line; i++) {
        seen->line[i] = 0;
    }
}

/* Is the line seen so far exactly this word? */
static int line_is(const struct rl_guard_seen *seen, const char *word)
{
    u32 j;
    for (j = 0; word[j] != 0; j++) {
        if (j >= seen->line_len || j >= LINE_KEEP || seen->line[j] != word[j]) {
            return 0;
        }
    }
    return j == seen->line_len;
}

/* Is the line seen so far this word followed by " t=" and a time? Then *at is the time. */
static int line_timed(const struct rl_guard_seen *seen, const char *word, u32 *at)
{
    u32 j, digits = 0, value = 0;
    if (seen->line_len > LINE_KEEP) {
        return 0;
    }
    for (j = 0; word[j] != 0; j++) {
        if (j >= seen->line_len || seen->line[j] != word[j]) {
            return 0;
        }
    }
    if (j + 3 > seen->line_len || seen->line[j] != ' ' || seen->line[j + 1] != 't' || seen->line[j + 2] != '=') {
        return 0;
    }
    for (j += 3; j < seen->line_len; j++) {
        u32 d = (u32)(seen->line[j] - '0');
        if (seen->line[j] < '0' || seen->line[j] > '9' || ++digits > 10 || value > 429496729u || (value == 429496729u && d > 5)) {
            return 0;
        }
        value = value * 10 + d;
    }
    if (digits == 0) {
        return 0;
    }
    *at = value;
    return 1;
}

/* The line has ended: note it if it is one of the words. */
static void line_ended(struct rl_guard_seen *seen)
{
    u32 at = 0;
    int applying_line = line_is(seen, "applying");
    seen->applying |= applying_line;
    /* The interface step: the HUD pinning ("applying hud", M5h), or in a log of loader 11 or
     * older the interface scaler ("applying ui"). */
    seen->applying_ui |= line_is(seen, "applying ui") || line_is(seen, "applying hud");
    seen->ui_session |= line_is(seen, "applying ui");
    seen->healthy |= line_is(seen, "healthy");
    seen->exit |= line_is(seen, "exit");
    if (line_is(seen, "gate reached") && (seen->applying || seen->applying_timed)) {
        seen->gate_since_applying = 1;  /* a gate before any "applying" is not this start's */
    }
    if (line_timed(seen, "applying", &at)) {
        seen->applying_timed = 1;
        seen->applying_at = at;
        applying_line = 1;
    }
    if (applying_line) {
        seen->gate_since_applying = 0;  /* only a gate after "applying" counts */
    }
    if (line_timed(seen, "exit", &at)) {
        seen->exit_timed = 1;
        seen->exit_at = at;
        seen->gate_at_exit = seen->gate_since_applying;
    }
    /* Loader 9: the HUD was first changed (the time itself is not used), and it held for five seconds. */
    if (line_timed(seen, "applying hud", &at)) {
        seen->applying_ui = 1;
        seen->hud_watch = 1;
    }
    if (line_is(seen, "hud held")) {
        seen->hud_watch = 0;
    }
}

/* Does the first line, as far as it has come, end with this text followed by `more` characters? */
static int tail_is(const struct rl_guard_seen *seen, const char *text, u32 len, u32 more)
{
    u32 j;
    if (seen->first_len < len + more) {
        return 0;
    }
    for (j = 0; j < len; j++) {
        if (seen->tail[sizeof seen->tail - more - len + j] != text[j]) {
            return 0;
        }
    }
    return 1;
}

/* One piece of the log, cut anywhere. */
void rl_guard_feed(struct rl_guard_seen *seen, const char *text, u32 len)
{
    u32 i, j;
    for (i = 0; i < len; i++) {
        char c = text[i];
        if (c == '\n') {
            line_ended(seen);
            seen->line_len = 0;
            seen->line_done = 0;
            seen->first = 0;
            continue;
        }
        if (seen->first) {
            /* The counts are on the first line. */
            for (j = 0; j + 1 < sizeof seen->tail; j++) {
                seen->tail[j] = seen->tail[j + 1];
            }
            seen->tail[sizeof seen->tail - 1] = c;
            if (seen->first_len < sizeof seen->tail) {
                seen->first_len++;
            }
            if (c >= '0' && c <= '9' && tail_is(seen, "strikes=", 8, 1)) {
                seen->strikes = (u32)(c - '0');
            }
            if (c == 'f' && tail_is(seen, "ui=off", 6, 0)) {
                seen->ui_off = 1;
            }
        }
        if (seen->line_done) {
            continue;
        }
        if (c == '\r') {
            seen->line_done = 1;    /* what follows a carriage return does not count */
        } else if (seen->line_len <= LINE_KEEP) {
            if (seen->line_len < LINE_KEEP) {
                seen->line[seen->line_len] = c;
            }
            seen->line_len++;
        }
    }
}

/* How many bytes of a buffer are whole lines (so the rest can be carried over to the next piece). */
u32 rl_guard_whole_lines(const char *text, u32 len)
{
    while (len != 0 && text[len - 1] != '\n') {
        len--;
    }
    return len;
}

/* The whole log through one buffer, in pieces as they come (rl.h). The pieces need no care: they
 * may be cut anywhere (rl_guard_feed), so nothing is carried over from one read to the next. */
int rl_guard_read(struct rl_guard_seen *seen, rl_guard_next_fn next, void *from, u8 *buffer, u32 cap)
{
    u32 pieces = 0;
    rl_guard_begin(seen);
    if (next == 0 || buffer == 0 || cap == 0) {
        return 0;
    }
    for (;;) {
        u32 got = 0;
        if (!next(from, buffer, cap, &got)) {
            return 0;           /* a failed read is not the end of the log */
        }
        if (got == 0) {
            return 1;
        }
        if (got > cap) {
            got = cap;          /* never more than the buffer holds, whatever the reader says */
        }
        rl_guard_feed(seen, (const char *)buffer, got);
        if (++pieces > RL_GUARD_PIECES) {
            return 1;           /* with the loader's buffer a quarter of a gigabyte: not a log of ours */
        }
    }
}

/* What the log says once its last line has been taken too: it counts even without a line end. */
static void last_line(const struct rl_guard_seen *seen, struct rl_guard_seen *all)
{
    *all = *seen;
    line_ended(all);
}

/* Did the start this log describes die with Relight's changes in? */
static int died_in(const struct rl_guard_seen *all)
{
    int applying = all->applying || all->applying_timed;
    int exited = all->exit || all->exit_timed;
    /* Both times are from the same clock, so this holds even if it went round in between. */
    int quick = all->applying_timed && all->exit_timed && all->gate_at_exit && all->exit_at - all->applying_at < RL_QUICK_EXIT_MS;
    return applying && !all->healthy && (!exited || quick);
}

int rl_guard_died(const struct rl_guard_seen *seen)
{
    struct rl_guard_seen all;
    last_line(seen, &all);
    return died_in(&all);
}

int rl_guard_decide(const struct rl_guard_seen *seen, u32 *strikes, int *ui_off)
{
    struct rl_guard_seen all;
    u32 before = seen->strikes;
    int applying, ended, died;
    last_line(seen, &all);
    applying = all.applying || all.applying_timed;
    ended = all.healthy || all.exit || all.exit_timed;
    died = died_in(&all);

    /* The interface step (the HUD pinning since M5h; the scaler up to loader 11) is the newest and
     * riskiest part, so it is judged on its own and more strictly: one start that dies after
     * "applying ui" or "applying hud" switches that step off, and it
     * stays off ("ui=off" on the first line carries that forward) until `relight install`
     * removes the log. Such a start is not held against the rest. */
    *ui_off = seen->ui_off;
    if (all.hud_watch) {
        /* The game ended within five seconds of the HUD's first change (loader 9), even after
         * "healthy" or with an "exit": the HUD pinning goes off; nothing else is held against
         * the start (a death before "healthy" takes the interface branch below: the count stands). */
        *ui_off = 1;
    }
    if (all.ui_session && all.applying_timed && !all.exit && !all.exit_timed) {
        /* The scaler or observe (loader 11 only) was code of ours the game called on every panel it
         * builds, for the whole session, long after "healthy": a session with it that ended
         * without its "exit" (a crash, or the game ended from Task Manager) keeps the interface
         * step off, even after "healthy". Nothing else is held against the start. Only a log
         * with "applying t=" (loader 6 on) is judged so: older loaders wrote no "exit" at all. */
        *ui_off = 1;
    }
    if (died && all.applying_ui) {
        *ui_off = 1;
        *strikes = before;
        return before >= 2;
    }
    if (died) {
        *strikes = before >= 8 ? 9 : before + 1;
        return 1;
    }
    if (ended) {
        /* The last start that applied something ended well: the slate is clean. */
        *strikes = applying ? 0 : before;
    } else {
        *strikes = before;
    }
    return *strikes >= 2;
}

/* A whole log in one piece. */
int rl_guard(const char *previous_log, u32 len, u32 *strikes, int *ui_off)
{
    struct rl_guard_seen seen;
    rl_guard_begin(&seen);
    rl_guard_feed(&seen, previous_log, len);
    return rl_guard_decide(&seen, strikes, ui_off);
}

/* ---- The log of a start that died (rl.h; loader 13). */
int rl_guard_keep_died(int died, int skip)
{
    return died && skip;
}

/* The previous log, copied as it is read: no line is looked at, and the loader's one buffer is
 * enough. Once limit bytes are in, one more byte is asked for, only to tell a log of exactly that
 * size (whole) from a longer one (cut). Every read gives at least one byte or ends the loop, and
 * at most limit bytes are taken, so the loop ends. */
int rl_copy_log(rl_guard_next_fn next, void *from, rl_put_fn put, void *to, u8 *buffer, u32 cap, u32 limit, u32 *copied)
{
    u32 done = 0;
    if (copied != 0) {
        *copied = 0;
    }
    if (next == 0 || put == 0 || buffer == 0 || cap == 0 || copied == 0) {
        return RL_COPY_READ_FAILED;
    }
    for (;;) {
        u32 room = limit - done, got = 0;
        if (room == 0) {
            /* As much as may be kept: is there more? */
            if (!next(from, buffer, 1, &got)) {
                return RL_COPY_READ_FAILED;     /* everything up to the limit is in, but whether more follows is not known */
            }
            return got == 0 ? RL_COPY_WHOLE : RL_COPY_CUT;
        }
        if (room > cap) {
            room = cap;
        }
        if (!next(from, buffer, room, &got)) {
            return RL_COPY_READ_FAILED;
        }
        if (got == 0) {
            return RL_COPY_WHOLE;
        }
        if (got > room) {
            got = room;         /* never more than was asked for, whatever the reader says */
        }
        if (!put(to, buffer, got)) {
            return RL_COPY_PUT_FAILED;
        }
        done += got;
        *copied = done;
    }
}
