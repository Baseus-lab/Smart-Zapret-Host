// GPL-3.0
package io.github.dovecoteescapee.byedpi

enum class Focus(val title: String) {
    BALANCED("Баланс"), VIDEO("YouTube"), MESSENGER("Telegram Web"), CHAT("Discord")
}

data class Round(val youtube: Boolean, val page: Boolean, val telegram: Boolean,
                 val links: Boolean, val discord: Boolean, val delayMs: Long) {
    fun matches(focus: Focus): Boolean = when (focus) {
        Focus.VIDEO -> youtube
        Focus.MESSENGER -> telegram && links
        Focus.CHAT -> discord
        Focus.BALANCED -> listOf(youtube, telegram && links, discord).count { it } >= 2
    }
}

data class Rating(val id: String, val passed: Int, val fullPages: Int, val coverage: Int,
                  val worst: Long, val median: Long) {
    companion object {
        fun evaluate(id: String, focus: Focus, rows: List<Round>): Rating {
            val good = rows.filter { it.matches(focus) }
            val times = good.map { it.delayMs }.sorted()
            val pages = if (focus == Focus.VIDEO || focus == Focus.BALANCED)
                good.count { it.youtube && it.page } else 0
            val coverage = rows.sumOf { row ->
                listOf(row.youtube, row.telegram && row.links, row.discord).count { it }
            }
            return Rating(id, good.size, pages, coverage, times.lastOrNull() ?: Long.MAX_VALUE,
                when (times.size) { 0 -> Long.MAX_VALUE; 2 -> times.average().toLong(); else -> times[times.size / 2] })
        }
        fun ranked(focus: Focus, entries: List<Rating>): List<Rating> {
            val byQuality = compareByDescending<Rating> { it.passed }
                .thenByDescending { if (focus == Focus.BALANCED) it.coverage else it.fullPages }
                .thenByDescending { it.fullPages }
                .thenBy { it.worst }.thenBy { it.median }.thenByDescending { it.coverage }
            return entries.filter { it.passed >= 2 }.sortedWith(byQuality)
        }
    }
}

object ProfileSafety {
    const val MANUAL_ONLY = "alt6_fake_md5"
    fun backup(ranked: List<String>, current: String, rejected: Set<String>, available: Set<String>) =
        ranked.firstOrNull { it in available && it != MANUAL_ONLY && it != current && it !in rejected }
    fun failureKey(key: String, tcp: Boolean, ipv4: Boolean) =
        "failed_" + key + "_" + (if (tcp) "tcp" else "auto") + (if (ipv4) "4" else "dual")
    fun tlsOutage(throughProxy: Boolean, httpResponses: Int, handshakeFailures: Int) =
        throughProxy && httpResponses == 0 && handshakeFailures >= 3
}
