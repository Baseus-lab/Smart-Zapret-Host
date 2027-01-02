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

// TCP task only. Bound the lifetime of a burst to one second. No disk or logs.
static struct smart_run {
    ip_addr_t peer;
    unsigned since, count;
} smart_runs[32];
static unsigned smart_cursor;
unsigned smart_paced;

void smart_reset_runs(void) {
    memset(smart_runs, 0, sizeof smart_runs);
    smart_cursor = 0;
    __atomic_store_n(&smart_paced,0,__ATOMIC_RELAXED);
}
static struct smart_run *smart_run_for(ip_addr_t *ip, unsigned now) {
    for (unsigned i=0;i<32;i++) {
        struct smart_run *r = smart_runs+i;
        if (r->count && now-r->since >= 1000u) r->count=0;
        if (r->count && ip_addr_cmp(&r->peer,ip)) return r;
    }
    return NULL;
}
static void smart_recovered(HevSocks5SessionTCP *self) {
    if (!self->pcb || self->pcb->local_port != 443) return;
    struct smart_run *r=smart_run_for(&self->pcb->local_ip, setup_now());
    if (r) r->count=0;
}
void smart_finish_tcp(HevSocks5SessionTCP *self) {
    if (self->setup_done || !self->setup_pending || !self->pcb ||
        hev_socks5_get_timeout(HEV_SOCKS5(self)) == 0) return;
    unsigned now=setup_now();
    setup_end(self,0);
    if (now-self->setup_first >= 250u) return;
    ip_addr_t *ip=&self->pcb->local_ip;
    struct smart_run *r=smart_run_for(ip,now);
    if (!r) {
        r=&smart_runs[smart_cursor++ % 32];
        r->peer=*ip;
        r->since=now;
        r->count=0;
    }
    if (++r->count < 4) return;
    // Defer teardown of an already failed handshake, never an active transfer.
    __atomic_fetch_add(&smart_paced,1,__ATOMIC_RELAXED);
    hev_task_sleep(120);
}
