package com.aura.core.assistant.nlu

import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.agent.Units
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.assistant.text.TimeWords
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile
import java.time.ZonedDateTime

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
        EverydayRules.calculation(text)?.let { return Understanding(text, lang, listOf(it)) }
        val norm = stripPreface(TextNormalizer.normalize(text)).replace(putOnSpeaker, " on speaker")
        if (Units.convert(norm, lang) != null) return Understanding(text, lang, listOf(Everyday.Convert(norm)))
        val parts = splitCompound(norm)
        // "search YouTube for lofi and play the first one" depends on what the search finds: no rule can plan that.
        if (parts.drop(1).any { refersBack.containsMatchIn(it) }) return Understanding(text, lang, listOf(Intent.Unknown(text)))
        var intents = parts.map { parseOne(it) }
        if (intents.size > 1 && intents.any { it is Intent.Unknown }) {
            // Perhaps not a compound at all ("how do I open and close an account"). If the whole reads as
            // no more than one of its parts, though, the rest of the request would be quietly dropped.
            val whole = parseOne(norm)
            intents = listOf(if (intents.any { it::class == whole::class }) Intent.Unknown(text) else whole)
        }
        return Understanding(text, lang, intents.ifEmpty { listOf(Intent.Unknown(text)) }.map { restoreOriginal(it, text) })
    }

    /** Messages, notes and the like are matched on normalised text but must be kept exactly as the user said them. */
    private fun restoreOriginal(intent: Intent, original: String): Intent {
        fun words(s: String) = TextNormalizer.recoverOriginal(s, original)
        fun name(s: String) = words(s).trimEnd('.', '!', '?', '؟', '…', ' ')
        return when (intent) {
            // Without a body, the name may still hold one ("text Lina hello"): the planner takes them apart.
            is Intent.Message -> intent.copy(who = intent.who?.let { if (intent.body == null) words(it) else name(it) }, body = intent.body?.let(::words))
            is Intent.Directions -> intent.copy(place = name(intent.place))
            is Everyday.TimeIn -> intent.mapText(::name)
            is Everyday.DaysUntil -> intent.mapText(::name)
            is Everyday.Nearby -> intent.mapText(::name)
            is Everyday.ReadMessages -> intent.mapText(::name)
            is Everyday.SendFile -> intent.mapText(::name)
            is Everyday -> intent.mapText(::words)
            else -> intent
        }
    }

    /** "call mom and put it on speaker" is one request. */
    private val putOnSpeaker = Regex("\\s+and\\s+put\\s+(?:it|him|her|them|me|the call)\\s+on\\s+(?:the\\s+)?(?:loud)?speaker(?:phone)?$|\\s+و\\s*(?:حطها|حطه|حطيها|حطيه|خليها|خليه)\\s+(?:علي|في|ع)\\s*(?:ال)?(?:سبيكر|سماعه الخارجيه|مكبر(?: الصوت)?)$")

    // ---------------------------------------------------------------------------------------- //

    private val prefaceEn = Regex("^(?:(?:hey|hi|ok|okay)\\s+)?(?:luma\\s*)?(?:please\\s+|can you\\s+|could you\\s+|would you\\s+|will you\\s+|i want to\\s+|i'd like to\\s+|i would like to\\s+|i need to\\s+|let's\\s+|lets\\s+)*")
    private val prefaceAr = Regex(
        "^(?:(?:يا|هاي|طيب|اوكي|يلا)\\s+)*(?:لوما\\s*)?(?:من فضلك\\s+|لو تكرمت(?:ي)?\\s+|رجاء\\s+|لو سمحت(?:ي)?\\s+|بليز\\s+|ممكن\\s+|اريد(?:ك)? ان\\s+|اريد(?:ك)?\\s+|ابغي\\s+|ابغاك(?:ي)?\\s+|ابي\\s+|ابيك(?:ي)?\\s+|بدي(?: ياك(?:ي)?)?\\s+|" +
            "عايز(?:ه|ك)?\\s+|حابب\\s+|ودي\\s+|تقدر(?:ي)?\\s+|فيك(?:ي)?\\s+|هل (?:يمكنك|تستطيع|تستطيعين|بامكانك)(?: ان)?\\s+)*",
    )
    private val trailing = Regex("\\s+(?:please|for me|now|right now|لو سمحت|من فضلك|الان|هلا|هلق)$")

    private fun stripPreface(s: String): String {
        var t = s.replace(prefaceEn, "").replace(prefaceAr, "")
        repeat(2) { t = t.replace(trailing, "") }
        return t.trim().ifEmpty { s }
    }

    private val splitter = Regex("\\s*(?:,?\\s+and then\\s+|,?\\s+then\\s+|,\\s*then\\s+|\\s+after that\\s+|\\s+ثم\\s+|\\s+وبعدين\\s+|\\s+وبعدها\\s+|\\s+بعد ذلك\\s+)\\s*")
    private val conjunction = Regex("\\s+(?:and\\s+|و\\s*)(?=\\S)")
    private val commandVerbs = Regex(
        "^(?:open|launch|start|call|text|message|send|set|turn|show|find|close|play|switch|change|lock|take|search|look up|google|navigate|remind|add|create|write|type|reply|read|share|copy|watch|" +
            "pause|resume|skip|stop|mute|unmute|silence|put|dim|raise|lower|increase|decrease|enable|disable|clear|delete|cancel|schedule|check|tell|note|record|what|what's|what're|how's|when|when's|who|brief|" +
            "افتح|شغل|اتصل|ارسل|اضبط|اطفي|طفي|اغلق|ابحث|دور|غير|اقفل|خذ|خذني|اكتب|رد|اقرا|ذكرني|اضف|ضيف|شارك|انسخ|وقف|اوقف|كمل|سجل|ارفع|اخفض|خفض|وطي|نزل|زيد|علي الصوت|فعل|عطل|الغي|الغ|" +
            "احذف|امسح|حط|خلي|سكر|انشي|قول|قل|بلغ|خبر|اخبر|شوف|اعرض|وريني|صور|كلم|دق|وش|ايش|شو|كيف|متي|كم|مين|لخص)(?=\\s|$)",
    )
    /** Commands whose rest is the user's own words, where "and" is most likely part of them. */
    private val dictated = Regex("^(?:remind|don't let me forget|note|take a note|make a note|write|jot|text|message|tell|let|reply|respond|send|email|ذكرني|سجل|اكتب|دون|قول|قل|بلغ|خبر|اخبر|رد|ارسل|ابعث|ابعت)(?=\\s|$)")
    /** A step on something an earlier one finds or makes: "open the first one", "send it to Sara", "وشغلها". */
    private val refersBack = Regex(
        "^(?:open|play|call|send|share|text|message|read|show|tap|click|save|delete|email|copy|translate|add)\\s+(?:me\\s+)?(?:it|that|them|those|the (?:first|top|second|third|last|best|nearest|closest|cheapest|result|link|one))(?=\\s|$)|" +
            "^(?:افتح|شغل|ارسل|ابعث|ابعت|شارك|انسخ|احفظ|اقرا|ترجم|احذف|امسح|كلم)(?:ه|ها|هم)(?=\\s|$)|^(?:افتح|شغل|ارسل|اقرا|اتصل ب|كلم)\\s*(?:لي\\s+)?(?:اول|اخر|افضل|اقرب|ارخص|هذا|هذي|هذه)(?=\\s|$)",
    )
    /** What is looked up may contain any verb: "how to open and close files". */
    private val lookup = Regex("^(?:search|google|look up|ابحث|دور)(?=\\s|$)")
    private val remindMe = Regex("^(?:remind me|ذكرني)(?=\\s|$)")

    /**
     * "open the camera and turn on the flashlight" is two commands: split at "then", and at "and" or
     * "و" before another command verb. A dictated text keeps its "and" ("remind me to buy bread and
     * call the bank"), except before "remind me", which is always meant for Luma.
     */
    private fun splitCompound(s: String): List<String> = s.split(splitter).filter { it.isNotBlank() }.flatMap(::splitAnd)

    private fun splitAnd(s: String): List<String> {
        val command = ArabicVerbs.imperative(s)
        val verbs = if (dictated.containsMatchIn(command) || lookup.containsMatchIn(command)) remindMe else commandVerbs
        val m = conjunction.findAll(s).firstOrNull { c ->
            val rest = ArabicVerbs.imperative(s.substring(c.range.last + 1))
            verbs.containsMatchIn(rest) || (!dictated.containsMatchIn(command) && refersBack.containsMatchIn(rest))
        } ?: return listOf(s)
        return listOf(s.substring(0, m.range.first).trim()) + splitAnd(s.substring(m.range.last + 1).trim())
    }

    private fun parseOne(said: String): Intent {
        val s = ArabicVerbs.imperative(said)
        for (rule in rules) rule(s)?.let { return it }
        return Intent.Unknown(said)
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
        EverydayRules::timeIn,
        { s -> if (m("(?:what time is it|what's the time|what is the time|current time|^time$|time now|كم الساعه|ما الوقت|الوقت الان|الساعه كم)", s) != null) Intent.TimeNow else null },
        { s -> if (m("(?:what's the date|what is the date|what day is it|today's date|date today|^date$|ما التاريخ|تاريخ اليوم|اي يوم اليوم|ما هو اليوم|شو التاريخ)", s) != null) Intent.DateToday else null },
        EverydayRules::match,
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
        ::directions,
        ::open,
    )

    // ---- Slots ------------------------------------------------------------------------------ //

    internal fun fileKind(s: String): FileKind? = when {
        Regex("\\b(photos?|pictures?|pics|images?|screenshots?|selfies?)\\b|صور|صوره|الصور|لقطات").containsMatchIn(s) -> FileKind.Image
        Regex("\\b(videos?|clips?|movies?|recordings?)\\b|فيديو|فيديوهات|مقاطع|المقاطع").containsMatchIn(s) -> FileKind.Video
        Regex("\\b(songs?|music|audio|voice notes?|mp3s?|podcasts?)\\b|اغاني|اغنيه|موسيقي|صوتيات|تسجيلات صوتيه").containsMatchIn(s) -> FileKind.Audio
        Regex("\\b(documents?|docs?|pdfs?|spreadsheets?|presentations?|word files?|text files?)\\b|مستند|مستندات|ملفات pdf|pdf").containsMatchIn(s) -> FileKind.Document
        Regex("\\b(zips?|archives|rar|compressed)\\b|(?<!^|and |then )\\barchive\\b|مضغوط|ارشيف").containsMatchIn(s) -> FileKind.Archive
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
        Regex("\\bold\\b|(?:^|\\s)(?:ال)?قديمه(?=\\s|$)").containsMatchIn(s) -> TimeRange.Old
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
        val secs = TimeWords.duration(s) ?: return null
        return Intent.Timer(secs)
    }

    private fun alarm(s: String): Intent? {
        if (!Regex("\\balarm\\b|wake me|منبه|صحيني|ايقظني|نبهني الساعه|فيقني").containsMatchIn(s)) return null
        // "in half an hour", "بعد ساعتين" count from now.
        Regex("(?:^|\\s)(?:in|after|بعد|خلال)\\s+(.+)$").find(s)?.let { r -> TimeWords.duration(r.groupValues[1])?.let { return Everyday.WakeIn(it) } }
        Regex("(?:^|\\s)(\\S+\\s+\\S+)\\s+from now$").find(s)?.let { r -> TimeWords.duration(r.groupValues[1])?.let { return Everyday.WakeIn(it) } }
        val repeat = Repeat.find(s)
        val timed = repeat?.rest ?: s
        val (h, mi) = TimeWords.timeOfDay(timed.replace(Regex("^.*?(?:alarm|wake me(?: up)?|منبه|صحيني|ايقظني|نبهني|فيقني)\\s*(?:for|at|on)?\\s*"), "")) ?: TimeWords.timeOfDay(timed) ?: return null
        val day = AgentTime.split(s)?.time?.takeIf { AgentTime.days(it, ZonedDateTime.now()) != null }
        return Intent.Alarm(h, mi, on = repeat?.said ?: day)
    }

    private val sayEn = "(?:saying|that says|that|telling (?:him|her|them)|and say|to say)"
    private val viaWordEn = "(?:on|via|using|through|over|in)"
    private val messengers = "(?:whatsapp|telegram|signal|messenger|viber)"
    private val sayAr = "(?:تقول|يقول|قل|قل له|قل لها|مفادها|ان|انه|انها|:)"
    private val viaWordAr = "(?:علي|عبر|في|من خلال|باستخدام|عن طريق|بواسطه)"
    private val messengerAr = "(?:واتساب|واتس اب|الواتساب|الواتس|واتس|تلجرام|التلجرام|تليجرام|التليجرام|تيليجرام|ماسنجر|الماسنجر|سيجنال|فايبر|انستا|الانستا|انستغرام|انستقرام|الانستقرام|سناب شات|سناب|السناب|تويتر)"

    /** Who a message is for, in as many words as it takes: "Sara Ahmed", "my mom", "the family group". */
    private val nameEn = "((?:(?:the|my|our)\\s+)?(?:\\S+\\s+){0,3}?group(?:\\s+chat)?|\\S+(?:\\s+\\S+)?)"

    /** "message the work group on telegram": the app is named after who it is for. */
    private val appAtEnd = Regex(
        "(?<!\\b(?:i'm|im|am|is|are|was|were|be|been|me|you|us|it|him|her|them|online|active|here|there))\\s+$viaWordEn\\s+(?:my\\s+|the\\s+)?($messengers)$|" +
            "(?<!(?:^|\\s)(?:انا|اني|انت|انتي|احنا|نحن|هو|هي|موجود|موجوده|كلمني|راسلني|رد|ردي))\\s+(?:(?:$viaWordAr|ع)\\s+)?($messengerAr)$",
    )

    private fun message(s: String): Intent? {
        val i = messageIn(s) as? Intent.Message ?: return null
        val m = i.who?.takeIf { i.via == null }?.let(appAtEnd::find) ?: return i
        return i.copy(who = i.who.substring(0, m.range.first), via = m.groupValues[1].ifEmpty { m.groupValues[2] })
    }

    private fun messageIn(s: String): Intent? {
        // "text Sara on WhatsApp saying hi", "whatsapp Sara saying hi", "send a WhatsApp to Sara that ...".
        m("^(?:send )?(?:a )?(?:text|message|msg)(?: to)?\\s+$nameEn\\s+$viaWordEn\\s+(?:the\\s+|my\\s+)?($messengers)(?:\\s*:|,?\\s+$sayEn)?\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[3], it.groupValues[2]) }
        m("^(?:send )?(?:a )?(?:text|message|sms|msg)(?: to)?\\s+$nameEn\\s+$viaWordEn\\s+(?:the\\s+|my\\s+)?(\\S+(?:\\s+\\S+)?)\\s+$sayEn\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[3], it.groupValues[2]) }
        m("^(?:send )?(?:a )?$messengers(?: message)?(?: to)?\\s+$nameEn\\s+$sayEn\\s+(.+)$", s)?.let { r ->
            return Intent.Message(r.groupValues[1], r.groupValues[2], Regex(messengers).find(s)?.value)
        }
        m("^(?:send )?(?:a )?(?:text|message|msg)(?: to)?\\s+$nameEn\\s+$viaWordEn\\s+(?:the\\s+|my\\s+)?($messengers)$", s)?.let { return Intent.Message(it.groupValues[1], null, it.groupValues[2]) }
        // "send I'm on my way to Sara on Signal": what to say comes first.
        m("^send\\s+(?!(?:it|this|that|them|these|those|an?|the|my|some|me|him|her)\\s)(.+)\\s+to\\s+$nameEn\\s+$viaWordEn\\s+(?:the\\s+|my\\s+)?($messengers)$", s)
            ?.takeIf { fileKind(it.groupValues[1]) == null }?.let { return Intent.Message(it.groupValues[2], it.groupValues[1], it.groupValues[3]) }
        // "ارسل لسارة على الواتس اني متأخر", "ابعث رسالة واتساب لأحمد تعال".
        m("^(?:ارسل|ابعث|ابعت|اكتب)\\s+(?:رساله|مسج)?\\s*(?:الي\\s*|ل)(\\S+)\\s+$viaWordAr\\s+($messengerAr|[a-z][a-z0-9.]*)(?:\\s+$sayAr)?(?:\\s+(.+))?$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[3].ifBlank { null }, it.groupValues[2]) }
        m("^(?:ارسل|ابعث|ابعت)\\s+(?:رساله|مسج)?\\s*($messengerAr)\\s+(?:الي\\s*|ل)(\\S+)(?:\\s+$sayAr)?(?:\\s+(.+))?$", s)?.let { return Intent.Message(it.groupValues[2], it.groupValues[3].ifBlank { null }, it.groupValues[1]) }
        m("^(?:send )?(?:a )?(?:text|message|sms|msg)(?: to)?\\s+$nameEn\\s+$sayEn\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[2]) }
        m("^($messengers)\\s+(?!(?:web|status|call|calls|business|settings|groups?|video|update|updates|messages?|channels?|stories|chats?|app|and|is|isn't|not|won't|doesn't|was|for|on|in)(?:\\s|$))(?:to\\s+)?(.+)$", s)?.let { return Intent.Message(it.groupValues[2], null, it.groupValues[1]) }
        m("^(?:text|message|sms)\\s+(.+?)(?:\\s*:\\s*(.+))?$", s)?.let { return Intent.Message(it.groupValues[1].trim(), it.groupValues[2].ifBlank { null }) }
        m("^send (?:a )?(?:text|message|sms)(?: to)?\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1].trim(), null) }
        m("^(?:ارسل|ابعث|ابعت|اكتب)\\s+(?:رساله|مسج)?\\s*(?:الي|ل)\\s*(\\S+(?:\\s+\\S+)?)\\s+(?:تقول|يقول|قل له|قل لها|قل|مفادها|ان|انه|انها|:)\\s+(.+)$", s)?.let { return Intent.Message(it.groupValues[1], it.groupValues[2]) }
        // Nothing between the name and the message: the planner knows where the name ends.
        m("^(?:(?:ارسل|ابعث|ابعت)\\s+(?:(?:رساله|مسج)\\s+)?|(?:رساله|مسج)\\s+)(?:الي\\s+|ل)(.+)$", s)?.let { return Intent.Message(it.groupValues[1].trim(), null) }
        return null
    }

    private val onSpeaker = Regex("\\s+(?:on\\s+(?:the\\s+)?(?:loud)?speaker(?:phone)?|(?:علي|ع)\\s*(?:ال)?(?:سبيكر|سماعه الخارجيه|مكبر(?: الصوت)?))$")

    /** Apps people call each other with, besides those they write in. */
    private val callersEn = "(?:$messengers|google meet|meet|duo|imo|botim|instagram|skype|teams|zoom)"
    private val callersAr = "(?:$messengerAr|(?:ال)?(?:ايمو|بوتيم|بوتم|سكايب|تيمز|زووم|زوم|ميت|جوجل ميت))"
    private val video = "(?:video|فيديو|الفيديو|مرييه|مريي|صوت وصوره|صوره وصوت)"

    private val callEn = Regex("^(?:(?:make|start|place|do)\\s+(?:me\\s+)?(?:an?\\s+)?)?(?:($callersEn)\\s+)?(?:($video)\\s+|(?:voice|audio|phone)\\s+)?call\\s+(?:(?:to|with)\\s+)?(.+)$")
    private val ringEn = Regex("^(?:phone|dial|ring(?: up)?|give\\s+a\\s+call\\s+to)\\s+(.+)$")
    private val giveACallEn = Regex("^give\\s+(.+?)\\s+(?:an?\\s+)?(?:($callersEn)\\s+)?(?:($video)\\s+)?(?:call|ring)$")
    private val callAr = Regex(
        "^(?:(?:اتصل|كلم|رن|دق)(?:\\s+(?:مكالمه|اتصال))?|(?:(?:اعمل|سوي|سو|اجري|اجر|ابدا|ابدي|افتح)\\s+(?:لي\\s+)?)?(?:مكالمه|اتصال))\\s+" +
            "(?:(?:ب(?:ال)?)?($video)\\s+|(?:صوتي|صوتيه)\\s+)?(?:($callersAr)\\s+)?(?:(?:علي|مع|ب|ل|الي)\\s+)?(.+)$",
    )
    /** What may follow the name, in either order: "on WhatsApp", "بالفيديو". */
    private val callOn = Regex("\\s+(?:(?:on|via|using|through|over|with|by|from|in)\\s+(?:my\\s+|the\\s+)?($callersEn)(?:\\s+app)?|(?:(?:$viaWordAr|من|ع)\\s+|ب)?($callersAr))$")
    private val callVideo = Regex("\\s+(?:(?:on|with|by|via|using)\\s+|ب(?:ال)?|(?:مكالمه|اتصال)\\s+(?:ب(?:ال)?)?)?$video$")

    private fun call(s: String): Intent? {
        val quiet = s.replace(onSpeaker, "").trim()
        var video = false
        var via: String? = null
        var who = callEn.find(quiet)?.groupValues?.let { via = it[1].ifEmpty { null }; video = it[2].isNotEmpty(); it[3] }
            ?: giveACallEn.find(quiet)?.groupValues?.let { via = it[2].ifEmpty { null }; video = it[3].isNotEmpty(); it[1] }
            ?: ringEn.find(quiet)?.groupValues?.get(1)
            ?: callAr.find(quiet)?.groupValues?.let { video = it[1].isNotEmpty(); via = it[2].ifEmpty { null }; it[3] }
            ?: return null
        repeat(2) {
            callOn.find(who)?.let { m -> via = m.groupValues[1].ifEmpty { m.groupValues[2] }; who = who.substring(0, m.range.first) }
            callVideo.find(who)?.let { m -> video = true; who = who.substring(0, m.range.first) }
        }
        who = who.replace(Regex("\\s+up$"), "").trim()
        return if (who.isEmpty()) null else Intent.Call(who, speaker = quiet != s, via = via, video = video)
    }

    private fun findContact(s: String): Intent? {
        m("^(?:find|show|search for|look up|lookup|get|what's|what is|give me|tell me)\\s+(?:me\\s+)?(?:the\\s+)?(?:contact|number of|phone number (?:of|for)|number for|contact info for)\\s+(.+)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
        m("^(?:what's|what is|show|find|get|tell me|give me)\\s+(?:me\\s+)?(.+?)'s\\s+(?:(?:phone|mobile|cell|home|work)\\s+)*(?:number|phone|mobile)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
        m("^(?:رقم|جهه اتصال|ابحث عن جهه اتصال|(?:اعرض|ما|ما هو|شو|كم|وش|ايش|ايه|عطني|اعطني|هات|جيب|طلع|دور لي)\\s+(?:لي\\s+)?رقم)\\s+(?:(?:جوال|هاتف|تلفون|موبايل|تليفون|شغل)\\s+)?(.+)$", s)?.let { return Intent.FindContact(it.groupValues[1]) }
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
        // What takes looking at the files first is the storage scan's work, which shows them for review.
        if (Regex("\\b(?:duplicates?|duplicated|big|large|huge|empty|unused|unneeded|similar|junk)\\b|مكرر|كبير|فارغ|متشابه|غير مستخدم").containsMatchIn(rest)) return Intent.Cleanup
        // A condition that can't be kept must not be dropped: "all photos except yesterday's" is not "all photos".
        if (Regex("\\b(?:except|but|besides|other than|apart from|not|larger|bigger|smaller|over|under|more than|less than|older|newer|before|after|since|until|between|blurry)\\b|(?:^|\\s)(?:الا|ما عدا|عدا|غير|بدون|اكبر|اصغر|اقدم|احدث|قبل|بعد|منذ|بين)(?=\\s|$)").containsMatchIn(rest)) return Intent.Unknown(s)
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
            Regex("\\block (?:the |my |this )?(?:screen|phone|device|mobile)\\b|^lock(?: it| up)?$|قفل الشاشه|(?:اقفل|قفل) (?:لي )?(?:ال)?(?:جوال|هاتف|موبايل|تلفون|تليفون)(?:ي)?(?=\\s|$)").containsMatchIn(s) -> QuickToolId.LockScreen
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

    private val panels: List<Pair<Regex, SystemPanel>> = listOf(
        Regex("\\b(wi-?fi|wireless)\\b|الواي فاي|الوايفاي|واي فاي") to SystemPanel.Wifi,
        Regex("\\bbluetooth\\b|البلوتوث|بلوتوث") to SystemPanel.Bluetooth,
        Regex("\\bmobile data\\b|بيانات الجوال|البيانات الخلويه") to SystemPanel.MobileData,
        Regex("\\binternet\\b|الانترنت") to SystemPanel.Internet,
        Regex("\\bnfc\\b") to SystemPanel.Nfc,
        Regex("\\b(display|screen settings)\\b|العرض|الشاشه") to SystemPanel.Display,
        Regex("\\b(sound|ringtone)\\b|الصوت|النغمات") to SystemPanel.Sound,
        Regex("\\bbattery\\b|البطاريه") to SystemPanel.Battery,
        Regex("\\bstorage\\b|التخزين") to SystemPanel.Storage,
        Regex("\\bnotification\\b|الاشعارات") to SystemPanel.Notifications,
        Regex("\\b(location|gps)\\b|الموقع") to SystemPanel.Location,
        Regex("\\b(security|privacy)\\b|الامان|الخصوصيه") to SystemPanel.Security,
        Regex("\\baccessibility\\b|امكانيه الوصول|سهوله الاستخدام") to SystemPanel.Accessibility,
        Regex("\\b(date|time)\\b|التاريخ|الوقت") to SystemPanel.DateTime,
        Regex("\\blanguage\\b|اللغه") to SystemPanel.Language,
        Regex("\\bdeveloper\\b|المطور") to SystemPanel.Developer,
        Regex("\\babout (?:phone|device)\\b|حول الهاتف|عن الهاتف") to SystemPanel.About,
        Regex("\\bdefault apps\\b|التطبيقات الافتراضيه") to SystemPanel.DefaultApps,
        Regex("\\b(apps?|applications?) settings\\b|اعدادات التطبيقات") to SystemPanel.Apps,
        Regex("\\b(android|system|phone|device) settings\\b|اعدادات النظام|اعدادات الهاتف|اعدادات الجهاز|اعدادات اندرويد") to SystemPanel.Settings,
    )
    private val settingsWord = Regex("\\bsettings?\\b|اعدادات|الاعدادات|ضبط")
    private val panelVerb = Regex("^(?:open|show|turn on|turn off|turn|switch on|switch off|enable|disable|افتح|اعرض|شغل|اطفي|طفي|فعل|عطل)\\s+(?:the\\s+|my\\s+)?")

    /**
     * System settings screens. With the word "settings" the topic may sit anywhere ("sound
     * settings", "اعدادات الصوت"); after a bare "open" it must be the whole request, so "open
     * voice recorder" in Arabic ("افتح مسجل الصوت") opens the app rather than sound settings.
     */
    private fun panel(s: String): Intent? {
        val explicit = settingsWord.containsMatchIn(s)
        val verb = panelVerb.find(s)
        if (!explicit && verb == null) return null
        val target = (if (verb != null) s.substring(verb.range.last + 1).trim() else s).replace(Regex("\\s+(?:on|off)$"), "")
        for ((re, p) in panels) {
            val hit = if (explicit) re.containsMatchIn(s)
                // "Internet" alone is also the name of Samsung's browser.
                else p != SystemPanel.Internet && Regex("^(?:${re.pattern})$").matches(target)
            if (hit) return Intent.OpenPanel(p)
        }
        return null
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

    private val homeEn = Regex("^(?:navigate|navigation|directions|get directions|drive|drive me|take me|get me|route|walk me)\\s+(?:to\\s+)?(?:my\\s+)?(home|house|work|office)$")

    private fun directions(s: String): Intent? {
        homeEn.find(s)?.let { return Intent.Directions(if (it.groupValues[1] in setOf("home", "house")) "home" else "work", walking = s.startsWith("walk")) }
        m("^(?:take|get|bring|drive)\\s+me\\s+to\\s+(.+)$", s)?.let { return Intent.Directions(it.groupValues[1].trim(), orApp = true) }
        m("^(?:navigate|navigation|directions|get directions|drive|route|how do i get|how to get)\\s+(?:me\\s+)?to\\s+(.+)$", s)?.let { return Intent.Directions(it.groupValues[1].trim()) }
        m("^(?:walk|walking directions|walk me)\\s+(?:me\\s+)?to\\s+(.+)$", s)?.let { return Intent.Directions(it.groupValues[1].trim(), walking = true) }
        m("^(?:دلني|وصلني|اتجاهات|الاتجاهات|الطريق|طريق|كيف اروح|كيف اوصل|ودني|وديني|خذني|خدني|روحني)\\s+(?:(?:علي|الي|ع)\\s+|ل(?=ل))?(.+)$", s)?.let { r ->
            // "للبيت" keeps one ل of the article, "لمكه" none.
            val place = r.groupValues[1].trim().let { if (it.startsWith("ل") && !it.startsWith("لل") && s.contains(" لل")) "ا$it" else if (it.length > 3 && it.startsWith("ل")) it.removePrefix("ل") else it }
            return Intent.Directions(place, orApp = Regex("^(?:ودني|وديني|خذني|خدني)").containsMatchIn(s))
        }
        return null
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

    // Longer verbs first: "افتح لي اليوتيوب" must not leave "لي اليوتيوب" as the app's name.
    private val openEn = Regex("^(?:open up|open|launch|start up|start|run|go to|go into|show me|show|bring up|pull up|fire up|switch to|jump to)\\s+(?:the\\s+|my\\s+)?(.+?)$")
    private val openAr = Regex(
        "^(?:افتحيلي|افتحي لي|افتحلي|افتح لي|افتحي|افتح|فتحلي|فتح لي|تفتحلي|تفتح لي|تفتحي|تفتح|شغليلي|شغلي لي|شغللي|شغل لي|شغلي|شغل|تشغل|" +
            "ادخل علي|ادخلي علي|ادخل|ادخلي|روح علي|روح الي|اذهب الي|اعرض)\\s+(.+)$",
    )
    private val playVerbAr = Regex("^(?:شغليلي|شغلي لي|شغللي|شغل لي|شغلي|شغل)\\s")
    private val appWordEn = Regex("\\s+(?:app|application)$")
    private val appWordAr = Regex("^(?:تطبيق|برنامج)\\s+")

    private fun open(s: String): Intent? {
        // "شغل" opens apps and plays music alike: which one is settled against the installed apps.
        val orPlay = playVerbAr.containsMatchIn(s)
        val raw = (openEn.find(s) ?: openAr.find(s))?.groupValues?.get(1)?.trim()
            ?: return destinations.firstOrNull { it.first.matches(s) }?.let { Intent.Navigate(it.second) }
        // "the calendar app" is the app; "calendar" alone is Aura's own page of that name.
        val saidApp = appWordEn.containsMatchIn(raw) || appWordAr.containsMatchIn(raw)
        val target = raw.replace(appWordEn, "").replace(appWordAr, "").trim().ifEmpty { raw }
        if (!saidApp) destinations.firstOrNull { it.first.matches(target) }?.let { return Intent.Navigate(it.second) }
        return Intent.OpenApp(target, orPlay = orPlay && !saidApp)
    }
}
