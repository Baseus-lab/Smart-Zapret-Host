// GPL-3.0. Simulate a pending connect, use real epoll and timerfd, no network traffic.
#include <assert.h>
#include <stdio.h>
#include "proxy.h"
#include "params.h"
#include "media_retry.h"
struct params params;
static int newfd(void) { int fd=socket(AF_INET,SOCK_STREAM,0); assert(fd>0); return fd; }
int create_conn(struct poolhd *p, struct eval *c, struct sockaddr_ina *d, int next) {
    assert(next == EV_DESYNC && d->in.sin_port == htons(443));
    c->pair=add_event(p,next,newfd(),POLLOUT);
    c->pair->in6=d->in6;
    c->pair->pair=c;
    return 0;
}
static void scenario_test(int scenario) {
    struct poolhd *pool=init_pool(16);
    add_event(pool,EV_ACCEPT,newfd(),POLLIN);
    struct eval *client=add_event(pool,EV_IGNORE,newfd(),0);
    struct eval *v=add_event(pool,EV_CONNECT,newfd(),POLLOUT);
    client->pair=v; v->pair=client;
    v->in.sin_family=AF_INET;
    v->in.sin_addr.s_addr=htonl(0xc0000201);
    v->in.sin_port=htons(443);
    reset_nodes();
    arm_media(pool,v);
    assert(!v->aux);
    unsigned now=smart_clock();
    media_early(&v->in6,now);
    assert(eligible(&v->in6,now+29999));
    assert(!eligible(&v->in6,now+30000));
    media_seen(&v->in6,now);
    media_early(&v->in6,now+10);
    assert(eligible(&v->in6,now+119999));
    assert(!eligible(&v->in6,now+120000));
    struct sockaddr_in6 other=v->in6;
    other.sin6_port=htons(444);
    assert(!eligible(&other,now));
    arm_media(pool,v);
    assert(v->aux && v->aux->type==EV_MEDIA_TIMER);
    if (!scenario) {
        assert(!settle_media(pool,v,0) && !v->aux);
    } else {
        if (scenario==1) {
            uint64_t ticks=0;
            int fd=v->aux->fd;
            assert(read(fd,&ticks,sizeof ticks)<0 && errno==EAGAIN);
            for (int i=0;i<200 && read(fd,&ticks,sizeof ticks)<0;i++) usleep(5000);
            assert(ticks==1);
        }
        start_extra(pool,v->aux);
        struct eval *b=v->aux;
        assert(b && b->owner==v && !b->pair && b->type==EV_CONNECT);
        assert(!eligible(&v->in6,smart_clock()));
        if (scenario==1) {
            assert(!settle_media(pool,b,0) && client->pair==b && b->pair==client);
        } else if (scenario==2) {
            assert(settle_media(pool,b,1) && client->pair==v && !v->aux);
            assert(!settle_media(pool,v,0));
        } else if (scenario==3) {
            assert(settle_media(pool,v,1) && client->pair==b && b->pair==client);
            assert(!settle_media(pool,b,0));
        } else if (scenario==4) {
            assert(!settle_media(pool,v,0) && !v->aux && v->pair==client);
        }
    }
    del_event(pool,client);
    assert(pool->count==1);
    destroy_pool(pool);
}
int main(void) {
    for(int s=0;s<=5;s++) scenario_test(s);
    assert(media_wins==2 && media_extras==5);
    assert(udp_backpressure(EAGAIN) && udp_backpressure(ENOBUFS) && !udp_backpressure(EINVAL));
    struct eval v={0};
    v.recv_count=70000;
    burst_in(&v,1200,100,0);
    burst_out(&v,240,1099);
    assert(!v.burst_left);
    burst_out(&v,240,1100);
    burst_out(&v,240,1500);
    burst_in(&v,8191,1600,0);
    assert(v.burst_left==1);
    burst_in(&v,1,4100,0);
    assert(burst_counts[2]==1 && !v.burst_left);
    burst_out(&v,150,5200);
    burst_in(&v,9000,6000,3);
    assert(burst_counts[3]==1);
    burst_out(&v,150,7200);
    burst_in(&v,9000,24000,3);
    assert(!v.burst_left && !burst_counts[5]);
    puts("Media timer, both winners, failures, disconnect cleanup and UDP backpressure passed");
}
