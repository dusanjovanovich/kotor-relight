/* Unit tests for the test loaders' log fault (native/loader/log.c, the part built only with
 * RELIGHT_TEST_PIN; the shipped binkw32.dll has none of it). log.c is compiled here as the test
 * loaders compile it, with a pretend WriteFile and CreateFileW. The fault is asked about once per
 * process, so eng/native.ps1 runs this three times: "present" (relight\test-log-fault is there: the
 * writes after the first line fail), "first" (relight\test-log-fault-first is there: the first line
 * fails too) and "absent" (neither). */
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

/* ---- a pretend log file: keeps what arrives */
static char written[512];
static u32 written_len;

BOOL WINAPI WriteFile(HANDLE file, const void *buffer, DWORD count, DWORD *done, void *overlapped)
{
    (void)file;
    (void)overlapped;
    if (written_len + count < sizeof written) {
        memcpy(written + written_len, buffer, count);
        written_len += (u32)count;
        written[written_len] = 0;
    }
    *done = count;
    return 1;
}

DWORD WINAPI GetModuleFileNameW(HANDLE module, WCHAR *buffer, DWORD size)
{
    (void)module;
    (void)buffer;
    (void)size;
    return 0;
}

/* ---- the pretend fault files: asked about by their full paths */
static const char *fault_file;  /* the one that is there, or 0 */
static u32 opens, closes;
static char opened[2][PATH_MAX_CHARS + 32];

HANDLE WINAPI CreateFileW(const WCHAR *path, DWORD access, DWORD share, void *security, DWORD creation, DWORD flags, HANDLE template_file)
{
    char *name = opened[opens < 2 ? opens : 1];
    u32 i;
    (void)share;
    (void)security;
    (void)flags;
    (void)template_file;
    opens++;
    for (i = 0; path[i] != 0 && i + 1 < sizeof opened[0]; i++) {
        name[i] = (char)path[i];
    }
    name[i] = 0;
    if (access != GENERIC_READ || creation != OPEN_EXISTING || fault_file == 0 || strcmp(name, fault_file) != 0) {
        return INVALID_HANDLE_VALUE;
    }
    return (HANDLE)(size_t)0x5678;
}

BOOL WINAPI CloseHandle(HANDLE handle)
{
    closes += handle == (HANDLE)(size_t)0x5678;
    return 1;
}

int main(int argc, char **argv)
{
    static const char folder[] = "C:\\Games\\swkotor\\";
    static const char after_path[] = "C:\\Games\\swkotor\\relight\\test-log-fault";
    static const char first_path[] = "C:\\Games\\swkotor\\relight\\test-log-fault-first";
    int present, first;
    u32 i;
    if (argc != 2 || (strcmp(argv[1], "present") != 0 && strcmp(argv[1], "first") != 0 && strcmp(argv[1], "absent") != 0)) {
        printf("usage: host_log_fault_tests present|first|absent\n");
        return 2;
    }
    present = strcmp(argv[1], "present") == 0;
    first = strcmp(argv[1], "first") == 0;
    fault_file = present ? after_path : first ? first_path : 0;
    for (i = 0; folder[i] != 0; i++) {
        game_dir[i] = (WCHAR)(unsigned char)folder[i];
    }
    game_dir_len = i;
    log_file = (HANDLE)(size_t)0x1234;

    /* The first line, written in pieces as the loader writes it: the fault file is not asked
     * about before the line is complete, and the line is never counted as failed. */
    log_text("");
    log_text("relight-loader 12 strikes=");
    log_number(0);
    CHECK("not asked about for an empty text or in the middle of the first line", opens == 0 && !log_broken());
    log_text(" ui=on\r\n");
    CHECK("asked about once the first line is complete, by full paths next to the log: -first, then the other unless -first is there",
        strcmp(opened[0], first_path) == 0 && (first ? opens == 1 : opens == 2 && strcmp(opened[1], after_path) == 0));
    CHECK(first ? "with -first the first line counts as failed" : "otherwise the first line is never broken by the fault", log_broken() == first);
    CHECK("the fault file is closed again when it was opened", closes == (present || first ? 1u : 0u));
    CHECK("the first line reaches the file all the same", strcmp(written, "relight-loader 12 strikes=0 ui=on\r\n") == 0);

    log_text("applying t=");
    log_number(16);
    log_text("\r\n");
    CHECK("the next lines still reach the file", strcmp(written, "relight-loader 12 strikes=0 ui=on\r\napplying t=16\r\n") == 0);
    CHECK(present || first ? "with a fault file they count as failed" : "without one they do not", log_broken() == (present || first));
    log_text("done\r\n");
    CHECK("the fault files are asked about only once", opens == (first ? 1u : 2u));

    if (failures == 0) {
        printf("native log fault tests (%s): all passed\n", argv[1]);
    } else {
        printf("native log fault tests (%s): %d FAILED\n", argv[1], failures);
    }
    return failures == 0 ? 0 : 1;
}
