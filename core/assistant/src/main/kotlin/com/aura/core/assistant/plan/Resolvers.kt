package com.aura.core.assistant.plan

import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.device.ThemeRef
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.text.Fuzzy
import com.aura.core.assistant.text.NameMatch
import com.aura.core.assistant.text.Phonetic
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.theme.BuiltInThemes
import java.time.Instant
import java.time.ZoneId
import java.time.ZonedDateTime

sealed interface Resolution<out T> {
    data class Found<T>(val item: T) : Resolution<T>
    data class Ambiguous<T>(val candidates: List<T>) : Resolution<T>
    data object NotFound : Resolution<Nothing>
    data class PermissionMissing(val capability: String) : Resolution<Nothing>
}

sealed interface PhoneChoice {
    data class Single(val phone: PhoneRef) : PhoneChoice
    data class Multiple(val phones: List<PhoneRef>) : PhoneChoice
    data object NoNumber : PhoneChoice
}

/** Resolves spoken names to device entities. Pure logic over [com.aura.core.assistant.device.DeviceDirectory] data. */
object Resolvers {

    // ---- Contacts ---------------------------------------------------------------------------- //

    /** Equivalent ways to refer to family and common relations (normalised forms, EN + AR dialects). */
    private val relationGroups: List<Set<String>> = listOf(
        setOf("mom", "mum", "mother", "mommy", "mama", "امي", "ماما", "الوالده", "والدتي", "امي الحبيبه"),
        setOf("dad", "father", "daddy", "papa", "baba", "ابي", "بابا", "الوالد", "والدي", "ابوي"),
        setOf("wife", "زوجتي", "مراتي", "حرمي"),
        setOf("husband", "زوجي", "جوزي"),
        setOf("brother", "bro", "اخي", "اخوي", "اخويا"),
        setOf("sister", "sis", "اختي"),
        setOf("son", "ابني"),
        setOf("daughter", "بنتي", "ابنتي"),
        setOf("grandma", "grandmother", "granny", "nana", "جدتي", "تيتا", "ستي"),
        setOf("grandpa", "grandfather", "جدي", "سيدي"),
        setOf("boss", "manager", "مديري"),
    )

    private fun relationGroup(q: String): Set<String>? = relationGroups.firstOrNull { q in it }

    /** Query variants: "my mom" → "mom"; Arabic attached prepositions "بامي"/"لامي" → "امي". */
    fun contactQueryVariants(query: String): List<String> {
        val q = TextNormalizer.normalize(query)
        val out = linkedSetOf(q)
        if (q.startsWith("my ")) out += q.removePrefix("my ")
        if (q.length > 3 && (q[0] == 'ب' || q[0] == 'ل')) out += q.substring(1)
        if (q.startsWith("the ")) out += q.removePrefix("the ")
        return out.toList()
    }

    fun isPhoneNumber(query: String): Boolean = Regex("^\\+?[0-9][0-9 ()\\-]{2,18}$").matches(query.trim())

    fun resolveContact(query: String, lookup: Lookup<ContactRef>): Resolution<ContactRef> {
        val contacts = when (lookup) {
            is Lookup.PermissionMissing -> return Resolution.PermissionMissing(lookup.capability)
            is Lookup.Ok -> lookup.items
        }
        val variants = contactQueryVariants(query)
        val scored = contacts.mapNotNull { c ->
            val names = listOf(c.name) + c.nicknames
            var best = 0f
            for (v in variants) {
                best = maxOf(best, names.maxOf { maxOf(Phonetic.best(v, it), NameMatch.score(v, it)) })
                relationGroup(v)?.let { group ->
                    // Relation words must match a whole word of the saved name ("Mom ❤", "Mama Huda").
                    if (names.any { n -> TextNormalizer.normalize(n).split(' ').any { it in group } }) best = maxOf(best, 0.96f)
                }
            }
            if (best >= 0.7f) Fuzzy.Match(c, (best + if (c.starred) 0.02f else 0f).coerceAtMost(1f)) else null
        }.sortedByDescending { it.score }
        if (scored.isEmpty()) return Resolution.NotFound
        val top = scored.first().score
        val close = scored.filter { it.score >= top - 0.04f }
        return if (close.size == 1) Resolution.Found(close[0].item) else Resolution.Ambiguous(close.take(4).map { it.item })
    }

    /**
     * Whether [words] are the name of someone in [contacts]: every one of them a word of the saved
     * name, give or take a letter. Stricter than [resolveContact], because the words may just as well
     * be the start of a message ("Sara a photo").
     */
    fun namesContact(words: String, contacts: List<ContactRef>): Boolean {
        if (isPhoneNumber(words)) return true
        return namesAny(words, contacts.flatMap { c -> listOf(c.name) + c.nicknames })
    }

    /** Whether every one of [words] is a word of one of the [names], give or take a letter. */
    fun namesAny(words: String, names: List<String>): Boolean {
        val saved = names.map { TextNormalizer.normalize(it).split(' ') }
        return contactQueryVariants(words).any { v ->
            val group = relationGroup(v)
            val said = v.split(' ').filter { it.isNotEmpty() }
            (group != null && saved.any { name -> name.any { it in group } }) || (said.isNotEmpty() && saved.any { name -> said.all { w -> name.any { sameName(w, it) } } })
        }
    }

    private val notNames = setOf("the", "and", "for", "you", "that", "this", "him", "her", "all", "any", "our", "his", "not", "but", "are", "was", "can")

    private fun sameName(said: String, saved: String): Boolean {
        if (said == saved) return true
        val shorter = minOf(said.length, saved.length)
        return NameMatch.score(said, saved) >= 0.8f || (shorter >= 3 && said !in notNames && (Fuzzy.levenshtein(said, saved) <= 1 || (shorter >= 4 && Phonetic.key(said).length >= 3 && Phonetic.key(said) == Phonetic.key(saved))))
    }

    fun choosePhone(contact: ContactRef): PhoneChoice {
        val phones = contact.phones.distinctBy { it.number.filter { ch -> ch.isDigit() }.takeLast(9) }
        return when {
            phones.isEmpty() -> PhoneChoice.NoNumber
            phones.size == 1 -> PhoneChoice.Single(phones[0])
            phones.count { it.primary } == 1 -> PhoneChoice.Single(phones.first { it.primary })
            else -> PhoneChoice.Multiple(phones)
        }
    }

    private val phoneTypeWords = mapOf(
        PhoneType.Mobile to listOf("mobile", "cell", "cellphone", "جوال", "الجوال", "موبايل", "الموبايل", "المحمول", "محمول"),
        PhoneType.Home to listOf("home", "landline", "البيت", "المنزل", "الارضي", "ارضي"),
        PhoneType.Work to listOf("work", "office", "العمل", "الشغل", "المكتب", "عمل"),
    )

    fun phoneByAnswer(answer: String, phones: List<PhoneRef>): PhoneRef? {
        val n = TextNormalizer.normalize(answer)
        val words = n.split(' ')
        for ((type, keys) in phoneTypeWords) {
            if (words.any { it in keys }) phones.firstOrNull { it.type == type }?.let { return it }
        }
        val digits = n.filter { it.isDigit() }
        if (digits.length >= 3) phones.firstOrNull { it.number.filter { c -> c.isDigit() }.endsWith(digits) }?.let { return it }
        return OptionPicker.pick(answer, phones.map { it.number })?.let { phones[it] }
    }

    // ---- Apps --------------------------------------------------------------------------------- //

    /**
     * Generic and Arabic names for kinds of app, expanded into English keywords that are matched
     * against installed app labels ("الكاميرا" → camera, "browser" → chrome/internet/…). Brand
     * names need no entry: [Phonetic] matches their Arabic spellings ("سبوتيفاي" → Spotify).
     */
    private val appAliases: Map<String, List<String>> = mapOf(
        "كاميرا" to listOf("camera"), "الكاميرا" to listOf("camera"), "كميرا" to listOf("camera"),
        "واتساب" to listOf("whatsapp"), "واتس" to listOf("whatsapp"), "الواتس" to listOf("whatsapp"), "واتس اب" to listOf("whatsapp"),
        "يوتيوب" to listOf("youtube"), "اليوتيوب" to listOf("youtube"),
        "خرايط" to listOf("maps"), "الخرايط" to listOf("maps"), "خرايط جوجل" to listOf("google maps", "maps"),
        "متجر" to listOf("play store", "galaxy store", "store"), "المتجر" to listOf("play store", "galaxy store", "store"), "بلاي ستور" to listOf("play store"),
        "متصفح" to listOf("chrome", "internet", "browser", "firefox"), "المتصفح" to listOf("chrome", "internet", "browser", "firefox"), "كروم" to listOf("chrome"),
        "الصور" to listOf("gallery", "photos"), "صور" to listOf("gallery", "photos"), "المعرض" to listOf("gallery", "photos"), "الاستوديو" to listOf("gallery", "photos"), "الالبوم" to listOf("gallery", "photos"),
        "التقويم" to listOf("calendar"), "تقويم" to listOf("calendar"),
        "الساعه" to listOf("clock"), "المنبه" to listOf("clock", "alarm"), "منبه" to listOf("clock", "alarm"),
        "الحاسبه" to listOf("calculator"), "حاسبه" to listOf("calculator"), "الالة الحاسبه" to listOf("calculator"),
        "تيليجرام" to listOf("telegram"), "تلغرام" to listOf("telegram"), "تليجرام" to listOf("telegram"),
        "انستقرام" to listOf("instagram"), "انستغرام" to listOf("instagram"), "انستا" to listOf("instagram"), "انستجرام" to listOf("instagram"),
        "فيسبوك" to listOf("facebook"), "فيس بوك" to listOf("facebook"), "الفيس" to listOf("facebook"), "ماسنجر" to listOf("messenger"),
        "تويتر" to listOf("twitter", "x"), "اكس" to listOf("x", "twitter"),
        "سناب" to listOf("snapchat"), "سناب شات" to listOf("snapchat"), "تيك توك" to listOf("tiktok"), "تيكتوك" to listOf("tiktok"),
        "جيميل" to listOf("gmail"), "البريد" to listOf("gmail", "email", "mail", "outlook"), "الايميل" to listOf("gmail", "email", "outlook"),
        "سبوتيفاي" to listOf("spotify"), "نتفليكس" to listOf("netflix"), "الموسيقي" to listOf("music", "spotify", "youtube music"),
        "الملاحظات" to listOf("notes", "keep", "samsung notes"), "ملاحظات" to listOf("notes", "keep"),
        "المسجل" to listOf("recorder", "voice recorder"), "الطقس" to listOf("weather"),
        "زوم" to listOf("zoom"), "تيمز" to listOf("teams"), "اوبر" to listOf("uber"), "كريم" to listOf("careem"),
        "browser" to listOf("chrome", "internet", "firefox", "browser"), "gallery" to listOf("gallery", "photos"), "photos" to listOf("photos", "gallery"),
        "email" to listOf("gmail", "email", "outlook"), "mail" to listOf("gmail", "email", "outlook"), "store" to listOf("play store", "galaxy store"),
        "music" to listOf("music", "spotify", "youtube music"), "alarm" to listOf("clock"), "notes" to listOf("notes", "keep", "samsung notes"),
        "maps" to listOf("maps", "google maps"), "camera" to listOf("camera"),
        "الترجمه" to listOf("translate", "translator"), "مترجم" to listOf("translate", "translator"), "المترجم" to listOf("translate", "translator"),
        "translator" to listOf("translate"), "الصحه" to listOf("health", "samsung health", "fit"), "المحفظه" to listOf("wallet", "pay"),
        "اعدادات الجهاز" to listOf("settings"), "اعدادات النظام" to listOf("settings"), "اعدادات الهاتف" to listOf("settings"), "اعدادات الجوال" to listOf("settings"),
        "system settings" to listOf("settings"), "phone settings" to listOf("settings"), "android settings" to listOf("settings"), "device settings" to listOf("settings"),
        "الرسايل" to listOf("messages", "messaging"), "رسايل" to listOf("messages", "messaging"), "الهاتف" to listOf("phone", "dialer"), "التلفون" to listOf("phone", "dialer"),
        "جهات الاتصال" to listOf("contacts"), "الاسماء" to listOf("contacts"), "ملفاتي" to listOf("my files", "files"), "الملفات" to listOf("my files", "files"),
        "المتصفح الافتراضي" to listOf("chrome", "internet", "browser"), "انترنت" to listOf("internet", "chrome"), "الانترنت" to listOf("internet", "chrome"),
        "مسجل الصوت" to listOf("voice recorder", "recorder"), "تسجيل الصوت" to listOf("voice recorder", "recorder"), "ساعه" to listOf("clock"),
        "البحث" to listOf("google"), "جوجل" to listOf("google"), "الفيديو" to listOf("video", "youtube"), "الافلام" to listOf("netflix", "video", "shahid"),
        "الملاحظه" to listOf("notes", "keep"), "مفكره" to listOf("notes", "keep"), "المفكره" to listOf("notes", "keep"), "dialer" to listOf("phone"),
        "texts" to listOf("messages"), "sms" to listOf("messages"), "video" to listOf("youtube", "video", "netflix"), "files" to listOf("my files", "files"),
    )

    fun appQueryVariants(query: String): List<String> = weightedAppQueries(query).map { it.first }

    /**
     * The query as said, then the keywords it stands for. A keyword counts slightly less, so
     * "gallery" opens Gallery rather than tying with Photos (which "gallery" also stands for).
     */
    private fun weightedAppQueries(query: String): List<Pair<String, Float>> {
        val q = TextNormalizer.normalize(query).removePrefix("the ").removeSuffix(" app").removePrefix("تطبيق ").trim()
        val out = LinkedHashMap<String, Float>()
        out[q] = 1f
        val aliases = (appAliases[q] ?: emptyList()) + (appAliases[TextNormalizer.stemAr(q)] ?: emptyList())
        for (a in aliases) out.putIfAbsent(a, ALIAS_WEIGHT)
        return out.toList()
    }

    private const val ALIAS_WEIGHT = 0.95f

    /**
     * The app [words] clearly name, or null: used for an app mentioned inside a longer request
     * ("cats on YouTube"), where a loose match would turn ordinary words into an app.
     */
    fun appNamed(words: String, apps: List<AppRef>): AppRef? {
        val variants = weightedAppQueries(words)
        if (variants.first().first.length < 2) return null
        val scored = apps.map { a -> a to variants.maxOf { (v, w) -> w * (listOf(a.label) + a.altLabels).maxOf { Phonetic.best(v, it) } } }
            .filter { it.second >= 0.86f }.sortedByDescending { it.second }
        val best = scored.firstOrNull() ?: return null
        // Two different apps scoring the same is not "clearly".
        val rival = scored.drop(1).firstOrNull { it.first.packageName != best.first.packageName }
        return if (rival != null && rival.second >= best.second - 0.02f) null else best.first
    }

    fun resolveApp(query: String, apps: List<AppRef>, preferRunning: Boolean = false): Resolution<AppRef> {
        val variants = weightedAppQueries(query)
        val scored = apps.mapNotNull { a ->
            val names = listOf(a.label) + a.altLabels
            val s = variants.maxOf { (v, w) -> w * names.maxOf { Phonetic.best(v, it) } }
            if (s >= 0.62f) Fuzzy.Match(a, s + if (preferRunning && a.running) 0.05f else 0f) else null
        }.sortedByDescending { it.score }
        if (scored.isEmpty()) return Resolution.NotFound
        val top = scored.first().score
        val close = scored.filter { it.score >= top - 0.03f }
        return when {
            close.size == 1 && top >= 0.8f -> Resolution.Found(close[0].item)
            // A weak single match is offered as a "did you mean" choice rather than launched.
            else -> Resolution.Ambiguous(close.take(4).map { it.item })
        }
    }

    // ---- Themes ------------------------------------------------------------------------------- //

    private val builtInThemeAliases: Map<String, List<String>> = mapOf(
        BuiltInThemes.PEARL to listOf("pearl", "aura pearl", "بيرل", "اللولو", "لولو", "اللولوي", "الابيض"),
        BuiltInThemes.OBSIDIAN to listOf("obsidian", "aura obsidian", "اوبسيديان", "اوبسيدين", "الاسود", "اسود", "السبج"),
        BuiltInThemes.AURORA to listOf("aurora", "aura aurora", "اورورا", "الشفق", "الشفق القطبي"),
        BuiltInThemes.ORGANIC to listOf("organic", "aura organic", "اورجانيك", "العضوي", "عضوي"),
        BuiltInThemes.CRYSTAL to listOf("crystal", "aura crystal", "كريستال", "الكريستال", "الزجاج", "زجاجي"),
        BuiltInThemes.LIVING_WORLD to listOf("living world", "aura living world", "العالم الحي", "عالم حي", "ليفينج ورلد", "الطبيعه"),
    )

    fun resolveTheme(query: String, themes: List<ThemeRef>): Resolution<ThemeRef> {
        val q = TextNormalizer.normalize(query).removePrefix("the ").removeSuffix(" theme").trim()
        val matches = Fuzzy.rank(q, themes, minScore = 0.7f) { t -> t.names + (builtInThemeAliases[t.id] ?: emptyList()) }
        if (matches.isEmpty()) return Resolution.NotFound
        val top = matches.first().score
        val close = matches.filter { it.score >= top - 0.03f }
        return if (close.size == 1) Resolution.Found(close[0].item) else Resolution.Ambiguous(close.map { it.item })
    }

    // ---- Time ranges -------------------------------------------------------------------------- //

    /** Modification-time window [start, end) in epoch ms for a spoken range; end null = now. */
    fun window(range: TimeRange, nowMs: Long, zone: ZoneId): Pair<Long, Long?> {
        val now = ZonedDateTime.ofInstant(Instant.ofEpochMilli(nowMs), zone)
        val today = now.toLocalDate().atStartOfDay(zone)
        fun ms(z: ZonedDateTime) = z.toInstant().toEpochMilli()
        return when (range) {
            TimeRange.Today -> ms(today) to null
            TimeRange.Yesterday -> ms(today.minusDays(1)) to ms(today)
            TimeRange.ThisWeek -> ms(today.minusDays(6)) to null
            TimeRange.LastWeek -> ms(today.minusDays(13)) to ms(today.minusDays(6))
            TimeRange.ThisMonth -> ms(today.withDayOfMonth(1)) to null
            TimeRange.Recent -> ms(today.minusDays(2)) to null
            TimeRange.Old -> 0L to ms(today.minusMonths(1))
        }
    }
}

/** Interprets answers to "which one?" questions: ordinals, numbers or names (EN/AR). */
object OptionPicker {
    // Ordinal words are checked before cardinals so "the second one" means 2, not 1.
    private val ordinals: List<Set<String>> = listOf(
        setOf("first", "1st", "الاول", "الاولي", "اول", "الاوله"),
        setOf("second", "2nd", "الثاني", "الثانيه", "ثاني", "التاني"),
        setOf("third", "3rd", "الثالث", "الثالثه", "ثالث", "التالت"),
        setOf("fourth", "4th", "الرابع", "الرابعه", "رابع"),
    )
    private val cardinals: List<Set<String>> = listOf(
        setOf("one", "1", "واحد"),
        setOf("two", "2", "اثنين", "اتنين"),
        setOf("three", "3", "ثلاثه"),
        setOf("four", "4", "اربعه"),
    )
    private val lastWords = setOf("last", "الاخير", "الاخيره", "اخر")

    fun pick(answer: String, labels: List<String>): Int? {
        if (labels.isEmpty()) return null
        val words = TextNormalizer.normalize(answer).split(' ').filter { it.isNotBlank() }
        if (words.size <= 4) {
            if (words.any { it in lastWords }) return labels.size - 1
            for (table in listOf(ordinals, cardinals)) {
                for ((i, set) in table.withIndex()) if (i < labels.size && words.any { it in set }) return i
            }
        }
        val ranked = Fuzzy.rank(answer, labels.withIndex().toList(), minScore = 0.75f) { listOf(it.value) }
        if (ranked.isEmpty()) return null
        if (ranked.size > 1 && ranked[1].score >= ranked[0].score - 0.02f) return null
        return ranked[0].item.index
    }
}
