/* relight.cfg, the loader's only setting file. The format is as small as it can be so that the
 * parser can be read in one sitting:
 *
 *     enabled=1
 *     k1dc=1
 *     memfix=1
 *     width=1920
 *     height=1200
 *
 * One "key=value" to a line. A switch is on only when its value is exactly "1". Numbers are
 * plain digits, at most five. The last line for a key counts. width and height only count as
 * a pair that is on the loader's list. Lines with a key the loader does not know, or with no
 * '=', are ignored; so are spaces, tabs and a carriage return at the end of a line, and a
 * byte-order mark at the start of the file. A missing file never reaches this code.
 *
 * The tool reads this file too (src/Relight.Core/Changes/LoaderConfig.cs). The two must agree:
 * the cases in tests/contract/cfg are run against both. */
#include "rl.h"

/* Does the key of a line (the len bytes before its '=') equal this name exactly? */
static int key_is(const char *key, u32 len, const char *name)
{
    u32 i = 0;
    while (name[i] != 0) {
        if (i >= len || key[i] != name[i]) {
            return 0;
        }
        i++;
    }
    return i == len;
}

/* A switch is on for exactly "1". */
static int value_on(const char *value, u32 len)
{
    return len == 1 && value[0] == '1';
}

/* Plain digits, at most five of them; anything else is 0. */
static u32 value_number(const char *value, u32 len)
{
    u32 i, number = 0;
    if (len == 0 || len > 5) {
        return 0;
    }
    for (i = 0; i < len; i++) {
        if (value[i] < '0' || value[i] > '9') {
            return 0;
        }
        number = number * 10 + (u32)(value[i] - '0');
    }
    return number;
}

u32 rl_scale_for(u32 width, u32 height)
{
    if (!rl_size_allowed(width, height)) {
        return 0;
    }
    /* One whole number for every panel, from the census of the game's panels (ADR 0019): the
     * largest, the 800x600 main menu and HUD, must fit enlarged. x2 at 2560x1440 and 2560x1600, x3 at
     * 3840x2160. 1920x1200 would fit x2 only if the game centres the main menu by its own size,
     * which observe mode has to show first; the other sizes are too small for x2. */
    if (width == 3840) {
        return 3;
    }
    return width == 2560 ? 2 : 0;
}

int rl_size_allowed(u32 width, u32 height)
{
    return (width == 1600 && height == 900) || (width == 1680 && height == 1050)
        || (width == 1920 && height == 1080) || (width == 1920 && height == 1200)
        || (width == 2560 && height == 1440) || (width == 2560 && height == 1600)
        || (width == 3840 && height == 2160);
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
    out->savefix = 0;
    out->hud = 0;
    /* A byte-order mark that an editor may have put in front. */
    if (len >= 3 && (u8)text[0] == 0xEF && (u8)text[1] == 0xBB && (u8)text[2] == 0xBF) {
        start = 3;
    }
    while (start < len) {
        u32 end = start, stop, equals;
        const char *key, *value;
        u32 key_len, value_len;
        while (end < len && text[end] != '\n') {
            end++;
        }
        /* The line without what follows it: carriage return, spaces, tabs. */
        stop = end;
        while (stop > start && (text[stop - 1] == '\r' || text[stop - 1] == ' ' || text[stop - 1] == '\t')) {
            stop--;
        }
        equals = start;
        while (equals < stop && text[equals] != '=') {
            equals++;
        }
        if (equals < stop) {
            key = text + start;
            key_len = equals - start;
            value = text + equals + 1;
            value_len = stop - equals - 1;
            /* The last line for a key is the one that counts. A line whose key is not one of
             * these, or that has no '=', is ignored. */
            if (key_is(key, key_len, "enabled")) {
                out->enabled = value_on(value, value_len);
            } else if (key_is(key, key_len, "k1dc")) {
                out->k1dc = value_on(value, value_len);
            } else if (key_is(key, key_len, "memfix")) {
                out->memfix = value_on(value, value_len);
            } else if (key_is(key, key_len, "uifonts")) {
                out->uifonts = value_on(value, value_len);
            } else if (key_is(key, key_len, "uirows")) {
                out->uirows = value_on(value, value_len);
            } else if (key_is(key, key_len, "ui")) {
                out->ui = value_number(value, value_len);
            } else if (key_is(key, key_len, "width")) {
                out->width = value_number(value, value_len);
            } else if (key_is(key, key_len, "height")) {
                out->height = value_number(value, value_len);
            } else if (key_is(key, key_len, "hud")) {
                out->hud = value_on(value, value_len);
            } else if (key_is(key, key_len, "savefix")) {
                out->savefix = value_number(value, value_len);
            }
        }
        start = end + 1;
    }
    /* The save fix has two modes and nothing else: 1 frees, 2 only observes. */
    if (out->savefix != 1 && out->savefix != 2) {
        out->savefix = 0;
    }
    /* Half a size, or a size that is not on the list, is no size. */
    if (!rl_size_allowed(out->width, out->height)) {
        out->width = 0;
        out->height = 0;
    }
    /* The interface (ADR 0019): 1 only observes, at any widescreen size, and enlarges nothing;
     * 2 or 3 only when it is the factor that goes with the size, and with the HUD pinned (the
     * scaler enlarges the HUD, and pinning is what puts it on the screen's edges). */
    if (out->ui == 1 && out->width != 0) {
        out->uifonts = 0;
        out->uirows = 0;
    } else if (out->ui < 2 || out->ui != rl_scale_for(out->width, out->height) || !out->hud) {
        out->ui = 0;
        out->uifonts = 0;
        out->uirows = 0;
    }
}

/* ---- The game's own settings file (swkotor.ini), as far as the loader needs it.
 *
 * Finds Width and Height in the [Graphics Options] section the way Windows' own ini reader
 * (which the game uses) does: section and key names without regard to case, spaces or tabs
 * allowed around the '=', the first section of that name and the first line for each key. */
static int same_word(const char *text, u32 len, const char *lower)
{
    u32 i;
    for (i = 0; lower[i] != 0; i++) {
        char c;
        if (i >= len) {
            return 0;
        }
        c = text[i];
        if (c >= 'A' && c <= 'Z') {
            c = (char)(c + ('a' - 'A'));
        }
        if (c != lower[i]) {
            return 0;
        }
    }
    return i == len;
}

void rl_ini_size(const char *text, u32 len, u32 *width, u32 *height)
{
    u32 start = 0;
    int in_section = 0, seen_section = 0, have_width = 0, have_height = 0;
    *width = 0;
    *height = 0;
    if (len >= 3 && (u8)text[0] == 0xEF && (u8)text[1] == 0xBB && (u8)text[2] == 0xBF) {
        start = 3;
    }
    while (start < len) {
        u32 end = start, a, b, e;
        while (end < len && text[end] != '\n') {
            end++;
        }
        a = start;
        b = end;
        while (a < b && (text[a] == ' ' || text[a] == '\t')) {
            a++;
        }
        while (b > a && (text[b - 1] == '\r' || text[b - 1] == ' ' || text[b - 1] == '\t')) {
            b--;
        }
        if (a < b && text[a] == '[') {
            u32 close = a + 1;
            while (close < b && text[close] != ']') {
                close++;
            }
            if (in_section) {
                return;     /* the section has ended: only the first one counts */
            }
            {
                u32 n0 = a + 1, n1 = close;
                while (n0 < n1 && (text[n0] == ' ' || text[n0] == '\t')) {
                    n0++;
                }
                while (n1 > n0 && (text[n1 - 1] == ' ' || text[n1 - 1] == '\t')) {
                    n1--;
                }
                in_section = !seen_section && close < b && same_word(text + n0, n1 - n0, "graphics options");
            }
            seen_section |= in_section;
        } else if (in_section) {
            e = a;
            while (e < b && text[e] != '=') {
                e++;
            }
            if (e < b) {
                u32 key_end = e, v = e + 1, digits = 0, value = 0;
                u32 *into = 0;
                while (key_end > a && (text[key_end - 1] == ' ' || text[key_end - 1] == '\t')) {
                    key_end--;
                }
                if (!have_width && same_word(text + a, key_end - a, "width")) {
                    into = width;
                    have_width = 1;
                } else if (!have_height && same_word(text + a, key_end - a, "height")) {
                    into = height;
                    have_height = 1;
                }
                if (into != 0) {
                    while (v < b && (text[v] == ' ' || text[v] == '\t')) {
                        v++;
                    }
                    while (v < b && text[v] >= '0' && text[v] <= '9' && digits < 6) {
                        value = value * 10 + (u32)(text[v] - '0');
                        v++;
                        digits++;
                    }
                    *into = digits == 0 || digits > 5 ? 0 : value;
                }
            }
        }
        start = end + 1;
    }
}
