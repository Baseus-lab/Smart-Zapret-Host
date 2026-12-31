#include <stdint.h>
#include <jni.h>
#include <time.h>
extern unsigned smart_wait_caps;
static unsigned smart_answers, smart_slow, smart_max;
#include "startup.h"
static unsigned dial_done, dial_failed, dial_slow, dial_max, bulk_done, bulk_slow, bulk_max, first_queued;
static unsigned sessions, pieces;
static uint64_t received;
#define ADD(x,n) __atomic_fetch_add(&(x), (n), __ATOMIC_RELAXED)
#define READ(x) __atomic_load_n(&(x), __ATOMIC_RELAXED)
void smart_connected(unsigned elapsed, int failed) {
    ADD(dial_done, 1);
    if (failed) ADD(dial_failed, 1);
    if (elapsed >= 1000) ADD(dial_slow, 1);
    if (elapsed > READ(dial_max)) __atomic_store_n(&dial_max, elapsed, __ATOMIC_RELAXED);
}
void smart_received(struct eval *val, size_t bytes) {
    ADD(received, bytes);
    if (smart_crossed_64k(val->recv_count, bytes)) {
        unsigned elapsed = smart_clock() - val->smart_dial;
        ADD(bulk_done, 1);
        if (elapsed >= 1000) ADD(bulk_slow, 1);
        if (elapsed > READ(bulk_max)) __atomic_store_n(&bulk_max, elapsed, __ATOMIC_RELAXED);
    }
}
JNIEXPORT jlong JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_mediaValue(JNIEnv *env, jobject obj, jint idx) {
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
        default: return 0;
    }
}
JNIEXPORT void JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_resetMediaStats(JNIEnv *env, jobject obj) {
    __atomic_store_n(&smart_answers, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_wait_caps, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_done, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_failed, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&dial_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_done, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&bulk_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&first_queued, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&sessions, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&received, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&pieces, 0, __ATOMIC_RELAXED);
}
