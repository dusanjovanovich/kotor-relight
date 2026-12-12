/* Compilers may turn a plain loop or a struct copy into a call to memcpy or memset even when no
 * C runtime is linked. These are those two functions, so the DLL stays free of other imports. */
typedef unsigned int rl_size;

#if defined(_MSC_VER) && !defined(__clang__)
#pragma function(memcpy, memset)
#endif

void *memcpy(void *to, const void *from, rl_size count)
{
    volatile unsigned char *d = (volatile unsigned char *)to;
    const unsigned char *s = (const unsigned char *)from;
    while (count-- != 0) {
        *d++ = *s++;
    }
    return to;
}

void *memset(void *to, int value, rl_size count)
{
    volatile unsigned char *d = (volatile unsigned char *)to;
    while (count-- != 0) {
        *d++ = (unsigned char)value;
    }
    return to;
}
