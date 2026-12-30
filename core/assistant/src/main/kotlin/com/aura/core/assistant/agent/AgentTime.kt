package com.aura.core.assistant.agent

import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.assistant.text.TimeWords
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.ZonedDateTime
import java.time.temporal.TemporalAdjusters
import java.time.temporal.WeekFields
import java.util.Locale

/**
 * Reads dates and times the way people and models put them, in English and Arabic: "2026-12-21
 * 09:30", "9:30 pm", "tomorrow at 8", "sunday 13:00", "in 20 minutes", "بكره الساعة ٨ الصبح",
 * "بعد نص ساعة". Working the date out here, not in the model, is what makes reminders land on the
 * right day: small language models are poor at calendar arithmetic.
 *
 * An hour without am or pm means the next such time ("at 5" said at noon is 17:00); on another
 * day, one to six o'clock mean the afternoon.
 */
object AgentTime {
    /** A sentence split into the time it names and everything else ("call mum" + "tomorrow at 5"). [parts]: in how many places the time stood. */
    data class Split(val rest: String, val time: String, val parts: Int = 1)

    /** The moment [text] names, which must be a time and nothing else; null if it isn't one. */
    fun parse(text: String, now: ZonedDateTime): ZonedDateTime? {
        val t = TextNormalizer.normalize(text)
        iso.find(t)?.let { return isoTime(it, now) }
        val kinds = classify(t.split(' '), short = true)
        if (kinds.none { it == Kind.Strong } || kinds.any { it == Kind.Other }) return null
        return resolve(t, now)
    }

    /** Finds the time in [text]; null when it names none. The words around it keep their spelling. */
    fun split(text: String): Split? {
        val mapped = TextNormalizer.normalizeMapped(text)
        val words = Regex("\\S+").findAll(mapped.text).toList()
        val runs = runs(classify(words.map { it.value }, short = false), words.map { it.value })
        if (runs.isEmpty()) return null
        val time = runs.joinToString(" ") { r -> r.joinToString(" ") { words[it].value } }
        // What is left, cut from the original so names and quotes keep their form.
        val out = StringBuilder(text)
        for (r in runs.asReversed()) {
            val range = mapped.originalRange(words[r.first].range.first, words[r.last].range.last + 1)
            out.replace(range.first, range.last + 1, " ")
        }
        return Split(out.toString().replace(Regex("\\s+"), " ").trim(' ', ',', '،'), time, runs.size)
    }

    /** The days [text] names, both ends included ("tomorrow", "this week", "يوم الاحد"); null if it names none. */
    fun days(text: String, now: ZonedDateTime, weekStart: DayOfWeek = WeekFields.of(Locale.getDefault()).firstDayOfWeek): ClosedRange<LocalDate>? {
        val t = TextNormalizer.normalize(text)
        val today = now.toLocalDate()
        isoRange.find(t)?.let { m ->
            val (a, b) = m.destructured
            runCatching { LocalDate.parse(a)..LocalDate.parse(b) }.getOrNull()?.takeIf { !it.isEmpty() }?.let { return it }
        }
        fun has(p: String) = Regex("(?:^|\\s)(?:$p)(?=\\s|$)").containsMatchIn(t)
        fun week(from: LocalDate) = from..from.plusDays(6)
        if (has("next week|الاسبوع (?:القادم|الجاي|المقبل|الجي)")) return week(today.with(TemporalAdjusters.next(weekStart)))
        if (has("weekend|weekends|نهايه الاسبوع|الويكند|ويكند")) {
            // Friday and Saturday where people say it in Arabic, Saturday and Sunday otherwise.
            val first = if (Regex("[\\u0600-\\u06FF]").containsMatchIn(t)) DayOfWeek.FRIDAY else DayOfWeek.SATURDAY
            if (today.dayOfWeek == first.plus(1)) return today..today
            return today.with(TemporalAdjusters.nextOrSame(first)).let { it..it.plusDays(1) }
        }
        if (has("week|الاسبوع|هالاسبوع|اسبوعي")) return week(today)
        if (has("next month|الشهر (?:القادم|الجاي|المقبل)")) return today.plusMonths(1).let { it.withDayOfMonth(1)..it.with(TemporalAdjusters.lastDayOfMonth()) }
        if (has("month|الشهر|هالشهر")) return today..today.with(TemporalAdjusters.lastDayOfMonth())
        Regex("(?:^|\\s)(?:next|coming|following|خلال)\\s+(\\S+)\\s+(?:days|ايام)(?=\\s|$)").find(t)?.let { m ->
            Numbers.token(m.groupValues[1])?.toLong()?.takeIf { it in 1..60 }?.let { return today..today.plusDays(it - 1) }
        }
        return date(t, now).first?.let { it..it }
    }

    /**
     * The time a model gave for something the user asked for in [said]. The user's own words win where
     * they are clear, since small models drop the day or get the sum wrong: one counted from now ("in
     * half an hour") unless they name another time besides; a named one when the model's shows the
     * same clock, or no day at all.
     */
    fun forModel(given: String, said: String, now: ZonedDateTime): ZonedDateTime? {
        val split = split(said)
        // "An hour before the dentist" is no time to go by.
        val own = split?.time.takeUnless { beforeSomething(said) }
        val ownTime = own?.let { parse(it, now) }?.takeIf { it.isAfter(now) }
        val model = parse(given, now)
        if (ownTime != null && Regex("^(?:in|after|بعد|خلال)\\s").containsMatchIn(own)) return if (split!!.parts == 1 || model == null) ownTime else model
        if (ownTime == null) return model
        if (model == null || !model.isAfter(now)) return ownTime
        val sameClock = model.hour % 12 == ownTime.hour % 12 && model.minute == ownTime.minute
        return if (sameClock || Regex("\\d{1,2}(?::\\d{2})?(?:\\s*[ap]m)?").matches(TextNormalizer.normalize(given))) ownTime else model
    }

    /** Whether [text] counts back from something else than now: "an hour before the dentist", "قبل الموعد بساعة". */
    fun beforeSomething(text: String): Boolean = BEFORE.containsMatchIn(TextNormalizer.normalize(text))

    /** The time in [text] besides one that counts back from it: "5pm" in "an hour before the dentist at 5pm". */
    fun clockIn(text: String): String? = split(TextNormalizer.normalize(text).replace(BEFORE, " "))?.time

    private val BEFORE = Regex(
        "(?:\\S+\\s+)?(?:minutes?|mins?|hours?|days?|weeks?)\\s+(?:before|prior to|prior|earlier than|earlier|ahead of|ahead)(?=\\s|$)" +
            "|(?:^|\\s)قبل\\s+(?:\\S+\\s+){0,4}?(?:ب?(?:ساعه|ساعتين|يوم|يومين|اسبوع)|ب?\\S+\\s+(?:ساعه|ساعات|دقيقه|دقايق|دقائق|ايام))(?=\\s|$)",
    )

    /** What to put on the calendar: the words left, when it starts, and when it ends if that was said. */
    data class Span(val rest: String, val time: String, val start: ZonedDateTime, val end: ZonedDateTime?)

    /** Reads "lunch with Sara tomorrow from 1 to 2:30" or "standup at 9 for 15 minutes"; null without a time. */
    fun span(text: String, now: ZonedDateTime): Span? {
        var left = text
        fun cut(m: MatchResult, mapped: TextNormalizer.Mapped, with: String) {
            val r = mapped.originalRange(m.range.first, m.range.last + 1)
            left = left.replaceRange(r.first, r.last + 1, " $with ")
        }

        var length: Int? = null
        TextNormalizer.normalizeMapped(left).let { t ->
            lasting.find(t.text)?.let { m -> TimeWords.duration(m.groupValues[1])?.let { length = it; cut(m, t, "") } }
        }
        var endClock: LocalTime? = null
        TextNormalizer.normalizeMapped(left).let { t ->
            fromTo.find(t.text)?.takeIf { it.groupValues[1].isNotBlank() || it.groupValues[3].isNotEmpty() || it.groupValues[5].isNotEmpty() || ':' in it.value || it.value.contains(Regex("[-–]")) }?.let { m ->
                val (h1, m1) = m.groupValues[2].split(':').let { it[0].toInt() to (it.getOrNull(1)?.toInt() ?: 0) }
                val (h2, m2) = m.groupValues[4].split(':').let { it[0].toInt() to (it.getOrNull(1)?.toInt() ?: 0) }
                if (h1 > 23 || h2 > 23 || m1 > 59 || m2 > 59) return@let
                val half2 = half(m.groupValues[5])
                // "3 to 5pm" is the afternoon for both; "11 to 1pm" starts in the morning.
                val half1 = half(m.groupValues[3]) ?: half2?.let { if (h1 % 12 <= h2 % 12) it else if (it == "pm") "am" else "pm" }
                endClock = LocalTime.of(if (half2 == null) h2 else h2 % 12 + if (half2 == "pm") 12 else 0, m2)
                cut(m, t, "at $h1:${m1.toString().padStart(2, '0')}${half1?.let { " $it" } ?: ""}")
            }
        }
        val s = split(left) ?: return null
        val start = parse(s.time, now) ?: return null
        val end = endClock?.let { e ->
            var z = start.toLocalDate().atTime(e).atZone(now.zone)
            // "1 to 2" said without am or pm: the end follows the start.
            if (!z.isAfter(start) && e.hour <= 12) z = z.plusHours(12)
            if (!z.isAfter(start)) z = z.plusDays(1)
            z
        } ?: length?.let { start.plusSeconds(it.toLong()) }
        return Span(s.rest, s.time, start, end)
    }

    /** True when [time] names a clock time or part of a day, not just a day. */
    fun hasClock(time: String, now: ZonedDateTime): Boolean {
        val t = TextNormalizer.normalize(time)
        if (relative(t, now) != null) return true
        val rest = date(t, now).second.replace(Regex("(?:^|\\s)(?:on|the|next|this|coming|of|in|by|يوم|القادم|القادمه|الجاي|الجايه|المقبل|هذا|في)(?=\\s|$)"), " ").trim()
        return dayPart(rest) != null || clockTime(rest) != null
    }

    private fun half(s: String): String? = when (s) { "am", "ص" -> "am"; "pm", "م" -> "pm"; else -> null }

    private val isoRange = Regex("(\\d{4}-\\d{2}-\\d{2})\\s*(?:to|-|–|/)\\s*(\\d{4}-\\d{2}-\\d{2})")
    private val fromTo = Regex(
        "(?:^|\\s)((?:from|between|من|بين)\\s+)?(?:الساعه\\s+|at\\s+)?(\\d{1,2}(?::\\d{2})?)\\s*(am|pm|ص|م)?\\s*(?:-|–|(?<=\\s)(?:to|until|till|and|الي|حتي|لين|لحد|و)\\s*|(?<=\\s)ل\\s*)\\s*(?:الساعه\\s+)?(\\d{1,2}(?::\\d{2})?)\\s*(am|pm|ص|م)?(?=\\s|$)",
    )
    private val lasting = Regex("(?:^|\\s)(?:for|lasting|لمده|مده)\\s+((?:(?:a|an|one|two|three|half|quarter|\\d+|of|and|ساعه|ساعتين|نص|ربع|ونص|\\p{L}+)\\s+){0,3}?(?:hours?|hrs?|minutes?|mins?|ساعه|ساعات|ساعتين|دقيقه|دقايق)(?:\\s+and\\s+a\\s+half|\\s+ونص)?)(?=\\s|$)")

    // ---- Dates and clock times ---------------------------------------------------------------- //

    private val iso = Regex("^(\\d{4})-(\\d{1,2})-(\\d{1,2})(?:[ t](\\d{1,2})(?::(\\d{2}))?(?::(\\d{2}))?\\s*(am|pm)?)?(?:z|[+-]\\d{2}:?\\d{2})?$")

    private fun isoTime(m: MatchResult, now: ZonedDateTime): ZonedDateTime? {
        val g = m.groupValues
        var h = g[4].toIntOrNull() ?: 9
        if (g[7] == "pm" && h in 1..11) h += 12
        if (g[7] == "am" && h == 12) h = 0
        return runCatching { LocalDateTime.of(g[1].toInt(), g[2].toInt(), g[3].toInt(), h, g[5].toIntOrNull() ?: 0, g[6].toIntOrNull() ?: 0).atZone(now.zone) }.getOrNull()
    }

    private fun resolve(t: String, now: ZonedDateTime): ZonedDateTime? {
        relative(t, now)?.let { return it }
        val (date, withoutDate) = date(t, now)
        val clock = withoutDate.replace(Regex("(?:^|\\s)(?:on|the|next|this|coming|of|يوم|القادم|القادمه|الجاي|الجايه|المقبل|هذا)(?=\\s|$)"), " ").replace(Regex("\\s+"), " ").trim()
        val named = clockTime(clock) ?: return if (clock.isEmpty() || dayPart(clock) != null) date?.let { at(it, dayPart(clock) ?: DEFAULT_TIME, now) }
        else null
        val (h, mi) = named
        val exact = h > 12 || h == 0 || Regex("(?:^|\\s)0\\d(?::|\\s|$)").containsMatchIn(clock) || dayPart(clock) != null ||
            Regex("\\d(?:am|pm)\\b|(?:^|\\s)(?:am|pm|a\\.m\\.?|p\\.m\\.?|ص|م)(?=\\s|$)").containsMatchIn(clock)
        if (exact) return next(LocalTime.of(h, mi), date, now)
        // "at 5": the next five o'clock; on a named later day, one to six mean the afternoon.
        val twelve = h % 12
        if (date != null && date != now.toLocalDate()) return at(date, LocalTime.of(if (h == 12) 12 else if (h in 1..6) h + 12 else h, mi), now)
        val today = now.toLocalDate()
        for (hour in listOf(twelve, twelve + 12)) at(today, LocalTime.of(hour, mi), now).let { if (it.isAfter(now)) return it }
        return at(today.plusDays(1), LocalTime.of(if (h in 1..6) h + 12 else if (h == 12) 12 else h, mi), now)
    }

    private fun next(time: LocalTime, date: LocalDate?, now: ZonedDateTime): ZonedDateTime {
        if (date != null) return at(date, time, now)
        val today = at(now.toLocalDate(), time, now)
        return if (today.isAfter(now)) today else at(now.toLocalDate().plusDays(1), time, now)
    }

    private fun at(date: LocalDate, time: LocalTime, now: ZonedDateTime) = date.atTime(time).atZone(now.zone)

    /** "7:30 pm", "seven thirty", "الساعه السابعه", or a bare "10" left after the day was taken out. */
    private fun clockTime(t: String): Pair<Int, Int>? {
        if (Regex("(?:^|\\s)(\\d{1,2}):(\\d{2})").find(t)?.let { it.groupValues[1].toInt() > 23 || it.groupValues[2].toInt() > 59 } == true) return null
        // "8 ص" and "9 م" are clock times too.
        val spelled = t.replace(Regex("(\\d)\\s*ص(?=\\s|$)"), "$1 صباحا").replace(Regex("(\\d)\\s*م(?=\\s|$)"), "$1 مساء").replace(Regex("(\\d)(am|pm)\\b"), "$1 $2")
        TimeWords.timeOfDay(spelled)?.let { return it }
        val bare = Regex("(?:^|\\s)(\\d{1,2})(?=\\s|$)").find(spelled)?.groupValues?.get(1)?.toInt()?.takeIf { it in 0..23 } ?: return null
        return TimeWords.timeOfDay("at $spelled") ?: (bare to 0)
    }

    private fun dayPart(t: String): LocalTime? = when {
        Regex("\\bmorning\\b|الصبح|الصباح|صباحا?|الفجر").containsMatchIn(t) -> LocalTime.of(9, 0)
        Regex("\\bnoon\\b|\\bmidday\\b|الظهر|ظهرا").containsMatchIn(t) -> LocalTime.of(12, 0)
        Regex("\\bafternoon\\b|العصر|عصرا").containsMatchIn(t) -> LocalTime.of(15, 0)
        Regex("\\bevening\\b|المساء|مساء|المغرب|المسا").containsMatchIn(t) -> LocalTime.of(18, 0)
        Regex("\\b(?:tonight|night)\\b|الليله|الليل|ليلا|العشاء").containsMatchIn(t) -> LocalTime.of(20, 0)
        Regex("\\bmidnight\\b|منتصف الليل").containsMatchIn(t) -> LocalTime.of(0, 0)
        else -> null
    }

    /** The day [t] names, if any, and [t] without it. */
    private fun date(t: String, now: ZonedDateTime): Pair<LocalDate?, String> {
        val today = now.toLocalDate()
        fun hit(r: Regex): MatchResult? = r.find(t)
        fun without(m: MatchResult) = (t.substring(0, m.range.first) + " " + t.substring(m.range.last + 1)).trim()

        Regex("(\\d{4})-(\\d{1,2})-(\\d{1,2})").find(t)?.let { m ->
            val d = runCatching { LocalDate.of(m.groupValues[1].toInt(), m.groupValues[2].toInt(), m.groupValues[3].toInt()) }.getOrNull()
            if (d != null) return d to without(m)
        }
        hit(Regex("(?:^|\\s)(?:the )?(?:day after tomorrow|بعد غدا?|بعد بكر[ها])(?=\\s|$)"))?.let { return today.plusDays(2) to without(it) }
        hit(Regex("(?:^|\\s)(?:tomorrow|tmrw|غدا?|بكر[ها])(?=\\s|$)"))?.let { return today.plusDays(1) to without(it) }
        hit(Regex("(?:^|\\s)(?:today|اليوم)(?=\\s|$)"))?.let { return today to without(it) }
        // "tonight" and "الليله" also say which part of the day, so they stay in the text.
        if (hit(Regex("(?:^|\\s)(?:tonight|الليله)(?=\\s|$)")) != null) return today to t
        monthDay(t, today)?.let { (d, m) -> return d to without(m) }
        hit(dayOfMonth)?.let { m ->
            val day = m.groupValues[1].ifEmpty { m.groupValues[2] }.toInt()
            // The next such day: the 31st skips the shorter months.
            if (day in 1..31) generateSequence(today.withDayOfMonth(1)) { it.plusMonths(1) }.filter { it.lengthOfMonth() >= day }.map { it.withDayOfMonth(day) }
                .first { !it.isBefore(today) }.let { return it to without(m) }
        }
        for (m in Regex("[\\p{L}]+").findAll(t)) weekdays[m.value]?.let { day ->
            // Said on a Friday, "friday at 3" is today while that is still ahead, else in a week.
            val rest = without(m)
            if (today.dayOfWeek == day) {
                val time = clockTime(rest.trim())?.let { (h, mi) -> LocalTime.of(if (h in 1..6) h + 12 else h, mi) } ?: dayPart(rest)
                if (time != null && at(today, time, now).isAfter(now)) return today to rest
            }
            return today.with(TemporalAdjusters.next(day)) to rest
        }
        return null to t
    }

    private val dayOfMonth = Regex("(?:^|\\s)(?:on\\s+)?the\\s+(\\d{1,2})(?:st|nd|rd|th)(?=\\s|$)|(?:^|\\s)يوم\\s+(\\d{1,2})(?:\\s+(?:في|ب)?\\s*الشهر)?(?=\\s|$)")

    private fun monthDay(t: String, today: LocalDate): Pair<LocalDate, MatchResult>? {
        val names = months.keys.sortedByDescending { it.length }.joinToString("|")
        val m = Regex("(?:^|\\s)(?:($names)\\s+(\\d{1,2})(?:st|nd|rd|th)?|(\\d{1,2})(?:st|nd|rd|th)?\\s+(?:of\\s+)?($names))(?=\\s|$)").find(t) ?: return null
        val g = m.groupValues
        val month = months.getValue(g[1].ifEmpty { g[4] })
        val day = g[2].ifEmpty { g[3] }.toInt()
        val thisYear = runCatching { LocalDate.of(today.year, month, day) }.getOrNull() ?: return null
        return (if (thisYear.isBefore(today)) thisYear.plusYears(1) else thisYear) to m
    }

    /** "in 20 minutes", "2 hours from now", "بعد نص ساعه", "in 3 days", "in a week". */
    private fun relative(t: String, now: ZonedDateTime): ZonedDateTime? {
        val body = Regex("^(?:in|after|within|بعد|خلال)\\s+(.+)$").find(t)?.groupValues?.get(1)
            ?: Regex("^(.+?)\\s+(?:from now|later|من الان)$").find(t)?.groupValues?.get(1) ?: return null
        val words = body.split(' ')
        val unit = words.indexOfFirst { it in dayUnits }
        if (unit >= 0) {
            val days = dayUnits.getValue(words[unit])
            val n = if (unit == 0) 1.0 else Numbers.parse(words.take(unit), 0)?.first ?: return null
            // "in 2 days at 9": a time after the days.
            val rest = words.drop(unit + 1).joinToString(" ")
            val time = clockTime(rest)?.let { (h, m) -> LocalTime.of(h, m) } ?: dayPart(rest)
            val day = now.plusDays((n * days).toLong())
            return if (time == null) day.withNano(0) else at(day.toLocalDate(), time, now)
        }
        return TimeWords.duration(body)?.let { now.plusSeconds(it.toLong()).withNano(0) }
    }

    // ---- Finding the time in a sentence -------------------------------------------------------- //

    /** Whether a word names a time by itself, only next to one that does, or not at all. */
    private enum class Kind { Strong, Weak, Other }

    private fun classify(words: List<String>, short: Boolean): List<Kind> = words.mapIndexed { i, w ->
        val before = words.getOrNull(i - 1)
        val after = words.getOrNull(i + 1)
        val number = Numbers.token(w) != null && w !in setOf("a", "an", "couple", "few")
        when {
            w in strong || clock.matches(w) -> Kind.Strong
            w in weekdays && (w.length > 4 || short) -> Kind.Strong
            // "may" and "march" are months only next to a day.
            w in months && (isDay(before) || isDay(after) || (before == "of" && isDay(words.getOrNull(i - 2)))) -> Kind.Strong
            isDay(w) && (before in months || after in months || (after == "of" && words.getOrNull(i + 2) in months)) -> Kind.Strong
            // "on the 5th", "يوم 5"
            isDay(w) && ((before == "the" && w.last().isLetter()) || before == "يوم") -> Kind.Strong
            // "20 minutes", "an hour": a unit after an amount; "بعد ساعه" has the amount in the word.
            w in units && (before != null && (Numbers.token(before) != null || before in amounts) || before in setOf("بعد", "خلال") || short) -> Kind.Strong
            w in dualUnits -> Kind.Strong
            number && before in clockPrepositions -> Kind.Strong
            w in arHourWords && before in setOf("الساعه", "ساعه") -> Kind.Strong
            number || w in weak -> Kind.Weak
            else -> Kind.Other
        }
    }

    /** Stretches of time words (as word indices) that hold at least one [Kind.Strong] word. */
    private fun runs(kinds: List<Kind>, words: List<String>): List<IntRange> {
        val out = ArrayList<IntRange>()
        var i = 0
        while (i < kinds.size) {
            if (kinds[i] == Kind.Other) { i++; continue }
            var end = i
            while (end + 1 < kinds.size && kinds[end + 1] != Kind.Other) end++
            var from = i
            var to = end
            // Weak words belong to the time only when they lead into it ("at", "in", "on") or
            // count it; "buy 2 at 5pm" keeps the 2, "bread and milk" keeps the "and".
            while (from <= to && kinds[from] == Kind.Weak && !leads(words, kinds, from, to)) from++
            while (to >= from && kinds[to] == Kind.Weak && words[to] !in trailing) to--
            if (from <= to && (from..to).any { kinds[it] == Kind.Strong }) out += from..to
            i = end + 1
        }
        return out
    }

    /** A leading weak word stays when what follows up to the first strong word is one time phrase. */
    private fun leads(words: List<String>, kinds: List<Kind>, from: Int, to: Int): Boolean {
        val strongAt = (from..to).firstOrNull { kinds[it] == Kind.Strong } ?: return false
        val lead = words.subList(from, strongAt)
        if (lead.first() in prepositions) return lead.drop(1).none { it in starters }
        // An amount directly before its unit: "20 minutes from now", "2 days later".
        return words[strongAt] in units && lead.all { it !in prepositions && it != "and" }
    }

    private fun isDay(w: String?): Boolean = w?.removeSuffix("st")?.removeSuffix("nd")?.removeSuffix("rd")?.removeSuffix("th")?.toIntOrNull() in 1..31

    private val clock = Regex("\\d{1,2}:\\d{2}(?:am|pm)?|\\d{1,2}(?:am|pm)|\\d{4}-\\d{1,2}-\\d{1,2}(?:t\\d{1,2}:\\d{2}(?::\\d{2})?)?")
    private val DEFAULT_TIME: LocalTime = LocalTime.of(9, 0)

    private val weekdays = mapOf(
        "monday" to DayOfWeek.MONDAY, "mon" to DayOfWeek.MONDAY, "tuesday" to DayOfWeek.TUESDAY, "tue" to DayOfWeek.TUESDAY, "tues" to DayOfWeek.TUESDAY,
        "wednesday" to DayOfWeek.WEDNESDAY, "wed" to DayOfWeek.WEDNESDAY, "thursday" to DayOfWeek.THURSDAY, "thu" to DayOfWeek.THURSDAY, "thur" to DayOfWeek.THURSDAY, "thurs" to DayOfWeek.THURSDAY,
        "friday" to DayOfWeek.FRIDAY, "fri" to DayOfWeek.FRIDAY, "saturday" to DayOfWeek.SATURDAY, "sat" to DayOfWeek.SATURDAY, "sunday" to DayOfWeek.SUNDAY, "sun" to DayOfWeek.SUNDAY,
        "الاثنين" to DayOfWeek.MONDAY, "الاتنين" to DayOfWeek.MONDAY, "الثلاثاء" to DayOfWeek.TUESDAY, "الثلاثا" to DayOfWeek.TUESDAY, "التلات" to DayOfWeek.TUESDAY, "الثلوث" to DayOfWeek.TUESDAY,
        "الاربعاء" to DayOfWeek.WEDNESDAY, "الاربعا" to DayOfWeek.WEDNESDAY, "الخميس" to DayOfWeek.THURSDAY, "الجمعه" to DayOfWeek.FRIDAY, "السبت" to DayOfWeek.SATURDAY, "الاحد" to DayOfWeek.SUNDAY,
    )
    private val months = buildMap {
        val en = listOf("january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december")
        en.forEachIndexed { i, m -> put(m, i + 1); put(m.take(3), i + 1) }
        put("sept", 9)
        listOf("يناير", "فبراير", "مارس", "ابريل", "مايو", "يونيو", "يوليو", "اغسطس", "سبتمبر", "اكتوبر", "نوفمبر", "ديسمبر").forEachIndexed { i, m -> put(m, i + 1) }
        listOf("كانون الثاني", "شباط", "اذار", "نيسان", "ايار", "حزيران", "تموز", "اب", "ايلول", "تشرين الاول", "تشرين الثاني", "كانون الاول").forEachIndexed { i, m -> if (' ' !in m) put(m, i + 1) }
    }
    private val dayUnits = mapOf("day" to 1, "days" to 1, "week" to 7, "weeks" to 7, "يوم" to 1, "ايام" to 1, "يومين" to 2, "اسبوع" to 7, "اسبوعين" to 14, "اسابيع" to 7)
    private val dualUnits = setOf("دقيقتين", "ساعتين", "يومين", "اسبوعين")
    private val units = setOf("minute", "minutes", "min", "mins", "hour", "hours", "hr", "hrs", "second", "seconds", "دقيقه", "دقايق", "ساعه", "ساعات", "ثانيه", "ثواني") + dayUnits.keys - dualUnits
    private val amounts = setOf("half", "quarter", "نص", "نصف", "ربع")
    private val strong = setOf(
        "today", "tonight", "tomorrow", "tmrw", "noon", "midnight", "midday", "morning", "afternoon", "evening", "am", "pm", "a.m", "p.m", "a.m.", "p.m.", "o'clock",
        "اليوم", "الليله", "غدا", "غد", "بكره", "بكرا", "الصبح", "صباحا", "الظهر", "ظهرا", "العصر", "عصرا", "المغرب", "المساء", "مساء", "بالليل", "ليلا", "الفجر", "الساعه",
    )
    private val clockPrepositions = setOf("at", "الساعه")
    private val arHourWords = setOf("الواحده", "الثانيه", "الثالثه", "الرابعه", "الخامسه", "السادسه", "السابعه", "الثامنه", "التاسعه", "العاشره", "الحاديه", "عشر")
    private val prepositions = setOf("at", "in", "on", "after", "within", "by", "the", "next", "this", "coming", "day", "quarter", "half", "بعد", "خلال", "يوم", "في", "علي", "نص", "نصف", "ربع", "منتصف")
    /** Prepositions that begin a time phrase, so one in the middle means an earlier word was not part of it. */
    private val starters = setOf("at", "in", "on", "after", "within", "by", "بعد", "خلال", "يوم", "في", "علي")
    private val weak = prepositions + units + setOf("a", "an", "and", "of", "from", "now", "to", "past", "later", "ونص", "ونصف", "وربع", "الا", "ص", "م", "القادم", "القادمه", "الجاي", "الجايه", "المقبل", "من", "الان", "عشر")
    /** Weak words that may end a time phrase. */
    private val trailing = setOf("now", "later", "ونص", "ونصف", "وربع", "ربع", "نص", "ص", "م", "القادم", "القادمه", "الجاي", "الجايه", "المقبل", "الان", "عشر", "hour", "minutes") +
        (1..59).map { it.toString() } + setOf("thirty", "fifteen", "forty", "twenty", "ten", "five")
}
