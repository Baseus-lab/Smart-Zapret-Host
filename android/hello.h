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

#include <string.h>
// Short-lived repeat-connect hints only for existing TLS connections.
static int smart_start_host(const char *s, size_t n) {
    static const char *const known[] = {
        "www.youtube.com", "youtube.com", "m.youtube.com",
        "youtubei.googleapis.com", "youtube.googleapis.com", "i.ytimg.com"
    };
    if (!s || !n || n > 253 || memchr(s, 0, n)) return 0;
    for (size_t i = 0; i < sizeof known / sizeof known[0]; i++)
        if (n == strlen(known[i]) && !strncasecmp(s,known[i],n)) return 1;
    return smart_video_host(s,n);
}
static int smart_reply_header(const unsigned char *p, size_t n) {
    return n >= 9 && p[0] == 22 && p[1] == 3 && p[2] <= 4 && p[5] == 2 &&
           (p[3] || p[4] >= 4);
}
