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
    val details: List<String>
)

object DiagnosticsEngine {
    val targets: List<ServiceTarget> = listOf(
        ServiceTarget("YouTube", "https://www.youtube.com/generate_204", 4),
        ServiceTarget("YouTube API", "https://youtubei.googleapis.com/", 3),
        ServiceTarget("YouTube · обложки", "https://i.ytimg.com/vi/aqz-KE-bpKQ/default.jpg", 3),
        ServiceTarget("Discord", "https://discord.com", 10),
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
            conn.setRequestProperty("User-Agent", "SmartZapretHost-Android/2.9.7.2")
            conn.setRequestProperty("Connection", "close")
            val code = conn.responseCode
            val ms = (SystemClock.elapsedRealtime() - start).coerceAtLeast(1)
            val reachable = when (target.label) {
                "YouTube" -> code == 204
                "YouTube · обложки" -> code == 200 && conn.contentType.orEmpty().startsWith("image/")
                else -> code in 200..399 || code in listOf(400, 401, 403, 404, 405)
            }
            val note = when {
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
        return result
    }

    fun diagnoseAll(
        proxyPort: Int?,
        timeoutMs: Int = 5500,
        retries: Int = 1,
        onEach: ((ServiceResult) -> Unit)? = null
    ): List<ServiceResult> {
        val pool = Executors.newFixedThreadPool(targets.size)
        return try {
            val futures = targets.map { target ->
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
            val hint = if (vpnOn) "Нажмите «Подобрать стратегию» или выберите другой Alt." else "Включите VPN и повторите проверку."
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
        val presets = StrategyStore.builtInPresets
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
                        detail = "Проверка 8 адресов…"
                    )
                )

                val results = withContext(Dispatchers.IO) {
                    diagnoseAll(proxyPort = port, timeoutMs = 4000, retries = 0)
                }
                val score = results.zip(targets).sumOf { (r, t) -> if (r.ok) t.weight else 0 }
                val okCount = results.count { it.ok }
                val totalLatency = results.filter { it.ok }.sumOf { it.elapsedMs }
                breakdown.add("${preset.name}: $okCount/${targets.size} (баллы $score/$maxScore)")

                val hasYoutube = results.take(3).all { it.ok }
                if (hasYoutube && (score > bestScore || (score == bestScore && totalLatency < bestLatency))) {
                    bestScore = score
                    bestOkCount = okCount
                    bestLatency = totalLatency
                    bestPreset = preset
                }
                if (okCount == targets.size) break
            } finally {
                withContext(NonCancellable + Dispatchers.IO) {
                    runCatching { proxy.stopProxy() }
                    withTimeoutOrNull(3000) { worker.join() }
                }
                delay(150)
            }
        }

        val verdict = when {
            isCancelled() -> "Автоподбор остановлен пользователем."
            bestPreset != null && bestScore >= 20 ->
                "Найден рабочий профиль: «${bestPreset.name}» ($bestOkCount из ${targets.size} сервисов доступны)."
            bestPreset != null && bestScore >= 10 ->
                "Работает частично: «${bestPreset.name}» открывает только часть сервисов ($bestOkCount из ${targets.size})."
            else ->
                "Ни одна стратегия не прошла все проверки YouTube. Профиль сохранён без изменений. Проверьте сеть, DNS или «Что не так?»."
        }

        AutoPickResult(
            bestPreset = if (bestScore >= 10 && !isCancelled()) bestPreset else null,
            bestScore = bestScore.coerceAtLeast(0),
            maxScore = maxScore,
            okCount = bestOkCount,
            totalServices = targets.size,
            verdict = verdict,
            details = breakdown
        )
    }
}
