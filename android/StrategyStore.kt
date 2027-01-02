// Smart Zapret Host, Android edition. GPL-3.0.
package io.github.dovecoteescapee.byedpi

import android.content.Context
import java.io.File

data class AltPreset(
    val id: String,
    val name: String,
    val subtitle: String,
    val args: String,
    val isCustom: Boolean = false
)

enum class HostFilterMode(val prefValue: String, val label: String) {
    ALL("all", "Все сайты"),
    WHITELIST("whitelist", "Только список"),
    BLACKLIST("blacklist", "Исключить список");

    companion object {
        fun fromPref(value: String?): HostFilterMode =
            values().firstOrNull { it.prefValue == value } ?: ALL
    }
}

object StrategyStore {
    private const val PREFS = "strategy"
    private const val KEY_ALT = "selected_alt"
    private const val KEY_CUSTOM_ARGS = "custom_args"
    private const val KEY_HOSTS_MODE = "hosts_mode"
    private const val KEY_USER_HOSTS = "user_hosts"

    const val CUSTOM_ID = "custom"
    const val DEFAULT_CUSTOM_ARGS = "-Kt,h -d1 -r1+s -Mh,d"

    val builtInPresets: List<AltPreset> = listOf(
        AltPreset("alt11_youtube", "ALT11 · YouTube TCP",
            "Два разбиения TLS без OOB, первая попытка для Wi-Fi", "-Kt,h -s1 -s3+s -r1+s"),
        AltPreset("alt12_compat", "ALT12 · Совместимость",
            "Разделение TLS-записи без подмены TTL и OOB", "-Kt,h -r1+s"),
        AltPreset("alt8_moscow", "ALT8 · MultiSplit",
            "Дробление SNI на несколько частей",
            "-Kt,h -o1 -s1+s -s3+s -s6+s -s9+s -s12+s -s15+s -s20+s -s30+s"),
        AltPreset("alt9_mobile", "ALT9 · Мобильный",
            "Кандидат для мобильных сетей · DisOOB и Split",
            "-Kt,h -q1+s -s25+s -o5+s -As"),
        AltPreset("alt10_tls", "ALT10 · TLS",
            "Мягкий режим без OOB и подмены TTL", "-Kt,h -s1 -r1+s"),
        AltPreset(
            id = "alt1_auto",
            name = "ALT1 · Авто-обход (Универсальный)",
            subtitle = "Многоступенчатый авто-подбор ByeDPI (Split + OOB + Fake + TLSRec)",
            args = "-Kt,h -s1 -o1 -Ar -o1 -At -f-1 -r1+s -As -s1 -o1+s -s-1 -An"
        ),
        AltPreset(
            id = "alt2_disorder",
            name = "ALT2 · Disorder + TLSRec",
            subtitle = "Перестановка пакетов + разбиение TLS-записи по SNI",
            args = "-Kt,h -d1 -r1+s -Mh,d"
        ),
        AltPreset(
            id = "alt3_split_oob",
            name = "ALT3 · Split + OOB (Быстрый)",
            subtitle = "Разбиение ClientHello + OOB-байт на SNI",
            args = "-Kt,h -s1 -o1+s -Mh,r"
        ),
        AltPreset(
            id = "alt4_fake_ttl",
            name = "ALT4 · Fake TTL + Disorder",
            subtitle = "Ложный пакет (TTL 3) + Disorder + TLSRec",
            args = "-Kt,h -f-1 -t3 -n www.iana.org -d1 -r1+s"
        ),
        AltPreset(
            id = "alt5_disoob",
            name = "ALT5 · DisOOB + Drop SACK",
            subtitle = "Обратный OOB + отброс SACK + автопереключение",
            args = "-Kt,h -q1 -Y -Ar,t,s -d1+s -r1+s"
        ),
        AltPreset(
            id = "alt6_fake_md5",
            name = "ALT6 · Fake MD5 (только вручную)",
            subtitle = "Фейк с TCP MD5-подписью + множественное разбиение",
            args = "-Kt,h -f-1 -S -t5 -s1 -s5+s -r1+s"
        ),
        AltPreset(
            id = "alt7_media_quic",
            name = "ALT7 · YouTube / Media + QUIC",
            subtitle = "Disorder + TLSRec + фейки UDP/QUIC для видео и голоса",
            args = "-Kt,h,u -d1 -r1+s -a3 -Y"
        )
    )

    // Core domains adapted from Smart-Zapret-Host lists/list-general.txt & list-google.txt
    val defaultWhitelistDomains: List<String> = listOf(
        "telegram.org", "t.me", "telegram.me", "telegram-cdn.org", "telegra.ph", "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "ggpht.com",
        "yt3.ggpht.com", "yt4.ggpht.com", "yt3.googleusercontent.com",
        "youtube-nocookie.com", "youtubekids.com", "youtubei.googleapis.com", "youtube.googleapis.com", "ytimg.l.google.com",
        "jnn-pa.googleapis.com", "discord.com", "discord.gg", "discordapp.com",
        "discordapp.net", "discordcdn.com", "discord.media", "discord.app",
        "discord.co", "discord.dev", "discord.gift", "discord.gifts",
        "discord.new", "discord.store", "discord.status", "discordstatus.com",
        "dis.gd", "discord-activities.com", "discordactivities.com",
        "twitch.tv", "live-video.net", "ttvnw.net", "jtvnw.net",
        "betterttv.net", "frankerfacez.com", "7tv.app", "7tv.io",
        "tr.rbxcdn.com", "rbxcdn.com", "api.findtheisle.com", "genoma-evrima.ru",
        "modrinth.com", "curseforge.com", "edge.forgecdn.net",
        "cloudflare-ech.com", "encryptedsni.com", "cloudfront.net",
        "instagram.com", "cdninstagram.com", "fbcdn.net", "x.com", "twitter.com", "twimg.com"
    )

    // Core exclusions adapted from Smart-Zapret-Host lists/list-exclude.txt
    val defaultBlacklistDomains: List<String> = listOf(
        "gosuslugi.ru", "gov.ru", "vk.com", "yandex.ru", "ya.ru", "yandex.net",
        "yandex.com", "yastatic.net", "mail.ru", "mts.ru", "habr.com",
        "dns-shop.ru", "citilink.ru", "boosty.to", "donationalerts.com",
        "2ip.ru", "3dnews.ru", "reg.ru", "lesta.ru", "tanki.su",
        "steampowered.com", "steamusercontent.com", "epicgames.com",
        "epicgames.dev", "unrealengine.com", "riotgames.com", "microsoft.com",
        "live.com", "msftconnecttest.com", "msftncsi.com", "nvidia.com"
    )

    private fun prefs(context: Context) =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)

    fun dns(context: Context, key: String = networkKey(context)): String =
        prefs(context).getString("dns_" + key, "").orEmpty().takeIf { DnsOptions.valid(it) } ?: ""
    fun setDns(context: Context, key: String, value: String): Boolean {
        if (key == "offline" || networkKey(context) != key || !DnsOptions.valid(value)) return false
        val store = prefs(context)
        val edit = store.edit()
        remember(context, key)
        if (value.isEmpty()) edit.remove("dns_" + key) else edit.putString("dns_" + key,value)
        if (networkKey(context) != key) return false
        edit.apply()
        return true
    }

    fun ipMode(context: Context, key: String = networkKey(context)): IpMode {
        val store = prefs(context)
        return IpMode.parse(store.getString("ipMode_" + key, null))
            ?: if (store.getBoolean("ipv4_" + key,false)) IpMode.V4 else IpMode.AUTO
    }
    fun setIpMode(context: Context, key: String, mode: IpMode): Boolean {
        if (key == "offline" || networkKey(context) != key) return false
        remember(context,key)
        prefs(context).edit().putString("ipMode_" + key,mode.name).apply()
        return true
    }
    fun ipPlan(context: Context, key: String = networkKey(context)): IpPlan {
        val mode = ipMode(context,key)
        if (SmartVpn.state == SmartVpn.State.ON && SmartVpn.activeKey == key &&
            SmartVpn.activeIp.mode == mode) return SmartVpn.activeIp
        return IpPlan.choose(mode,AndroidPath.read(context))
    }

    fun vpnScope(context: Context): VpnScope {
        val scope = prefs(context).getString("scope_" + networkKey(context), null)
        return VpnScope.values().firstOrNull { it.name == scope } ?: VpnScope.ALL
    }
    fun setScope(context: Context, scope: VpnScope) =
        prefs(context).edit().putString("scope_" + networkKey(context), scope.name).apply()
    fun isolated(context: Context) = vpnScope(context).youtubeOnly
    fun forceTcp(context: Context) = vpnScope(context).forced(mediaTcp(context))
    fun fastPref(context: Context) = prefs(context).getBoolean("fast_" + networkKey(context), true)
    fun setFastPref(context: Context, enabled: Boolean) {
        prefs(context).edit().putBoolean("fast_" + networkKey(context), enabled).apply()
    }
    fun earlyPref(context: Context) = prefs(context).getBoolean("early_" + networkKey(context), true)
    fun setEarlyPref(context: Context, enabled: Boolean) {
        prefs(context).edit().putBoolean("early_" + networkKey(context), enabled).apply()
    }
    private fun earlyMode(context: Context) = getHostFilterMode(context) == HostFilterMode.ALL && earlyPref(context)
    fun earlyTcp(context: Context) = getSelectedPresetId(context) == "alt10_tls" && earlyMode(context)
    private fun fastMode(context: Context) = !forceTcp(context) && getHostFilterMode(context) == HostFilterMode.ALL && fastPref(context)
    fun alt1Pref(context: Context) = prefs(context).getBoolean("a1_" + networkKey(context), false)
    fun setAlt1Pref(context: Context, enabled: Boolean) {
        prefs(context).edit().putBoolean("a1_" + networkKey(context), enabled).apply()
    }
    fun fastUdp(context: Context) = Playback.quick(getSelectedPresetId(context),
        !forceTcp(context) && getHostFilterMode(context) == HostFilterMode.ALL, alt1Pref(context), fastPref(context))
    fun mediaTcp(context: Context) = prefs(context).getBoolean("media_" + networkKey(context), false)
    fun setMediaTcp(context: Context, enabled: Boolean) {
        prefs(context).edit().putBoolean("media_" + networkKey(context), enabled).apply()
    }

    fun allPresets(context: Context): List<AltPreset> {
        val customArgs = getCustomArgs(context)
        return builtInPresets + AltPreset(
            id = CUSTOM_ID,
            name = "Свой профиль (Custom)",
            subtitle = customArgs.ifBlank { DEFAULT_CUSTOM_ARGS },
            args = customArgs.ifBlank { DEFAULT_CUSTOM_ARGS },
            isCustom = true
        )
    }

    fun settings(context: Context): String = listOf(
        BypassGroups.selected(context).sorted().joinToString(), getSelectedPresetId(context), vpnScope(context).name, forceTcp(context), ipMode(context).name,
        getHostFilterMode(context).name, dns(context), fastUdp(context), earlyTcp(context), prefs(context).getLong("revision", 0L)
    ).joinToString("|")
    private val processId = java.util.UUID.randomUUID().toString()
    private val boot by lazy { java.util.concurrent.atomic.AtomicReference<String>() }
    // Only the synchronous UI draw uses this snapshot. Actions and workers read live state.
    private val renderKey = ThreadLocal<String>()
    fun renderFor(key: String, render: () -> Unit) {
        renderKey.set(key)
        try { render() } finally { renderKey.remove() }
    }
    fun networkKey(context: Context): String {
        renderKey.get()?.let { return it }
        val cm = context.getSystemService(android.net.ConnectivityManager::class.java)
        val net = cm.activeNetwork ?: return "offline"
        val caps = cm.getNetworkCapabilities(net) ?: return "offline"
        val kind = when {
            caps.hasTransport(android.net.NetworkCapabilities.TRANSPORT_WIFI) -> "wifi"
            caps.hasTransport(android.net.NetworkCapabilities.TRANSPORT_CELLULAR) -> "cell"
            caps.hasTransport(android.net.NetworkCapabilities.TRANSPORT_ETHERNET) -> "ethernet"
            else -> "other"
        }
        if (boot.get() == null) boot.compareAndSet(null, runCatching {
            android.provider.Settings.Global.getInt(context.contentResolver, "boot_count").toString()
        }.getOrDefault(processId))
        val sim = if (kind=="cell") runCatching {
            if (android.os.Build.VERSION.SDK_INT >= 30)
                android.telephony.SubscriptionManager.getActiveDataSubscriptionId()
            else android.telephony.SubscriptionManager.getDefaultDataSubscriptionId()
        }.getOrDefault(-1) else -1
        if (cm.activeNetwork != net) return "offline"
        return LocalSelection.key(kind, boot.get() ?: processId, net.networkHandle, sim)
    }

    fun priority(context: Context) = Focus.values().firstOrNull {
        it.name == prefs(context).getString("focus_" + networkKey(context), null)
    } ?: Focus.BALANCED

    fun setPriority(context: Context, focus: Focus) {
        val key = networkKey(context)
        prefs(context).edit().putString("focus_" + key, focus.name).remove("rank_" + key).apply()
    }

    @Synchronized fun remember(context: Context, key: String) {
        if (key == "offline") return
        val store = prefs(context)
        val old = store.getString("recent", "").orEmpty()
        if (old.substringBefore(',') == key) return
        val keys = ProfileGuard.recent(old, key)
        val edit = store.edit()
        for (stale in keys.drop(12)) {
            val suffix = "failed_${stale}_dns"
            store.all.keys.filter { it.endsWith("_" + stale) ||
                it.startsWith(suffix) || it.startsWith("tgBad_" + suffix) ||
                it.startsWith("slow_" + suffix) || it.startsWith("grades_" + suffix) }
                .forEach { edit.remove(it) }
        }
        edit.putString("recent",keys.take(12).joinToString(",")).apply()
    }

    fun pinned(context: Context, key: String = networkKey(context)) =
        key != "offline" && prefs(context).getString("pin_" + key, null) == getSelectedPresetId(context)
    fun pin(context: Context, key: String, enabled: Boolean) {
        if (key == "offline" || networkKey(context) != key) return
        val id = getSelectedPresetId(context)
        if (id == CUSTOM_ID) return
        remember(context,key)
        prefs(context).edit().putString("pin_" + key, if (enabled) id else null).apply()
    }

    // A topology hint can only reorder probes. Never migrate pins, manual settings or VPN scope.
    private fun topology(context:Context,key:String):String? = runCatching {
        if(key=="offline" || networkKey(context)!=key)return null
        val cm=context.getSystemService(android.net.ConnectivityManager::class.java)
        val n=cm.activeNetwork?:return null
        val lp=cm.getLinkProperties(n)?:return null
        val gateways=lp.routes.filter{it.isDefaultRoute}.mapNotNull{it.gateway?.hostAddress}.sorted()
        val dns=lp.dnsServers.mapNotNull{it.hostAddress}.sorted()
        if(gateways.isEmpty() && dns.isEmpty())return null
        val sim=key.substringAfter("_sim","")
        val tag=listOf(key.substringBefore('_'),sim,gateways,dns,priority(context).name,
            getHostFilterMode(context).name,prefs(context).getLong("revision",0L)).joinToString("|")
        java.security.MessageDigest.getInstance("SHA-256").digest(tag.toByteArray()).take(12)
            .joinToString(""){ "%02x".format(it.toInt() and 255) }
    }.getOrNull()

    fun hint(context:Context,key:String):String? {
        val h=topology(context,key)?:return null
        val store=prefs(context)
        val item=store.getString("hint_$h",null)?:return null
        if(!NetworkReview.fresh(System.currentTimeMillis(),item.substringBefore(':').toLongOrNull()?:0L))return null
        return item.substringAfter(':')
    }
    fun explicit(context:Context,key:String) = prefs(context).contains(KEY_ALT+"_"+key) || pinned(context,key)
    fun summary(context:Context,key:String) = prefs(context).getString("summary_"+key,null)

    fun saveResult(context: Context, key: String, result: AutoPickResult): AutoPickResult {
        fun changed() = AutoPickResult(null,"Сеть изменилась. Результаты отброшены.",emptyList())
        if (key == "offline" || key != networkKey(context)) return changed()
        val store = prefs(context)
        val edit = store.edit()
        remember(context, key)
        val current = getSelectedPresetId(context)
        val chosen = result.bestPreset
        val hold = ProfileGuard.hold(current, store.getString("pin_" + key, null), chosen?.id)
        val outcome = if (hold) result.copy(bestPreset = null,
            verdict = "Оставлен закреплённый ${getSelectedPreset(context).name}. Кандидат по HTTPS · ${chosen?.name}. Переключиться можно вручную.") else result
        if(result.details.any{it.startsWith("AutoTune V2 ·")}) {
            val applied = if(hold || chosen==null) current else chosen.id
            val change = if(applied==current) "оставлен $current" else "$current → $applied"
            val brief = result.details.filter { it.startsWith("Сервисы V2 ·") || it.startsWith("Сеть V2 ·") || it.startsWith("Рейтинг ·") || it.startsWith("Выбор V2 ·") || it.startsWith("Проверка V2 ·") ||
                it.startsWith("Перенос V2 ·") || it.startsWith("Контроль V2 ·") }.joinToString("\n")
            edit.putString("summary_"+key,"AutoTune V2 · $change\n"+brief)
            if(!hold && chosen!=null)topology(context,key)?.let { h ->
                val recent=(listOf(h)+store.getString("hint_order","").orEmpty().split(",")).filter{it.isNotBlank()}.distinct()
                recent.drop(12).forEach{edit.remove("hint_$it")}
                edit.putString("hint_order",recent.take(12).joinToString(","))
                edit.putString("hint_$h",System.currentTimeMillis().toString()+":"+chosen.id)
            }
        }else edit.remove("summary_"+key)
        edit.putString("last_" + key, outcome.verdict + "\n\n" + outcome.details.joinToString("\n"))
        val label = if (hold) outcome.verdict else chosen?.let { "выбран ${it.name}" } ?: "победителя нет, оставлен ${getSelectedPreset(context).name}"
        val time = android.text.format.DateFormat.format("dd.MM HH:mm:ss", System.currentTimeMillis())
        edit.putString("pickInfo_" + key, "$time · ${priority(context).title} · $label")
        if (key != networkKey(context)) return changed()
        if (result.bestPreset != null) {
            if (!hold && chosen != null && current != chosen.id) {
                edit.putString("revert_" + key, current)
                edit.putString("winner_" + key, chosen.id)
            }
            edit.putString("rankmode_" + key, mode(context, key))
            edit.putLong("rankTime_" + key, android.os.SystemClock.elapsedRealtime())
            edit.putString("rank_" + key, result.ranked.joinToString(","))
            if (!hold) edit.putString(KEY_ALT + "_" + key, result.bestPreset.id)
        } else if(result.details.none { it.startsWith("AutoTune V2 ·") }) edit.remove("rank_" + key)
        if (key != networkKey(context)) return changed()
        edit.apply()
        return outcome
    }

    fun pickInfo(context: Context) = prefs(context).getString("pickInfo_" + networkKey(context), null)
    fun previousPick(context: Context): AltPreset? {
        val key = networkKey(context)
        val store = prefs(context)
        val previous = store.getString("revert_" + key, null)
        if (!SessionPolicy.canRollback(networkKey(context),key,getSelectedPresetId(context),
                store.getString("winner_" + key,null),previous)) return null
        return builtInPresets.firstOrNull { it.id == previous }
    }
    fun lastReport(context: Context) = prefs(context).getString("last_" + networkKey(context), null)

    private fun mode(context: Context, key: String) = failureKey(context, key) + priority(context).name
    fun ranked(context: Context, key: String): List<String> {
        val store = prefs(context)
        if (store.getString("rankmode_" + key, null) != mode(context, key)) return emptyList()
        if (!SessionPolicy.freshRanking(store.getLong("rankTime_" + key, 0L), android.os.SystemClock.elapsedRealtime())) return emptyList()
        return store.getString("rank_" + key, "").orEmpty().split(",").filter { it.isNotBlank() }
    }
    fun slow(context: Context) = prefs(context).getStringSet("slow_" + failureKey(context, networkKey(context)), emptySet()).orEmpty().toSet()
    private fun records(context: Context, tag: String) =
        prefs(context).getStringSet("grades_" + tag, emptySet()).orEmpty().toSet()
    fun grades(context: Context): Map<String,Int> =
        records(context, failureKey(context, networkKey(context))).mapNotNull { item ->
            val score = item.substringAfter(':').toIntOrNull() ?: return@mapNotNull null
            if (score in 0..1) item.substringBefore(':') to score else null
        }.toMap()
    private fun without(context: Context, tag: String, id: String) =
        records(context, tag).filterNot { it.substringBefore(':') == id }.toSet()
    fun rated(context: Context) = getSelectedPresetId(context) in grades(context)
    fun markSlow(context: Context) {
        val key = failureKey(context, networkKey(context))
        val id = getSelectedPresetId(context)
        val edit = prefs(context).edit().putStringSet("slow_" + key, slow(context) + id)
            .putStringSet(key, videoFailures(context) - id)
        edit.putStringSet("grades_" + key, without(context,key,id))
        val saved = "good_" + networkKey(context)
        if (sameSaved(context,networkKey(context),id)) edit.remove(saved)
        edit.apply()
    }

    private fun sameSaved(context: Context, key: String, id: String): Boolean {
        val value = prefs(context).getString("good_" + key, null) ?: return false
        return value.substringBefore(",") == id && prefs(context).getString("goodMode_" + key, null) == failureKey(context, key)
    }
    fun confirm(context: Context, key: String, grade: Int) {
        val preset = getSelectedPreset(context)
        if (key != networkKey(context) || preset.isCustom) return
        val value = listOf(preset.id, mediaTcp(context), ipMode(context,key).name, vpnScope(context).name, fastPref(context), earlyPref(context), alt1Pref(context)).joinToString(",")
        val tag = failureKey(context, key)
        remember(context,key)
        prefs(context).edit().putString("pin_" + key,preset.id).putStringSet("grades_" + tag, without(context,tag,preset.id) + (preset.id + ":" + grade))
            .putStringSet("slow_" + failureKey(context, key), slow(context) - preset.id)
            .putString("good_" + key, value).putString("goodMode_" + key, tag)
            .putStringSet(failureKey(context, key), videoFailures(context) - preset.id).apply()
    }

    fun restore(context: Context): Boolean {
        val key = networkKey(context)
        val savedMode = prefs(context).getString("goodMode_" + key, null) ?: return false
        if (!savedMode.startsWith("failed_" + key + "_dns" + dns(context,key) + "_")) return false
        val fields = prefs(context).getString("good_" + key, null)?.split(",") ?: return false
        if (fields.size !in 4..7 || builtInPresets.none { it.id == fields[0] }) return false
        val ip = IpMode.parse(fields[2]) ?: return false
        prefs(context).edit().putString(KEY_ALT + "_" + key, fields[0])
            .putBoolean("media_" + key, fields[1].toBoolean())
            .putString("ipMode_" + key, ip.name)
            .putBoolean("fast_" + key, fields.getOrNull(4)?.toBoolean() ?: false)
            .putBoolean("early_" + key, fields.getOrNull(5)?.toBoolean() ?: false)
            .putBoolean("a1_" + key, fields.getOrNull(6)?.toBoolean() ?: false)
            .putString("scope_" + key, fields[3]).apply()
        return true
    }

    private fun failureKey(context: Context, key: String) =
        ProfileSafety.failureKey(key + "_dns" + dns(context,key), forceTcp(context), ipPlan(context,key).only4) + "_" + ipMode(context,key).name + when (vpnScope(context)) {
            VpnScope.ALL -> if (fastMode(context)) "_quick" else ""
            VpnScope.RESERVE -> if (fastMode(context)) "_reserveQuick" else "_reserve"
            VpnScope.EARLY -> if (fastMode(context)) "_600Quick" else "_600"
            VpnScope.TCP -> "_yt"
            VpnScope.AUTO -> if (fastMode(context)) "_autoQuick" else "_auto"
        } + (if (earlyMode(context)) "_early" else "") +
            (if (alt1Pref(context) && !forceTcp(context) && getHostFilterMode(context) == HostFilterMode.ALL) "_a1" else "")

    fun recordTrial(context: Context, key: String, id: String, seconds: Int, rating: Int,
                    start: MediaSnapshot, end: MediaSnapshot) {
        if (key == "offline" || key != networkKey(context) || id == CUSTOM_ID) return
        val row = TrialRow(mode(context,key),id,seconds,rating,end.dials-start.dials,end.failures-start.failures,
            end.udpBulk-start.udpBulk,end.lateUdp-start.lateUdp)
        if (TrialRow.decode(row.encode()) == null || key != networkKey(context)) return
        remember(context,key)
        val store = prefs(context)
        val field = "history_" + key
        store.edit().putString(field,TrialRow.add(store.getString(field,"").orEmpty(),row)).apply()
    }
    fun repeatedProblems(context: Context, key: String): Set<String> =
        TrialRow.repeatedProblems(prefs(context).getString("history_" + key,"").orEmpty(),mode(context,key))

    fun comparison(context: Context, key: String): String =
        TrialRow.report(prefs(context).getString("history_" + key,"").orEmpty(),mode(context,key),
            builtInPresets.associate { it.id to it.name })
    fun clearHistory(context: Context, key: String) {
        prefs(context).edit().remove("history_" + key).apply()
    }

    data class Saved(val name: String, val preset: AltPreset, val dns: String, val scope: VpnScope,
                     val focus: Focus, val tcp: Boolean, val ip: IpMode, val fast: Boolean,
                     val early: Boolean, val alt1: Boolean) {
        val summary get() = "${preset.name}\n${scope.label} · ${focus.title}\nDNS · ${DnsOptions.display(dns)}\n" +
            "Видео через TCP · ${if (scope.forced(tcp)) "да" else "нет"}" +
            "\nРежим IP · ${ip.label}"
    }

    fun snapshot(context: Context, key: String, name: String): Saved? {
        val preset = getSelectedPreset(context)
        if (key == "offline" || preset.isCustom) return null
        return Saved(name,preset,dns(context,key),vpnScope(context),priority(context),mediaTcp(context),
            ipMode(context,key),fastPref(context),earlyPref(context),alt1Pref(context))
            .takeIf { key == networkKey(context) }
    }
    fun slot(context: Context, i: Int): Saved? {
        val store = prefs(context)
        val fields = store.getString("slot$i",null)?.split('|') ?: return null
        if (fields.size != 9 || !DnsOptions.valid(fields[1])) return null
        val preset = builtInPresets.find { it.id == fields[0] } ?: return null
        return runCatching {
            Saved(store.getString("name$i",null).orEmpty(),preset,fields[1],VpnScope.valueOf(fields[2]),Focus.valueOf(fields[3]),
                fields[4].toBooleanStrict(),requireNotNull(IpMode.parse(fields[5])),fields[6].toBooleanStrict(),
                fields[7].toBooleanStrict(),fields[8].toBooleanStrict())
        }.getOrNull()
    }
    fun writeSlot(context: Context, i: Int, s: Saved?) {
        val value = s?.run { listOf(preset.id,dns,scope.name,focus.name,tcp,ip.name,fast,early,alt1).joinToString("|") }
        prefs(context).edit().putString("slot$i",value).putString("name$i",s?.name).apply()
    }
    fun loadSlot(context: Context, key: String, saved: Saved): Boolean {
        if (key == "offline" || networkKey(context) != key || !DnsOptions.valid(saved.dns)) return false
        remember(context,key)
        val edit = prefs(context).edit()
            .putString(KEY_ALT + "_" + key,saved.preset.id).putString("pin_" + key,saved.preset.id)
            .putString("dns_" + key,saved.dns).putString("scope_" + key,saved.scope.name)
            .putString("focus_" + key,saved.focus.name).putBoolean("media_" + key,saved.tcp)
            .putString("ipMode_" + key,saved.ip.name).putBoolean("fast_" + key,saved.fast)
            .putBoolean("early_" + key,saved.early).putBoolean("a1_" + key,saved.alt1)
            .remove("rank_" + key).remove("revert_" + key).remove("winner_" + key)
        if (networkKey(context) != key) return false
        edit.apply()
        return true
    }

    fun videoFailures(context: Context): Set<String> =
        prefs(context).getStringSet(failureKey(context, networkKey(context)), emptySet()).orEmpty().toSet()

    fun clearFailures(context: Context) {
        val key = failureKey(context, networkKey(context))
        prefs(context).edit().remove(key).remove("slow_" + key).apply()
    }

    fun telegramFailures(context: Context) =
        prefs(context).getStringSet("tgBad_" + failureKey(context,networkKey(context)),emptySet()).orEmpty().toSet()
    fun telegramFeedback(context: Context, key: String, id: String, failed: Boolean) {
        if (key != networkKey(context) || isolated(context) || id != getSelectedPresetId(context)) return
        val tag = "tgBad_" + failureKey(context,key)
        val old = prefs(context).getStringSet(tag, emptySet()).orEmpty().toSet()
        prefs(context).edit().putStringSet(tag, if (failed) old + id else old - id).apply()
    }
    fun videoBackup(context: Context): AltPreset? {
        if (!priority(context).videoPriority && priority(context) != Focus.BALANCED) return null
        val key = networkKey(context)
        val current = getSelectedPresetId(context)
        val scores = grades(context)
        val slowIds = slow(context)
        val ids = Playback.ordered(ranked(context, key), scores, slowIds,
            priority(context).exclusions(videoFailures(context),telegramFailures(context)) + current + slowIds)
        if (networkKey(context) != key) return null
        return ids.firstNotNullOfOrNull { id -> builtInPresets.firstOrNull { it.id == id } }
    }

    fun rejectVideo(context: Context): AltPreset? {
        val key = networkKey(context)
        val current = getSelectedPresetId(context)
        val failed = videoFailures(context) + current
        val tag = failureKey(context, key)
        val edit = prefs(context).edit().putStringSet(tag, failed).putStringSet("slow_" + tag, slow(context) - current)
        edit.putStringSet("grades_" + tag, without(context,tag,current))
        if (pinned(context,key)) edit.remove("pin_" + key)
        if (sameSaved(context,key,current))
            edit.remove("good_" + key)
        if (key != networkKey(context)) return null
        edit.apply()
        return videoBackup(context)
    }

    fun nextProfile(context: Context): AltPreset? {
        val ids = ranked(context, networkKey(context))
        val current = getSelectedPresetId(context)
        val focus = priority(context)
        val rejected = focus.exclusions(videoFailures(context) + slow(context), telegramFailures(context))
        val next = ids.drop(ids.indexOf(current) + 1).firstOrNull { it != current && it !in rejected && it != ProfileSafety.MANUAL_ONLY } ?: return null
        return builtInPresets.firstOrNull { it.id == next }
    }

    fun getSelectedPresetId(context: Context): String {
        val key = networkKey(context)
        val fallback = if (key.startsWith("cell_")) "alt9_mobile" else if (key.startsWith("wifi")) "alt1_auto" else "alt11_youtube"
        return prefs(context).getString(KEY_ALT + "_" + key, fallback) ?: fallback
    }

    fun setSelectedPresetId(context: Context, id: String) {
        prefs(context).edit().putString(KEY_ALT + "_" + networkKey(context), id).apply()
    }

    fun getSelectedPreset(context: Context): AltPreset {
        val id = getSelectedPresetId(context)
        return allPresets(context).firstOrNull { it.id == id } ?: builtInPresets.first()
    }

    fun getCustomArgs(context: Context): String =
        prefs(context).getString(KEY_CUSTOM_ARGS, DEFAULT_CUSTOM_ARGS) ?: DEFAULT_CUSTOM_ARGS

    fun setCustomArgs(context: Context, args: String) {
        val cleaned = args.trim().replace("\n", " ").replace("\r", " ")
        clearRanks(context)
        prefs(context).edit().putString(KEY_CUSTOM_ARGS, cleaned.ifBlank { DEFAULT_CUSTOM_ARGS }).apply()
    }

    fun getHostFilterMode(context: Context): HostFilterMode =
        HostFilterMode.fromPref(prefs(context).getString(KEY_HOSTS_MODE, HostFilterMode.ALL.prefValue))

    fun setHostFilterMode(context: Context, mode: HostFilterMode) {
        clearRanks(context)
        prefs(context).edit().putString(KEY_HOSTS_MODE, mode.prefValue).apply()
    }

    fun getUserHostsRaw(context: Context): String =
        prefs(context).getString(KEY_USER_HOSTS, "") ?: ""

    private fun clearRanks(context: Context) {
        val store = prefs(context)
        val edit = store.edit()
        edit.putLong("revision", store.getLong("revision", 0L) + 1L)
        store.all.keys.filter { it.startsWith("history_") || it.startsWith("pin_") || it.startsWith("rank_") || it.startsWith("revert_") || it.startsWith("winner_") || it.startsWith("tgBad_") || it.startsWith("grades_") || it.startsWith("good_") || it.startsWith("goodMode_") || it.startsWith("played_") || it.startsWith("slow_") || it.startsWith("failed_") }.forEach { edit.remove(it) }
        edit.apply()
    }

    fun setUserHostsRaw(context: Context, raw: String) {
        clearRanks(context)
        prefs(context).edit().putString(KEY_USER_HOSTS, raw.trim()).apply()
    }

    fun parseCleanHosts(raw: String): List<String> {
        val out = LinkedHashSet<String>()
        for (line in raw.lines()) {
            val noComment = line.substringBefore('#').trim()
            if (noComment.isEmpty()) continue
            for (token in noComment.split(Regex("\\s+"))) {
                var host = token.trim().lowercase()
                host = host.removePrefix("https://").removePrefix("http://")
                host = host.substringBefore('/').substringBefore(':')
                host = host.trimStart('^', '.', '*')
                if (host.length >= 3 && host.contains('.') && host.all { it in 'a'..'z' || it in '0'..'9' || it == '-' || it == '.' }) {
                    out.add(host)
                }
            }
        }
        return out.toList()
    }

    fun getEffectiveHosts(context: Context, mode: HostFilterMode = getHostFilterMode(context)): List<String> {
        val user = parseCleanHosts(getUserHostsRaw(context))
        return when (mode) {
            HostFilterMode.ALL -> emptyList()
            HostFilterMode.WHITELIST -> (defaultWhitelistDomains + user).distinct()
            HostFilterMode.BLACKLIST -> (defaultBlacklistDomains + user).distinct()
        }
    }

    fun hostsSummary(context: Context): String {
        val mode = getHostFilterMode(context)
        return when (mode) {
            HostFilterMode.ALL -> "Все сайты"
            HostFilterMode.WHITELIST -> "Список (${getEffectiveHosts(context, mode).size})"
            HostFilterMode.BLACKLIST -> "Исключения (${getEffectiveHosts(context, mode).size})"
        }
    }

    fun buildCommandLine(
        context: Context,
        port: Int,
        overrideArgs: String? = null,
        applyHostFilter: Boolean = true
    ): String {
        val strategyArgs = (overrideArgs ?: getSelectedPreset(context).args).trim()
            .ifBlank { DEFAULT_CUSTOM_ARGS }
        val base = "-i 127.0.0.1 -p $port"
        if (!applyHostFilter) return "$base $strategyArgs"

        val mode = getHostFilterMode(context)
        if (mode == HostFilterMode.ALL) return "$base $strategyArgs"

        val hosts = getEffectiveHosts(context, mode)
        if (hosts.isEmpty()) return "$base $strategyArgs"

        val hostsFile = File(context.cacheDir, "smart-hosts-${mode.prefValue}.txt")
        hostsFile.writeText(hosts.joinToString("\n") + "\n")
        val hPath = hostsFile.absolutePath

        return when (mode) {
            HostFilterMode.BLACKLIST -> "$base -H $hPath -An $strategyArgs"
            HostFilterMode.WHITELIST -> {
                // Inject -H <file> into each desync group so multi-group (-A...) presets stay scoped.
                val tokens = strategyArgs.split(Regex("\\s+")).filter { it.isNotEmpty() }
                val hasExplicitHosts = tokens.any { it == "-H" || it.startsWith("-H") || it == "--hosts" }
                if (hasExplicitHosts) {
                    "$base $strategyArgs"
                } else {
                    val rebuilt = ArrayList<String>(tokens.size + 8)
                    rebuilt.add("-H")
                    rebuilt.add(hPath)
                    for (t in tokens) {
                        rebuilt.add(t)
                        if (t.startsWith("-A") && t.length > 2) {
                            rebuilt.add("-H")
                            rebuilt.add(hPath)
                        }
                    }
                    "$base ${rebuilt.joinToString(" ")}"
                }
            }
            HostFilterMode.ALL -> "$base $strategyArgs"
        }
    }
}
