// GPL-3.0. Exercise the same lwIP transparent interface as the Android tunnel.
#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "lwip/init.h"
#include "lwip/ip.h"
#include "lwip/udp.h"

extern int smart_udp_mode;
extern unsigned smart_rejected, smart_shared;
static struct netif tunnel;
static struct udp_pcb *sessions[16];
static int initial, short_len;
static unsigned opened, received, errors, expected;

static err_t out4(struct netif *n, struct pbuf *p, const ip4_addr_t *a) {
    unsigned char *b = p->payload;
    assert(p->len >= 28 && b[20] == 3 && b[21] == 3 && b[12] == 203 && b[16] == 10);
    errors++;
    return ERR_OK;
}

static err_t out6(struct netif *n, struct pbuf *p, const ip6_addr_t *a) {
    unsigned char *b = p->payload;
    assert(p->len >= 48 && b[40] == 1 && b[41] == 4 && b[8] == 32 && b[24] == 253);
    errors++;
    return ERR_OK;
}

static err_t setup(struct netif *n) {
    n->output = out4;
    n->output_ip6 = out6;
    return ERR_OK;
}

static void receive(void *arg, struct udp_pcb *u, struct pbuf *p, const ip_addr_t *a, u16_t port) {
    if (!p) {
        assert(opened < 16);
        sessions[opened++] = u;
        udp_recv(u, receive, NULL);
        return;
    }
    assert(expected < opened && sessions[expected] == u);
    received++;
    pbuf_free(p);
}

static void packet(int v6, int server, int port, int source, unsigned slot) {
    int h = v6 ? 40 : 20;
    struct pbuf *p = pbuf_alloc(PBUF_RAW, h+1208, PBUF_RAM);
    assert(p);
    unsigned char *b = p->payload;
    memset(b, 0, h+1208);
    if (v6) {
        b[0]=96; b[4]=4; b[5]=184; b[6]=17; b[7]=64;
        b[8]=253; b[23]=1; b[24]=32; b[25]=1; b[26]=13; b[27]=184; b[39]=server;
    } else {
        b[0]=69; b[2]=4; b[3]=204; b[8]=64; b[9]=17;
        b[12]=10; b[15]=1; b[16]=203; b[18]=113; b[19]=server;
    }
    b[h]=source>>8; b[h+1]=source; b[h+2]=port>>8; b[h+3]=port;
    b[h+4]=4; b[h+5]=short_len ? 183 : 184;
    if (initial) {
        b[h+8] = v6 ? 0xd0 : 0xc0;
        unsigned char version[] = {0x6b,0x33,0x43,0xcf};
        if (v6) memcpy(&b[h+9], version, 4);
        else b[h+12]=1;
    }
    expected = slot;
    assert(tunnel.input(p, &tunnel) == ERR_OK);
}

int main(void) {
    lwip_init();
    ip4_addr_t addr4, mask, gw;
    ip6_addr_t addr6;
    netif_add_noaddr(&tunnel, NULL, setup, ip_input);
    ip4_addr_set_loopback(&addr4);
    ip4_addr_set_any(&mask);
    ip4_addr_set_any(&gw);
    netif_set_addr(&tunnel, &addr4, &mask, &gw);
    ip6_addr_set_loopback(&addr6);
    netif_add_ip6_address(&tunnel, &addr6, NULL);
    netif_set_up(&tunnel);
    netif_set_link_up(&tunnel);
    netif_set_default(&tunnel);
    netif_set_flags(&tunnel, NETIF_FLAG_PRETEND_TCP);
    struct udp_pcb *listener = udp_new_ip_type(IPADDR_TYPE_ANY);
    udp_bind_netif(listener, &tunnel);
    udp_bind(listener, NULL, 0);
    udp_recv(listener, receive, NULL);
    for (int v=0; v<=1; v++) {
        unsigned base = opened;
        smart_udp_mode = 0;
        packet(v, 10, 443, 44000, base);
        packet(v, 11, 443, 44000, base+1);
        packet(v, 10, 53, 44000, base+2);
        packet(v, 10, 443, 44001, base+3);
        for (int i=0; i<50; i++) {
            packet(v, 10, 443, 44000, base);
            packet(v, 11, 443, 44000, base+1);
        }
        smart_udp_mode = 1;
        packet(v, 10, 443, 44000, 99);
        packet(v, 10, 53, 44000, base+2);
    }
    assert(smart_shared == 2);
    assert(opened == 8 && received == 210 && errors == 2 && smart_rejected == 2);
    smart_udp_mode = 2;
    for (int v=0; v<=1; v++) {
        unsigned base = opened;
        initial = 1;
        packet(v, 20, 443, 45000, base);
        packet(v, 20, 443, 45000, base);
        assert(sessions[base]->smart_waiting);
        sessions[base]->smart_first_ms -= 800;
        packet(v, 20, 443, 45000, base);
        smart_udp_mode = 4;
        packet(v, 20, 443, 45000, 99);
        sessions[base]->smart_first_ms -= 700;
        short_len = 1;
        packet(v, 20, 443, 45000, base);
        short_len = 0;
        initial = 0;
        packet(v, 20, 443, 45000, base);
        initial = 1;
        packet(v, 20, 443, 45000, 99);
        sessions[base]->smart_answered = 1;
        packet(v, 20, 443, 45000, base);
        packet(v, 21, 443, 45000, base+1);
        sessions[base+1]->smart_first_ms -= 9000;
        packet(v, 21, 443, 45000, base+1);
        smart_udp_mode = 2;
    }
    assert(opened == 12 && received == 226 && errors == 6 && smart_rejected == 6);
    smart_udp_mode = 3;
    for (int v=0; v<=1; v++) {
        unsigned base = opened;
        initial = 1;
        for (int i=0; i<10; i++) packet(v, 42, 443, 45500+i, 99);
        assert(opened == base); /* no relay for a refused Initial */
        initial = 0;
        packet(v, 42, 443, 45500, base);
        initial = 1;
        packet(v, 42, 443, 45500, 99);
        packet(v, 42, 8443, 45501, base+1);
        smart_udp_mode = 0;
        packet(v, 42, 443, 45500, base);
        smart_udp_mode = 3;
    }
    assert(opened == 16 && received == 232 && errors == 28 && smart_rejected == 28);
    puts("UDP flow test passed: immediate ICMP, relay isolation, normal forwarding, IPv4 + IPv6, QUIC v1 and v2 retries, answered and expired sessions");
    return 0;
}
