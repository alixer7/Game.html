package com.aura.core.assistant.nlu

import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile

/** Result of understanding one utterance; compound commands yield several intents in order. */
data class Understanding(val text: String, val lang: Lang, val intents: List<Intent>) {
    val single: Intent get() = intents.first()
    val understood: Boolean get() = intents.none { it is Intent.Unknown }
}

/**
 * Deterministic English/Arabic command understanding. Runs fully on-device; an external model is
 * only consulted (with consent) for utterances this parser marks as [Intent.Unknown].
 */
class IntentParser {

    fun parse(text: String): Understanding {
        val lang = Lang.detect(text)
        val norm = stripPreface(TextNormalizer.normalize(text))
        val parts = splitCompound(norm)
        var intents = parts.map { parseOne(it) }
        // A split that produced an unknown fragment is probably not a real compound command.
        if (intents.size > 1 && intents.any { it is Intent.Unknown }) intents = listOf(parseOne(norm))
        return Understanding(text, lang, intents.ifEmpty { listOf(Intent.Unknown(text)) }.map { restoreOriginal(it, text) })
    }

    /** Message bodies are matched on normalised text but must be sent exactly as the user said them. */
    private fun restoreOriginal(intent: Intent, original: String): Intent =
        if (intent is Intent.Message && intent.body != null) intent.copy(body = TextNormalizer.recoverOriginal(intent.body, original)) else intent

    // ---------------------------------------------------------------------------------------- //

    private val prefaceEn = Regex("^(?:(?:hey|hi|ok|okay)\\s+)?(?:luma\\s*)?(?:please\\s+|can you\\s+|could you\\s+|would you\\s+|will you\\s+|i want to\\s+|i'd like to\\s+|i would like to\\s+|i need to\\s+|let's\\s+|lets\\s+)*")
    private val prefaceAr = Regex("^(?:(?:يا|هاي)\\s+)?(?:لوما\\s*)?(?:من فضلك\\s+|لو سمحت\\s+|ممكن\\s+|اريد ان\\s+|اريد\\s+|ابغي\\s+|بدي\\s+|عايز\\s+|حابب\\s+)*")
    private val trailing = Regex("\\s+(?:please|for me|now|right now|لو سمحت|من فضلك|الان|هلا|هلق)$")

    private fun stripPreface(s: String): String {
        var t = s.replace(prefaceEn, "").replace(prefaceAr, "")
        repeat(2) { t = t.replace(trailing, "") }
        return t.trim().ifEmpty { s }
    }

    private val splitter = Regex("\\s*(?:,?\\s+and then\\s+|,?\\s+then\\s+|,\\s*then\\s+|\\s+after that\\s+|\\s+ثم\\s+|\\s+وبعدين\\s+|\\s+وبعدها\\s+|\\s+بعد ذلك\\s+)\\s*")
    private val commandVerbs = Regex("^(?:open|launch|start|call|text|message|send|set|turn|show|find|close|play|switch|change|lock|take|افتح|شغل|اتصل|ارسل|اضبط|اطفي|اغلق|ابحث|غير|اقفل|خذ)(?=\\s|$)")

    private fun splitCompound(s: String): List<String> {
        val parts = s.split(splitter).filter { it.isNotBlank() }.toMutableList()
        // "open camera and turn on the flashlight": split on "and"/"و" only before another command verb.
        val out = ArrayList<String>()
        for (p in parts) {
            val m = Regex("\\s+(?:and|و)\\s+(?=\\S)").findAll(p).firstOrNull { commandVerbs.containsMatchIn(p.substring(it.range.last + 1)) }
            if (m != null) {
                out += p.substring(0, m.range.first).trim()
                out += p.substring(m.range.last + 1).trim()
            } else out += p
        }
        return out
    }

    private fun parseOne(s: String): Intent {
        for (rule in rules) rule(s)?.let { return it }
        return Intent.Unknown(s)
    }

    private fun m(regex: String, s: String): MatchResult? = Regex(regex).find(s)

    private val rules: List<(String) -> Intent?> = listOf(
        { s -> if (m("^(?:cancel|stop|never ?mind|forget it|abort|الغاء|الغي|توقف|وقف|انس الامر|خلاص|بلاش)$", s) != null) Intent.Cancel else null },
        { s -> if (m("^(?:yes|yeah|yep|yup|sure|ok|okay|confirm|do it|go ahead|send it|نعم|ايوه|ايوا|اي|اكيد|موافق|تمام|حسنا|نفذ|طيب|ارسلها)$", s) != null) Intent.Confirm else null },
        { s -> if (m("^(?:no|nope|nah|don't|do not|no thanks|لا|كلا|لا شكرا|لا تفعل)$", s) != null) Intent.Deny else null },
        { s -> if (m("^(?:undo|undo (?:that|it)|revert(?: that| it)?|put it back|change it back|تراجع|تراجعي|ارجعه|رجعه|رجعها|ارجع (?:زي|كما) ما كان|رجع (?:زي|كما) ما كان|الغ التغيير)$", s) != null) Intent.Undo else null },
        { s -> if (m("^(?:hi|hello|hey|yo|good (?:morning|afternoon|evening)|greetings|مرحبا|اهلا|اهلين|هلا|السلام عليكم|سلام|صباح الخير|مساء الخير|هاي)(?: there| luma| لوما)?$", s) != null) Intent.Greeting else null },
        { s -> if (m("^(?:thanks|thank you|thx|cheers|great thanks|شكرا|مشكور|مشكوره|يعطيك العافيه|تسلم|تسلمي)", s) != null) Intent.Thanks else null },
        { s -> if (m("^(?:bye|goodbye|see you|good night|later|مع السلامه|باي|وداعا|تصبح علي خير|تصبحين علي خير)", s) != null) Intent.Goodbye else null },
        { s -> if (m("(?:what can you do|what do you do|^help$|how do you work|what are your skills|ماذا تستطيع|ماذا يمكنك|شو بتقدر|ايش تقدر|^مساعده$|كيف استخدمك)", s) != null) Intent.Help else null },
        { s -> if (m("(?:who are you|what are you|what's your name|what is your name|^your name|من انت|مين انت|ما اسمك|شو اسمك)", s) != null) Intent.WhoAreYou else null },
        { s -> if (m("(?:what time is it|what's the time|what is the time|current time|^time$|time now|كم الساعه|ما الوقت|الوقت الان|الساعه كم)", s) != null) Intent.TimeNow else null },
        { s -> if (m("(?:what's the date|what is the date|what day is it|today's date|date today|^date$|ما التاريخ|تاريخ اليوم|اي يوم اليوم|ما هو اليوم|شو التاريخ)", s) != null) Intent.DateToday else null },
        ::destinationExact,
        ::timer,
        ::alarm,
        ::message,
        ::call,
        ::findContact,
        ::closeApp,
        ::deleteFiles,
        ::theme,
        ::performance,
        ::cleanup,
        ::status,
        ::tool,
        ::panel,
        ::findFiles,
        ::search,
        ::open,
    )

    // ---- Slots ------------------------------------------------------------------------------ //

    internal fun duration(s: String): Int? {
        val toks = s.split(' ')
        var total = 0.0
        var found = false
        var lastUnit = 0.0
        var i = 0
        while (i < toks.size) {
            val t = toks[i]
            when {
                t == "half" && toks.getOrNull(i + 1) in setOf("an", "a") && toks.getOrNull(i + 2)?.startsWith("hour") == true -> { total += 1800; found = true; i += 3; continue }
                t == "quarter" && toks.getOrNull(i + 2)?.startsWith("hour") == true -> { total += 900; found = true; i += 3; continue }
                t == "ربع" && toks.getOrNull(i + 1) == "ساعه" -> { total += 900; found = true; i += 2; continue }
                (t == "نص" || t == "نصف") && toks.getOrNull(i + 1) == "ساعه" -> { total += 1800; found = true; i += 2; continue }
                t == "دقيقتين" -> { total += 120; found = true; i++; continue }
                t == "ساعتين" -> { total += 7200; found = true; i++; continue }
                t == "and" && toks.getOrNull(i + 1) == "a" && toks.getOrNull(i + 2) == "half" -> { total += lastUnit / 2; i += 3; continue }
                (t == "ونص" || t == "ونصف") && found -> { total += lastUnit / 2; i++; continue }
            }
            val unitOnly = unit(t)
            if (unitOnly != null && (t == "دقيقه" || t == "ساعه" || t == "ثانيه") && (i == 0 || Numbers.token(toks[i - 1]) == null)) {
                total += unitOnly; lastUnit = unitOnly; found = true; i++; continue
            }
            val n = Numbers.parse(toks, i)
            if (n != null) {
                val (value, used) = n
                // Allow "5min" style tokens and units after the number.
                val u = unit(toks.getOrNull(i + used) ?: "")
                if (u != null) {
                    total += value * u
                    lastUnit = u
                    found = true
                    i += used + 1
                    continue
                }
            }
            Regex("^(\\d+(?:\\.\\d+)?)(s|sec|secs|m|min|mins|h|hr|hrs)$").find(t)?.let { r ->
                total += r.groupValues[1].toDouble() * (unit(r.groupValues[2]) ?: 1.0)
                found = true
            }
            i++
        }
        return if (found && total > 0) total.toInt() else null
    }

    private fun unit(t: String): Double? = when (t) {
        "s", "sec", "secs", "second", "seconds", "ثانيه", "ثواني", "ثانيتين" -> 1.0
        "m", "min", "mins", "minute", "minutes", "دقيقه", "دقايق" -> 60.0
        "h", "hr", "hrs", "hour", "hours", "ساعه", "ساعات" -> 3600.0
        else -> null
    }

    private val arHours = mapOf(
        "الواحده" to 1, "الثانيه" to 2, "الثالثه" to 3, "الرابعه" to 4, "الخامسه" to 5, "السادسه" to 6,
        "السابعه" to 7, "الثامنه" to 8, "التاسعه" to 9, "العاشره" to 10, "الحاديه عشر" to 11, "الثانيه عشر" to 12,
    )

    /** Parses a time of day; returns (hour 0..23, minute). */
    internal fun timeOfDay(raw: String): Pair<Int, Int>? {
        val s = " $raw "
        var hour: Int? = null
        var minute = 0
        Regex("(\\d{1,2})[:.](\\d{2})").find(s)?.let { hour = it.groupValues[1].toInt(); minute = it.groupValues[2].toInt() }
        if (hour == null) Regex("\\b(\\d{1,2})\\s*(am|pm|a\\.m|p\\.m)\\b").find(s)?.let { hour = it.groupValues[1].toInt() }
        if (hour == null) Regex("\\b(\\d{1,2})\\s+(\\d{2})\\b").find(s)?.let { hour = it.groupValues[1].toInt(); minute = it.groupValues[2].toInt() }
        if (hour == null) Regex("(?:at|الساعه|ساعه)\\s+(\\d{1,2})\\b").find(s)?.let { hour = it.groupValues[1].toInt() }
        if (hour == null) for ((k, v) in arHours.entries.sortedByDescending { it.key.length }) if (s.contains(k)) { hour = v; break }
        if (hour == null) {
            // Spoken English: "seven thirty", "six".
            val toks = raw.split(' ')
            for (i in toks.indices) {
                val v = Numbers.token(toks[i])?.toInt() ?: continue
                if (v in 1..12 && toks[i] !in setOf("a", "an")) {
                    hour = v
                    val next = toks.getOrNull(i + 1)?.let { Numbers.parse(toks, i + 1) }
                    if (next != null && next.first.toInt() in 0..59) minute = next.first.toInt()
                    break
                }
            }
        }
        if (Regex("\\bnoon\\b|الظهر$").containsMatchIn(raw) && hour == null) hour = 12
        if (Regex("\\bmidnight\\b|منتصف الليل").containsMatchIn(raw) && hour == null) hour = 0
        var h = hour ?: return null
        if (s.contains(" ونص") || s.contains(" والنصف") || s.contains("half past")) minute = 30
        if (s.contains(" وربع") || s.contains("quarter past")) minute = 15
        if (s.contains(" الا ربع") || s.contains("quarter to")) { minute = 45; h = (h + 11) % 12 }
        val pm = Regex("\\b(pm|p\\.m|tonight|evening|afternoon)\\b|مساء|بالليل|العصر|المغرب|الليل").containsMatchIn(raw)
        val am = Regex("\\b(am|a\\.m|morning)\\b|صباحا|الصبح|الفجر|صباح").containsMatchIn(raw)
        if (pm && h in 1..11) h += 12
        if (am && h == 12) h = 0
        if (h !in 0..23 || minute !in 0..59) return null
        return h to minute
    }

    internal fun fileKind(s: String): FileKind? = when {
        Regex("\\b(photos?|pictures?|pics|images?|screenshots?|selfies?)\\b|صور|صوره|الصور|لقطات").containsMatchIn(s) -> FileKind.Image
        Regex("\\b(videos?|clips?|movies?|recordings?)\\b|فيديو|فيديوهات|مقاطع|المقاطع").containsMatchIn(s) -> FileKind.Video
        Regex("\\b(songs?|music|audio|voice notes?|mp3s?|podcasts?)\\b|اغاني|اغنيه|موسيقي|صوتيات|تسجيلات صوتيه").containsMatchIn(s) -> FileKind.Audio
        Regex("\\b(documents?|docs?|pdfs?|spreadsheets?|presentations?|word files?|text files?)\\b|مستند|مستندات|ملفات pdf|pdf").containsMatchIn(s) -> FileKind.Document
        Regex("\\b(zips?|archives?|rar|compressed)\\b|مضغوط|ارشيف").containsMatchIn(s) -> FileKind.Archive
        Regex("\\bapks?\\b|حزم التثبيت").containsMatchIn(s) -> FileKind.Apk
        Regex("\\bdownloads?\\b|التنزيلات|التحميلات|المحملات").containsMatchIn(s) -> FileKind.Download
        Regex("\\bfiles?\\b|ملف|ملفات|الملفات").containsMatchIn(s) -> FileKind.Any
        else -> null
    }

    internal fun timeRange(s: String): TimeRange? = when {
        Regex("\\btoday\\b|اليوم").containsMatchIn(s) -> TimeRange.Today
        Regex("\\byesterday\\b|امس|البارحه").containsMatchIn(s) -> TimeRange.Yesterday
        Regex("\\blast week\\b|الاسبوع الماضي").containsMatchIn(s) -> TimeRange.LastWeek
        Regex("\\bthis week\\b|هذا الاسبوع").containsMatchIn(s) -> TimeRange.ThisWeek
        Regex("\\bthis month\\b|هذا الشهر").containsMatchIn(s) -> TimeRange.ThisMonth
        Regex("\\brecent(ly)?\\b|\\blatest\\b|الاخيره|الحديثه|موخرا").containsMatchIn(s) -> TimeRange.Recent
        else -> null
    }

    /** Screenshots are images whose names start with "Screenshot" on Android; keep that filter. */
    private fun screenshotQuery(s: String): String? =
        if (Regex("\\bscreen ?shots?\\b|لقطات|لقطه شاشه|لقطات الشاشه|سكرين ?شوت").containsMatchIn(s)) "screenshot" else null

    private fun nameQuery(s: String): String? =
        Regex("(?:named|called|titled|with the name|اسمه|اسمها|بعنوان|باسم)\\s+(.+)$").find(s)?.groupValues?.get(1)?.trim()

    // ---- Rules ------------------------------------------------------------------------------- //

    private fun timer(s: String): Intent? {
        if (!Regex("\\b(timer|countdown)\\b|موقت|عداد تنازلي|^عداد").containsMatchIn(s)) return null
        val secs = duration(s) ?: return null
        return Intent.Timer(secs)
    }

    private fun alarm(s: String): Intent? {
        if (!Regex("\\balarm\\b|wake me|منبه|صحيني|ايقظني|نبهني الساعه|فيقني").containsMatchIn(s)) return null
        val (h, mi) = timeOfDay(s.replace(Regex("^.*?(?:alarm|wake me(?: up)?|منبه|صحيني|ايقظني|نبهني|فيقني)\\s*(?:for|at|on)?\\s*"), "")) ?: timeOfDay(s) ?: return null
        return Intent.Alarm(h, mi)
    }

    private fun message(s: String): Intent? {
        m("^(?:send )?(?:a )?(?:text|message|sms|msg)(?: to)?\\s+(\\S+(?:\\s+\\S+)?)\\s+(?:saying|that says|that|telling (?:him|her|them)|and say|to say)\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[2]) }
        m("^(?:text|message|sms)\\s+(.+?)(?:\\s*:\\s*(.+))?$", s)?.let { return Intent.Message(it.groupValues[1].trim(), it.groupValues[2].ifBlank { null }) }
        m("^send (?:a )?(?:text|message|sms)(?: to)?\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1].trim(), null) }
        m("^(?:ارسل|ابعث|ابعت|اكتب)\\s+(?:رساله|مسج)?\\s*(?:الي|ل)\\s*(\\S+)(?:\\s+(?:تقول|يقول|قل|قل له|قل لها|مفادها|ان|انه|انها|:)\\s*(.+))?$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[2].ifBlank { null }) }
        m("^(?:ارسل|ابعث|ابعت)\\s+(?:رساله|مسج)?\\s*(ل\\S+)(?:\\s+(.+))?$", s)?.let { return Intent.Message(it.groupValues[1].removePrefix("ل"), it.groupValues[2].ifBlank { null }) }
        m("^(?:رساله|مسج)\\s+(?:الي|ل)\\s*(\\S+)(?:\\s+(.+))?$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[2].ifBlank { null }) }
        return null
    }

    private fun call(s: String): Intent? {
        m("^(?:call|phone|dial|ring(?: up)?|video call|give)\\s+(?:a call to\\s+)?(.+?)(?:\\s+(?:a call|up))?$", s)?.let {
            val who = it.groupValues[1].removePrefix("to ").trim()
            if (who.isNotEmpty()) return Intent.Call(who)
        }
        m("^(?:اتصل|كلم|رن|دق|اتصال)\\s+(?:(?:علي|مع|ب)\\s+)?(.+)$", s)?.let { return Intent.Call(it.groupValues[1].trim()) }
        return null
    }

    private fun findContact(s: String): Intent? {
        m("^(?:find|show|search for|look up|lookup|get)\\s+(?:the\\s+)?(?:contact|number of|phone number (?:of|for)|number for|contact info for)\\s+(.+)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
        m("^(?:what's|what is)\\s+(.+?)'s\\s+(?:number|phone number|phone)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
        m("^(?:رقم|جهه اتصال|ابحث عن جهه اتصال|اعرض رقم|ما رقم|شو رقم)\\s+(.+)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
        return null
    }

    private fun closeApp(s: String): Intent? {
        m("^(?:force stop|force close|force quit|kill)\\s+(?:the\\s+)?(.+?)(?:\\s+app)?$", s)?.let { return Intent.CloseApp(it.groupValues[1], force = true) }
        m("^(?:close|quit|exit|end|stop)\\s+(?:the\\s+)?(.+?)(?:\\s+app)?$", s)?.let {
            val q = it.groupValues[1]
            if (q !in setOf("it", "this", "timer", "the timer", "music")) return Intent.CloseApp(q, force = false)
        }
        m("^(?:ايقاف اجباري|ايقاف قسري|اجبار ايقاف)\\s+(?:ل|لتطبيق)?\\s*(.+)$", s)?.let { return Intent.CloseApp(it.groupValues[1], force = true) }
        m("^(?:اغلق|سكر|اقفل|اوقف)\\s+(?:تطبيق\\s+)?(.+)$", s)?.let {
            val q = it.groupValues[1]
            if (q !in setOf("الشاشه", "الهاتف", "الجوال")) return Intent.CloseApp(q, force = false)
        }
        return null
    }

    private fun deleteFiles(s: String): Intent? {
        val mm = m("^(?:delete|remove|erase|trash|clear)\\s+(.+)$", s) ?: m("^(?:احذف|امسح|ازل|شيل)\\s+(.+)$", s) ?: return null
        val rest = mm.groupValues[1]
        val kind = fileKind(rest) ?: return null
        return Intent.DeleteFiles(nameQuery(rest) ?: screenshotQuery(rest), kind, timeRange(rest))
    }

    private val themeWords = "theme|look|style|skin|ثيم|الثيم|السمه|سمه|المظهر|الشكل"

    private fun theme(s: String): Intent? {
        if (Regex("\\b(dark mode|night mode)\\b|الوضع الداكن|الوضع الليلي|الوضع المظلم").containsMatchIn(s)) return Intent.DarkMode(!Regex("\\b(off|disable)\\b|اطفي|الغي|اوقف").containsMatchIn(s))
        if (Regex("\\blight mode\\b|الوضع الفاتح|الوضع النهاري").containsMatchIn(s)) return Intent.DarkMode(false)
        m("^(?:switch|change|set|apply|use|try)\\s+(?:the\\s+|my\\s+)?(?:$themeWords)\\s+(?:to\\s+)?(.+?)(?:\\s+(?:$themeWords))?$", s)?.let { return Intent.Theme(it.groupValues[1]) }
        m("^(?:switch|change|go)\\s+to\\s+(?:the\\s+)?(.+?)\\s+(?:$themeWords)$", s)?.let { return Intent.Theme(it.groupValues[1]) }
        m("^(?:apply|use)\\s+(?:the\\s+)?(.+?)\\s+(?:$themeWords)$", s)?.let { return Intent.Theme(it.groupValues[1]) }
        m("^(?:غير|بدل|طبق|استخدم|حول)\\s+(?:$themeWords)\\s+(?:الي|ل)?\\s*(.+)$", s)?.let { return Intent.Theme(it.groupValues[1]) }
        m("^(?:طبق|استخدم)\\s+(?:$themeWords)?\\s*(.+)$", s)?.takeIf { Regex(themeWords).containsMatchIn(s) }?.let { return Intent.Theme(it.groupValues[1]) }
        return null
    }

    private fun performance(s: String): Intent? {
        if (!Regex("\\b(mode|profile|performance)\\b|وضع|نمط|الاداء").containsMatchIn(s)) return null
        return when {
            Regex("\\b(economy|battery saver|power saving|eco|saver)\\b|توفير|اقتصادي").containsMatchIn(s) -> Intent.Performance(PerformanceProfile.Economy)
            Regex("\\b(ultra|max(imum)?|high performance|gaming)\\b|اقصي|الترا|عالي").containsMatchIn(s) -> Intent.Performance(PerformanceProfile.Ultra)
            Regex("\\b(balanced|normal|default)\\b|متوازن|عادي").containsMatchIn(s) -> Intent.Performance(PerformanceProfile.Balanced)
            else -> null
        }
    }

    private fun cleanup(s: String): Intent? =
        if (Regex("\\b(clean ?up|free (?:up )?(?:some )?space|declutter|junk files|clear (?:the )?cache|storage cleanup)\\b|تنظيف|نظف|وفر مساحه|حرر مساحه|امسح الكاش|الملفات غير الضروريه").containsMatchIn(s)) Intent.Cleanup else null

    private fun status(s: String): Intent? {
        val question = Regex("^(?:how|what|is|are|check|show|tell|my|whats|what's|status|كم|ما|ماهي|ما هي|كيف|هل|افحص|اعرض|حاله|وضع)|\\?$|^(?:battery|storage|memory|ram|temperature|cpu|البطاريه|الذاكره|المساحه|التخزين|الحراره)$").containsMatchIn(s)
        if (!question) return null
        return when {
            Regex("\\b(battery|charge|charging|power left)\\b|البطاريه|بطاريه|الشحن|شحن").containsMatchIn(s) -> Intent.Status(StatusTopic.Battery)
            Regex("\\b(memory|ram)\\b|الذاكره|الرام").containsMatchIn(s) -> Intent.Status(StatusTopic.Memory)
            Regex("\\b(storage|space|disk)\\b|المساحه|التخزين|مساحه").containsMatchIn(s) -> Intent.Status(StatusTopic.Storage)
            Regex("\\b(temperature|hot|overheat(ing)?|heat|warm|thermal)\\b|الحراره|حراره|سخن|ساخن|حار|سخونه").containsMatchIn(s) -> Intent.Status(StatusTopic.Temperature)
            Regex("\\b(network|data usage|internet|connection|wifi speed)\\b|الشبكه|الانترنت|البيانات").containsMatchIn(s) -> Intent.Status(StatusTopic.Network)
            Regex("\\b(cpu|processor)\\b|المعالج").containsMatchIn(s) -> Intent.Status(StatusTopic.Cpu)
            Regex("\\b(phone|device|system|everything)\\b|الجهاز|الهاتف|الجوال|النظام").containsMatchIn(s) -> Intent.Status(StatusTopic.Overview)
            else -> null
        }
    }

    private fun onOff(s: String): Boolean? = when {
        Regex("\\b(off|disable|deactivate|stop)\\b|اطفي|طفي|اغلق|سكر|الغي|اوقف|عطل").containsMatchIn(s) -> false
        Regex("\\b(on|enable|activate|start)\\b|شغل|افتح|فعل|ولع").containsMatchIn(s) -> true
        else -> null
    }

    private fun tool(s: String): Intent? {
        val t: QuickToolId = when {
            Regex("\\b(flashlight|torch|flash light)\\b|الكشاف|كشاف|المصباح|مصباح|الفلاش|فلاش|الضوء").containsMatchIn(s) -> QuickToolId.Flashlight
            Regex("\\block (?:the )?(?:screen|phone|device)\\b|^lock$|قفل الشاشه|اقفل الشاشه|اقفل الجوال|قفل الهاتف").containsMatchIn(s) -> QuickToolId.LockScreen
            Regex("\\b(screenshot|screen shot|screen capture)\\b|لقطه شاشه|سكرين شوت|صوره للشاشه").containsMatchIn(s) -> QuickToolId.Screenshot
            Regex("\\b(recent apps|recents|overview|app switcher)\\b|التطبيقات الاخيره|التطبيقات الحديثه").containsMatchIn(s) -> QuickToolId.Recents
            Regex("\\bsplit ?screen\\b|تقسيم الشاشه").containsMatchIn(s) -> QuickToolId.SplitScreen
            Regex("\\bquick settings\\b|الاعدادات السريعه").containsMatchIn(s) -> QuickToolId.QuickSettingsShade
            Regex("\\b(notification shade|notification panel|pull down notifications)\\b|لوحه الاشعارات|شريط الاشعارات").containsMatchIn(s) -> QuickToolId.NotificationShade
            Regex("\\b(do not disturb|dnd|silence (?:my )?phone|silent mode)\\b|عدم الازعاج|الوضع الصامت").containsMatchIn(s) -> QuickToolId.DoNotDisturb
            Regex("\\bbrightness\\b|السطوع|الاضاءه").containsMatchIn(s) -> QuickToolId.Brightness
            Regex("\\bvolume\\b|مستوي الصوت|ارفع الصوت|اخفض الصوت").containsMatchIn(s) -> QuickToolId.VolumePanel
            Regex("\\b(edge panel|sidebar|side panel)\\b|اللوحه الجانبيه|الشريط الجانبي").containsMatchIn(s) -> QuickToolId.EdgePanel
            Regex("^(?:open |take |new )?(?:a )?(?:note|notes)$|^(?:افتح )?(?:الملاحظات|ملاحظه|ملاحظات)$").containsMatchIn(s) -> QuickToolId.Notes
            else -> return null
        }
        return Intent.Tool(t, onOff(s))
    }

    private fun panel(s: String): Intent? {
        val settingsy = Regex("\\bsettings?\\b|اعدادات|الاعدادات|ضبط").containsMatchIn(s) ||
            Regex("^(?:open|show|turn|enable|disable|افتح|اعرض|شغل|اطفي|فعل)(?=\\s|$)").containsMatchIn(s)
        if (!settingsy) return null
        val p: SystemPanel = when {
            Regex("\\b(wi-?fi|wireless)\\b|الواي فاي|الوايفاي|واي فاي").containsMatchIn(s) -> SystemPanel.Wifi
            Regex("\\bbluetooth\\b|البلوتوث|بلوتوث").containsMatchIn(s) -> SystemPanel.Bluetooth
            Regex("\\bmobile data\\b|بيانات الجوال|البيانات الخلويه").containsMatchIn(s) -> SystemPanel.MobileData
            Regex("\\binternet\\b|الانترنت").containsMatchIn(s) -> SystemPanel.Internet
            Regex("\\bnfc\\b").containsMatchIn(s) -> SystemPanel.Nfc
            Regex("\\b(display|screen settings)\\b|العرض|الشاشه").containsMatchIn(s) -> SystemPanel.Display
            Regex("\\b(sound|ringtone)\\b|الصوت|النغمات").containsMatchIn(s) -> SystemPanel.Sound
            Regex("\\bbattery\\b|البطاريه").containsMatchIn(s) -> SystemPanel.Battery
            Regex("\\bstorage\\b|التخزين").containsMatchIn(s) -> SystemPanel.Storage
            Regex("\\bnotification\\b|الاشعارات").containsMatchIn(s) -> SystemPanel.Notifications
            Regex("\\b(location|gps)\\b|الموقع").containsMatchIn(s) -> SystemPanel.Location
            Regex("\\b(security|privacy)\\b|الامان|الخصوصيه").containsMatchIn(s) -> SystemPanel.Security
            Regex("\\baccessibility\\b|امكانيه الوصول|سهوله الاستخدام").containsMatchIn(s) -> SystemPanel.Accessibility
            Regex("\\b(date|time)\\b|التاريخ|الوقت").containsMatchIn(s) -> SystemPanel.DateTime
            Regex("\\blanguage\\b|اللغه").containsMatchIn(s) -> SystemPanel.Language
            Regex("\\bdeveloper\\b|المطور").containsMatchIn(s) -> SystemPanel.Developer
            Regex("\\babout (?:phone|device)\\b|حول الهاتف|عن الهاتف").containsMatchIn(s) -> SystemPanel.About
            Regex("\\bdefault apps\\b|التطبيقات الافتراضيه").containsMatchIn(s) -> SystemPanel.DefaultApps
            Regex("\\b(apps?|applications?) settings\\b|اعدادات التطبيقات").containsMatchIn(s) -> SystemPanel.Apps
            Regex("\\b(android|system|phone|device) settings\\b|اعدادات النظام|اعدادات الهاتف|اعدادات الجهاز|اعدادات اندرويد").containsMatchIn(s) -> SystemPanel.Settings
            else -> return null
        }
        return Intent.OpenPanel(p)
    }

    private fun findFiles(s: String): Intent? {
        val mm = m("^(?:find|search(?: for)?|show(?: me)?|look for|where (?:is|are)|get|list|open)\\s+(?:my\\s+|the\\s+|all\\s+|all my\\s+)?(.+)$", s)
            ?: m("^(?:ابحث عن|ابحث|دور علي|دورلي|وين|اين|اعرض|اظهر|اعرض لي|افتح)\\s+(.+)$", s) ?: return null
        val rest = mm.groupValues[1]
        val kind = fileKind(rest) ?: return null
        // "open files" is navigation, not a search.
        if (kind == FileKind.Any && Regex("^(?:files|file manager|my files|الملفات|مدير الملفات)$").matches(rest)) return null
        val q = nameQuery(rest) ?: screenshotQuery(rest) ?: rest.replace(Regex("\\b(photos?|pictures?|images?|screenshots?|videos?|songs?|music|documents?|docs?|pdfs?|files?|downloads?|from|of|in|this|last|week|month|today|yesterday|recent|my|the|all)\\b|صور|الصور|فيديو|ملفات|الملفات|ملف|مستندات|اليوم|امس|من|في"), " ").trim().ifBlank { null }
        return Intent.FindFiles(q?.takeIf { it.length > 1 }, kind, timeRange(rest))
    }

    private fun search(s: String): Intent? {
        m("^(?:search(?: for)?|google|look up|find)\\s+(.+)$", s)?.let { return Intent.Search(it.groupValues[1]) }
        m("^(?:ابحث عن|ابحث|دور علي|دور)\\s+(.+)$", s)?.let { return Intent.Search(it.groupValues[1]) }
        return null
    }

    private val destinations: List<Pair<Regex, AuraDestination>> = listOf(
        Regex("^(?:task manager|tasks|processes|running apps|activity monitor|مدير المهام|المهام|العمليات)$") to AuraDestination.TaskManager,
        Regex("^(?:design studio|studio|customi[sz]e|customi[sz]ation|استوديو التصميم|الاستوديو|التخصيص)$") to AuraDestination.DesignStudio,
        Regex("^(?:widgets|widget|الودجات|الودجت|الادوات المصغره)$") to AuraDestination.Widgets,
        Regex("^(?:wallpapers?|background|الخلفيه|الخلفيات)$") to AuraDestination.Wallpaper,
        Regex("^(?:quick tools|tools|الادوات السريعه|الادوات)$") to AuraDestination.QuickTools,
        Regex("^(?:files|file manager|my files|الملفات|مدير الملفات|ملفاتي)$") to AuraDestination.Files,
        Regex("^(?:dialer|phone|keypad|calls|call log|recent calls|الهاتف|المكالمات|سجل المكالمات|لوحه الاتصال)$") to AuraDestination.Dialer,
        Regex("^(?:contacts|address book|جهات الاتصال|الاسماء)$") to AuraDestination.Contacts,
        Regex("^(?:messages|sms|inbox|texts|conversations|الرسايل|المحادثات)$") to AuraDestination.Messages,
        Regex("^(?:app library|library|all apps|apps|applications|مكتبه التطبيقات|كل التطبيقات|التطبيقات)$") to AuraDestination.Library,
        Regex("^(?:home|home screen|الرييسيه|الشاشه الرييسيه)$") to AuraDestination.Home,
        Regex("^(?:themes|theme library|الثيمات|السمات|مكتبه الثيمات)$") to AuraDestination.ThemeLibrary,
        Regex("^(?:settings|aura settings|launcher settings|preferences|الاعدادات|اعدادات اورا|اعدادات الواجهه)$") to AuraDestination.Settings,
        Regex("^(?:performance|performance monitor|الاداء|مراقب الاداء)$") to AuraDestination.Performance,
        Regex("^(?:startup apps|startup|بدء التشغيل|تطبيقات بدء التشغيل)$") to AuraDestination.Startup,
        Regex("^(?:permissions|capabilities|الصلاحيات|الاذونات)$") to AuraDestination.Permissions,
        Regex("^(?:weather|forecast|الطقس|حاله الطقس)$") to AuraDestination.Weather,
        Regex("^(?:calendar|agenda|schedule|التقويم|المواعيد|جدولي)$") to AuraDestination.Calendar,
        Regex("^(?:notifications|notification center|الاشعارات|التنبيهات)$") to AuraDestination.Notifications,
        Regex("^(?:app manager|manage apps|مدير التطبيقات|اداره التطبيقات)$") to AuraDestination.AppManager,
        Regex("^(?:edge panel settings|اعدادات اللوحه الجانبيه)$") to AuraDestination.EdgePanelSettings,
    )

    private fun destinationExact(s: String): Intent? {
        val target = Regex("^(?:open|show|show me|go to|take me to|افتح|اعرض|روح الي|اذهب الي|خذني الي)\\s+(?:the\\s+|my\\s+)?(.+)$").find(s)?.groupValues?.get(1) ?: s
        return destinations.firstOrNull { it.first.matches(target) }?.let { Intent.Navigate(it.second) }
    }

    private fun open(s: String): Intent? {
        val target = (m("^(?:open|launch|start|run|go to|show me|show|bring up|take me to|switch to)\\s+(?:the\\s+|my\\s+)?(.+?)(?:\\s+app(?:lication)?)?$", s)
            ?: m("^(?:افتح|افتحلي|افتح لي|شغل|شغللي|شغل لي|ادخل|ادخل علي|روح الي|اذهب الي|اعرض|خذني الي|ودني)\\s+(?:تطبيق\\s+)?(.+)$", s))?.groupValues?.get(1)?.trim()
            ?: return destinations.firstOrNull { it.first.matches(s) }?.let { Intent.Navigate(it.second) }
        destinations.firstOrNull { it.first.matches(target) }?.let { return Intent.Navigate(it.second) }
        return Intent.OpenApp(target)
    }
}
