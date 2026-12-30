// Smart Zapret Host, Android edition. GPL-3.0.
package io.github.dovecoteescapee.byedpi

import android.Manifest
import android.animation.ValueAnimator
import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.content.Intent
import android.graphics.*
import android.graphics.drawable.GradientDrawable
import android.net.*
import android.os.*
import android.view.*
import android.widget.*
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import io.github.dovecoteescapee.byedpi.SmartVpn.State
import java.net.URL
import javax.net.ssl.HttpsURLConnection

class MainActivity : Activity() {
    private val themes = arrayOf("Графит","Полночь","Хвоя","Слива")
    private val colors = arrayOf(
        intArrayOf(0x101215,0x1b1e23,0x292d34),
        intArrayOf(0x0b101b,0x161f31,0x253550),
        intArrayOf(0x091715,0x132723,0x244038),
        intArrayOf(0x17121c,0x291e30,0x412f4b))
    private val accents = intArrayOf(0x8bdef0,0x9dbeff,0xc2adff,0xffa9c9,0xffb896,0xf5d284,0x86e2bc,0xffffff)
    private val names = arrayOf("Лёд","Небо","Лаванда","Роза","Персик","Мёд","Мята","Белый")
    private val prefs by lazy { getSharedPreferences("appearance", MODE_PRIVATE) }
    private var themeIndex = 0
    private var accentIndex = 0
    private var design = false
    private val white = Color.rgb(241,245,251)
    private val dim = Color.rgb(173,184,201)
    private fun opaque(c: Int) = c or Color.BLACK
    private fun color(i: Int) = opaque(colors[themeIndex][i])
    private val accent get() = opaque(accents[accentIndex])
    private lateinit var frame: FrameLayout
    private lateinit var power: Power
    private lateinit var status: TextView
    private lateinit var action: TextView
    private lateinit var duration: TextView
    private lateinit var transport: TextView
    private lateinit var dns: TextView
    private lateinit var probe: TextView
    private var resultText = "Проверить example.org"
    private var probing = false
    private val handler = Handler(Looper.getMainLooper())
    private val ticker = object : Runnable {
        override fun run() {
            if (!design) update()
            handler.postDelayed(this, 750)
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
        themeIndex = prefs.getInt("theme", 1).coerceIn(0,3)
        accentIndex = prefs.getInt("accent", 0).coerceIn(0,7)
        design = savedInstanceState?.getBoolean("design") ?: false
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
        out.putBoolean("design", design)
        super.onSaveInstanceState(out)
    }
    override fun onResume() { super.onResume(); handler.post(ticker) }
    override fun onPause() { handler.removeCallbacks(ticker); super.onPause() }

    private fun page(animate: Boolean = false, offset: Int = 0) {
        val bg = color(0)
        frame.setBackgroundColor(bg)
        while (frame.childCount > 1) frame.removeViewAt(0)
        val old = frame.getChildAt(0)
        val scroll = ScrollView(this).apply { isVerticalScrollBarEnabled = false; setBackgroundColor(bg) }
        val content = column().apply { setPadding(dp(20),dp(17),dp(20),dp(28)) }
        val header = line()
        header.addView(ImageView(this).apply { setImageResource(R.drawable.shield); setColorFilter(accent) },dp(28),dp(28))
        header.add(text("Smart Zapret", 21, white, true), weight=1f, left=10)
        header.add(text("v2.9.6", 13, dim))
        content.add(header)
        val tabs = line().apply { background = shape(color(1),15); setPadding(dp(4),dp(4),dp(4),dp(4)) }
        listOf("Обзор", "Оформление").forEachIndexed { index, label ->
            val selected = (index == 1) == design
            tabs.add(text(label, 14, if (selected) accent else dim, true).apply {
                gravity = Gravity.CENTER
                if (selected) background = shape(color(2),12)
                isSelected = selected
                setOnClickListener { if (!selected) { design = !design; page(true) } }
            },height=46,weight=1f)
        }
        content.add(tabs,18)
        if (design) appearance(content, scroll) else overview(content)
        scroll.addView(content, FrameLayout.LayoutParams(-1,-2))
        val width = minOf(dp(560),resources.displayMetrics.widthPixels)
        frame.addView(scroll,FrameLayout.LayoutParams(width,-1,Gravity.CENTER_HORIZONTAL))
        if (offset > 0) scroll.post { scroll.scrollTo(0,offset) }
        if (old != null) {
            if (animate) {
                scroll.alpha = 0f
                scroll.animate().alpha(1f).setDuration(250).withEndAction { frame.removeView(old) }.start()
            } else frame.removeView(old)
        }
    }

    private fun overview(root: LinearLayout) {
        val hero = column().apply {
            background = shape(color(1),25)
            setPadding(dp(12),dp(20),dp(12),dp(18))
        }
        status = text("",22,white,true).apply { gravity = Gravity.CENTER }
        hero.add(status)
        duration = text("",13,dim).apply { gravity = Gravity.CENTER }
        hero.add(duration,4)
        power = Power(this).apply { setOnClickListener { toggle() } }
        hero.add(power,6,144)
        action = text("",17,accent,true).apply {
            gravity = Gravity.CENTER
            setOnClickListener { toggle() }
        }
        hero.add(action,0,44)
        root.add(hero,18)
        root.add(text("Состояние сети",18,white,true),22)
        val card = column().apply {
            background = shape(color(1))
            setPadding(dp(16),dp(6),dp(16),dp(6))
        }
        fun info(title: String): TextView {
            val row = line()
            row.minimumHeight = dp(45)
            row.add(text(title,14,dim))
            val value = text("",14).apply { gravity = Gravity.END or Gravity.CENTER_VERTICAL }
            row.add(value,weight=1f,left=12)
            card.add(row)
            return value
        }
        transport = info("Подключение")
        dns = info("DNS сети")
        info("Движок").text = "ByeDPI · локально"
        root.add(card,12)
        probe = text(resultText,14,accent,true).apply {
            gravity = Gravity.CENTER
            background = shape(color(2),15)
            setOnClickListener { testInternet() }
        }
        root.add(probe,12,50)
        root.add(text("Проверка HTTPS выполняется из панели вне туннеля. Локальный VPN не скрывает внешний IP.",13,dim),12)
        update()
    }

    private fun update() {
        val state = SmartVpn.state
        val on = state == State.ON
        status.text = when (state) {
            State.ON -> "Подключено"
            State.STARTING -> "Подключение…"
            State.STOPPING -> "Отключение…"
            State.ERROR -> "Ошибка подключения"
            else -> "Отключено"
        }
        val sec = (SystemClock.elapsedRealtime() - SmartVpn.since).coerceAtLeast(0) / 1000
        duration.text = when (state) {
            State.ON -> "Локальный VPN   ·   %02d:%02d:%02d".format(sec/3600,sec/60%60,sec%60)
            State.ERROR -> "Проверьте разрешение VPN и повторите"
            else -> "На устройстве   ·   Без root"
        }
        action.text = if (on) "Отключить" else if (state == State.STARTING || state == State.STOPPING) "Подождите…" else "Подключить"
        power.contentDescription = action.text
        power.active = on
        power.invalidate()
        val cm = getSystemService(ConnectivityManager::class.java)
        val net = cm.activeNetwork
        val cap = cm.getNetworkCapabilities(net)
        transport.text = when {
            cap == null -> "Нет сети"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> "Wi-Fi"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "Мобильная сеть"
            cap.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> "Ethernet"
            else -> "Другая сеть"
        }
        dns.text = cm.getLinkProperties(net)?.dnsServers?.firstOrNull()?.hostAddress ?: "Системный"
    }

    private fun toggle() {
        when (SmartVpn.state) {
            State.ON -> startService(Intent(this,SmartVpn::class.java).setAction(SmartVpn.STOP))
            State.STARTING, State.STOPPING -> return
            else -> {
                if (!prefs.getBoolean("informed",false)) {
                    AlertDialog.Builder(this).setTitle("Локальный VPN")
                        .setMessage("Smart Zapret направит трафик приложений через ByeDPI на этом телефоне. Внешнего VPN-сервера нет. Подключение заменит другой активный VPN. Системное разрешение можно отозвать в настройках Android.")
                        .setPositiveButton("Продолжить") { _,_ -> prefs.edit().putBoolean("informed",true).apply(); prepareVpn() }
                        .setNegativeButton("Отмена",null).show()
                } else prepareVpn()
            }
        }
    }
    private fun prepareVpn() {
        val intent = VpnService.prepare(this)
        if (intent != null) startActivityForResult(intent,42) else connect()
    }
    override fun onActivityResult(code: Int, result: Int, data: Intent?) {
        super.onActivityResult(code,result,data)
        if (code == 42) {
            if (result == RESULT_OK) connect()
            else Toast.makeText(this,"Разрешение VPN не получено",Toast.LENGTH_SHORT).show()
        }
    }
    private fun connect() {
        try {
            startForegroundService(Intent(this,SmartVpn::class.java))
            if (Build.VERSION.SDK_INT >= 33 && !prefs.getBoolean("asked",false)) {
                prefs.edit().putBoolean("asked",true).apply()
                requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS),43)
            }
        } catch (_: RuntimeException) {
            Toast.makeText(this,"Android не разрешил запуск службы",Toast.LENGTH_LONG).show()
        }
    }
    private fun testInternet() {
        if (probing) return
        probing = true
        resultText = "Проверяем…"
        probe.text = resultText
        Thread {
            val start = SystemClock.elapsedRealtime()
            val message = try {
                val connection = URL("https://example.org/").openConnection() as HttpsURLConnection
                try {
                    connection.connectTimeout = 5000
                    connection.readTimeout = 5000
                    connection.requestMethod = "HEAD"
                    connection.instanceFollowRedirects = false
                    "HTTPS " + connection.responseCode + "  ·  " + (SystemClock.elapsedRealtime()-start) + " мс  ·  Ещё раз"
                } finally { connection.disconnect() }
            } catch (_: Exception) { "Нет ответа  ·  Повторить" }
            runOnUiThread {
                probing = false
                resultText = message
                if (!isDestroyed && !design) probe.text = message
            }
        }.start()
    }

    private fun appearance(root: LinearLayout, scroll: ScrollView) {
        root.add(text("Тема окна",19,white,true),24)
        for (pair in 0..1) {
            val row = line()
            for (col in 0..1) {
                val i = pair*2+col
                val selected = i == themeIndex
                val tile = column().apply {
                    background = shape(opaque(colors[i][1]),18, if (selected) accent else 0)
                    setPadding(dp(12),dp(14),dp(12),dp(12))
                    isSelected = selected
                    setOnClickListener {
                        themeIndex = i
                        prefs.edit().putInt("theme",i).apply()
                        page(true,scroll.scrollY)
                    }
                }
                val sample = line().apply {
                    background = shape(opaque(colors[i][0]),12)
                    setPadding(dp(9),0,dp(9),0)
                }
                val bars = column()
                bars.add(View(this).apply { background = shape(accent) },height=5)
                bars.add(View(this).apply { background = shape(opaque(colors[i][2])) },top=7,height=5)
                sample.add(bars,weight=1f)
                sample.addView(View(this).apply { background = shape(accent) },
                    LinearLayout.LayoutParams(dp(25),dp(25)).apply { leftMargin = dp(12) })
                tile.add(sample,height=58)
                tile.add(text(themes[i],14,if (selected) accent else white,true),9)
                row.add(tile,weight=1f,left=col*10)
            }
            root.add(row,12)
        }
        root.add(text("Акцент  ·  " + names[accentIndex],18,white,true),24)
        for (pair in 0..1) {
            val row = line()
            for (col in 0..3) {
                val i = pair*4+col
                row.add(text(if (i == accentIndex) "✓" else "",22,Color.BLACK,true).apply {
                    gravity = Gravity.CENTER
                    contentDescription = names[i]
                    isSelected = i == accentIndex
                    background = shape(opaque(accents[i]),16)
                    setOnClickListener {
                        accentIndex = i
                        prefs.edit().putInt("accent",i).apply()
                        page(true,scroll.scrollY)
                    }
                },height=48,weight=1f,left=if (col>0) 10 else 0)
            }
            root.add(row,12)
        }
        root.add(text("Smart Zapret Host  ·  Android 1",15,white,true),24)
        root.add(text("На основе ByeDPIAndroid, ByeDPI и hev-socks5-tunnel. Изменённая версия, GPL-3.0.",13,dim),8)
        root.add(text("Исходники и лицензии  ↗",14,accent,true).apply {
            setOnClickListener {
                runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/Baseus-lab/Smart-Zapret-Host/releases/tag/v2.9.6"))) }
            }
        },6,48)
    }

    private inner class Power(context: Context): View(context) {
        var active = false
        private val pen = Paint(Paint.ANTI_ALIAS_FLAG)
        override fun onDraw(canvas: Canvas) {
            val unit = minOf(width,height)/144f
            canvas.translate(width/2f,height/2f)
            canvas.scale(unit,unit)
            pen.style = Paint.Style.FILL
            pen.color = (accent and 0xffffff) or (if (active) 0x30000000 else 0x11000000)
            canvas.drawCircle(0f,0f,68f,pen)
            pen.style = Paint.Style.STROKE
            pen.strokeWidth = 1.4f
            pen.color = if (active) accent else (accent and 0xffffff) or 0x55000000
            canvas.drawCircle(0f,0f,61f,pen)
            pen.style = Paint.Style.FILL
            pen.color = if (active) accent else color(2)
            canvas.drawCircle(0f,0f,53f,pen)
            pen.color = if (active) color(0) else accent
            pen.strokeWidth = 4.5f
            pen.strokeCap = Paint.Cap.ROUND
            pen.style = Paint.Style.STROKE
            canvas.drawArc(-20f,-18f,20f,22f,-55f,290f,false,pen)
            canvas.drawLine(0f,-23f,0f,-1f,pen)
        }
    }
}
