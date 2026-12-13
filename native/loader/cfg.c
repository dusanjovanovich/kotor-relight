/* relight.cfg, the loader's only setting file. The format is as small as it can be so that the
 * parser can be read in one sitting:
 *
 *     enabled=1
 *     k1dc=1
 *     memfix=1
 *     width=1920
 *     height=1200
 *
 * A switch is on only when its value is exactly "1". width and height are plain digits and only
 * count as a pair that is on the loader's list. Unknown keys, blank lines and lines starting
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

/* key=<digits>, at most five of them, then nothing but spaces or a carriage return.
 * Returns the number, or 0 for anything else. */
static u32 key_number(const char *line, u32 len, const char *key)
{
    u32 i = 0, digits = 0, value = 0;
    while (key[i] != 0) {
        if (i >= len || line[i] != key[i]) {
            return 0;
        }
        i++;
    }
    if (i >= len || line[i] != '=') {
        return 0;
    }
    for (i++; i < len && line[i] >= '0' && line[i] <= '9'; i++) {
        if (++digits > 5) {
            return 0;
        }
        value = value * 10 + (u32)(line[i] - '0');
    }
    for (; i < len; i++) {
        if (line[i] != ' ' && line[i] != '\r' && line[i] != '\t') {
            return 0;
        }
    }
    return digits == 0 ? 0 : value;
}

u32 rl_scale_for(u32 width, u32 height)
{
    if (!rl_size_allowed(width, height)) {
        return 0;
    }
    return width == 3840 ? 4 : 2;
}

int rl_size_allowed(u32 width, u32 height)
{
    return (width == 1920 && height == 1080) || (width == 1920 && height == 1200) || (width == 3840 && height == 2160);
}

void rl_cfg_parse(const char *text, u32 len, struct rl_cfg *out)
{
    u32 start = 0;
    out->enabled = 0;
    out->k1dc = 0;
    out->memfix = 0;
    out->width = 0;
    out->height = 0;
    out->ui = 0;
    out->uifonts = 0;
    out->uirows = 0;
    while (start < len) {
        u32 end = start;
        u32 n;
        while (end < len && text[end] != '\n') {
            end++;
        }
        n = end - start;
        if (key_is(text + start, n, "enabled")) {
            out->enabled = 1;
        } else if (key_is(text + start, n, "k1dc")) {
            out->k1dc = 1;
        } else if (key_is(text + start, n, "memfix")) {
            out->memfix = 1;
        } else if (key_is(text + start, n, "uifonts")) {
            out->uifonts = 1;
        } else if (key_is(text + start, n, "uirows")) {
            out->uirows = 1;
        } else if (n > 3 && text[start] == 'u' && text[start + 1] == 'i' && text[start + 2] == '=') {
            out->ui = key_number(text + start, n, "ui");
        } else if (n > 6 && text[start] == 'w') {
            out->width = key_number(text + start, n, "width");
        } else if (n > 7 && text[start] == 'h') {
            out->height = key_number(text + start, n, "height");
        }
        start = end + 1;
    }
    /* Half a size, or a size that is not on the list, is no size. */
    if (!rl_size_allowed(out->width, out->height)) {
        out->width = 0;
        out->height = 0;
    }
    /* The interface scale only counts when it is the one that goes with the size. */
    if (out->ui == 0 || out->ui != rl_scale_for(out->width, out->height)) {
        out->ui = 0;
        out->uifonts = 0;
        out->uirows = 0;
    }
}
