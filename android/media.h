#include "initial.h"
#include <jni.h>
#include <time.h>
extern unsigned smart_wait_caps;
static unsigned smart_answers, smart_slow, smart_max;
static unsigned smart_clock(void) {
    struct timespec ts = {0};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (unsigned)ts.tv_sec * 1000u + (unsigned)(ts.tv_nsec / 1000000);
}
static int smart_tcp;
static unsigned sessions, pieces, initials;
static uint64_t received;
#define ADD(x,n) __atomic_fetch_add(&(x), (n), __ATOMIC_RELAXED)
#define READ(x) __atomic_load_n(&(x), __ATOMIC_RELAXED)
void smart_received(size_t bytes) { ADD(received, bytes); }
JNIEXPORT jlong JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_mediaValue(JNIEnv *env, jobject obj, jint idx) {
    switch (idx) {
        case 0: return READ(sessions);
        case 1: return READ(received);
        case 2: return READ(pieces);
        case 3: return READ(initials);
        case 4: return READ(smart_answers);
        case 5: return READ(smart_slow);
        case 6: return READ(smart_max);
        case 7: return READ(smart_wait_caps);
        default: return 0;
    }
}
JNIEXPORT void JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_setMediaTcp(JNIEnv *env, jobject obj, jboolean on) {
    __atomic_store_n(&smart_answers, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_max, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_wait_caps, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&sessions, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&received, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&pieces, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&initials, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_tcp, on != JNI_FALSE, __ATOMIC_RELAXED);
}
