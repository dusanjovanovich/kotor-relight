/* The diagnostic variant only (native/diag/README.md). Compiles to nothing in the shipped loader. */
#include "loader.h"

#ifdef RELIGHT_DIAG
/* ------------------------------------------------------------------ diagnostic build only
 *
 * NOT part of the loader that ships. eng/native.ps1 builds this variant separately and checks
 * that the shipped DLL does not contain it. See native/diag/README.md.
 *
 * Question it helps answer: is it safe to free the buffer that the game seems to forget in
 * CERFFile::WriteResource (0x005DDBC0..0x005DDF30) when it saves? To judge, one has to read
 * that function, the two "free" routines, and the code around every place that calls it. The
 * code only exists unwrapped in the running game, so this build writes those few pieces, as
 * text, to relight\diag-saveleak.txt in the game folder, for the tester to send back. */
static HANDLE diag_file = INVALID_HANDLE_VALUE;

static void diag_text(const char *text)
{
    DWORD done;
    u32 len = 0;
    while (text[len] != 0) {
        len++;
    }
    WriteFile(diag_file, text, len, &done, 0);
}

static void diag_region(const char *what, u32 va, u32 len)
{
    static const char hex[] = "0123456789ABCDEF";
    char line[16 * 3 + 16];
    u32 i;
    diag_text("\r\n# ");
    diag_text(what);
    diag_text("\r\n");
    if (!readable(va, len)) {
        diag_text("(not readable)\r\n");
        return;
    }
    for (i = 0; i < len; i += 16) {
        u32 n, at = 0, a = va + i;
        int shift;
        for (shift = 28; shift >= 0; shift -= 4) {
            line[at++] = hex[(a >> shift) & 15];
        }
        line[at++] = ':';
        for (n = 0; n < 16 && i + n < len; n++) {
            u8 b = *(const u8 *)(va + i + n);
            line[at++] = ' ';
            line[at++] = hex[b >> 4];
            line[at++] = hex[b & 15];
        }
        line[at++] = '\r';
        line[at++] = '\n';
        line[at] = 0;
        diag_text(line);
    }
}

void diag_dump(void)
{
    const u32 function = 0x005DDBC0;
    const WCHAR *path = path_to(L"relight\\diag-saveleak.txt");
    u32 at, good, callers = 0;
    if (path == 0) {
        return;
    }
    diag_file = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, 0, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, 0);
    if (diag_file == INVALID_HANDLE_VALUE) {
        return;
    }
    diag_text("relight diagnostic 1: save-leak question. Bytes of the running game, for analysis only.\r\n");
    diag_region("CERFFile::WriteResource 0x005DDBC0..0x005DDF30", function, 0x370);
    diag_region("free routine A 0x006FB7B2", 0x006FB7B2, 0x80);
    diag_region("free routine B 0x006FA390", 0x006FA390, 0x80);
    /* Every direct call to the function: E8 followed by the distance to it. Each page is asked
     * about before it is read, as rl_save_callers does in the shipped loader (H-C36; M8/N-DIAG):
     * bytes below good are on pages known to be readable. */
    at = code_start;
    good = code_start;
    while (at + 5 <= code_end && callers < 16) {
        const u8 *p;
        if (good < at + 5) {
            u32 page_end = (good | 0xFFFu) + 1;
            if (page_end <= good) {
                break;              /* the top of the address space */
            }
            if (!readable(good, page_end - good)) {
                at = page_end;      /* nothing on this page, and nothing that reaches into it */
            }
            good = page_end;
            continue;
        }
        p = (const u8 *)at;
        if (p[0] == 0xE8 && at + 5 + read32(p + 1) == function) {
            diag_region("around a call to WriteResource", at >= code_start + 0x100 ? at - 0x100 : code_start, 0x200);
            callers++;
        }
        at++;
    }
    diag_text("\r\n# end\r\n");
    CloseHandle(diag_file);
    log_text("diag: wrote relight\\diag-saveleak.txt\r\n");
}
#endif
