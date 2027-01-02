// Smart Zapret Host, Android edition. GPL-3.0.
package io.github.dovecoteescapee.byedpi

import android.app.*
import android.content.Intent
import android.net.VpnService
import android.os.ParcelFileDescriptor
import android.os.SystemClock
import android.util.Log
import io.github.dovecoteescapee.byedpi.core.*
import kotlinx.coroutines.*
import java.io.File
import java.net.InetAddress
import java.net.ServerSocket

class SmartVpn : VpnService() {
    private external fun mediaValue(index: Int): Long
    private external fun resetMediaStats(early: Boolean)
    enum class State { OFF, STARTING, ON, STOPPING, ERROR }
    companion object {
        @Volatile private var readMedia: ((Int) -> Long)? = null
        @Volatile var activeEarly = false
            private set
        @Volatile var activeFast = false
        @Volatile var chatFeedback = ""
        @Volatile var sessionId = ""
            private set
        @Volatile var activeIp = IpPlan.choose(IpMode.AUTO,null)
            private set
        @Volatile var activeScope = VpnScope.ALL
            private set
        @Volatile private var activeOptions = ""
        fun matches(context: android.content.Context) = state == State.ON &&
            activeKey == StrategyStore.networkKey(context) && activeOptions == StrategyStore.settings(context)
        fun bytesIn(): Long = if (state == State.ON) TProxyService.TProxyGetStats()[3] else 0L
        private fun rustStats(read: (Int) -> Long) = RustStats(read(48),read(49),(50..53).map { read(it) })
        fun mediaSnapshot(): MediaSnapshot {
            val read = readMedia ?: return MediaSnapshot(0,0,0,0,0)
            val stats = TProxyService.TProxyGetStats()
            return MediaSnapshot(read(0),read(4),read(5),read(1),read(7),stats[4],
                read(8),read(9),read(10),read(12),read(13),read(15),stats[10],stats[11],
                MediaPhases((16..30).map { read(it) }, (13..21).map { stats[it] }, (22..30).map { stats[it] }, read(31), (32..37).map { read(it) }, stats.getOrElse(31) { 0L }, (38..45).map { read(it) }, (32..37).map { stats[it] }, (38..46).map { stats[it] }), rustStats(read))
        }
        fun mediaReport(detail: Boolean = false): String {
            val read = readMedia ?: return "VPN выключен"
            val stats = TProxyService.TProxyGetStats()
            val scope = activeScope.label
            val trend = SessionPolicy.trend(read(46),read(47))
            return "$trend\n$scope · VPN ↑ ${stats[1]/1024} КБ ↓ ${stats[3]/1024} КБ · локальных отказов UDP/443 ${stats[4]}\nGooglevideo TCP · соединений ${read(0)} · получено ${read(1) / 1024} КБ\nTLS · дочитано входящих записей по частям: ${read(2)}\n${rustStats(read).report()}" +
                "\nGooglevideo TCP · первых ответов ${read(4)} из ${read(0)} · ≥1 с: ${read(5)} · максимум ${read(6)} мс" +
                "\nЛимит ожидания очереди TCP · ${read(7)} раз (все сайты)" +
                "\nUDP/443 · первых ответов ${stats[6]} из ${stats[5]} · ≥1 с: ${stats[7]} · максимум среди ответивших ${stats[8]} мс · пока без ответа ${SessionPolicy.noReply(stats[5], stats[6])}" +
                "\nUDP/443 · новых направлений с общего порта: ${stats[9]}\n${activeIp.line}" + if (!detail) "" else (
                    "\nСоединения TCP/443 · попыток с результатом ${read(8)} · ошибок ${read(9)} · ≥1 с: ${read(10)} · максимум ${read(11)} мс" +
                    "\nTCP · первых ответов в очереди (все порты) ${read(15)}" +
                    "\nGooglevideo TCP до 64 КБ · ${read(12)} соединений · ≥1 с: ${read(13)} · максимум ${read(14)} мс" +
                    "\nUDP/443 до 64 КБ · ${stats[10]} сеансов · ≥1 с: ${stats[11]} · максимум ${stats[12]} мс" +
                    "\n" + MediaPhases((16..30).map { read(it) }, (13..21).map { stats[it] }, (22..30).map { stats[it] }, read(31), (32..37).map { read(it) }, stats.getOrElse(31) { 0L }, (38..45).map { read(it) }, (32..37).map { stats[it] }, (38..46).map { stats[it] }).since() +
                    "\n64 КБ считаются с открытия соединения, включая паузы. Это не время до первого кадра. Ноль сеансов означает отсутствие замера.")
        }
        @Volatile var state = State.OFF
            private set
        @Volatile var since = 0L
            private set
        @Volatile var activePort = 0
            private set
        @Volatile var activeKey = ""
            private set
        @Volatile var activePresetName = ""
            private set
        private data class Status(val session: Long, val start: Long, val at: Long, val time: String, val errors: String)
        @Volatile private var lastCheck: Status? = null
        @Volatile private var checking = false
        @Synchronized fun publishCheck(session: Long, start: Long, errors: String) {
            if (state != State.ON || since != session || (lastCheck?.start ?: 0L) > start) return
            val time = android.text.format.DateFormat.format("HH:mm:ss",System.currentTimeMillis()).toString()
            lastCheck = Status(session,start,SystemClock.elapsedRealtime(),time,errors)
            checking = false
        }
        val jointStatus: String get() {
            val result = lastCheck
            if (result == null || result.session != since) return if (checking) "Повторная проверка HTTPS…" else ""
            return result.time + " · " + SessionPolicy.checkLabel(result.errors,SystemClock.elapsedRealtime()-result.at)
        }
        @Volatile var lastError = ""
            private set
        const val STOP = "io.github.baseuslab.smartzapret.STOP"
        const val RESTART = "io.github.baseuslab.smartzapret.RESTART"
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var stop = CompletableDeferred<Unit>()
    private var live: Job? = null
    private var recheck: Job? = null
    @Volatile private var pendingRestart = false

    private fun notification(subtitle: String = "Локальный VPN · ByeDPI"): Notification {
        val channel = "smart_connection"
        val nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(channel, "Подключение", NotificationManager.IMPORTANCE_LOW))
        val flags = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        val open = PendingIntent.getActivity(this, 1, Intent(this, MainActivity::class.java), flags)
        val quit = PendingIntent.getService(this, 2, Intent(this, SmartVpn::class.java).setAction(STOP), flags)
        return Notification.Builder(this, channel).setSmallIcon(R.drawable.shield)
            .setContentTitle("Smart Zapret Host").setContentText(subtitle)
            .setContentIntent(open).setOngoing(true)
            .addAction(Notification.Action.Builder(null, "Отключить", quit).build()).build()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent == null || intent.action == STOP) {
            pendingRestart = false
            stop.complete(Unit)
            if (live == null) stopSelf()
        } else if (intent.action == RESTART) {
            if (live != null) {
                pendingRestart = true
                stop.complete(Unit)
            } else {
                beginSession()
            }
        } else if (live == null) {
            beginSession()
        }
        return START_NOT_STICKY
    }

    private fun beginSession() {
        val preset = StrategyStore.getSelectedPreset(this)
        activePresetName = preset.name
        lastError = ""
        startForeground(1, notification(if (StrategyStore.isolated(this)) StrategyStore.vpnScope(this).label else "Локальный VPN · ${preset.name}"))
        state = State.STARTING
        stop = CompletableDeferred()
        live = scope.launch { runSession() }
    }

    override fun onRevoke() {
        pendingRestart = false
        stop.complete(Unit)
    }

    override fun onDestroy() {
        pendingRestart = false
        stop.complete(Unit)
        if (live == null) scope.cancel()
        super.onDestroy()
    }

    private suspend fun runSession() {
        var tunnel: ParcelFileDescriptor? = null
        var proxy: ByeDpiProxy? = null
        var worker: Job? = null
        var started = false
        var failed = false
        val startKey = StrategyStore.networkKey(this)
        val optionsAtStart = StrategyStore.settings(this)
        val sessionScope = StrategyStore.vpnScope(this)
        val only = sessionScope.youtubeOnly
        val early = StrategyStore.earlyTcp(this)
        val quick = StrategyStore.fastUdp(this)
        val config = File(cacheDir, sessionScope.config(StrategyStore.mediaTcp(this),quick))
        val ready = CompletableDeferred<Unit>()
        try {
            val loopback = InetAddress.getByName("127.0.0.1")
            val store = getSharedPreferences("telegram", MODE_PRIVATE)
            val saved = store.getInt("port", 0)
            val port = try {
                ServerSocket(saved, 1, loopback).use { it.localPort }
            } catch (_: java.net.BindException) {
                ServerSocket(0, 1, loopback).use { it.localPort }
            }
            store.edit().putInt("port", port).apply()
            activeKey = startKey
            val preset = StrategyStore.getSelectedPreset(this)
            activePresetName = preset.name
            val cmd = StrategyStore.buildCommandLine(this, port, preset.args)
            Log.i("SmartVPN", "Starting ByeDPI preset=${preset.id} mode=${StrategyStore.getHostFilterMode(this)}")
            val options = ByeDpiProxyCmdPreferences(cmd)
            val engine = ByeDpiProxy()
            proxy = engine
            resetMediaStats(early)
            worker = scope.launch(Dispatchers.IO) {
                try {
                    engine.startProxy(options) { ready.complete(Unit) }
                } catch (e: Exception) {
                    Log.e("SmartVPN", "Local engine stopped", e)
                } finally {
                    ready.completeExceptionally(IllegalStateException("Local engine unavailable"))
                    if (!stop.isCompleted) stop.completeExceptionally(IllegalStateException("Engine stopped"))
                }
            }
            withTimeout(7000) { ready.await() }
            if (stop.isCompleted) return stop.await()
            activePort = port
            config.writeText("""
                tunnel:
                  mtu: 1400
                misc:
                  task-stack-size: 81920
                socks5:
                  address: 127.0.0.1
                  port: $port
                  udp: udp
            """.trimIndent() + "\n")
            val builder = Builder().setMtu(1400).setSession("Smart Zapret Host")
                .setConfigureIntent(PendingIntent.getActivity(this, 1, Intent(this, MainActivity::class.java),
                    PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
                .addAddress("10.10.10.10", 32).addRoute("0.0.0.0", 0)
            if (only) {
                try { builder.addAllowedApplication("com.google.android.youtube") }
                catch (_: android.content.pm.PackageManager.NameNotFoundException) {
                    error("Приложение YouTube не найдено. Выключите режим «Только YouTube».")
                }
            } else builder.addDisallowedApplication(packageName)
            // The service is excluded from the tunnel. Inspect the physical network before
            // establish(), never the fd00::1 address that we supply to Android ourselves.
            val mode = StrategyStore.ipMode(this,startKey)
            val initial = IpPlan.choose(mode, AndroidPath.read(this))
            val ip = if (initial.needsRecheck) {
                // Re-read the same physical network before establishing the tunnel.
                delay(350L)
                if (stop.isCompleted) return stop.await()
                IpPlan.choose(mode, AndroidPath.read(this))
            } else initial
            if (!ip.only4) {
                builder.addAddress("fd00::1", 128).addRoute("::", 0)
            }
            BypassGroups.apply(this,builder,only)
            val dns = StrategyStore.dns(this,startKey)
            if (dns.isNotEmpty()) dns.split(',').forEach { builder.addDnsServer(it) }
            check(activeKey == StrategyStore.networkKey(this) && sessionScope == StrategyStore.vpnScope(this) && optionsAtStart == StrategyStore.settings(this)) { "Сеть сменилась при запуске. Повторите подключение." }
            tunnel = builder.establish() ?: error("VPN permission revoked")
            TProxyService.TProxyStartService(config.absolutePath, tunnel.fd)
            started = true
            since = SystemClock.elapsedRealtime()
            chatFeedback = ""
            sessionId = java.util.UUID.randomUUID().toString().take(12)
            activeIp = ip
            activeOptions = optionsAtStart
            activeFast = quick
            activeEarly = early
            activeScope = sessionScope
            readMedia = { mediaValue(it) }
            lastCheck = null
            checking = false
            state = State.ON
            if (!only && StrategyStore.priority(this) == Focus.JOINT) {
                val session = since
                checking = true
                val checkStart = SystemClock.elapsedRealtime()
                recheck = scope.launch {
                    fun valid() = session == since && activePort == port && matches(this@SmartVpn) &&
                        StrategyStore.priority(this@SmartVpn) == Focus.JOINT
                    for (attempt in 1..2) {
                        delay(if (attempt == 1) 600L else 1200L)
                        if (!valid() || lastCheck != null) return@launch
                        val failures = try {
                            withContext(Dispatchers.IO) { DiagnosticsEngine.jointFailures(port) }
                        } catch (e: CancellationException) { throw e }
                        catch (_: Exception) { "проверка прервана" }
                        if (!valid() || lastCheck != null) return@launch
                        if (failures.isEmpty()) {
                            publishCheck(session,checkStart,failures)
                            return@launch
                        }
                        if (attempt == 2) {
                            publishCheck(session,checkStart,failures)
                            android.widget.Toast.makeText(this@SmartVpn,jointStatus,android.widget.Toast.LENGTH_LONG).show()
                        }
                    }
                }
            }
            Log.i("SmartVPN", "Local tunnel running on port $port · ${ip.line} · ${sessionScope.name}")
            stop.await()
        } catch (e: Exception) {
            Log.e("SmartVPN", "Connection failed", e)
            lastError = e.message ?: "Ошибка запуска ByeDPI"
            failed = true
        } catch (e: LinkageError) {
            Log.e("SmartVPN", "Native library unavailable", e)
            lastError = "Нативная библиотека недоступна"
            failed = true
        } finally {
            state = State.STOPPING
            recheck?.cancel()
            recheck = null
            lastCheck = null
            checking = false
            readMedia = null
            activePort = 0
            stop.complete(Unit)
            withContext(NonCancellable + Dispatchers.IO) {
                if (started) runCatching { TProxyService.TProxyStopService() }
                runCatching { tunnel?.close() }
                runCatching { proxy?.stopProxy() }
                withTimeoutOrNull(4000) { worker?.join() }
                runCatching { resetMediaStats(false) }
                config.delete()
            }
            val shouldRestart = pendingRestart && !failed
            pendingRestart = false
            live = null
            if (shouldRestart) {
                Log.i("SmartVPN", "Restarting session with updated strategy")
                beginSession()
            } else {
                state = if (failed) State.ERROR else State.OFF
                stopForeground(STOP_FOREGROUND_REMOVE)
                stopSelf()
                Log.i("SmartVPN", "Session ended: " + state)
            }
        }
    }
}
