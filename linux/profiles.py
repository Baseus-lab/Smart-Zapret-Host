"""Flowseal zapret2/zapret DPI bypass profiles, domain lists, probes, and auto-selection."""
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import re
import shutil
import ssl
import sys
import tempfile
import time
import urllib.error
import urllib.request

import core

DEFAULT_PROFILE = "flowseal-general"

LIST_GOOGLE = """youtube.com
youtu.be
googlevideo.com
ytimg.com
ytimg.l.google.com
ggpht.com
yt3.ggpht.com
yt4.ggpht.com
yt3.googleusercontent.com
youtubei.googleapis.com
youtube.googleapis.com
youtubeembeddedplayer.googleapis.com
jnn-pa.googleapis.com
youtube-nocookie.com
youtube-ui.l.google.com
wide-youtube.l.google.com
youtubekids.com
yt-video-upload.l.google.com
music.youtube.com
play.google.com
fonts.googleapis.com
www.gstatic.com
gstatic.com
"""

LIST_GENERAL = """# SoundCloud (web, API v2, HLS/progressive audio CDN, artwork)
soundcloud.com
sndcdn.com
api-v2.soundcloud.com
api.soundcloud.com
api-auth.soundcloud.com
cf-hls-media.sndcdn.com
cf-media.sndcdn.com
cf-preview-media.sndcdn.com
i1.sndcdn.com
a-v2.sndcdn.com
style.sndcdn.com
w.soundcloud.com
m.soundcloud.com
soundcloud.app.goo.gl

# Discord (Web, Gateway, CDN, Media, Voice signaling)
discord.com
discordapp.com
discordapp.net
discord.gg
discord.media
discord.co
discord.app
discord.design
discord.dev
discord.gift
discord.gifts
discord.new
discord.store
discord.status
discord-activities.com
discordactivities.com
discordcdn.com
discordmerch.com
discordpartygames.com
discordsays.com
discordsez.com
discordstatus.com
dis.gd
stable.dl2.discordapp.net
discord-attachments-uploads-prd.storage.googleapis.com

# Twitch & Emotes
twitch.tv
ttvnw.net
jtvnw.net
live-video.net
twitchcdn.net
twitchsvc.net
ext-twitch.tv
frankerfacez.com
ffzap.com
betterttv.net
7tv.app
7tv.io

# Telegram (Web & Desktop/API web endpoints)
telegram.org
t.me
telegram.me
web.telegram.org
tdesktop.com
telesco.pe
cdn-telegram.org
telegra.ph

# Cloudflare / DoH / ECH
^dns.google
^dns.quad9.net
^dns.nextdns.io
^cloudflare-dns.com
cloudflare-ech.com
encryptedsni.com
cloudflareaccess.com
cloudflareinsights.com
cloudflarestorage.com
cloudflarestream.com
cloudfront.net
"""

LIST_EXCLUDE = """# Domestic, local, and non-blocked services
localhost
localdomain
gosuslugi.ru
sberbank.ru
online.sberbank.ru
tbank.ru
tinkoff.ru
alfabank.ru
vtb.ru
yandex.ru
ya.ru
vk.com
vk.ru
ok.ru
ozon.ru
wildberries.ru
wb.ru
mail.ru
avito.ru
kinopoisk.ru
rutube.ru
microsoft.com
live.com
office.com
steampowered.com
steamcommunity.com
"""

IPSET_EXCLUDE = """0.0.0.0/8
10.0.0.0/8
100.64.0.0/10
127.0.0.0/8
169.254.0.0/16
172.16.0.0/12
192.168.0.0/16
224.0.0.0/4
240.0.0.0/4
::1/128
fc00::/7
fe80::/10
"""

DOMAIN_LISTS = {
    "list-google.txt": LIST_GOOGLE,
    "list-general.txt": LIST_GENERAL,
    "list-exclude.txt": LIST_EXCLUDE,
    "ipset-exclude.txt": IPSET_EXCLUDE,
}

SYSCTL_CONF_TEXT = """# Managed by Smart Zapret Host
# Required for tcp_ts=-600000 (bad TCP timestamp fooling) to work reliably
net.ipv4.tcp_timestamps = 1

# Prevent NFQUEUE packet drops under high YouTube/Discord throughput bursts
net.core.rmem_max = 16777216
net.core.wmem_max = 16777216
net.core.netdev_max_backlog = 4096

# Ensure conntrack table doesn't fill up and silently drop bypass rules
net.netfilter.nf_conntrack_max = 262144
"""

WSSIZE_RETRY_LUA = """local budgets, budget_count = {}, 0
local reset_limit, reset_period, destination_limit = 8, 10, 256

local function allow_reset(desync)
    local dis, now = desync.dis, os.time()
    local dst = dis.ip and dis.ip.ip_dst or dis.ip6 and dis.ip6.ip6_dst
    local hostname = desync.track.hostname

    if not dst or type(hostname) ~= "string" or hostname == "" then return false end
    for key, entry in pairs(budgets) do
        if now < entry.start or now - entry.start >= reset_period then
            budgets[key], budget_count = nil, budget_count - 1
        end
    end

    local key = tostring(#dst) .. ":" .. dst .. tostring(dis.tcp.th_dport)
    local entry = budgets[key]

    if not entry then
        if budget_count >= destination_limit then return false end
        entry = {start = now, count = 0}
        budgets[key], budget_count = entry, budget_count + 1
    end

    if entry.count >= reset_limit then return false end
    entry.count = entry.count + 1
    return true
end

function wssize_first_retry(ctx, desync)
    local dis, track = desync.dis, desync.track
    local tcp = dis.tcp

    if not ctx or not b_ipcache_hostname or not tcp or not track or
       not track.lua_state or dis.frag or dis.frag_off then return end

    if not desync.outgoing then
        instance_cutoff(ctx, false)
        return
    end

    local state = track.lua_state.wssize_first_retry
    if state and (state.syn_seen or state.failed) then
        instance_cutoff(ctx)
        return
    end

    local is_syn = bitand(tcp.th_flags, TH_SYN + TH_ACK + TH_RST) == TH_SYN
    if not is_syn and (desync.l7payload ~= "tls_client_hello" or
       bitand(tcp.th_flags, TH_SYN + TH_ACK + TH_FIN + TH_RST) ~= TH_ACK or
       #(dis.payload or "") == 0) then return end

    if find_tcp_option(tcp.options, TCP_KIND_MD5) or
       find_tcp_option(tcp.options, TCP_KIND_AO) then return end

    if not state then
        state = {}
        track.lua_state.wssize_first_retry = state
    end

    if is_syn then
        state.syn_seen = true
        instance_cutoff(ctx)
        return
    end

    if state.reset_sent and os.time() - state.reset_sent_at >= 2 then
        state.failed = true
        instance_cutoff(ctx)
        return
    end

    if not state.reset_sent then
        local server = track.pos and track.pos.server and track.pos.server.tcp
        if not server or server.seq0 == nil or not allow_reset(desync) then return end

        local reset = deepcopy(dis)
        dis_reverse(reset)
        reset.payload, reset.tcp.options = "", {}
        reset.tcp.th_flags, reset.tcp.th_win = TH_RST, 0

        if not rawsend_dissect(reset, {ifout = desync.ifin, fwmark = 0}) then
            state.failed = true
            instance_cutoff(ctx)
            return
        end

        state.reset_sent = true
        state.reset_sent_at = os.time()

        reset = deepcopy(dis)
        reset.payload, reset.tcp.options = "", {}
        reset.tcp.th_flags, reset.tcp.th_win = TH_RST + TH_ACK, 0
        rawsend_dissect(reset, rawsend_opts_base(desync))
    end

    execution_plan_cancel(ctx)
    return VERDICT_DROP
end
"""

_Z2_HEADER = """--ipcache-hostname=1
--lua-init=@/opt/zapret2/lua/wssize-retry.lua
--blob=zero4:0x00000000
--blob=tls_google:@/opt/zapret2/files/fake/tls_clienthello_www_google_com.bin
--blob=tls_ru:@/opt/zapret2/files/fake/tls_clienthello_vk_com.bin
--blob=quic_google:@/opt/zapret2/files/fake/quic_initial_www_google_com.bin
--blob=stun_blob:@/opt/zapret2/files/fake/stun.bin
--blob=discord_udp:@/opt/zapret2/files/fake/discord-ip-discovery-with-port.bin
--template=i --ipset-exclude=/opt/zapret2/lists/ipset-exclude.txt --new
--template=h --hostlist-exclude=/opt/zapret2/lists/list-exclude.txt --hostlist-exclude=/opt/zapret2/lists/list-exclude-user.txt --import=i --new
--filter-udp=443 --filter-l7=quic --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=quic_initial --lua-desync=fake:blob=quic_google:repeats=6 --new
--filter-udp=19294-19344,50000-50100 --filter-l7=discord,stun --import=i --payload=discord_ip_discovery,stun --lua-desync=fake:blob=discord_udp:repeats=6 --new
--filter-udp=443 --filter-l7=quic --hostlist-domains=googlevideo.com --payload=quic_initial --lua-desync=drop --new"""

_Z2_YT_WS = "--filter-tcp=443 --hostlist-domains=googlevideo.com --import=h --payload=all --lua-desync=wssize_first_retry --lua-desync=wssize_fixer:wsize=1:scale=1 --payload=tls_client_hello"

_V1_HEADER = """--filter-udp=443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt --hostlist=/opt/zapret/lists/list-google.txt --hostlist-exclude=/opt/zapret/lists/list-exclude.txt --hostlist-exclude=/opt/zapret/lists/list-exclude-user.txt --ipset-exclude=/opt/zapret/lists/ipset-exclude.txt --dpi-desync=fake --dpi-desync-repeats=6 --dpi-desync-fake-quic=/opt/zapret/files/fake/quic_initial_www_google_com.bin --new
--filter-udp=19294-19344,50000-50100 --filter-l7=discord,stun --ipset-exclude=/opt/zapret/lists/ipset-exclude.txt --dpi-desync=fake --dpi-desync-repeats=6 --new"""

_V1_EX = "--hostlist-exclude=/opt/zapret/lists/list-exclude.txt --hostlist-exclude=/opt/zapret/lists/list-exclude-user.txt --ipset-exclude=/opt/zapret/lists/ipset-exclude.txt"
_V1_FAKE_TLS = "/opt/zapret/files/fake/tls_clienthello_www_google_com.bin"

PROFILES = (
    {
        "id": "flowseal-general",
        "title": "Flowseal General",
        "desc": "Multisplit + SeqOvl 681 + YouTube WS (универсальный, быстрый)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=multisplit:pos=1:seqovl=568:seqovl_pattern=tls_ru",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=multisplit --dpi-desync-split-pos=1,midsld --dpi-desync-split-seqovl=681 --dpi-desync-split-seqovl-pattern={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,multisplit --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq --dpi-desync-repeats=4 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-yt-ws-fake",
        "title": "YouTube WS Fake + BadSeq",
        "desc": "YouTube WS + Fake BadSeq + Multidisorder (усиленный обход видео YouTube)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:repeats=5 --lua-desync=multidisorder:pos=1,midsld --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=multisplit:pos=1:seqovl=568:seqovl_pattern=tls_ru",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq --dpi-desync-badseq-increment=-10000 --dpi-desync-repeats=5 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,multisplit --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq --dpi-desync-repeats=4 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-fake-tls-auto",
        "title": "Fake TLS Auto",
        "desc": "Fake TLS Auto + BadSeq + Multidisorder (против строгого ТСПУ)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:repeats=6 --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:repeats=6 --lua-desync=multidisorder:pos=1,midsld --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:repeats=6 --lua-desync=multidisorder:pos=1,midsld",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq --dpi-desync-badseq-increment=-10000 --dpi-desync-repeats=6 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq,md5sig --dpi-desync-repeats=6 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-alt-fakedsplit",
        "title": "ALT (FakeDSplit)",
        "desc": "Fake TLS + FakedSplit + BadTS (если провайдер режет BadSeq)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000:ip_id=zero:repeats=6 --lua-desync=fakedsplit:pos=1,sld+1,midsld+1:tcp_ts=-600000:seqovl=620:nofake4:ip_id=zero:repeats=5 --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000:ip_id=zero:repeats=5 --lua-desync=fakedsplit:pos=1,sld+1,midsld+1:tcp_ts=-600000:nofake4:ip_id=zero:repeats=5 --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000:ip_id=zero:repeats=6 --lua-desync=fakedsplit:pos=1,sld+1,midsld+1:tcp_ts=-600000:seqovl=620:nofake4:ip_id=zero:repeats=5 --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=fake:blob=tls_google:tcp_ts=-600000:repeats=6 --lua-desync=fakedsplit:tcp_ts=-600000:repeats=6",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,fakedsplit --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=ts --dpi-desync-repeats=6 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,fakedsplit --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=ts --dpi-desync-repeats=6 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-alt3-hostfakesplit",
        "title": "ALT3 (HostFakeSplit)",
        "desc": "Подмена SNI (HostFakeSplit) + BadTS (для SoundCloud/Discord)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000:ip_id=zero --lua-desync=hostfakesplit:host=www.google.com:tcp_ts=-600000:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000 --lua-desync=hostfakesplit:host=www.google.com:tcp_ts=-600000 --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_ts=-600000:ip_id=zero --lua-desync=hostfakesplit:host=www.google.com:tcp_ts=-600000:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=ya.ru:tcp_ts=-600000 --lua-desync=hostfakesplit:host=ya.ru:tcp_ts=-600000",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,fakedsplit --dpi-desync-split-pos=1,sniext+1,midsld --dpi-desync-fooling=ts --dpi-desync-repeats=5 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,fakedsplit --dpi-desync-split-pos=1,sniext+1,midsld --dpi-desync-fooling=ts --dpi-desync-repeats=5 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-alt11-badseq-multisplit",
        "title": "ALT11 (BadSeq + MultiSplit)",
        "desc": "BadSeq Fake TLS + MultiSplit (для мобильных сетей и CDN)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=multisplit:pos=sld,sld+3,endhost-1:seqovl=600:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:repeats=4 --lua-desync=multisplit:pos=sld,sld+3,endhost-1:seqovl=600:seqovl_pattern=tls_google --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6 --lua-desync=multisplit:pos=sld,sld+3,endhost-1:seqovl=600:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=4 --lua-desync=multisplit:pos=2",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,multisplit --dpi-desync-split-pos=2,midsld --dpi-desync-split-seqovl=600 --dpi-desync-split-seqovl-pattern={_V1_FAKE_TLS} --dpi-desync-fooling=badseq --dpi-desync-badseq-increment=-10000 --dpi-desync-repeats=6 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,multisplit --dpi-desync-split-pos=2 --dpi-desync-fooling=badseq --dpi-desync-badseq-increment=-10000 --dpi-desync-repeats=4 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-alt18-disorder-ttl",
        "title": "ALT18 (Disorder + TTL)",
        "desc": "Fake TLS с TTL=4 + Multidisorder (резервный при фильтрации TS/BadSeq)",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=fake:blob=tls_google:ip_ttl=4:repeats=4 --lua-desync=multidisorder:pos=1,midsld --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=fake:blob=tls_google:ip_ttl=4:repeats=3 --lua-desync=multidisorder:pos=1,midsld --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=fake:blob=tls_google:ip_ttl=4:repeats=4 --lua-desync=multidisorder:pos=1,midsld --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=fake:blob=tls_google:ip_ttl=4:repeats=3 --lua-desync=multidisorder:pos=1,midsld",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-ttl=4 --dpi-desync-repeats=4 --dpi-desync-fake-tls={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-ttl=4 --dpi-desync-repeats=3 --dpi-desync-fake-tls={_V1_FAKE_TLS}",
        )),
    },
    {
        "id": "flowseal-alt7-pure-multisplit",
        "title": "ALT7 (Pure MultiSplit)",
        "desc": "Чистый MultiSplit + SeqOvl без фейковых пакетов",
        "nfqws2_opt": _Z2_HEADER + "\n" + "\n".join((
            f"{_Z2_YT_WS} --lua-desync=multisplit:pos=2,sld+2,midsld+2,endhost-3:seqovl=600:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i --payload=tls_client_hello --lua-desync=multisplit:pos=2,sld+2,midsld+2,endhost-3:seqovl=600:seqovl_pattern=tls_google --new",
            "--filter-tcp=443 --hostlist=/opt/zapret2/lists/list-google.txt --import=h --payload=tls_client_hello --lua-desync=multisplit:pos=2,sld+2,midsld+2,endhost-3:seqovl=600:seqovl_pattern=tls_google:ip_id=zero --new",
            "--filter-tcp=80,443 --hostlist=/opt/zapret2/lists/list-general.txt --hostlist=/opt/zapret2/lists/list-general-user.txt --import=h --payload=tls_client_hello,http_req --lua-desync=multisplit:pos=2,sld+2,midsld+2,endhost-3:seqovl=600:seqovl_pattern=tls_google",
        )),
        "nfqws_opt": _V1_HEADER + "\n" + "\n".join((
            f"--filter-tcp=443 --hostlist=/opt/zapret/lists/list-google.txt {_V1_EX} --dpi-desync=multisplit --dpi-desync-split-pos=2,midsld --dpi-desync-split-seqovl=600 --dpi-desync-split-seqovl-pattern={_V1_FAKE_TLS} --new",
            f"--filter-tcp=80,443 --hostlist=/opt/zapret/lists/list-general.txt --hostlist=/opt/zapret/lists/list-general-user.txt {_V1_EX} --dpi-desync=multisplit --dpi-desync-split-pos=2,midsld --dpi-desync-split-seqovl=600 --dpi-desync-split-seqovl-pattern={_V1_FAKE_TLS}",
        )),
    },
)

_PROFILE_MAP = {p["id"]: p for p in PROFILES}
PROFILE_IDS = tuple(p["id"] for p in PROFILES)


def list_profiles():
    return [{"id": p["id"], "title": p["title"], "desc": p["desc"]} for p in PROFILES]


def get_profile(profile_id):
    prof = _PROFILE_MAP.get(profile_id)
    return dict(prof) if prof is not None else None


def _watchdog_override_text(service_name):
    return (
        "[Unit]\n"
        "After=network-online.target nss-lookup.target\n"
        "Wants=network-online.target\n"
        "StartLimitIntervalSec=0\n"
        "\n"
        "[Service]\n"
        "Restart=always\n"
        "RestartSec=2\n"
        f"ExecStartPre=-/opt/{service_name}/init.d/sysv/{service_name} stop\n"
        "OOMScoreAdjust=-500\n"
    )


def _format_config_value(key, value):
    if "\n" in value:
        return f'{key}="\n{value.strip()}\n"'
    return f"{key}={value}"


def _update_shell_config(existing_text, updates):
    """Update KEY=VALUE entries (including multi-line quoted values) while preserving unrelated lines."""
    lines = existing_text.splitlines() if existing_text else []
    result = []
    seen = set()
    key_re = re.compile(r"^([A-Za-z_][A-Za-z0-9_]*)=(.*)$")
    i = 0
    while i < len(lines):
        line = lines[i]
        match = key_re.match(line)
        if not match:
            result.append(line)
            i += 1
            continue
        key, rest = match.group(1), match.group(2)
        if key not in updates:
            result.append(line)
            i += 1
            continue
        # Skip continuation lines if the existing value is a multi-line quoted string.
        stripped = rest.lstrip()
        if stripped and stripped[0] in ('"', "'"):
            quote = stripped[0]
            # Count unescaped quotes on the rest of this line.
            if stripped.count(quote) == 1:
                i += 1
                while i < len(lines):
                    if quote in lines[i]:
                        break
                    i += 1
        if key not in seen:
            result.append(_format_config_value(key, updates[key]))
            seen.add(key)
        i += 1
    for key, value in updates.items():
        if key not in seen:
            result.append(_format_config_value(key, value))
    return "\n".join(result).rstrip("\n") + "\n"


def _config_updates_for(profile, service_name):
    if service_name == "zapret2":
        return {
            "FWTYPE": "nftables",
            "NFQWS2_ENABLE": "1",
            "NFQWS2_PORTS_TCP": "80,443,2053,2083,2087,2096,8443",
            "NFQWS2_PORTS_UDP": "443,19294-19344,50000-50100",
            "NFQWS2_TCP_PKT_OUT": "20",
            "NFQWS2_TCP_PKT_IN": "10",
            "NFQWS2_UDP_PKT_OUT": "5",
            "NFQWS2_UDP_PKT_IN": "3",
            "MODE_FILTER": "none",
            "FLOWOFFLOAD": "none",
            "INIT_APPLY_FW": "1",
            "DISABLE_IPV6": "0",
            "FILTER_TTL_EXPIRED_ICMP": "1",
            "NFQWS2_OPT": profile["nfqws2_opt"],
        }
    return {
        "FWTYPE": "nftables",
        "NFQWS_ENABLE": "1",
        "NFQWS_PORTS_TCP": "80,443,2053,2083,2087,2096,8443",
        "NFQWS_PORTS_UDP": "443,19294-19344,50000-50100",
        "NFQWS_TCP_PKT_OUT": "9",
        "NFQWS_TCP_PKT_IN": "3",
        "NFQWS_UDP_PKT_OUT": "9",
        "NFQWS_UDP_PKT_IN": "0",
        "MODE_FILTER": "none",
        "FLOWOFFLOAD": "none",
        "INIT_APPLY_FW": "1",
        "DISABLE_IPV6": "0",
        "FILTER_TTL_EXPIRED_ICMP": "1",
        "NFQWS_OPT": profile["nfqws_opt"],
    }


def _resolve_under_root(root_dir, abs_path):
    root = Path(root_dir)
    if str(root) == "/":
        return Path(abs_path)
    return root / abs_path.lstrip("/")


def _write_files_direct(file_map):
    for dest, content in file_map.items():
        dest_path = Path(dest)
        dest_path.parent.mkdir(parents=True, exist_ok=True)
        tmp_path = None
        try:
            with tempfile.NamedTemporaryFile(
                "w", dir=str(dest_path.parent), encoding="utf-8", delete=False
            ) as tmp:
                tmp.write(content)
                tmp_path = tmp.name
            os.chmod(tmp_path, 0o644)
            os.replace(tmp_path, dest_path)
            tmp_path = None
        finally:
            if tmp_path and os.path.exists(tmp_path):
                try:
                    os.unlink(tmp_path)
                except OSError:
                    pass


_ELEVATED_INSTALLER_SCRIPT = r"""import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

manifest_path = sys.argv[1]
with open(manifest_path, "r", encoding="utf-8") as fh:
    data = json.load(fh)

for item in data["files"]:
    src = Path(item["src"])
    dst = Path(item["dst"])
    dst.parent.mkdir(parents=True, exist_ok=True)
    tmp = dst.parent / (dst.name + ".szh.tmp")
    shutil.copyfile(str(src), str(tmp))
    os.chmod(str(tmp), 0o644)
    os.replace(str(tmp), str(dst))

env = dict(os.environ, PATH="/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/sbin:/usr/local/bin", LC_ALL="C")

if data.get("apply_sysctl"):
    sysctl_bin = shutil.which("sysctl", path=env["PATH"])
    if sysctl_bin:
        subprocess.run([sysctl_bin, "-p", "/etc/sysctl.d/99-zapret.conf"], env=env,
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)

service_name = data["service_name"]
if data.get("systemd"):
    ctl = shutil.which("systemctl", path=env["PATH"])
    if ctl:
        if data.get("install_watchdog"):
            subprocess.run([ctl, "daemon-reload"], env=env, check=False)
        if data.get("restart"):
            res = subprocess.run([ctl, "restart", service_name + ".service"],
                                 env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                 encoding="utf-8", errors="replace")
            if res.returncode != 0:
                msg = (res.stderr or res.stdout or f"systemctl restart failed ({res.returncode})").strip()
                sys.stderr.write(msg + "\n")
                sys.exit(res.returncode)
elif data.get("restart"):
    init_script = Path("/etc/init.d/" + service_name)
    if init_script.is_file() and os.access(str(init_script), os.X_OK):
        res = subprocess.run([str(init_script), "restart"],
                             env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                             encoding="utf-8", errors="replace")
        if res.returncode != 0:
            msg = (res.stderr or res.stdout or f"init restart failed ({res.returncode})").strip()
            sys.stderr.write(msg + "\n")
            sys.exit(res.returncode)
"""


def apply_profile(profile_id, service_name="zapret2", gui=False, install_watchdog=True,
                  root_dir="/", restart=True, user_lists=None):
    """Write domain lists, update zapret2/zapret config, install watchdog+sysctl, and restart service."""
    profile = _PROFILE_MAP.get(profile_id)
    if profile is None:
        return False, "Неизвестный профиль: " + str(profile_id)
    if service_name not in core.NAMES:
        return False, "Неизвестная служба: " + str(service_name)

    base_dir = f"/opt/{service_name}"
    config_abs = f"{base_dir}/config"
    config_target = _resolve_under_root(root_dir, config_abs)
    try:
        existing_cfg = config_target.read_text(encoding="utf-8", errors="replace") if config_target.is_file() else ""
    except OSError:
        existing_cfg = ""

    config_updates = _config_updates_for(profile, service_name)
    updated_cfg = _update_shell_config(existing_cfg, config_updates)

    lists_to_write = dict(DOMAIN_LISTS)
    effective_user_lists = core.load_user_lists() if user_lists is None else user_lists
    for uname in (core.USER_GENERAL_LIST, core.USER_EXCLUDE_LIST):
        val = effective_user_lists.get(uname, "") if isinstance(effective_user_lists, dict) else ""
        lists_to_write[uname] = val if isinstance(val, str) else ""

    file_map = {str(config_target): updated_cfg}
    for filename, content in lists_to_write.items():
        file_map[str(_resolve_under_root(root_dir, f"{base_dir}/lists/{filename}"))] = content

    lua_files = {"wssize-retry.lua": WSSIZE_RETRY_LUA} if service_name == "zapret2" else {}
    for filename, content in lua_files.items():
        file_map[str(_resolve_under_root(root_dir, f"{base_dir}/lua/{filename}"))] = content

    if install_watchdog:
        override_abs = f"/etc/systemd/system/{service_name}.service.d/override.conf"
        file_map[str(_resolve_under_root(root_dir, override_abs))] = _watchdog_override_text(service_name)
        file_map[str(_resolve_under_root(root_dir, "/etc/sysctl.d/99-zapret.conf"))] = SYSCTL_CONF_TEXT

    is_real_root = str(Path(root_dir)) == "/"

    # Test / chroot mode: direct write, no privilege escalation or service calls.
    if not is_real_root:
        try:
            _write_files_direct(file_map)
        except OSError as exc:
            return False, "Ошибка записи файлов профиля: " + str(exc)
        return True, f"Профиль «{profile['title']}» применён ({service_name})."

    has_systemd = Path("/run/systemd/system").is_dir()

    # Running as root: write directly and apply sysctl/systemd.
    if os.geteuid() == 0:
        try:
            _write_files_direct(file_map)
        except OSError as exc:
            return False, "Ошибка записи файлов профиля: " + str(exc)
        if install_watchdog:
            sysctl_bin = core.binary("sysctl")
            if sysctl_bin:
                core.run([sysctl_bin, "-p", "/etc/sysctl.d/99-zapret.conf"], timeout=10)
        if has_systemd:
            ctl = core.binary("systemctl")
            if ctl:
                if install_watchdog:
                    core.run([ctl, "daemon-reload"], timeout=20)
                if restart:
                    code, out, err = core.run([ctl, "restart", service_name + ".service"], timeout=45)
                    if code:
                        return False, err or out or f"Не удалось перезапустить {service_name}.service"
        elif restart:
            ok, msg = core.change(service_name, "restart", gui=gui)
            if not ok:
                return False, msg
        return True, f"Профиль «{profile['title']}» применён ({service_name})."

    # Non-root on real system: prefer passwordless scoped polkit helper when installed.
    if core.helper_installed():
        payload = {
            "profile_id": profile_id,
            "service_name": service_name,
            "config_updates": config_updates,
            "lists": lists_to_write,
            "lua_files": lua_files,
            "install_watchdog": bool(install_watchdog),
            "restart": bool(restart),
        }
        code, out, err = core.run_helper(
            "apply-profile",
            stdin_text=json.dumps(payload),
            gui=gui,
            timeout=90,
        )
        if code:
            return False, err or out or f"Не удалось применить профиль (код {code})."
        return True, f"Профиль «{profile['title']}» применён ({service_name})."

    # Fallback: execute all privileged writes + sysctl + daemon-reload + restart in ONE prompt.
    elevator = core.binary("pkexec" if gui else "sudo")
    if not elevator or (not gui and not sys.stdin.isatty()):
        return False, "Нужны права администратора (pkexec или sudo) для применения профиля."

    stage_dir = tempfile.mkdtemp(prefix="szh-profile-")
    try:
        os.chmod(stage_dir, 0o755)
        manifest_files = []
        for idx, (dst, content) in enumerate(file_map.items()):
            src_path = Path(stage_dir) / f"f{idx}.dat"
            src_path.write_text(content, encoding="utf-8")
            os.chmod(src_path, 0o644)
            manifest_files.append({"src": str(src_path), "dst": dst})

        manifest_path = Path(stage_dir) / "manifest.json"
        manifest_path.write_text(json.dumps({
            "files": manifest_files,
            "service_name": service_name,
            "install_watchdog": bool(install_watchdog),
            "apply_sysctl": bool(install_watchdog),
            "systemd": bool(has_systemd),
            "restart": bool(restart),
        }), encoding="utf-8")
        os.chmod(manifest_path, 0o644)

        script_path = Path(stage_dir) / "apply.py"
        script_path.write_text(_ELEVATED_INSTALLER_SCRIPT, encoding="utf-8")
        os.chmod(script_path, 0o644)

        python_bin = sys.executable or core.binary("python3") or "/usr/bin/python3"
        cmd = [elevator, python_bin, "-I", str(script_path), str(manifest_path)]
        code, out, err = core.run(cmd, timeout=90)
        if code:
            return False, err or out or f"Не удалось применить профиль (код {code})."
        return True, f"Профиль «{profile['title']}» применён ({service_name})."
    except OSError as exc:
        return False, "Ошибка подготовки файлов профиля: " + str(exc)
    finally:
        shutil.rmtree(stage_dir, ignore_errors=True)


def _http_probe(url, timeout=4.0, method="GET", min_bytes=0, ok_max_status=499):
    """Perform a single HTTPS probe bypassing local proxies. Returns (ok, ms, status, nbytes, detail)."""
    t0 = time.monotonic()
    opener = urllib.request.build_opener(
        urllib.request.ProxyHandler({}),
        urllib.request.HTTPSHandler(context=ssl.create_default_context()),
    )
    req = urllib.request.Request(
        url,
        method=method,
        headers={
            "User-Agent": "Mozilla/5.0 (X11; Linux x86_64) SmartZapretHost/" + core.VERSION,
            "Accept": "*/*",
            "Connection": "close",
        },
    )
    try:
        with opener.open(req, timeout=timeout) as resp:
            status = int(getattr(resp, "status", 200) or 200)
            body = b""
            if method != "HEAD":
                if min_bytes > 0:
                    chunks = []
                    total = 0
                    while total < max(min_bytes, 32768):
                        chunk = resp.read(8192)
                        if not chunk:
                            break
                        chunks.append(chunk)
                        total += len(chunk)
                    body = b"".join(chunks)
                else:
                    body = resp.read(4096)
            ms = int(round((time.monotonic() - t0) * 1000))
            if not (200 <= status <= ok_max_status):
                return False, ms, status, len(body), f"HTTP {status}"
            if min_bytes > 0 and len(body) < min_bytes:
                kb = len(body) // 1024
                return False, ms, status, len(body), f"Обрыв на {kb} КБ (< 20 КБ)"
            if min_bytes > 0:
                return True, ms, status, len(body), f"HTTP {status} · {len(body) // 1024} КБ"
            return True, ms, status, len(body), f"HTTP {status}"
    except urllib.error.HTTPError as exc:
        ms = int(round((time.monotonic() - t0) * 1000))
        code = int(getattr(exc, "code", 0) or 0)
        if 200 <= code <= ok_max_status and min_bytes == 0:
            return True, ms, code, 0, f"HTTP {code}"
        return False, ms, code, 0, f"HTTP {code}"
    except Exception as exc:
        ms = int(round((time.monotonic() - t0) * 1000))
        reason = getattr(exc, "reason", exc)
        text = str(reason).strip() or type(exc).__name__
        if len(text) > 48:
            text = text[:45] + "…"
        return False, ms, 0, 0, text


def _probe_youtube(timeout):
    ok, ms, _, _, detail = _http_probe(
        "https://www.youtube.com/generate_204", timeout=timeout, ok_max_status=399
    )
    return {"id": "youtube", "name": "YouTube", "ok": ok, "ms": ms, "detail": detail}


def _probe_youtube_video(timeout):
    t0 = time.monotonic()
    ok1, ms1, _, _, d1 = _http_probe(
        "https://redirector.googlevideo.com/generate_204", timeout=timeout, ok_max_status=499
    )
    ok2, ms2, _, nbytes, d2 = _http_probe(
        "https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg",
        timeout=timeout, min_bytes=20000, ok_max_status=299,
    )
    ms = max(ms1, ms2) if (ok1 and ok2) else int(round((time.monotonic() - t0) * 1000))
    if ok1 and ok2:
        detail = f"CDN OK · {nbytes // 1024} КБ"
        return {"id": "youtube_video", "name": "YouTube Video CDN", "ok": True, "ms": ms, "detail": detail}
    if not ok1 and not ok2:
        detail = f"CDN: {d1}"
    elif not ok1:
        detail = f"googlevideo: {d1}"
    else:
        detail = f"ytimg: {d2}"
    return {"id": "youtube_video", "name": "YouTube Video CDN", "ok": False, "ms": ms, "detail": detail}


def _probe_soundcloud(timeout):
    ok1, ms1, _, _, d1 = _http_probe(
        "https://api-v2.soundcloud.com/version", timeout=timeout, ok_max_status=499
    )
    if not ok1:
        ok1, ms1, _, _, d1 = _http_probe(
            "https://soundcloud.com/", timeout=timeout, ok_max_status=499
        )
    ok2, ms2, _, _, d2 = _http_probe(
        "https://a-v2.sndcdn.com/assets/images/sc-icons/favicon-2cadd14bdb.ico",
        timeout=timeout, ok_max_status=499,
    )
    if not ok2:
        ok2, ms2, _, _, d2 = _http_probe(
            "https://i1.sndcdn.com/", timeout=timeout, ok_max_status=499
        )
    ok = ok1 and ok2
    ms = max(ms1, ms2)
    if ok:
        detail = f"API + CDN ({d1})"
    elif not ok1:
        detail = f"API: {d1}"
    else:
        detail = f"CDN: {d2}"
    return {"id": "soundcloud", "name": "SoundCloud", "ok": ok, "ms": ms, "detail": detail}


def _probe_discord(timeout):
    ok, ms, _, _, detail = _http_probe(
        "https://discord.com/api/v10/gateway", timeout=timeout, ok_max_status=499
    )
    return {"id": "discord", "name": "Discord", "ok": ok, "ms": ms, "detail": detail}


def _probe_telegram(timeout):
    ok, ms, _, _, detail = _http_probe(
        "https://web.telegram.org/", timeout=timeout, method="HEAD", ok_max_status=499
    )
    if not ok:
        ok, ms, _, _, detail = _http_probe(
            "https://web.telegram.org/", timeout=timeout, method="GET", ok_max_status=499
        )
    return {"id": "telegram", "name": "Telegram", "ok": ok, "ms": ms, "detail": detail}


def run_service_probes(timeout=4.0):
    """Run parallel HTTPS probes for YouTube, YouTube Video CDN, SoundCloud, Discord, and Telegram."""
    tasks = (
        _probe_youtube,
        _probe_youtube_video,
        _probe_soundcloud,
        _probe_discord,
        _probe_telegram,
    )
    with ThreadPoolExecutor(max_workers=len(tasks)) as pool:
        futures = [pool.submit(fn, timeout) for fn in tasks]
        return [fut.result() for fut in futures]


def _score_probes(results):
    weights = {
        "youtube_video": 60.0,
        "youtube": 15.0,
        "soundcloud": 20.0,
        "discord": 20.0,
        "telegram": 10.0,
    }
    by_id = {r["id"]: r for r in results}
    score = 0.0
    ok_latencies = []
    for pid, weight in weights.items():
        item = by_id.get(pid)
        if item and item["ok"]:
            score += weight
            ok_latencies.append(item["ms"])
    if ok_latencies:
        score -= (sum(ok_latencies) / len(ok_latencies)) / 100.0
    critical_all_ok = all(
        by_id.get(k, {}).get("ok", False)
        for k in ("youtube", "youtube_video", "soundcloud", "discord")
    )
    return score, critical_all_ok


def auto_select_profile(service_name="zapret2", gui=False, progress=None):
    """Iterate profiles in priority order, score via parallel probes, and pick the best working one."""
    best_id = None
    best_score = -1.0
    best_ok_count = 0
    best_title = ""
    last_applied = None
    total = len(PROFILES)

    for idx, prof in enumerate(PROFILES):
        pid = prof["id"]
        title = prof["title"]
        if callable(progress):
            try:
                progress(f"Проверка профиля {idx + 1}/{total}: {title}…")
            except Exception:
                pass

        ok, msg = apply_profile(
            pid,
            service_name=service_name,
            gui=gui,
            install_watchdog=(idx == 0),
        )
        if not ok:
            return False, best_id, f"Ошибка применения «{title}»: {msg}"
        last_applied = pid
        time.sleep(0.5)

        results = run_service_probes(timeout=4.0)
        score, critical_ok = _score_probes(results)
        ok_count = sum(1 for r in results if r["ok"])

        if score > best_score:
            best_score = score
            best_id = pid
            best_ok_count = ok_count
            best_title = title

        if critical_ok:
            return (
                True,
                pid,
                f"Подобран профиль «{title}» ({ok_count}/{len(results)} сервисов доступны).",
            )

    if best_id and best_ok_count > 0:
        if last_applied != best_id:
            if callable(progress):
                try:
                    progress(f"Применение лучшего профиля: {best_title}…")
                except Exception:
                    pass
            ok, msg = apply_profile(best_id, service_name=service_name, gui=gui, install_watchdog=False)
            if not ok:
                return False, best_id, f"Не удалось активировать «{best_title}»: {msg}"
        return (
            True,
            best_id,
            f"Выбран лучший профиль «{best_title}» ({best_ok_count}/5 сервисов доступны).",
        )

    return False, None, "Ни один профиль не прошёл проверку сервисов."
