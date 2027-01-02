// GPL-3.0. No sockets or wall-clock sleeps. Simulate backpressure.
#include <assert.h>
#include <errno.h>
#include <linux/tcp.h>
#include <string.h>
#include <time.h>
#include "params.h"
#include "desync.h"

struct params params;
struct packet fake_tls, fake_http, fake_udp;
extern unsigned smart_wait_caps;
static char output[1024];
static unsigned used, sleeps, calls, partial, busy;

ssize_t __wrap_send(int fd, const void *buf, size_t n, int flags) {
    ++calls;
    if (partial && calls % 3 == 0) { errno = EAGAIN; return -1; }
    if (partial && n > 3) n = 3;
    assert(used + n <= sizeof(output));
    memcpy(output + used, buf, n);
    used += n;
    return n;
}
int __wrap_getsockopt(int fd, int level, int opt, void *val, socklen_t *len) {
    struct tcp_info *info = val;
    assert(opt == TCP_INFO && *len == sizeof(*info));
    info->tcpi_state = 1;
    info->tcpi_notsent_bytes = busy;
    return 0;
}
int __wrap_nanosleep(const struct timespec *delay, struct timespec *left) {
    sleeps++;
    return 0;
}

int main(void) {
    struct sockaddr_in dst = {.sin_family=AF_INET};
    struct part pieces[8];
    for (int i=0; i<8; ++i) pieces[i]=(struct part){DESYNC_SPLIT,0,(i+1)*8};
    struct desync_params cfg = {.parts=pieces, .parts_n=8};
    params.dp = &cfg;
    params.wait_send = 1;
    char data[128];
    memset(data, 'a', sizeof(data));
    for (int run=0; run<4; ++run) {
        partial = run == 2;
        busy = run == 1 || run == 3;
        cfg.parts_n = partial ? 0 : run == 3 ? 1 : 8;
        used = sleeps = calls = smart_wait_caps = 0;
        ssize_t offset = 0, need = sizeof(data);
        do {
            offset = desync(7,data,sizeof(data),sizeof(data),offset,(struct sockaddr *)&dst,0,&need);
            assert(offset>=0 && offset==used && calls<200);
        } while (offset<need);
        assert(used == sizeof(data) && !memcmp(data,output,sizeof(data)));
        assert(sleeps == (run == 3 ? 16 : busy ? 64 : 0));
        assert(smart_wait_caps == (run == 3 ? 1 : busy ? 8 : 0));
    }
    puts("Send budget and short write tests passed");
}
