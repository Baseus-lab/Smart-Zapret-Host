// GPL-3.0. Included in hev-socks5-session-udp.c, Android ALT10 only.
// The VPN still owns the flow. One connected socket per original endpoint.
// No DNS lookup, endpoint rewriting, QUIC decoding or replays.
#include <errno.h>
#include <hev-socks5.h>
#include <unistd.h>
#include <sys/socket.h>
#include "smart-initial.h"

int smart_fast_enabled;
unsigned smart_fast[8];  // starts, fallback, drops, post-idle buckets, >=10 ms setup, replies
uint64_t smart_fast_bytes;

static int
fast_send_frame (HevSocks5SessionUDP *self, int fd, int opened)
{
    HevListNode *node = hev_list_first (&self->frame_list);
    HevSocks5UDPFrame *frame = container_of (node, HevSocks5UDPFrame, node);
    struct pbuf *p = frame->data;
    unsigned char tmp[2048];
    const void *data = p->payload;
    ssize_t n;
    if (p->len != p->tot_len) {
        if (p->tot_len > sizeof tmp || pbuf_copy_partial (p, tmp, p->tot_len, 0) != p->tot_len)
            return -1;
        data = tmp;
    }
    do { n = send (fd, data, p->tot_len, 0); } while (n < 0 && errno == EINTR);
    if (n < 0) {
        if (!opened || (errno != EAGAIN && errno != EWOULDBLOCK && errno != ENOBUFS))
            return -1;
        __atomic_fetch_add (&smart_fast[2], 1, __ATOMIC_RELAXED);
    }
    hev_list_del (&self->frame_list, node);
    hev_free (frame);
    pbuf_free (p);
    self->frames--;
    return (int)(n < 0 ? 0 : n);
}

static int
fast_feed (HevSocks5SessionUDP *self, const void *payload, unsigned len)
{
    err_t e = ERR_MEM;
    hev_task_mutex_lock (self->mutex);
    struct pbuf *buf = pbuf_alloc (PBUF_TRANSPORT, len, PBUF_RAM);
    if (buf) {
        if (pbuf_take (buf, payload, len) == ERR_OK) {
            ip_addr_t peer = self->pcb->local_ip;
            e = udp_sendfrom (self->pcb, buf, &peer, self->pcb->local_port);
        }
        pbuf_free (buf);
    }
    hev_task_mutex_unlock (self->mutex);
    if (e != ERR_OK) return 0;
    smart_udp_received (self, len);
    __atomic_fetch_add (&smart_fast_bytes, len, __ATOMIC_RELAXED);
    return 1;
}

// Returns zero only if nothing was transmitted. The original queue is then intact.
int
smart_run_quic (HevSocks5SessionUDP *self)
{
    HevListNode *node = hev_list_first (&self->frame_list);
    HevTask *task = hev_task_self ();
    int fd = -1;
    unsigned char head[5], incoming[2048];
    unsigned last_rx = 0, last_io = 0, burst = 0, remain = 0;
    int seen = 0;
    if (hev_socks5_get_timeout (HEV_SOCKS5 (self)) == 0) return 1;
    if (!smart_fast_enabled || !node || self->pcb->local_port != 443) return 0;
    HevSocks5UDPFrame *first = container_of (node, HevSocks5UDPFrame, node);
    struct pbuf *p = first->data;
    if (pbuf_copy_partial (p, head, sizeof head, 0) != sizeof head ||
        !smart_initial (head, p->tot_len, 443)) return 0;
    struct sockaddr *peer = (struct sockaddr *)&first->addr;
    socklen_t slen = peer->sa_family == AF_INET ? sizeof (struct sockaddr_in) :
                     peer->sa_family == AF_INET6 ? sizeof (struct sockaddr_in6) : 0;
    if (!slen) return 0;
    hev_socks5_set_timeout (HEV_SOCKS5 (self), hev_config_get_misc_read_write_timeout ());
    fd = hev_task_io_socket_socket (peer->sa_family, SOCK_DGRAM, 0);
    if (fd < 0) goto fallback;
    int size = 512 * 1024;
    setsockopt (fd, SOL_SOCKET, SO_RCVBUF, &size, sizeof size);
    if (connect (fd, peer, slen) < 0 || hev_task_add_fd (task, fd, POLLIN) < 0)
        goto fallback;
    if (fast_send_frame (self, fd, 0) < 0) {
        hev_task_del_fd (task, fd);
        goto fallback;
    }
    __atomic_fetch_add (&smart_fast[0], 1, __ATOMIC_RELAXED);
    last_io = smart_now_ms ();
    if (last_io - self->first_ms >= 10)
        __atomic_fetch_add (&smart_fast[6], 1, __ATOMIC_RELAXED);
    while (hev_socks5_get_timeout (HEV_SOCKS5 (self)) != 0) {
        unsigned i;
        for (i = 0; i < 16 && self->frames; i++) {
            int sent = fast_send_frame (self, fd, 1);
            if (sent < 0) goto done;
            last_io = smart_now_ms ();
            if (sent >= 120 && self->startup_bytes >= 65536 && seen &&
                last_io - last_rx >= 1000 && (!remain || last_io - burst >= 15000)) {
                burst = last_io;
                remain = 8192;
            }
        }
        for (i = 0; i < 32; i++) {
            ssize_t n = recv (fd, incoming, sizeof incoming, MSG_TRUNC);
            if (n < 0) {
                if (errno == EINTR) continue;
                if (errno == EAGAIN || errno == EWOULDBLOCK) break;
                goto done;
            }
            if (!n || (size_t)n > sizeof incoming || !fast_feed (self, incoming, (unsigned)n)) {
                __atomic_fetch_add (&smart_fast[2], 1, __ATOMIC_RELAXED);
                continue;
            }
            if (!seen) __atomic_fetch_add (&smart_fast[7], 1, __ATOMIC_RELAXED);
            seen = 1;
            last_rx = last_io = smart_now_ms ();
            if (remain) {
                unsigned ms = last_rx - burst;
                if (ms >= 15000) remain = 0;
                else if (remain > (unsigned)n) remain -= (unsigned)n;
                else {
                    __atomic_fetch_add (&smart_fast[ms < 1000 ? 3 : ms < 3000 ? 4 : 5],
                                        1, __ATOMIC_RELAXED);
                    remain = 0;
                }
            }
        }
        if (self->frames || i == 32) {
            hev_task_yield (HEV_TASK_YIELD);
            continue;
        }
        int limit = hev_socks5_get_timeout (HEV_SOCKS5 (self));
        unsigned age = smart_now_ms () - last_io;
        if (limit <= 0 || age >= (unsigned)limit) break;
        hev_task_sleep ((unsigned)limit - age);
    }
done:
    hev_task_del_fd (task, fd);
    close (fd);
    return 1;
fallback:
    if (fd >= 0) close (fd);
    __atomic_fetch_add (&smart_fast[1], 1, __ATOMIC_RELAXED);
    return 0;
}
