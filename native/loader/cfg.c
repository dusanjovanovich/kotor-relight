/* relight.cfg, the loader's only setting file. The format is as small as it can be so that the
 * parser can be read in one sitting:
 *
 *     enabled=1
 *     k1dc=1
 *     memfix=1
 *
 * A key is on only when its value is exactly "1". Unknown keys, blank lines and lines starting
 * with '#' are ignored. A missing file never reaches this code: the loader treats it as "off". */
#include "rl.h"

static int key_is(const char *line, u32 len, const char *key)
{
    u32 i = 0;
    while (key[i] != 0) {
        if (i >= len || line[i] != key[i]) {
            return 0;
        }
        i++;
    }
    /* After the key: "=1" and then nothing but spaces or a carriage return. */
    if (i + 1 >= len || line[i] != '=' || line[i + 1] != '1') {
        return 0;
    }
    for (i += 2; i < len; i++) {
        if (line[i] != ' ' && line[i] != '\r' && line[i] != '\t') {
            return 0;
        }
    }
    return 1;
}

void rl_cfg_parse(const char *text, u32 len, struct rl_cfg *out)
{
    u32 start = 0;
    out->enabled = 0;
    out->k1dc = 0;
    out->memfix = 0;
    while (start < len) {
        u32 end = start;
        while (end < len && text[end] != '\n') {
            end++;
        }
        if (key_is(text + start, end - start, "enabled")) {
            out->enabled = 1;
        } else if (key_is(text + start, end - start, "k1dc")) {
            out->k1dc = 1;
        } else if (key_is(text + start, end - start, "memfix")) {
            out->memfix = 1;
        }
        start = end + 1;
    }
}
