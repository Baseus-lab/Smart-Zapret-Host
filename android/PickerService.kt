// GPL-3.0
package io.github.dovecoteescapee.byedpi

import android.app.*
import android.content.Intent
import android.net.VpnService
import android.os.*
import java.util.concurrent.atomic.AtomicBoolean

class PickerService : Service() {
    companion object {
        val busy = AtomicBoolean()
        val cancel = AtomicBoolean()
        @Volatile var status = ""
        @Volatile var result: AutoPickResult? = null
        @Volatile var resumeVpn = false
        const val STOP = "stop_pick"
    }
    private var worker: Thread? = null

    override fun onBind(intent: Intent?) = null

    private fun notification(): Notification {
        val flags = PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        val open = PendingIntent.getActivity(this, 81, Intent(this, MainActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP), flags)
        val stop = PendingIntent.getService(this, 82, Intent(this, PickerService::class.java).setAction(STOP), flags)
        return Notification.Builder(this, "picker").setSmallIcon(R.drawable.shield)
            .setContentTitle("Автоподбор · VPN приостановлен").setContentText(status)
            .setOnlyAlertOnce(true).setOngoing(true).setContentIntent(open)
            .addAction(Notification.Action.Builder(null, "Остановить", stop).build()).build()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == STOP) {
            cancel.set(true)
            if (worker == null) stopSelf()
            return START_NOT_STICKY
        }
        if (worker != null) return START_NOT_STICKY
        val nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel("picker","Автоподбор",NotificationManager.IMPORTANCE_LOW))
        startForeground(82, notification())
        val key = StrategyStore.networkKey(this)
        val quick = intent?.getBooleanExtra("localQuick",false) == true
        val v2 = intent?.getBooleanExtra("autoTuneV2",false) == true
        val wasOn = SmartVpn.state == SmartVpn.State.ON
        if (wasOn) startService(Intent(this, SmartVpn::class.java).setAction(SmartVpn.STOP))
        worker = Thread {
            fun failure(message: String) = AutoPickResult(null, message, emptyList())
            val outcome = try {
                val deadline = SystemClock.elapsedRealtime() + 7000
                while (wasOn && SmartVpn.state != SmartVpn.State.OFF && SmartVpn.state != SmartVpn.State.ERROR &&
                    SystemClock.elapsedRealtime() < deadline) Thread.sleep(100)
                check(SmartVpn.state == SmartVpn.State.OFF || SmartVpn.state == SmartVpn.State.ERROR)
                val test = ProbeEpoch(this).use { epoch -> DiagnosticsEngine.runAutoPick(applicationContext, { p ->
                    status = "[${p.index}/${p.total}] ${p.presetName} · ${p.detail}"
                    if (p.detail.startsWith("Запуск")) runCatching { nm.notify(82, notification()) }
                }, { cancel.get() || epoch.stale() || StrategyStore.networkKey(this) != key }, quick, v2).also { if(epoch.stale())cancel.set(true) } }
                when {
                    StrategyStore.networkKey(this) != key -> failure("Сеть изменилась. Результаты отброшены.")
                    cancel.get() -> failure("Подбор остановлен. Предыдущий профиль сохранён.")
                    else -> StrategyStore.saveResult(this, key, test)
                }
            } catch (e: Exception) {
                failure("Не удалось завершить подбор · " + e.javaClass.simpleName)
            }
            Handler(Looper.getMainLooper()).post {
                resumeVpn = wasOn && SmartVpn.state == SmartVpn.State.OFF
                if (resumeVpn && VpnService.prepare(this) == null) {
                    runCatching { startForegroundService(Intent(this, SmartVpn::class.java)) }
                        .onSuccess { resumeVpn = false }
                }
                status = ""
                result = outcome
                busy.set(false)
                stopForeground(STOP_FOREGROUND_REMOVE)
                stopSelf()
            }
        }.also { it.start() }
        return START_NOT_STICKY
    }

    override fun onDestroy() {
        if (busy.get()) cancel.set(true)
        super.onDestroy()
    }
}
