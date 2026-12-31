// GPL-3.0. Included once by hev-socks5-session-tcp.c.
// Only timestamps and totals; no app payload, host or address kept here.
#include <time.h>
#include <stdint.h>
unsigned smart_setup[9];
static unsigned setup_now(void) {
    struct timespec ts = {0};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (unsigned)ts.tv_sec * 1000u + (unsigned)(ts.tv_nsec / 1000000);
}
static void setup_end(HevSocks5SessionTCP *self, int connected) {
    if (self->setup_done) return;
    self->setup_done = 1;
    if (!self->setup_pending) return;
    unsigned ms = setup_now() - self->setup_first;
    unsigned group = connected ? 0u : (!self->pcb || hev_socks5_get_timeout(HEV_SOCKS5(self)) == 0 ? 6u : 3u);
    unsigned bucket = ms < 1000 ? 0u : ms < 3000 ? 1u : 2u;
    __atomic_fetch_add(&smart_setup[group + bucket], 1, __ATOMIC_RELAXED);
}
