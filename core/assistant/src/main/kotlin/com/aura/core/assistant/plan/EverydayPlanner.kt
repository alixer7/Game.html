package com.aura.core.assistant.plan

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.Calculator
import com.aura.core.assistant.agent.Countdown
import com.aura.core.assistant.agent.Lists
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.agent.Report
import com.aura.core.assistant.agent.Reports
import com.aura.core.assistant.agent.Units
import com.aura.core.assistant.agent.WorldTime
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.Everyday
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.NameMatch
import com.aura.core.assistant.text.Phonetic
import com.aura.core.assistant.text.TextMatch
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.assistant.text.TimeWords
import com.aura.core.model.action.AuraDestination
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.Clock
import java.time.Duration
import java.time.LocalTime
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit
import java.util.Locale

/** Questions Luma asks to complete an [Everyday] request. */
sealed interface EverydayPending : Pending {
    data class RemindWhat(val time: String?, val repeat: Repeat? = null) : EverydayPending
    data class RemindWhen(val text: String, val repeat: Repeat? = null) : EverydayPending
    data object NoteText : EverydayPending
    data class EventWhat(val time: String?, val repeat: Repeat? = null) : EverydayPending
    /** [day]: the day already named, when only the hour is missing. */
    data class EventWhen(val title: String, val day: String?, val repeat: Repeat? = null) : EverydayPending
    data class ListItems(val list: String?) : EverydayPending
    /** An alarm for one later day, which clock apps don't take: every such weekday, or a reminder. */
    data class AlarmDay(val alarm: Intent.Alarm, val at: ZonedDateTime) : EverydayPending
    data class ReplyText(val to: NotificationRef) : EverydayPending
    data class PickReply(val candidates: List<NotificationRef>, val text: String?) : EverydayPending
    data class PickReminder(val candidates: List<ReminderRef>) : EverydayPending
    data class PickNote(val candidates: List<NoteRef>) : EverydayPending
    data class WeatherConsent(val ask: Everyday.Weather, val needsPlace: Boolean) : EverydayPending
    data class WeatherPlace(val ask: Everyday.Weather, val consent: Boolean) : EverydayPending
    /** Something Luma offered to do: [steps] on a yes. */
    data class Offer(val steps: List<PlannedStep>) : EverydayPending
}

/**
 * Plans the [Everyday] requests: works out the times they name, finds the reminder, note, event or
 * message they mean, and asks for whatever is missing. Each becomes a call of one of Luma's agent
 * tools, so "add a reminder" is carried out the same way whether the user or a model asks for it.
 *
 * [splitApp] takes the app off the end of "Fairuz on Spotify"; [message] plans a new message, for a
 * reply to someone who has none waiting.
 */
internal class EverydayPlanner(
    private val directory: DeviceDirectory,
    private val clock: Clock,
    private val settings: () -> PlannerSettings,
    private val splitApp: (String) -> Pair<String, AppRef>?,
    private val message: (who: String, body: String?, lang: Lang) -> PlanResult,
) {
    private fun now(): ZonedDateTime = ZonedDateTime.now(clock)
    private fun reports(lang: Lang) = Reports(lang, now(), settings().use24h)
    private fun t(lang: Lang, en: String, ar: String) = if (lang == Lang.Ar) ar else en

    fun plan(i: Everyday, lang: Lang): PlanResult = when (i) {
        is Everyday.Remind -> remind(i.body, lang)
        Everyday.Reminders -> run(lang, "list_reminders")
        is Everyday.CancelReminder -> cancelReminder(i, lang)
        is Everyday.AddNote -> if (i.text == null) ask("note_what", EverydayPending.NoteText) else run(lang, "add_note", "text" to i.text)
        is Everyday.FindNotes -> run(lang, "find_notes", "query" to i.about)
        is Everyday.DeleteNote -> deleteNote(i.about, lang)
        is Everyday.AddToList -> addToList(i.items, i.list, lang)
        is Everyday.RemoveFromList -> run(lang, "remove_from_list", "item" to i.item, "list" to i.list)
        is Everyday.ShowList -> run(lang, "show_list", "list" to i.list)
        is Everyday.ClearList -> run(lang, "remove_from_list", "item" to "all", "list" to i.list)
        is Everyday.Agenda -> run(lang, "list_events", "when" to span(i.days), "about" to i.about, "next" to i.next.takeIf { it })
        is Everyday.AddEvent -> addEvent(listOfNotNull(i.what, i.time).joinToString(" "), lang)
        is Everyday.Volume -> run(lang, "set_volume", "stream" to i.stream.name.lowercase(), "percent" to i.percent, "change" to i.change)
        is Everyday.Brightness -> run(lang, "set_brightness", "percent" to i.percent, "change" to i.change)
        is Everyday.Ringer -> run(lang, "set_ringer", "mode" to i.mode.name.lowercase())
        is Everyday.Switch -> switch(i, lang)
        is Everyday.SwitchState -> run(lang, "check_setting", "setting" to AgentTools.settingName(i.what))
        Everyday.PowerMenu -> run(lang, "power_menu")
        is Everyday.ScreenTimeout -> run(lang, "set_screen_timeout", "seconds" to i.seconds)
        is Everyday.Media -> run(lang, "media", "action" to when (i.command) { MediaCommand.Play -> "play"; MediaCommand.Pause -> "pause"; MediaCommand.Next -> "next"; MediaCommand.Previous -> "previous" })
        Everyday.NowPlaying -> run(lang, "now_playing")
        is Everyday.Play -> play(i.query, lang)
        is Everyday.Calculate -> try {
            PlanResult.Answer(Phrase("calculated", "result" to Calculator.evaluate(i.expression)))
        } catch (_: Calculator.Error) {
            PlanResult.Answer(Phrase("calculate_failed"), Emotion.Sheepish)
        }
        is Everyday.Convert -> Units.convert(i.text, lang)?.let { plain(it) } ?: PlanResult.Answer(Phrase("calculate_failed"), Emotion.Sheepish)
        is Everyday.TimeIn -> timeIn(i.place, lang)
        is Everyday.DaysUntil -> daysUntil(i.what, lang)
        is Everyday.WebSearch -> webSearch(i.query, lang)
        is Everyday.Nearby -> run(lang, "find_places", "query" to i.what)
        is Everyday.Weather -> weather(i, lang)
        is Everyday.Notifications -> run(lang, "list_notifications", "app" to i.app)
        // The user's own order to clear them needs no second yes; a model's does.
        is Everyday.ClearNotifications -> PlanResult.Steps(listOf(step(lang, "clear_notifications", "app" to i.app, risk = Risk.Safe)))
        is Everyday.Reply -> reply(i.who, i.text, lang)
        is Everyday.ReadMessages -> run(lang, "read_messages", "who" to i.who)
        is Everyday.Email -> run(lang, "compose_email", "to" to i.to?.let(::contactName), "subject" to i.subject?.cap(), "body" to i.body?.cap())
        is Everyday.SendFile -> sendFile(i, lang)
        is Everyday.WakeIn -> wakeIn(i.seconds, lang)
        Everyday.MissedCalls -> run(lang, "recent_calls", "missed" to true)
        is Everyday.TakePhoto -> run(lang, "open_camera", "mode" to if (i.video) "video" else if (i.selfie) "selfie" else "photo")
        is Everyday.Clock -> run(lang, "clock", "what" to if (i.timers) "timers" else "alarms", "action" to i.action.name.lowercase())
        is Everyday.Briefing -> run(lang, "briefing", "missed" to i.missed.takeIf { it })
    }

    /** Continues with the answer to a question; null when it does not answer it. */
    fun resume(p: EverydayPending, answer: String, lang: Lang): PlanResult? {
        val said = answer.trim().ifEmpty { return null }
        return when (p) {
            is EverydayPending.RemindWhat -> remind(listOfNotNull(said, p.time).joinToString(" "), lang, p.repeat)
            is EverydayPending.RemindWhen -> when {
                p.repeat != null -> p.repeat.start(AgentTime.split(said)?.time ?: TextNormalizer.normalize(clockWords(said, lang)), now())?.let { reminder(p.text, it, lang, p.repeat) }
                Repeat.find(said, settings().weekend) != null -> remind("${p.text} $said", lang)
                else -> moment(said)?.let { reminder(p.text, it, lang) }
            }
            EverydayPending.NoteText -> run(lang, "add_note", "text" to said)
            is EverydayPending.EventWhat -> addEvent(listOfNotNull(said, p.time).joinToString(" "), lang, known = p.repeat)
            is EverydayPending.EventWhen ->
                if (ALL_DAY.containsMatchIn(TextNormalizer.normalize(said)) && (p.day != null || p.repeat != null)) addEvent("${p.title} ${p.day.orEmpty()}", lang, allDay = true, known = p.repeat)
                else addEvent("${p.title} ${p.day.orEmpty()} ${clockWords(said, lang)}", lang, known = p.repeat).takeUnless { it is PlanResult.Clarify }
            is EverydayPending.ListItems -> addToList(said, p.list, lang)
            is EverydayPending.AlarmDay -> TextNormalizer.normalize(said).let { s ->
                if (Regex("\\b(?:remind|reminder)\\b|ذكر|تذكير").containsMatchIn(s)) choose(p, 1, lang)
                else if (Regex("\\b(?:every|weekly|each)\\b|(?:^|\\s)كل(?=\\s|$)").containsMatchIn(s)) choose(p, 0, lang)
                else OptionPicker.pick(said, labels(p, lang))?.let { choose(p, it, lang) }
            }
            is EverydayPending.ReplyText -> replyTo(p.to, said, lang)
            is EverydayPending.PickReply, is EverydayPending.PickReminder, is EverydayPending.PickNote ->
                OptionPicker.pick(said, labels(p, lang))?.let { choose(p, it, lang) }
            is EverydayPending.WeatherConsent -> if (YES.containsMatchIn(TextNormalizer.normalize(said))) choose(p, 0, lang) else null
            is EverydayPending.WeatherPlace -> weatherAt(p, said, lang)
            is EverydayPending.Offer -> if (YES.containsMatchIn(TextNormalizer.normalize(said))) choose(p, 0, lang) else null
        }
    }

    /** Resolves a tap on option [index]. */
    fun choose(p: EverydayPending, index: Int, lang: Lang): PlanResult? = when (p) {
        is EverydayPending.PickReply -> p.candidates.getOrNull(index)?.let { replyTo(it, p.text, lang) }
        is EverydayPending.PickReminder -> p.candidates.getOrNull(index)?.let { run(lang, "cancel_reminder", "id" to it.id) }
        is EverydayPending.PickNote -> p.candidates.getOrNull(index)?.let { run(lang, "delete_note", "id" to it.id) }
        is EverydayPending.WeatherConsent -> when {
            index != 0 -> PlanResult.Answer(Phrase("cancelled"))
            p.needsPlace && p.ask.place == null -> ask("weather_place", EverydayPending.WeatherPlace(p.ask, consent = true))
            else -> PlanResult.Steps(listOf(step(lang, "weather_setup", "consent" to true), weatherStep(p.ask, lang)))
        }
        is EverydayPending.Offer -> if (index == 0) PlanResult.Steps(p.steps) else PlanResult.Answer(Phrase("cancelled"))
        is EverydayPending.AlarmDay -> if (index == 0) setAlarm(p.alarm, Repeat(Repeat.Every.Week, days = setOf(p.at.dayOfWeek)), lang) else reminder(p.alarm.label ?: t(lang, "Wake up", "حان وقت الاستيقاظ"), p.at, lang)
        else -> null
    }

    private fun labels(p: EverydayPending, lang: Lang): List<String> = when (p) {
        is EverydayPending.PickReply -> p.candidates.map { "${it.title} (${it.app})" }
        is EverydayPending.PickReminder -> p.candidates.map { "${it.text} · ${reports(lang).moment(it.at)}" }
        is EverydayPending.PickNote -> p.candidates.map { it.text.lineSequence().first().take(60) }
        is EverydayPending.AlarmDay -> listOf(
            Names.repeat(Repeat(Repeat.Every.Week, days = setOf(p.at.dayOfWeek)), lang).cap(),
            t(lang, "Remind me ${reports(lang).day(p.at.toLocalDate())}", "ذكّرني ${reports(lang).day(p.at.toLocalDate())}"),
        )
        else -> emptyList()
    }

    // ---- Steps and questions ----------------------------------------------------------------------- //

    /** A step calling [tool] with [args], leaving out the null ones. */
    fun step(lang: Lang, tool: String, vararg args: Pair<String, Any?>, risk: Risk? = null, confirm: Phrase? = null, announce: Phrase? = null): PlannedStep {
        val spec = requireNotNull(AgentTools.find(tool)) { "no tool named $tool" }
        val json = JsonObject(
            args.filter { it.second != null }.associate { (k, v) -> k to when (v) { is Number -> JsonPrimitive(v); is Boolean -> JsonPrimitive(v); else -> JsonPrimitive(v.toString()) } },
        )
        val summary = reports(lang).summary(AgentCall(tool, json))
        return PlannedStep(Action.Agent(tool, json, summary, risk ?: spec.baseRisk, spec.capability, voiceApprovable = true), announce, confirm)
    }

    private fun run(lang: Lang, tool: String, vararg args: Pair<String, Any?>) = PlanResult.Steps(listOf(step(lang, tool, *args)))

    private fun plain(text: String) = PlanResult.Answer(Phrase("plain", "text" to text))
    private fun plain(r: Report) = plain(r.said)

    private fun String.cap() = replaceFirstChar { it.titlecase(Locale.ENGLISH) }

    /** The days [words] name, as the tools take them. */
    private fun span(words: String?): String? = words?.let { AgentTime.days(it, now()) }?.let { "${it.start} to ${it.endInclusive}" }

    /** Offers to look [query] up on the web, for a question Luma has no answer to herself. */
    fun offerWebSearch(query: String, question: Phrase, lang: Lang) =
        PlanResult.Clarify(question, listOf(t(lang, "Search the web", "ابحث في الويب"), t(lang, "No", "لا")), EverydayPending.Offer(webSearch(query, lang).steps))

    private fun ask(key: String, pending: EverydayPending, vararg args: Pair<String, Any?>) = PlanResult.Clarify(Phrase(key, *args), emptyList(), pending)

    private fun pick(key: String, pending: EverydayPending, lang: Lang) = PlanResult.Clarify(Phrase(key), labels(pending, lang), pending)

    // ---- Reminders and notes -------------------------------------------------------------------------- //

    /** [known]: how often, when an earlier question already settled it. */
    private fun remind(body: String?, lang: Lang, known: Repeat? = null): PlanResult {
        if (body == null) return ask("remind_what", EverydayPending.RemindWhat(null, known))
        val found = if (known == null) Repeat.find(body, settings().weekend) else null
        val repeat = known ?: found?.repeat
        if (repeat == null) beforeEvent(body, lang)?.let { return it }
        val said = found?.rest ?: body
        val split = AgentTime.split(said)
        val at = if (repeat != null) repeat.start(split?.time, now()) else split?.let { AgentTime.parse(it.time, now()) }
        // Time words that name no one moment ("the meeting moved from Sunday to Tuesday") belong to the text.
        val text = tidy(if (split != null && at == null && repeat == null) said else split?.rest ?: said) ?: return ask("remind_what", EverydayPending.RemindWhat(split?.time, repeat))
        return if (at == null) ask("remind_when", EverydayPending.RemindWhen(text, repeat), "text" to text) else reminder(text, at, lang, repeat)
    }

    private fun reminder(text: String, at: ZonedDateTime, lang: Lang, repeat: Repeat? = null): PlanResult =
        if (!at.isAfter(now())) ask("time_passed", EverydayPending.RemindWhen(text, repeat))
        else run(lang, "add_reminder", "text" to text, "at" to STAMP.format(at), "repeat" to repeat)

    /** "an hour before my dentist appointment": the time comes from the calendar. */
    private fun beforeEvent(body: String, lang: Lang): PlanResult? {
        val norm = TextNormalizer.normalize(body)
        val (m, slots) = BEFORE.firstNotNullOfOrNull { b -> b.regex.find(norm)?.let { it to b } } ?: return null
        fun group(i: Int) = m.groupValues.getOrNull(i)?.trim()?.ifEmpty { null }.takeIf { i > 0 }
        val event = group(slots.event) ?: return null
        // "before Friday", "before 5pm" are times, not events.
        if (AgentTime.parse(event, now()) != null) return null
        val lead = group(slots.lead)?.let { TimeWords.duration(it) }
        val what = tidy((group(slots.what) ?: group(slots.then))?.let { TextNormalizer.recoverOriginal(it, body) }.orEmpty())
        val events = when (val l = directory.events(EVENT_DAYS)) {
            is Lookup.PermissionMissing -> return run(lang, "list_events")
            is Lookup.Ok -> l.items.filter { it.start.isAfter(now()) }
        }
        val found = TextMatch.find(event, events) { it.title }.minByOrNull { it.start }
            ?: events.takeIf { ANY_EVENT.matches(event) }?.minByOrNull { it.start }
            ?: return ask("event_not_found_when", EverydayPending.RemindWhen(what ?: tidy(TextNormalizer.recoverOriginal(event, body)) ?: event), "query" to TextNormalizer.recoverOriginal(event, body))
        val at = found.start.minusSeconds((lead ?: DEFAULT_LEAD_S).toLong())
        return reminder(what ?: eventLabel(found, lang), at, lang)
    }

    private fun eventLabel(e: EventRef, lang: Lang) = "${e.title} ${t(lang, "at", "الساعة")} ${reports(lang).time(e.start)}"

    private fun cancelReminder(i: Everyday.CancelReminder, lang: Lang): PlanResult {
        val all = directory.reminders().sortedBy { it.at }
        if (all.isEmpty()) return PlanResult.Answer(Phrase("reminders_none"))
        if (i.all) return PlanResult.Steps(
            listOf(step(lang, "cancel_reminder", "id" to "all", risk = Risk.Sensitive.takeIf { all.size > 1 }, confirm = Phrase("confirm_cancel_reminders", "count" to all.size).takeIf { all.size > 1 })),
        )
        val found = if (i.about == null) all else TextMatch.find(i.about, all) { it.text }.ifEmpty { atTime(i.about, all) }
        return when (found.size) {
            0 -> PlanResult.Answer(Phrase("reminder_not_found", "query" to i.about), Emotion.Confused)
            1 -> run(lang, "cancel_reminder", "id" to found[0].id)
            else -> pick("which_reminder", EverydayPending.PickReminder(found.take(MAX_OPTIONS)), lang)
        }
    }

    /** "my 5pm reminder", "tomorrow's reminder". */
    private fun atTime(words: String, all: List<ReminderRef>): List<ReminderRef> {
        val w = words.replace(Regex("'s$"), "")
        val clock = AgentTime.parse(w, now())?.takeIf { AgentTime.hasClock(w, now()) }
        val days = AgentTime.days(w, now())
        return all.filter { r -> (clock != null || days != null) && (clock == null || (r.at.hour == clock.hour && r.at.minute == clock.minute)) && (days == null || r.at.toLocalDate() in days) }
    }

    private fun deleteNote(about: String?, lang: Lang): PlanResult {
        val all = directory.notes()
        if (all.isEmpty()) return PlanResult.Answer(Phrase("notes_none"))
        val newest = about != null && Regex("^(?:last|latest|newest|the last|اخر|الاخيره|احدث)$").matches(about)
        val found = when {
            newest -> all.sortedByDescending { it.created }.take(1)
            about == null -> all.sortedByDescending { it.created }
            else -> TextMatch.find(about, all) { it.text }
        }
        return when (found.size) {
            0 -> PlanResult.Answer(Phrase("note_not_found", "query" to about), Emotion.Confused)
            1 -> run(lang, "delete_note", "id" to found[0].id)
            else -> pick("which_note", EverydayPending.PickNote(found.take(MAX_OPTIONS)), lang)
        }
    }

    // ---- The calendar ------------------------------------------------------------------------------------ //

    private fun addEvent(said: String, lang: Lang, allDay: Boolean = false, known: Repeat? = null): PlanResult {
        val found = if (known == null) Repeat.find(said, settings().weekend) else null
        // Calendars repeat by the day at most: "every two hours" is work for a reminder.
        if (found != null && found.repeat.rrule() == null) return remind(said, lang)
        val now = now()
        val text = found?.rest ?: said
        val once = AgentTime.span(text, now)
        // "10" of a meeting every Sunday is ten in the morning, whatever the time is now.
        val span = if (once != null && (known ?: found?.repeat) != null && AgentTime.days(once.time, now) == null) AgentTime.span("$text ${t(lang, "tomorrow", "غدا")}", now) ?: once else once
        val title = tidy(span?.rest ?: text)?.cap()
        var repeat = known ?: found?.repeat
        if (title == null) return ask("event_what", EverydayPending.EventWhat(span?.time, repeat))
        val name = TextNormalizer.normalize(title)
        if (repeat == null && YEARLY.containsMatchIn(name)) repeat = Repeat(Repeat.Every.Year)
        val dated = allDay || WHOLE_DAYS.containsMatchIn(name)
        val midnight = now.truncatedTo(ChronoUnit.DAYS)
        if (span == null) return when {
            repeat?.weekdays() == null -> ask("event_when", EverydayPending.EventWhen(title, null, repeat), "title" to title)
            // "gym every monday": the days are known, only the hour is missing.
            !dated -> ask("event_hour", EverydayPending.EventWhen(title, null, repeat), "title" to title, "day" to Names.repeat(repeat, lang))
            else -> run(lang, "add_event", "title" to title, "start" to repeat.after(midnight, midnight.minusSeconds(1)).toLocalDate(), "all_day" to true, "repeat" to repeat)
        }
        val timed = AgentTime.hasClock(span.time, now) || span.end != null
        // Counted from today where only the hour was said, so today's still counts when it is ahead.
        val first = if (span !== once) span.start.minusDays(1) else span.start
        val start = repeat?.after(first, if (timed) now else midnight.minusSeconds(1)) ?: span.start
        return when {
            !timed && !dated -> ask("event_hour", EverydayPending.EventWhen(title, span.time, repeat), "title" to title, "day" to reports(lang).day(start.toLocalDate()))
            !timed -> run(lang, "add_event", "title" to title, "start" to start.toLocalDate(), "all_day" to true, "repeat" to repeat)
            !start.isAfter(now) -> ask("time_passed", EverydayPending.EventWhen(title, null, repeat))
            else -> run(lang, "add_event", "title" to title, "start" to STAMP.format(start), "end" to span.end?.let { STAMP.format(start.plus(Duration.between(span.start, it))) }, "repeat" to repeat)
        }
    }

    // ---- Alarms ------------------------------------------------------------------------------------------- //

    private fun setAlarm(i: Intent.Alarm, repeat: Repeat?, lang: Lang): PlanResult {
        val time = Phrases.timeOfDay(i.hour, i.minute, lang, settings().use24h)
        val done = if (repeat == null) Phrase("alarm_set", "time" to time) else Phrase("alarm_set_days", "time" to time, "days" to Names.repeat(repeat, lang))
        return PlanResult.Steps(listOf(PlannedStep(Action.SetAlarm(i.hour, i.minute, i.label, repeat?.toString()), done = done)))
    }

    /**
     * Clock apps take a time, and weekdays to repeat it on, but no date. An alarm rings the next time
     * that hour comes, so one for a later day has to be asked about instead of ringing too early.
     */
    fun alarm(i: Intent.Alarm, lang: Lang): PlanResult {
        val on = i.on ?: return setAlarm(i, null, lang)
        val now = now()
        val clock = LocalTime.of(i.hour, i.minute)
        val next = now.toLocalDate().atTime(clock).atZone(now.zone).let { if (it.isAfter(now)) it else it.plusDays(1) }
        val repeat = Repeat.find(on, settings().weekend)?.repeat
        if (repeat != null) {
            if (repeat.weekdays() != null) return setAlarm(i, repeat, lang)
            val step = step(lang, "add_reminder", "text" to (i.label ?: t(lang, "Wake up", "حان وقت الاستيقاظ")), "at" to STAMP.format(next), "repeat" to repeat)
            return PlanResult.Clarify(Phrase("alarm_repeat", "days" to Names.repeat(repeat, lang)), listOf(t(lang, "Remind me", "ذكّرني"), t(lang, "No", "لا")), EverydayPending.Offer(listOf(step)))
        }
        val day = AgentTime.days(on, now)?.start ?: return setAlarm(i, null, lang)
        // Said after midnight, "tomorrow at 7" is the morning about to come.
        val upLate = now.hour < 4 && i.hour < 12 && day == now.toLocalDate().plusDays(1) && next.toLocalDate() == now.toLocalDate()
        if (day == next.toLocalDate() || upLate) return setAlarm(i, null, lang)
        val pending = EverydayPending.AlarmDay(i, day.atTime(clock).atZone(now.zone))
        val often = Names.repeat(Repeat(Repeat.Every.Week, days = setOf(day.dayOfWeek)), lang)
        return PlanResult.Clarify(Phrase("alarm_day", "often" to often, "when" to reports(lang).day(day)), labels(pending, lang), pending)
    }

    /** Under an hour a timer, which shows the time left; longer an alarm, which outlasts a restart. */
    private fun wakeIn(seconds: Int, lang: Lang): PlanResult {
        if (seconds < 3600) return PlanResult.Steps(listOf(PlannedStep(Action.SetTimer(seconds, t(lang, "Wake up", "حان وقت الاستيقاظ")), done = Phrase("timer_set", "duration" to Phrases.duration(seconds, lang)))))
        val at = now().plusSeconds(seconds + 59L)
        return alarm(Intent.Alarm(at.hour, at.minute, on = at.toLocalDate().toString()), lang)
    }

    // ---- Lists ------------------------------------------------------------------------------------------------ //

    private fun addToList(items: String?, list: String?, lang: Lang): PlanResult {
        val things = Lists.items(items.orEmpty())
        return if (things.isEmpty()) ask("list_what", EverydayPending.ListItems(list), "list" to Lists.inline(Lists.title(list, lang)))
        else run(lang, "add_to_list", "items" to things.joinToString(t(lang, ", ", "، ")), "list" to list)
    }

    // ---- Clocks elsewhere and days ahead ------------------------------------------------------------------------ //

    private fun timeIn(place: String, lang: Lang): PlanResult {
        val zone = WorldTime.zone(place) ?: return offerWebSearch(t(lang, "time in $place", "الوقت في $place"), Phrase("time_in_unknown", "place" to place), lang)
        return plain(reports(lang).timeIn(place, now().withZoneSameInstant(zone)))
    }

    /** A holiday, else what the calendar has by that name, else a date. */
    private fun daysUntil(what: String, lang: Lang): PlanResult {
        val now = now()
        Countdown.holiday(what, now)?.let { return plain(reports(lang).countdown(what, it.date, it.moon)) }
        val events = directory.events(YEAR_DAYS)
        val event = (events as? Lookup.Ok)?.let { l -> TextMatch.find(what, l.items.filter { it.start.isAfter(now) }) { it.title }.minByOrNull { it.start } }
        if (event != null) return plain(reports(lang).countdown(event.title, event.start.toLocalDate()))
        Countdown.find(what, now)?.let { return plain(reports(lang).countdown(what, it.date)) }
        if (events is Lookup.PermissionMissing) return run(lang, "list_events", "about" to what)
        return PlanResult.Answer(Phrase("days_until_unknown", "what" to what), Emotion.Confused)
    }

    // ---- Sound, screen and music ---------------------------------------------------------------------------- //

    private fun switch(i: Everyday.Switch, lang: Lang): PlanResult {
        // Airplane mode cuts the phone off from calls, so even the user's own word is checked.
        val confirm = i.what == DeviceSwitch.AirplaneMode && i.on
        return PlanResult.Steps(
            listOf(
                step(lang, "switch_setting", "setting" to AgentTools.settingName(i.what), "on" to i.on, risk = if (confirm) Risk.Sensitive else Risk.Undoable, confirm = Phrase("confirm_airplane").takeIf { confirm }),
            ),
        )
    }

    private fun play(query: String?, lang: Lang): PlanResult {
        if (query == null) return run(lang, "play_media")
        // "play Candy Crush": an app after all.
        Resolvers.appNamed(query, directory.apps())?.let { a ->
            return PlanResult.Steps(listOf(PlannedStep(Action.OpenApp(a.packageName, a.label, a.activity), announce = Phrase("opening", "name" to a.label))))
        }
        val (what, app) = splitApp(query) ?: (query to null)
        val any = ANYTHING.matches(TextNormalizer.normalize(what))
        return run(lang, "play_media", "query" to what.takeUnless { any }, "app" to app?.label)
    }

    fun webSearch(query: String, lang: Lang): PlanResult.Steps =
        PlanResult.Steps(listOf(step(lang, "web_search", "query" to query, announce = Phrase("searching_web", "query" to query))))

    // ---- The weather ------------------------------------------------------------------------------------------- //

    private fun weather(i: Everyday.Weather, lang: Lang): PlanResult {
        val access = directory.weather()
        return when {
            !access.allowed -> PlanResult.Clarify(Phrase("weather_consent"), listOf(t(lang, "Allow", "السماح"), t(lang, "Not now", "ليس الآن")), EverydayPending.WeatherConsent(i, needsPlace = !access.hasPlace))
            !access.hasPlace && i.place == null -> ask("weather_place", EverydayPending.WeatherPlace(i, consent = false))
            else -> PlanResult.Steps(listOf(weatherStep(i, lang)))
        }
    }

    private fun weatherStep(i: Everyday.Weather, lang: Lang) = step(lang, "weather", "place" to i.place, "when" to span(i.day), "about" to i.about)

    private fun weatherAt(p: EverydayPending.WeatherPlace, answer: String, lang: Lang): PlanResult {
        val city = TextNormalizer.normalize(answer).replace(Regex("^(?:i'm |i am |i live |we're |we live )?(?:in |at )?|^(?:انا |ساكن |ساكنه |اسكن )*(?:في )?"), "").let { TextNormalizer.recoverOriginal(it, answer) }.ifEmpty { answer }
        return PlanResult.Steps(listOf(step(lang, "weather_setup", "consent" to true.takeIf { p.consent }, "city" to city), weatherStep(p.ask, lang)))
    }

    // ---- Replies ---------------------------------------------------------------------------------------------------- //

    private fun reply(who: String?, text: String?, lang: Lang): PlanResult {
        val waiting = when (val l = directory.notifications()) {
            is Lookup.PermissionMissing -> return run(lang, "list_notifications")
            is Lookup.Ok -> l.items.filter { it.canReply }.sortedByDescending { it.at }
        }
        if (who == null) {
            // "reply Sara on my way": the first words are a name if someone by that name wrote.
            val words = text?.split(Regex("\\s+")).orEmpty()
            val name = (minOf(3, words.size) downTo 1).map { words.take(it).joinToString(" ") }.firstOrNull { n -> Resolvers.namesAny(n, waiting.map { it.title }) || (words.size > 1 && from(n, waiting).any { Resolvers.namesContact(n, contacts()) }) }
            if (name != null) return reply(name, text!!.trim().removePrefix(name).trim(' ', ',', '،', ':').ifEmpty { null }, lang)
            return waiting.firstOrNull()?.let { replyTo(it, text, lang) } ?: PlanResult.Answer(Phrase("reply_nobody"), Emotion.Confused)
        }
        val found = from(who, waiting).distinctBy { it.title to it.app }
        return when (found.size) {
            0 -> message(who, text, lang)
            1 -> replyTo(found[0], text, lang)
            else -> pick("which_message", EverydayPending.PickReply(found.take(MAX_OPTIONS), text), lang)
        }
    }

    /** Messages from [who]: by the name on the notification, or any name the contact goes by. */
    private fun from(who: String, waiting: List<NotificationRef>): List<NotificationRef> {
        val contact = (Resolvers.resolveContact(who, directory.contacts()) as? Resolution.Found)?.item
        val names = listOfNotNull(who, contact?.name) + contact?.nicknames.orEmpty()
        fun fits(title: String) = names.any { n -> Phonetic.best(n, title) >= 0.86f || NameMatch.score(n, title) >= 0.8f || title.split(' ').any { w -> w.length > 2 && Phonetic.best(n, w) >= 0.9f } }
        return waiting.filter { fits(it.title) }.ifEmpty { waiting.filter { Phonetic.best(who, it.app) >= 0.86f } }
    }

    private fun replyTo(n: NotificationRef, text: String?, lang: Lang): PlanResult =
        if (text == null) ask("reply_what", EverydayPending.ReplyText(n), "name" to n.title)
        else PlanResult.Steps(listOf(step(lang, "reply_notification", "key" to n.key, "text" to text, confirm = Phrase("confirm_reply", "name" to n.title, "app" to n.app, "body" to text))))

    /**
     * The newest photo, screenshot or file, handed to the app that sends it: the one named, WhatsApp
     * for a person when it is there, or whichever the user picks. Sending is the user's own tap.
     */
    private fun sendFile(i: Everyday.SendFile, lang: Lang): PlanResult {
        val apps = directory.apps()
        val named = i.via?.let { Resolvers.appNamed(it, apps) ?: return PlanResult.Answer(Phrase("app_not_found", "query" to it), Emotion.Confused) }
        val files = when (val l = directory.files(FileQuery(i.query, i.kind))) {
            is Lookup.PermissionMissing -> return PlanResult.Answer(Phrase("permission_needed", "feature" to Names.destination(AuraDestination.Files, lang)), Emotion.Concerned)
            is Lookup.Ok -> l.items.ifEmpty { if (i.query == null || i.query == Everyday.SendFile.SCREENSHOT) emptyList() else named(i.query, i.kind) }
        }
        // "My last photo" is one the user took, unless there are only screenshots.
        val taken = if (i.kind == FileKind.Image && i.query == null) files.filterNot { it.path.contains("screenshot", ignoreCase = true) }.ifEmpty { files } else files
        val newest = taken.maxByOrNull { it.modifiedMs } ?: return PlanResult.Answer(Phrase("files_none", "what" to Names.files(i.query, i.kind, null, lang)), Emotion.Sad)
        val app = named ?: if (i.to != null) apps.firstOrNull { it.packageName in Action.SendViaApp.NUMBER_LINK_APPS } else null
        return PlanResult.Steps(
            listOf(step(lang, "share", "path" to newest.path, "app" to app?.label, "to" to i.to?.let(::contactName), announce = if (i.query == null || i.query == Everyday.SendFile.SCREENSHOT) Phrase("latest_found", "what" to Names.oneFile(i.kind, i.query, lang)) else Phrase("file_found", "name" to newest.name))),
        )
    }

    /** Files with every word of [query] in their name, however it is spelled there: "the tax return" is "Tax_Return.pdf". */
    private fun named(query: String, kind: FileKind): List<FileRef> {
        val words = TextNormalizer.normalize(query).split(' ').map { it.removePrefix("ال") }.filter { it.isNotEmpty() }
        return (directory.files(FileQuery(null, kind, limit = 2000)) as? Lookup.Ok)?.items.orEmpty().filter { f -> TextNormalizer.normalize(f.name).let { n -> words.all { it in n } } }
    }

    private fun contacts(): List<ContactRef> = (directory.contacts() as? Lookup.Ok)?.items.orEmpty()

    /** The full name of the contact [who] means, or [who] when no single one is meant. */
    private fun contactName(who: String): String = (Resolvers.resolveContact(who, directory.contacts()) as? Resolution.Found)?.item?.name ?: who

    // ---- Words ---------------------------------------------------------------------------------------------------------- //

    /** The moment an answer to "when?" names: "at 5", "5", "20 minutes", "tomorrow morning". */
    private fun moment(said: String): ZonedDateTime? {
        val t = TextNormalizer.normalize(said)
        if (DURATION_ONLY.matches(t)) TimeWords.duration(t)?.let { return now().plusSeconds(it.toLong()).withNano(0) }
        return AgentTime.split(said)?.let { AgentTime.parse(it.time, now()) } ?: AgentTime.parse(said, now()) ?: AgentTime.parse("at $said", now())
    }

    /** "5" as an answer means five o'clock. */
    private fun clockWords(said: String, lang: Lang) = if (AgentTime.split(said) != null) said else t(lang, "at $said", "الساعة $said")

    /** The words left once the time is taken out, without the ones that joined them; null if none are. */
    private fun tidy(s: String): String? {
        var out = s.trim().trim(',', '،', ':', '.', '-').trim()
        repeat(2) { out = out.replace(LEADING, "").replace(TRAILING, "").trim() }
        return out.replace(JOINED_AR, "").ifEmpty { null }
    }

    companion object {
        private const val EVENT_DAYS = 31
        private const val YEAR_DAYS = 366
        private const val DEFAULT_LEAD_S = 15 * 60
        private const val MAX_OPTIONS = 6

        /** How planned times are written for the tools; seconds matter to "in one minute". */
        val STAMP: DateTimeFormatter = DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss", Locale.ENGLISH)

        private val LEADING = Regex("^(?:to|that|about|for|of|me|on|at|by|and|i have to|i need to|i should|أن|ان|أنني|إني|أني|اني|إنه|انه|أنه|عن|بأن|بان|و|في|على|إلى|الى|عشان|علشان|لازم)(?=\\s|$)\\s*", RegexOption.IGNORE_CASE)
        private val TRAILING = Regex("\\s*(?:^|\\s)(?:on|at|by|before|for|in|from|and|to|please|قبل|في|على|من|و|يوم|الساعة|لو سمحت)$", RegexOption.IGNORE_CASE)
        /** The "ب" of "ذكرني بالدواء", which belongs to the verb. */
        private val JOINED_AR = Regex("^ب(?=ال|موعد|اجتماع|شراء|دفع|مكالمة|أخذ|اخذ|إرسال|ارسال|زيارة|تسديد|حجز)")

        private const val DUR_EN = "(?:(?:an?|one|two|three|four|five|ten|fifteen|twenty|thirty|half|quarter|\\d+)\\s+){1,3}?(?:of\\s+an\\s+)?(?:hours?|hrs?|minutes?|mins?|days?)(?:\\s+and\\s+a\\s+half)?"
        private const val DUR_AR = "(?:(?:نص|نصف|ربع|\\d+|خمس|عشر|عشره|خمسه)\\s+)?(?:ساعه|ساعتين|ساعات|دقيقه|دقيقتين|دقايق|يوم|يومين)(?:\\s+ونص)?"
        /** "[what] [lead] before [event] [then]", with the number of each group (0: not in this form). */
        private class Before(pattern: String, val what: Int, val lead: Int, val event: Int, val then: Int) {
            val regex = Regex(pattern)
        }
        private val BEFORE = listOf(
            Before("^(?:(?:to|that|about)\\s+(.+?)\\s+)?(?:($DUR_EN)\\s+)?before\\s+(?:my\\s+|the\\s+|our\\s+)?(.+?)(?:\\s+(?:to|that)\\s+(.+))?$", what = 1, lead = 2, event = 3, then = 4),
            Before("^(?:(.+?)\\s+)?قبل\\s+($DUR_AR)\\s+من\\s+(.+)$", what = 1, lead = 2, event = 3, then = 0),
            Before("^(?:(.+?)\\s+)?قبل\\s+(.+?)(?:\\s+ب\\s*($DUR_AR)(?:\\s+(.+))?)?$", what = 1, lead = 3, event = 2, then = 4),
        )
        private val ANY_EVENT = Regex("^(?:next\\s+)?(?:meeting|appointment|event|call)$|^(?:ال)?(?:موعد|اجتماع)(?:ي)?(?:\\s+(?:القادم|الجاي))?$")

        private val DURATION_ONLY = Regex("^(?:in\\s+|after\\s+|بعد\\s+|خلال\\s+)?(?:$DUR_EN|$DUR_AR)(?:\\s+(?:from now|later|من الان))?$")
        /** Events that take whole days unless a time is said. */
        private val WHOLE_DAYS = Regex("\\b(?:birthday|anniversary|holiday|vacation|day off|trip)\\b|ميلاد|اجازه|عطله|ذكري|سفر|رحله|(?:^|\\s)عيد")
        private val YEARLY = Regex("\\b(?:birthday|anniversary)\\b|عيد ميلاد|عيد زواج|ذكري زواج")
        private val ALL_DAY = Regex("\\ball day\\b|\\bwhole day\\b|طوال اليوم|كل اليوم|اليوم كله|طول اليوم")
        private val ANYTHING = Regex("(?:some |my |the )?(?:music|songs?|something|anything|audio|tunes|videos?)|(?:ال)?(?:موسيقي|اغاني|اغنيه|شي|فيديو)")
        private val YES = Regex("^(?:yes|yeah|yep|yup|sure|ok|okay|allow|fine|go ahead|do it|please|of course|نعم|ايوه|ايوا|اي|اكيد|موافق|موافقه|تمام|حسنا|طيب|اسمح|السماح|ماشي)(?=\\s|$)")
    }
}
