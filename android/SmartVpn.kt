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
    enum class State { OFF, STARTING, ON, STOPPING, ERROR }
    companion object {
        @Volatile var state = State.OFF
            private set
        @Volatile var since = 0L
            private set
        const val STOP = "io.github.baseuslab.smartzapret.STOP"
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var stop = CompletableDeferred<Unit>()
    private var live: Job? = null

    private fun notification() : Notification {
        val channel = "smart_connection"
        val nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(channel, "Подключение", NotificationManager.IMPORTANCE_LOW))
        val flags = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        val open = PendingIntent.getActivity(this, 1, Intent(this, MainActivity::class.java), flags)
        val quit = PendingIntent.getService(this, 2, Intent(this, SmartVpn::class.java).setAction(STOP), flags)
        return Notification.Builder(this, channel).setSmallIcon(R.drawable.shield)
            .setContentTitle("Smart Zapret Host").setContentText("Локальный VPN · ByeDPI")
            .setContentIntent(open).setOngoing(true)
            .addAction(Notification.Action.Builder(null, "Отключить", quit).build()).build()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == STOP || intent == null) {
            stop.complete(Unit)
            if (live == null) stopSelf()
        } else if (live == null) {
            startForeground(1, notification())
            state = State.STARTING
            stop = CompletableDeferred()
            live = scope.launch { runSession() }
        }
        return START_NOT_STICKY
    }

    override fun onRevoke() { stop.complete(Unit) }

    override fun onDestroy() {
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
        val config = File(cacheDir, "local-tunnel.yml")
        val ready = CompletableDeferred<Unit>()
        try {
            val loopback = InetAddress.getByName("127.0.0.1")
            val port = ServerSocket(0, 1, loopback).use { it.localPort }
            val prefs = getSharedPreferences("engine", MODE_PRIVATE)
            prefs.edit().clear().putString("byedpi_proxy_ip", loopback.hostAddress)
                .putString("byedpi_proxy_port", port.toString()).apply()
            val options = ByeDpiProxyPreferences.fromSharedPreferences(prefs)
            val engine = ByeDpiProxy()
            proxy = engine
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
            config.writeText("""
                misc:
                  task-stack-size: 81920
                socks5:
                  mtu: 8500
                  address: 127.0.0.1
                  port: $port
                  udp: udp
            """.trimIndent() + "\n")
            val builder = Builder().setSession("Smart Zapret Host")
                .setConfigureIntent(PendingIntent.getActivity(this, 1, Intent(this, MainActivity::class.java),
                    PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
                .addAddress("10.10.10.10", 32).addRoute("0.0.0.0", 0)
                .addAddress("fd00::1", 128).addRoute("::", 0)
                .addDisallowedApplication(packageName)
            // Omitting addDnsServer keeps the default network's resolvers.
            tunnel = builder.establish() ?: error("VPN permission revoked")
            TProxyService.TProxyStartService(config.absolutePath, tunnel.fd)
            started = true
            since = SystemClock.elapsedRealtime()
            state = State.ON
            Log.i("SmartVPN", "Local tunnel running")
            stop.await()
        } catch (e: Exception) {
            Log.e("SmartVPN", "Connection failed", e)
            failed = true
        } catch (e: LinkageError) {
            Log.e("SmartVPN", "Native library unavailable", e)
            failed = true
        } finally {
            state = State.STOPPING
            stop.complete(Unit)
            withContext(NonCancellable + Dispatchers.IO) {
                if (started) runCatching { TProxyService.TProxyStopService() }
                runCatching { tunnel?.close() }
                runCatching { proxy?.stopProxy() }
                withTimeoutOrNull(4000) { worker?.join() }
                config.delete()
            }
            state = if (failed) State.ERROR else State.OFF
            live = null
            stopForeground(STOP_FOREGROUND_REMOVE)
            stopSelf()
            Log.i("SmartVPN", "Session ended: " + state)
        }
    }
}
