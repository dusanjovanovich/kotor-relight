/* libFuzzer target: rl_cfg_parse (native/loader/cfg.c). Whatever the bytes, the result is always
 * one the loader may act on: switches 0 or 1, a size from the list or none, the save fix 0, 1 or 2.
 * (Loader 12 reads no ui, uifonts or uirows: they are keys like any other it does not know.)
 * Built and run by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include "../loader/rl.h"

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    struct rl_cfg c;
    rl_cfg_parse((const char *)data, (u32)size, &c);
    if ((c.enabled & ~1) != 0 || (c.k1dc & ~1) != 0 || (c.memfix & ~1) != 0 || (c.hud & ~1) != 0) {
        __builtin_trap();   /* a switch that is neither on nor off */
    }
    if (!(c.width == 0 && c.height == 0) && !rl_size_allowed(c.width, c.height)) {
        __builtin_trap();   /* a size off the list */
    }
    if (c.savefix > 2) {
        __builtin_trap();   /* a save-fix mode that does not exist */
    }
    return 0;
}
