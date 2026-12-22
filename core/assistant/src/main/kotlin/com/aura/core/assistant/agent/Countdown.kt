package com.aura.core.assistant.agent

import com.aura.core.assistant.text.TextNormalizer
import java.time.LocalDate
import java.time.ZonedDateTime
import java.time.chrono.HijrahDate
import java.time.temporal.ChronoField

/** The next date of the holidays people count the days to. */
object Countdown {
    /** [moon]: the date follows the moon, so the sighting may move it by a day. */
    data class Target(val date: LocalDate, val moon: Boolean = false)

    private val fixed = mapOf(
        (1 to 1) to Regex("^(?:new year(?:'s)?(?: day)?|the new year|(?:ال)?سنه (?:ال)?جديده|راس السنه(?: الميلاديه)?)$"),
        (2 to 14) to Regex("^valentine'?s?(?: day)?$|^(?:عيد|يوم) الحب$"),
        (10 to 31) to Regex("^halloween$"),
        (12 to 24) to Regex("^christmas eve$"),
        (12 to 25) to Regex("^christmas(?: day)?$|^xmas$|^(?:ال)?كريسماس$|^عيد الميلاد$"),
        (12 to 31) to Regex("^new year(?:'s)? eve$"),
        (9 to 23) to Regex("^saudi national day$|^اليوم الوطني(?: السعودي)?$"),
        (2 to 22) to Regex("^saudi founding day$|^يوم التاسيس$"),
    )

    /** Month and day of the Hijri year. */
    private val hijri = mapOf(
        (9 to 1) to Regex("^(?:the\\s+)?(?:ramadan|ramadhan)$|^(?:شهر )?رمضان$"),
        (10 to 1) to Regex("^(?:eid|eid al[- ]?fitr|eid ul[- ]?fitr)$|^عيد الفطر$|^(?:ال)?عيد(?: الصغير)?$"),
        (12 to 10) to Regex("^eid al[- ]?adha$|^eid ul[- ]?adha$|^عيد (?:الاضحي|الاضحيه)$|^العيد الكبير$"),
        (12 to 9) to Regex("^(?:day of )?arafah?(?: day)?$|^(?:يوم )?عرفه$|^وقفه عرفه$"),
        (1 to 1) to Regex("^(?:islamic|hijri) new year$|^(?:السنه|راس السنه) الهجريه$"),
        (1 to 10) to Regex("^ashura$|^(?:يوم )?عاشوراء?$"),
    )

    /** The next [words], when they name one of these days. */
    fun holiday(words: String, now: ZonedDateTime): Target? {
        val t = TextNormalizer.normalize(words)
        val today = now.toLocalDate()
        fixed.entries.firstOrNull { it.value.matches(t) }?.key?.let { (m, d) ->
            val date = LocalDate.of(today.year, m, d)
            return Target(if (date.isBefore(today)) date.plusYears(1) else date)
        }
        hijri.entries.firstOrNull { it.value.matches(t) }?.key?.let { (m, d) ->
            val year = HijrahDate.from(today).get(ChronoField.YEAR)
            for (y in year..year + 1) LocalDate.from(HijrahDate.of(y, m, d)).let { if (!it.isBefore(today)) return Target(it, moon = true) }
        }
        return null
    }

    /** A holiday, or any later day [words] name ("friday", "5 march"). */
    fun find(words: String, now: ZonedDateTime): Target? = holiday(words, now) ?: AgentTime.days(words, now)?.start?.takeIf { it.isAfter(now.toLocalDate()) }?.let { Target(it) }
}
