// Test-only adapter for the Linux TUN fixture. No external traffic.
#include <arpa/inet.h>
#include <errno.h>
#include <string.h>
int test_echo_port, fail_setup;
int __real_connect(int, const struct sockaddr *, socklen_t);
int __wrap_connect(int fd, const struct sockaddr *a, socklen_t length) {
    if (fail_setup) { errno = EHOSTUNREACH; return -1; }
    if (a->sa_family==AF_INET && ((const struct sockaddr_in*)a)->sin_port==htons(443)) {
        struct sockaddr_in v4 = {0};
        v4.sin_family = AF_INET;
        v4.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        v4.sin_port = htons(test_echo_port);
        return __real_connect(fd,(struct sockaddr *)&v4,sizeof v4);
    }
    if (a->sa_family==AF_INET6 && ((const struct sockaddr_in6*)a)->sin6_port==htons(443)) {
        struct sockaddr_in6 v6 = {0};
        v6.sin6_family = AF_INET6;
        v6.sin6_addr = in6addr_loopback;
        v6.sin6_port = htons(test_echo_port);
        return __real_connect(fd,(struct sockaddr *)&v6,sizeof v6);
    }
    errno=EAFNOSUPPORT;
    return -1;
}
