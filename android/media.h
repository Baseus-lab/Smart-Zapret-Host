#include <stdint.h>
#include <jni.h>
#include <time.h>
extern unsigned burst_counts[6];
extern unsigned smart_wait_caps, media_nodes, media_reused, media_extras, media_wins, udp_busy, udp_yields;
static unsigned bulk_fast, bulk_mid, bulk_late;
extern void media_early(const struct sockaddr_in6 *addr, unsigned now);
extern void media_seen(const struct sockaddr_in6 *addr, unsigned now);
extern unsigned smart_tls_read(unsigned);
extern void smart_tls_reset(void);
static unsigned answer_bins[4];
static unsigned smart_answers, smart_slow, smart_max;
#include "startup.h"
static unsigned dial_done, dial_failed, dial_slow, dial_max, bulk_done, bulk_slow, bulk_max, first_queued;
static unsigned sessions, pieces, early_mode, early_responses;
static uint64_t received;
#define ADD(x,n) __atomic_fetch_add(&(x), (n), __ATOMIC_RELAXED)
#define READ(x) __atomic_load_n(&(x), __ATOMIC_RELAXED)
#include <errno.h>
static unsigned causes[6];
static unsigned family_stats[8];
// Single network event loop writer. Each snapshot holds the 30s slot,
// failure count and total. No timer or endpoint identifiers.
static uint64_t health_slots[3];
static unsigned health_tick(void) {
    struct timespec t = {0};
    clock_gettime(CLOCK_BOOTTIME, &t);
    return (unsigned)(t.tv_sec / 30);
}
static void health_record(unsigned tick, int failed) {
    uint64_t *slot = &health_slots[tick % 3];
    uint64_t v = READ(*slot);
    if ((unsigned)(v >> 32) != tick) v = (uint64_t)tick << 32;
    if ((v & 65535u) == 65535u) return;
    v += failed ? 65537u : 1u;
    __atomic_store_n(slot,v,__ATOMIC_RELAXED);
}
static uint64_t health_read(unsigned tick) {
    uint64_t v = READ(health_slots[tick % 3]);
    return (unsigned)(v >> 32) == tick ? v : 0;
}
void smart_connected(unsigned elapsed, int failed, const struct sockaddr_in6 *peer) {
    unsigned base = peer->sin6_family == AF_INET6 && !IN6_IS_ADDR_V4MAPPED(&peer->sin6_addr) ? 4u : 0u;
    health_record(health_tick(),failed);
    ADD(family_stats[base],1);
    ADD(dial_done, 1);
    if (failed) {
        unsigned kind = failed == ECONNREFUSED ? 0 :
            failed == ECONNRESET ? 1 : failed == ETIMEDOUT ? 2 :
            (failed == ENETUNREACH || failed == EHOSTUNREACH || failed == ENETDOWN) ? 3 :
            (failed == EADDRNOTAVAIL || failed == ENOBUFS || failed == ENOMEM ||
             failed == EADDRINUSE || failed == EACCES || failed == EPERM) ? 4 : 5;
        ADD(causes[kind],1);
        ADD(family_stats[base+1],1);
        if (kind == 2 || kind == 3) ADD(family_stats[base+kind],1);
        ADD(dial_failed, 1);
    }
    if (elapsed >= 1000) ADD(dial_slow, 1);
    if (elapsed > READ(dial_max)) __atomic_store_n(&dial_max, elapsed, __ATOMIC_RELAXED);
}
void smart_received(struct eval *val, size_t bytes) {
    ADD(received, bytes);
    if (smart_crossed_64k(val->recv_count, bytes)) {
        unsigned elapsed = smart_clock() - val->smart_dial;
        media_seen(&val->in6,smart_clock());
        if (elapsed < 500) ADD(bulk_fast,1);
        else if (elapsed < 3000) ADD(bulk_mid,1);
        else ADD(bulk_late,1);
        ADD(bulk_done, 1);
        if (elapsed >= 1000) ADD(bulk_slow, 1);
        if (elapsed > READ(bulk_max)) __atomic_store_n(&bulk_max, elapsed, __ATOMIC_RELAXED);
    }
}
JNIEXPORT jlong JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_mediaValue(JNIEnv *env, jobject obj, jint idx) {
    if (idx == 48 || idx == 49) return smart_tls_read((unsigned)(idx-48));
    if (idx >= 50 && idx <= 53) return READ(answer_bins[idx-50]);
    if (idx >= 25 && idx < 31) return READ(burst_counts[idx-25]);
    if (idx == 46 || idx == 47) return health_read(health_tick() - (unsigned)(idx-45));
    if (idx >= 38 && idx < 46) return READ(family_stats[idx-38]);
    if (idx >= 32 && idx < 38) return READ(causes[idx-32]);
    switch (idx) {
        case 0: return READ(sessions);
        case 1: return READ(received);
        case 2: return READ(pieces);
        case 4: return READ(smart_answers);
        case 5: return READ(smart_slow);
        case 6: return READ(smart_max);
        case 7: return READ(smart_wait_caps);
        case 8: return READ(dial_done);
        case 9: return READ(dial_failed);
        case 10: return READ(dial_slow);
        case 11: return READ(dial_max);
        case 12: return READ(bulk_done);
        case 13: return READ(bulk_slow);
        case 14: return READ(bulk_max);
        case 15: return READ(first_queued);
        case 16: return READ(media_nodes);
        case 17: return READ(media_reused);
        case 18: return READ(media_extras);
        case 19: return READ(media_wins);
        case 20: return READ(udp_busy);
        case 21: return READ(udp_yields);
        case 22: return READ(bulk_fast);
        case 23: return READ(bulk_mid);
        case 24: return READ(bulk_late);
        case 31: return READ(early_responses);
        default: return 0;
    }
}
JNIEXPORT void JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_resetMediaStats(JNIEnv *env, jobject obj, jboolean early) {
    smart_tls_reset();
    for (unsigned i=0;i<4;i++) __atomic_store_n(&answer_bins[i],0,__ATOMIC_RELAXED);
    __atomic_store_n(&early_mode, early != 0, __ATOMIC_RELAXED);
    __atomic_store_n(&early_responses, 0, __ATOMIC_RELAXED);
    for (unsigned i=0;i<6;i++) __atomic_store_n(&burst_counts[i],0,__ATOMIC_RELAXED);
    __atomic_store_n(&smart_answers, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_wait_caps, 0, __ATOMIC_RELAXED);
    for (unsigned i=0;i<3;i++) __atomic_store_n(&health_slots[i],0,__ATOMIC_RELAXED);
    for (unsigned i=0;i<8;i++) __atomic_store_n(&family_stats[i],0,__ATOMIC_RELAXED);
    for (unsigned i=0;i<6;i++) __atomic_store_n(&causes[i],0,__ATOMIC_RELAXED);
    __atomic_store_n(&dial_done, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_failed, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_done, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&first_queued, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&media_nodes, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&media_reused, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&media_extras, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&media_wins, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&udp_busy, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&udp_yields, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_fast, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_mid, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_late, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&sessions, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&received, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&pieces, 0, __ATOMIC_RELAXED);
}
