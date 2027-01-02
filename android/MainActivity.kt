// Smart Zapret Host, Android edition. GPL-3.0.
package io.github.dovecoteescapee.byedpi

import android.Manifest
import android.app.Activity
import android.app.AlertDialog
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.*
import android.graphics.drawable.GradientDrawable
import android.net.*
import android.os.*
import android.text.InputType
import android.view.*
import android.widget.*
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import io.github.dovecoteescapee.byedpi.SmartVpn.State
import java.util.concurrent.atomic.AtomicBoolean

class MainActivity : Activity() {
    private val themes = arrayOf("Графит", "Полночь", "Хвоя", "Слива", "Обсидиан", "Океан", "Аметист")
    private val colors = arrayOf(
        intArrayOf(0x101215, 0x1b1e23, 0x292d34),
        intArrayOf(0x0b101b, 0x161f31, 0x253550),
        intArrayOf(0x091715, 0x132723, 0x244038),
        intArrayOf(0x17121c, 0x291e30, 0x412f4b),
        intArrayOf(0x0B0E14,0x151A24,0x222B38),
        intArrayOf(0x071723,0x102838,0x16384C),
        intArrayOf(0x160F24,0x241933,0x362748)
    )
    private val accents = intArrayOf(0x8bdef0, 0x9dbeff, 0xc2adff, 0xffa9c9, 0xffb896, 0xf5d284, 0x86e2bc, 0xffffff)
    private val names = arrayOf("Лёд", "Небо", "Лаванда", "Роза", "Персик", "Мёд", "Мята", "Белый")
    private val prefs by lazy { getSharedPreferences("appearance", MODE_PRIVATE) }
    private var themeIndex = 0
    private var accentIndex = 0
    private var tab = 0 // 0 = Обзор, 1 = Диагностика, 2 = Оформление

    private val white = Color.rgb(241, 245, 251)
    private val dim = Color.rgb(173, 184, 201)
    private val okGreen = Color.rgb(134, 226, 188)
    private val errRed = Color.rgb(255, 138, 138)
    private fun opaque(c: Int) = c or Color.BLACK
    private fun color(i: Int) = opaque(colors[themeIndex][i])
    private var custom: Int? = null
    private fun hex(rgb: Int) = "#%06X".format(rgb and 0xffffff)
    private fun readable(rgb: Int): Int {
        var c = rgb
        while (Color.luminance(c) < 0.39f)
            c = Color.rgb((Color.red(c)+24).coerceAtMost(255), (Color.green(c)+24).coerceAtMost(255), (Color.blue(c)+24).coerceAtMost(255))
        return c
    }
    private val accent get() = custom?.let { readable(it) } ?: opaque(accents[accentIndex])

    private lateinit var frame: FrameLayout
    private var power: Power? = null
    private var status: TextView? = null
    private var action: TextView? = null
    private var duration: TextView? = null
    private var transport: TextView? = null
    private var restoreNetwork: TextView? = null
    private var dns: TextView? = null
    private var hostsInfo: TextView? = null
    private var activeAltTitle: TextView? = null
    private var activeAltSub: TextView? = null

    // Diagnostics UI refs (valid when tab == 1)
    private var diagModeLabel: TextView? = null
    private var diagSummaryLabel: TextView? = null
    private var mediaStats: TextView? = null
    private var autoPickBtn: TextView? = null
    private var autoPickProgress: TextView? = null
    private val serviceBadges = HashMap<String, TextView>()
    private val serviceDetails = HashMap<String, TextView>()

    // Diagnostics & AutoPick state
    private val latestResults = LinkedHashMap<String, ServiceResult>()
    private var lastReport = ""
    private var reportStamp: TestStamp? = null
    private var scopeView: TextView? = null
    private var trial: Trial? = null
    private data class Trial(val stamp: TestStamp, val started: Long, val bytes: Long, val media: MediaSnapshot)
    private fun stamp() = TestStamp(StrategyStore.networkKey(this), SmartVpn.state.name,
        SmartVpn.since, StrategyStore.settings(this), StrategyStore.priority(this).name)
    private fun clearReport() {
        latestResults.clear()
        reportStamp = null
        lastReport = ""
    }
    private fun ready() = SmartVpn.matches(this) && !diagRunning && !autoPickRunning
    private fun videoTrial() {
        if (!ready()) {
            Toast.makeText(this, "Подключите VPN в текущей сети и дождитесь завершения проверок", Toast.LENGTH_LONG).show()
            return
        }
        AlertDialog.Builder(this).setTitle("Проверить видео")
            .setMessage("Откройте новый ролик или несколько Shorts и вернитесь сюда. Замерим новые подключения и поступление данных после пауз. Время до первого кадра оцениваете вы. Смотрите от 15 с. Последний тест сохраняется на телефоне даже без оценки. Оценки до 2 с при получении от 64 КБ закрепят профиль. Редкие подвисания Shorts можно отметить без переключения.\n\n" +
                if (!SmartVpn.activeScope.youtubeOnly) "В этом режиме учитывается трафик всех приложений." else "В VPN сейчас только YouTube.")
            .setNegativeButton("Отмена", null)
            .setPositiveButton("Открыть YouTube") { _, _ ->
                if (ready()) {
                    trial = Trial(stamp(), SystemClock.elapsedRealtime(), SmartVpn.bytesIn(), SmartVpn.mediaSnapshot())
                    runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://www.youtube.com/"))
                        .setPackage("com.google.android.youtube")) }.onFailure {
                        trial = null
                        Toast.makeText(this, "Не удалось открыть приложение YouTube", Toast.LENGTH_SHORT).show()
                    }
                }
            }.show()
    }

    private fun nowLabel() = android.text.format.DateFormat.format("dd.MM HH:mm:ss", System.currentTimeMillis()).toString()
    private fun lastTest() = VpnNote(prefs.getString("vpnTrialId",null).orEmpty(),
        prefs.getString("vpnTrial",null).orEmpty(),prefs.getString("vpnChats",null).orEmpty(),prefs.getString("vpnServices",null).orEmpty())

    private fun rememberTest(note: VpnNote) {
        prefs.edit().putString("vpnTrialId",note.session).putString("vpnTrial",note.video)
            .putString("vpnChats",note.chats).putString("vpnServices",note.services).apply()
    }

    private fun copyNote(value: String) {
        getSystemService(ClipboardManager::class.java).setPrimaryClip(
            ClipData.newPlainText("Smart Zapret · тест видео", "Smart Zapret 3.1.0 · отчёт VPN\n$value"))
        Toast.makeText(this, "Замер скопирован", Toast.LENGTH_SHORT).show()
    }

    private fun copyVideoTrial() {
        val note = lastTest()
        if (SmartVpn.matches(this) && note.forSession(SmartVpn.sessionId).isNotBlank()) copyNote(note.display())
        else lastTestDialog()
    }

    private fun checkBoth() {
        val port = SmartVpn.activePort
        if (!ready() || port <= 0 || trial != null || SmartVpn.activeScope.youtubeOnly) {
            Toast.makeText(this,"Подключите VPN для всех приложений и завершите тест видео",Toast.LENGTH_LONG).show()
            return
        }
        val original = stamp()
        val id = SmartVpn.sessionId
        val at = nowLabel()
        val profile = SmartVpn.activePresetName
        diagRunning = true
        Toast.makeText(this,"Проверяю 4 узла YouTube и 2 адреса Telegram",Toast.LENGTH_SHORT).show()
        Thread {
            val value = runCatching {
                val rows = DiagnosticsEngine.diagnoseAll(port,4000,0,
                    checks=listOf(0,2,3,4,5,6).map { DiagnosticsEngine.targets[it] })
                DiagnosticsEngine.serviceSummary(rows)
            }.getOrNull()
            runOnUiThread {
                diagRunning = false
                if (isFinishing || isDestroyed) return@runOnUiThread
                if (value == null || original != stamp() || id != SmartVpn.sessionId ||
                    port != SmartVpn.activePort || !ready()) {
                    Toast.makeText(this,"Проверка прервана. Повторите в текущей сети.",Toast.LENGTH_LONG).show()
                    return@runOnUiThread
                }
                val report = "$at · $profile · сеанс $id\nHTTPS через ByeDPI · DNS системы\n$value"
                val previous = lastTest()
                val same = previous.session == id && previous.video.isNotBlank()
                val result = if (same) previous.copy(services=report)
                    else VpnNote(id,chats=SmartVpn.chatFeedback,services=report)
                if (same) rememberTest(result)
                if (!hasWindowFocus()) return@runOnUiThread
                AlertDialog.Builder(this).setTitle("YouTube и Telegram")
                    .setMessage(report + "\n\n" + SmartVpn.chatFeedback.ifBlank { "Чаты пока не оценены." } +
                        if (same) "\nДобавлено в «Последний тест VPN»." else "\nВ этом сеансе нет видеотеста. Прошлый замер сохранён отдельно.")
                    .setPositiveButton("Копировать") { _, _ -> copyNote(result.display()) }
                    .setNegativeButton("Закрыть",null).show()
            }
        }.start()
    }

    private fun lastTestDialog() {
        val note = lastTest()
        val dialog = AlertDialog.Builder(this).setTitle("Последний тест VPN")
            .setNegativeButton("Закрыть",null)
        if (note.video.isBlank()) {
            dialog.setMessage("Нет замеров. Подключитесь, нажмите «Проверить видео» и вернитесь из YouTube.").show()
            return
        }
        val value = "Сохранённый замер VPN · настройки на момент теста\n" + note.display()
        dialog.setMessage(value).setPositiveButton("Копировать") { _, _ -> copyNote(value) }
            .setNeutralButton("Удалить") { _, _ ->
                AlertDialog.Builder(this).setTitle("Удалить сохранённый замер?")
                    .setMessage("Оценки в сравнении профилей и настройки сохранятся.")
                    .setPositiveButton("Удалить") { _, _ ->
                        if (lastTest() == note) {
                            rememberTest(VpnNote(""))
                            clearReport()
                        }
                    }.setNegativeButton("Отмена",null).show()
            }.show()
    }

    private fun finishTrial() {
        val t = trial ?: return
        trial = null
        val elapsed = SystemClock.elapsedRealtime() - t.started
        val end = SmartVpn.bytesIn()
        if (!ready() || t.stamp != stamp() || !SessionPolicy.validSample(t.bytes, end, elapsed)) {
            Toast.makeText(this, "Замер сброшен. Проверьте подключение и повторите тест", Toast.LENGTH_SHORT).show()
            return
        }
        val finish = SmartVpn.mediaSnapshot()
        val id = SmartVpn.sessionId
        val forced = StrategyStore.forceTcp(this)
        val signals = finish.phases.signals(t.media.phases,elapsed,forced)
        val currentPath = AndroidPath.read(this)
        val atStart = SmartVpn.activeIp
        val summary = buildString {
            appendLine("Сеанс VPN $id · ${nowLabel()} · ${SessionPolicy.group(t.stamp.network)}")
            appendLine("${SmartVpn.activePresetName} · ${SmartVpn.activeScope.label} · ${StrategyStore.priority(this@MainActivity).title}")
            appendLine("DNS VPN · ${DnsOptions.reportName(StrategyStore.dns(this@MainActivity,t.stamp.network))}")
            appendLine(atStart.report)
            if (currentPath != null && currentPath != atStart.routes) {
                appendLine(currentPath.summary().replace("Сеть до VPN","Сеть в конце теста"))
                if (atStart.only4 != IpPlan.choose(atStart.mode,currentPath).only4)
                    appendLine("Параметры сети изменились. Переподключите VPN, чтобы заново выбрать режим IP.")
            }
            appendLine("Быстрый UDP ${SmartVpn.activeFast} · ранний резерв ${SmartVpn.activeEarly} · видео через TCP $forced")
            appendLine("Тест ${elapsed/1000} с · получено ${(end-t.bytes)/1024} КБ · учтён весь трафик VPN")
            if (signals.severe) appendLine(signals.summary())
            if (signals.mayTryV4(atStart,currentPath))
                appendLine("Можно сравнить с «Только IPv4». Успех по IPv4 для конкретного приложения не гарантирован.")
            appendLine(finish.since(t.media))
            appendLine("UDP учитывает весь VPN. Паузы могут зависеть от приложения. Время первого кадра не измеряется.")
        }
        if (!ready() || t.stamp != stamp() || id != SmartVpn.sessionId) return
        clearReport()
        fun saveResult(label: String) {
            rememberTest(VpnNote(id).update(id,summary + "Оценка видео · $label",SmartVpn.chatFeedback))
        }
        saveResult("без оценки")
        val labels = TrialRow.labels
        AlertDialog.Builder(this).setTitle("Как прошло воспроизведение?")
            .setItems(labels) { _, i ->
                if (ready() && stamp() == t.stamp) {
                    clearReport()
                    saveResult(labels[i])
                    val preset = StrategyStore.getSelectedPreset(this)
                    val key = t.stamp.network
                    StrategyStore.recordTrial(this,key,preset.id,(elapsed/1000).toInt(),i,t.media,finish)
                    if (signals.keepProfile(end - t.bytes,i)) {
                        showNetworkProblem(t.stamp, signals)
                    } else if (preset.isCustom) {
                        Toast.makeText(this, "Оценка добавлена в диагностику", Toast.LENGTH_SHORT).show()
                    } else when (i) {
                        0, 1 -> {
                            val accepted = Playback.qualifies(i, end - t.bytes)
                            if (accepted) StrategyStore.confirm(this, key, i)
                            Toast.makeText(this, if (accepted) "Запуск ${Playback.label(i)} · профиль закреплён" else "Получено меньше 64 КБ. Профиль не подтверждён", Toast.LENGTH_LONG).show()
                        }
                        in 2..4, TrialRow.SLOW_SHORTS -> {
                            StrategyStore.markSlow(this)
                            val next = StrategyStore.videoBackup(this)
                            val prompt = AlertDialog.Builder(this).setTitle("Медленный запуск")
                                .setMessage(if (next == null) "Замер сохранён. Других проверенных вариантов нет. Текущий профиль останется включённым."
                                    else "Есть кандидат ${next.name}. При переключении VPN перезапустится.")
                                .setNeutralButton("Копировать замер") { _, _ -> copyVideoTrial() }
                                .setNegativeButton("Оставить", null)
                            if (next != null) prompt.setPositiveButton("Переключить") { _, _ ->
                                if (ready() && stamp() == t.stamp) selectAltPreset(next.id)
                            }
                            prompt.show()
                        }
                        TrialRow.SHORTS -> Toast.makeText(this, "Подвисания отмечены. Профиль оставлен без изменений", Toast.LENGTH_LONG).show()
                        else -> rejectCurrent()
                    }
                }
            }.setNegativeButton("Не оценивать") { _, _ ->
                if (signals.failed6 > 0L && ready() && stamp() == t.stamp)
                    showNetworkProblem(t.stamp, signals)
            }.show()
    }

    private fun showNetworkProblem(original: TestStamp, signals: TrialSignals) {
        val try4 = signals.mayTryV4(SmartVpn.activeIp,AndroidPath.read(this))
        val canTry = !try4 && SmartVpn.activeScope == VpnScope.ALL && signals.silentUdp > 0
        val message = buildString {
            appendLine(signals.summary())
            appendLine("\nПрофиль оставлен без изменений. Счётчики относятся ко всему трафику VPN.")
            if (try4) appendLine("\nПо IPv4 были ответы. Для сравнения можно выбрать «Только IPv4» и повторить тест. Изменение режима перезапустит VPN.")
            if (canTry) append("\nРезерв TCP перезапустит VPN для всех приложений. При повторном запросе QUIC без ответа спустя 1,2 с приложение сможет перейти на TCP.")
        }
        val dialog = AlertDialog.Builder(this).setTitle("Проблемы подключения")
            .setMessage(message).setNegativeButton("Оставить",null)
            .setNeutralButton("Копировать") { _, _ -> copyVideoTrial() }
        if (try4) dialog.setPositiveButton("Режим IP") { _, _ ->
            if (ready() && original == stamp()) chooseIpMode(0)
        }
        if (canTry) dialog.setPositiveButton("Резерв TCP") { _, _ ->
            if (original == stamp() && ready()) {
                StrategyStore.setScope(this,VpnScope.RESERVE)
                restartVpnIfRunning(VpnScope.RESERVE.label)
                page(false)
            }
        }
        dialog.show()
    }

    private fun chooseIpMode(y: Int) {
        val original = stamp()
        val key = original.network
        val old = StrategyStore.ipMode(this,key)
        val options = IpMode.values()
        AlertDialog.Builder(this).setTitle("Режим IP при подключении")
            .setSingleChoiceItems(options.map { it.label }.toTypedArray(),old.ordinal) { d,i ->
                d.dismiss()
                val choice = options[i]
                val plan = IpPlan.choose(choice,AndroidPath.read(this))
                if (choice == IpMode.V4 && !plan.only4) {
                    Toast.makeText(this,"Сети может требоваться IPv6. Настройки оставлены без изменений.",Toast.LENGTH_LONG).show()
                } else if (original == stamp() && !autoPickRunning && !diagRunning &&
                    SmartVpn.state !in listOf(State.STARTING,State.STOPPING) &&
                    (choice != old || (SmartVpn.state == State.ON && plan.only4 != SmartVpn.activeIp.only4)) &&
                    StrategyStore.setIpMode(this,key,choice)) {
                        restartVpnIfRunning(plan.line)
                        page(false,y)
                }
            }.setNegativeButton("Отмена",null).show()
    }

    private fun rejectCurrent() {
        val original = stamp()
        if (StrategyStore.pinned(this)) {
            AlertDialog.Builder(this).setTitle("Исключить закреплённый профиль?")
                .setMessage("Защита будет снята. Если есть проверенная замена, VPN перезапустится.")
                .setPositiveButton("Исключить") { _, _ ->
                    if (ready() && original == stamp()) rejectAndReplace()
                }.setNegativeButton("Оставить",null).show()
        } else rejectAndReplace()
    }

    private fun rejectAndReplace() {
        clearReport()
        val next = StrategyStore.rejectVideo(this)
        if (next != null) {
            selectAltPreset(next.id)
        } else noBackupDialog()
    }

    private fun chooseScope(scrollY: Int) {
        if (diagRunning || autoPickRunning || SmartVpn.state in listOf(State.STARTING, State.STOPPING)) {
            Toast.makeText(this, "Дождитесь завершения проверки или подключения", Toast.LENGTH_SHORT).show()
            return
        }
        val key = StrategyStore.networkKey(this)
        val old = StrategyStore.vpnScope(this)
        AlertDialog.Builder(this).setTitle("Режим VPN")
            .setSingleChoiceItems(VpnScope.values().map { it.label }.toTypedArray(), old.ordinal) { d, i ->
                d.dismiss()
                if (StrategyStore.networkKey(this) == key) {
                    val next = VpnScope.values()[i]
                    if (old != next || (SmartVpn.state == State.ON && !SmartVpn.matches(this))) {
                        StrategyStore.setScope(this, next)
                        restartVpnIfRunning(next.label)
                        page(false, scrollY)
                    }
                }
            }.setNegativeButton("Отмена", null).show()
    }
    @Volatile private var diagRunning = false
    private val autoPickRunning get() = PickerService.busy.get()
    private val autoPickCancel = PickerService.cancel
    private val autoPickStatusText get() = PickerService.status
    private var visibleNetwork = ""

    private val handler = Handler(Looper.getMainLooper())
    private val ticker = object : Runnable {
        override fun run() {
            val key = StrategyStore.networkKey(this@MainActivity)
            if ((key != visibleNetwork || (reportStamp != null && reportStamp != stamp())) && !autoPickRunning) {
                visibleNetwork = key
                StrategyStore.remember(this@MainActivity,key)
                clearReport()
                if (tab == 1) page(false)
            }
            if (!autoPickRunning && PickerService.result != null && !isFinishing && !isDestroyed) {
                val result = PickerService.result
                PickerService.result = null
                if (result != null) finishPicker(result)
            }
            if (autoPickRunning && tab == 1) autoPickProgress?.apply {
                text = autoPickStatusText
                visibility = View.VISIBLE
            }
            StrategyStore.renderFor(key) {
                if (tab == 0) updateOverview()
                else if (tab == 1) updateDiagStatus()
            }
            val interval = when {
                autoPickRunning || SmartVpn.state in listOf(State.STARTING,State.STOPPING) -> 750L
                tab == 2 || SmartVpn.state == State.OFF -> 2500L
                tab == 1 -> 1800L
                else -> 1000L
            }
            handler.postDelayed(this, interval)
        }
    }

    private fun dp(value: Int) = (value * resources.displayMetrics.density + .5f).toInt()
    private fun shape(fill: Int, radius: Int = 20, stroke: Int = 0) = GradientDrawable().apply {
        setColor(fill)
        cornerRadius = dp(radius).toFloat()
        if (stroke != 0) setStroke(dp(2), stroke)
    }
    private fun text(s: String, size: Int, ink: Int = white, bold: Boolean = false) =
        TextView(this).apply {
            text = s
            textSize = size.toFloat()
            setTextColor(ink)
            typeface = Typeface.create(if (bold) "sans-serif-medium" else "sans-serif", Typeface.NORMAL)
            gravity = Gravity.CENTER_VERTICAL
        }

    private fun line() = LinearLayout(this).apply { gravity = Gravity.CENTER_VERTICAL }
    private fun column() = line().apply { orientation = LinearLayout.VERTICAL }
    private fun LinearLayout.add(v: View, top: Int = 0, height: Int = -2, weight: Float = 0f, left: Int = 0) {
        val width = if (weight > 0) 0 else if (orientation == LinearLayout.VERTICAL) -1 else -2
        addView(v, LinearLayout.LayoutParams(width, if (height < 0) height else dp(height), weight).apply {
            topMargin = dp(top)
            leftMargin = dp(left)
        })
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        themeIndex = prefs.getInt("theme", 4).coerceIn(colors.indices)
        if (prefs.contains("customRgb")) custom = opaque(prefs.getInt("customRgb",0))
        accentIndex = prefs.getInt("accent", 0).coerceIn(0, 7)
        tab = savedInstanceState?.getInt("tab", 0)?.coerceIn(0, 2) ?: 0
        WindowCompat.setDecorFitsSystemWindows(window, false)
        frame = FrameLayout(this)
        ViewCompat.setOnApplyWindowInsetsListener(frame) { view, wi ->
            val inset = wi.getInsets(WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout())
            view.setPadding(inset.left, inset.top, inset.right, inset.bottom)
            wi
        }
        setContentView(frame)
        page()
    }

    override fun onSaveInstanceState(out: Bundle) {
        out.putInt("tab", tab)
        super.onSaveInstanceState(out)
    }

    override fun onResume() {
        super.onResume()
        foregroundUi=true
        handler.post(ticker)
        finishTrial()
    }

    private var foregroundUi=false
    private fun motion()=foregroundUi && android.animation.ValueAnimator.areAnimatorsEnabled() && !prefs.getBoolean("reduce",false)
    private fun stopMotion() {
        foregroundUi=false
        handler.removeCallbacksAndMessages(null)
        power?.halt()
        for(i in frame.childCount-1 downTo 0) frame.getChildAt(i)?.let {
            it.animate().cancel()
            it.alpha=1f; it.translationY=0f; it.scaleX=1f; it.scaleY=1f
        }
        while(frame.childCount>1)frame.removeViewAt(0)
    }
    override fun onDestroy(){ stopMotion();super.onDestroy() }
    override fun onPause() {
        stopMotion()
        super.onPause()
    }


    private fun page(animate: Boolean = false, offset: Int = 0) {
        val bg = color(0)
        frame.setBackgroundColor(bg)
        while (frame.childCount > 1) {
            val stale=frame.getChildAt(0)
            stale.animate().cancel()
            frame.removeView(stale)
        }
        val old = frame.getChildAt(0)

        power = null; status = null; action = null; duration = null
        transport = null; dns = null; hostsInfo = null
        activeAltTitle = null; activeAltSub = null
        diagModeLabel = null; diagSummaryLabel = null
        mediaStats = null
        scopeView = null
        autoPickBtn = null; autoPickProgress = null
        serviceBadges.clear(); serviceDetails.clear()

        val scroll = ScrollView(this).apply { isVerticalScrollBarEnabled = false; setBackgroundColor(bg) }
        val content = column().apply { setPadding(dp(20), dp(17), dp(20), dp(28)) }

        val header = line()
        header.addView(ImageView(this).apply { setImageResource(R.drawable.shield); setColorFilter(accent) }, dp(28), dp(28))
        header.add(text("Smart Zapret", 21, white, true), weight = 1f, left = 10)
        header.add(text("v3.1.0 · RC", 13, dim))
        content.add(header)

        val tabs = line().apply { background = shape(color(1), 15); setPadding(dp(4), dp(4), dp(4), dp(4)) }
        listOf("Обзор", "Диагностика", "Оформление").forEachIndexed { index, label ->
            val selected = index == tab
            tabs.add(text(label, 13, if (selected) accent else dim, true).apply {
                gravity = Gravity.CENTER
                if (selected) background = shape(color(2), 12)
                isSelected = selected
                setOnClickListener {
                    if (!selected) {
                        tab = index
                        page(true)
                    }
                }
            }, height = 44, weight = 1f)
        }
        content.add(tabs, 16)

        when (tab) {
            0 -> overview(content)
            1 -> diagnosticsPage(content, scroll)
            else -> appearance(content, scroll)
        }

        scroll.addView(content, FrameLayout.LayoutParams(-1, -2))
        val width = minOf(dp(560), resources.displayMetrics.widthPixels)
        frame.addView(scroll, FrameLayout.LayoutParams(width, -1, Gravity.CENTER_HORIZONTAL))
        if (offset > 0) scroll.post { scroll.scrollTo(0, offset) }
        if (old != null) {
            old.animate().cancel()
            if (animate && motion()) {
                scroll.alpha = 0f
                scroll.translationY = dp(7).toFloat()
                scroll.scaleX = .985f
                scroll.scaleY = .985f
                scroll.animate().alpha(1f).translationY(0f).scaleX(1f).scaleY(1f)
                    .setInterpolator(android.view.animation.DecelerateInterpolator(1.6f)).setDuration(180).withEndAction { frame.removeView(old) }.start()
            } else frame.removeView(old)
        }
    }

    private fun overview(root: LinearLayout) {
        val hero = column().apply {
            background = shape(color(1), 25)
            setPadding(dp(12), dp(20), dp(12), dp(18))
        }
        val st = text("", 22, white, true).apply { gravity = Gravity.CENTER }
        status = st
        hero.add(st)
        val dur = text("", 13, dim).apply { gravity = Gravity.CENTER }
        duration = dur
        hero.add(dur, 4)
        val pwr = Power(this).apply { setOnClickListener { toggle() } }
        power = pwr
        hero.add(pwr, 6, 144)
        val act = text("", 17, accent, true).apply {
            gravity = Gravity.CENTER
            setOnClickListener { toggle() }
        }
        action = act
        hero.add(act, 0, 44)
        root.add(hero, 16)

        // Active Strategy / Alt card (like Windows Overview profile selector + AutoTune)
        val preset = StrategyStore.getSelectedPreset(this)
        val stratCard = column().apply {
            background = shape(color(1), 20)
            setPadding(dp(16), dp(14), dp(16), dp(14))
        }
        stratCard.add(text("Активная стратегия", 12, dim, true))
        val altTitle = text(preset.name, 15, white, true).apply {
            setOnClickListener { showAltPickerDialog() }
        }
        activeAltTitle = altTitle
        stratCard.add(altTitle, 4)
        val altSub = text(preset.subtitle, 12, dim).apply {
            setOnClickListener { showAltPickerDialog() }
        }
        activeAltSub = altSub
        stratCard.add(altSub, 3)

        val stratBtns = line()
        stratBtns.add(text("Автоподбор", 13, color(0), true).apply {
            gravity = Gravity.CENTER
            background = shape(accent, 13)
            setOnClickListener {
                tab = 1
                page(true)
                this@MainActivity.handler.postDelayed({
                    if (!isDestroyed && !isFinishing && tab == 1) startAutoPickFlow()
                }, 240)
            }
        }, height = 42, weight = 1f)
        stratBtns.add(text("Выбрать Alt", 13, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 13)
            setOnClickListener { showAltPickerDialog() }
        }, height = 42, weight = 1f, left = 10)
        stratCard.add(stratBtns, 12)
        val reconnectAction = text("Переподключить для текущей сети",13,accent,true).apply {
            gravity=Gravity.CENTER
            background=shape(color(2),13)
            visibility=View.GONE
            setOnClickListener {
                if(!autoPickRunning && SmartVpn.state==State.ON && !SmartVpn.matches(this@MainActivity) &&
                    StrategyStore.networkKey(this@MainActivity)!="offline")
                    restartVpnIfRunning("Применяем профиль текущей сети")
            }
        }
        restoreNetwork=reconnectAction
        stratCard.add(reconnectAction,8,42)
        root.add(stratCard, 14)
        root.add(text("Подключить Telegram", 15, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 14)
            setOnClickListener { telegramDialog() }
        }, 10, 46)

        root.add(text("Состояние сети", 17, white, true), 20)
        val card = column().apply {
            background = shape(color(1))
            setPadding(dp(16), dp(6), dp(16), dp(6))
        }
        fun info(title: String): TextView {
            val row = line()
            row.minimumHeight = dp(43)
            row.add(text(title, 14, dim))
            val value = text("", 14).apply { gravity = Gravity.END or Gravity.CENTER_VERTICAL }
            row.add(value, weight = 1f, left = 12)
            card.add(row)
            return value
        }
        transport = info("Подключение")
        dns = info("DNS сети")
        info("Движок").text = "ByeDPI · локально"
        hostsInfo = info("Фильтр хостов")
        root.add(card, 10)

        root.add(text("Проверить 12 адресов", 14, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 15)
            setOnClickListener {
                tab = 1
                page(true)
                this@MainActivity.handler.postDelayed({
                    if (!isDestroyed && !isFinishing && tab == 1) runDiagnostics()
                }, 240)
            }
        }, 12, 48)
        root.add(text("Локальный VPN работает на устройстве без внешнего сервера и не скрывает IP.", 12, dim), 10)
        updateOverview()
    }

    private fun telegramDialog() {
        val port = SmartVpn.activePort
        if (SmartVpn.state != State.ON || port <= 0) {
            Toast.makeText(this, "Сначала включите VPN", Toast.LENGTH_SHORT).show()
            return
        }
        AlertDialog.Builder(this)
            .setTitle("Telegram · SOCKS5")
            .setMessage("Локальный прокси 127.0.0.1:$port работает, пока включён Smart Zapret. Подтвердите подключение в Telegram. Если выключите VPN, отключите прокси и в Telegram. При блокировке IP этот вариант может не помочь.")
            .setPositiveButton("Открыть Telegram") { _, _ ->
                if (SmartVpn.activePort == port && SmartVpn.state == State.ON) {
                    val uri = Uri.parse("tg://socks?server=127.0.0.1&port=$port")
                    runCatching { startActivity(Intent(Intent.ACTION_VIEW, uri)) }.onFailure {
                        Toast.makeText(this, "Telegram не найден. Введите адрес и порт вручную.", Toast.LENGTH_LONG).show()
                    }
                }
            }
            .setNeutralButton("Telegram Web") { _, _ ->
                runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://web.telegram.org/k/"))) }
            }
            .setNegativeButton("Закрыть", null).show()
    }

    private fun updateOverview() {
        val st = status ?: return
        val state = SmartVpn.state
        val on = state == State.ON
        st.text = when (state) {
            State.ON -> "Подключено"
            State.STARTING -> "Подключение…"
            State.STOPPING -> "Отключение…"
            State.ERROR -> "Ошибка подключения"
            else -> "Отключено"
        }
        val sec = (SystemClock.elapsedRealtime() - SmartVpn.since).coerceAtLeast(0) / 1000
        duration?.text = when (state) {
            State.ON -> "Локальный VPN   ·   %02d:%02d:%02d".format(sec / 3600, sec / 60 % 60, sec % 60)
            State.ERROR -> SmartVpn.lastError.ifBlank { "Проверьте разрешение VPN и повторите" }
            else -> "На устройстве   ·   Без root"
        }
        val actionLabel = if (on) "Отключить" else if (state == State.STARTING || state == State.STOPPING) "Подождите…" else "Подключить"
        action?.text = actionLabel
        power?.let {
            it.contentDescription = actionLabel
            if (it.active != on) {
                it.active = on
                it.invalidate()
            }
        }
        val preset = StrategyStore.getSelectedPreset(this)
        activeAltTitle?.text = if (state == State.ON) SmartVpn.activePresetName else preset.name
        val joint = jointMessage()
        restoreNetwork?.visibility = if(state==State.ON && !SmartVpn.matches(this)) View.VISIBLE else View.GONE
        activeAltSub?.text = if (state == State.ON && (!SmartVpn.matches(this)))
            "Сеть изменилась. Переподключитесь, чтобы применить выбранный профиль." else if (joint.isNotBlank()) joint else StrategyStore.grades(this)[preset.id]?.let { "Ваша оценка запуска · " + Playback.label(it) } ?: preset.subtitle
        hostsInfo?.text = StrategyStore.hostsSummary(this)

        val cm = getSystemService(ConnectivityManager::class.java)
        val net = cm.activeNetwork
        val cap = cm.getNetworkCapabilities(net)
        transport?.text = when {
            cap == null -> "Нет сети"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> "Wi-Fi"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "Мобильная сеть"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> "Ethernet"
            else -> "Другая сеть"
        }
        dns?.text = cm.getLinkProperties(net)?.dnsServers?.firstOrNull()?.hostAddress ?: "Системный"
    }

    // =========================================================================
    // DIAGNOSTICS, AUTO-PICK, ALTS & HOSTS TAB
    // =========================================================================
    private fun diagnosticsPage(root: LinearLayout, scroll: ScrollView) {
        // 1. Auto-pick & Diagnostics controls card
        val ctrl = column().apply {
            background = shape(color(1), 20)
            setPadding(dp(16), dp(16), dp(16), dp(16))
        }
        val headRow = line()
        headRow.add(text("Диагностика и автоподбор", 17, white, true), weight = 1f)
        val modeLbl = text("", 12, accent, true)
        diagModeLabel = modeLbl
        headRow.add(modeLbl, left = 8)
        ctrl.add(headRow)

        val summaryLbl = text("HTTPS проверяет связь. Видео и чаты оцениваются отдельно. При выключенном VPN профиль не проверяется.", 12, dim)
        diagSummaryLabel = summaryLbl
        ctrl.add(summaryLbl, 6)
        scopeView = text("", 13, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 14)
            setOnClickListener { chooseScope(scroll.scrollY) }
        }
        ctrl.add(scopeView!!, 8, 44)
        ctrl.add(text("Приоритет · " + StrategyStore.priority(this).title + "  ▾", 14, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 14)
            setOnClickListener {
                if (!autoPickRunning && !diagRunning) chooseFocus()
            }
        }, 8, 42)
        ctrl.add(Switch(this).apply {
            text = "Видео через TCP"
            isEnabled = StrategyStore.vpnScope(this@MainActivity) == VpnScope.ALL
            setTextColor(white)
            isChecked = StrategyStore.forceTcp(this@MainActivity)
            setOnCheckedChangeListener { button, enabled ->
                if (autoPickRunning || diagRunning) {
                    button.isChecked = StrategyStore.forceTcp(this@MainActivity)
                    Toast.makeText(this@MainActivity, "Дождитесь окончания проверки", Toast.LENGTH_SHORT).show()
                } else {
                    StrategyStore.setMediaTcp(this@MainActivity, enabled)
                    restartVpnIfRunning("Заново откройте YouTube")
                }
            }
        }, 12, 48)
        val scope = StrategyStore.vpnScope(this)
        val help = when {
            scope == VpnScope.EARLY -> "Тестовый режим для всех приложений. При повторном запросе QUIC без ответа спустя 600 мс VPN вернёт ошибку. Переход на TCP зависит от приложения."
            scope.delayed -> "QUIC разрешён. При повторной попытке без ответа спустя 1,2 с VPN вернёт ошибку. Переход на TCP зависит от приложения."
            scope == VpnScope.TCP -> "Только YouTube в VPN. UDP/443 сразу отклоняется."
            else -> "«Видео через TCP» сразу отклоняет запуск QUIC. Для ожидания ответа выберите «Все приложения · резерв TCP» в меню режима VPN."
        }
        ctrl.add(text(help, 12, dim), 4)

        val pickBtn = text(if (autoPickRunning) "Остановить автоподбор" else "Подобрать стратегию (Авто)", 14, color(0), true).apply {
            gravity = Gravity.CENTER
            background = shape(accent, 14)
            setOnClickListener {
                if (autoPickRunning) {
                    autoPickCancel.set(true)
                    text = "Остановка…"
                } else {
                    startAutoPickFlow()
                }
            }
        }
        autoPickBtn = pickBtn
        ctrl.add(pickBtn, 12, 46)

        val progLbl = text(autoPickStatusText, 12, accent).apply {
            visibility = if (autoPickStatusText.isNotEmpty()) View.VISIBLE else View.GONE
        }
        autoPickProgress = progLbl
        ctrl.add(progLbl, 8)
        ctrl.add(text("Проверить видео", 14, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 14)
            setOnClickListener { videoTrial() }
        }, 10, 46)
        ctrl.add(text("DNS и IP · " + DnsOptions.label(StrategyStore.dns(this)), 14, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2),14)
            setOnClickListener { if (!diagRunning && !autoPickRunning) dnsDialog(scroll.scrollY) }
        },8,44)
        ctrl.add(text("Следующий профиль", 14, white, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 14)
            setOnClickListener {
                if (autoPickRunning || diagRunning || SmartVpn.state != State.ON) {
                    Toast.makeText(this@MainActivity, "Дождитесь подключения и завершения проверок", Toast.LENGTH_SHORT).show()
                } else {
                    val next = StrategyStore.nextProfile(this@MainActivity)
                    if (next == null) {
                        Toast.makeText(this@MainActivity, "Нет запасных профилей. Запустите автоподбор.", Toast.LENGTH_LONG).show()
                    } else {
                        selectAltPreset(next.id, scroll.scrollY)
                    }
                }
            }
        }, 8, 46)
        ctrl.add(text("Если сервис не открылся, попробуйте следующий профиль. Если всё работает, сохраните настройки для возврата.", 12, dim), 6)
        fun option(label: String, action: () -> Unit) {
            ctrl.add(text(label, 14, accent, true).apply {
                gravity = Gravity.CENTER
                background = shape(color(2), 14)
                setOnClickListener { if (!autoPickRunning && !diagRunning) action() }
            }, 8, 42)
        }
        option("Исключения VPN") {
            val names=BypassGroups.groups.keys.toTypedArray()
            val next=BypassGroups.selected(this).toMutableSet()
            val labels=names.map { it+"\n"+BypassGroups.groups[it].orEmpty().joinToString() }.toTypedArray()
            AlertDialog.Builder(this).setTitle("Мимо VPN · только перечисленные приложения")
                .setMultiChoiceItems(labels,BooleanArray(names.size){names[it] in next}){_,i,on->
                    if(on)next.add(names[i]) else next.remove(names[i])
                }.setPositiveButton("Применить"){_,_->
                    if(android.os.Build.VERSION.SDK_INT<33 && next.remove(names.last()))
                        Toast.makeText(this,"Локальная сеть требует Android 13+",Toast.LENGTH_LONG).show()
                    prefs.edit().putStringSet("outside",next).apply()
                    restartVpnIfRunning("Изменены исключения")
                }.setNegativeButton("Отмена",null).show()
        }
        option("Видео не запускается") {
            if (ready()) rejectCurrent()
            else Toast.makeText(this, "Подключитесь в текущей сети", Toast.LENGTH_SHORT).show()
        }
        ctrl.add(text("Исключает текущий профиль. Сначала ищет подтверждённый, затем проверенный по HTTPS. Если замены нет, предложит подбор.", 12, dim), 8)
        mediaStats = text(SmartVpn.mediaReport(), 13, accent, true)
        ctrl.add(mediaStats!!, 8)
        ctrl.add(text("Считаются зашифрованные ответы TCP при видимом имени Googlevideo. Ноль возможен при QUIC или скрытом имени. Это не счётчик воспроизведения.", 12, dim), 6)
        ctrl.add(text("Режим меняется вверху. В режимах «Только YouTube» остальные приложения идут напрямую. Выбор привязан к текущему подключению.", 12, dim), 6)
        option("Сравнить профили") { compareProfiles() }
        option("Последний тест VPN") { lastTestDialog() }
        option("YouTube и Telegram · проверка") { checkBoth() }
        option("Рабочие настройки") { workingOptions(scroll.scrollY) }
        ctrl.add(text("У каждого подключения своя история. После смены сети или SIM проверьте профиль. Для повторного подключения сохраните набор вручную.",12,dim),6)
        option("Сбросить исключения видео") {
            StrategyStore.clearFailures(this)
            Toast.makeText(this, "Все профили доступны", Toast.LENGTH_SHORT).show()
        }
        option("Запомнить рабочий профиль") {
            val current = StrategyStore.getSelectedPreset(this)
            val key = StrategyStore.networkKey(this)
            val valid = ready() &&
                !current.isCustom && current.name == SmartVpn.activePresetName
            val grade = StrategyStore.grades(this)[current.id]
            if (!valid) Toast.makeText(this, "Подключите встроенный профиль в текущей сети", Toast.LENGTH_SHORT).show()
            else if (grade == null) videoTrial()
            else {
                StrategyStore.confirm(this, key, grade)
                Toast.makeText(this, "Сохранён профиль " + current.name, Toast.LENGTH_SHORT).show()
            }
        }
        option("Вернуть рабочий профиль") {
            if (StrategyStore.restore(this)) {
                restartVpnIfRunning("Восстановлены профиль и режим VPN")
                page(false, scroll.scrollY)
            } else Toast.makeText(this, "Для этого подключения нет подтверждённого профиля", Toast.LENGTH_SHORT).show()
        }
        option("Оценить Telegram") {
            val current = StrategyStore.getSelectedPreset(this)
            val snapshot = stamp()
            if (!ready() || current.isCustom || StrategyStore.isolated(this)) {
                Toast.makeText(this, "Нужен встроенный профиль и режим «Все приложения»", Toast.LENGTH_LONG).show()
            } else {
                val failed = current.id in StrategyStore.telegramFailures(this)
                AlertDialog.Builder(this).setTitle("Telegram · " + current.name)
                    .setMessage((if (failed) "Вы отметили сбой. " else "") +
                        "Проверьте чаты без отдельного прокси. Отметка о сбое исключит профиль из подбора для Telegram Web и «YouTube + Telegram» на этом подключении. VPN останется включённым.")
                    .setPositiveButton("Работает") { _, _ -> telegramMark(snapshot,current.id,false) }
                    .setNegativeButton("Не работает") { _, _ -> telegramMark(snapshot,current.id,true) }
                    .setNeutralButton("Отмена",null).show()
            }
        }
        option("Вернуться к профилю до подбора") {
            val previous = StrategyStore.previousPick(this)
            val snapshot = stamp()
            if (previous == null) Toast.makeText(this, "В этой сети нет предыдущего встроенного профиля для возврата", Toast.LENGTH_LONG).show()
            else AlertDialog.Builder(this).setTitle("Вернуть ${previous.name}?")
                .setMessage("Изменится только профиль. Активный VPN перезапустится.")
                .setPositiveButton("Вернуть") { _, _ ->
                    if (snapshot == stamp() && StrategyStore.previousPick(this)?.id == previous.id)
                        selectAltPreset(previous.id,scroll.scrollY)
                }.setNegativeButton("Отмена",null).show()
        }
        option("Последний подбор") {
            AlertDialog.Builder(this).setTitle("Результаты · текущее подключение")
                .setMessage(StrategyStore.lastReport(this) ?: "В этой сети подбора ещё не было.")
                .setPositiveButton("ОК", null).show()
        }
        option("Режим IP · " + StrategyStore.ipMode(this).label) { chooseIpMode(scroll.scrollY) }
        ctrl.add(text("Авто проверяет адреса и маршруты при подключении. Если у сети есть IPv4, а адрес IPv6 ещё не появился, VPN повторно проверит маршрут IPv6. После смены сети переподключитесь.",12,dim),4)

        if (StrategyStore.getSelectedPresetId(this) == "alt10_tls") {
            ctrl.add(Switch(this).apply {
                text = "Быстрый UDP · ALT10"
                isChecked = StrategyStore.fastPref(this@MainActivity)
                setTextColor(white)
                setOnCheckedChangeListener { button, enabled ->
                    if (autoPickRunning || diagRunning) {
                        button.isChecked = StrategyStore.fastPref(this@MainActivity)
                    } else {
                        val wasActive = StrategyStore.fastUdp(this@MainActivity)
                        StrategyStore.setFastPref(this@MainActivity, enabled)
                        if (wasActive != StrategyStore.fastUdp(this@MainActivity))
                            restartVpnIfRunning("Изменён режим UDP")
                    }
                }
            }, 8, 46)
            ctrl.add(text("Для QUIC на порту 443 VPN пропускает локальный SOCKS. Работает и в режиме «Только YouTube · Авто». Нужны «Все сайты» и выключенное «Видео через TCP». Выключите, если запуск стал медленнее.", 12, dim), 4)
            ctrl.add(Switch(this).apply {
                text = "Ранний резерв TCP · ALT10"
                isChecked = StrategyStore.earlyPref(this@MainActivity)
                setTextColor(white)
                setOnCheckedChangeListener { button, enabled ->
                    if (autoPickRunning || diagRunning) {
                        button.isChecked = StrategyStore.earlyPref(this@MainActivity)
                    } else {
                        val before = StrategyStore.earlyTcp(this@MainActivity)
                        StrategyStore.setEarlyPref(this@MainActivity, enabled)
                        if (before != StrategyStore.earlyTcp(this@MainActivity))
                            restartVpnIfRunning("Изменён резерв TCP")
                    }
                }
            }, 8, 46)
            ctrl.add(text("В режиме «Все сайты» после ответа узла YouTube запоминаем его IP на 30 с. Если новое TCP-подключение к нему ждёт 450 мс, пробуем тот же адрес параллельно. Это может затронуть другие приложения на том же IP. Видео через TCP включать не нужно.", 12, dim), 4)
        }

        if (StrategyStore.getSelectedPresetId(this) == "alt1_auto") {
            ctrl.add(Switch(this).apply {
                text = "Быстрый UDP · ALT1"
                isChecked = StrategyStore.alt1Pref(this@MainActivity)
                setTextColor(white)
                setOnCheckedChangeListener { button, enabled ->
                    if (autoPickRunning || diagRunning) {
                        button.isChecked = StrategyStore.alt1Pref(this@MainActivity)
                    } else {
                        val before = StrategyStore.fastUdp(this@MainActivity)
                        StrategyStore.setAlt1Pref(this@MainActivity, enabled)
                        if (before != StrategyStore.fastUdp(this@MainActivity))
                            restartVpnIfRunning("Изменён режим UDP для ALT1")
                    }
                }
            }, 8, 46)
            ctrl.add(text("Эксперимент для этого подключения. В режиме «Все сайты» при выключенном «Видео через TCP» сеансы QUIC на порту 443 идут через VPN без локального SOCKS. Действует на все приложения в VPN. Выключите для возврата к режиму A19.", 12, dim), 4)
        }

        val rowBtns = line()
        rowBtns.add(text("Проверить 12 узлов", 13, white, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 13)
            setOnClickListener { runDiagnostics() }
        }, height = 42, weight = 1f)
        rowBtns.add(text("Что не так?", 13, white, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 13)
            setOnClickListener { runExplainProblems() }
        }, height = 42, weight = 1f, left = 8)
        ctrl.add(rowBtns, 10)
        option("История HTTPS и сравнение") { showChecks43() }

        option("Копировать краткий отчёт") {
            if (lastReport.isBlank() || reportStamp != stamp() || diagRunning || autoPickRunning)
                Toast.makeText(this,"Сначала проверьте 12 узлов",Toast.LENGTH_SHORT).show()
            else {
                val compact = LocalSelection.compact(lastReport)
                getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Smart Zapret", compact))
                Toast.makeText(this,"Скопирована одна сводка",Toast.LENGTH_SHORT).show()
            }
        }
        option("Копировать замер видео") { copyVideoTrial() }
        ctrl.add(text("Копировать отчёт диагностики", 13, dim, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(0), 12)
            setOnClickListener {
                if (lastReport.isBlank() || reportStamp != stamp() || diagRunning || autoPickRunning) {
                    Toast.makeText(this@MainActivity, "Сначала запустите проверку сервисов", Toast.LENGTH_SHORT).show()
                } else {
                    val cb = getSystemService(ClipboardManager::class.java)
                    cb.setPrimaryClip(ClipData.newPlainText("Smart Zapret Diagnostics", lastReport))
                    Toast.makeText(this@MainActivity, "Отчёт скопирован", Toast.LENGTH_SHORT).show()
                }
            }
        }, 8, 38)
        root.add(ctrl, 16)

        // 2. Service Matrix (6 services matching Windows v2.9.6)
        root.add(text("Доступность сервисов", 17, white, true), 20)
        val matrix = column().apply {
            background = shape(color(1), 18)
            setPadding(dp(14), dp(8), dp(14), dp(8))
        }
        DiagnosticsEngine.targets.forEachIndexed { idx, target ->
            val prev = latestResults[target.label]
            val item = column().apply {
                setPadding(0, dp(8), 0, dp(8))
            }
            val top = line()
            top.add(text(target.label, 14, white, true), weight = 1f)
            val badgeText = when {
                prev == null -> "Ожидание"
                prev.statusCode in listOf(404,405) -> "HTTP ${prev.statusCode} · только связь"
                prev.ok -> "HTTP ${prev.statusCode} · ${prev.elapsedMs} мс"
                else -> "Сбой веб-теста"
            }
            val badgeColor = when {
                prev == null -> dim
                prev.statusCode in listOf(404,405) -> dim
                prev.ok -> okGreen
                else -> errRed
            }
            val badge = text(badgeText, 12, badgeColor, true)
            serviceBadges[target.label] = badge
            top.add(badge, left = 8)
            item.add(top)

            val detail = text(prev?.summary ?: target.url, 12, dim)
            serviceDetails[target.label] = detail
            item.add(detail, 2)
            matrix.add(item)

            if (idx < DiagnosticsEngine.targets.lastIndex) {
                matrix.add(View(this).apply { setBackgroundColor(color(2)) }, height = 1)
            }
        }
        root.add(matrix, 10)

        // 3. Alts / ByeDPI strategies list
        root.add(text("Альты · стратегии ByeDPI", 17, white, true), 22)
        val selectedId = StrategyStore.getSelectedPresetId(this)
        for (preset in StrategyStore.allPresets(this)) {
            val selected = preset.id == selectedId
            val tile = column().apply {
                background = shape(color(1), 16, if (selected) accent else 0)
                setPadding(dp(14), dp(12), dp(14), dp(12))
                setOnClickListener {
                    selectAltPreset(preset.id, scroll.scrollY)
                }
            }
            val tRow = line()
            tRow.add(text(preset.name, 14, if (selected) accent else white, true), weight = 1f)
            if (selected) tRow.add(text("✓", 16, accent, true), left = 8)
            tile.add(tRow)
            tile.add(text(preset.subtitle, 12, dim), 3)
            if (preset.isCustom) {
                tile.add(text("Редактировать аргументы ByeDPI", 13, accent, true).apply {
                    setOnClickListener { showCustomArgsDialog(scroll.scrollY) }
                }, 8, 34)
            }
            root.add(tile, 8)
        }

        // 4. Hosts filter section
        root.add(text("Списки хостов (Hosts)", 17, white, true), 22)
        val hostsCard = column().apply {
            background = shape(color(1), 18)
            setPadding(dp(14), dp(14), dp(14), dp(14))
        }
        val currentMode = StrategyStore.getHostFilterMode(this)
        val modeBar = line().apply {
            background = shape(color(0), 13)
            setPadding(dp(3), dp(3), dp(3), dp(3))
        }
        HostFilterMode.values().forEach { mode ->
            val sel = mode == currentMode
            modeBar.add(text(mode.label, 12, if (sel) accent else dim, true).apply {
                gravity = Gravity.CENTER
                if (sel) background = shape(color(2), 10)
                setOnClickListener {
                    if (!sel) {
                        if (autoPickRunning || diagRunning) return@setOnClickListener
                        StrategyStore.setHostFilterMode(this@MainActivity, mode)
                        restartVpnIfRunning("Фильтр хостов: ${mode.label}")
                        page(false, scroll.scrollY)
                    }
                }
            }, height = 38, weight = 1f)
        }
        hostsCard.add(modeBar)

        val modeHint = when (currentMode) {
            HostFilterMode.ALL -> "Обход применяется ко всему трафику (рекомендуется по умолчанию)."
            HostFilterMode.WHITELIST -> "Обход только для встроенного списка Zapret + ваших доменов (${StrategyStore.getEffectiveHosts(this, currentMode).size})."
            HostFilterMode.BLACKLIST -> "Обход для всех сайтов, кроме списка исключений + ваших доменов (${StrategyStore.getEffectiveHosts(this, currentMode).size})."
        }
        hostsCard.add(text(modeHint, 12, dim), 10)
        hostsCard.add(text("Редактировать свои хосты", 13, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2), 13)
            setOnClickListener { showUserHostsDialog(scroll.scrollY) }
        }, 12, 42)
        root.add(hostsCard, 10)

        updateDiagStatus()
    }

    private fun compareProfiles() {
        val key = StrategyStore.networkKey(this)
        AlertDialog.Builder(this).setTitle("Сравнение профилей")
            .setMessage(StrategyStore.comparison(this,key))
            .setNegativeButton("Закрыть",null)
            .setNeutralButton("Очистить") { _, _ ->
                AlertDialog.Builder(this).setTitle("Очистить сравнения этого подключения?")
                    .setMessage("Удалятся замеры всех режимов в таблице. Закрепление и оценки для автоподбора сохранятся.")
                    .setPositiveButton("Очистить") { _, _ -> StrategyStore.clearHistory(this,key) }
                    .setNegativeButton("Отмена",null).show()
            }.show()
    }

    private fun workingOptions(y: Int) {
        val original = stamp()
        val key = original.network
        val current = StrategyStore.snapshot(this,key,"")
        val pinned = StrategyStore.pinned(this,key)
        fun stable(): Boolean {
            if (key != "offline" && original == stamp() && !autoPickRunning && !diagRunning &&
                SmartVpn.state !in listOf(State.STARTING,State.STOPPING)) return true
            Toast.makeText(this,"Подключение изменилось или ещё не готово",Toast.LENGTH_SHORT).show()
            return false
        }
        fun save(i: Int, old: StrategyStore.Saved?) {
            if (current == null || !stable()) return
            val field = EditText(this).apply {
                hint = "Например, Дом"
                setSingleLine()
                filters = arrayOf(android.text.InputFilter.LengthFilter(32))
                setText(old?.name.orEmpty())
            }
            AlertDialog.Builder(this).setTitle(if (old == null) "Сохранить набор" else "Заменить «${old.name}»?")
                .setMessage(current.summary + "\n\nБудут сохранены и переключатели быстрого UDP и резерва. Название видно только на устройстве.")
                .setView(field)
                .setPositiveButton("Сохранить") { _, _ ->
                    if (stable()) {
                        val name = field.text.toString().trim().ifBlank { "Набор ${i+1}" }
                        StrategyStore.writeSlot(this,i,current.copy(name=name))
                        Toast.makeText(this,"Сохранено · $name",Toast.LENGTH_SHORT).show()
                    }
                }.setNegativeButton("Отмена",null).show()
        }
        fun open(i: Int, saved: StrategyStore.Saved) {
            AlertDialog.Builder(this).setTitle(saved.name)
                .setMessage(saved.summary + "\n\nБудут применены и настройки быстрого UDP и резерва. Фильтр сайтов сохранится. Профиль будет закреплён для текущего подключения. Активный VPN перезапустится при изменениях.")
                .setPositiveButton("Применить") { _, _ ->
                    if (stable() && StrategyStore.loadSlot(this,key,saved)) {
                        clearReport()
                        if (current != saved.copy(name="") || SmartVpn.state == State.ON && !SmartVpn.matches(this))
                            restartVpnIfRunning("Набор применён")
                        else Toast.makeText(this,"Профиль закреплён",Toast.LENGTH_SHORT).show()
                        page(false,y)
                    }
                }.setNeutralButton("Удалить") { _, _ ->
                    AlertDialog.Builder(this).setTitle("Удалить «${saved.name}»?")
                        .setPositiveButton("Удалить") { _, _ ->
                            if (StrategyStore.slot(this,i) == saved) StrategyStore.writeSlot(this,i,null)
                        }.setNegativeButton("Отмена",null).show()
                }.setNegativeButton("Отмена",null).show()
        }
        val slots = (0..5).map { StrategyStore.slot(this,it) }
        val rows = slots.mapIndexed { i,v -> v?.let { "${it.name} · ${it.preset.name.substringBefore(' ')}" } ?: "Место ${i+1} · свободно" }
        val actions = listOf(if (pinned) "Снять защиту" else "Закрепить профиль", "Сохранить набор") + rows
        AlertDialog.Builder(this).setTitle(if (pinned) "Профиль закреплён" else "Рабочие настройки")
            .setItems(actions.toTypedArray()) { _, index ->
                when {
                    index >= 2 -> {
                        val i = index - 2
                        val item = slots[i]
                        if (item != null) open(i,item)
                        else if (current != null) save(i,null)
                        else Toast.makeText(this,"Выберите встроенный профиль в текущей сети",Toast.LENGTH_SHORT).show()
                    }
                    current == null -> Toast.makeText(this,"Нужен встроенный профиль и сеть",Toast.LENGTH_SHORT).show()
                    index == 0 -> if (stable()) {
                        StrategyStore.pin(this,key,!pinned)
                        Toast.makeText(this,if (pinned) "Защита снята" else "Автоподбор сохранит ${current.preset.name}",Toast.LENGTH_LONG).show()
                    }
                    else -> AlertDialog.Builder(this).setTitle("Куда сохранить?")
                        .setItems(rows.toTypedArray()) { _, i -> save(i,slots[i]) }
                        .setNegativeButton("Отмена",null).show()
                }
            }.setNegativeButton("Закрыть",null).show()
    }

    private fun telegramMark(snapshot: TestStamp, id: String, failed: Boolean) {
        if (!ready() || stamp() != snapshot) {
            Toast.makeText(this, "Подключение изменилось. Повторите оценку", Toast.LENGTH_SHORT).show()
            return
        }
        StrategyStore.telegramFeedback(this,snapshot.network,id,failed)
        val session = SmartVpn.sessionId
        val feedback = "Чаты Telegram · оценка пользователя · " + nowLabel() + if (failed) " · не работают" else " · работают"
        SmartVpn.chatFeedback = feedback
        val note = lastTest()
        if (note.session == session) rememberTest(note.update(session,telegram=feedback))
        clearReport()
        Toast.makeText(this, if (failed) "Сбой Telegram отмечен" else "Отмечено, что чаты работают", Toast.LENGTH_SHORT).show()
    }

    private fun dnsHistory() = prefs.getString("dnsRuns", "").orEmpty().lines().mapNotNull { DnsOptions.decode(it) }
    private fun showDnsRun(run: DnsOptions.Run, prior: DnsOptions.Run?, onChoose: ((String) -> Unit)? = null) {
        val best = DnsOptions.recommend(run.rows,run.dns)
        val verdict = when {
            DnsOptions.manual(run.dns) -> "Выбраны особые DNS. Смена только вручную."
            best == null -> "Надёжной пары нет. Настройки сохранены."
            best == run.dns -> "Рекомендуем оставить " + DnsOptions.display(best)
            else -> "Автоподбор DNS · " + DnsOptions.display(best)
        }
        val report = verdict + "\nДо 15 пар IPv4 из Cloudflare, Яндекса и Google. Оценка по замерам каждого сервера. Сначала учитываются ответы, затем задержка.\n\n" + run.render(prior)
        val box = AlertDialog.Builder(this).setTitle("Стабильность DNS").setMessage(report)
            .setNeutralButton("Копировать") { _, _ ->
                getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("DNS",report))
            }.setPositiveButton("ОК", null)
        if (best != null && best != run.dns && onChoose != null) {
            box.setNegativeButton("Применить") { _, _ ->
                AlertDialog.Builder(this).setTitle("Сменить DNS для VPN?")
                    .setMessage(DnsOptions.display(best) + "\nВыбранные серверы смогут получать запросы DNS. Активный VPN перезапустится.")
                    .setNegativeButton("Отмена",null).setPositiveButton("Применить") { _, _ -> onChoose(best) }.show()
            }
        }
        box.show()
    }
    private fun historyDialog(key: String) {
        val history = dnsHistory().filter { it.network == key }
        val dlg = AlertDialog.Builder(this).setTitle("История DNS · это подключение")
            .setNegativeButton("Закрыть",null)
        if (history.isEmpty()) dlg.setMessage("Для этого подключения замеров пока нет.")
        else dlg.setItems(history.map { it.date + " · " + DnsOptions.label(it.dns) }.toTypedArray()) { _, i ->
            showDnsRun(history[i],history.getOrNull(i+1))
        }.setNeutralButton("Очистить") { _, _ ->
            AlertDialog.Builder(this).setMessage("Удалить замеры DNS этого подключения?")
                .setNegativeButton("Отмена",null).setPositiveButton("Удалить") { _, _ ->
                    prefs.edit().putString("dnsRuns",dnsHistory().filterNot { it.network == key }.joinToString("\n") { it.encode() }).apply()
                }.show()
        }
        dlg.show()
    }

    private fun dnsDialog(y: Int) {
        val key = StrategyStore.networkKey(this)
        val current = StrategyStore.dns(this,key)
        val snapshot = stamp()
        fun stable() = !isFinishing && !isDestroyed && !diagRunning && !autoPickRunning &&
            snapshot == stamp() && key != "offline" && SmartVpn.state !in listOf(State.STARTING,State.STOPPING)
        fun applyDns(value: String) {
            if (!stable() || !StrategyStore.setDns(this,key,value)) {
                Toast.makeText(this,"Подключение изменилось. Откройте настройки снова",Toast.LENGTH_LONG).show()
                return
            }
            if (current != value) {
                restartVpnIfRunning("DNS · " + DnsOptions.label(value))
                page(false,y)
            }
        }
        val options = DnsOptions.presets.values.toList()
        val labels = options.map { DnsOptions.display(it) } + "Свой DNS · один или два IPv4"
        val box = column().apply { setPadding(dp(20),dp(8),dp(20),0) }
        box.add(TextView(this).apply {
            text = "Выбран " + DnsOptions.display(current) + "\nТолько для VPN на этом подключении. Выбранный сервер сможет получать DNS-запросы. Смена перезапустит активный VPN."
        })
        val dialog = AlertDialog.Builder(this).setTitle("DNS и IP")
            .setNegativeButton("Отмена",null).setNeutralButton("Сравнить DNS",null).create()
        box.add(Button(this).apply {
            isAllCaps = false
            text = "История DNS"
            setOnClickListener { historyDialog(key) }
        },4)
        fun confirmPair(value: String) {
            AlertDialog.Builder(this).setTitle("Выбрать пару DNS?")
                .setMessage(DnsOptions.display(value) + "\nОба сервера могут получать запросы. У разных служб ответы и фильтры могут отличаться. Quad9 Secure и AdGuard используют фильтрацию. Активный VPN перезапустится.")
                .setNegativeButton("Отмена",null).setPositiveButton("Применить") { _, _ ->
                    dialog.dismiss()
                    applyDns(value)
                }.show()
        }
        fun chooseServer(first: String?) {
            val ips = DnsOptions.servers.filter { it != first }
            AlertDialog.Builder(this).setTitle(if (first == null) "Первый DNS" else "Второй DNS к $first")
                .setItems(ips.map { DnsOptions.provider(it) + " · " + it }.toTypedArray()) { _, i ->
                    if (first == null) chooseServer(ips[i]) else confirmPair(first + "," + ips[i])
                }.setNegativeButton("Отмена",null).show()
        }
        box.add(Button(this).apply {
            text = "Составить пару DNS"
            isAllCaps = false
            setOnClickListener { chooseServer(null) }
        },4)
        for (i in listOf(labels.lastIndex) + options.indices.toList()) {
            val label = labels[i]
            box.add(Button(this).apply {
                text = label
                isAllCaps = false
                setOnClickListener {
                    if (i < options.size && DnsOptions.manual(options[i])) {
                        confirmPair(options[i])
                        return@setOnClickListener
                    }
                    dialog.dismiss()
                    if (i < options.size) applyDns(options[i])
                    else {
                        val input = EditText(this@MainActivity).apply {
                            hint = "1.1.1.1, 1.0.0.1"
                            setText(current)
                            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
                        }
                        val custom = AlertDialog.Builder(this@MainActivity).setTitle("Адреса DNS через запятую")
                            .setView(input).setPositiveButton("Применить",null).setNegativeButton("Отмена",null).show()
                        custom.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                            val value = input.text.toString().split(',').joinToString(",") { it.trim() }
                            if (value.isEmpty() || !DnsOptions.valid(value)) input.error = "Введите один или два разных IPv4"
                            else { custom.dismiss(); applyDns(value) }
                        }
                    }
                }
            },4)
        }
        val scroller = ScrollView(this)
        // Keep the choices reachable on compact displays.
        scroller.addView(box)
        var probe: Thread? = null
        dialog.setOnDismissListener { probe?.interrupt() }
        dialog.setView(scroller)
        dialog.show()
        dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener {
            if (!stable()) return@setOnClickListener
            AlertDialog.Builder(this).setTitle("Сравнение DNS")
                .setMessage("По 5 открытых запросов A для example.com напрямую по UDP/53 на IPv4 и IPv6 Яндекса, Cloudflare, Google, Quad9 и AdGuard, включая выбранные свои IPv4. На устройстве сохраняются 10 замеров. IPv6 только для сравнения. Смена DNS требует подтверждения. Начать?")
                .setNegativeButton("Отмена",null).setPositiveButton("Проверить") { _, _ ->
                    if (stable()) {
                        val net = getSystemService(ConnectivityManager::class.java).activeNetwork
                        if (net == null) {
                            Toast.makeText(this, "Сеть недоступна", Toast.LENGTH_SHORT).show()
                            return@setPositiveButton
                        }
                        val button = dialog.getButton(AlertDialog.BUTTON_NEUTRAL)
                        button.isEnabled = false
                        button.text = "Проверка…"
                        probe = Thread {
                            val result = runCatching { DnsOptions.compare(current) { socket -> net.bindSocket(socket) } }.getOrNull()
                            runOnUiThread {
                                if (dialog.isShowing && !isDestroyed && !isFinishing) {
                                    button.isEnabled = true
                                    button.text = "Сравнить DNS"
                                    if (!stable() || getSystemService(ConnectivityManager::class.java).activeNetwork != net) {
                                        Toast.makeText(this,"Подключение изменилось. Замер отброшен",Toast.LENGTH_LONG).show()
                                    } else if (result == null) {
                                        Toast.makeText(this,"Тест не завершён. Повторите замер",Toast.LENGTH_LONG).show()
                                    } else {
                                        val history = dnsHistory()
                                        val date = android.text.format.DateFormat.format("dd.MM HH:mm:ss",System.currentTimeMillis()).toString()
                                        val run = DnsOptions.Run(key,date,current,result)
                                        val saved = DnsOptions.record(run,history,StrategyStore.networkKey(this),stable()) ?: return@runOnUiThread
                                        prefs.edit().putString("dnsRuns",saved.joinToString("\n") { it.encode() }).apply()
                                        showDnsRun(run,history.firstOrNull { it.network == key }) { chosen ->
                                            dialog.dismiss()
                                            applyDns(chosen)
                                        }
                                    }
                                }
                            }
                        }.also { it.start() }
                    }
                }.show()
        }
    }

    private fun noBackupDialog() {
        val oldKey = StrategyStore.networkKey(this)
        AlertDialog.Builder(this).setTitle("Проверенных замен нет")
            .setMessage("Сейчас работает ${SmartVpn.activePresetName}. Чтобы сохранить связь, профиль оставлен до подбора замены. Автоподбор временно отключит VPN. Остальные приложения в это время пойдут напрямую.")
            .setPositiveButton("Найти замену") { _, _ ->
                if (oldKey == StrategyStore.networkKey(this) && ready()) {
                    if (StrategyStore.priority(this) != Focus.JOINT) StrategyStore.setPriority(this, Focus.VIDEO)
                    launchAutoPickWorker()
                }
            }
            .setNeutralButton("Отключить VPN") { _, _ ->
                if (SmartVpn.state == State.ON) startService(Intent(this, SmartVpn::class.java).setAction(SmartVpn.STOP))
            }
            .setNegativeButton("Закрыть", null).show()
    }

    private fun jointMessage(): String {
        if (!SmartVpn.matches(this) || StrategyStore.priority(this) != Focus.JOINT) return ""
        val note = SmartVpn.chatFeedback.ifBlank {
            if (StrategyStore.getSelectedPresetId(this) in StrategyStore.telegramFailures(this))
                "Ранее вы отметили сбой чатов Telegram" else ""
        }
        val video = VideoPolicy.label(StrategyStore.getSelectedPresetId(this),
            StrategyStore.slow(this),StrategyStore.videoFailures(this))
        return listOf(note,video,SmartVpn.jointStatus).filter { it.isNotBlank() }.joinToString("\n")
    }
    private val visibleRect = Rect()
    private fun updateDiagStatus() {
        val wanted = StrategyStore.vpnScope(this)
        scopeView?.text = when (SmartVpn.state) {
            State.ON -> if (SmartVpn.matches(this)) "Активно · ${SmartVpn.activeScope.label}  ▾"
                        else "Активно · ${SmartVpn.activeScope.label}\nВыбрано · ${wanted.label}  ▾"
            State.STARTING, State.STOPPING -> "Переключение… · ${wanted.label}"
            else -> "Режим VPN · ${wanted.label}  ▾"
        }
        mediaStats?.let { stats ->
            if (stats.getLocalVisibleRect(visibleRect)) {
                val feedback = if (StrategyStore.priority(this) == Focus.JOINT) jointMessage()
                    else if (SmartVpn.matches(this)) VideoPolicy.label(StrategyStore.getSelectedPresetId(this),
                        StrategyStore.slow(this),StrategyStore.videoFailures(this)) else ""
                val text = (if (feedback.isBlank()) "" else feedback + "\n") + SmartVpn.mediaReport()
                if (stats.text != text) stats.text = text
            }
        }
        val vpnOn = SmartVpn.state == State.ON && SmartVpn.activePort > 0
        diagModeLabel?.text = when (SmartVpn.state) {
            State.STARTING, State.STOPPING -> "Подождите…"
            State.ON -> if (SmartVpn.matches(this)) "Через ByeDPI" else "Сеть сменилась"
            else -> "Без VPN"
        }
        diagModeLabel?.setTextColor(if (vpnOn && SmartVpn.matches(this)) okGreen else dim)
    }

    private fun selectAltPreset(presetId: String, scrollY: Int = 0) {
        if (autoPickRunning || diagRunning) return
        if (StrategyStore.getSelectedPresetId(this) == presetId && SmartVpn.matches(this)) return
        StrategyStore.setSelectedPresetId(this, presetId)
        val preset = StrategyStore.getSelectedPreset(this)
        restartVpnIfRunning("Выбран профиль: ${preset.name}")
        if (tab == 1) page(false, scrollY) else updateOverview()
    }

    private fun restartVpnIfRunning(toastText: String) {
        clearReport()
        if (SmartVpn.state == State.ON || SmartVpn.state == State.STARTING) {
            try {
                startForegroundService(Intent(this, SmartVpn::class.java).setAction(SmartVpn.RESTART))
                Toast.makeText(this, "$toastText · перезапуск VPN", Toast.LENGTH_SHORT).show()
            } catch (_: RuntimeException) {
                Toast.makeText(this, toastText, Toast.LENGTH_SHORT).show()
            }
        } else {
            Toast.makeText(this, toastText, Toast.LENGTH_SHORT).show()
        }
    }

    private fun showAltPickerDialog() {
        if (autoPickRunning || diagRunning) return
        val presets = StrategyStore.allPresets(this)
        val labels = presets.map { it.name }.toTypedArray()
        val currentIdx = presets.indexOfFirst { it.id == StrategyStore.getSelectedPresetId(this) }.coerceAtLeast(0)
        AlertDialog.Builder(this)
            .setTitle("Выберите стратегию (Alt)")
            .setSingleChoiceItems(labels, currentIdx) { dialog, which ->
                dialog.dismiss()
                val chosen = presets[which]
                if (chosen.isCustom) {
                    StrategyStore.setSelectedPresetId(this, chosen.id)
                    showCustomArgsDialog(0)
                } else {
                    selectAltPreset(chosen.id)
                }
            }
            .setNegativeButton("Отмена", null)
            .show()
    }

    private fun showCustomArgsDialog(scrollY: Int) {
        if (autoPickRunning || diagRunning) return
        val input = EditText(this).apply {
            setText(StrategyStore.getCustomArgs(this@MainActivity))
            hint = "-Kt,h -d1 -r1+s -Mh,d"
            typeface = Typeface.MONOSPACE
            textSize = 13f
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
            minLines = 3
            setPadding(dp(16), dp(12), dp(16), dp(12))
        }
        AlertDialog.Builder(this)
            .setTitle("Свои аргументы ByeDPI")
            .setMessage("Укажите флаги ciadpi (без -i и -p, порт задаётся автоматически).")
            .setView(input)
            .setPositiveButton("Сохранить") { _, _ ->
                StrategyStore.setCustomArgs(this, input.text.toString())
                StrategyStore.setSelectedPresetId(this, StrategyStore.CUSTOM_ID)
                restartVpnIfRunning("Сохранён свой профиль ByeDPI")
                if (tab == 1) page(false, scrollY) else updateOverview()
            }
            .setNegativeButton("Отмена", null)
            .show()
    }

    private fun showUserHostsDialog(scrollY: Int) {
        if (autoPickRunning || diagRunning) return
        val input = EditText(this).apply {
            setText(StrategyStore.getUserHostsRaw(this@MainActivity))
            hint = "example.com\nmy-site.org"
            typeface = Typeface.MONOSPACE
            textSize = 13f
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
            minLines = 5
            setPadding(dp(16), dp(12), dp(16), dp(12))
        }
        AlertDialog.Builder(this)
            .setTitle("Пользовательские хосты")
            .setMessage("По одному домену на строку (без https://). Добавляются к выбранному режиму списка.")
            .setView(input)
            .setPositiveButton("Сохранить") { _, _ ->
                StrategyStore.setUserHostsRaw(this, input.text.toString())
                val count = StrategyStore.parseCleanHosts(input.text.toString()).size
                restartVpnIfRunning("Сохранено своих доменов: $count")
                if (tab == 1) page(false, scrollY) else updateOverview()
            }
            .setNegativeButton("Отмена", null)
            .show()
    }

    private fun checks43()=prefs.getString("checks43","").orEmpty().lines().mapNotNull { Check43.decode(it) }.take(20)

    private fun compare43(v:Check43) {
        val box=EditText(this).apply {
            hint="Вставьте один отчёт «Проверить 12 узлов»"
            minLines=3
            maxLines=6
            inputType=InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            isSaveEnabled=false
        }
        AlertDialog.Builder(this).setTitle("Сравнить с прошлой версией")
            .setMessage("Используйте ту же сеть и профиль. Сравниваются только два счётчика. Вставленный текст не сохраняется.")
            .setView(box).setNegativeButton("Отмена",null)
            .setPositiveButton("Сравнить"){ _,_ ->
                val old=Check43.previous(box.text.toString())
                val msg=if(old==null)"Не найден один полный итог. Нужны строки «Ответ HTTPS» и «Успешные проверки» из одного отчёта."
                else "Старый отчёт → 3.1.0 · "+v.title()+"\n\nОтветили: "+old.first+" → "+v.replies+
                    " из 12\nУспешно: "+old.second+" → "+v.ok+" из 12\n\nСеть и настройки старого отчёта не проверены."
                AlertDialog.Builder(this).setTitle("Сравнение HTTPS").setMessage(msg).setPositiveButton("ОК",null).show()
            }.show()
    }

    private fun showChecks43() {
        val rows=checks43()
        val dialog=AlertDialog.Builder(this).setTitle("История HTTPS · "+rows.size+"/20")
            .setNegativeButton("Закрыть",null)
        if(rows.isEmpty()) dialog.setMessage("Нажмите «Проверить 12 узлов». Завершённые проверки сохраняются на этом устройстве.")
        else {
            dialog.setItems(rows.map { it.title()+"\nУспешно "+it.ok+"/12 · ответили "+it.replies+"/12" }.toTypedArray()){ _,i ->
                val r=rows[i]
                val prev=rows.drop(i+1).firstOrNull { it.network==r.network && it.mode==r.mode && it.profile==r.profile }
                val note=if(prev==null)"Нет более ранней проверки этого подключения с теми же настройками." else r.diff(prev)
                AlertDialog.Builder(this).setTitle(r.title())
                    .setMessage(r.brief()+"\n\n"+note+"\n\nМедиана зависит от набора ответивших узлов. PSS измеряется в конце проверки. Видео и голос не проверялись.")
                    .setPositiveButton("ОК",null).setNeutralButton("Сравнить с отчётом"){ _,_-> compare43(r) }.show()
            }
            dialog.setNeutralButton("Очистить"){ _,_ ->
                AlertDialog.Builder(this).setMessage("Удалить все записи истории HTTPS на этом устройстве?")
                    .setNegativeButton("Отмена",null).setPositiveButton("Удалить"){ _,_->prefs.edit().remove("checks43").apply() }.show()
            }
        }
        dialog.show()
    }

    private fun runDiagnostics() {
        if (diagRunning || autoPickRunning) return
        if (SmartVpn.state in listOf(State.STARTING, State.STOPPING) ||
            (SmartVpn.state == State.ON && !SmartVpn.matches(this))) {
            Toast.makeText(this, "Подождите или переподключите VPN для текущей сети", Toast.LENGTH_LONG).show()
            return
        }
        clearReport()
        val captured = stamp()
        diagRunning = true
        val port = SmartVpn.activePort.takeIf { SmartVpn.state == State.ON && it > 0 }
        val checkedSince = SmartVpn.since
        val checkStart = SystemClock.elapsedRealtime()
        val checkedKey = captured.network
        val checkedProfile = if (port != null) SmartVpn.activePresetName else "не используется"
        val modeNote = if (port != null) "через ByeDPI" else "без Smart Zapret"
        val id = if (port != null) SmartVpn.sessionId else null
        val saved = if (id == null) null else lastTest().takeIf { id == it.session }
        val mediaBytes = if (port != null) SmartVpn.mediaSnapshot().bytes else 0L
        val before = if (port != null) SmartVpn.mediaReport(detail = true) else ""
        val routeNow = AndroidPath.read(this)
        val effective = if (port == null) null else SmartVpn.activeIp
        val routeChanged = effective != null && routeNow != null &&
            effective.only4 != IpPlan.choose(effective.mode,routeNow).only4
        val captureTime = nowLabel()
        if (captured != stamp() || (port == null && captured.state == State.ON.name)) {
            diagRunning = false
            return
        }
        diagSummaryLabel?.text = "Проверка 12 адресов ($modeNote)…"
        DiagnosticsEngine.targets.forEach { t ->
            serviceBadges[t.label]?.apply { text = "Проверка…"; setTextColor(accent) }
            serviceDetails[t.label]?.text = "Выполняется HTTPS-запрос…"
        }

        Thread {
            try {
            ProbeEpoch(applicationContext).use { epoch ->
            val results = DiagnosticsEngine.diagnoseAll(
                proxyPort = port,
                timeoutMs = 5500,
                thumbnailBatch = true,
                retries = 1
            ) { res ->
                runOnUiThread {
                    if (captured != stamp()) return@runOnUiThread
                    latestResults[res.label] = res
                    if (!isDestroyed && tab == 1) {
                        serviceBadges[res.label]?.apply {
                            val onlyHttp = res.statusCode in listOf(404,405)
                            text = if (onlyHttp) "HTTP ${res.statusCode} · только связь" else if (res.ok) "HTTP ${res.statusCode} · ${res.elapsedMs} мс" else "Сбой веб-теста"
                            setTextColor(if (onlyHttp) dim else if (res.ok) okGreen else errRed)
                        }
                        serviceDetails[res.label]?.text = res.summary
                    }
                }
            }
            if (port != null && captured == stamp() && StrategyStore.priority(this) == Focus.JOINT) {
                val errors = SessionPolicy.postCheck(ProfileSafety.videoWeb(results[0].ok,results[2].ok,results[3].ok,results[4].ok),
                    results[5].ok,results[6].ok)
                SmartVpn.publishCheck(checkedSince,checkStart,errors)
            }
            if(epoch.stale())throw java.io.InterruptedIOException()
            val details = DiagnosticsEngine.stageReport(port,effective?.only4 == true)
            val contextLine = webContext(mediaBytes, results[0].ok && results[2].ok && results[3].ok && results[4].ok)
            val groupStatus = SessionPolicy.coverage(ProfileSafety.videoWeb(results[0].ok, results[2].ok, results[3].ok, results[4].ok), results[5].ok,
                results[6].ok, results[7].statusCode in 200..399)
            val okCount = results.count { it.ok }
            val snap43 = Check43(captureTime, checkedKey, if(port==null)"direct" else captured.configuration.replace('|',':'),
                if(port==null)"Без VPN" else checkedProfile.substringBefore(" ·").replace('|',' '),
                results.count { it.statusCode in 100..599 },okCount,results.count { it.statusCode==404 || it.statusCode==405 },
                Check43.medianOf(results.filter { it.ok }.map { it.elapsedMs }),
                runCatching { android.os.Debug.getPss()/1024L }.getOrDefault(-1L))
            val outage = ProfileSafety.tlsOutage(port != null, results.count { it.statusCode in 100..599 },
                results.count { it.summary.contains("SSLHandshakeException") })
            val report = buildString {
                if (outage) appendLine("Массовый сбой TLS. Проверьте профиль и сеть.")
                appendLine("Smart Zapret Host Android · v3.1.0")
                appendLine("Подключение · ${SessionPolicy.group(checkedKey)} · начало проверки $captureTime")
                if (id == null) {
                    appendLine("VPN Smart Zapret выключен · проверка без профиля")
                    appendLine("Результат не оценивает работу VPN. Сохранённый замер доступен отдельно в «Последний тест VPN».")
                    appendLine("DNS · системный")
                } else {
                    appendLine("Сеанс VPN $id · $checkedProfile")
                    appendLine("Защита от автозамены · " + if (StrategyStore.pinned(this@MainActivity)) "включена" else "выключена")
                    appendLine("Приоритет · ${StrategyStore.priority(this@MainActivity).title}")
                    appendLine("Видео через TCP · ${StrategyStore.forceTcp(this@MainActivity)}")
                    appendLine(effective?.routes?.summary() ?: "Маршруты до VPN неизвестны")
                    if (routeChanged) appendLine("Маршруты изменились после запуска. Переподключите VPN для повторного выбора IP.")
                    appendLine("DNS VPN · " + DnsOptions.reportName(StrategyStore.dns(this@MainActivity,checkedKey)) +
                        " · проверка HTTPS использует системное разрешение имён")
                    appendLine("Последний подбор · " + (StrategyStore.pickInfo(this@MainActivity) ?: "нет данных"))
                    appendLine("Быстрый UDP · ${SmartVpn.activeFast} · ранний резерв TCP · ${SmartVpn.activeEarly}")
                    if (SmartVpn.activeScope == VpnScope.EARLY) appendLine("Резерв TCP · повторный QUIC Initial без ответа спустя 600 мс")
                    else if (SmartVpn.activeScope.delayed) appendLine("Резерв TCP · повторный QUIC Initial без ответа спустя 1,2 с")
                    if (SmartVpn.activeScope == VpnScope.ALL && StrategyStore.mediaTcp(this@MainActivity))
                        appendLine("QUIC · локальный отказ для Initial на UDP/443")
                    appendLine("Счётчики VPN до начала ручной проверки 12 узлов")
                    appendLine(before)
                    appendLine(SmartVpn.chatFeedback.ifBlank { "Чаты Telegram · нет оценки в этом сеансе" })
                    appendLine(shortTrial(saved?.video))
                    appendLine("Отклонены для видео · " + StrategyStore.videoFailures(this@MainActivity).joinToString().ifEmpty { "нет" })
                    appendLine("Исключения Telegram · " + StrategyStore.telegramFailures(this@MainActivity).joinToString().ifEmpty { "нет" })
                    appendLine("Медленный запуск · " + StrategyStore.slow(this@MainActivity).joinToString().ifEmpty { "нет отметок" })
                    appendLine("Хосты · ${StrategyStore.hostsSummary(this@MainActivity)}")
                }
                StrategyStore.summary(this@MainActivity,checkedKey)?.let {
                    appendLine("Последний подбор · отдельный замер для этой сети")
                    appendLine(it)
                }
                appendLine("HTTPS · $modeNote")
                appendLine(groupStatus)
                appendLine(contextLine)
                appendLine(DiagnosticsEngine.serviceSummary(results))
                val pageResult = results[4]
                val html = when {
                    !pageResult.ok -> "сбой"
                    pageResult.url.contains("/embed/") -> "только HTML плеера"
                    else -> "главная HTML"
                }
                appendLine("YouTube · $html · лента приложения не проверялась · обложка: " + if (results[2].ok) "получена" else "сбой")
                appendLine("Системный DNS · до двух IPv4 и двух IPv6 на узел · замер TCP + TLS без смены адресов")
                appendLine(details)
                appendLine("Ответ HTTPS: ${results.count { it.statusCode in 100..599 }} из ${results.size}")
                appendLine("Успешные проверки: $okCount из ${results.size} · отдельно HTTP 404/405: ${results.count { it.statusCode == 404 || it.statusCode == 405 }}")
                appendLine("HTTP 404/405 подтверждает только связь. HTTPS-тест не проверяет загрузку видео и чаты в приложениях.")
                listOf(1,7,8,9,10,11).forEach { i -> results.getOrNull(i)?.let { appendLine("${it.label}: ${it.summary}") } }
            }
            runOnUiThread {
                diagRunning = false
                if (captured != stamp() || (port != null &&
                    (SmartVpn.state != State.ON || checkedSince != SmartVpn.since))) {
                    latestResults.clear()
                    lastReport = ""
                    if (!isDestroyed && tab == 1) page(false)
                    return@runOnUiThread
                }
                reportStamp = captured
                val rows43=checks43()
                val prev43=rows43.firstOrNull { it.network==snap43.network && it.mode==snap43.mode && it.profile==snap43.profile }
                if(checkedKey!="offline" && results.size==12) {
                    prefs.edit().putString("checks43",(listOf(snap43)+rows43).take(20).joinToString("\n"){it.encode()}).apply()
                }
                val brief43=snap43.brief()+(if(prev43==null)"" else "\n"+snap43.diff(prev43))
                lastReport = report+"\nИтог 3.1.0 · "+brief43+"\n"
                if (outage && !isDestroyed && !isFinishing && hasWindowFocus()) {
                    AlertDialog.Builder(this).setTitle("Нет ответов HTTPS")
                        .setMessage("Несколько соединений прервались при установлении TLS. Можно отключить VPN или запустить новый подбор. Во время подбора сеть работает без VPN.")
                        .setPositiveButton("Новый подбор") { _, _ -> startAutoPickFlow() }
                        .setNeutralButton("Отключить VPN") { _, _ ->
                            if (SmartVpn.state == State.ON && checkedSince == SmartVpn.since)
                                startService(Intent(this, SmartVpn::class.java).setAction(SmartVpn.STOP))
                        }.setNegativeButton("Закрыть", null).show()
                }
                if (!isDestroyed && tab == 1) {
                    diagSummaryLabel?.text = "$modeNote\n$brief43\n$groupStatus\n$contextLine"
                }
            }
            }
            } catch (_: Exception) {
                runOnUiThread {
                    diagRunning = false
                    clearReport()
                    if (!isDestroyed && tab == 1) {
                        page(false)
                        diagSummaryLabel?.text = "Проверка прервана. Запустите её ещё раз."
                    }
                }
            }
        }.start()
    }

    private fun runExplainProblems() {
        if (diagRunning || autoPickRunning) {
            Toast.makeText(this, "Дождитесь завершения текущей проверки", Toast.LENGTH_SHORT).show()
            return
        }
        diagRunning = true
        Toast.makeText(this, "Проверяю сеть, DNS и сервисы…", Toast.LENGTH_SHORT).show()
        val original = stamp()
        Thread {
            val report = runCatching { DiagnosticsEngine.explainProblems(applicationContext) }
                .getOrDefault("Проверка прервана. Запустите её ещё раз.")
            runOnUiThread {
                diagRunning = false
                if (!isDestroyed && original == stamp()) {
                    AlertDialog.Builder(this)
                        .setTitle("Что не так?")
                        .setMessage(report)
                        .setPositiveButton("ОК", null)
                        .show()
                }
            }
        }.start()
    }

    private fun chooseFocus() {
        val originalKey = StrategyStore.networkKey(this)
        val options = Focus.values()
        AlertDialog.Builder(this).setTitle("Что важнее в этой сети?")
            .setSingleChoiceItems(options.map { it.title }.toTypedArray(), StrategyStore.priority(this).ordinal) { dialog, i ->
                dialog.dismiss()
                clearReport()
                if (originalKey != StrategyStore.networkKey(this)) return@setSingleChoiceItems
                if (options[i] != StrategyStore.priority(this)) StrategyStore.setPriority(this, options[i])
                page(false)
            }.show()
    }

    private fun startAutoPickFlow() {
        if (autoPickRunning) return
        if (StrategyStore.networkKey(this) == "offline" || SmartVpn.state == State.STARTING || SmartVpn.state == State.STOPPING) {
            Toast.makeText(this, "Дождитесь стабильного подключения", Toast.LENGTH_SHORT).show()
            return
        }
        if (diagRunning) {
            Toast.makeText(this, "Дождитесь завершения диагностики", Toast.LENGTH_SHORT).show()
            return
        }
        val original = stamp()
        val joint = StrategyStore.priority(this) == Focus.JOINT
        if (joint && StrategyStore.isolated(this)) {
            Toast.makeText(this, "Для совместного подбора выберите режим VPN «Все приложения»", Toast.LENGTH_LONG).show()
            return
        }
        val v2 = CheckBox(this).apply {
            text = "AutoTune V2 · IPv4/IPv6 и 256 КиБ\nКонтроль Cloudflare, OVH, Hetzner или Tele2. При частичном результате YouTube 3/3 в режиме «Баланс» возможен ручной выбор после проверки TLS. Автозамены по частичным данным нет. В полном режиме повторим до трёх лучших профилей, если хватит времени. Снимите для классического подбора."
            isChecked = true
            setPadding(36,16,24,16)
        }
        AlertDialog.Builder(this)
            .setView(v2)
            .setTitle("Автоподбор стратегии")
            .setMessage((if (StrategyStore.pinned(this)) "Профиль закреплён. Покажем результат без автоматической замены. " else "") +
                "Приоритет · ${StrategyStore.priority(this).title}. Быстрый подбор начнёт с текущего доступного профиля и остановится после трёх успешных раундов подряд до 1,8 с каждый с полным покрытием цели. Если подходящего варианта нет, продолжим перебор. Полный подбор сравнит до 11 профилей по выбранным сервисам до трёх раз. ${if (joint) "Нужны два успешных раунда из трёх, включая последний. После подключения повторим HTTPS-проверку YouTube, Telegram Web и t.me. Чаты и видео проверьте вручную." else "При выборе YouTube также проверим два веб-адреса Telegram."} В V2 бюджет поиска 60 или 180 с плюс завершение текущего теста. Возможен расход трафика. Пока идёт подбор, VPN отключён для всех приложений. После смены сети подбор прервётся. Начать?")
            .setNeutralButton("Быстрый") { _, _ ->
                if (original == stamp()) launchAutoPickWorker(true,v2.isChecked)
                else Toast.makeText(this, "Подключение изменилось. Начните подбор снова", Toast.LENGTH_LONG).show()
            }
            .setPositiveButton("Полный") { _, _ ->
                if (original == stamp()) launchAutoPickWorker(false,v2.isChecked)
                else Toast.makeText(this, "Подключение изменилось. Начните подбор снова", Toast.LENGTH_LONG).show()
            }
            .setNegativeButton("Отмена", null)
            .show()
    }

    private fun launchAutoPickWorker(quick: Boolean = false, v2: Boolean = false) {
        if (StrategyStore.priority(this) == Focus.JOINT && StrategyStore.isolated(this)) {
            Toast.makeText(this, "Выберите режим VPN «Все приложения»", Toast.LENGTH_LONG).show()
            return
        }
        if (!PickerService.busy.compareAndSet(false, true)) return
        clearReport()
        autoPickCancel.set(false)
        PickerService.status = "Подготовка…"
        try {
            startForegroundService(Intent(this, PickerService::class.java).putExtra("localQuick",quick).putExtra("autoTuneV2",v2))
            page(false)
        } catch (_: RuntimeException) {
            PickerService.busy.set(false)
            PickerService.status = ""
            Toast.makeText(this, "Не удалось запустить подбор", Toast.LENGTH_SHORT).show()
        }
    }

    private fun finishPicker(result: AutoPickResult) {
        val restore = PickerService.resumeVpn
        PickerService.resumeVpn = false
        if (restore && SmartVpn.state == State.OFF) prepareVpn()
        if (tab == 1) page(false) else if (tab == 0) updateOverview()
        val details = if (result.details.isEmpty()) "" else "\n\n" + result.details.joinToString("\n")
        val dialog = AlertDialog.Builder(this).setTitle("Результат автоподбора")
            .setMessage(result.verdict + "\nВидео, чаты и голос проверяются в приложениях." + details).setPositiveButton("ОК", null)
        if (!restore && SmartVpn.state == State.OFF && result.bestPreset != null)
            dialog.setNeutralButton("Подключить") { _, _ -> toggle() }
        dialog.setNegativeButton("Копировать") { _,_ ->
            (getSystemService(CLIPBOARD_SERVICE) as android.content.ClipboardManager).setPrimaryClip(
                ClipData.newPlainText("AutoTune 3.1.0",result.verdict+details))
        }
        if (SmartVpn.state==State.ON && result.bestPreset != null && (StrategyStore.priority(this).videoPriority || StrategyStore.priority(this)==Focus.BALANCED)) {
            dialog.setNeutralButton("Проверить видео") { _, _ ->
                if (StrategyStore.getSelectedPresetId(this) == result.bestPreset.id) videoTrial()
            }
        }
        val trial=result.manual
        if(trial!=null && !StrategyStore.pinned(this) && StrategyStore.networkKey(this)==result.checkedNetwork) {
            dialog.setNeutralButton("Выбрать "+trial.name.substringBefore(" ·")) { _,_ ->
                AlertDialog.Builder(this).setTitle("Ручной выбор · "+trial.name)
                    .setMessage("Профиль не прошёл полную проверку. "+result.verdict+
                        "\n\nТекущий профиль: "+StrategyStore.getSelectedPreset(this).name+
                        ". При включённом VPN он переподключится. Проверьте запуск видео и Shorts отдельно. Для возврата используйте «Выбрать Alt».")
                    .setPositiveButton("Выбрать вручную"){ _,_ ->
                        if(StrategyStore.networkKey(this)==result.checkedNetwork && !StrategyStore.pinned(this) &&
                            SmartVpn.state!=State.STARTING && SmartVpn.state!=State.STOPPING && !autoPickRunning && !diagRunning)
                            selectAltPreset(trial.id)
                        else Toast.makeText(this,"Состояние изменилось. Профиль сохранён.",Toast.LENGTH_LONG).show()
                    }.setNegativeButton("Отмена",null).show()
            }
        }
        dialog.show()
    }

    private fun toggle() {
        if (autoPickRunning) {
            Toast.makeText(this, "Сначала завершите автоподбор", Toast.LENGTH_SHORT).show()
            return
        }
        when (SmartVpn.state) {
            State.ON -> startService(Intent(this, SmartVpn::class.java).setAction(SmartVpn.STOP))
            State.STARTING, State.STOPPING -> return
            else -> {
                if (!prefs.getBoolean("informed", false)) {
                    AlertDialog.Builder(this).setTitle("Локальный VPN")
                        .setMessage("Smart Zapret направит трафик приложений через ByeDPI на этом телефоне. Внешнего VPN-сервера нет. Подключение заменит другой активный VPN. Системное разрешение можно отозвать в настройках Android.")
                        .setPositiveButton("Продолжить") { _, _ ->
                            prefs.edit().putBoolean("informed", true).apply()
                            prepareVpn()
                        }
                        .setNegativeButton("Отмена", null).show()
                } else prepareVpn()
            }
        }
    }

    private fun prepareVpn() {
        val intent = VpnService.prepare(this)
        if (intent != null) startActivityForResult(intent, 42) else connect()
    }

    override fun onActivityResult(code: Int, result: Int, data: Intent?) {
        super.onActivityResult(code, result, data)
        if (code == 42) {
            if (result == RESULT_OK) connect()
            else Toast.makeText(this, "Разрешение VPN не получено", Toast.LENGTH_SHORT).show()
        }
    }

    private fun connect() {
        try {
            startForegroundService(Intent(this, SmartVpn::class.java))
            if (Build.VERSION.SDK_INT >= 33 && !prefs.getBoolean("asked", false)) {
                prefs.edit().putBoolean("asked", true).apply()
                requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 43)
            }
        } catch (_: RuntimeException) {
            Toast.makeText(this, "Android не разрешил запуск службы", Toast.LENGTH_LONG).show()
        }
    }

    // =========================================================================
    // APPEARANCE TAB
    // =========================================================================
    private fun appearance(root: LinearLayout, scroll: ScrollView) {
        root.add(Switch(this).apply {
            text="Уменьшить анимации";setTextColor(white);isChecked=prefs.getBoolean("reduce",false)
            setOnCheckedChangeListener { _,v -> prefs.edit().putBoolean("reduce",v).apply() }
        },8,48)
        root.add(text("Тема окна", 19, white, true), 24)
        for (pair in 0..themes.lastIndex/2) {
            val row = line()
            for (col in 0..1) {
                val i = pair * 2 + col
                if(i>=themes.size) break
                val selected = i == themeIndex
                val tile = column().apply {
                    background = shape(opaque(colors[i][1]), 18, if (selected) accent else 0)
                    setPadding(dp(12), dp(14), dp(12), dp(12))
                    isSelected = selected
                    setOnClickListener {
                        themeIndex = i
                        prefs.edit().putInt("theme", i).apply()
                        page(true, scroll.scrollY)
                    }
                }
                val sample = line().apply {
                    background = shape(opaque(colors[i][0]), 12)
                    setPadding(dp(9), 0, dp(9), 0)
                }
                val bars = column()
                bars.add(View(this).apply { background = shape(accent) }, height = 5)
                bars.add(View(this).apply { background = shape(opaque(colors[i][2])) }, top = 7, height = 5)
                sample.add(bars, weight = 1f)
                sample.addView(
                    View(this).apply { background = shape(accent) },
                    LinearLayout.LayoutParams(dp(25), dp(25)).apply { leftMargin = dp(12) }
                )
                tile.add(sample, height = 58)
                tile.add(text(themes[i], 14, if (selected) accent else white, true), 9)
                row.add(tile, weight = 1f, left = col * 10)
            }
            root.add(row, 12)
        }
        root.add(text("Акцент  ·  " + (custom?.let { hex(it) } ?: names[accentIndex]), 18, white, true), 24)
        for (pair in 0..1) {
            val row = line()
            for (col in 0..3) {
                val i = pair * 4 + col
                row.add(text(if (custom == null && i == accentIndex) "✓" else "", 22, Color.BLACK, true).apply {
                    gravity = Gravity.CENTER
                    contentDescription = names[i]
                    isSelected = custom == null && i == accentIndex
                    background = shape(opaque(accents[i]), 16)
                    setOnClickListener {
                        custom = null
                        accentIndex = i
                        prefs.edit().remove("customRgb").putInt("accent", i).apply()
                        page(true, scroll.scrollY)
                    }
                }, height = 48, weight = 1f, left = if (col > 0) 10 else 0)
            }
            root.add(row, 12)
        }
        root.add(text("＋  Свой цвет", 16, accent, true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2),18)
            setOnClickListener { palette(scroll.scrollY) }
        },14,50)
        root.add(text("Smart Zapret Host  ·  Android 3.1.0 · RC", 15, white, true), 24)
        root.add(text("На основе ByeDPIAndroid, ByeDPI и hev-socks5-tunnel. Изменённая версия, GPL-3.0.", 13, dim), 8)
        root.add(text("Исходники и лицензии  ↗", 14, accent, true).apply {
            setOnClickListener {
                runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/Baseus-lab/Smart-Zapret-Host/releases/tag/v3.1.0"))) }
            }
        }, 6, 48)
    }

    private fun palette(offset: Int) {
        val box = column().apply { setPadding(dp(20),dp(12),dp(20),dp(8)) }
        val swatch = text("",16,Color.BLACK,true).apply { gravity = Gravity.CENTER }
        box.add(swatch,0,56)
        val field = EditText(this).apply {
            hint = "#RRGGBB"
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            setSingleLine()
        }
        box.add(field,8)
        val bars = List(3) { i ->
            val title = listOf("Красный","Зелёный","Синий")[i]
            val bar = SeekBar(this).apply {
                max = 255
                contentDescription = title
                val tint = android.content.res.ColorStateList.valueOf(listOf(0xffff7777.toInt(),0xff59cb8a.toInt(),0xff619bff.toInt())[i])
                progressTintList = tint
                thumbTintList = tint
            }
            box.add(line().apply {
                add(text(title,14,field.currentTextColor),weight=1f)
                add(bar,height=48,weight=2.2f)
            })
            bar
        }
        var sync = false
        fun parse(): Int? = field.text.toString().trim().removePrefix("#")
            .takeIf { it.matches(Regex("[a-fA-F0-9]{6}")) }?.toInt(16)?.let { opaque(it) }
        fun render(c: Int) {
            val ink = readable(c)
            swatch.background = shape(c,16)
            swatch.setTextColor(if (Color.luminance(c) > .18f) Color.BLACK else Color.WHITE)
            swatch.text = if (ink == c) hex(c) else "Акцент для текста  " + hex(ink)
            bars.forEachIndexed { i,b -> b.progress = (c ushr (16-i*8)) and 255 }
        }
        field.addTextChangedListener(object: android.text.TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun afterTextChanged(s: android.text.Editable?) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                if (sync) return
                val c = parse() ?: return
                sync = true
                render(c)
                sync = false
            }
        })
        bars.forEach { bar -> bar.setOnSeekBarChangeListener(object: SeekBar.OnSeekBarChangeListener {
            override fun onStartTrackingTouch(b: SeekBar) {}
            override fun onStopTrackingTouch(b: SeekBar) {}
            override fun onProgressChanged(b: SeekBar, value: Int, fromUser: Boolean) {
                if (fromUser && !sync) field.setText(hex(Color.rgb(bars[0].progress,bars[1].progress,bars[2].progress)))
            }
        }) }
        field.setText(hex(custom ?: accent))
        val dialog = AlertDialog.Builder(this).setTitle("Свой цвет")
            .setView(ScrollView(this).apply { addView(box) })
            .setNegativeButton("Отмена",null).setPositiveButton("Применить",null).show()
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
            val c = parse()
            if (c == null) field.error = "Введите шесть цифр HEX, например #83DBFF"
            else {
                custom = c
                prefs.edit().putInt("customRgb",c).apply()
                dialog.dismiss()
                page(true,offset)
            }
        }
    }

    private inner class Power(context: Context) : View(context) {
        var active = false
            set(value) {
                if (field == value) return
                field = value
                halt()
                if(!motion() || !isAttachedToWindow)return
                pulse = android.animation.ValueAnimator.ofFloat(0f,1f).apply {
                    duration = 410
                    interpolator=android.view.animation.DecelerateInterpolator()
                    addUpdateListener { wave = it.animatedValue as Float; invalidate() }
                    start()
                }
            }
        private var pulse: android.animation.ValueAnimator? = null
        private var wave = 1f
        fun halt(){pulse?.removeAllUpdateListeners();pulse?.cancel();pulse=null;wave=1f;invalidate()}
        override fun onDetachedFromWindow() {
            halt()
            super.onDetachedFromWindow()
        }
        private val pen = Paint(Paint.ANTI_ALIAS_FLAG)
        override fun onDraw(canvas: Canvas) {
            val unit = minOf(width, height) / 144f
            canvas.translate(width / 2f, height / 2f)
            canvas.scale(unit, unit)
            if (wave < 1f) {
                pen.style = Paint.Style.STROKE
                pen.strokeWidth = 2.4f
                pen.color = accent
                pen.alpha = ((1f-wave)*200).toInt()
                canvas.drawCircle(0f,0f,54f+16f*wave,pen)
            }
            pen.style = Paint.Style.FILL
            pen.color = (accent and 0xffffff) or (if (active) 0x30000000 else 0x11000000)
            canvas.drawCircle(0f, 0f, 68f, pen)
            pen.style = Paint.Style.STROKE
            pen.strokeWidth = 1.4f
            pen.color = if (active) accent else (accent and 0xffffff) or 0x55000000
            canvas.drawCircle(0f, 0f, 61f, pen)
            pen.style = Paint.Style.FILL
            pen.color = if (active) accent else color(2)
            canvas.drawCircle(0f, 0f, 53f, pen)
            pen.color = if (active) color(0) else accent
            pen.strokeWidth = 4.5f
            pen.strokeCap = Paint.Cap.ROUND
            pen.style = Paint.Style.STROKE
            canvas.drawArc(-20f, -18f, 20f, 22f, -55f, 290f, false, pen)
            canvas.drawLine(0f, -23f, 0f, -1f, pen)
        }
    }
}
