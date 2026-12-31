// GPL-3.0
#include <stdint.h>
#include <strings.h>
#include <stddef.h>
// A read boundary is not a TLS record boundary. Never wait beyond the existing buffer.
static int smart_wait(const unsigned char *p, size_t n, size_t capacity, unsigned port) {
    if (port != 443 || !n || n >= capacity || p[0] != 22) return 0;
    if (n >= 2 && p[1] != 3) return 0;
    if (n >= 3 && p[2] > 4) return 0;
    if (n < 5) return 1;
    size_t end = 5u + ((size_t)p[3] << 8) + p[4];
    if (end < 9 || end > capacity || end > 16389) return 0;
    return n < end && (n < 6 || p[5] == 1);
}
static int smart_video_host(const char *s, size_t n) {
    static const char suffix[] = ".googlevideo.com";
    size_t k = sizeof(suffix)-1;
    return n > k && !strncasecmp(s+n-k, suffix, k) &&
        !(n == k+10 && !strncasecmp(s, "redirector", 10));
}
