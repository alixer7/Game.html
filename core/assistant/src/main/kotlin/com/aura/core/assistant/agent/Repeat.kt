package com.aura.core.assistant.agent

import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import java.time.DayOfWeek
import java.time.LocalTime
import java.time.ZonedDateTime
import java.time.temporal.ChronoUnit

/** How often a reminder, event or alarm comes back: [every] so many [unit]s, or on certain [days] of the week. */
data class Repeat(val unit: Every, val every: Int = 1, val days: Set<DayOfWeek> = emptySet()) {
    enum class Every(val word: String, internal val chrono: ChronoUnit) {
        Minute("minute", ChronoUnit.MINUTES), Hour("hour", ChronoUnit.HOURS), Day("day", ChronoUnit.DAYS),
        Week("week", ChronoUnit.WEEKS), Month("month", ChronoUnit.MONTHS), Year("year", ChronoUnit.YEARS),
    }

    /**
     * The first time later than [now] in the series that began at [first]. Counting from the first
     * time, not the last, keeps the 31st of every month from sliding to the 28th after February.
     */
    fun after(first: ZonedDateTime, now: ZonedDateTime): ZonedDateTime {
        if (days.isNotEmpty()) {
            var z = first.plusDays(ChronoUnit.DAYS.between(first, now).coerceAtLeast(0))
            while (!z.isAfter(now) || z.dayOfWeek !in days) z = z.plusDays(1)
            return z
        }
        var n = (unit.chrono.between(first, now) / every).coerceAtLeast(0)
        while (true) {
            val z = first.plus(n * every, unit.chrono)
            if (z.isAfter(now)) return z
            n++
        }
    }

    /**
     * When the series is due for the first time, given the clock time or day said with it. Without
     * one, "every two hours" counts from now and "every monday" means the morning; for "every month"
     * there is nothing to go by, so null.
     */
    fun start(time: String?, now: ZonedDateTime): ZonedDateTime? {
        val daily = unit == Every.Day || days.isNotEmpty()
        if (time == null) return when {
            unit == Every.Minute || unit == Every.Hour -> now.plus(every.toLong(), unit.chrono).withNano(0)
            daily -> after(now.toLocalDate().atTime(DEFAULT).atZone(now.zone), now)
            else -> null
        }
        if (daily && AgentTime.days(time, now) == null) {
            // As on any later day, "at 9" is the morning and "at 5" the afternoon.
            val clock = AgentTime.parse("tomorrow $time", now)?.toLocalTime() ?: return null
            return after(now.toLocalDate().atTime(clock).atZone(now.zone), now)
        }
        return AgentTime.parse(time, now)?.let { after(it, now) }
    }

    /** The weekdays it falls on, for an alarm clock; null when it doesn't go by them. */
    fun weekdays(): Set<DayOfWeek>? = days.ifEmpty { if (unit == Every.Day && every == 1) DayOfWeek.entries.toSet() else null }

    /** The calendar's own notation; null for repeats within a day, which calendars don't keep. */
    fun rrule(): String? {
        val interval = if (every > 1) ";INTERVAL=$every" else ""
        return when {
            days.isNotEmpty() -> "FREQ=WEEKLY;BYDAY=" + days.sorted().joinToString(",") { it.name.take(2) }
            unit == Every.Day -> "FREQ=DAILY$interval"
            unit == Every.Week -> "FREQ=WEEKLY$interval"
            unit == Every.Month -> "FREQ=MONTHLY$interval"
            unit == Every.Year -> "FREQ=YEARLY$interval"
            else -> null
        }
    }

    /** "daily", "weekly", "mon,wed", "every 2 hours": how it is written in tool calls and stored. */
    override fun toString(): String = when {
        days.isNotEmpty() -> days.sorted().joinToString(",") { it.name.take(3).lowercase() }
        every > 1 -> "every $every ${unit.word}s"
        else -> when (unit) {
            Every.Minute -> "every minute"
            Every.Hour -> "hourly"
            Every.Day -> "daily"
            Every.Week -> "weekly"
            Every.Month -> "monthly"
            Every.Year -> "yearly"
        }
    }

    /** What is left of a request once its repeat is taken out ("at 9 to drink water"), and the words [said] for it. */
    data class Found(val rest: String, val repeat: Repeat, val said: String)

    companion object {
        private val DEFAULT: LocalTime = LocalTime.of(9, 0)
        val WEEKEND = setOf(DayOfWeek.SATURDAY, DayOfWeek.SUNDAY)

        /** Reads what [toString] writes and the likes of it; null when it names no repeat. */
        fun parse(code: String, weekend: Set<DayOfWeek> = WEEKEND): Repeat? {
            val c = code.trim().lowercase()
            if (c.isEmpty() || c == "none" || c == "never" || c == "once") return null
            val named = c.split(Regex("[,\\s]+|and")).filter { it.isNotEmpty() }.map { w -> DayOfWeek.entries.firstOrNull { it.name.lowercase().startsWith(w.removeSuffix("s")) && w.length >= 3 } }
            if (named.isNotEmpty() && named.all { it != null }) return Repeat(Every.Week, days = named.filterNotNull().toSet())
            return find(c, weekend)?.repeat
        }

        /** Finds a repeat in [text]: "every day at 9", "on mondays", "كل يوم خميس", "every 2 hours". */
        fun find(text: String, weekend: Set<DayOfWeek> = WEEKEND): Found? {
            val mapped = TextNormalizer.normalizeMapped(text)
            for (f in finders) {
                val m = f.regex.find(mapped.text) ?: continue
                val (repeat, keep) = f.read(m, weekend) ?: continue
                val range = mapped.originalRange(m.range.first, m.range.last + 1)
                val rest = text.replaceRange(range.first, range.last + 1, if (keep.isEmpty()) " " else " $keep ")
                return Found(rest.replace(Regex("\\s+"), " ").trim(), repeat, text.substring(range.first, range.last + 1).trim())
            }
            return null
        }

        private class Finder(pattern: String, val read: (MatchResult, Set<DayOfWeek>) -> Pair<Repeat, String>?) {
            val regex = Regex("(?:^|(?<=\\s))(?:$pattern)(?=\\s|$)")
        }

        private const val DAY_EN = "(?:mon|tues|wednes|thurs|fri|satur|sun)day"
        private const val DAY_AR = "(?:ال)?(?:احد|اثنين|اتنين|ثلاثاء|ثلاثا|تلات|اربعاء|اربعا|خميس|جمعه|سبت)"
        private val dayWords = listOf(
            "mon" to DayOfWeek.MONDAY, "tues" to DayOfWeek.TUESDAY, "wednes" to DayOfWeek.WEDNESDAY, "thurs" to DayOfWeek.THURSDAY, "fri" to DayOfWeek.FRIDAY, "satur" to DayOfWeek.SATURDAY, "sun" to DayOfWeek.SUNDAY,
            "اثنين" to DayOfWeek.MONDAY, "اتنين" to DayOfWeek.MONDAY, "ثلاثا" to DayOfWeek.TUESDAY, "تلات" to DayOfWeek.TUESDAY, "اربعا" to DayOfWeek.WEDNESDAY, "خميس" to DayOfWeek.THURSDAY, "جمعه" to DayOfWeek.FRIDAY, "سبت" to DayOfWeek.SATURDAY, "احد" to DayOfWeek.SUNDAY,
        )

        private fun day(word: String): DayOfWeek = dayWords.first { it.first in word }.second

        private fun onDays(m: MatchResult): Pair<Repeat, String> = Repeat(Every.Week, days = dayWords.filter { it.first in m.value }.map { it.second }.toSet()) to ""

        private val units = mapOf(
            "minute" to Every.Minute, "hour" to Every.Hour, "day" to Every.Day, "week" to Every.Week, "month" to Every.Month, "year" to Every.Year,
            "دقيقه" to Every.Minute, "دقايق" to Every.Minute, "ساعه" to Every.Hour, "ساعات" to Every.Hour, "يوم" to Every.Day, "ايام" to Every.Day, "اسبوع" to Every.Week, "اسابيع" to Every.Week,
            "شهر" to Every.Month, "شهور" to Every.Month, "اشهر" to Every.Month, "سنه" to Every.Year, "سنوات" to Every.Year, "سنين" to Every.Year, "عام" to Every.Year,
        )
        private val pairs = mapOf("دقيقتين" to Every.Minute, "ساعتين" to Every.Hour, "يومين" to Every.Day, "اسبوعين" to Every.Week, "شهرين" to Every.Month, "سنتين" to Every.Year)
        private val parts = mapOf(
            "morning" to "in the morning", "afternoon" to "in the afternoon", "evening" to "in the evening", "night" to "at night",
            "صباح" to "الصبح", "صبح" to "الصبح", "فجر" to "الفجر", "ظهر" to "الظهر", "عصر" to "العصر", "مغرب" to "المغرب", "مساء" to "المساء", "ليله" to "بالليل", "ليل" to "بالليل",
        )

        /** Tried in order: "كل يوم خميس" is Thursdays, not every day. */
        private val finders = listOf(
            Finder("(?:on\\s+)?the\\s+(\\d{1,2}(?:st|nd|rd|th)?)\\s+(?:day\\s+)?of\\s+(?:every|each)\\s+month|(?:every|each)\\s+month\\s+on\\s+the\\s+(\\d{1,2}(?:st|nd|rd|th)?)|يوم\\s+(\\d{1,2})\\s+(?:من\\s+|في\\s+)?كل\\s+شهر|كل\\s+شهر\\s+يوم\\s+(\\d{1,2})") { m, _ ->
                val day = m.groupValues.drop(1).first { it.isNotEmpty() }.filter { it.isDigit() }.toInt()
                if (day in 1..31) Repeat(Every.Month) to "on the ${ordinal(day)}" else null
            },
            // "every day from sunday to thursday", "sunday to thursday every week"
            Finder("(?:(?:every|each)\\s+(?:day\\s+)?|daily\\s+)(?:from\\s+)?($DAY_EN)\\s*(?:to|through|till|until|-|–)\\s*($DAY_EN)|(?:from\\s+)?(monday)\\s*(?:to|through|till|-|–)\\s*(friday)|كل\\s+(?:يوم\\s+)?من\\s+(?:يوم\\s+)?($DAY_AR)\\s+(?:(?:الي|لين|حتي)\\s+(?:يوم\\s+)?|ل(?:يوم\\s+)?)($DAY_AR)") { m, _ ->
                val (from, to) = m.groupValues.drop(1).filter { it.isNotEmpty() }.map(::day)
                Repeat(Every.Week, days = generateSequence(from) { it.plus(1) }.takeWhile { it != to }.toSet() + to) to ""
            },
            Finder("(?:every\\s+week|weekly|each\\s+week)\\s+on\\s+$DAY_EN(?:\\s+(?:and\\s+)?$DAY_EN)*") { m, _ -> onDays(m) },
            Finder("(?:every|each)\\s+$DAY_EN(?:\\s+(?:and\\s+)?(?:every\\s+)?$DAY_EN)*|(?:on\\s+)?${DAY_EN}s(?:\\s+(?:and\\s+)?(?:on\\s+)?${DAY_EN}s)*") { m, _ -> onDays(m) },
            Finder("كل\\s+(?:يوم\\s+)?$DAY_AR(?:\\s+و\\s*(?:كل\\s+)?(?:يوم\\s+)?$DAY_AR)*") { m, _ -> onDays(m) },
            Finder("(?:on\\s+|every\\s+|each\\s+)?(?:weekdays|workdays|work\\s+days|weekday|workday|work\\s+day)|(?:في\\s+|كل\\s+)?(?:ايام|يوم)\\s+(?:العمل|الدوام|عمل|دوام)") { _, weekend ->
                Repeat(Every.Week, days = DayOfWeek.entries.toSet() - weekend) to ""
            },
            Finder("(?:on\\s+|every\\s+|each\\s+)weekends?|weekends|كل\\s+(?:ويكند|نهايه\\s+اسبوع)") { _, weekend -> Repeat(Every.Week, days = weekend) to "" },
            Finder("(?:every|each)\\s+(morning|afternoon|evening|night)|كل\\s+(?:يوم\\s+)?(?:ال)?(صباح|صبح|فجر|ظهر|عصر|مغرب|مساء|ليله|ليل)") { m, _ ->
                Repeat(Every.Day) to parts.getValue(m.groupValues.drop(1).first { it.isNotEmpty() })
            },
            Finder("(?:every|each)\\s+(?:half\\s+(?:an\\s+)?hour|half-hour)|كل\\s+(?:نص|نصف)\\s+ساعه") { _, _ -> Repeat(Every.Minute, 30) to "" },
            Finder("كل\\s+ربع\\s+ساعه|(?:every|each)\\s+quarter\\s+(?:of\\s+an\\s+)?hour") { _, _ -> Repeat(Every.Minute, 15) to "" },
            Finder("كل\\s+(${pairs.keys.joinToString("|")})") { m, _ -> Repeat(pairs.getValue(m.groupValues[1]), 2) to "" },
            Finder("(?:every|each|كل)\\s+(?:(other|second|single|\\p{L}+|\\d+)\\s+)?(minute|hour|day|week|month|year|${units.keys.filter { it[0] > 'z' }.joinToString("|")})s?") { m, _ ->
                val n = when (val w = m.groupValues[1]) {
                    "", "single" -> 1
                    "other", "second" -> 2
                    else -> Numbers.token(w)?.toInt()
                }
                if (n == null || n !in 1..1000) null else Repeat(units.getValue(m.groupValues[2]), n) to ""
            },
            Finder("everyday|daily|يوميا") { _, _ -> Repeat(Every.Day) to "" },
            Finder("nightly") { _, _ -> Repeat(Every.Day) to "at night" },
            Finder("hourly") { _, _ -> Repeat(Every.Hour) to "" },
            Finder("weekly|اسبوعيا") { _, _ -> Repeat(Every.Week) to "" },
            Finder("monthly|شهريا") { _, _ -> Repeat(Every.Month) to "" },
            Finder("yearly|annually|سنويا") { _, _ -> Repeat(Every.Year) to "" },
        )

        fun ordinal(n: Int): String = "$n" + if (n % 100 in 11..13) "th" else when (n % 10) { 1 -> "st"; 2 -> "nd"; 3 -> "rd"; else -> "th" }
    }
}
