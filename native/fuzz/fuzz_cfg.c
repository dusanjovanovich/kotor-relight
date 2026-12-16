/* libFuzzer target: rl_cfg_parse (native/loader/cfg.c). Whatever the bytes, the result is always
 * one the loader may act on: switches 0 or 1, a size from the list or none, a scale only with the
 * size it goes with, the save fix 0, 1 or 2. Built and run by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include "../loader/rl.h"

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    struct rl_cfg c;
    rl_cfg_parse((const char *)data, (u32)size, &c);
    if ((c.enabled & ~1) != 0 || (c.k1dc & ~1) != 0 || (c.memfix & ~1) != 0 || (c.uifonts & ~1) != 0 || (c.uirows & ~1) != 0 || (c.hud & ~1) != 0) {
        __builtin_trap();   /* a switch that is neither on nor off */
    }
    if (!(c.width == 0 && c.height == 0) && !rl_size_allowed(c.width, c.height)) {
        __builtin_trap();   /* a size off the list */
    }
    if (c.ui != 0 && !(c.ui == 1 && c.width != 0) && (c.ui != rl_scale_for(c.width, c.height) || !c.hud)) {
        __builtin_trap();   /* a scale that does not go with the size */
    }
    if (c.ui < 2 && (c.uifonts || c.uirows)) {
        __builtin_trap();   /* parts of the scaler without the scaler (observe enlarges nothing) */
    }
    if (c.savefix > 2) {
        __builtin_trap();   /* a save-fix mode that does not exist */
    }
    return 0;
}
