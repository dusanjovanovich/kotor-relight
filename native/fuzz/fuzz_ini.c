/* libFuzzer target: rl_ini_size (native/loader/cfg.c), the reader of the game's swkotor.ini.
 * It must never read outside the bytes it is given (libFuzzer hands them over in a heap block of
 * exactly that size) and never report a number of more than five digits. Built by eng/fuzz.ps1. */
#include <stddef.h>
#include <stdint.h>
#include "../loader/rl.h"

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size)
{
    u32 width = 1, height = 1;
    rl_ini_size((const char *)data, (u32)size, &width, &height);
    if (width > 99999 || height > 99999) {
        __builtin_trap();
    }
    return 0;
}
