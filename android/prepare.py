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
replace(build, 'versionCode = 10', 'versionCode = 2090709')
replace(build, 'versionName = "1.2.0"', 'versionName = "2.9.7-android.9"')
replace(build, '    implementation("com.takisoft.preferencex:preferencex:1.1.0")', '')
replace(build, '        debug {', '        debug {\n            applicationIdSuffix = ".preview9"\n            resValue("string", "app_name", "Smart Zapret A9")')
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
replace(native / "extend.c", "struct sockaddr_ina *dst)\n{\n    if (val->recv_count)",
        """struct sockaddr_ina *dst)
{
    if (__atomic_load_n(&smart_tcp, __ATOMIC_RELAXED) &&
        smart_initial((const unsigned char *)buffer, n, ntohs(dst->in6.sin6_port))) {
        ADD(initials, 1);
        return n;
    }
    if (val->recv_count)""")
replace(build, '        release {', '        release {\n            resValue("string", "app_name", "Smart Zapret Host")')
replace(dst / "build.gradle.kts", 'version "8.3.0"', 'version "8.7.3"')
replace(dst / "gradle/wrapper/gradle-wrapper.properties", "gradle-8.4-bin.zip",
        "gradle-8.9-bin.zip\ndistributionSha256Sum=d725d707bfabd4dfdc958c624003b3c80accc03f7037b5122c4b1d0ef15cecab")
hev = main / "jni/hev-socks5-tunnel"
udp = hev / "third-part/lwip/src/core/udp.c"
jni = hev / "src/hev-jni.c"
replace(udp, "void\nudp_input(", """int smart_youtube_only;
unsigned smart_rejected;
void
udp_input(""")
replace(udp, "    if (pbuf_remove_header(p, UDP_HLEN)) {", """#if LWIP_ICMP && LWIP_ICMP6
    /* Only the dedicated YouTube VPN session opts into fast UDP failure. */
    if (smart_youtube_only && dest == 443 && !broadcast &&
        !ip_addr_ismulticast(ip_current_dest_addr()) &&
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
extern int smart_youtube_only;
extern unsigned smart_rejected;""")
replace(jni, "    hev_socks5_tunnel_main (tdata->path, tdata->fd);", """    const char *name = strrchr(tdata->path, '/');
    smart_youtube_only = name && strcmp(name, "/youtube-tcp.yml") == 0;
    __atomic_store_n(&smart_rejected, 0, __ATOMIC_RELAXED);
    hev_socks5_tunnel_main (tdata->path, tdata->fd);""")
replace(jni, "jlong array[4];", "jlong array[5];")
replace(jni, "array[3] = rx_bytes;", """array[3] = rx_bytes;
    array[4] = __atomic_load_n(&smart_rejected, __ATOMIC_RELAXED);""")
replace(jni, "NewLongArray (env, 4)", "NewLongArray (env, 5)")
replace(jni, "res, 0, 4, array", "res, 0, 5, array")
core = udp.parent
replace(core / "ipv4/icmp.c", "    ip4_output_if(q, NULL, &iphdr_src,", """    /* The virtual interface has only a loopback address. */
    extern int smart_youtube_only;
    ip4_addr_t peer;
    ip4_addr_copy(peer, iphdr->dest);
    ip4_output_if(q, (smart_youtube_only && type == ICMP_DUR && code == ICMP_DUR_PORT) ? &peer : NULL, &iphdr_src,""")
replace(core / "ipv6/icmp6.c", "  reply_src = ip_2_ip6(ip6_select_source_address(netif, reply_dest));", """  extern int smart_youtube_only;
  reply_src = (smart_youtube_only && type == ICMP6_TYPE_DUR && code == ICMP6_DUR_PORT)
      ? ip6_current_dest_addr() : ip_2_ip6(ip6_select_source_address(netif, reply_dest));""")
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
