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
    val bestScore: Int,
    val maxScore: Int,
    val okCount: Int,
    val totalServices: Int,
    val verdict: String,
    val details: List<String>,
    val ranked: List<String> = emptyList()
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
        ServiceTarget("Roblox CDN", "https://tr.rbxcdn.com", 1),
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
            conn.connectTimeout = timeoutMs
            conn.readTimeout = timeoutMs
            conn.requestMethod = "GET"
            conn.instanceFollowRedirects = false
            conn.useCaches = false
            conn.setRequestProperty("User-Agent", "SmartZapretHost-Android/2.9.7.5")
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
                "YouTube API" -> code in 200..399 || code == 404 || code == 405
                else -> code in 200..399 || code in listOf(400, 401, 403, 404, 405)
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
                summary = "Недоступен ($err)"
            )
        } finally {
            runCatching { conn?.disconnect() }
        }
    }

    fun probeWithRetry(target: ServiceTarget, proxyPort: Int?, timeoutMs: Int, retries: Int = 1): ServiceResult {
        var result = probeOnce(target, proxyPort, timeoutMs)
        var left = retries
        while (!result.ok && left > 0) {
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
                addresses.isEmpty() -> "Системный DNS не вернул адрес"
                addresses.all { it.isLoopbackAddress || it.isAnyLocalAddress } -> "DNS вернул только локальный или нулевой адрес"
                else -> "DNS IPv4=$ipv4, IPv6=$ipv6 · соединение не установлено"
            }
            return result.copy(summary = "$detail · ${result.elapsedMs} мс · ${result.summary}")
        }
        return result
    }

    fun diagnoseAll(
        proxyPort: Int?,
        timeoutMs: Int = 5500,
        retries: Int = 1,
        checks: List<ServiceTarget> = targets,
        onEach: ((ServiceResult) -> Unit)? = null
    ): List<ServiceResult> {
        val pool = Executors.newFixedThreadPool(checks.size)
        return try {
            val futures = checks.map { target ->
                pool.submit(Callable {
                    val res = probeWithRetry(target, proxyPort, timeoutMs, retries)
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
        val failed = results.filter { !it.ok }.map { it.label }
        if (failed.isNotEmpty()) {
            val hint = if (results.any { !it.ok && it.summary.contains("DNS") })
                results.filter { !it.ok && it.summary.contains("DNS") }.joinToString("\n") { it.label + " · " + it.summary }
            else if (vpnOn) "Нажмите «Подобрать стратегию» или выберите другой Alt." else "Включите VPN и повторите проверку."
            problems.add("Не отвечают: ${failed.joinToString(", ")}. $hint")
        }

        val preset = StrategyStore.getSelectedPreset(context)
        val header = "Профиль: ${preset.name}\nХосты: ${StrategyStore.hostsSummary(context)}"
        return if (problems.isEmpty()) {
            "$header\n\nПроверенные узлы отвечают. Воспроизведение видео нужно проверить в YouTube."
        } else {
            "$header\n\n" + problems.joinToString("\n\n")
        }
    }

    fun runAutoPick(
        context: Context,
        onProgress: (AutoPickProgress) -> Unit,
        isCancelled: () -> Boolean
    ): AutoPickResult = runBlocking {
        val cm = context.getSystemService(ConnectivityManager::class.java)
        val network = cm.activeNetwork
        val presets = StrategyStore.builtInPresets
        val core = targets.take(5)
        data class Candidate(val id: String, val passes: Int, val quality: Int, val latency: Long)
        val qualified = mutableListOf<Candidate>()
        // Never substitute an API status for the media host or a complete thumbnail.
        fun passes(row: List<ServiceResult>) = row[4].ok && row[2].ok && row[3].ok && row[0].ok && row[1].ok
        val telegram = targets.filter { it.label.startsWith("Telegram") }
        var bestPasses = 0
        var bestExtras = -1
        var bestPreset: AltPreset? = null
        var bestScore = -1
        var bestOkCount = 0
        var bestLatency = Long.MAX_VALUE
        val breakdown = ArrayList<String>()

        for ((index, preset) in presets.withIndex()) {
            if (isCancelled()) break
            onProgress(
                AutoPickProgress(
                    index = index + 1,
                    total = presets.size,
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
                        detail = "Проверка YouTube, Telegram и других сервисов…"
                    )
                )

                val results = withContext(Dispatchers.IO) {
                    diagnoseAll(proxyPort = port, timeoutMs = 5000, retries = 0)
                }
                val samples = mutableListOf(results.take(core.size))
                val tgSamples = mutableListOf(results.filter { it.label.startsWith("Telegram") })
                for (round in 2..3) {
                    if (isCancelled() || cm.activeNetwork != network) break
                    if (samples.count { !passes(it) } >= 2) break
                    onProgress(AutoPickProgress(index + 1, presets.size, preset.name, "YouTube · попытка $round/3"))
                    delay(300)
                    val next = withContext(Dispatchers.IO) {
                        diagnoseAll(port, 3500, 0, checks = core + telegram)
                    }
                    samples.add(next.take(core.size))
                    tgSamples.add(next.drop(core.size))
                }
                val passed = samples.filter { passes(it) }
                val coverage = passed.sumOf { row -> row.count { it.ok } }
                val extras = results.drop(core.size).zip(targets.drop(core.size)).sumOf { (r,t) -> if (r.ok) t.weight else 0 }
                val worst = passed.maxOfOrNull { row -> row.maxOf { it.elapsedMs } } ?: Long.MAX_VALUE
                val tg = tgSamples.count { row -> row.first().ok }
                val links = tgSamples.count { row -> row.last().ok }
                val failures = samples.flatten().filterNot { it.ok }.map { it.label }.distinct()
                val redirected = samples.any { it.last().url.contains("/embed/") }
                val suffix = (if (redirected) " · HTML плеера" else "") + if (failures.isEmpty()) "" else " · сбои: " + failures.joinToString()
                breakdown.add("${preset.name} · HTTPS ${passed.size}/${samples.size} · TG Web $tg/${tgSamples.size} · t.me $links/${tgSamples.size}$suffix")
                Log.i("SmartDiag", preset.id + " " + samples.first().joinToString { it.label + "=" + it.statusCode + "/" + it.ok })
                val quality = (if (redirected) 0 else 4096) + coverage * 256 + tg * 48 + links * 12 + extras
                if (passed.size >= 2) qualified.add(Candidate(preset.id, passed.size, quality, worst))
                // Rank reliability before extra services, then worst successful request time.
                if (passed.size >= 2 && (passed.size > bestPasses ||
                        (passed.size == bestPasses && (quality > bestExtras ||
                            (quality == bestExtras && worst < bestLatency))))) {
                    bestPasses = passed.size
                    bestExtras = quality
                    bestScore = passed.first().zip(core).sumOf { (r,t) -> if (r.ok) t.weight else 0 } + extras
                    bestOkCount = passed.first().count { it.ok } + results.drop(core.size).count { it.ok }
                    bestLatency = worst
                    bestPreset = preset
                }
                if (cm.activeNetwork != network) break
            } finally {
                withContext(NonCancellable + Dispatchers.IO) {
                    runCatching { proxy.stopProxy() }
                    withTimeoutOrNull(3000) { worker.join() }
                }
                delay(150)
            }
        }

        val changed = cm.activeNetwork != network || network == null
        val verdict = when {
            changed -> "Сеть изменилась или недоступна. Повторите подбор. Профиль не изменён."
            isCancelled() -> "Автоподбор остановлен пользователем."
            bestPreset != null && bestPasses == 3 ->
                "HTTPS 3/3 · «${bestPreset.name}» ($bestOkCount из ${targets.size} адресов прошли проверку)."
            bestPreset != null && bestPasses == 2 ->
                "HTTPS 2/3, возможны перебои · «${bestPreset.name}» открывает только часть сервисов ($bestOkCount из ${targets.size})."
            else ->
                "Нет двух успешных проверок YouTube у одного профиля. Профиль сохранён без изменений. Проверьте сеть, DNS или «Что не так?»."
        }

        AutoPickResult(
            bestPreset = if (!changed && bestPasses >= 2 && !isCancelled()) bestPreset else null,
            bestScore = bestScore.coerceAtLeast(0),
            maxScore = maxScore,
            okCount = bestOkCount,
            totalServices = targets.size,
            verdict = verdict,
            details = breakdown,
            ranked = qualified.sortedWith(compareByDescending<Candidate> { it.passes }.thenByDescending { it.quality }.thenBy { it.latency }).map { it.id }
        )
    }
}
