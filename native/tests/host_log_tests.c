/* Unit tests for the loader's log writer (native/loader/log.c) on the build machine: its size
 * budget (finding H-T27), a write that fails, the numbers it formats and the paths it builds.
 * log.c is one of the loader's Windows files; here it is compiled as it is, with a pretend
 * WriteFile and GetModuleFileNameW and the few variables of loader.c it uses. Built and run by
 * eng/native.ps1 next to host_tests.c. */
#include <stdio.h>
#include <string.h>
#include "../loader/loader.h"

static int failures;
#define CHECK(what, cond) do { if (!(cond)) { printf("  FAIL %s (line %d)\n", what, __LINE__); failures++; } } while (0)

/* ---- what log.c takes from loader.c */
HANDLE self_module;
HANDLE log_file = INVALID_HANDLE_VALUE;
WCHAR game_dir[PATH_MAX_CHARS];
u32 game_dir_len;
WCHAR path_buffer[PATH_MAX_CHARS + 80];

/* ---- a pretend file: counts what arrives and keeps its last bytes */
static char written[256];
static u32 written_len;
static unsigned long long total;
static u32 writes;
static int write_fails, write_short;
static HANDLE handle_seen;

BOOL WINAPI WriteFile(HANDLE file, const void *buffer, DWORD count, DWORD *done, void *overlapped)
{
    (void)overlapped;
    handle_seen = file;
    writes++;
    if (write_fails) {
        return 0;
    }
    if (write_short && count != 0) {
        count--;
    }
    total += count;
    if (count < sizeof written) {
        if (written_len + count >= sizeof written) {
            written_len = 0;
        }
        memcpy(written + written_len, buffer, count);
        written_len += (u32)count;
        written[written_len] = 0;
    }
    *done = count;
    return 1;
}

static const WCHAR *module_path;
static u32 module_path_len;

DWORD WINAPI GetModuleFileNameW(HANDLE module, WCHAR *buffer, DWORD size)
{
    u32 i;
    (void)module;
    for (i = 0; i < module_path_len && i + 1 < size; i++) {
        buffer[i] = module_path[i];
    }
    buffer[i] = 0;
    return i;
}

static void fresh(void)
{
    written_len = 0;
    written[0] = 0;
}

static const char *said(void)
{
    return written;
}

static int same_w(const WCHAR *a, const char *b)
{
    u32 i;
    for (i = 0; b[i] != 0; i++) {
        if (a[i] != (WCHAR)(unsigned char)b[i]) {
            return 0;
        }
    }
    return a[i] == 0;
}

static void widen(WCHAR *to, const char *from)
{
    u32 i;
    for (i = 0; from[i] != 0; i++) {
        to[i] = (WCHAR)(unsigned char)from[i];
    }
    to[i] = 0;
}

#define BUDGET (512u * 1024u)   /* LOG_BUDGET in log.c, written again here on purpose */

int main(void)
{
    static char line[1025];
    static WCHAR wide[PATH_MAX_CHARS + 200];
    u32 i;

    /* No log file: nothing is written, nothing counted. */
    log_text("lost\r\n");
    CHECK("without a log file nothing is written", writes == 0 && total == 0 && log_has_room() && !log_broken());

    log_file = (HANDLE)(size_t)0x1234;
    fresh();
    log_text("relight-loader 10 strikes=0 ui=on\r\n");
    CHECK("a line reaches the file as it is, on the log's handle", strcmp(said(), "relight-loader 10 strikes=0 ui=on\r\n") == 0 && handle_seen == log_file && total == 35);
    CHECK("an empty text is no trouble", (log_text(""), !log_broken()) && total == 35);

    /* The numbers. */
    fresh(); log_number(0); CHECK("number 0", strcmp(said(), "0") == 0);
    fresh(); log_number(4294967295u); CHECK("the largest number", strcmp(said(), "4294967295") == 0);
    fresh(); log_number(1000); CHECK("number 1000", strcmp(said(), "1000") == 0);
    fresh(); log_hex(0x006FB7B2u, 8); CHECK("an address", strcmp(said(), "006FB7B2") == 0);
    fresh(); log_hex(0xAB, 2); CHECK("a byte", strcmp(said(), "AB") == 0);
    fresh(); log_hex(0x12345678u, 99); CHECK("more digits than there are: eight", strcmp(said(), "12345678") == 0);
    fresh(); log_hex(0x12345678u, -3); CHECK("fewer than none: none", strcmp(said(), "") == 0);
    fresh(); log_bytes((const u8 *)"\x8B\x4E\x04", 3); CHECK("bytes", strcmp(said(), "8B 4E 04") == 0);
    fresh(); log_bytes((const u8 *)"", 0); CHECK("no bytes", strcmp(said(), "") == 0);
    fresh(); log_size(1920, 1200); CHECK("a size", strcmp(said(), "1920x1200") == 0);

    /* The size budget (H-T27): lines that repeat are written only while the log is below 512 KB;
     * log_has_room is the question their writers ask. Filled here to one byte below the limit. */
    memset(line, 'x', 1024);
    line[1024] = 0;
    while (total + 1024 < BUDGET) {
        log_text(line);
    }
    line[BUDGET - 1 - (u32)total] = 0;
    log_text(line);
    CHECK("one byte below the budget: still room", total == BUDGET - 1 && log_has_room());
    log_text("y");
    CHECK("at the budget: no room", total == BUDGET && !log_has_room());
    fresh();
    log_text("healthy\r\n");
    log_text("\r\nexit t=");
    log_number(90000);
    log_text("\r\n");
    CHECK("past the budget the lines the crash guard needs are still written", strcmp(said(), "healthy\r\n\r\nexit t=90000\r\n") == 0 && total == BUDGET + 25);
    CHECK("... and there is still no room for the others", !log_has_room() && !log_broken());

    /* A write that fails, or writes less than asked (a full disk): the log is broken for good. */
    write_short = 1;
    log_text("cut");
    CHECK("a short write breaks the log", log_broken());
    write_short = 0;
    log_text("fine");
    CHECK("... and it stays broken", log_broken());
    write_fails = 1;
    i = writes;
    log_text("gone");
    CHECK("a failed write is tried once and noted", writes == i + 1 && log_broken() && !log_has_room());
    write_fails = 0;

    /* The paths: the game's folder is this DLL's own, and nothing longer than the buffer is built. */
    widen(wide, "C:\\Games\\swkotor\\binkw32.dll");
    module_path = wide;
    module_path_len = 28;
    CHECK("the game's folder is found, with its last backslash", find_game_dir() && game_dir_len == 17 && same_w(game_dir, "C:\\Games\\swkotor\\"));
    {
        static const WCHAR relative[] = { 'r', 'e', 'l', 'i', 'g', 'h', 't', '\\', 'r', 'e', 'l', 'i', 'g', 'h', 't', '.', 'l', 'o', 'g', 0 };
        const WCHAR *path = path_to(relative);
        CHECK("a path in it", path == path_buffer && same_w(path, "C:\\Games\\swkotor\\relight\\relight.log"));
    }
    widen(wide, "binkw32.dll");
    module_path_len = 11;
    CHECK("a module path without a folder: none", !find_game_dir());
    module_path_len = 0;
    CHECK("no module path: none", !find_game_dir());
    for (i = 0; i < PATH_MAX_CHARS + 100; i++) {
        wide[i] = 'a';
    }
    wide[2] = '\\';
    module_path_len = PATH_MAX_CHARS + 100;
    CHECK("a module path as long as the buffer: none (it may have been cut)", !find_game_dir());
    module_path_len = PATH_MAX_CHARS - 2;
    wide[PATH_MAX_CHARS - 10] = '\\';
    CHECK("the longest folder that is taken", find_game_dir() && game_dir_len == PATH_MAX_CHARS - 9);
    {
        static WCHAR relative[100];
        for (i = 0; i < 99; i++) {
            relative[i] = 'r';
        }
        relative[99] = 0;
        CHECK("a path that would not fit the buffer is not built", path_to(relative) == 0);
        relative[PATH_MAX_CHARS + 80 - game_dir_len] = 0;
        CHECK("nor one whose ending zero would not fit", path_to(relative) == 0);
        relative[PATH_MAX_CHARS + 80 - game_dir_len - 1] = 0;
        CHECK("one that just fits is", path_to(relative) == path_buffer && path_buffer[PATH_MAX_CHARS + 80 - 1] == 0 && path_buffer[PATH_MAX_CHARS + 80 - 2] == 'r');
    }
    game_dir_len = 0;
    CHECK("no game folder: no path", path_to(wide) == 0);

    printf(failures == 0 ? "native log tests: all passed\n" : "native log tests: %d FAILED\n", failures);
    return failures == 0 ? 0 : 1;
}
