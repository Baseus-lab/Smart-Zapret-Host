// GPL-3.0. Only inspect the public QUIC long header, never payloads.
#include <stdint.h>
static int smart_initial(const unsigned char *p, long n, unsigned port) {
    if (port != 443 || n < 1200 || (p[0] & 0xc0) != 0xc0) return 0;
    uint32_t v = ((uint32_t)p[1]<<24) | ((uint32_t)p[2]<<16) |
                 ((uint32_t)p[3]<<8) | p[4];
    unsigned type = (p[0] >> 4) & 3;
    return (v == 1 && type == 0) || (v == 0x6b3343cf && type == 1);
}

