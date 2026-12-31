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
        "Google" to "8.8.8.8,8.8.4.4"
    )
    fun label(value: String) = presets.entries.firstOrNull { it.value == value }?.key ?: "Свой DNS"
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
    private fun sample(ip: String): Long? = try {
        DatagramSocket().use { socket ->
            socket.soTimeout = 1500
            socket.connect(InetAddress.getByName(ip),53)
            val id = java.security.SecureRandom().nextInt(65536)
            val data = query(id)
            val reply = DatagramPacket(ByteArray(1500),1500)
            val begin = System.nanoTime()
            socket.send(DatagramPacket(data,data.size))
            socket.receive(reply)
            if (accepts(reply.data,reply.length,id)) ((System.nanoTime()-begin)/1000000).coerceAtLeast(1L) else null
        }
    } catch (_: Exception) { null }
    fun compare(current: String): String {
        val ips = (presets.values + current).flatMap { it.split(',') }.filter { it.isNotBlank() }.distinct()
        val pool = Executors.newFixedThreadPool(ips.size)
        return try {
            val tasks = pool.invokeAll(ips.map { ip -> Callable {
                val times = List(2) { sample(ip) }.filterNotNull()
                if (times.isEmpty()) null else times.size to times.average().toLong()
            } }, 4, TimeUnit.SECONDS)
            ips.mapIndexed { i, ip -> ip to runCatching { tasks[i].get() }.getOrNull() }
                .sortedWith(compareByDescending<Pair<String,Pair<Int,Long>?>> { it.second?.first ?: 0 }
                    .thenBy { it.second?.second ?: Long.MAX_VALUE })
                .joinToString("\n") { (ip, result) ->
                    ip + " · " + (result?.let { "${it.first}/2 · ${it.second} мс" } ?: "нет ответа A")
                }
        } finally { pool.shutdownNow() }
    }
}
