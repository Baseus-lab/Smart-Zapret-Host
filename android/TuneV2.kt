// GPL-3.0
package io.github.dovecoteescapee.byedpi

import android.os.SystemClock
import java.net.*
import javax.net.ssl.*
import java.util.concurrent.*

internal class TuneV2(private val quick: Boolean, private val stop: () -> Boolean) {
    private val end = SystemClock.elapsedRealtime() + if (quick) 60000L else 180000L
    private val pool = Executors.newFixedThreadPool(8)
    private val addresses = linkedMapOf<String, InetAddress>()
    private val baseline = mutableSetOf<String>()
    private val controls = listOf("https://speed.cloudflare.com/__down?bytes=262144", "https://proof.ovh.net/files/1Mb.dat",
        "https://fsn1-speed.hetzner.com/100MB.bin", "https://speedtest.tele2.net/1MB.zip")
    private val budget = ControlPool(controls,quick)
    private var attempts=0
    private var validSamples=0
    var payload = "нет замера"
        private set
    var proof=PathProof(0,0,-1,-1)
        private set
    var manualOnly=false
        private set
    var videoControlReady=false
        private set
    var videoTls=false
        private set
    private var unreachableCount=0
    private var unsafe=false
    private var timedOut=0
    var stalls = 0
        private set
    fun available() = budget.room()
    fun summary() = "Контроль V2 · получено без профиля "+budget.directBytes+" Б, через профили "+budget.profileBytes+
        " Б · попыток через профили "+attempts+" · полных загрузок "+validSamples+" · паузы на 16–20 КиБ: "+(if(validSamples==0 && stalls==0)"нет оценки" else stalls.toString())
    fun remaining() = (end - SystemClock.elapsedRealtime()).coerceAtLeast(0L)
    fun close() { pool.shutdownNow() }

    private fun tls(key: String, ip: InetAddress, port: Int?): String {
        val host = key.substringBefore(" ")
        val proxy = if (port == null) Proxy.NO_PROXY else Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1",port))
        val start = SystemClock.elapsedRealtime()
        var stage = "TCP"
        return try {
            Socket(proxy).use { raw ->
                ProbeEpoch.current?.watch(raw){raw.close()}
                raw.soTimeout = 2400
                raw.connect(InetSocketAddress(ip,443),2400)
                stage = "TLS"
                (HttpsURLConnection.getDefaultSSLSocketFactory().createSocket(raw,host,443,true) as SSLSocket).use { ssl ->
                    ssl.soTimeout=2400
                    ssl.sslParameters=ssl.sslParameters.apply { endpointIdentificationAlgorithm="HTTPS" }
                    ssl.startHandshake()
                }
            }
            "OK " + (SystemClock.elapsedRealtime()-start) + " мс"
        } catch (_: SSLHandshakeException) { "TLS_HANDSHAKE_ERROR" }
          catch (_: SocketTimeoutException) { stage+"_TIMEOUT" }
          catch (e: Exception) { stage+" "+e.javaClass.simpleName }
    }

    private fun family(port: Int?, log: MutableList<String>): Boolean {
        val work = addresses.mapValues { (key, ip) -> pool.submit(Callable { tls(key,ip,port) }) }
        val until = SystemClock.elapsedRealtime() + minOf(remaining(),5200L)
        val good = mutableSetOf<String>()
        for ((key,f) in work) {
            val result = try { f.get((until-SystemClock.elapsedRealtime()).coerceAtLeast(1L),TimeUnit.MILLISECONDS) }
                catch (_: Exception) { f.cancel(true); "TIMEOUT" }
            log.add(key+" · "+result)
            if (result.startsWith("OK ")) good.add(key)
            if(port!=null && result=="TLS_HANDSHAKE_ERROR")unsafe=true
        }
        val families = listOf("IPv4","IPv6").joinToString(" · ") { f ->
            f+" "+NetworkReview.state(good.count { it.endsWith(f) }, work.keys.count { it.endsWith(f) })
        }
        log.add("TLS · "+families)
        if(port!=null)videoTls=good.any { it.startsWith("www.youtube.com ") }
        if(port!=null)proof=PathProof(good.size,work.size,-1,-1)
        if (port == null) baseline.addAll(good)
        if (!good.containsAll(baseline)) { log.add("Регрессия TLS · "+(baseline-good).joinToString()); return false }
        return good.isNotEmpty()
    }

    private fun transfer(url: String,port: Int?,log: MutableList<String>): Boolean {
        if (stop() || remaining()<1500L || (port!=null && !available())) return false
        val proxy = if (port == null) Proxy.NO_PROXY else Proxy(Proxy.Type.SOCKS,InetSocketAddress("127.0.0.1",port))
        if(port!=null)attempts++
        val start=SystemClock.elapsedRealtime()
        val dest=URL(url+(if ('?' in url) "&" else "?")+"probe="+start)
        val c=try { dest.openConnection(proxy) as HttpsURLConnection } catch(e: Exception) {
            payload=dest.host+" · "+e.javaClass.simpleName
            log.add(payload)
            return false
        }
        val points=IntArray(8){-1}
        val marks=intArrayOf(1,8,16,20,32,64,128,256)
        var bytes=0
        var last=start
        var status="INCONCLUSIVE"
        try {
            ProbeEpoch.current?.watch(c){c.disconnect()}
            c.connectTimeout=2400
            c.readTimeout=3000
            c.instanceFollowRedirects=false
            c.useCaches=false
            c.setRequestProperty("Connection","close")
            c.setRequestProperty("Accept-Encoding","identity")
            val ranged=dest.host=="fsn1-speed.hetzner.com" || dest.host=="speedtest.tele2.net"
            if(ranged)c.setRequestProperty("Range","bytes=0-262143")
            val code=c.responseCode
            val validRange=ranged && code==206 && c.getHeaderField("Content-Range")?.startsWith("bytes 0-262143/")==true
            if(code!=200 && !validRange){ status="HTTP "+code; return false }
            if(c.contentType?.startsWith("text/",true)==true){status="TEXT_RESPONSE";return false}
            if(c.contentEncoding?.lowercase()?.let { it!="identity" }==true)return false
            c.inputStream.use { input ->
                val buffer=ByteArray(4096)
                while(bytes<262144 && !stop() && remaining()>0 && SystemClock.elapsedRealtime()-start<10000L) {
                    val n=input.read(buffer,0,minOf(buffer.size,262144-bytes))
                    if(n<0)break
                    bytes+=n; budget.charge(port==null,n); last=SystemClock.elapsedRealtime()
                    for(i in marks.indices) if(points[i]<0 && bytes>=marks[i]*1024)points[i]=(last-start).toInt()
                }
            }
            if(bytes==262144){status="OK";validSamples++}
            return bytes==262144
        } catch (_: SocketTimeoutException) {
            status=if(TunePolicy.stall(bytes,SystemClock.elapsedRealtime()-last)) "STALL_16_20_KIB · признак" else "TIMEOUT"
            return false
        } catch (e: Exception) {status=e.javaClass.simpleName;return false}
        finally {
            if(status.startsWith("STALL_"))stalls++
            if(port!=null) {
                if(Trial42.unreachable(status,bytes))unreachableCount++
                if(status=="OK")proof=proof.copy(at64=points[5],at256=points[7])
                else if(Trial42.unreachable(status,bytes)){ if(status=="TIMEOUT")timedOut++ }
                else unsafe=true
            }
            payload=dest.host+" · "+status+" · "+bytes+" Б · 64/256 КиБ "+listOf(points[5],points[7]).joinToString("/") { if(it<0)"–" else it.toString() }+" мс"
            ProbeEpoch.current?.done(c)
            c.disconnect()
            log.add("КиБ 1/8/16/20/32/64/128/256  "+points.mapIndexed { i,t -> if(t>=0)"■" else if(i in 2..3 && status.startsWith("STALL"))"!" else "□" }.joinToString(" "))
            log.add(dest.host+" · "+status+" · "+bytes+" Б · мс "+points.joinToString("/") { if(it<0)"–" else it.toString() })
        }
    }

    fun begin(focus: Focus, log: MutableList<String>) {
        log.add("AutoTune V2 · до подбора без VPN · точки 1/8/16/20/32/64/128/256 КиБ")
        val hosts = when(focus) {
            Focus.MESSENGER -> listOf("web.telegram.org","t.me")
            Focus.CHAT -> listOf("discord.com")
            Focus.VIDEO -> listOf("www.youtube.com","i.ytimg.com")
            Focus.BALANCED -> listOf("www.youtube.com","web.telegram.org","t.me","discord.com")
            else -> listOf("www.youtube.com","web.telegram.org","t.me")
        }
        val tasks=hosts.associateWith { h -> pool.submit(Callable { InetAddress.getAllByName(h).toList() }) }
        for((host,f) in tasks) {
            val ips=try{ f.get(2200,TimeUnit.MILLISECONDS) } catch (_:Exception){ f.cancel(true);emptyList() }
            for(v6 in listOf(false,true)){
                val key=host+if(v6)" IPv6" else " IPv4"
                val address=ips.firstOrNull { (it is Inet6Address)==v6 && !it.isAnyLocalAddress && !it.isLoopbackAddress && !it.isSiteLocalAddress && !it.isLinkLocalAddress && !it.isMulticastAddress }
                if(address!=null)addresses[key]=address else log.add(key+" · нет адреса")
            }
        }
        family(null,log)
        budget.baseline { url ->
            if(stop() || remaining()<15000L)false else {
                val ok=transfer(url,null,log)
                log.add("Контроль V2 · без профиля · "+payload)
                ok
            }
        }
        if(budget.direct==null)log.add("Контроль V2 · прямой замер недоступен. Проверяем 256 КиБ через кандидатов после HTTPS.")
    }
    fun verify(port: Int, log: MutableList<String>, diagnostic:Boolean=false):Boolean {
        payload="нет замера"
        manualOnly=false
        videoControlReady=false
        videoTls=false
        unreachableCount=0
        unsafe=false
        timedOut=0
        proof=PathProof(0,0,-1,-1)
        if(stop() || !available() || remaining()<1500L)return false
        if(!family(port,log) || unsafe){
            payload="TLS не подтверждён · загрузка пропущена"
            return false
        }
        val starting=budget.through==null && budget.direct==null
        if(diagnostic) {
            // Diagnostics may spend bytes but cannot set the comparison reference.
            val reference=budget.direct?:budget.through
            val urls=if(reference!=null)listOf(reference) else controls
            val loaded=urls.any { url ->
                if(stop() || !available() || remaining()<1500L)false else {
                    val ok=transfer(url,port,log)
                    log.add("Контроль V2 · только диагностика · "+payload)
                    ok
                }
            }
            videoControlReady=!unsafe && !stop() && remaining()>0L &&
                (loaded || (starting && unreachableCount==controls.size))
            if(!loaded && starting && unreachableCount==controls.size)
                log.add("Контроль V2 · все контрольные узлы недоступны · 0 Б · скорость не оценена")
            return loaded
        }
        val ok=budget.confirm(true,{!stop() && remaining()>0L}) { url ->
            val passed=transfer(url,port,log)
            if(!passed)log.add("Контроль V2 · через профиль · "+payload)
            passed
        }
        manualOnly=Score40.manual(!starting,true,!ok && timedOut==controls.size,unsafe || stop() || remaining()==0L)
        if(ok && starting)log.add("Контроль V2 · образец выбран через профиль · "+payload)
        return ok
    }
}
