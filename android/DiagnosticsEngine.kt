// Smart Zapret Host, Android edition. GPL-3.0.
package io.github.dovecoteescapee.byedpi

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.os.SystemClock
import android.util.Log
import io.github.dovecoteescapee.byedpi.core.ByeDpiProxy
import io.github.dovecoteescapee.byedpi.core.ByeDpiProxyCmdPreferences
import kotlinx.coroutines.*
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.ServerSocket
import java.net.URL
import java.util.concurrent.Callable
import java.util.concurrent.Executors
import javax.net.ssl.HttpsURLConnection

data class ServiceTarget(
    val label: String,
    val url: String,
    val weight: Int
)

data class ServiceResult(
    val label: String,
    val url: String,
    val ok: Boolean,
    val statusCode: Int,
    val elapsedMs: Long,
    val summary: String
)

data class AutoPickProgress(
    val index: Int,
    val total: Int,
    val presetName: String,
    val detail: String
)

data class AutoPickResult(
    val bestPreset: AltPreset?,
    val verdict: String,
    val details: List<String>,
    val ranked: List<String> = emptyList(),
    val manual: AltPreset? = null,
    val checkedNetwork: String = ""
)

object DiagnosticsEngine {
    val targets: List<ServiceTarget> = listOf(
        ServiceTarget("YouTube", "https://www.youtube.com/generate_204", 4),
        ServiceTarget("YouTube API", "https://youtubei.googleapis.com/", 3),
        ServiceTarget("YouTube · обложки", "https://i.ytimg.com/vi/aqz-KE-bpKQ/hqdefault.jpg", 3),
        ServiceTarget("Googlevideo · HTTPS", "https://redirector.googlevideo.com/report_mapping", 3),
        ServiceTarget("YouTube · страница", "https://www.youtube.com/", 6),
        ServiceTarget("Telegram Web", "https://web.telegram.org/k/", 3),
        ServiceTarget("Telegram · ссылки", "https://t.me/telegram", 1),
        ServiceTarget("Discord", "https://discord.com", 2),
        ServiceTarget("Roblox · один узел CDN", "https://tr.rbxcdn.com", 1),
        ServiceTarget("The Isle API", "https://api.findtheisle.com", 1),
        ServiceTarget("Epic Online Services", "https://api.epicgames.dev/", 1),
        ServiceTarget("Genoma Evrima", "https://www.genoma-evrima.ru/", 1)
    )

    val maxScore: Int = targets.sumOf { it.weight }

    fun probeOnce(target: ServiceTarget, proxyPort: Int?, timeoutMs: Int): ServiceResult {
        val start = SystemClock.elapsedRealtime()
        var conn: HttpsURLConnection? = null
        return try {
            val url = URL(target.url)
            conn = if (proxyPort != null && proxyPort > 0) {
                val socks = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", proxyPort))
                url.openConnection(socks) as HttpsURLConnection
            } else {
                url.openConnection() as HttpsURLConnection
            }
            val tracked=conn
            ProbeEpoch.current?.watch(tracked){tracked.disconnect()}
            conn.connectTimeout = timeoutMs
            conn.readTimeout = timeoutMs
            conn.requestMethod = "GET"
            conn.instanceFollowRedirects = false
            conn.useCaches = false
            conn.setRequestProperty("User-Agent", "SmartZapretHost-Android/3.1.0")
            conn.setRequestProperty("Connection", "close")
            val homepage = target.label == "YouTube · страница"
            if (homepage) {
                conn.setRequestProperty("Accept", "text/html")
            }
            val code = conn.responseCode
            if (homepage && code in 300..399 && target.url == "https://www.youtube.com/") {
                conn.disconnect()
                val remaining = timeoutMs - (SystemClock.elapsedRealtime() - start).toInt()
                if (remaining < 500) throw java.net.SocketTimeoutException()
                // Never follow an arbitrary Location or exchange cookies with a consent page.
                val alternate = probeOnce(target.copy(url = "https://www.youtube.com/embed/aqz-KE-bpKQ"), proxyPort, remaining)
                return alternate.copy(elapsedMs = SystemClock.elapsedRealtime() - start,
                    summary = "Главная HTTP $code · HTML плеера: ${alternate.summary}")
            }
            val thumbnail = target.label == "YouTube · обложки"
            var bytes = 0
            val limit = if (homepage) 98304 else 65536
            val page = java.io.ByteArrayOutputStream()
            if ((homepage || thumbnail) && code == 200) {
                val buffer = ByteArray(4096)
                conn.inputStream.use { stream ->
                    while (bytes < limit) {
                        if (SystemClock.elapsedRealtime() - start > timeoutMs) throw java.net.SocketTimeoutException()
                        val n = stream.read(buffer, 0, minOf(buffer.size, limit - bytes))
                        if (n < 0) break
                        if (homepage) page.write(buffer, 0, n)
                        bytes += n
                    }
                }
            }
            val ms = (SystemClock.elapsedRealtime() - start).coerceAtLeast(1)
            val reachable = when (target.label) {
                "YouTube · страница" -> code == 200 && bytes >= 32768 &&
                    conn.contentType.orEmpty().startsWith("text/html") &&
                    page.toString("UTF-8").contains("youtube", ignoreCase = true)
                "YouTube" -> code == 204
                "YouTube · обложки" -> code == 200 && bytes >= 2048 &&
                    (conn.contentLength <= 0 || bytes >= minOf(65536, conn.contentLength)) &&
                    conn.contentType.orEmpty().startsWith("image/")
                "Telegram Web", "Telegram · ссылки" -> code in 200..399
                "Googlevideo · HTTPS" -> code in 200..299
                else -> ProfileSafety.serviceResponse(code)
            }
            val note = when {
                homepage -> " · ${bytes / 1024} КБ" + if (reachable) " HTML" else " · содержимое не подтверждено"
                thumbnail && reachable -> " · ${bytes / 1024} КБ"
                target.label == "YouTube API" && code == 405 -> " (HTTPS отвечает, GET не поддерживается)"
                code == 404 -> " (HTTPS отвечает, путь не найден)"
                !reachable -> " (неожиданный ответ)"
                code in 400..499 -> " (TLS/HTTP доступен)"
                code >= 500 -> " (ошибка сервера; TLS доступен)"
                else -> ""
            }
            ServiceResult(
                label = target.label,
                url = target.url,
                ok = reachable,
                statusCode = code,
                elapsedMs = ms,
                summary = "HTTP $code · $ms мс$note"
            )
        } catch (e: Exception) {
            val ms = (SystemClock.elapsedRealtime() - start).coerceAtLeast(1)
            val err = e.javaClass.simpleName + (e.message?.take(60)?.let { ": $it" } ?: "")
            ServiceResult(
                label = target.label,
                url = target.url,
                ok = false,
                statusCode = 0,
                elapsedMs = ms,
                summary = "Сбой HTTPS-проверки ($err)"
            )
        } finally {
            conn?.let { ProbeEpoch.current?.done(it) }; runCatching { conn?.disconnect() }
        }
    }

    fun probeWithRetry(target: ServiceTarget, proxyPort: Int?, timeoutMs: Int, retries: Int = 1): ServiceResult {
        var result = probeOnce(target, proxyPort, timeoutMs)
        var left = retries
        while (!result.ok && result.statusCode !in 400..499 && left > 0) {
            left--
            try { Thread.sleep(200) } catch (_: InterruptedException) { break }
            result = probeOnce(target, proxyPort, timeoutMs)
        }
        if (!result.ok && retries > 0 && result.statusCode == 0 &&
            (result.summary.contains("Host unreachable", ignoreCase = true) ||
             result.summary.contains("UnknownHostException"))) {
            val addresses = try {
                InetAddress.getAllByName(URL(target.url).host).toList()
            } catch (_: java.net.UnknownHostException) {
                emptyList<InetAddress>()
            } catch (_: Exception) {
                return result.copy(summary = result.summary + " · DNS не проверен")
            }
            val ipv4 = addresses.count { it is java.net.Inet4Address }
            val ipv6 = addresses.count { it is java.net.Inet6Address }
            val detail = when {
                target.label.startsWith("Roblox") && addresses.isEmpty() -> "Нет адреса tr.rbxcdn.com. Вход в игру не проверялся"
                addresses.isEmpty() -> "Системный DNS не вернул адрес"
                addresses.all { it.isLoopbackAddress || it.isAnyLocalAddress } -> "DNS вернул только локальный или нулевой адрес"
                else -> "DNS IPv4=$ipv4, IPv6=$ipv6 · соединение не установлено"
            }
            return result.copy(summary = "$detail · ${result.elapsedMs} мс · ${result.summary}")
        }
        return result
    }

    // Separate probes, not a reconstruction of another app's encrypted traffic.
    private fun stages(host: String, port: Int?, address: InetAddress): Pair<String,Long?> {
        val fields = mutableListOf<String>()
        val started = SystemClock.elapsedRealtime()
        var elapsed: Long? = null
        var stage = if (port == null) "TCP" else "TCP через SOCKS"
        var t = SystemClock.elapsedRealtime()
        fun finish() {
            val now = SystemClock.elapsedRealtime()
            fields.add("$stage ${now - t} мс")
            t = now
        }
        try {
            fields.add((if (address is java.net.Inet6Address) "IPv6 " else "IPv4 ") + address.hostAddress)
            val proxy = if (port == null) Proxy.NO_PROXY else Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", port))
            java.net.Socket(proxy).use { raw ->
                ProbeEpoch.current?.watch(raw){raw.close()}
                raw.soTimeout = 3500
                raw.connect(InetSocketAddress(address, 443), 3500)
                finish()
                stage = "TLS"
                val factory = HttpsURLConnection.getDefaultSSLSocketFactory()
                (factory.createSocket(raw, host, 443, true) as javax.net.ssl.SSLSocket).use { tls ->
                    tls.soTimeout = 3500
                    tls.sslParameters = tls.sslParameters.apply { endpointIdentificationAlgorithm = "HTTPS" }
                    tls.startHandshake()
                    finish()
                    elapsed = t - started
                }
            }
        } catch (e: Exception) {
            val reason = when {
                stage == "TLS" -> "TLS после подключения"
                port != null && e.message.orEmpty().contains("SOCKS", true) -> "SOCKS · " + e.message.orEmpty().take(70)
                else -> stage
            }
            fields.add("$reason · ${e.javaClass.simpleName} за ${SystemClock.elapsedRealtime() - t} мс")
        }
        return fields.joinToString(" · ") to elapsed
    }

    fun candidates(addresses: List<InetAddress>, only4: Boolean): List<InetAddress> {
        val usable = addresses.distinct().filter {
            !it.isAnyLocalAddress && !it.isLoopbackAddress && !it.isLinkLocalAddress &&
                !it.isSiteLocalAddress && !it.isMulticastAddress &&
                (it !is java.net.Inet6Address || (it.address[0].toInt() and 0xe0) == 0x20) &&
                (it !is java.net.Inet4Address || (it.address[0].toInt() and 255) in 1..223)
        }
        return usable.filterIsInstance<java.net.Inet4Address>().take(2) +
            usable.filterIsInstance<java.net.Inet6Address>().take(if (only4) 0 else 2)
    }

    fun stageReport(port: Int?, only4: Boolean): String {
        val hosts = listOf("www.youtube.com","i.ytimg.com","web.telegram.org","discord.com")
        val pool = Executors.newFixedThreadPool(hosts.size * 5)
        val deadline = SystemClock.elapsedRealtime() + 7800L
        fun <T> await(job: java.util.concurrent.Future<T>): T? = try {
            job.get((deadline-SystemClock.elapsedRealtime()).coerceAtLeast(0L),java.util.concurrent.TimeUnit.MILLISECONDS)
        } catch (_: Exception) { null }
        return try {
            val checks = hosts.map { host -> pool.submit(Callable {
                val start = SystemClock.elapsedRealtime()
                val addresses = try { InetAddress.getAllByName(host).toList() }
                catch (_: Exception) { emptyList<InetAddress>() }
                val time = SystemClock.elapsedRealtime()-start
                val selected = candidates(addresses,only4)
                val probes = selected.map { address ->
                    pool.submit(Callable { stages(host,port,address) })
                }
                val results = probes.map { await(it) }
                val fastest = results.mapIndexedNotNull { i,r -> r?.second?.let { i to it } }.minByOrNull { it.second }
                buildString {
                    fun outcomes(ip6:Boolean) = selected.indices.filter { (selected[it] is java.net.Inet6Address)==ip6 }
                        .map { results[it]?.second!=null }
                    appendLine(NetworkReview.families(host,outcomes(false),outcomes(true),only4))
                    append("$host · DNS $time мс")
                    if (selected.isEmpty()) append(" · нет подходящих адресов")
                    if (only4 && addresses.any { it is java.net.Inet6Address }) append(" · IPv6 пропущен по режиму VPN")
                    for ((i,result) in results.withIndex()) {
                        append("\n  " + (result?.first ?: "${selected[i].hostAddress} · превышено время проверки"))
                        if (i == fastest?.first && selected.size > 1) append(" · лучший TCP + TLS ${result?.second} мс")
                    }
                }
            }) }
            checks.mapIndexed { i,job -> await(job) ?: "${hosts[i]} · превышено время проверки" }
                .joinToString("\n")
        } finally { pool.shutdownNow() }
    }

    fun serviceSummary(rows: List<ServiceResult>): String {
        val lookup = rows.associateBy { it.label }
        fun group(title: String, indices: List<Int>): String {
            val checks = indices.map { lookup[targets[it].label] }
            val passed = checks.count { it != null && it.ok && it.statusCode in 200..399 }
            return "$title · $passed из ${indices.size}\n" +
                indices.joinToString("\n") { i ->
                    val r = lookup[targets[i].label]
                    val status = when {
                        r == null -> "нет проверки"
                        r.statusCode in 100..599 -> "HTTP ${r.statusCode} · ${r.elapsedMs} мс"
                        else -> "${r.summary.take(180)} · ${r.elapsedMs} мс"
                    }
                    "${targets[i].label} · $status"
                }
        }
        return group("YouTube · HTTPS",listOf(0,2,3,4)) + "\n\n" +
            group("Telegram · HTTPS",listOf(5,6)) +
            "\nПроверены веб-узлы. Запуск видео и доставку сообщений оценивает пользователь."
    }

    fun jointFailures(port: Int): String {
        require(port > 0)
        val rows = diagnoseAll(port, 4000, 0, checks = listOf(0,2,3,4,5,6).map { targets[it] })
        return SessionPolicy.postCheck(rows.take(4).all { it.ok }, rows[4].ok, rows[5].ok)
    }

    fun diagnoseAll(
        proxyPort: Int?,
        timeoutMs: Int = 5500,
        retries: Int = 1,
        checks: List<ServiceTarget> = targets,
        thumbnailBatch: Boolean = false,
        secondaryTelegram: Boolean = false,
        onEach: ((ServiceResult) -> Unit)? = null
    ): List<ServiceResult> {
        val pool = Executors.newFixedThreadPool(checks.size + if (thumbnailBatch) 2 else 0)
        return try {
            val futures = checks.map { target ->
                pool.submit(Callable {
                    val res = if (thumbnailBatch && target.label == "YouTube · обложки") {
                        // Same test video, three image sizes. Preserve the HQ probe in the 12-target score.
                        val extras = listOf("mqdefault", "default").map { size ->
                            pool.submit(Callable {
                                probeOnce(target.copy(url = target.url.replace("hqdefault", size)), proxyPort, timeoutMs)
                            })
                        }
                        val primary = probeOnce(target, proxyPort, timeoutMs)
                        val batch = listOf(primary) + extras.map { it.get() }
                        val samples = batch.joinToString(" / ") {
                            if (it.ok) "${it.elapsedMs} мс" else "сбой (${it.elapsedMs} мс)"
                        }
                        primary.copy(summary = primary.summary + " · параллельно HQ/MQ/мини: $samples · успешных ${batch.count { it.ok }}/3")
                    } else if (secondaryTelegram && target.label.startsWith("Telegram"))
                        probeOnce(target, proxyPort, minOf(2000, timeoutMs))
                    else probeWithRetry(target, proxyPort, timeoutMs, retries)
                    onEach?.invoke(res)
                    res
                })
            }
            futures.map { it.get() }
        } finally {
            pool.shutdownNow()
        }
    }

    fun explainProblems(context: Context): String {
        val problems = ArrayList<String>()
        val cm = context.getSystemService(ConnectivityManager::class.java)
        val net = cm?.activeNetwork
        val cap = cm?.getNetworkCapabilities(net)
        if (cap == null || !cap.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)) {
            problems.add("Нет активного интернет-подключения. Проверьте Wi-Fi или мобильную сеть.")
        }

        val dnsOk = runCatching { InetAddress.getAllByName("www.youtube.com").isNotEmpty() }.getOrDefault(false)
        if (!dnsOk) {
            problems.add("DNS не разрешает youtube.com. Попробуйте сменить сеть или включить частный DNS в настройках Android.")
        }

        val vpnOn = SmartVpn.state == SmartVpn.State.ON
        val port = SmartVpn.activePort.takeIf { vpnOn && it > 0 }
        if (!vpnOn) {
            problems.add("Локальный VPN сейчас выключен. Включите его на вкладке «Обзор».")
        }

        val results = diagnoseAll(port, timeoutMs = 4500, retries = 1)
        val failed = results.filter { !it.ok && it.statusCode !in listOf(404,405) }.map { it.label }
        if (failed.isNotEmpty()) {
            val hint = if (results.any { !it.ok && it.summary.contains("DNS") })
                results.filter { !it.ok && it.summary.contains("DNS") }.joinToString("\n") { it.label + " · " + it.summary }
            else if (vpnOn) "Нажмите «Подобрать стратегию» или выберите другой Alt." else "Включите VPN и повторите проверку."
            problems.add("Проверку не прошли: ${failed.joinToString(", ")}. $hint")
        }

        val header = if (vpnOn && port != null) "Профиль · ${SmartVpn.activePresetName}\n${SmartVpn.activeIp.report}\nХосты · ${StrategyStore.hostsSummary(context)}"
            else "Без VPN Smart Zapret · профиль не проверяется"
        return if (problems.isEmpty()) {
            "$header\n\nПроверенные узлы отвечают. Воспроизведение видео нужно проверить в YouTube."
        } else {
            "$header\n\n" + problems.joinToString("\n\n")
        }
    }

    fun runAutoPick(
        context: Context,
        onProgress: (AutoPickProgress) -> Unit,
        isCancelled: () -> Boolean,
        quick: Boolean = false,
        v2: Boolean = false
    ): AutoPickResult = runBlocking {
        val cm = context.getSystemService(ConnectivityManager::class.java)
        val network = cm.activeNetwork
        val focus = StrategyStore.priority(context)
        val rejected = focus.exclusions(StrategyStore.videoFailures(context), StrategyStore.telegramFailures(context))
        val eligible = StrategyStore.builtInPresets.filterNot { it.id == ProfileSafety.MANUAL_ONLY || it.id in rejected }
        val localKey=StrategyStore.networkKey(context)
        val activeId = StrategyStore.getSelectedPresetId(context)
        val preferred = if(v2) NetworkReview.candidate(activeId,StrategyStore.hint(context,localKey),
            StrategyStore.explicit(context,localKey),eligible.map { it.id }) else activeId
        val presets = if (!quick && !v2) eligible else {
            val ids = LocalSelection.order(eligible.map { it.id }, preferred,
                StrategyStore.ranked(context,localKey) + if(v2 && localKey.startsWith("cell_")) listOf("alt1_auto","alt12_compat") else emptyList())
            ids.mapNotNull { id -> eligible.find { it.id==id } }
        }
        val core = targets.take(5).filterNot { it.label == "YouTube API" }
        val checked = when (focus) {
            Focus.VIDEO, Focus.JOINT -> core + targets.slice(5..6)
            Focus.CHAT -> listOf(targets[7])
            Focus.MESSENGER -> targets.slice(5..6)
            Focus.BALANCED -> core + targets.slice(5..7)
        }
        val webOnly = mutableListOf<Rating>()
        val qualified = mutableListOf<Rating>()
        fun measure(row: List<ServiceResult>): Round {
            val byLabel = row.associateBy { it.label }
            fun passed(i: Int) = byLabel[targets[i].label]?.ok == true
            val yt = ProfileSafety.videoWeb(passed(0), passed(2), passed(3), passed(4))
            val tg = byLabel[targets[5].label]?.ok == true
            val links = byLabel[targets[6].label]?.ok == true
            val dc = byLabel["Discord"]?.let { it.ok && it.statusCode in 200..399 } == true
            val timing = if (focus == Focus.BALANCED) row.filterIndexed { i, _ ->
                if (i < core.size) yt else if (i < core.size + 2) tg && links else dc
            } else if (focus == Focus.VIDEO) row.take(core.size) else row
            val page = byLabel[core.last().label]?.let { it.ok && !it.url.contains("/embed/") } == true
            return Round(yt, page, tg, links, dc, timing.maxOfOrNull { it.elapsedMs } ?: Long.MAX_VALUE)
        }
        val breakdown = ArrayList<String>()

        val scores=mutableMapOf<String,Int>()
        val history41=linkedMapOf<String,List<Round>>()
        val explored=mutableSetOf<String>()
        val rows40=linkedMapOf<String,String>()
        val offers=mutableSetOf<String>()
        val videoTrials=mutableSetOf<String>()
        val grades40=StrategyStore.grades(context)
        val slow40=StrategyStore.slow(context)
        val finalists=mutableListOf<AltPreset>()
        fun points40(r:Rating) = scores[r.id] ?: 0
        var tried = 0
        val tuning = if(v2) TuneV2(quick,isCancelled) else null
        if(preferred!=activeId)breakdown.add("Перенос V2 · повторная проверка $preferred по истории сети")
        try {
        if(tuning!=null){
            onProgress(AutoPickProgress(0,presets.size,"AutoTune V2","Прямая сеть · IPv4/IPv6 и 256 КиБ"))
            tuning.begin(focus,breakdown)
        }
        val repeats=if(v2 && !quick)3 else 0
        for (index in 0 until (presets.size+repeats)) {
            val repeatTrial=index>=presets.size
            if(index==presets.size) {
                val top=qualified.sortedByDescending { points40(it) }.take(repeats)
                finalists.addAll(top.mapNotNull { r -> presets.find { it.id==r.id } })
            }
            val preset=if(repeatTrial)finalists.getOrNull(index-presets.size)?:break else presets[index]
            val progressSize=if(repeatTrial)presets.size+finalists.size else presets.size
            if(repeatTrial && (tuning==null || !tuning.available() || tuning.remaining()<18000L)){
                breakdown.add("Контроль V2 · на повторный замер не хватило времени или трафика")
                break
            }
            if(repeatTrial)breakdown.add("Контроль V2 · повтор "+preset.name)
            if(tuning!=null && !tuning.available()) {
                breakdown.add("Контроль V2 · лимит контрольных загрузок через профили. Не проверено: "+(presets.size-index))
                break
            }
            if(tuning!=null && tuning.remaining()<3500L){ breakdown.add("Контроль V2 · время истекло · не проверено: "+(presets.size-index)); break }
            if (isCancelled() || network == null || cm.activeNetwork != network) break
            onProgress(
                AutoPickProgress(
                    index = index + 1,
                    total = progressSize,
                    presetName = preset.name,
                    detail = "Запуск ByeDPI…"
                )
            )

            val port = runCatching {
                ServerSocket(0, 1, InetAddress.getByName("127.0.0.1")).use { it.localPort }
            }.getOrNull() ?: continue

            val cmd = StrategyStore.buildCommandLine(
                context = context,
                port = port,
                overrideArgs = preset.args,
                applyHostFilter = true
            )
            val proxy = ByeDpiProxy()
            val ready = CompletableDeferred<Unit>()
            val worker = launch(Dispatchers.IO) {
                try {
                    proxy.startProxy(ByeDpiProxyCmdPreferences(cmd)) { ready.complete(Unit) }
                } catch (e: Exception) {
                    Log.w("SmartDiag", "AutoPick proxy error for ${preset.id}: ${e.message}")
                } finally {
                    if (!ready.isCompleted) ready.completeExceptionally(IllegalStateException("start failed"))
                }
            }

            try {
                val started = withTimeoutOrNull(4500) {
                    runCatching { ready.await() }.isSuccess
                } == true
                if (!started) {
                    breakdown.add("${preset.name}: не запустился")
                    continue
                }
                delay(250)
                if (isCancelled()) break

                onProgress(
                    AutoPickProgress(
                        index = index + 1,
                        total = presets.size,
                        presetName = preset.name,
                        detail = "Проверка · ${focus.title}"
                    )
                )

                if(!repeatTrial)tried++
                val samples = mutableListOf<Round>()
                val errors = linkedSetOf<String>()
                for (round in 1..3) {
                    if (isCancelled() || cm.activeNetwork != network) break
                    if (tuning!=null && tuning.remaining()<1500L)break
                    if (samples.count { !it.matches(focus) } >= 2 &&
                        (tuning==null || Service41.stable(focus,samples).isEmpty())) break
                    onProgress(AutoPickProgress(index + 1, progressSize, preset.name, "${focus.title} · попытка $round/3"))
                    if (round > 1) delay(350)
                    val row = withContext(Dispatchers.IO) {
                        diagnoseAll(port, 5000, 0, checks = checked, secondaryTelegram = focus == Focus.VIDEO)
                    }
                    samples.add(measure(row))
                    errors.addAll(row.filterNot { it.ok }.map { it.label })
                }
                val rating = Rating.evaluate(preset.id, focus, samples)
                val quorum=Service41.quorum(focus,samples)
                val partial=Service41.stable(focus,samples).filterNot { it in explored }
                val extra=tuning!=null && !quorum && !repeatTrial && partial.isNotEmpty() &&
                    tuning.remaining()>=6000L && !isCancelled() && cm.activeNetwork==network
                val accepted = if(tuning==null) true else if(quorum || extra){
                    onProgress(AutoPickProgress(index+1,progressSize,preset.name,"V2 · проверка TLS и 256 КиБ"))
                    if(!repeatTrial && quorum)webOnly.add(rating)
                    breakdown.add("V2 · "+preset.name)
                    if(extra){
                        explored.addAll(partial)
                        breakdown.add("Контроль V2 · частичный результат · "+partial.joinToString()+" · без автозамены")
                    }
                    tuning.verify(port,breakdown,extra) && quorum
                } else false
                val incomplete=repeatTrial && (samples.size<3 && samples.count{!it.matches(focus)}<2 ||
                    tuning!=null && (tuning.remaining()<1500L || tuning.payload=="нет замера" && samples.size==3 && rating.passed>=2))
                if(incomplete){breakdown.add("Контроль V2 · повтор не завершён, оставлен первый замер");break}
                if(repeatTrial)qualified.removeAll { it.id==preset.id }
                if(accepted)qualified.add(rating)
                if(tuning!=null) {
                    val short=preset.name.substringBefore(" · ")
                    history41[short]=history41[short].orEmpty()+samples
                    val measured = quorum || extra
                    val data = if(measured) tuning.payload else "контроль пропущен"
                    val value=Score40.rate(focus,samples,if(measured)tuning.proof else null,grades40[preset.id],preset.id in slow40)
                    val combined=if(repeatTrial)minOf(value,scores[preset.id]?:value) else value
                    scores[preset.id]=combined
                    if(!repeatTrial && quorum && tuning.manualOnly)offers.add(preset.id)
                    if(repeatTrial) { offers.remove(preset.id); videoTrials.remove(preset.id) }
                    if(extra && Trial42.video(focus,samples,tuning.videoTls,tuning.videoControlReady,
                            preset.id in rejected || preset.id in slow40 || grades40[preset.id]==2))
                        videoTrials.add(preset.id)
                    val score=if(accepted)"$combined/100" else "не подтверждён"
                    val services=Score40.services(focus,samples).joinToString(" · ") { it.first+" "+it.second+"/"+samples.size }
                    val state=when {
                        accepted -> "подтверждён"
                        preset.id in offers -> "только веб · файлы недоступны"
                        extra -> "частично · нет кворума · $data"
                        samples.size<2 -> "не хватает замеров"
                        !measured && Service41.stable(focus,samples).isNotEmpty() -> "нет кворума · повтор или лимит диагностики"
                        !measured -> "нет двух успешных раундов по приоритету"
                        else -> data
                    }
                    val label=preset.name.substringBefore(" · ")+if(repeatTrial)" (повтор)" else ""
                    rows40[preset.id]="$label · $combined/100 · $state\n$services"
                    breakdown.add("Проверка V2 · "+preset.name.substringBefore(" ·")+" · "+score+" · раунды по приоритету "+rating.passed+"/"+samples.size+" · "+data)
                }
                val total = samples.size
                val note = if (samples.any { it.youtube && !it.page }) " · HTML плеера" else ""
                val finalNote = if (focus == Focus.JOINT) when {
                    samples.size < 3 -> " · два сбоя, остановлен"
                    rating.jointFinal -> " · финал пройден"
                    else -> " · сбой в финале"
                } else ""
                val tail = if (errors.isEmpty()) "" else "\nСбои: " + errors.joinToString()
                val timing = if (rating.passed == 0) "" else " · до ${rating.worst} мс"
                val points = mutableListOf<String>()
                if (focus.videoPriority || focus == Focus.BALANCED) points.add("YT ${samples.count { it.youtube }}/$total")
                if (focus != Focus.CHAT) {
                    points.add("TG Web ${samples.count { it.telegram }}/$total")
                    points.add("t.me ${samples.count { it.links }}/$total")
                }
                if (focus == Focus.CHAT || focus == Focus.BALANCED) points.add("Discord ${samples.count { it.discord }}/$total")
                breakdown.add("${preset.name}$timing\n${points.joinToString(" · ")}$note$finalNote$tail")
                if (cm.activeNetwork != network) break
                if (accepted && quick && LocalSelection.sufficient(samples,focus)) {
                    breakdown.add("Быстрый подбор · три стабильных раунда. Проверено ${index+1} из ${presets.size}.")
                    break
                }
            } finally {
                withContext(NonCancellable + Dispatchers.IO) {
                    runCatching { proxy.stopProxy() }
                    withTimeoutOrNull(3000) { worker.join() }
                }
                delay(150)
            }
        }

        } finally { tuning?.close() }
        val changed = cm.activeNetwork != network || network == null
        val tested = Rating.ranked(focus, qualified)
        val legacyRanking = if (focus.videoPriority) {
            val grades = StrategyStore.grades(context)
            val slow = StrategyStore.slow(context)
            val ordered = Playback.videoRank(tested,grades,slow,rejected)
            val weak = StrategyStore.repeatedProblems(context,StrategyStore.networkKey(context))
            val result = Playback.breakTies(ordered,weak,grades,slow)
            if (result != ordered) breakdown.add("При равных результатах учтены два последних теста с плохой оценкой и частыми ошибками TCP в VPN.")
            result

        } else tested.filterNot { it.id in rejected }
        if (rejected.isNotEmpty()) breakdown.add("Исключено по вашим отметкам: ${rejected.size}")
        val ranking=if(v2)legacyRanking.sortedByDescending { points40(it) } else legacyRanking
        val first = ranking.firstOrNull()
        val active = ranking.find { it.id==activeId }
        val best = if(v2 && active!=null && first!=null && active!=first && TunePolicy.keep(points40(active),points40(first))){
            breakdown.add("V2 · разница меньше 8 баллов, текущий профиль сохранён")
            active
        }else first
        val chosen = presets.firstOrNull { it.id == best?.id }
        if(tuning!=null) {
            val currentScore=active?.let { points40(it).toString()+"/100" } ?: "нет оценки"
            val candidateScore=best?.let { points40(it).toString()+"/100" } ?: "нет оценки"
            val passedIds=ranking.map{it.id}.toSet()
            val order=rows40.keys.sortedWith(compareByDescending<String>{it in passedIds}.thenByDescending{scores[it]?:0})
            val board=order.mapIndexed { i,id -> "Рейтинг · "+(i+1)+". "+rows40[id] }
            val skipped=presets.filterNot{it.id in rows40}.map{it.name.substringBefore(" · ")}
            if(skipped.isNotEmpty())breakdown.add("Контроль V2 · без оценки: "+skipped.joinToString())
            breakdown.addAll(0,board)
            breakdown.addAll(0,Service41.board(focus,history41))
            breakdown.add(0,"Сеть V2 · "+SessionPolicy.group(localKey)+" · "+focus.title+" · "+(if(quick)"быстрый" else "полный"))
            breakdown.add(0,"Выбор V2 · до: $activeId ($currentScore) · рекомендация: "+(chosen?.id?:"нет")+" ($candidateScore)")
            breakdown.add("Контроль V2 · запущено профилей $tried из "+presets.size+" · подтверждено "+ranking.size)
            breakdown.add(tuning.summary())
        }
        val web=Rating.ranked(focus,webOnly).sortedByDescending{points40(it)}.firstOrNull()
        val webPreset=presets.find{it.id==web?.id}
        val webName=webPreset?.name
        val allowManual=v2 && ranking.isEmpty() && !changed && !isCancelled() &&
            !StrategyStore.pinned(context) && StrategyStore.networkKey(context)==localKey
        val videoTrial=presets.firstOrNull { allowManual && web==null && it.id in videoTrials }
        val offer=webPreset?.takeIf{allowManual && it.id in offers} ?: videoTrial
        val failed=web?.let{ rows40[it.id]?.substringAfter('\n') }.orEmpty()
        val verdict = when {
            changed -> "Сеть изменилась. Профиль не изменён."
            isCancelled() -> "Автоподбор остановлен."
            videoTrial!=null -> "V2 · "+videoTrial.name+" · YouTube 3/3, TLS отвечает. Общий результат не подтверждён. "+
                (if(videoTrial.id==activeId)"Этот профиль уже выбран." else "Доступен ручной выбор.")+
                " Профиль не изменён. Проверьте запуск видео и Shorts отдельно."
            offer!=null -> "V2 · ${offer.name} · $failed. TLS частично или полностью доступен. Контрольные файлы не ответили. Автозамены нет."
            v2 && ranking.isEmpty() && webName!=null -> "V2 · по HTTPS лидирует $webName. TLS и 256 КиБ вместе не подтверждены. Профиль не изменён."
            v2 && ranking.isEmpty() -> "V2 · проверено профилей $tried из "+presets.size+". Нет общего подтверждения по приоритету. См. результаты по сервисам. Профиль не изменён."
            ranking.isEmpty() && focus == Focus.JOINT ->
                "Ни один профиль не прошёл два совместных раунда, включая последний. Оставлен ${StrategyStore.getSelectedPreset(context).name}. Проверьте исключения и результаты ниже."
            ranking.isEmpty() && rejected.isNotEmpty() ->
                "Замены нет. Отмеченные профили пропущены. Активный профиль оставлен без изменений."
            chosen == null || best == null -> "${focus.title} · нет профиля с двумя успешными попытками. Настройки сохранены."
            else -> "${focus.title} · HTTPS ${best.passed}/3 · ${chosen.name}\nМедиана ${best.median} мс · максимум ${best.worst} мс" +
                if (best.passed == 2) "\nВозможны перебои." else ""
        }
        AutoPickResult(
            bestPreset = if (!changed && !isCancelled()) chosen else null,
            verdict = verdict + if (focus.videoPriority && best != null)
                (StrategyStore.grades(context)[best.id]?.let { "\nВаша оценка запуска на этом подключении: " + Playback.label(it) } ?: "\nКандидат по HTTPS.") +
                " Видео и лента не проверены.\nYouTube и оба узла Telegram вместе: ${best.joint}/3. Чаты не проверялись." +
                (if (best.joint < 2) "\nСовместная работа с Telegram Web нестабильна." else "") else "",
            details = breakdown,
            manual = offer?.takeUnless { it.id==activeId }, checkedNetwork = localKey,
            ranked = (listOfNotNull(best?.id)+ranking.map { it.id }).distinct()
        )
    }
}
