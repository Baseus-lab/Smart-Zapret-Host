"""Assemble a clean, source-only Android tree from a pinned GPL upstream."""
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

BASE = "43db0955de687d43f9473374dc7c5548eaa55359"
HERE = Path(__file__).resolve().parent
dst = Path(sys.argv[1]).resolve()
if dst.exists():
    raise SystemExit("Pass a new output directory")
subprocess.run(["git", "clone", "--no-checkout", "https://github.com/dovecoteescapee/ByeDPIAndroid.git", str(dst)], check=True)
def git(*args):
    subprocess.run(["git", "-C", str(dst), *args], check=True)

git("checkout", "--detach", BASE)
git("-c", "protocol.allow=never", "-c", "protocol.https.allow=always",
    "submodule", "update", "--init", "--recursive", "--jobs", "4")
app = dst / "app"
main = app / "src/main"
k = main / "java/io/github/dovecoteescapee/byedpi"
def replace(path, old, new):
    text = path.read_text(encoding="utf-8")
    if old not in text:
        raise ValueError(f"{path}: missing {old}")
    path.write_text(text.replace(old, new), encoding="utf-8")

# Drop upstream screens, resources and other service entry points.
for part in ("activities", "services", "fragments"):
    shutil.rmtree(k / part)
for name in ("NotificationUtils.kt", "ValidateUtils.kt"):
    (k / "utility" / name).unlink()
for sub in (main / "res", app / "src/test", app / "src/androidTest"):
    shutil.rmtree(sub)
(main / "res/drawable").mkdir(parents=True)
tests = app / "src/test/java/io/github/dovecoteescapee/byedpi"
tests.mkdir(parents=True)
shutil.copyfile(HERE / "RankingTest.kt.in", tests / "RankingTest.kt")
for path in HERE.glob("*.kt"):
    shutil.copyfile(path, k / path.name)
shutil.copyfile(HERE / "AndroidManifest.xml", main / "AndroidManifest.xml")
shutil.copyfile(HERE / "shield.xml", main / "res/drawable/shield.xml")
shutil.copyfile(HERE / "README.md", dst / "SMART-ZAPRET.md")
# Keep the JNI package names stable. Only the installed application ID changes.
replace(k / "core/ByeDpiProxy.kt", "startProxy(preferences: ByeDpiProxyPreferences)",
        "startProxy(preferences: ByeDpiProxyPreferences, ready: () -> Unit)")
replace(k / "core/ByeDpiProxy.kt", "return jniStartProxy(fd)", "ready()\n        return jniStartProxy(fd)")
build = app / "build.gradle.kts"
replace(build, 'applicationId = "io.github.dovecoteescapee.byedpi"', 'applicationId = "io.github.baseuslab.smartzapret"')
replace(build, 'compileSdk = 34', 'compileSdk = 35\n    ndkVersion = "28.2.13676358"')
replace(build, 'targetSdk = 34', 'targetSdk = 35')
replace(build, 'minSdk = 21', 'minSdk = 26')
replace(build, 'versionCode = 10', 'versionCode = 2090733')
replace(build, 'versionName = "1.2.0"', 'versionName = "2.9.7-android.33"')
replace(build, '    implementation("com.takisoft.preferencex:preferencex:1.1.0")', '')
replace(build, '        debug {', '        debug {\n            applicationIdSuffix = ".preview33"\n            resValue("string", "app_name", "Smart Zapret A33")')
native = main / "cpp/byedpi"

shutil.copyfile(HERE / "media.h", native / "media.h")
shutil.copyfile(HERE / "hello.h", native / "hello.h")
replace(native / "conev.h", "    ssize_t recv_count;", "    ssize_t recv_count;\n    unsigned char smart_video, smart_pending;")
replace(native / "extend.c", 'int on_tunnel_check(', '#include "media.h"\n#include "hello.h"\nint on_tunnel_check(')
replace(native / "extend.c", '    val->recv_count += n;\n    struct eval *pair = val->pair;', 
        '    if (val->smart_video) smart_received(n);\n    val->recv_count += n;\n    struct eval *pair = val->pair;')
replace(native / "proxy.c", "int on_tunnel(", "extern void smart_received(size_t bytes);\nint on_tunnel(")
replace(native / "proxy.c", "        val->recv_count += n;\n        \n        ssize_t sn = send(pair->fd, buffer, n, 0);",
        "        if (val->smart_video) smart_received(n);\n        val->recv_count += n;\n\n        ssize_t sn = send(pair->fd, buffer, n, 0);")
copied = '    memcpy(val->buff.data + val->buff.size - n, buffer, n);'
replace(native / "extend.c", copied, copied + """
    if (!val->buff.offset && val->pair && !val->pair->recv_count) {
        if (smart_wait((const unsigned char *)val->buff.data, val->buff.size, bfsize,
                       ntohs(val->pair->in6.sin6_port))) {
            val->smart_pending = 1;
            return 0;
        }
        if (val->smart_pending) { ADD(pieces, 1); val->smart_pending = 0; }
        char *host = 0;
        int len = parse_tls(val->buff.data, val->buff.size, &host);
        if (host && len > 0 && !val->pair->smart_video && smart_video_host(host, (size_t)len)) {
            val->pair->smart_video = 1;
            ADD(sessions, 1);
        }
    }""")
replace(build, '        release {', '        release {\n            resValue("string", "app_name", "Smart Zapret Host")')
replace(dst / "build.gradle.kts", 'version "8.3.0"', 'version "8.7.3"')
replace(dst / "gradle/wrapper/gradle-wrapper.properties", "gradle-8.4-bin.zip",
        "gradle-8.9-bin.zip\ndistributionSha256Sum=d725d707bfabd4dfdc958c624003b3c80accc03f7037b5122c4b1d0ef15cecab")
hev = main / "jni/hev-socks5-tunnel"
udp = hev / "third-part/lwip/src/core/udp.c"
jni = hev / "src/hev-jni.c"
shutil.copyfile(HERE / "initial.h", udp.parent / "initial.h")
replace(udp.parent.parent / "include/lwip/udp.h", "  u8_t pretend_netif_idx;", """  u8_t pretend_netif_idx;
  u8_t smart_waiting, smart_answered;
  u32_t smart_first_ms;""")
replace(udp, "  err = udp_send(pcb, p);", """  err = udp_send(pcb, p);
  if (err == ERR_OK) pcb->smart_answered = 1;""")
replace(udp, "void\nudp_input(", """#include "initial.h"
#include <time.h>
/* 0 normal, 1 YouTube TCP, 2 delayed (YouTube or all apps), 3 QUIC Initial only. */
int smart_udp_mode;
static int smart_quic_start(const struct pbuf *p) {
  unsigned char header[5];
  if (p->tot_len < UDP_HLEN + 1200 ||
      pbuf_copy_partial(p, header, sizeof header, UDP_HLEN) != sizeof header) return 0;
  return smart_initial(header, p->tot_len - UDP_HLEN, 443);
}
static int smart_stalled(struct udp_pcb *pcb, const struct pbuf *p) {
  if (!pcb || pcb->smart_answered || !smart_quic_start(p)) return 0;
  struct timespec ts;
  if (clock_gettime(CLOCK_MONOTONIC, &ts)) return 0;
  u32_t now = (u32_t)ts.tv_sec * 1000u + (u32_t)(ts.tv_nsec / 1000000);
  u32_t age = now - pcb->smart_first_ms;
  if (!pcb->smart_waiting || age > 8000) {
    pcb->smart_first_ms = now;
    pcb->smart_waiting = 1;
    return 0;
  }
  return age >= (smart_udp_mode == 4 ? 600u : 1200u);
}
unsigned smart_rejected, smart_shared;
void
udp_input(""")
# Handle immediate refusal before allocating a relay, preserving checksum checks.
replace(udp, "  u8_t for_us = 0;", "  u8_t for_us = 0;\n  int reject_now;")
replace(udp, "  udp_debug_print(udphdr);", """  udp_debug_print(udphdr);
  reject_now = dest == 443 && !broadcast && !ip_addr_ismulticast(ip_current_dest_addr()) &&
      (smart_udp_mode == 1 || (smart_udp_mode == 3 &&
       lwip_ntohs(udphdr->len) == p->tot_len && smart_quic_start(p)));""")
replace(udp, "  if (for_us) {", "  if (for_us || reject_now) {")
replace(udp, "    if (pbuf_remove_header(p, UDP_HLEN)) {", """#if LWIP_ICMP && LWIP_ICMP6
    if ((reject_now || ((smart_udp_mode == 2 || smart_udp_mode == 4) && dest == 443 && !broadcast &&
        lwip_ntohs(udphdr->len) == p->tot_len &&
        !ip_addr_ismulticast(ip_current_dest_addr()) && smart_stalled(pcb, p))) &&
        !pbuf_header_force(p, (s16_t)ip_current_header_tot_len())) {
      __atomic_fetch_add(&smart_rejected, 1, __ATOMIC_RELAXED);
      icmp_port_unreach(ip_current_is_v6(), p);
      pbuf_free(p);
      return;
    }
#else
#error Missing ICMP support
#endif
    if (pbuf_remove_header(p, UDP_HLEN)) {""")
replace(jni, "#include <jni.h>", """#include <jni.h>
extern int smart_udp_mode;
extern unsigned smart_udp_ip[6];
extern unsigned smart_rejected, smart_flows, smart_answers, smart_slow, smart_max_ms, smart_shared, smart_bulk_udp, smart_late_udp, smart_max_bulk_udp;""")
replace(jni, "    hev_socks5_tunnel_main (tdata->path, tdata->fd);", """    const char *name = strrchr(tdata->path, '/');
    smart_udp_mode = name && !strcmp(name, "/all-quic-tcp.yml") ? 3 :
                     name && (!strcmp(name, "/early.yml") || !strcmp(name, "/early-fast.yml")) ? 4 :
                     name && (!strcmp(name, "/youtube-auto.yml") || !strcmp(name, "/youtube-auto-fast.yml")) ? 2 :
                         (name && !strcmp(name, "/youtube-tcp.yml"));
    __atomic_store_n(&smart_rejected, 0, __ATOMIC_RELAXED);
    for (unsigned i=0;i<6;i++) __atomic_store_n(&smart_udp_ip[i],0,__ATOMIC_RELAXED);
    __atomic_store_n(&smart_flows, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_answers, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_slow, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_max_ms, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_bulk_udp, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_late_udp, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_max_bulk_udp, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&smart_shared, 0, __ATOMIC_RELAXED);
    hev_socks5_tunnel_main (tdata->path, tdata->fd);""")
replace(jni, "jlong array[4];", "jlong array[13];")
replace(jni, "array[3] = rx_bytes;", """array[3] = rx_bytes;
    array[4] = __atomic_load_n(&smart_rejected, __ATOMIC_RELAXED);
    array[5] = __atomic_load_n(&smart_flows, __ATOMIC_RELAXED);
    array[6] = __atomic_load_n(&smart_answers, __ATOMIC_RELAXED);
    array[7] = __atomic_load_n(&smart_slow, __ATOMIC_RELAXED);
    array[8] = __atomic_load_n(&smart_max_ms, __ATOMIC_RELAXED);
    array[9] = __atomic_load_n(&smart_shared, __ATOMIC_RELAXED);
    array[10] = __atomic_load_n(&smart_bulk_udp, __ATOMIC_RELAXED);
    array[11] = __atomic_load_n(&smart_late_udp, __ATOMIC_RELAXED);
    array[12] = __atomic_load_n(&smart_max_bulk_udp, __ATOMIC_RELAXED);""")
replace(jni, "NewLongArray (env, 4)", "NewLongArray (env, 13)")
replace(jni, "res, 0, 4, array", "res, 0, 13, array")
core = udp.parent
replace(core / "ipv4/icmp.c", "    ip4_output_if(q, NULL, &iphdr_src,", """    /* The virtual interface has only a loopback address. */
    extern int smart_udp_mode;
    ip4_addr_t peer;
    ip4_addr_copy(peer, iphdr->dest);
    ip4_output_if(q, (smart_udp_mode && type == ICMP_DUR && code == ICMP_DUR_PORT) ? &peer : NULL, &iphdr_src,""")
replace(core / "ipv6/icmp6.c", "  reply_src = ip_2_ip6(ip6_select_source_address(netif, reply_dest));", """  extern int smart_udp_mode;
  reply_src = (smart_udp_mode && type == ICMP6_TYPE_DUR && code == ICMP6_DUR_PORT)
      ? ip6_current_dest_addr() : ip_2_ip6(ip6_select_source_address(netif, reply_dest));""")
# One local SOCKS UDP association is connected to one destination. Keep
# remote endpoints separate even when Android reuses a UDP source port.
replace(udp, "if ((pcb->remote_port == src) && ip_addr_cmp(&pcb->remote_ip, ip_current_src_addr())) {",
        """if ((pcb->flags & UDP_FLAGS_CONNECTED) &&
          pcb->pretend_netif_idx == netif_get_index(inp) &&
          pcb->remote_port == src && pcb->local_port == dest &&
          ip_addr_cmp(&pcb->remote_ip, ip_current_src_addr()) &&
          ip_addr_cmp(&pcb->local_ip, ip_current_dest_addr())) {""")
replace(udp, "          npcb->remote_port = src;", """          npcb->remote_port = src;
          ip_addr_set_ipaddr(&npcb->local_ip, ip_current_dest_addr());
          npcb->local_port = dest;""")

# A failed registration can occur under load. Clean up instead of
# dereferencing a null client or leaking the already registered socket.
replace(native / "proxy.c", """    struct eval *client = add_event(pool, EV_UDP_TUNNEL, cfd, POLLIN);
    if (!pair) {""", """    struct eval *client = add_event(pool, EV_UDP_TUNNEL, cfd, POLLIN);
    if (!client) {""")
replace(native / "proxy.c", """    if (getsockname(val->fd, &addr.sa, &sz)) {
        uniperror("getsockname");
        return -1;
    }
    addr.in.sin_port = 0;""", """    if (getsockname(val->fd, &addr.sa, &sz)) {
        uniperror("getsockname");
        del_event(pool, pair);
        return -1;
    }
    addr.in.sin_port = 0;""")

# Per-session aggregate only. No endpoint names, addresses or payloads.
session = hev / "src/hev-socks5-session-udp.c"
replace(session.with_suffix(".h"), "    int frames;", """    int frames;
    unsigned first_ms, startup_bytes;
    int waiting_443;""")
replace(session, "#include <lwip/udp.h>", """#include <lwip/udp.h>
#include <time.h>
unsigned smart_flows, smart_answers, smart_slow, smart_max_ms;
unsigned smart_udp_ip[6];
unsigned smart_bulk_udp, smart_late_udp, smart_max_bulk_udp;
static unsigned smart_now_ms (void)
{
    struct timespec ts = {0};
    clock_gettime (CLOCK_MONOTONIC, &ts);
    return (unsigned)ts.tv_sec * 1000u + (unsigned)(ts.tv_nsec / 1000000);
}""")
replace(session, "    self->pcb = pcb;", """    self->pcb = pcb;
    if (pcb->local_port == 443) {
        self->first_ms = smart_now_ms ();
        self->waiting_443 = 1;
        __atomic_fetch_add (&smart_udp_ip[IP_IS_V6(&pcb->local_ip) ? 3 : 0], 1, __ATOMIC_RELAXED);
        __atomic_fetch_add (&smart_flows, 1, __ATOMIC_RELAXED);
    }""")
replace(session, "    buf->tot_len = res;", """    buf->tot_len = res;
    if (self->pcb->local_port == 443 && self->startup_bytes < 65536u) {
        self->startup_bytes += (unsigned)res;
        if (self->startup_bytes >= 65536u) {
            unsigned elapsed = smart_now_ms () - self->first_ms;
            __atomic_fetch_add (&smart_bulk_udp, 1, __ATOMIC_RELAXED);
            if (elapsed >= 1000)
                __atomic_fetch_add (&smart_late_udp, 1, __ATOMIC_RELAXED);
            if (elapsed > __atomic_load_n (&smart_max_bulk_udp, __ATOMIC_RELAXED))
                __atomic_store_n (&smart_max_bulk_udp, elapsed, __ATOMIC_RELAXED);
        }
    }
    if (self->waiting_443) {
        unsigned elapsed = smart_now_ms () - self->first_ms;
        self->waiting_443 = 0;
        unsigned idx = IP_IS_V6(&self->pcb->local_ip) ? 3u : 0u;
        __atomic_fetch_add (&smart_udp_ip[idx+1], 1, __ATOMIC_RELAXED);
        if (elapsed >= 1000) __atomic_fetch_add (&smart_udp_ip[idx+2], 1, __ATOMIC_RELAXED);
        __atomic_fetch_add (&smart_answers, 1, __ATOMIC_RELAXED);
        if (elapsed >= 1000)
            __atomic_fetch_add (&smart_slow, 1, __ATOMIC_RELAXED);
        if (elapsed > __atomic_load_n (&smart_max_ms, __ATOMIC_RELAXED))
            __atomic_store_n (&smart_max_ms, elapsed, __ATOMIC_RELAXED);
    }""")
replace(udp, "  u16_t src, dest;", "  u16_t src, dest;\n  int shared_source = 0;")
replace(udp, """          ip_addr_cmp(&pcb->local_ip, ip_current_dest_addr())) {
        break;
      }""", """          ip_addr_cmp(&pcb->local_ip, ip_current_dest_addr())) {
        break;
      }
      if ((pcb->flags & UDP_FLAGS_CONNECTED) && dest == 443 &&
          pcb->remote_port == src && ip_addr_cmp(&pcb->remote_ip, ip_current_src_addr()))
        shared_source = 1;""")
replace(udp, "          npcb->local_port = dest;", """          npcb->local_port = dest;
          if (shared_source && smart_udp_mode != 1)
            __atomic_fetch_add(&smart_shared, 1, __ATOMIC_RELAXED);""")
# Native write progress is absolute, including any added TLS record headers.
desync = native / "desync.c"
extend = native / "extend.c"
replace(native / "desync.h", "ssize_t offset, struct sockaddr *dst, int dp_c);",
        "ssize_t offset, struct sockaddr *dst, int dp_c, ssize_t *wire_size);")
replace(desync, "ssize_t offset, struct sockaddr *dst, int dp_c)",
        "ssize_t offset, struct sockaddr *dst, int dp_c, ssize_t *wire_size)")
replace(desync, "    long lp = offset;", """    *wire_size = n;
    if (offset < 0 || offset > n) return -1;
    long lp = offset;""")
replace(desync, "        if (send(sfd, buffer + lp, n - lp, 0) < 0) {", """        ssize_t tail = send(sfd, buffer + lp, n - lp, 0);
        if (tail >= 0) return lp + tail;
        if (tail < 0) {""")
replace(extend, "    ssize_t sn = desync(val->pair->fd,", """    ssize_t wire_size = n;
    ssize_t sn = desync(val->pair->fd,""")
replace(extend, "val->buff.offset, (struct sockaddr *)&val->pair->in6, m);",
        "val->buff.offset, (struct sockaddr *)&val->pair->in6, m, &wire_size);")
replace(extend, """    val->buff.offset += sn;
    if (sn < n) {""", """    val->buff.offset = sn;
    if (sn < wire_size) {""")
# Limit polling on long runs of ordinary split writes. Retain the original
# wait policy on operations that temporarily modify socket options.
replace(desync, "void wait_send(int sfd)", """unsigned smart_wait_caps;
static void wait_send_limit(int sfd, int limit)""")
replace(desync, "params.wait_send && i < 500", "params.wait_send && i < limit")
replace(desync, "if (ts < s) {", "if (ts < s + sizeof(tcpi.tcpi_notsent_bytes)) {")
replace(desync, """        delay(1);
    }
    delay(params.sfdelay);
}""", """        delay(1);
        if (limit < 500 && i + 1 == limit) {
            __atomic_fetch_add(&smart_wait_caps, 1, __ATOMIC_RELAXED);
            return;
        }
    }
    delay(params.sfdelay);
}
void wait_send(int sfd) { wait_send_limit(sfd, 500); }""")
replace(desync, """                s = send(sfd, buffer + lp, pos - lp, 0);
                wait_send_if_support(sfd);""", """                s = send(sfd, buffer + lp, pos - lp, 0);
                if (s > 0 && params.wait_send) wait_send_limit(sfd, dp.parts_n >= 4 ? 8 : 500);""")
# Time only connections with a visible media host. No payload/host logging.
replace(native / "conev.h", "unsigned char smart_video, smart_pending;",
        "unsigned char smart_video, smart_pending;\n    unsigned smart_started;")
replace(extend, "            val->pair->smart_video = 1;", """            val->pair->smart_video = 1;
            val->pair->smart_started = smart_clock();""")
replace(extend, "    if (val->smart_video) smart_received(n);", """    if (val->smart_video) {
        smart_received(n);
        unsigned ms = smart_clock() - val->smart_started;
        ADD(answer_bins[ms < 250 ? 0 : ms < 500 ? 1 : ms < 1000 ? 2 : 3], 1);
        ADD(smart_answers, 1);
        if (ms >= 1000) ADD(smart_slow, 1);
        if (ms > READ(smart_max)) __atomic_store_n(&smart_max, ms, __ATOMIC_RELAXED);
    }""")
# A15. Measure the parts on either side of the previous TLS-only timer.
shutil.copyfile(HERE / "startup.h", native / "startup.h")
proxy = native / "proxy.c"
replace(native / "conev.h", "    unsigned smart_started;",
        "    unsigned smart_started, smart_dial;")
replace(proxy, 'extern void smart_received(size_t bytes);', '')
replace(proxy, '#include "proxy.h"', """#include "proxy.h"
#include "startup.h"
extern void smart_received(struct eval *val, size_t bytes);
extern void smart_connected(unsigned elapsed, int failed, const struct sockaddr_in6 *peer);""")
replace(proxy, "    int status = connect(sfd, &addr.sa, SA_SIZE(&addr));",
        """    unsigned began = smart_clock();
    int status = connect(sfd, &addr.sa, SA_SIZE(&addr));""")
replace(proxy, """        uniperror("connect");
        close(sfd);""", """        if (next == EV_CONNECT && ntohs(addr.in6.sin6_port) == 443)
            smart_connected(smart_clock() - began, get_e(), &dst->in6);
        uniperror("connect");
        close(sfd);""")
replace(proxy, "    pair->flag = FLAG_CONN;\n    val->type = EV_IGNORE;",
        "    pair->flag = FLAG_CONN;\n    pair->smart_dial = began;\n    val->type = EV_IGNORE;")
replace(proxy, "    if (resp_error(val->pair->fd,", """    if (ntohs(val->in6.sin6_port) == 443)
        smart_connected(smart_clock() - val->smart_dial, error, &val->in6);
    if (resp_error(val->pair->fd,""")
for src in (proxy, extend):
    replace(src, "smart_received(n);", "smart_received(val, n);")
replace(extend, """    ssize_t sn = send(pair->fd, buffer, n, 0);
    if (n != sn) {
        uniperror("send");
        return -1;
    }
    to_tunnel(pair);""", """    to_tunnel(pair);
    int queued = smart_first_write(pool, val, buffer, (size_t)n);
    if (queued < 0) return -1;
    if (queued > 0) ADD(first_queued, 1);""")
replace(extend, "    if (n < 1) {\n        if (n) uniperror(\"recv\");",
        "    if (n < 0 && (get_e() == EAGAIN || get_e() == EINTR)) return 0;\n    if (n < 1) {\n        if (n) uniperror(\"recv\");")
# Don't hold up short local HTTPS replies while waiting for Android ACKs.
replace(hev / "src/hev-socks5-session-tcp.c", "    tcp_arg (pcb, self);",
        "    if (pcb->local_port == 443) tcp_nagle_disable (pcb);\n    tcp_arg (pcb, self);")
# A16. Only addresses observed on this live SOCKS loop can qualify.
shutil.copyfile(HERE / "media_retry.h", native / "media_retry.h")
events = native / "conev.h"
replace(events, "    EV_DESYNC\n", "    EV_DESYNC,\n    EV_MEDIA_TIMER\n")
replace(events, '    "EV_DESYNC"\n', '    "EV_DESYNC",\n    "EV_MEDIA_TIMER"\n')
replace(events, "    struct eval *pair;", """    struct eval *pair, *owner, *aux;
    unsigned char backup;""")
replace(native / "conev.c", "    if (val->pair) {", """    if (val->aux) {
        struct eval *aux = val->aux;
        val->aux = aux->owner = NULL;
        del_event(pool, aux);
    }
    if (val->owner) {
        val->owner->aux = NULL;
        val->owner = NULL;
    }
    if (val->pair) {""")
replace(proxy, "int create_conn(struct poolhd *pool,", """#include "media_retry.h"
int create_conn(struct poolhd *pool,""")
replace(proxy, "    pair->smart_dial = began;", """    pair->smart_dial = began;
    if (next == EV_CONNECT && status < 0 && pair->in6.sin6_port == htons(443))
        arm_media(pool, pair);""")
replace(proxy, "    while (NOT_EXIT) {", "    reset_nodes();\n    while (NOT_EXIT) {")
replace(proxy, '    LOG(LOG_S, "exit\\n");', '    reset_nodes();\n    LOG(LOG_S, "exit\\n");')
replace(proxy, """            case EV_CONNECT:
                if (on_connect(pool, val, etype & POLLERR))""", """            case EV_MEDIA_TIMER:
                start_extra(pool, val);
                continue;
            case EV_CONNECT:
                if (settle_media(pool,val,etype & (POLLERR|POLLHUP|POLLRDHUP))) continue;
                if (on_connect(pool, val, etype & (POLLERR|POLLHUP|POLLRDHUP)))""")
replace(proxy, """    if (ntohs(val->in6.sin6_port) == 443)
        smart_connected""", """    if (e && !error) error = ECONNRESET;
    if (ntohs(val->in6.sin6_port) == 443)
        smart_connected""")
# With level-triggered epoll unread datagrams get another turn.
replace(proxy, "    size_t data_len = bfsize;", "    size_t data_len = bfsize;\n    unsigned budget = 32;")
replace(proxy, "        if (ns < 0) {\n            uniperror(\"sendto\");", """        if (ns < 0) {
            if (udp_backpressure(get_e())) return 0;
            uniperror("sendto");""")
replace(proxy, """    } while(1);
    return 0;
}


static inline int on_request""", """    } while (--budget);
    if (!budget) __atomic_fetch_add(&udp_yields,1,__ATOMIC_RELAXED);
    return 0;
}


static inline int on_request""")
replace(proxy, "            if (*(data + 2) != 0)", "            if (n < 3 || *(data + 2) != 0)")
replace(desync, "dp.parts_n >= 4 ? 8 : 500", "dp.parts_n >= 4 ? 8 : 16")
replace(events, "    unsigned char backup;", """    unsigned char backup, has_down;
    unsigned burst_at, last_down, burst_left;""")
replace(proxy, "        if (val->smart_video) smart_received(val, n);", """        if (val->smart_video) {
            smart_received(val,n);
            burst_in(val,n,smart_clock(),0);
        } else if (pair->smart_video) burst_out(pair,n,smart_clock());""")
replace(proxy, "            ns = udp_hook(val->pair,", """            if (val->pair->in6.sin6_port == htons(443))
                burst_out(val->pair,n-offs,smart_clock());
            ns = udp_hook(val->pair,""")
replace(proxy, "            memset(buffer, 0, S_SIZE_I6);", """            if (val->in6.sin6_port == htons(443)) burst_in(val,n,smart_clock(),3);
            memset(buffer, 0, S_SIZE_I6);""")
# A17. A plain QUIC flow in the local ALT10 profile never needs a SOCKS session.
shutil.copyfile(HERE / "initial.h", hev / "src/smart-initial.h")
shutil.copyfile(HERE / "fast_udp.h", hev / "src/fast_udp.h")
code = session.read_text()
begin = code.index("    if (self->pcb->local_port == 443 && self->startup_bytes")
finish = code.index("    res = sock_to_lwip_addr",begin)
record = code[begin:finish]
code = code[:begin] + "    smart_udp_received (self, res);\n\n" + code[finish:]
session.write_text(code)
replace(session, "static int\nhev_socks5_session_udp_fwd_f (", """
static void
smart_udp_received (HevSocks5SessionUDP *self, unsigned res)
{
""" + record + """}
#include "fast_udp.h"
static int
hev_socks5_session_udp_fwd_f (""")
tunnel = hev / "src/hev-socks5-tunnel.c"
replace(tunnel, "    hev_socks5_session_run (s);", """    extern int smart_run_quic (HevSocks5SessionUDP *);
    if (HEV_OBJECT_GET_CLASS (s) != HEV_SOCKS5_SESSION_UDP_TYPE ||
        !smart_run_quic (HEV_SOCKS5_SESSION_UDP (s)))
        hev_socks5_session_run (s);""")
# Keep pbuf lengths consistent when Android delivers a short packet.
replace(tunnel, "        stat_tx_packets++;", """        pbuf_realloc (buf, (u16_t)s);
        stat_tx_packets++;""")
replace(jni, "extern int smart_udp_mode;", """#include <stdint.h>
extern int smart_fast_enabled;
extern uint64_t smart_fast_bytes;
extern unsigned smart_fast[8];
extern int smart_udp_mode;""")
replace(jni, "    smart_udp_mode = name", """    smart_fast_enabled = name && (!strcmp(name, "/early-fast.yml") || !strcmp(name, "/alt10-fast.yml") || !strcmp(name, "/youtube-auto-fast.yml"));
    for (unsigned i=0;i<8;i++) __atomic_store_n(&smart_fast[i],0,__ATOMIC_RELAXED);
    __atomic_store_n(&smart_fast_bytes,0,__ATOMIC_RELAXED);
    smart_udp_mode = name""")
replace(jni, "jlong array[13];", "jlong array[22];")
replace(jni, "array[12] = __atomic_load_n(&smart_max_bulk_udp, __ATOMIC_RELAXED);",
        """array[12] = __atomic_load_n(&smart_max_bulk_udp, __ATOMIC_RELAXED);
    for (unsigned i=0;i<8;i++) array[13+i] = __atomic_load_n(&smart_fast[i],__ATOMIC_RELAXED);
    array[21] = __atomic_load_n(&smart_fast_bytes,__ATOMIC_RELAXED);""")
replace(jni, "NewLongArray (env, 13)", "NewLongArray (env, 22)")
replace(jni, "res, 0, 13, array", "res, 0, 22, array")
# A19. Use the existing two-socket connect race after an earlier response.
# No additional payload is sent and the successful socket is selected before tunnelling.
replace(events, "unsigned char smart_video, smart_pending;", "unsigned char smart_video, smart_pending, smart_start;")
replace(extend, "        if (host && len > 0 && !val->pair->smart_video", """        if (READ(early_mode) && host && len > 0 && val->pair->in6.sin6_port == htons(443) &&
            smart_start_host(host, (size_t)len)) val->pair->smart_start = 1;
        if (host && len > 0 && !val->pair->smart_video""")
replace(extend, "    if (val->smart_video) {\n        smart_received(val, n);", """    if (val->smart_start && READ(early_mode) &&
        smart_reply_header((const unsigned char *)buffer,(size_t)n)) {
        media_early(&val->in6,smart_clock());
        ADD(early_responses, 1);
    }
    if (val->smart_video) {
        smart_received(val, n);""")
# Measure from the first enqueued payload until SOCKS completes or the connection closes.
tcp_src = hev / "src/hev-socks5-session-tcp.c"
shutil.copyfile(HERE / "queue_wait.h", hev / "src/queue_wait.h")
replace(tcp_src.with_suffix(".h"), "    HevRingBuffer *buffer;", """    HevRingBuffer *buffer;
    unsigned setup_first;
    unsigned char setup_pending, setup_done;""")
replace(tcp_src, '#include "hev-socks5-session-tcp.h"', '#include "hev-socks5-session-tcp.h"\n#include "queue_wait.h"')
replace(tcp_src, "    if (!self->queue) {\n        self->queue = p;", """    if (!self->setup_done && !self->setup_pending && pcb->local_port == 443 && p->tot_len) {
        self->setup_first = setup_now();
        self->setup_pending = 1;
    }
    if (!self->queue) {
        self->queue = p;""")
replace(tcp_src, "    self->buffer = hev_ring_buffer_alloca", "    setup_end(self, 1);\n    self->buffer = hev_ring_buffer_alloca")
replace(tcp_src, '    LOG_D ("%p socks5 session tcp destruct", self);', '    LOG_D ("%p socks5 session tcp destruct", self);\n    setup_end(self, 0);')
replace(jni,"extern int smart_fast_enabled;", "extern unsigned smart_setup[9];\nextern int smart_fast_enabled;")
replace(jni,"    smart_fast_enabled = name", """    for (unsigned i=0;i<9;i++) __atomic_store_n(&smart_setup[i],0,__ATOMIC_RELAXED);
    smart_fast_enabled = name""")
replace(jni,"jlong array[22];","jlong array[31];")
replace(jni,"    res = (*env)->NewLongArray (env, 22);", """    for (unsigned i=0;i<9;i++) array[22+i] = __atomic_load_n(&smart_setup[i],__ATOMIC_RELAXED);
    res = (*env)->NewLongArray (env, 31);""")
replace(jni,"res, 0, 22, array","res, 0, 31, array")
replace(tcp_src, "    setup_end(self, 1);", "    smart_recovered(self);\n    setup_end(self, 1);")
replace(tunnel, "        hev_socks5_session_run (s);", """        hev_socks5_session_run (s);
    if (HEV_OBJECT_GET_CLASS (s) == HEV_SOCKS5_SESSION_TCP_TYPE) {
        extern void smart_finish_tcp(HevSocks5SessionTCP *);
        smart_finish_tcp(HEV_SOCKS5_SESSION_TCP(s));
    }""")
replace(tunnel, "    tcp = tcp_new_ip_type (IPADDR_TYPE_ANY);", """    extern void smart_reset_runs(void);
    smart_reset_runs();
    tcp = tcp_new_ip_type (IPADDR_TYPE_ANY);""")
replace(jni,"jlong array[31];","jlong array[38];")
replace(jni,"    res = (*env)->NewLongArray (env, 31);", """    extern unsigned smart_paced;
    array[31] = __atomic_load_n(&smart_paced,__ATOMIC_RELAXED);
    for (unsigned i=0;i<6;i++) array[32+i] = __atomic_load_n(&smart_udp_ip[i],__ATOMIC_RELAXED);
    res = (*env)->NewLongArray (env, 38);""")
replace(jni,"res, 0, 31, array","res, 0, 38, array")
# A27. Let other sessions run during long, continuous UDP bursts.
# Yield outside the mutex and only after the current packet was released.
for direction in ("b", "f"):
    replace(session, f"""    for (;;) {{
        if (hev_socks5_session_udp_fwd_{direction} (self) < 0)
            break;
    }}""", f"""    unsigned remaining = 32;
    for (;;) {{
        if (hev_socks5_session_udp_fwd_{direction} (self) < 0)
            break;
        if (--remaining == 0) {{
            remaining = 32;
            hev_task_yield (HEV_TASK_YIELD);
        }}
    }}""")

# A30. The same receiver handles the fast and standard paths.
shutil.copyfile(HERE / "receive_window.h", session.parent / "receive_window.h")
replace(session.with_suffix(".h"), "    unsigned first_ms, startup_bytes;", """    unsigned first_ms, startup_bytes;
    unsigned receive_first, receive_last, receive_gap;""")
replace(session, "unsigned smart_udp_ip[6];", """#include "receive_window.h"
unsigned smart_receive_hist[9];
unsigned smart_udp_ip[6];""")
replace(session, "        self->startup_bytes += (unsigned)res;", """        smart_receive_window(self->startup_bytes, res, smart_now_ms(),
            &self->receive_first, &self->receive_last, &self->receive_gap, smart_receive_hist);
        self->startup_bytes += (unsigned)res;""")
replace(jni,"extern unsigned smart_udp_ip[6];", "extern unsigned smart_udp_ip[6], smart_receive_hist[9];")
replace(jni,"    for (unsigned i=0;i<6;i++) __atomic_store_n(&smart_udp_ip[i],0,__ATOMIC_RELAXED);",
    """    for (unsigned i=0;i<6;i++) __atomic_store_n(&smart_udp_ip[i],0,__ATOMIC_RELAXED);
    for (unsigned i=0;i<9;i++) __atomic_store_n(&smart_receive_hist[i],0,__ATOMIC_RELAXED);""")
replace(jni,"jlong array[38];","jlong array[47];")
replace(jni,"    res = (*env)->NewLongArray (env, 38);", """    for (unsigned i=0;i<9;i++) array[38+i] = __atomic_load_n(&smart_receive_hist[i],__ATOMIC_RELAXED);
    res = (*env)->NewLongArray (env, 47);""")
replace(jni,"res, 0, 38, array","res, 0, 47, array")
subprocess.run([sys.executable, str(HERE / 'rust/apply.py'), str(dst)], check=True)
# Bundle complete buildable sources including all pinned native submodules.
revs = subprocess.check_output(["git","-C", str(dst),"submodule","status","--recursive"], text=True)
(dst / "REVISIONS.txt").write_text(BASE + " ByeDPIAndroid\n" + revs)
with zipfile.ZipFile(dst.parent / "Smart-Zapret-Host-v2.9.7-android-source.zip","w",zipfile.ZIP_DEFLATED) as z:
    for path in sorted(dst.rglob("*")):
        rel = path.relative_to(dst)
        if path.is_file() and ".git" not in rel.parts and ".github" not in rel.parts:
            z.write(path, "Smart-Zapret-Android/" + rel.as_posix())
    for path in HERE.iterdir():
        if path.is_file():
            z.write(path, "overlay/" + path.name)
