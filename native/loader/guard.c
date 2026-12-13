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

static int has_line(const char *text, u32 len, const char *line)
{
    u32 i, j;
    for (i = 0; i < len; i++) {
        if (i != 0 && text[i - 1] != '\n') {
            continue;
        }
        for (j = 0; line[j] != 0 && i + j < len && text[i + j] == line[j]; j++) {
        }
        if (line[j] == 0 && (i + j == len || text[i + j] == '\r' || text[i + j] == '\n')) {
            return 1;
        }
    }
    return 0;
}

int rl_guard(const char *previous_log, u32 len, u32 *strikes, int *ui_off)
{
    static const char mark[] = "strikes=";
    u32 before = 0, i, j;
    int died;

    /* The count is on the first line. */
    for (i = 0; i < len && previous_log[i] != '\n'; i++) {
        for (j = 0; mark[j] != 0 && i + j < len && previous_log[i + j] == mark[j]; j++) {
        }
        if (mark[j] == 0 && i + j < len && previous_log[i + j] >= '0' && previous_log[i + j] <= '9') {
            before = (u32)(previous_log[i + j] - '0');
            break;
        }
    }
    died = has_line(previous_log, len, "applying") && !has_line(previous_log, len, "healthy") && !has_line(previous_log, len, "exit");

    /* The interface scaler is the newest and riskiest part, so it is judged on its own and
     * more strictly: one start that dies after "applying ui" switches the scaler off, and it
     * stays off ("ui=off" on the first line carries that forward) until `relight install`
     * removes the log. Such a start is not held against the rest. */
    *ui_off = 0;
    for (i = 0; i + 5 < len && previous_log[i] != '\n'; i++) {
        if (previous_log[i] == 'u' && previous_log[i + 1] == 'i' && previous_log[i + 2] == '=' && previous_log[i + 3] == 'o'
            && previous_log[i + 4] == 'f' && previous_log[i + 5] == 'f') {
            *ui_off = 1;
        }
    }
    if (died && has_line(previous_log, len, "applying ui")) {
        *ui_off = 1;
        *strikes = before;
        return before >= 2;
    }
    if (died) {
        *strikes = before >= 8 ? 9 : before + 1;
        return 1;
    }
    if (has_line(previous_log, len, "healthy") || has_line(previous_log, len, "exit")) {
        /* The last start that applied something ended well: the slate is clean. */
        *strikes = has_line(previous_log, len, "applying") ? 0 : before;
    } else {
        *strikes = before;
    }
    return *strikes >= 2;
}
