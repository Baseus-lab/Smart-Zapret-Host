// GPL-3.0
package io.github.dovecoteescapee.byedpi

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.util.concurrent.Callable
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

object DnsOptions {
    val presets = linkedMapOf(
        "Системный" to "",
        "Яндекс DNS" to "77.88.8.8,77.88.8.1",
        "Cloudflare" to "1.1.1.1,1.0.0.1",
        "Google" to "8.8.8.8,8.8.4.4",
        "Quad9 Secure" to "9.9.9.9,149.112.112.112",
        "AdGuard DNS" to "94.140.14.14,94.140.15.15",
        "Cloudflare + Quad9" to "1.1.1.1,9.9.9.9"
    )
    val servers = presets.values.flatMap { it.split(',') }.filter { it.isNotBlank() }.distinct()
    private val standard = listOf("Cloudflare","Яндекс DNS","Google").flatMap { presets.getValue(it).split(',') }
    val pairs = servers.flatMapIndexed { i,a -> servers.drop(i+1).map { b -> "$a,$b" } }
    fun provider(ip: String) = presets.entries.first { ip in it.value.split(',') }.key
    fun label(value: String): String {
        presets.entries.firstOrNull { it.value == value }?.let { return it.key }
        val ips = value.split(',')
        return if (ips.all { it in servers }) ips.map { provider(it) }.distinct().joinToString(" + ") else "Свой DNS"
    }
    fun manual(value: String) = value.isNotBlank() && value.split(',').any { it !in standard }
    fun reportName(value: String) = if (value.split(',').all { it in servers }) display(value) else label(value)
    fun valid(value: String): Boolean {
        if (value.isEmpty()) return true
        val ips = value.split(',')
        if (ips.size !in 1..2 || ips.distinct().size != ips.size) return false
        return ips.all { ip ->
            val parts = ip.split('.')
            parts.size == 4 && parts.all {
                it.length in 1..3 && it.all { c -> c in '0'..'9' } &&
                    (it.length == 1 || it.first() != '0') && it.toInt() <= 255
            } && parts[0].toInt() in 1..223 && parts[0] != "127" && ip != "10.10.10.10"
        }
    }
    fun display(value: String) = label(value) + if (value.isBlank()) "" else " · " + value.replace(",", " / ")
    // Only the fixed public test name goes to the resolvers. No visited domains.
    private val question = byteArrayOf(7,101,120,97,109,112,108,101,3,99,111,109,0,0,1,0,1)
    fun query(id: Int) = byteArrayOf((id ushr 8).toByte(),id.toByte(),1,0,0,1,0,0,0,0,0,0) + question
    fun accepts(data: ByteArray, length: Int, id: Int): Boolean {
        if (length !in (12+question.size+16)..data.size) return false
        fun u(n: Int) = data[n].toInt() and 255
        fun word(n: Int) = u(n)*256 + u(n+1)
        if (word(0) != id || u(2) and 0xfa != 0x80 || u(3) and 15 != 0 ||
            word(4) != 1 || word(6) == 0 || !question.indices.all { data[12+it] == question[it] }) return false
        var pos = 12 + question.size
        if (word(pos) == 0xc00c) pos += 2
        else {
            if (length < pos+27 || !(0..12).all { data[pos+it] == question[it] }) return false
            pos += 13
        }
        return word(pos) == 1 && word(pos+2) == 1 && word(pos+8) == 4 && u(pos+10) in 1..223 && u(pos+10) != 127
    }
    val ipv6 = listOf("2a02:6b8::feed:0ff","2a02:6b8:0:1::feed:0ff",
        "2606:4700:4700::1111","2606:4700:4700::1001","2001:4860:4860::8888","2001:4860:4860::8844",
        "2620:fe::fe","2620:fe::9","2a10:50c0::ad1:ff","2a10:50c0::ad2:ff")
    const val attempts = 5
    private val random = java.security.SecureRandom()
    data class Row(val ip: String, val replies: List<Long>) {
        val validTimes = replies.filter { it > 0L }.sorted()
        val median = validTimes.takeIf { it.isNotEmpty() }?.let { (it[it.size/2]+it[(it.size-1)/2])/2 }
        val timeouts = replies.count { it == -1L }
        val invalid = replies.count { it == -2L }
        val errors = replies.count { it == -3L }
        fun summary(previous: Row? = null): String {
            val before = previous?.takeIf { it.ip == ip }?.median
            val change = if (before == null || median == null) "" else " · было $before мс"
            val speed = if (median == null) "" else " · $median мс$change · макс. ${validTimes.last()} мс"
            val counts = listOfNotNull(
                if (timeouts > 0) "без ответа $timeouts" else null,
                if (invalid > 0) "неподходящих ответов $invalid" else null,
                if (errors > 0) "ошибок сокета $errors" else null).joinToString(" · ")
            return "$ip\n${validTimes.size}/${replies.size}$speed" + if (counts.isEmpty()) "" else "\n$counts"
        }
    }
    data class Run(val network: String, val date: String, val dns: String, val rows: List<Row>) {
        fun encode() = listOf(network,date,dns,rows.joinToString(";") { it.ip + "/" + it.replies.joinToString(",") }).joinToString("|")
        fun render(previous: Run? = null): String {
            val prior = previous?.takeIf { it.network == network }
            return buildString {
                appendLine("$date · DNS VPN · " + display(dns))
                if (prior != null) appendLine("Сравнение с ${prior.date} · " + display(prior.dns))
                appendLine("Успешные ответы и медиана по UDP/53 напрямую")
                for (v6 in listOf(false,true)) {
                    appendLine(if (v6) "\nIPv6" else "\nIPv4")
                    val sorted = rows.filter { (':' in it.ip) == v6 }.sortedWith(
                        compareByDescending<Row> { it.validTimes.size }.thenBy { it.median ?: Long.MAX_VALUE })
                    for (row in sorted) appendLine(row.summary(prior?.rows?.find { it.ip == row.ip }) + "\n")
                }
                append("Проверяется путь до DNS. Ошибки сокета не считаются потерей пакетов.")
            }
        }
    }
    // Keep filtered and private configurations under manual control.
    fun recommend(rows: List<Row>, current: String): String? {
        if (manual(current)) return null
        val byIP = rows.groupBy { it.ip }.mapValues { it.value.singleOrNull() }
        data class Candidate(val value: String,val success: Int,val worst: Long,val peak: Long)
        val options = (pairs + current).distinct().filter {
            it.isNotEmpty() && !manual(it) && valid(it)
        }.mapNotNull { pair ->
            val samples = pair.split(',').mapNotNull { byIP[it] }
            if (samples.size != 2 || samples.any { it.replies.size != attempts || it.validTimes.size < 4 }) null
            else Candidate(pair,samples.sumOf { it.validTimes.size },samples.maxOf { it.median!! },
                samples.maxOf { it.validTimes.last() })
        }
        val best = options.sortedWith(compareByDescending<Candidate> { it.success }
            .thenBy { it.worst }.thenBy { it.peak }).firstOrNull() ?: return null
        val live = options.firstOrNull { it.value == current }
        return if (live != null && live.success == best.success && live.worst <= best.worst + 3L) current else best.value
    }
    fun record(run: Run, history: List<Run>, currentKey: String, unchanged: Boolean): List<Run>? {
        if (!unchanged || currentKey != run.network || currentKey == "offline") return null
        return listOf(run) + history.take(9)
    }
    fun decode(line: String): Run? = runCatching {
        val f = line.split('|')
        require(f.size == 4 && valid(f[2]))
        Run(f[0],f[1],f[2],f[3].split(';').map {
            val samples = it.substringAfter('/').split(',').map(String::toLong)
            require(samples.size == attempts && samples.all { v -> v in -3L..60000L && v != 0L })
            Row(it.substringBefore('/'),samples)
        })
    }.getOrNull()
    private fun sample(ip: String, bind: (DatagramSocket) -> Unit): Long = try {
        DatagramSocket().use { socket ->
            bind(socket)
            socket.soTimeout = 1200
            socket.connect(InetAddress.getByName(ip),53)
            val id = random.nextInt(65536)
            val data = query(id)
            val reply = DatagramPacket(ByteArray(1500),1500)
            val begin = System.nanoTime()
            socket.send(DatagramPacket(data,data.size))
            socket.receive(reply)
            if (accepts(reply.data,reply.length,id)) ((System.nanoTime()-begin)/1000000).coerceAtLeast(1L) else -2L
        }
    } catch (_: java.net.SocketTimeoutException) { -1L }
      catch (_: Exception) { -3L }
    fun compare(current: String, bind: (DatagramSocket) -> Unit): List<Row> {
        require(valid(current))
        val ips = (presets.values + current).flatMap { it.split(',') }.filter { it.isNotBlank() }.distinct() + ipv6
        val pool = Executors.newFixedThreadPool(ips.size)
        return try {
            val tasks = pool.invokeAll(ips.map { ip -> Callable {
                Row(ip,List(attempts) { i ->
                    if (i > 0) Thread.sleep(150)
                    sample(ip,bind)
                })
            } }, 10, TimeUnit.SECONDS)
            tasks.map { it.get() }
        } finally { pool.shutdownNow() }
    }
}
