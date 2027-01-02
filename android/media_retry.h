// GPL-3.0. Included by proxy.c in the single socket event loop.
// Never resolve, redirect, or send application bytes on a second socket.
#pragma once
#include <sys/timerfd.h>
#include "startup.h"
#define MEDIA_SLOTS 32
#define MEDIA_RETRY_MS 450u
struct media_node {
    struct sockaddr_in6 addr;
    unsigned seen, tried, lifetime;
    int valid, cooling;
};
static struct media_node recent[MEDIA_SLOTS];
static unsigned cursor, last_extra;
static int have_extra;
unsigned media_nodes, media_reused, media_extras, media_wins, udp_busy, udp_yields;
static int same_node(const struct sockaddr_in6 *a, const struct sockaddr_in6 *b) {
    if (a->sin6_family != b->sin6_family || a->sin6_port != b->sin6_port) return 0;
    if (a->sin6_family == AF_INET) {
        struct sockaddr_in x, y;
        memcpy(&x,a,sizeof x);
        memcpy(&y,b,sizeof y);
        return x.sin_addr.s_addr == y.sin_addr.s_addr;
    }
    return a->sin6_family == AF_INET6 &&
           a->sin6_scope_id == b->sin6_scope_id &&
           !memcmp(&a->sin6_addr,&b->sin6_addr,sizeof(a->sin6_addr));
}
static struct media_node *lookup_media(const struct sockaddr_in6 *addr, unsigned now) {
    if (addr->sin6_port != htons(443)) return NULL;
    for (unsigned i=0;i<MEDIA_SLOTS;i++) {
        struct media_node *r = &recent[i];
        if (r->valid && now-r->seen < r->lifetime && same_node(addr,&r->addr)) return r;
    }
    return NULL;
}
static void remember_media(const struct sockaddr_in6 *addr, unsigned now, unsigned lifetime) {
    if (addr->sin6_port != htons(443)) return;
    struct media_node *r = lookup_media(addr, now);
    if (!r) {
        r = &recent[cursor++ % MEDIA_SLOTS];
        *r = (struct media_node){ .addr=*addr, .valid=1 };
        __atomic_fetch_add(&media_nodes,1,__ATOMIC_RELAXED);
    } else __atomic_fetch_add(&media_reused,1,__ATOMIC_RELAXED);
    if (lifetime >= r->lifetime || now - r->seen >= r->lifetime - lifetime) {
        r->seen = now;
        r->lifetime = lifetime;
    }
}
void media_seen(const struct sockaddr_in6 *addr, unsigned now) {
    remember_media(addr, now, 120000u);
}
void media_early(const struct sockaddr_in6 *addr, unsigned now) {
    remember_media(addr, now, 30000u);
}
static void reset_nodes(void) {
    memset(recent,0,sizeof recent);
    cursor = have_extra = 0;
}
static int eligible(const struct sockaddr_in6 *addr, unsigned now) {
    struct media_node *r = lookup_media(addr,now);
    return r && (!r->cooling || now-r->tried >= 10000u) &&
           (!have_extra || now-last_extra >= 1000u);
}
static void release_aux(struct poolhd *pool, struct eval *primary) {
    struct eval *x = primary->aux;
    if (x) {
        primary->aux = NULL;
        x->owner = NULL;
        del_event(pool,x);
    }
}
static void arm_media(struct poolhd *pool, struct eval *primary) {
    if (params.tfo || !eligible(&primary->in6,smart_clock()) || pool->count+3 >= pool->max)
        return;
    int active = 0;
    for (int i=0;i<pool->count;i++) if (pool->links[i]->owner && ++active >= 2) return;
    int fd = timerfd_create(CLOCK_MONOTONIC, TFD_NONBLOCK|TFD_CLOEXEC);
    if (fd < 0) return;
    struct itimerspec ts = {0};
    ts.it_value.tv_nsec = MEDIA_RETRY_MS * 1000000L;
    struct eval *timer = NULL;
    if (timerfd_settime(fd,0,&ts,NULL) == 0) timer = add_event(pool,EV_MEDIA_TIMER,fd,POLLIN);
    if (!timer) { close(fd); return; }
    primary->aux = timer;
    timer->owner = primary;
}
static void start_extra(struct poolhd *pool, struct eval *timer) {
    struct eval *primary = timer->owner;
    release_aux(pool,primary);
    unsigned now = smart_clock();
    if (primary->type != EV_CONNECT || !eligible(&primary->in6,now)) return;
    struct sockaddr_storage remote;
    socklen_t len = sizeof remote;
    if (!getpeername(primary->fd,(struct sockaddr *)&remote,&len) || errno != ENOTCONN) return;
    struct media_node *r = lookup_media(&primary->in6,now);
    r->tried = last_extra = now;
    r->cooling = have_extra = 1;
    struct sockaddr_ina dest = {0};
    dest.in6 = primary->in6;
    struct eval temporary = {0};
    // EV_DESYNC here suppresses nested timers and double counting in create_conn.
    if (create_conn(pool,&temporary,&dest,EV_DESYNC)) return;
    struct eval *alt = temporary.pair;
    alt->type = EV_CONNECT;
    alt->pair = NULL;
    alt->owner = primary;
    alt->smart_dial = primary->smart_dial;
    primary->aux = alt;
    __atomic_fetch_add(&media_extras,1,__ATOMIC_RELAXED);
}
// Return nonzero when the current event has been consumed and must not be used.
static int settle_media(struct poolhd *pool, struct eval *v, int failed) {
    if (v->owner && failed) {
        release_aux(pool,v->owner);
        return 1;
    }
    if (!v->owner && (!failed || !v->aux || v->aux->type == EV_MEDIA_TIMER)) {
        release_aux(pool,v);
        if (!failed && v->backup) __atomic_fetch_add(&media_wins,1,__ATOMIC_RELAXED);
        return 0;
    }
    struct eval *primary = v->owner ? v->owner : v;
    struct eval *alt = primary->aux;
    alt->pair = primary->pair;
    alt->pair->pair = alt;
    primary->pair = primary->aux = alt->owner = NULL;
    alt->backup = 1;
    del_event(pool,primary);
    if (failed) return 1;
    __atomic_fetch_add(&media_wins,1,__ATOMIC_RELAXED);
    return 0;
}
static int udp_backpressure(int err) {
    if (err != EAGAIN && err != EWOULDBLOCK && err != ENOBUFS) return 0;
    __atomic_fetch_add(&udp_busy,1,__ATOMIC_RELAXED);
    return 1;
}

// A burst is an observation, not an HTTP request or a decoded video frame.
unsigned burst_counts[6];
static inline void burst_out(struct eval *v, size_t bytes, unsigned now) {
    if (bytes < 120 || v->recv_count < 65536 || !v->has_down ||
        now-v->last_down < 1000u || (v->burst_left && now-v->burst_at < 15000u)) return;
    v->burst_at = now;
    v->burst_left = 8192;
}
static inline void burst_in(struct eval *v, size_t bytes, unsigned now, unsigned base) {
    v->last_down = now;
    v->has_down = 1;
    if (!v->burst_left) return;
    unsigned ms = now - v->burst_at;
    if (ms >= 15000u) { v->burst_left = 0; return; }
    if (bytes < v->burst_left) { v->burst_left -= bytes; return; }
    v->burst_left = 0;
    __atomic_fetch_add(&burst_counts[base+(ms < 1000 ? 0 : ms < 3000 ? 1 : 2)],1,__ATOMIC_RELAXED);
}
