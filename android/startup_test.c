// GPL-3.0. Feed a partial first reply through the actual tunnel resume code.
#include <assert.h>
#include <stdio.h>
#include "proxy.h"
#include "params.h"
#include "startup.h"
struct params params;
void smart_received(struct eval *v, size_t n) { assert(0); }
static char result[24];
static int next_result, count, pauses;
int mod_etype(struct poolhd *pool, struct eval *val, int mask) {
    if (mask == 0) pauses++;
    return 0;
}
ssize_t __wrap_send(int fd, const void *buf, size_t n, int flags) {
    int r = next_result;
    next_result = 24;
    if (r < 0) { errno = -r; return -1; }
    if (r < (int)n) n = r;
    assert(count+n <= sizeof(result));
    memcpy(result+count,buf,n);
    count += n;
    return n;
}
ssize_t __wrap_recv(int fd, void *b, size_t n, int flags) {
    errno = EAGAIN;
    return -1;
}
static void check(int first) {
    char text[] = "response data";
    char scratch[64];
    struct eval a = {0}, b = {0};
    a.pair = &b; b.pair = &a;
    count = pauses = 0;
    next_result = first;
    int r = smart_first_write(NULL, &a, text, sizeof(text));
    if (first == -EPIPE) { assert(r == -1 && !a.buff.data); return; }
    if (first == -EAGAIN || first == 3) {
        assert(r == 1 && pauses == 1);
        next_result = 2;
        assert(!on_tunnel(NULL, &b, scratch, sizeof(scratch), POLLOUT));
        assert(a.buff.offset == 2);
        assert(!on_tunnel(NULL, &b, scratch, sizeof(scratch), POLLOUT));
    } else assert(r == 0 && !pauses);
    assert(!a.buff.data && count == sizeof(text) && !memcmp(result,text,count));
}
int main(void) {
    check(24); check(3); check(-EAGAIN); check(-EINTR); check(-EPIPE);
    assert(!smart_crossed_64k(0, 65535));
    assert(smart_crossed_64k(65535,1));
    assert(smart_crossed_64k(8192,60000));
    assert(!smart_crossed_64k(65536,1));
    puts("First reply resume and 64 KiB boundary tests passed");
}
