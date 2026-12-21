/* The loader's log (relight\relight.log) and the paths it builds from its own location.
 * One writer at a time: see the rules at the top of loader.c. */
#include "loader.h"

/* ------------------------------------------------------------------ logging */

/* The next start reads this whole log under the loader lock (crash_guard in loader.c), and the
 * lines it looks for, "healthy" and "exit", come late. So the log must stay small however long
 * the game runs: lines that repeat (the layout notes, the save fix's counts) are written
 * only while the log is below this size; the lines the crash guard needs are always written
 * (finding H-N7: cap the writer, never the reader). */
#define LOG_BUDGET (512u * 1024u)
static u32 log_length;
static int log_failed;

#ifdef RELIGHT_TEST_PIN
/* The test loaders only (eng/native.ps1 compiles this file twice; the shipped binkw32.dll is built
 * without it, and native/LOADER.lock proves that). Two fault files next to the log make writes count
 * as failed, although they still reach the file, as on a disk that fills up just then:
 *   relight\test-log-fault        every write after the log's first line. eng/loader-run.ps1 uses it
 *                                 to see the loader's second question to log_broken, after the
 *                                 "applying" line (CR-LOW 2, M11);
 *   relight\test-log-fault-first  the first line too: the loader's first question to log_broken,
 *                                 before anything is done (open item 1.4, M15).
 * They are asked about once, when the first line is complete ("-first" before the other), with a
 * path of their own: path_buffer may be in use by the caller. */
static int log_fault;       /* 0: not asked yet; 1: no fault file; 2: every write from here on fails */
static WCHAR log_fault_path[PATH_MAX_CHARS + 32];

static int log_fault_file(const char *name, u32 size)
{
    HANDLE file;
    u32 i, n = 0;
    if (game_dir_len == 0 || game_dir_len + size > PATH_MAX_CHARS + 32) {
        return 0;
    }
    for (i = 0; i < game_dir_len; i++) {
        log_fault_path[n++] = game_dir[i];
    }
    for (i = 0; i < size; i++) {
        log_fault_path[n++] = (WCHAR)(u8)name[i];   /* the ending zero included */
    }
    file = CreateFileW(log_fault_path, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if (file == INVALID_HANDLE_VALUE) {
        return 0;
    }
    CloseHandle(file);
    return 1;
}
#endif

void log_text(const char *text)
{
    DWORD done;
    u32 len = 0;
    if (log_file == INVALID_HANDLE_VALUE) {
        return;
    }
    while (text[len] != 0) {
        len++;
    }
    done = 0;
    if (!WriteFile(log_file, text, len, &done, 0) || done != len) {
        log_failed = 1;     /* a full disk, a handle gone bad: see log_broken */
    }
#ifdef RELIGHT_TEST_PIN
    if (log_fault == 2) {
        log_failed = 1;
    } else if (log_fault == 0 && len != 0 && text[len - 1] == '\n') {
        /* The first line is complete. */
        static const char first[] = "relight\\test-log-fault-first";
        static const char after[] = "relight\\test-log-fault";
        if (log_fault_file(first, sizeof first)) {
            log_fault = 2;
            log_failed = 1;     /* the first line itself counts as failed */
        } else {
            log_fault = log_fault_file(after, sizeof after) ? 2 : 1;
        }
    }
#endif
    log_length += len;
}

/* Has any line not reached the file? The loader asks twice, both times before it changes anything:
 * after the log's first line, and again after the "applying" line that the crash guard counts on.
 * A log that cannot be written leaves the next start's crash guard blind, so then nothing is
 * applied, as when the log could not be created (formal C review, M6). */
int log_broken(void)
{
    return log_failed;
}

int log_has_room(void)
{
    return log_length < LOG_BUDGET;
}

void log_number(u32 value)
{
    char digits[12];
    int at = 11;
    digits[at] = 0;
    do {
        digits[--at] = (char)('0' + value % 10);
        value /= 10;
    } while (value != 0);
    log_text(digits + at);
}

void log_hex(u32 value, int nibbles)
{
    static const char table[] = "0123456789ABCDEF";
    char out[9];
    int i;
    if (nibbles < 0) {
        nibbles = 0;
    }
    if (nibbles > 8) {
        nibbles = 8;        /* the buffer holds eight digits; every caller asks for two or eight */
    }
    for (i = 0; i < nibbles; i++) {
        out[i] = table[(value >> ((nibbles - 1 - i) * 4)) & 15];
    }
    out[nibbles] = 0;
    log_text(out);
}

void log_bytes(const u8 *bytes, u32 len)
{
    u32 i;
    for (i = 0; i < len; i++) {
        log_hex(bytes[i], 2);
        if (i + 1 < len) {
            log_text(" ");
        }
    }
}

void log_size(u32 width, u32 height)
{
    log_number(width);
    log_text("x");
    log_number(height);
}

/* ------------------------------------------------------------------ paths */

/* Fills path_buffer with <game folder>\<relative>. Returns 0 if it would not fit. */
const WCHAR *path_to(const WCHAR *relative)
{
    u32 i, n = 0;
    while (relative[n] != 0) {
        n++;
    }
    if (game_dir_len == 0 || game_dir_len + n + 1 > PATH_MAX_CHARS + 80) {
        return 0;
    }
    for (i = 0; i < game_dir_len; i++) {
        path_buffer[i] = game_dir[i];
    }
    for (i = 0; i <= n; i++) {
        path_buffer[game_dir_len + i] = relative[i];
    }
    return path_buffer;
}

int find_game_dir(void)
{
    u32 n = GetModuleFileNameW(self_module, game_dir, PATH_MAX_CHARS);
    if (n == 0 || n >= PATH_MAX_CHARS - 1) {
        return 0;
    }
    while (n > 0 && game_dir[n - 1] != '\\' && game_dir[n - 1] != '/') {
        n--;
    }
    game_dir[n] = 0;
    game_dir_len = n;
    return n > 0;
}
