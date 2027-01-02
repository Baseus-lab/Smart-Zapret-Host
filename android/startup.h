// GPL-3.0. Android local relay. No addresses or payloads are logged.
#pragma once
#include "conev.h"
#include <errno.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

static unsigned smart_clock(void) {
    struct timespec ts = {0};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (unsigned)ts.tv_sec * 1000u + (unsigned)(ts.tv_nsec / 1000000);
}

static inline int smart_crossed_64k(ssize_t before, size_t bytes) {
    return before >= 0 && before < 65536 && bytes >= 65536u - (size_t)before;
}

// Move the unsent suffix into the standard EV_TUNNEL retry buffer.
// The reader is paused until on_tunnel drains it on the peer's POLLOUT.
static inline int smart_first_write(struct poolhd *pool, struct eval *val,
                                    const char *data, size_t len) {
    struct eval *peer = val->pair;
    ssize_t sent;
    do {
        sent = send(peer->fd, data, len, 0);
    } while (sent < 0 && errno == EINTR);
    if (sent == (ssize_t)len) return 0;
    if (sent < 0) {
        if (errno != EAGAIN && errno != EWOULDBLOCK) return -1;
        sent = 0;
    }
    if (val->buff.data) return -1;
    size_t left = len - (size_t)sent;
    val->buff.data = malloc(left);
    if (!val->buff.data) return -1;
    memcpy(val->buff.data, data + sent, left);
    val->buff.size = left;
    val->buff.offset = 0;
    if (mod_etype(pool, val, 0) || mod_etype(pool, peer, POLLOUT)) return -1;
    return 1;
}
