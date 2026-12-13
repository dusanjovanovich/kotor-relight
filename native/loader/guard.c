/* The crash guard.
 *
 * The loader's log starts with "relight-loader 5 strikes=N ui=on|off". Before it changes anything
 * in the game, and before it loads Synchro's graphics fix (which changes the game by itself), it
 * writes "applying"; half a minute later, if the game is still running, "healthy"; and when the
 * game closes normally, "exit". (Loader 4 wrote "applying" only after the graphics fix had been
 * loaded and the wait for the game's code was over, so a crash in between was no strike: H-N1.)
 *
 * So the previous log tells how the previous start ended. "applying" with neither "healthy" nor
 * "exit" after it means the game died early with Relight's changes in. That is a strike.
 *
 *   one strike           apply nothing this time (the game runs as if Relight were not there)
 *   then a clean start   try again
 *   two in a row         stay off until `relight install` is run, which removes the log
 *
 * A crash after the first half minute is not caught by this.
 *
 * The interface scaler has its own, stricter rule: see rl_guard. */
#include "rl.h"

/* A log can be long (the interface scaler writes a line per panel), so it is read in pieces,
 * and a piece may end anywhere: in the middle of a line, even in the middle of a word, when
 * ReadFile returns less than was asked or a line is longer than the buffer (finding H-N20, found
 * by fuzzing). So the log is looked at one character at a time, and what matters is kept here as
 * the pieces go by:
 *   - the first line: its last nine characters, enough to see "strikes=N" and "ui=off" in it;
 *   - every line: its first characters up to a carriage return, compared with the words when the
 *     line ends (at a line feed, or at the end of the log in rl_guard_decide).
 * A word counts only as a whole line: "applying" followed by anything else is not "applying". */
#define LINE_KEEP 12    /* longer than the longest word ("applying ui") */

void rl_guard_begin(struct rl_guard_seen *seen)
{
    u32 i;
    seen->applying = 0;
    seen->applying_ui = 0;
    seen->healthy = 0;
    seen->exit = 0;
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
            /* The line has ended: is it one of the words? */
            seen->applying |= line_is(seen, "applying");
            seen->applying_ui |= line_is(seen, "applying ui");
            seen->healthy |= line_is(seen, "healthy");
            seen->exit |= line_is(seen, "exit");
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

int rl_guard_decide(const struct rl_guard_seen *seen, u32 *strikes, int *ui_off)
{
    u32 before = seen->strikes;
    /* The log's last line counts even without a line end after it. */
    int applying = seen->applying || line_is(seen, "applying");
    int applying_ui = seen->applying_ui || line_is(seen, "applying ui");
    int healthy = seen->healthy || line_is(seen, "healthy");
    int exited = seen->exit || line_is(seen, "exit");
    int died = applying && !healthy && !exited;

    /* The interface scaler is the newest and riskiest part, so it is judged on its own and
     * more strictly: one start that dies after "applying ui" switches the scaler off, and it
     * stays off ("ui=off" on the first line carries that forward) until `relight install`
     * removes the log. Such a start is not held against the rest. */
    *ui_off = seen->ui_off;
    if (died && applying_ui) {
        *ui_off = 1;
        *strikes = before;
        return before >= 2;
    }
    if (died) {
        *strikes = before >= 8 ? 9 : before + 1;
        return 1;
    }
    if (healthy || exited) {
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
