package com.aura.core.assistant.agent

import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.WeatherRef
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextMatch
import com.aura.core.assistant.text.TextNormalizer
import java.time.Instant
import java.time.LocalDate
import java.time.ZonedDateTime
import java.time.temporal.ChronoUnit

/** What came of asking for the weather. */
sealed interface Forecast {
    data class Ready(val weather: WeatherRef) : Forecast
    /** The user has not agreed to ask the weather service. */
    data object Off : Forecast
    data object NoHome : Forecast
    data object UnknownPlace : Forecast
    data object Unreachable : Forecast
}

/**
 * What Luma's everyday tools change or fetch on a phone, beyond what [DeviceDirectory] reads. The
 * phone and the benchmark's pretend phone each implement it; [DeskTools] decides what to read,
 * change and say, so both behave alike.
 */
interface Desk {
    // Luma's own notes and reminders
    fun addNote(text: String): NoteRef
    /** Each of these returns how to take the change back, or null when there is no such note or reminder. */
    fun updateNote(id: Int, text: String): UndoHandle?
    fun deleteNote(id: Int): UndoHandle?
    fun addReminder(text: String, at: ZonedDateTime, repeat: Repeat?): ReminderRef
    fun cancelReminder(id: Int): UndoHandle?
    /** False when Android may deliver reminders late, because the user has not allowed exact alarms. */
    val exactReminders: Boolean

    // The calendar
    suspend fun events(days: ClosedRange<LocalDate>): List<EventRef>
    /** [alertMinutes]: how long before it the calendar alerts the user, if it does. */
    class Added(val undo: UndoHandle, val alertMinutes: Int? = null)
    /** Null when the phone has no calendar to add to. */
    suspend fun addEvent(event: EventRef, repeat: Repeat?): Added?

    // Notifications, by their full key
    fun openNotification(key: String): Boolean
    /** How many of [keys] could be taken off the shade. */
    fun dismissNotifications(keys: List<String>): Int
    fun reply(key: String, text: String): Boolean

    // Messages and calls, newest first
    /** The latest message of each conversation. */
    suspend fun conversations(limit: Int): List<MessageRef>
    suspend fun messagesWith(who: String, limit: Int): List<MessageRef>
    suspend fun calls(limit: Int, missedOnly: Boolean): List<CallRef>

    // The weather
    /** [place]: a city, null for where the user is. */
    suspend fun weather(place: String?): Forecast
    /** Sets the user's agreement and home city; null when that worked, else what went wrong. */
    suspend fun setUpWeather(consent: Boolean, city: String?): Forecast?
}

/**
 * The tools that look after the user's day: reminders, notes, lists, the calendar, messages,
 * notifications, calls, the weather and the briefing, and those that look things up on the phone.
 */
class DeskTools(
    private val desk: Desk,
    private val directory: DeviceDirectory,
    private val now: () -> ZonedDateTime,
    private val lang: () -> Lang,
    private val use24h: () -> Boolean = { false },
    /** Whether a runtime capability is there ("calendar.read"), for tools that make do without some. */
    private val can: (String) -> Boolean = { true },
) {
    /** Short names ("n3") for notification keys, which are long and cost a small model many tokens. */
    private val shortKeys = LinkedHashMap<String, String>()

    private fun reports() = Reports(lang(), now(), use24h())
    private fun t(en: String, ar: String) = if (lang() == Lang.Ar) ar else en

    fun handles(tool: String): Boolean = tool in TOOLS

    // ---- Before it runs ---------------------------------------------------------------------------- //

    fun preview(c: AgentCall): AgentPreview {
        val r = reports()
        fun ok(risk: Risk = Risk.Safe, summary: String = r.summary(c)) = AgentPreview(c, risk, summary, voiceApprovable = true)
        fun bad(why: String) = AgentPreview(c, Risk.Safe, c.tool, error = why)
        return when (c.tool) {
            "open_notification", "dismiss_notification" -> notification(c.str("key"))?.let { n ->
                ok(summary = if (c.tool == "open_notification") t("Open the notification from ${n.title}", "فتح إشعار ${n.title}") else t("Dismiss the notification from ${n.title}", "إزالة إشعار ${n.title}"))
            } ?: bad(r.notificationGone().output)
            "reply_notification" -> {
                val n = notification(c.str("key")) ?: return bad(r.notificationGone().output)
                if (!n.canReply) return bad(r.noReply(n.app).output)
                val text = c.str("text").orEmpty().take(300)
                ok(Risk.Sensitive, t("Reply to ${n.title} on ${n.app}: “$text”", "الرد على ${n.title} في ${n.app}: «$text»"))
            }
            "cancel_reminder" -> {
                val all = directory.reminders()
                if (c.str("id") == "all") return ok(if (all.size > 1) Risk.Sensitive else Risk.Undoable)
                val found = all.firstOrNull { it.id == c.int("id") } ?: return bad("no reminder with that id; list the reminders again")
                ok(Risk.Undoable, t("Cancel the reminder “${found.text}”", "إلغاء التذكير «${found.text}»"))
            }
            "delete_note" -> directory.notes().firstOrNull { it.id == c.int("id") }?.let { ok(Risk.Undoable, t("Delete the note “${it.text.take(40)}”", "حذف الملاحظة «${it.text.take(40)}»")) } ?: bad("no note with that id; list the notes again")
            else -> ok()
        }
    }

    // ---- Running ------------------------------------------------------------------------------------- //

    suspend fun run(c: AgentCall): ActionResult {
        val r = reports()
        val now = now()
        val today = now.toLocalDate()
        return when (c.tool) {
            // Reminders
            "add_reminder" -> {
                val at = AgentTime.parse(c.str("at").orEmpty(), now) ?: return ActionResult.Failed(FailReason.Error, output = "no such time")
                val ref = desk.addReminder(c.str("text").orEmpty(), at, c.str("repeat")?.let { Repeat.parse(it) })
                r.reminderSet(ref, desk.exactReminders).done { desk.cancelReminder(ref.id) != null }
            }
            "list_reminders" -> r.reminders(directory.reminders()).done()
            "cancel_reminder" -> {
                val all = directory.reminders()
                val gone = if (c.str("id") == "all") all else all.filter { it.id == c.int("id") }
                val undo = gone.mapNotNull { desk.cancelReminder(it.id) }
                r.remindersCancelled(gone).done(undoAll(undo))
            }

            // Notes and lists
            "add_note" -> desk.addNote(c.str("text").orEmpty()).let { n -> r.noteSaved(n).done { desk.deleteNote(n.id) != null } }
            "find_notes" -> {
                val all = directory.notes().sortedByDescending { it.created }
                val about = c.str("query")
                val found = if (about == null) all else TextMatch.find(TextNormalizer.normalize(about), all) { it.text }.ifEmpty { all.filter { TextNormalizer.normalize(about) in TextNormalizer.normalize(it.text) } }
                r.notes(found.take(MAX_NOTES), about).done()
            }
            "delete_note" -> directory.notes().firstOrNull { it.id == c.int("id") }?.let { n -> desk.deleteNote(n.id)?.let { undo -> r.noteDeleted(n).done(undo) } }
                ?: ActionResult.Failed(FailReason.NotFound, output = "no note with that id")
            "add_to_list" -> addToList(c, r)
            "remove_from_list" -> removeFromList(c, r)
            "show_list" -> {
                val notes = directory.notes()
                r.list(Lists.find(c.str("list"), notes), Lists.inline(Lists.title(c.str("list"), lang())), notes.filter(Lists::isList)).done()
            }

            // The calendar
            "list_events" -> listEvents(c, r, now)
            "add_event" -> addEvent(c, r, now)

            // Notifications
            "list_notifications" -> listNotifications(c.str("app"), r)
            "open_notification" -> notification(c.str("key")).let { n ->
                when {
                    n == null -> r.notificationGone().failed(FailReason.NotFound)
                    desk.openNotification(n.key) -> ActionResult.Done(output = "Opened the notification from ${n.title}.")
                    else -> r.notOpened(n.app).failed()
                }
            }
            "dismiss_notification" -> notification(c.str("key")).let { n -> if (n == null) r.notificationGone().failed(FailReason.NotFound) else r.notificationsCleared(desk.dismissNotifications(listOf(n.key)), null).done() }
            "clear_notifications" -> {
                val app = c.str("app")?.let(::appLabel)
                r.notificationsCleared(desk.dismissNotifications(shown(app).map { it.key }), app).done()
            }
            "reply_notification" -> notification(c.str("key")).let { n ->
                when {
                    n == null -> r.notificationGone().failed(FailReason.NotFound)
                    !n.canReply -> r.noReply(n.app).failed(FailReason.Unsupported)
                    desk.reply(n.key, c.str("text").orEmpty()) -> r.replied(n.title).done()
                    else -> r.noReply(n.app, tried = true).failed()
                }
            }

            // Messages and calls
            "read_messages" -> readMessages(c, r)
            "recent_calls" -> {
                val missed = c.bool("missed") == true
                val calls = desk.calls((c.int("count") ?: 10).coerceIn(1, 30), missed)
                r.calls(if (missed) calls.filter { it.at.toLocalDate() >= today.minusDays(MISSED_DAYS) } else calls, missed).done()
            }
            "contact_details" -> when (val found = Resolvers.resolveContact(c.str("who").orEmpty(), directory.contacts())) {
                is Resolution.Found -> out("${found.item.name}: " + found.item.phones.joinToString(", ") { "${it.type.name.lowercase()} ${it.number}" }.ifEmpty { "no phone numbers" })
                is Resolution.Ambiguous -> out("Several contacts match: ${found.candidates.joinToString(", ") { it.name }}. Ask the user which one.")
                is Resolution.PermissionMissing -> ActionResult.Failed(FailReason.PermissionMissing, capability = found.capability)
                is Resolution.NotFound -> out("No contact named ${c.str("who")}.")
            }

            // The weather and the day
            "weather" -> forecast(desk.weather(c.str("place")), c.str("place"), r) { w ->
                r.weather(w, c.str("when")?.let { AgentTime.days(it, now) }, c.str("about")).done()
            }
            "weather_setup" -> desk.setUpWeather(c.bool("consent") == true, c.str("city"))?.let { forecast(it, c.str("city"), r) { _ -> out("The weather is on.") } } ?: out("The weather is on.")
            "briefing" -> briefing(c.bool("missed") == true, r, now)

            // Looking things up
            "list_files" -> listFiles(c)
            "list_apps" -> {
                val q = c.str("query")
                val all = directory.apps()
                val found = if (q == null) all else all.filter { TextNormalizer.normalize(q) in TextNormalizer.normalize(it.label) }.ifEmpty { listOfNotNull(Resolvers.appNamed(q, all)) }
                out(found.map { it.label }.distinct().sorted().take(150).joinToString(", ").ifEmpty { "No matching apps." })
            }
            "calculate" -> try {
                out("= ${Calculator.evaluate(c.str("expression").orEmpty())}")
            } catch (e: Calculator.Error) {
                ActionResult.Failed(FailReason.Error, output = e.message ?: "can't calculate that")
            }
            else -> ActionResult.Failed(FailReason.Unsupported, output = "unknown tool ${c.tool}")
        }
    }

    private fun out(text: String) = ActionResult.Done(output = text)

    private inline fun Report.done(crossinline undo: suspend () -> Boolean) = done(UndoHandle { undo() })

    private fun undoAll(undo: List<UndoHandle>): UndoHandle? = if (undo.isEmpty()) null else UndoHandle { undo.map { it.undo() }.all { it } }

    // ---- Lists ----------------------------------------------------------------------------------------- //

    private fun addToList(c: AgentCall, r: Reports): ActionResult {
        val items = Lists.items(c.str("items").orEmpty())
        if (items.isEmpty()) return ActionResult.Failed(FailReason.Error, output = "say what to add")
        val list = Lists.find(c.str("list"), directory.notes())
        val before = list?.let { Lists.entries(it.text) }.orEmpty()
        val text = Lists.add(list?.text, Lists.title(c.str("list"), lang()), items)
        val added = Lists.entries(text).drop(before.size)
        if (list == null) return desk.addNote(text).let { n -> r.listAdded(n, added, made = true).done { desk.deleteNote(n.id) != null } }
        val undo = if (added.isEmpty()) null else desk.updateNote(list.id, text)
        return r.listAdded(list.copy(text = text), added, made = false).done(undo)
    }

    private fun removeFromList(c: AgentCall, r: Reports): ActionResult {
        val notes = directory.notes()
        val list = Lists.find(c.str("list"), notes) ?: return r.list(null, Lists.inline(Lists.title(c.str("list"), lang())), notes.filter(Lists::isList)).done()
        val name = Lists.inline(list.text.lineSequence().first())
        val all = c.str("item") == "all"
        val (text, gone) = if (all) list.text.lineSequence().first() to Lists.entries(list.text) else Lists.remove(list.text, c.str("item").orEmpty())
        val undo = if (gone.isEmpty()) null else desk.updateNote(list.id, text)
        return r.listRemoved(name, gone, c.str("item").orEmpty(), cleared = all || (gone.isNotEmpty() && Lists.entries(text).isEmpty())).done(undo)
    }

    // ---- The calendar ------------------------------------------------------------------------------------- //

    private suspend fun listEvents(c: AgentCall, r: Reports, now: ZonedDateTime): ActionResult {
        val today = now.toLocalDate()
        val about = c.str("about")
        val next = c.bool("next") == true
        // A question about one event, or the next one, looks further ahead than "what's on?".
        val days = c.str("when")?.let { AgentTime.days(it, now) } ?: today..today.plusDays(if (about != null || next) YEAR_DAYS else WEEK_DAYS)
        val all = desk.events(days).filter { it.end.isAfter(now) || days.endInclusive < today }.sortedBy { it.start }
        val found = if (about == null) all else TextMatch.find(TextNormalizer.normalize(about), all) { it.title }.sortedBy { it.start }
        // "When is my standup?": of one that keeps coming back, the next. "Next" is one yet to begin,
        // which a whole day under way is not.
        val first = next || (about != null && found.distinctBy { it.title }.size == 1)
        val shown = if (first) listOfNotNull(found.firstOrNull { it.start.isAfter(now) } ?: found.firstOrNull()) else found
        return r.events(shown.take(MAX_EVENTS), days, about, next).done()
    }

    private suspend fun addEvent(c: AgentCall, r: Reports, now: ZonedDateTime): ActionResult {
        val start = AgentTime.parse(c.str("start").orEmpty(), now) ?: return ActionResult.Failed(FailReason.Error, output = "no such time")
        val allDay = c.bool("all_day") == true
        val from = if (allDay) start.truncatedTo(ChronoUnit.DAYS) else start
        val end = c.str("end")?.let { AgentTime.parse(it, start) }?.let { if (allDay) it.truncatedTo(ChronoUnit.DAYS).plusDays(1) else it }?.takeIf { it.isAfter(from) }
            ?: if (allDay) from.plusDays(1) else from.plusHours(1)
        val event = EventRef(c.str("title").orEmpty(), from, end, allDay, c.str("location"))
        val repeat = c.str("repeat")?.let { Repeat.parse(it) }
        if (repeat != null && repeat.rrule() == null) return ActionResult.Failed(FailReason.Unsupported, output = "a calendar event can't come back within a day; use add_reminder for that")
        val added = desk.addEvent(event, repeat) ?: return r.noCalendar().failed(FailReason.Unsupported)
        return r.eventAdded(event, repeat, added.alertMinutes).done(added.undo)
    }

    // ---- Notifications ---------------------------------------------------------------------------------------- //

    private fun shown(app: String?): List<NotificationRef> =
        (directory.notifications() as? Lookup.Ok)?.items.orEmpty().filter { app == null || it.app.equals(app, ignoreCase = true) }.sortedByDescending { it.at }

    /** An app as the user calls it, by the name its notifications carry. */
    private fun appLabel(name: String): String = Resolvers.appNamed(name, directory.apps())?.label ?: name

    private fun listNotifications(appName: String?, r: Reports): ActionResult {
        val missing = directory.notifications() as? Lookup.PermissionMissing
        if (missing != null) return ActionResult.Failed(FailReason.PermissionMissing, capability = missing.capability)
        val app = appName?.let(::appLabel)
        val items = shown(app).take(MAX_NOTIFICATIONS)
        synchronized(shortKeys) {
            shortKeys.clear()
            items.forEachIndexed { i, n -> shortKeys["n${i + 1}"] = n.key }
        }
        return r.notifications(items, app).done()
    }

    private fun notification(key: String?): NotificationRef? {
        if (key == null) return null
        val full = synchronized(shortKeys) { shortKeys[key] } ?: key
        return (directory.notifications() as? Lookup.Ok)?.items?.firstOrNull { it.key == full }
    }

    // ---- Messages --------------------------------------------------------------------------------------------------- //

    private suspend fun readMessages(c: AgentCall, r: Reports): ActionResult {
        // Texts need one permission and chats another; either is enough to have something to read.
        if (!can("sms.read") && !can("notifications.read")) return ActionResult.Failed(FailReason.PermissionMissing, capability = "notifications.read")
        val count = (c.int("count") ?: 10).coerceIn(1, 30)
        val who = c.str("who") ?: return r.conversations(desk.conversations(count)).done()
        val name = (Resolvers.resolveContact(who, directory.contacts()) as? Resolution.Found)?.item?.name ?: who
        return r.messagesWith(name, desk.messagesWith(name, count)).done()
    }

    // ---- The weather and the day ---------------------------------------------------------------------------------------- //

    private inline fun forecast(f: Forecast, place: String?, r: Reports, ready: (WeatherRef) -> ActionResult): ActionResult = when (f) {
        is Forecast.Ready -> ready(f.weather)
        Forecast.Off -> r.weatherOff().failed(FailReason.Unsupported)
        Forecast.NoHome -> r.weatherNoPlace().failed(FailReason.NotFound)
        Forecast.UnknownPlace -> r.placeUnknown(place.orEmpty()).failed(FailReason.NotFound)
        Forecast.Unreachable -> r.weatherUnreachable().failed()
    }

    private suspend fun briefing(missed: Boolean, r: Reports, now: ZonedDateTime): ActionResult {
        val today = now.toLocalDate()
        val blocked = ArrayList<String>()
        fun may(key: String) = can(key).also { if (!it) blocked += key }
        val events = if (missed || !may("calendar.read")) null else desk.events(today..today)
        val notifications = (if (may("notifications.read")) directory.notifications() as? Lookup.Ok else null)?.items?.sortedByDescending { it.at }
        val calls = if (may("calllog.read")) desk.calls(30, missedOnly = true).filter { it.at.isAfter(now.minusHours(MISSED_HOURS)) } else null
        val weather = if (missed) null else (desk.weather(null) as? Forecast.Ready)?.weather
        return r.briefing(weather, events, directory.reminders(), notifications, calls, directory.snapshot().batteryPercent, missed, blocked).done()
    }

    // ---- Files ------------------------------------------------------------------------------------------------------------- //

    private fun listFiles(c: AgentCall): ActionResult {
        val kind = c.str("kind")
        val k = when (kind) {
            null, "any" -> FileKind.Any
            "screenshot" -> FileKind.Image
            else -> FileKind.entries.firstOrNull { it.name.equals(kind, ignoreCase = true) } ?: FileKind.Any
        }
        val now = now()
        val after = c.int("days")?.takeIf { it > 0 }?.let { now.minusDays(it.toLong()).toInstant().toEpochMilli() }
        return when (val l = directory.files(FileQuery(c.str("query") ?: if (kind == "screenshot") "screenshot" else null, k, modifiedAfterMs = after))) {
            is Lookup.PermissionMissing -> ActionResult.Failed(FailReason.PermissionMissing, capability = l.capability)
            is Lookup.Ok -> out(
                l.items.sortedByDescending { it.modifiedMs }.take(MAX_FILES)
                    .joinToString("\n") { f -> "${f.path} · ${f.sizeBytes / 1024} KB · ${Reports.date(Instant.ofEpochMilli(f.modifiedMs).atZone(now.zone))}" }.ifEmpty { "No matching files." },
            )
        }
    }

    private companion object {
        val TOOLS = setOf(
            "add_reminder", "list_reminders", "cancel_reminder", "add_note", "find_notes", "delete_note", "add_to_list", "remove_from_list", "show_list",
            "list_events", "add_event", "list_notifications", "open_notification", "dismiss_notification", "clear_notifications", "reply_notification",
            "read_messages", "recent_calls", "contact_details", "weather", "weather_setup", "briefing", "list_files", "list_apps", "calculate",
        )
        const val WEEK_DAYS = 6L
        const val YEAR_DAYS = 365L
        const val MISSED_DAYS = 7L
        const val MISSED_HOURS = 24L
        const val MAX_NOTES = 30
        const val MAX_EVENTS = 40
        const val MAX_NOTIFICATIONS = 20
        const val MAX_FILES = 30
    }
}
