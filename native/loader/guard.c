/* The crash guard.
 *
 * The loader's log starts with "relight-loader 2 strikes=N". Before it changes anything in the
 * game it writes "applying"; half a minute later, if the game is still running, "healthy"; and
 * when the game closes normally, "exit".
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

/* A log can be long (the interface scaler writes a line per panel), so it is read in pieces.
 * What matters is collected here as the pieces go by. */
static int line_at(const char *text, u32 len, u32 i, const char *line)
{
    u32 j;
    for (j = 0; line[j] != 0 && i + j < len && text[i + j] == line[j]; j++) {
    }
    return line[j] == 0 && (i + j == len || text[i + j] == '\r' || text[i + j] == '\n');
}

void rl_guard_begin(struct rl_guard_seen *seen)
{
    seen->applying = 0;
    seen->applying_ui = 0;
    seen->healthy = 0;
    seen->exit = 0;
    seen->strikes = 0;
    seen->ui_off = 0;
    seen->first = 1;
    seen->mid_line = 0;
}

/* One piece of the log. Pieces must be cut at line ends, except possibly the last one
 * (rl_guard_whole_lines says how much of a buffer that is). */
void rl_guard_feed(struct rl_guard_seen *seen, const char *text, u32 len)
{
    static const char mark[] = "strikes=";
    u32 i, j;
    if (seen->first) {
        /* The counts are on the first line. */
        for (i = 0; i < len && text[i] != '\n'; i++) {
            for (j = 0; mark[j] != 0 && i + j < len && text[i + j] == mark[j]; j++) {
            }
            if (mark[j] == 0 && i + j < len && text[i + j] >= '0' && text[i + j] <= '9') {
                seen->strikes = (u32)(text[i + j] - '0');
            }
            if (i + 5 < len && text[i] == 'u' && text[i + 1] == 'i' && text[i + 2] == '=' && text[i + 3] == 'o'
                && text[i + 4] == 'f' && text[i + 5] == 'f') {
                seen->ui_off = 1;
            }
        }
        seen->first = 0;
    }
    for (i = 0; i < len; i++) {
        int line_start = i == 0 ? !seen->mid_line : text[i - 1] == '\n';
        if (!line_start) {
            continue;
        }
        seen->applying |= line_at(text, len, i, "applying");
        seen->applying_ui |= line_at(text, len, i, "applying ui");
        seen->healthy |= line_at(text, len, i, "healthy");
        seen->exit |= line_at(text, len, i, "exit");
    }
    seen->mid_line = len != 0 && text[len - 1] != '\n';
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
    int died = seen->applying && !seen->healthy && !seen->exit;

    /* The interface scaler is the newest and riskiest part, so it is judged on its own and
     * more strictly: one start that dies after "applying ui" switches the scaler off, and it
     * stays off ("ui=off" on the first line carries that forward) until `relight install`
     * removes the log. Such a start is not held against the rest. */
    *ui_off = seen->ui_off;
    if (died && seen->applying_ui) {
        *ui_off = 1;
        *strikes = before;
        return before >= 2;
    }
    if (died) {
        *strikes = before >= 8 ? 9 : before + 1;
        return 1;
    }
    if (seen->healthy || seen->exit) {
        /* The last start that applied something ended well: the slate is clean. */
        *strikes = seen->applying ? 0 : before;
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
