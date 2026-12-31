// GPL-3.0. Only inspect the public QUIC long header, never payloads.
#include <stdint.h>
static int smart_initial(const unsigned char *p, ssize_t n, unsigned port) {
    if (port != 443 || n < 1200 || (p[0] & 0xc0) != 0xc0) return 0;
    uint32_t v = ((uint32_t)p[1]<<24) | ((uint32_t)p[2]<<16) |
                 ((uint32_t)p[3]<<8) | p[4];
    unsigned type = (p[0] >> 4) & 3;
    return (v == 1 && type == 0) || (v == 0x6b3343cf && type == 1);
}

#include <jni.h>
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
        default: return 0;
    }
}
JNIEXPORT void JNICALL
Java_io_github_dovecoteescapee_byedpi_SmartVpn_setMediaTcp(JNIEnv *env, jobject obj, jboolean on) {
    __atomic_store_n(&sessions, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&received, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&pieces, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&initials, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_tcp, on != JNI_FALSE, __ATOMIC_RELAXED);
}
