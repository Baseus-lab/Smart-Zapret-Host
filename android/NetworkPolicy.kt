// GPL-3.0. Routing choices are local, without a provider or SSID database.
package io.github.dovecoteescapee.byedpi

enum class VpnScope(val label: String, val youtubeOnly: Boolean, val delayed: Boolean) {
    ALL("Все приложения", false, false),
    RESERVE("Все приложения · резерв TCP", false, true),
    AUTO("Только YouTube · Авто", true, true),
    TCP("Только YouTube · TCP", true, false);

    fun forced(manual: Boolean) = this == TCP || (this == ALL && manual)
    fun config(manual: Boolean, quick: Boolean): String = when {
        this == TCP -> "youtube-tcp.yml"
        forced(manual) -> "all-quic-tcp.yml"
        // Scope is enforced by VpnService. The UDP policy is identical for both scopes.
        delayed -> if (quick) "youtube-auto-fast.yml" else "youtube-auto.yml"
        quick -> "alt10-fast.yml"
        else -> "local-tunnel.yml"
    }
}

enum class IpMode(val label: String) {
    AUTO("Авто"), DUAL("IPv4 и IPv6"), V4("Только IPv4");

    companion object {
        fun parse(value: String?) = when (value) {
            "true" -> V4
            "false" -> DUAL
            else -> values().firstOrNull { it.name == value }
        }
    }
}

data class Routes(val address4: Boolean, val route4: Boolean,
                  val address6: Boolean, val route6: Boolean,
                  val nat64: Boolean, val dns6Only: Boolean) {
    val v4 get() = address4 && route4
    val v6 get() = address6 && route6
    val keep6 get() = nat64 || dns6Only || (v6 && !v4)
    fun summary(): String {
        fun label(addr: Boolean, route: Boolean) = when {
            addr && route -> "есть адрес и маршрут"
            !addr && !route -> "нет адреса и маршрута"
            !route -> "нет маршрута по умолчанию"
            else -> "нет адреса"
        }
        return "Сеть до VPN · IPv4 · ${label(address4,route4)} · IPv6 · ${label(address6,route6)}" +
            (if (nat64) " · NAT64" else "") + (if (dns6Only) " · DNS только IPv6" else "")
    }
}

data class IpPlan(val mode: IpMode, val routes: Routes?, val only4: Boolean, val reason: String) {
    val effective get() = if (only4) "только IPv4" else "IPv4 и IPv6"
    val line get() = "IP в VPN · ${mode.label} → $effective · $reason"
    val report get() = line + "\n" + (routes?.summary() ?: "Сведения о маршрутах сети недоступны")
    companion object {
        fun choose(mode: IpMode, routes: Routes?): IpPlan {
            fun plan(only4: Boolean, reason: String) = IpPlan(mode,routes,only4,reason)
            return when {
                mode == IpMode.DUAL -> plan(false, "вручную")
                routes?.keep6 == true -> plan(false, "сети может требоваться IPv6")
                mode == IpMode.V4 -> plan(true, "вручную")
                routes == null -> plan(false, "нет данных о маршрутах")
                routes.v6 -> plan(false, "есть маршрут IPv6")
                routes.v4 && !routes.route6 && !routes.address6 ->
                    plan(true, "сеть без маршрута и адреса IPv6")
                else -> plan(false, "неполные данные о сети")
            }
        }
    }
}

// Measurements refer to the selected VPN scope. They do not identify an app or a cause.
data class TrialSignals(val unreachable6: Long = 0, val timeouts4: Long = 0,
                        val attempts4: Long = 0, val silentUdp: Long = 0) {
    val severe get() = unreachable6 > 0 || timeouts4 > 0 || silentUdp > 0
    fun keepProfile(bytes: Long, rating: Int) = severe && bytes in 0L..65535L && rating in 2..6
    fun summary(): String = listOfNotNull(
        if (unreachable6 > 0) "IPv6 · сеть недоступна во всех $unreachable6 попытках TCP/443" else null,
        if (timeouts4 > 0) "IPv4 · таймауты TCP/443 в $timeouts4 из $attempts4 попыток" else null,
        if (silentUdp > 0) "UDP/443 · начато $silentUdp сеансов, за время теста первых ответов нет" else null
    ).joinToString("\n")
    companion object {
        fun measure(tcp: List<Long>, udp: List<Long>, ms: Long, forced: Boolean): TrialSignals {
            if (tcp.size != 8 || udp.size != 6 || (tcp + udp).any { it < 0 } ||
                ms !in 2000L..600000L) return TrialSignals()
            for (i in listOf(0,4)) {
                if (tcp[i+1] > tcp[i] || tcp[i+2] + tcp[i+3] > tcp[i+1]) return TrialSignals()
            }
            val v6 = tcp[4] >= 8 && tcp[7] == tcp[4]
            val v4 = tcp[0] >= 5 && tcp[2] * 5 >= tcp[0] * 4
            val opened = udp[0] + udp[3]
            val silent = !forced && ms >= 15000L && opened >= 6 && udp[1] == 0L && udp[4] == 0L
            return TrialSignals(if (v6) tcp[4] else 0L, if (v4) tcp[2] else 0L,
                if (v4) tcp[0] else 0L, if (silent) opened else 0L)
        }
    }
}

data class VpnNote(val session: String, val video: String = "", val chats: String = "") {
    fun update(id: String, test: String? = null, telegram: String? = null): VpnNote {
        val existing = if (id.isNotBlank() && session == id) this else VpnNote(id)
        return existing.copy(video=test ?: existing.video, chats=telegram ?: existing.chats)
    }
    fun display() = listOf(video,chats).filter { it.isNotBlank() }.joinToString("\n\n")
    fun forSession(id: String?) = if (!id.isNullOrBlank() && id == session) display() else ""
}
