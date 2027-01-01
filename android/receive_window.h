/* GPL-3.0. No payload, endpoint or wall-clock data is stored. */
#ifndef SMART_RECEIVE_WINDOW_H
#define SMART_RECEIVE_WINDOW_H
#include <stdint.h>
static inline void smart_receive_window(unsigned before, unsigned bytes, uint32_t now,
    uint32_t *first, uint32_t *last, unsigned *gap, unsigned counters[9])
{
    if (!bytes || before >= 65536u) return;
    if (before == 0) {
        *first = now;
        *gap = 0;
    } else if ((uint32_t)(now - *last) >= 1000u) {
        *gap += (uint32_t)(now - *last);
    }
    *last = now;
    if (bytes < 65536u - before) return;
    uint32_t elapsed = now - *first;
    unsigned slot = elapsed < 1000u ? 0u : elapsed < 3000u ? 1u : elapsed < 5000u ? 2u : 3u;
    __atomic_fetch_add(&counters[slot], 1u, __ATOMIC_RELAXED);
    uint32_t active = elapsed - *gap;
    unsigned bin = active < 1000u ? 5u : active < 3000u ? 6u : active < 5000u ? 7u : 8u;
    __atomic_fetch_add(&counters[bin], 1u, __ATOMIC_RELAXED);
    if (*gap) __atomic_fetch_add(&counters[4], 1u, __ATOMIC_RELAXED);
}
#endif
