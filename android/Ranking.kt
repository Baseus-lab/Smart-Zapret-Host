// GPL-3.0
package io.github.dovecoteescapee.byedpi

enum class Focus(val title: String) {
    BALANCED("Баланс"), VIDEO("YouTube"), MESSENGER("Telegram Web"), CHAT("Discord"),
    JOINT("YouTube + Telegram");
    val videoPriority get() = this == VIDEO || this == JOINT
    val needsTelegram get() = this == MESSENGER || this == JOINT
    fun exclusions(video: Set<String>, messaging: Set<String>): Set<String> =
        (if (videoPriority || this == BALANCED) video else emptySet()) +
            (if (needsTelegram) messaging else emptySet())
}

data class Round(val youtube: Boolean, val page: Boolean, val telegram: Boolean,
                 val links: Boolean, val discord: Boolean, val delayMs: Long) {
    fun matches(focus: Focus): Boolean = when (focus) {
        Focus.JOINT -> youtube && telegram && links
        Focus.VIDEO -> youtube
        Focus.MESSENGER -> telegram && links
        Focus.CHAT -> discord
        Focus.BALANCED -> listOf(youtube, telegram && links, discord).count { it } >= 2
    }
}

data class Rating(val id: String, val passed: Int, val fullPages: Int, val coverage: Int,
                  val worst: Long, val median: Long, val joint: Int, val jointFinal: Boolean = false) {
    companion object {
        fun evaluate(id: String, focus: Focus, rows: List<Round>): Rating {
            val good = rows.filter { it.matches(focus) }
            val times = good.map { it.delayMs }.sorted()
            val pages = if (focus.videoPriority || focus == Focus.BALANCED)
                good.count { it.youtube && it.page } else 0
            val coverage = rows.sumOf { row ->
                listOf(row.youtube, row.telegram && row.links, row.discord).count { it }
            }
            return Rating(id, good.size, pages, coverage, times.lastOrNull() ?: Long.MAX_VALUE,
                when (times.size) { 0 -> Long.MAX_VALUE; 2 -> times.average().toLong(); else -> times[times.size / 2] },
                good.count { it.youtube && it.telegram && it.links },
                rows.size == 3 && rows.last().matches(Focus.JOINT))
        }
        fun ranked(focus: Focus, entries: List<Rating>): List<Rating> {
            val byQuality = compareByDescending<Rating> { focus == Focus.VIDEO && it.joint >= 2 }
                .thenByDescending { it.passed }
                .thenByDescending { if (focus == Focus.VIDEO && it.joint >= 2) it.joint else 0 }
                .thenByDescending { if (focus == Focus.BALANCED) it.coverage else it.fullPages }
                .thenByDescending { it.fullPages }
                .thenBy { it.worst }.thenBy { it.median }.thenByDescending { it.coverage }
            return entries.filter { it.passed >= 2 && (focus != Focus.JOINT || (it.joint >= 2 && it.jointFinal)) }.sortedWith(byQuality)
        }
    }
}

object Playback {
    fun videoRank(tested: List<Rating>, grades: Map<String,Int>, slow: Set<String>, failed: Set<String>): List<Rating> {
        val byId = tested.filter { it.passed >= 2 }.associateBy { it.id }
        return ordered(byId.keys.toList(), grades, slow, failed).map { byId.getValue(it) }
            .sortedBy { when {
                it.id in slow -> 3
                it.id in grades -> 0
                it.joint >= 2 -> 1
                else -> 2
            } }
    }
    // A warning breaks ties only within a matching web result and feedback class.
    fun breakTies(ranked: List<Rating>, weak: Set<String>, grades: Map<String,Int>,
                  slow: Set<String>): List<Rating> {
        fun equivalent(a: Rating, b: Rating) = a.passed == b.passed &&
            a.joint == b.joint && a.fullPages == b.fullPages &&
            grades[a.id] == grades[b.id] && (a.id in slow) == (b.id in slow)
        val result = mutableListOf<Rating>()
        var i = 0
        while (i < ranked.size) {
            var end = i+1
            while (end < ranked.size && equivalent(ranked[i],ranked[end])) end++
            result.addAll(ranked.subList(i,end).sortedBy { it.id in weak })
            i = end
        }
        return result
    }
    fun unstable(dials: Long, errors: Long) = dials >= 20 && errors in 0..dials && errors * 2 >= dials

    fun qualifies(choice: Int, bytes: Long) = ProfileSafety.canConfirm(bytes, choice in 0..1)
    fun label(grade: Int?) = when (grade) {
        0 -> "до 1 с"
        1 -> "1–2 с"
        else -> "нет оценки"
    }
    fun ordered(ids: List<String>, grades: Map<String,Int>, slow: Set<String>, failed: Set<String>) =
        ids.distinct().filterNot { it in failed || it == ProfileSafety.MANUAL_ONLY }
            .sortedBy { if (it in slow) 3 else grades[it] ?: 2 }
    fun quick(id: String, allowed: Boolean, alt1: Boolean, alt10: Boolean) =
        allowed && ((id == "alt1_auto" && alt1) || (id == "alt10_tls" && alt10))
}

object ProfileSafety {
    fun serviceResponse(status: Int) = status in 200..399
    fun videoWeb(ping: Boolean, thumbnail: Boolean, cdn: Boolean, html: Boolean) =
        ping && thumbnail && cdn && html
    fun canConfirm(received: Long, positive: Boolean) = positive && received >= 65536L

    const val MANUAL_ONLY = "alt6_fake_md5"
    fun backup(ranked: List<String>, current: String, rejected: Set<String>, available: Set<String>) =
        ranked.firstOrNull { it in available && it != MANUAL_ONLY && it != current && it !in rejected }
    fun failureKey(key: String, tcp: Boolean, ipv4: Boolean) =
        "failed_" + key + "_" + (if (tcp) "tcp" else "auto") + (if (ipv4) "4" else "dual")
    fun tlsOutage(throughProxy: Boolean, httpResponses: Int, handshakeFailures: Int) =
        throughProxy && httpResponses == 0 && handshakeFailures >= 3
}

// A persistent transport preference must never stand in for a live test.
object SessionPolicy {
    fun trend(latest: Long, prior: Long): String {
        val n = latest and 65535L
        val errors = (latest ushr 16) and 65535L
        val oldN = prior and 65535L
        val oldErrors = (prior ushr 16) and 65535L
        if (n < 10 || errors > n) return "TCP/443 · мало данных за завершённые 30 с"
        val rate = errors * 100 / n
        val compare = oldN >= 10 && oldErrors <= oldN && (latest ushr 32) == (prior ushr 32) + 1
        val previous = if (compare) oldErrors * 100 / oldN else null
        val warning = when {
            previous != null && rate >= previous + 20 -> " · стало хуже"
            rate >= 50 -> " · много ошибок"
            previous != null && previous >= rate + 20 -> " · стало лучше"
            else -> ""
        }
        return "TCP/443 · завершённые 30 с · ошибок $errors/$n ($rate%)" +
            (previous?.let { " · ранее $it%" } ?: "") + warning
    }
    fun checkLabel(failures: String, age: Long): String {
        if (age !in 0L..119999L) return "Результат устарел · нажмите «Проверить 12 узлов»"
        return if (failures.isEmpty()) "HTTPS YouTube и Telegram отвечает · чаты не проверялись"
            else "Сбой HTTPS · $failures"
    }
    fun postCheck(yt: Boolean, web: Boolean, links: Boolean): String =
        listOfNotNull(if (!yt) "YouTube" else null, if (!web) "Telegram Web" else null,
            if (!links) "t.me" else null).joinToString(", ")
    fun canRollback(network: String, saved: String?, current: String, winner: String?, previous: String?) =
        network != "offline" && network == saved && current == winner && !previous.isNullOrBlank() && current != previous
    fun freshRanking(saved: Long, now: Long) = saved > 0L && now >= saved && now - saved < 30L * 60 * 1000
    fun group(key: String) = key.substringBefore('_')
    fun noReply(opened: Long, answered: Long) = (opened - answered).coerceAtLeast(0)
    fun validSample(start: Long, end: Long, elapsed: Long) =
        end >= start && elapsed in 2000L..600000L
    fun videoOrder(ranked: List<String>, good: String?, slow: Set<String>, rejected: Set<String>): List<String> =
        ranked.filterNot { it in rejected || it == ProfileSafety.MANUAL_ONLY }
            .sortedBy { when { it in slow -> 2; it == good -> 0; else -> 1 } }
    fun coverage(youtube: Boolean, web: Boolean, links: Boolean, discord: Boolean): String {
        val n = listOf(youtube, web && links, discord).count { it }
        return when (n) {
            0 -> "Ни одна группа не прошла все веб-проверки. Видео и чаты оцениваются отдельно."
            3 -> "Все три группы прошли проверку HTTPS."
            else -> "Частичная доступность. По этим проверкам нельзя подтвердить белый список."
        }
    }
}

data class TestStamp(val network: String, val state: String, val since: Long,
                     val configuration: String, val priority: String)

class MediaPhases(private val counts: List<Long> = List(15) { 0L },
                  private val quick: List<Long> = List(9) { 0L },
                  private val setup: List<Long> = List(9) { 0L },
                  private val early: Long = 0L,
                  private val causes: List<Long> = List(6) { 0L },
                  private val paced: Long = 0L,
                  private val families: List<Long> = List(8) { 0L },
                  private val udp: List<Long> = List(6) { 0L },
                  receive: List<Long> = List(9) { 0L }) {
    private val rxAll = receive + List((9-receive.size).coerceAtLeast(0)) { 0L }
    init { require(receive.size in listOf(5,9) && udp.size == 6 && families.size == 8 && causes.size == 6 && counts.size == 15 && quick.size == 9 && setup.size == 9) }
    fun signals(start: MediaPhases, elapsedMs: Long, forced: Boolean): TrialSignals =
        TrialSignals.measure(families.indices.map { families[it]-start.families[it] },
            udp.indices.map { udp[it]-start.udp[it] },elapsedMs,forced)
    fun since(start: MediaPhases = MediaPhases()): String {
        val d = counts.indices.map { counts[it] - start.counts[it] }
        val q = quick.indices.map { quick[it] - start.quick[it] }
        val w = setup.indices.map { setup[it] - start.setup[it] }
        fun waits(i: Int) = w.subList(i, i + 3).joinToString(" / ")
        val c = causes.indices.map { causes[it] - start.causes[it] }
        val f = families.indices.map { families[it] - start.families[it] }
        fun family(i: Int) = "попыток ${f[i]} · ошибок ${f[i+1]} · таймаутов ${f[i+2]} · сеть недоступна ${f[i+3]}"
        val u = udp.indices.map { udp[it] - start.udp[it] }
        fun flow(i: Int) = "новых сеансов ${u[i]} · первых ответов ${u[i+1]} · ≥1 с ${u[i+2]}"
        if (u.any { it < 0 } || f.any { it < 0 }) return "Замеры адресов сброшены"
        if (paced < start.paced || c.any { it < 0 }) return "Замеры ошибок сброшены"
        if (early < start.early || w.any { it < 0 } || q.any { it < 0 } || d.any { it < 0 }) return "Замеры запуска сброшены"
        val rx = rxAll.indices.map { rxAll[it] - start.rxAll[it] }
        val count = rx.take(4).sum()
        val window = when {
            rx.any { it < 0 } || rx[4] > count -> "счётчики изменились, повторите замер"
            count == 0L -> "нет завершённых замеров"
            else -> "до 1 с / 1–<3 / 3–<5 / от 5 с · " + rx.take(4).joinToString(" / ") +
                "\nПауза между пакетами от 1 с · ${rx[4]} из $count" +
                (if (rx.drop(5).sum()==count) "\nUDP/443 до 64 КБ без интервалов ≥1 с · до 1 / 1–<3 / 3–<5 / от 5 с · " + rx.drop(5).joinToString(" / ") else "")
        }
        val familyNote = when {
            f[0] >= 8 && f[4] >= 6 && f[2] >= 3 && f[2]*4 >= f[0] && f[5] == 0L ->
                "\nВ этом замере есть таймауты TCP по IPv4. IPv6 без ошибок. Сохраните оба семейства в режиме «Авто»."
            f[4] >= 8 && f[0] >= 6 && f[5] >= 3 && f[5]*4 >= f[4] && f[1] == 0L ->
                "\nВ этом замере есть ошибки TCP по IPv6. IPv4 без ошибок. Проверьте маршрут IPv6."
            else -> ""
        }
        val merged = d.mapIndexed { i, n -> if (i >= 12) n + q[i-9] else n }
        fun buckets(i: Int) = if (merged[i]+merged[i+1]+merged[i+2] == 0L) "нет замеров"
            else "${merged[i]} / ${merged[i+1]} / ${merged[i+2]}"
        return "YouTube и Googlevideo TCP · ранних ответов для кэша ${early - start.early} · новых адресов ${d[0]} · повторных попаданий ${d[1]}" +
            "\nРезервных TCP-подключений начато ${d[2]} · использовано ${d[3]}" +
            "\nTCP/443 в VPN · данные ждали подключения (<1 / 1–<3 / ≥3 с) · подключено: ${waits(0)} · сбой: ${waits(3)} · отмена: ${waits(6)}" +
            "\nTCP/443 · отказ ${c[0]} · сброс/закрытие ${c[1]} · таймаут ОС ${c[2]} · сеть недоступна ${c[3]} · локальные ошибки ${c[4]} · прочие ${c[5]}" +
            "\nTCP/443 IPv4 · ${family(0)}\nTCP/443 IPv6 · ${family(4)}" + familyNote +
            "\nUDP/443 IPv4 · ${flow(0)}\nUDP/443 IPv6 · ${flow(3)}" +
            "\nСерии быстрых сбоев на одном адресе · пауз до 120 мс: ${paced-start.paced}" +
            "\nUDP · пропусков при перегрузке ${d[4]} · серий по 32 пакета ${d[5]}" +
            "\nGooglevideo TCP до 64 КБ (<0,5 / 0,5–<3 / ≥3 с): ${buckets(6)}" +
            "\nПосле паузы до 8 КБ (<1 / 1–<3 / ≥3 с) · Googlevideo TCP: ${buckets(9)} · UDP/443 всего: ${buckets(12)}" +
            "\nUDP/443 от первого пакета до 64 КБ · $window" +
            "\nБыстрый UDP · новых сеансов ${q[0]} · первых ответов ${q[7]} · ${q[8]/1024} КБ · возврат к SOCKS ${q[1]} · пропущено ${q[2]} · до отправки ≥10 мс ${q[6]}"
    }
}

data class RustStats(val split: Long=0, val skip: Long=0,
                     val bins: List<Long> = listOf(0L,0L,0L,0L)) {
    fun report(base: RustStats = RustStats()): String {
        if (split < base.split || skip < base.skip || bins.indices.any { bins[it] < base.bins[it] })
            return "Счётчики Rust и времени ответа сброшены"
        val ok = split-base.split
        val no = skip-base.skip
        val delta = bins.indices.map { bins[it]-base.bins[it] }
        val times = if (delta.sum()==0L) "нет ответов" else delta.joinToString(" / ")
        return "Rust TLS · вызовов ${ok+no} · разделено $ok · пропущено $no (весь VPN) · " + (if (ok+no==0L) "нет вызовов" else "разделено ${100L*ok/(ok+no)}%") + "\n" +
            "Googlevideo TCP · первый ответ после запроса (<250 / 250–499 / 500–999 / ≥1000 мс) · $times"
    }
}

fun webContext(bytes: Long, youtube: Boolean): String =
    if (bytes>0L && !youtube) "До проверки Googlevideo передал ${bytes/1024} КБ в этом сеансе. Веб-тест YouTube пройден не полностью. Это разные замеры."
    else "Веб-тест не проверяет воспроизведение и доставку сообщений."

fun shortTrial(video: String?): String =
    video.orEmpty().lineSequence().filter { it.startsWith("Тест ") || it.startsWith("Оценка видео ·") }
        .joinToString("\n").ifBlank { "Видео · нет замера в этом сеансе" }

data class MediaSnapshot(val opened: Long, val answers: Long, val slow: Long,
                         val bytes: Long, val caps: Long, val refused: Long = 0,
                         val dials: Long = 0, val failures: Long = 0, val late: Long = 0,
                         val bulk: Long = 0, val slowBulk: Long = 0, val buffered: Long = 0,
                         val udpBulk: Long = 0, val lateUdp: Long = 0,
                         val phases: MediaPhases = MediaPhases(), val rust: RustStats = RustStats()) {
    fun since(start: MediaSnapshot): String {
        if (opened < start.opened || answers < start.answers || bytes < start.bytes ||
            slow < start.slow || caps < start.caps || refused < start.refused ||
            dials < start.dials || failures < start.failures || late < start.late || bulk < start.bulk ||
            slowBulk < start.slowBulk || buffered < start.buffered || udpBulk < start.udpBulk || lateUdp < start.lateUdp) return "Счётчики перезапущены"
        return "Googlevideo TCP · новых ${opened-start.opened} · первых ответов ${answers-start.answers} · ≥1 с: ${slow-start.slow} · ${(bytes-start.bytes)/1024} КБ · лимит очереди (все сайты) ${caps-start.caps}\nVPN · локальных отказов UDP/443 за тест: ${refused-start.refused}" +
            "\nTCP/443 · завершённых попыток ${dials-start.dials} · ошибок ${failures-start.failures} · ≥1 с: ${late-start.late} · первых ответов в очереди (все порты) ${buffered-start.buffered}" +
            (if (Playback.unstable(dials-start.dials, failures-start.failures)) "\nМного ошибок TCP в VPN. Они могут относиться к другим сервисам." else "") +
            "\nПорог 64 КБ · Googlevideo TCP: ${bulk-start.bulk} (≥1 с: ${slowBulk-start.slowBulk}) · UDP/443 всего: ${udpBulk-start.udpBulk} (≥1 с: ${lateUdp-start.lateUdp})\n" + phases.since(start.phases) + "\n" + rust.report(start.rust)
    }
}

object VideoPolicy {
    fun replacements(ranked: List<String>, current: String, confirmed: String?,
                     slow: Set<String>, failed: Set<String>): List<String> =
        SessionPolicy.videoOrder(ranked, confirmed, slow, failed + current)
            .filterNot { it in slow }.distinct()
    fun label(id: String, slow: Set<String>, failed: Set<String>) = when (id) {
        in failed -> "Отклонён для видео · подключение сохранено до замены"
        in slow -> "Медленный запуск · можно подобрать замену"
        else -> ""
    }
}

// Comparisons are local to a connection and a complete set of playback options.
data class TrialRow(val mode: String, val id: String, val seconds: Int, val rating: Int,
                    val attempts: Long, val errors: Long, val bursts: Long, val delayed: Long) {
    fun encode() = listOf(mode,id,seconds,rating,attempts,errors,bursts,delayed).joinToString("|")
    companion object {
        const val SHORTS = 7
        const val SLOW_SHORTS = 8
        const val MIN_SECONDS = 15
        val labels = arrayOf("До 1 с, без остановок", "1–2 с, без остановок", "Задержка 3–5 с",
            "Дольше 5 с", "Задержка меняется", "Shorts постоянно зависают",
            "Не запускается или зависает", "Иногда подвисают Shorts", "Старт 3–5 с и зависают Shorts")
        fun decode(line: String): TrialRow? {
            val f = line.split('|')
            if (f.size != 8 || f[0].isBlank() || f[1].isBlank()) return null
            return runCatching {
                TrialRow(f[0], f[1], f[2].toInt(), f[3].toInt(), f[4].toLong(),
                    f[5].toLong(), f[6].toLong(), f[7].toLong())
            }.getOrNull()?.takeIf {
                it.seconds in 2..600 && it.rating in labels.indices &&
                    it.errors in 0L..it.attempts && it.delayed in 0L..it.bursts
            }
        }
        fun add(previous: String, row: TrialRow) =
            (listOf(row) + previous.lineSequence().mapNotNull { decode(it) }.take(19).toList())
                .joinToString("\n") { it.encode() }

        // The newest matching rating can clear a previous warning. No penalty for a
        // short sample, positive feedback, aggregate errors alone or passive usage.
        fun repeatedProblems(raw: String, mode: String): Set<String> =
            raw.lineSequence().mapNotNull { decode(it) }.filter { it.mode == mode }
                .groupBy { it.id }.filterValues { rows ->
                    rows.size >= 2 && rows.take(2).all {
                        it.seconds >= 30 && it.attempts >= 20 && it.errors >= (it.attempts+1)/2 &&
                            (it.rating in 2..6 || it.rating == SLOW_SHORTS)
                    }
                }.keys

        fun report(raw: String, mode: String, names: Map<String,String>): String {
            val rows = raw.lines().mapNotNull { decode(it) }.filter { it.mode == mode && it.id in names }
            if (rows.isEmpty()) return "Нет оценок для этого подключения и режима. Нажмите «Проверить видео», посмотрите несколько Shorts и выберите оценку."
            fun ratio(part: Long, total: Long) = if (total == 0L) "нет замеров" else "$part/$total"
            return rows.groupBy { it.id }.map { (id, all) ->
                val valid = all.filter { it.seconds >= MIN_SECONDS }
                val last = all.first()
                buildString {
                    appendLine(names[id])
                    appendLine("Последний · ${last.seconds} с · ${labels[last.rating]}")
                    if (valid.isNotEmpty()) {
                        appendLine("Запуск до 2 с без остановок · ${valid.count { it.rating <= 1 }}/${valid.size}")
                        appendLine("Подвисания Shorts · ${valid.count { it.rating == SHORTS || it.rating == 5 || it.rating == SLOW_SHORTS }}/${valid.size}")
                        appendLine("Ошибки TCP/443 · " + ratio(valid.sumOf { it.errors }, valid.sumOf { it.attempts }))
                        appendLine("UDP/443 до 64 КБ за ≥1 с · " + ratio(valid.sumOf { it.delayed }, valid.sumOf { it.bursts }))
                    }
                    if (valid.size < all.size) appendLine("Короче 15 с, вне сравнения · ${all.size - valid.size}")
                }.trim()
            }.joinToString("\n\n") + "\n\nСравниваются оценки от 15 с при одинаковых настройках. Сеть учитывает весь трафик VPN. Порог 64 КБ включает паузы и не измеряет время до первого кадра."
        }
    }
}

object ProfileGuard {
    fun hold(current: String, pinned: String?, candidate: String?) =
        pinned == current && candidate != null && current != candidate
    fun recent(old: String, key: String) = (listOf(key) + old.split(',').filter { it.isNotBlank() }).distinct()
}

object LocalSelection {
    fun key(kind: String, boot: String, handle: Long, dataSim: Int): String {
        val suffix = if (kind=="cell" && dataSim >= 0) "_sim$dataSim" else ""
        return "${kind}_${boot}_$handle$suffix"
    }

    fun order(eligible: List<String>, current: String, recent: List<String>): List<String> =
        (listOf(current)+recent+eligible).distinct().filter { it in eligible }

    fun sufficient(rows: List<Round>, focus: Focus): Boolean = rows.size == 3 && rows.all {
        it.matches(focus) && it.delayMs in 1L..1800L &&
            (focus != Focus.BALANCED || (it.youtube && it.telegram && it.links && it.discord)) &&
            (!(focus.videoPriority || focus == Focus.BALANCED) || it.page)
    }

    fun compact(report: String): String {
        val fields = listOf("Сервисы V2 ·","Сеть V2 ·","Рейтинг ·","Контроль V2 ·", "Семейства ·", "Выбор V2 ·", "Проверка V2 ·", "Перенос V2 ·", "Smart Zapret Host Android", "Подключение ·", "Сеанс VPN ",
            "IP в VPN ·", "Rust TLS ·", "Googlevideo TCP · соединений", "UDP/443 · первых",
            "TCP/443 IPv4 ·", "TCP/443 IPv6 ·", "UDP/443 до 64 КБ без", "Тест ", "Оценка видео",
            "YouTube · HTTPS ·", "Telegram · HTTPS ·", "Discord:", "Ответ HTTPS:", "Успешные проверки:",
            "До проверки Googlevideo")
        return report.lineSequence().filter { line -> fields.any { line.startsWith(it) } }
            .distinct().joinToString("\n")
    }
}

internal object TunePolicy {
    fun stall(bytes:Int,idle:Long) = bytes in 16384..20480 && idle>=3000L
    fun score(r:Rating):Int = if(r.passed<2)0 else
        (r.passed*25 + 25 - (r.median.coerceIn(0L,5000L)/200L).toInt()).coerceIn(0,100)
    fun keep(active:Int, candidate:Int) = active>0 && candidate<active+8
}

internal object NetworkReview {
    fun state(passed:Int, total:Int, skipped:Boolean=false):String = when {
        skipped -> "пропущен"
        total==0 -> "нет замера"
        passed==0 -> "нет ответа 0/$total"
        passed<total -> "частично $passed/$total"
        else -> "OK $passed/$total"
    }
    fun families(host:String, v4:List<Boolean>, v6:List<Boolean>, only4:Boolean):String {
        val a=v4.count { it }; val b=v6.count { it }
        val warning=when {
            only4 || v4.isEmpty() || v6.isEmpty() -> ""
            a==0 && b>0 -> " · отвечает только IPv6"
            b==0 && a>0 -> " · отвечает только IPv4"
            else -> ""
        }
        return "Семейства · $host · IPv4 "+state(a,v4.size)+" · IPv6 "+state(b,v6.size,only4)+warning
    }
    fun candidate(active:String, saved:String?, explicit:Boolean, eligible:List<String>):String =
        if(!explicit && saved!=null && saved in eligible) saved else active
    fun fresh(now:Long, at:Long):Boolean = at>0L && now-at in 0L..604800000L
}

// A direct download is evidence about the original route, never an entry ticket to AutoTune.
internal class ControlPool(private val endpoints: List<String>, quick: Boolean) {
    companion object { const val SIZE = 262144 }
    var direct: String? = null
        private set
    var through: String? = null
        private set
    var directBytes = 0
        private set
    var profileBytes = 0
        private set
    private val cap = (if(quick) 5 else 16) * SIZE
    fun room() = cap - profileBytes >= SIZE
    fun charge(isDirect:Boolean, n:Int) {
        require(n>=0)
        if(isDirect)directBytes+=n else profileBytes+=n
    }
    fun baseline(test:(String)->Boolean) {
        direct=endpoints.firstOrNull(test)
    }
    // A reference that worked directly must still work. Otherwise choose the first
    // complete transfer through an eligible profile and keep it for fair comparisons.
    fun confirm(tls:Boolean, live:()->Boolean, test:(String)->Boolean):Boolean {
        if(!tls || !live() || !room())return false
        val fixed=direct?:through
        val urls=if(fixed!=null) listOf(fixed) else endpoints
        for(url in urls){
            if(!live() || !room())return false
            if(test(url) && live()){
                through=url
                return true
            }
        }
        return false
    }
}

internal data class PathProof(val passed:Int, val total:Int, val at64:Int, val at256:Int) {
    val complete get() = at64>=0 && at256>=at64
}

internal object Score40 {
    fun services(focus:Focus, rows:List<Round>):List<Pair<String,Int>> {
        val out=mutableListOf<Pair<String,Int>>()
        if(focus.videoPriority || focus==Focus.BALANCED)out.add("YT" to rows.count{it.youtube})
        if(focus!=Focus.CHAT){
            out.add("TG Web" to rows.count{it.telegram})
            out.add("t.me" to rows.count{it.links})
        }
        if(focus==Focus.CHAT || focus==Focus.BALANCED)out.add("Discord" to rows.count{it.discord})
        return out
    }
    fun rate(focus:Focus,rows:List<Round>,proof:PathProof?,grade:Int?,slow:Boolean):Int {
        if(rows.isEmpty())return 0
        val stats=services(focus,rows)
        val weights=stats.map { (name,_) -> when {
            focus==Focus.VIDEO && name=="YT" -> 8
            focus==Focus.JOINT && name=="YT" -> 2
            focus==Focus.BALANCED && (name=="YT" || name=="Discord") -> 2
            else -> 1
        } }
        val coverage=stats.indices.sumOf { weights[it]*stats[it].second }.toDouble()/(weights.sum()*3)
        val successes=rows.filter{it.matches(focus)}
        val stability=10.0*successes.size/3
        val latency=if(successes.isEmpty())0.0 else {
            val delays=successes.map { it.delayMs.coerceIn(0L,4000L) }.sorted()
            10.0*(1.0-(delays[delays.size/2]+delays.last())/8000.0)
        }
        val path=if(proof==null || proof.total<=0)0.0 else 10.0*proof.passed/proof.total
        val speed=if(proof==null || !proof.complete)0.0 else
            5.0*(1.0-proof.at64.coerceIn(0,2000)/2000.0)+5.0*(1.0-proof.at256.coerceIn(0,4000)/4000.0)
        val video=if(!focus.videoPriority && focus!=Focus.BALANCED)0 else when{
            slow -> -10
            grade==0 -> 3
            grade==1 -> 1
            else -> 0
        }
        return Math.round(60.0*coverage+stability+latency+path+speed+video).toInt().coerceIn(0,100)
    }
    fun manual(directWorked:Boolean,tls:Boolean,missing:Boolean,unsafe:Boolean) =
        !directWorked && tls && missing && !unsafe
}

internal object Service41 {
    fun stable(focus:Focus, rows:List<Round>) =
        Score40.services(focus,rows).filter { it.second>=2 }.map { it.first }
    fun board(focus:Focus, history:Map<String,List<Round>>):List<String> =
        Score40.services(focus,emptyList()).map { (name,_) ->
            val results=history.mapNotNull { (label,rows) ->
                val hits=Score40.services(focus,rows).first { it.first==name }.second
                if(hits==0)null else Triple(label,hits,rows.size)
            }.sortedWith(compareByDescending<Triple<String,Int,Int>> { it.second>=2 }
                .thenByDescending { it.second.toDouble()/it.third }.thenByDescending { it.second })
            "Сервисы V2 · $name · "+results.joinToString(" · ") { (label,hits,n) ->
                "$label $hits/$n"
            }.ifEmpty { if(history.values.all { it.isEmpty() })"нет замеров" else "нет успешных веб-проверок" }
        }
    fun quorum(focus:Focus,rows:List<Round>) = rows.size==3 &&
        Rating.ranked(focus,listOf(Rating.evaluate("",focus,rows))).isNotEmpty()
}

internal object Trial42 {
    // This only enables an explicit manual choice, never the confirmed ranking.
    fun video(focus:Focus, rows:List<Round>, tls:Boolean, control:Boolean, blocked:Boolean) =
        focus==Focus.BALANCED && rows.size==3 && rows.all { it.youtube } &&
        tls && control && !blocked

    fun unreachable(status:String, bytes:Int) = bytes==0 &&
        status in setOf("TIMEOUT","ConnectException","SocketException","NoRouteToHostException")
}

// A43. Only compact counters are persisted, never the source report.
internal data class Check43(val date:String,val network:String,val mode:String,val profile:String,
    val replies:Int,val ok:Int,val other:Int,val median:Long,val pss:Long) {
    fun encode()=listOf(date,network,mode,profile,replies,ok,other,median,pss).joinToString("|")
    fun title()="$date · "+network.substringBefore('_')+" · $profile"
    fun brief()="HTTPS $replies/12 · успешно $ok · 404/405 $other · без ответа ${12-replies}"+
        (if(median>=0)"\nМедиана успешных запросов $median мс" else "")+
        (if(pss>0)"\nПамять процесса (PSS) $pss МиБ" else "")
    fun diff(old:Check43):String {
        if(network!=old.network || mode!=old.mode || profile!=old.profile)return "Условия различаются"
        fun signed(value:Long)=if(value>0)"+$value" else value.toString()
        return "Сравнение с "+old.date+"\nУспешные проверки "+signed((ok-old.ok).toLong())+
            " · ответы "+signed((replies-old.replies).toLong())+
            (if(median>=0 && old.median>=0)"\nМедиана "+signed(median-old.median)+" мс" else "")+
            (if(pss>0 && old.pss>0)" · PSS "+signed(pss-old.pss)+" МиБ" else "")
    }
    companion object {
        fun medianOf(ms:List<Long>):Long {
            if(ms.isEmpty())return -1
            val v=ms.sorted()
            return (v[(v.size-1)/2]+v[v.size/2])/2
        }
        fun decode(line:String):Check43? = runCatching {
            val a=line.split('|')
            require(a.size==9)
            Check43(a[0],a[1],a[2],a[3],a[4].toInt(),a[5].toInt(),a[6].toInt(),a[7].toLong(),a[8].toLong()).also {
                require(it.replies in 0..12 && it.ok in 0..it.replies && it.other in 0..it.replies-it.ok)
            }
        }.getOrNull()
        fun previous(text:String):Pair<Int,Int>? {
            val data=text.trim().replace("\r","")
            if(data.length>100000 || data.lines().count{it.startsWith("Ответ HTTPS: ")}!=1)return null
            val m=Regex("""(?m)^Ответ HTTPS: (\d{1,2}) из 12\nУспешные проверки: (\d{1,2}) из 12(?: ·|$)""").find(data) ?:return null
            val r=m.groupValues[1].toInt()
            val n=m.groupValues[2].toInt()
            return if(r<=12 && n<=r)r to n else null
        }
    }
}
