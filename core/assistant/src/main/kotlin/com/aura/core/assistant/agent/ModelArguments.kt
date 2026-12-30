package com.aura.core.assistant.agent

import com.aura.core.assistant.plan.EverydayPlanner
import com.aura.core.assistant.text.TextNormalizer
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.DayOfWeek
import java.time.ZonedDateTime

/**
 * Goes over the arguments a model gave a tool before the phone sees them. Times become exact
 * stamps, worked out here from the model's words and the user's own, because small models are poor
 * at dates; what can't be read is sent back with how to write it.
 */
internal object ModelArguments {
    /** [error]: what is wrong with them, for the model to try again. */
    data class Settled(val args: JsonObject, val error: String? = null)

    /** [said]: what the user asked for. */
    fun settle(call: AgentCall, said: String, now: ZonedDateTime, weekend: Set<DayOfWeek> = Repeat.WEEKEND): Settled {
        fun wrong(why: String) = Settled(call.args, why)
        return when (call.tool) {
            "add_reminder" -> {
                val repeat = call.str("repeat")?.takeUnless(::none)?.let { Repeat.parse(it, weekend) ?: return wrong(HOW_OFTEN) }
                if (UNTIL_SOMETHING.containsMatchIn(TextNormalizer.normalize(call.str("at").orEmpty()))) return wrong("at must be the time itself: find out when that is with list_events, and work it out from there")
                val at = moment(call.str("at").orEmpty(), said, repeat, now) ?: return wrong("at must be a date and time like 2026-12-21 09:30, or 'in 20 minutes'")
                if (!at.isAfter(now)) return wrong("that time has passed; it is ${EverydayPlanner.STAMP.format(now)} now")
                Settled(call.args.with("at" to EverydayPlanner.STAMP.format(at), "repeat" to repeat?.toString(), "text" to untimed(call.str("text").orEmpty(), at, now)))
            }
            "add_event" -> {
                val repeat = call.str("repeat")?.takeUnless(::none)?.let { Repeat.parse(it, weekend) ?: return wrong(HOW_OFTEN) }
                if (repeat != null && repeat.rrule() == null) return wrong("calendars repeat by the day at most; use add_reminder for something within a day")
                val start = moment(call.str("start").orEmpty(), said, repeat, now) ?: return wrong("start must be a date and time like 2026-12-21 09:30")
                val allDay = call.bool("all_day") == true
                if (if (allDay) start.toLocalDate() < now.toLocalDate() else !start.isAfter(now)) return wrong("that time has passed; it is ${EverydayPlanner.STAMP.format(now)} now")
                // "10:30" after a start on Monday is Monday's.
                val end = call.str("end")?.let { AgentTime.parse(it, start) ?: return wrong("end must be a date and time like 2026-12-21 10:30") }?.takeIf { it.isAfter(start) }
                fun write(z: ZonedDateTime) = if (allDay) z.toLocalDate().toString() else EverydayPlanner.STAMP.format(z)
                Settled(call.args.with("start" to write(start), "end" to end?.let(::write), "repeat" to repeat?.toString(), "title" to untimed(call.str("title").orEmpty(), start, now)))
            }
            "list_events", "weather" -> {
                val days = call.str("when")?.takeUnless { ANY_TIME.matches(TextNormalizer.normalize(it)) }?.let { AgentTime.days(it, now) ?: return wrong("'when' names days: today, tomorrow, friday, this week") }
                Settled(call.args.with("when" to days?.let { "${it.start} to ${it.endInclusive}" }))
            }
            "set_volume", "set_brightness" -> if (call.int("percent") == null && call.str("change") == null) wrong("give percent or change") else Settled(call.args)
            else -> Settled(call.args)
        }
    }

    /** When it is due, the first time if it comes back every [repeat]. */
    private fun moment(given: String, said: String, repeat: Repeat?, now: ZonedDateTime): ZonedDateTime? {
        if (repeat == null) return AgentTime.forModel(given, said, now)
        // Of a series the clock time counts; its first day follows from the days it falls on.
        val first = AgentTime.parse(given, now) ?: AgentTime.forModel(given, said, now) ?: return null
        return repeat.after(first, maxOf(now, first.minusSeconds(1)))
    }

    private const val HOW_OFTEN = "repeat must be like daily, weekdays, weekly, monthly, yearly, mon,wed or every 2 hours"
    private val ANY_TIME = Regex("now|right now|current|currently|any|anytime|all|upcoming|soon|الان|الحين|القادمه")

    /** "1 hour before (the dentist)", "قبل الموعد بساعة": counted from something else than now. */
    private val UNTIL_SOMETHING = Regex("(?:minutes?|hours?|days?|weeks?)\\s+(?:before|prior|earlier|ahead)(?=\\s|$)|(?:^|\\s)قبل\\s+(?:\\S+\\s+){0,4}(?:ب?(?:ساعه|ساعتين|يوم|يومين)|ب\\S+\\s+(?:ساعه|ساعات|دقيقه|دقايق|دقائق|ايام))(?=\\s|$)")

    private fun none(repeat: String) = repeat.trim().lowercase() in setOf("none", "no", "never", "once", "one time", "null")

    /** [text] without the time, when that is the one it is set for: "call mum at 5" set for five needs only "call mum". */
    private fun untimed(text: String, at: ZonedDateTime, now: ZonedDateTime): String {
        val split = AgentTime.split(text) ?: return text
        return if (split.rest.isNotBlank() && AgentTime.parse(split.time, now) == at) split.rest else text
    }

    /** These arguments with others in their place; a null one is taken out. */
    private fun JsonObject.with(vararg changes: Pair<String, String?>): JsonObject {
        val out = LinkedHashMap<String, JsonElement>(this)
        for ((k, v) in changes) if (v == null) out.remove(k) else out[k] = JsonPrimitive(v)
        return JsonObject(out)
    }
}
