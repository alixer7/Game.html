package com.aura.core.assistant.plan

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.Calculator
import com.aura.core.assistant.agent.Reports
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.Everyday
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.Phonetic
import com.aura.core.assistant.text.TextMatch
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.assistant.text.TimeWords
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.Clock
import java.time.LocalDate
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

/** Questions Luma asks to complete an [Everyday] request. */
sealed interface EverydayPending : Pending {
    data class RemindWhat(val time: String?) : EverydayPending
    data class RemindWhen(val text: String) : EverydayPending
    data object NoteText : EverydayPending
    data class EventWhat(val time: String?) : EverydayPending
    /** [day]: the day already named, when only the hour is missing. */
    data class EventWhen(val title: String, val day: String?) : EverydayPending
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
        is Everyday.Agenda -> run(lang, "list_events", "when" to i.days?.let { AgentTime.days(it, now()) }?.let { "${it.start} to ${it.endInclusive}" }, "about" to i.about, "next" to i.next.takeIf { it })
        is Everyday.AddEvent -> addEvent(listOfNotNull(i.what, i.time).joinToString(" "), lang)
        is Everyday.Volume -> run(lang, "set_volume", "stream" to i.stream.name.lowercase(), "percent" to i.percent, "change" to i.change)
        is Everyday.Brightness -> run(lang, "set_brightness", "percent" to i.percent, "change" to i.change)
        is Everyday.Ringer -> run(lang, "set_ringer", "mode" to i.mode.name.lowercase())
        is Everyday.Switch -> switch(i, lang)
        is Everyday.ScreenTimeout -> run(lang, "set_screen_timeout", "seconds" to i.seconds)
        is Everyday.Media -> run(lang, "media", "action" to when (i.command) { MediaCommand.Play -> "play"; MediaCommand.Pause -> "pause"; MediaCommand.Next -> "next"; MediaCommand.Previous -> "previous" })
        Everyday.NowPlaying -> run(lang, "now_playing")
        is Everyday.Play -> play(i.query, lang)
        is Everyday.Calculate -> try {
            PlanResult.Answer(Phrase("calculated", "result" to Calculator.evaluate(i.expression)))
        } catch (_: Calculator.Error) {
            PlanResult.Answer(Phrase("calculate_failed"), Emotion.Sheepish)
        }
        is Everyday.WebSearch -> webSearch(i.query, lang)
        is Everyday.Weather -> weather(i, lang)
        is Everyday.Notifications -> run(lang, "list_notifications", "app" to i.app)
        // The user's own order to clear them needs no second yes; a model's does.
        is Everyday.ClearNotifications -> PlanResult.Steps(listOf(step(lang, "clear_notifications", "app" to i.app, risk = Risk.Safe)))
        is Everyday.Reply -> reply(i.who, i.text, lang)
        is Everyday.ReadMessages -> run(lang, "read_messages", "who" to i.who)
        Everyday.MissedCalls -> run(lang, "recent_calls", "missed" to true)
        is Everyday.TakePhoto -> run(lang, "open_camera", "mode" to if (i.video) "video" else if (i.selfie) "selfie" else "photo")
        is Everyday.Clock -> run(lang, "clock", "what" to if (i.timers) "timers" else "alarms", "action" to i.action.name.lowercase())
        is Everyday.Briefing -> run(lang, "briefing", "missed" to i.missed.takeIf { it })
    }

    /** Continues with the answer to a question; null when it does not answer it. */
    fun resume(p: EverydayPending, answer: String, lang: Lang): PlanResult? {
        val said = answer.trim().ifEmpty { return null }
        return when (p) {
            is EverydayPending.RemindWhat -> remind(listOfNotNull(said, p.time).joinToString(" "), lang)
            is EverydayPending.RemindWhen -> moment(said)?.let { reminder(p.text, it, lang) }
            EverydayPending.NoteText -> run(lang, "add_note", "text" to said)
            is EverydayPending.EventWhat -> addEvent(listOfNotNull(said, p.time).joinToString(" "), lang)
            is EverydayPending.EventWhen ->
                if (ALL_DAY.containsMatchIn(TextNormalizer.normalize(said)) && p.day != null) addEvent("${p.title} ${p.day}", lang, allDay = true)
                else addEvent("${p.title} ${p.day.orEmpty()} ${clockWords(said, lang)}", lang).takeUnless { it is PlanResult.Clarify }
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
        else -> null
    }

    private fun labels(p: EverydayPending, lang: Lang): List<String> = when (p) {
        is EverydayPending.PickReply -> p.candidates.map { "${it.title} (${it.app})" }
        is EverydayPending.PickReminder -> p.candidates.map { "${it.text} · ${reports(lang).moment(it.at)}" }
        is EverydayPending.PickNote -> p.candidates.map { it.text.lineSequence().first().take(60) }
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

    private fun ask(key: String, pending: EverydayPending, vararg args: Pair<String, Any?>) = PlanResult.Clarify(Phrase(key, *args), emptyList(), pending)

    private fun pick(key: String, pending: EverydayPending, lang: Lang) = PlanResult.Clarify(Phrase(key), labels(pending, lang), pending)

    // ---- Reminders and notes -------------------------------------------------------------------------- //

    private fun remind(body: String?, lang: Lang): PlanResult {
        if (body == null) return ask("remind_what", EverydayPending.RemindWhat(null))
        beforeEvent(body, lang)?.let { return it }
        val split = AgentTime.split(body)
        val text = tidy(split?.rest ?: body)
        return when {
            text == null -> ask("remind_what", EverydayPending.RemindWhat(split?.time))
            split == null -> ask("remind_when", EverydayPending.RemindWhen(text), "text" to text)
            else -> AgentTime.parse(split.time, now())?.let { reminder(text, it, lang) } ?: ask("remind_when", EverydayPending.RemindWhen(text), "text" to text)
        }
    }

    private fun reminder(text: String, at: ZonedDateTime, lang: Lang): PlanResult =
        if (!at.isAfter(now())) ask("time_passed", EverydayPending.RemindWhen(text))
        else run(lang, "add_reminder", "text" to text, "at" to STAMP.format(at))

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
        if (i.all) return run(lang, "cancel_reminder", "id" to "all")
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

    private fun addEvent(said: String, lang: Lang, allDay: Boolean = false): PlanResult {
        val span = AgentTime.span(said, now())
        val title = tidy(span?.rest ?: said)?.replaceFirstChar { it.titlecase(Locale.ENGLISH) }
        if (title == null) return ask("event_what", EverydayPending.EventWhat(span?.time))
        if (span == null) return ask("event_when", EverydayPending.EventWhen(title, null), "title" to title)
        val dated = allDay || WHOLE_DAYS.containsMatchIn(TextNormalizer.normalize(title))
        val timed = AgentTime.hasClock(span.time, now()) || span.end != null
        return when {
            !timed && !dated -> ask("event_hour", EverydayPending.EventWhen(title, span.time), "title" to title, "day" to reports(lang).day(span.start.toLocalDate()))
            !timed -> run(lang, "add_event", "title" to title, "start" to span.start.toLocalDate(), "all_day" to true)
            !span.start.isAfter(now()) -> ask("time_passed", EverydayPending.EventWhen(title, null))
            else -> run(lang, "add_event", "title" to title, "start" to STAMP.format(span.start), "end" to span.end?.let { STAMP.format(it) })
        }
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

    private fun weatherStep(i: Everyday.Weather, lang: Lang) = step(lang, "weather", "place" to i.place, "when" to i.day)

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
        if (who == null) return waiting.firstOrNull()?.let { replyTo(it, text, lang) } ?: PlanResult.Answer(Phrase("reply_nobody"), Emotion.Confused)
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
        fun fits(title: String) = names.any { n -> Phonetic.best(n, title) >= 0.86f || title.split(' ').any { w -> w.length > 2 && Phonetic.best(n, w) >= 0.9f } }
        return waiting.filter { fits(it.title) }.ifEmpty { waiting.filter { Phonetic.best(who, it.app) >= 0.86f } }
    }

    private fun replyTo(n: NotificationRef, text: String?, lang: Lang): PlanResult =
        if (text == null) ask("reply_what", EverydayPending.ReplyText(n), "name" to n.title)
        else PlanResult.Steps(listOf(step(lang, "reply_notification", "key" to n.key, "text" to text, confirm = Phrase("confirm_reply", "name" to n.title, "app" to n.app, "body" to text))))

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
        private val ALL_DAY = Regex("\\ball day\\b|\\bwhole day\\b|طوال اليوم|كل اليوم|اليوم كله|طول اليوم")
        private val ANYTHING = Regex("(?:some |my |the )?(?:music|songs?|something|anything|audio|tunes|videos?)|(?:ال)?(?:موسيقي|اغاني|اغنيه|شي|فيديو)")
        private val YES = Regex("^(?:yes|yeah|yep|yup|sure|ok|okay|allow|fine|go ahead|do it|please|of course|نعم|ايوه|ايوا|اي|اكيد|موافق|موافقه|تمام|حسنا|طيب|اسمح|السماح|ماشي)(?=\\s|$)")
    }
}
