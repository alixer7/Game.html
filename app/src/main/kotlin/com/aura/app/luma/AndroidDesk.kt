package com.aura.app.luma

import android.content.Context
import com.aura.core.assistant.agent.Desk
import com.aura.core.assistant.agent.Forecast
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.device.CallKind
import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.DayWeather
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.Sky
import com.aura.core.assistant.device.WeatherRef
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextMatch
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.comms.CallDirection
import com.aura.core.comms.Conversation
import com.aura.core.comms.Message
import com.aura.core.comms.PhoneNumbers
import com.aura.core.data.ConfigStore
import com.aura.core.model.config.WeatherSource
import com.aura.core.system.agent.LumaNote
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.agent.LumaReminder
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.comms.CommsSystem
import com.aura.core.system.content.AgendaEvent
import com.aura.core.system.content.CalendarRepository
import com.aura.core.system.content.NewEvent
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.notify.NotificationItem
import com.aura.core.system.weather.Place
import com.aura.core.system.weather.WeatherReport
import com.aura.core.system.weather.WeatherService
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.ZonedDateTime

/**
 * The user's reminders, notes, calendar, notifications, messages, calls and weather on this phone,
 * for Luma's everyday tools. Texts come from Android's message store; chats of other apps are only
 * known from the notifications they show, because those apps keep their messages to themselves.
 */
class AndroidDesk(
    context: Context,
    private val directory: AndroidDeviceDirectory,
    private val notebook: LumaNotebook,
    private val calendar: CalendarRepository,
    private val weather: WeatherService,
    private val config: ConfigStore,
    private val capabilities: CapabilityRegistry,
    private val lang: () -> Lang,
) : Desk {
    private val app = context.applicationContext
    private val comms get() = CommsSystem.get(app)

    private fun t(en: String, ar: String) = if (lang() == Lang.Ar) ar else en

    // ---- Notes and reminders ------------------------------------------------------------------------ //

    override fun addNote(text: String): NoteRef = notebook.addNote(text).ref()
    override fun updateNote(id: Int, text: String): UndoHandle? = notebook.updateNote(id, text)?.let { old -> UndoHandle { notebook.restoreNote(old); true } }
    override fun deleteNote(id: Int): UndoHandle? = notebook.deleteNote(id)?.let { old -> UndoHandle { notebook.restoreNote(old); true } }

    override fun addReminder(text: String, at: ZonedDateTime, repeat: Repeat?): ReminderRef = notebook.addReminder(text, at.toInstant().toEpochMilli(), repeat).ref()
    override fun cancelReminder(id: Int): UndoHandle? = notebook.cancelReminder(id)?.let { old -> UndoHandle { notebook.restoreReminder(old); true } }
    override val exactReminders: Boolean get() = notebook.exact

    // ---- The calendar ---------------------------------------------------------------------------------- //

    override suspend fun events(days: ClosedRange<LocalDate>): List<EventRef> = calendar.between(days.start, days.endInclusive).map { it.ref() }

    override suspend fun addEvent(event: EventRef, repeat: Repeat?): Desk.Added? {
        val alert = if (event.allDay) null else ALERT_MINUTES
        val id = calendar.add(NewEvent(event.title, event.start, event.end, event.allDay, event.place, repeat?.rrule(), alert)) ?: return null
        return Desk.Added(UndoHandle { calendar.delete(id) }, alert)
    }

    // ---- Notifications ---------------------------------------------------------------------------------- //

    private fun item(key: String): NotificationItem? = NotificationHub.items.value.firstOrNull { it.key == key }

    override fun openNotification(key: String): Boolean = item(key)?.let { NotificationHub.open(app, it) } == true
    override fun dismissNotifications(keys: List<String>): Int = keys.count { key -> item(key)?.clearable == true && NotificationHub.dismiss(key) }
    override fun reply(key: String, text: String): Boolean = item(key)?.replyAction?.let { NotificationHub.reply(app, it, text) } == true

    // ---- Messages ------------------------------------------------------------------------------------------ //

    override suspend fun conversations(limit: Int): List<MessageRef> {
        val names = names()
        val texts = if (!capabilities.has(Capability.Sms)) emptyList() else comms.messages.conversations(limit).map { c ->
            val last = comms.messages.messages(c.threadId, limit = 1).lastOrNull()
            MessageRef(title(c, names), last?.let(::said) ?: c.snippet, time(c.timestamp), outgoing = last?.outgoing == true, unread = c.unreadCount)
        }
        val chats = chats().mapNotNull { (n, app) ->
            val lines = n.chat
            val text = lines.lastOrNull()?.let { l -> if (l.sender == null || l.sender == n.title) l.text else "${l.sender}: ${l.text}" } ?: n.text
            // The default message app announces texts that are in the message store as well.
            if (text.isBlank() || texts.any { (same(it.with, n.title) || PhoneNumbers.same(it.with, n.title)) && same(it.text, text) }) null
            else MessageRef(n.title, text, time(lines.lastOrNull()?.atMs ?: n.postedMs), unread = waiting(n).size.coerceAtLeast(1), via = app)
        }
        return (texts + chats).sortedByDescending { it.at }.take(limit)
    }

    override suspend fun messagesWith(who: String, limit: Int): List<MessageRef> {
        val names = names()
        val texts = if (!capabilities.has(Capability.Sms)) emptyList() else named(who, comms.messages.conversations(SEARCHED_THREADS)) { title(it, names) }.take(3).flatMap { c ->
            comms.messages.messages(c.threadId, limit).map { m -> MessageRef(title(c, names), said(m), time(m.timestamp), m.outgoing) }
        }
        val chats = named(who, chats()) { it.first.title }.ifEmpty { chats().filter { (n, _) -> n.chat.any { l -> l.sender != null && has(l.sender!!, who) } } }.flatMap { (n, app) ->
            n.chat.ifEmpty { null }?.map { l -> MessageRef(l.sender ?: n.title, l.text, time(l.atMs), outgoing = l.sender == null, via = app) }
                ?: listOf(MessageRef(n.title, n.text, time(n.postedMs), via = app))
        }.filter { c -> texts.none { same(it.text, c.text) } }
        return (texts + chats).sortedByDescending { it.at }.take(limit)
    }

    /** Chat notifications on the shade with the name of their app. */
    private fun chats(): List<Pair<NotificationItem, String>> =
        if (!capabilities.has(Capability.NotificationAccess)) emptyList()
        else directory.shown().filter { it.conversation && it.title.isNotBlank() }.map { it to directory.appName(it.packageName) }

    /** What came in since the user last wrote. */
    private fun waiting(n: NotificationItem) = n.chat.takeLastWhile { it.sender != null }

    private fun title(c: Conversation, names: Map<String, String>) = c.recipients.joinToString(", ") { names[PhoneNumbers.key(it)] ?: it }.ifBlank { t("an unknown sender", "مرسل مجهول") }

    private fun said(m: Message): String = m.body.ifBlank { m.subject.orEmpty() }.ifBlank {
        when {
            m.attachments.any { it.isImage } -> t("(a photo)", "(صورة)")
            m.attachments.any { it.isVideo } -> t("(a video)", "(فيديو)")
            m.attachments.any { it.isAudio } -> t("(a recording)", "(تسجيل صوتي)")
            else -> t("(an attachment)", "(مرفق)")
        }
    }

    private fun same(a: String, b: String) = TextNormalizer.normalize(a) == TextNormalizer.normalize(b)
    private fun has(name: String, who: String) = TextNormalizer.normalize(who).let { it.isNotEmpty() && it in TextNormalizer.normalize(name) }

    private fun <T> named(who: String, items: List<T>, name: (T) -> String): List<T> {
        val number = PhoneNumbers.isDialable(who)
        return items.filter { if (number) PhoneNumbers.same(name(it), who) else same(name(it), who) }
            .ifEmpty { items.filter { has(name(it), who) } }
            .ifEmpty { TextMatch.find(TextNormalizer.normalize(who), items) { name(it) } }
    }

    // ---- Calls ------------------------------------------------------------------------------------------------ //

    override suspend fun calls(limit: Int, missedOnly: Boolean): List<CallRef> {
        val names = names()
        val recent = comms.callLog.recent(if (missedOnly) SEARCHED_CALLS else limit)
        return (if (missedOnly) recent.filter { it.direction == CallDirection.Missed } else recent).take(limit).map { r ->
            CallRef(
                r.name?.takeIf { it.isNotBlank() } ?: names[PhoneNumbers.key(r.number)] ?: r.number.ifBlank { t("a hidden number", "رقم مخفي") },
                when (r.direction) {
                    CallDirection.Incoming -> CallKind.Incoming
                    CallDirection.Outgoing -> CallKind.Outgoing
                    CallDirection.Missed -> CallKind.Missed
                    CallDirection.Rejected, CallDirection.Blocked -> CallKind.Rejected
                    CallDirection.Voicemail -> CallKind.Other
                },
                time(r.timestamp), r.durationSec.toInt(),
            )
        }
    }

    /** Contact names by the end of their numbers, however those are written. */
    private fun names(): Map<String, String> = buildMap {
        for (c in (directory.contacts() as? Lookup.Ok)?.items.orEmpty()) for (p in c.phones) putIfAbsent(PhoneNumbers.key(p.number), c.name)
    }

    // ---- The weather --------------------------------------------------------------------------------------------- //

    override suspend fun weather(place: String?): Forecast {
        val prefs = config.current.weather
        if (!prefs.consented) return Forecast.Off
        val report = if (place == null) weather.report(prefs) else {
            val found = place(place) ?: return Forecast.Unreachable
            weather.forecast(found.firstOrNull() ?: return Forecast.UnknownPlace)
        }
        return report.fold({ Forecast.Ready(it.ref(prefs.metric)) }, { if (it.message == "location") Forecast.NoHome else Forecast.Unreachable })
    }

    override suspend fun setUpWeather(consent: Boolean, city: String?): Forecast? {
        if (!consent && !config.current.weather.consented) return Forecast.Off
        val home = city?.let { (place(it) ?: return Forecast.Unreachable).firstOrNull() ?: return Forecast.UnknownPlace }
        config.update { c ->
            val w = c.weather.copy(consented = true)
            c.copy(weather = if (home == null) w else w.copy(source = WeatherSource.City, city = home.name, latitude = home.latitude, longitude = home.longitude))
        }
        return null
    }

    /** Places called [name], looked up in the language it is written in and then in the other; null when the service can't be reached. */
    private suspend fun place(name: String): List<Place>? {
        val languages = if (TextNormalizer.normalize(name).any { it in '\u0600'..'\u06FF' }) listOf("ar", "en") else listOf("en", "ar")
        for (l in languages) weather.searchPlaces(name, l).getOrElse { return null }.ifEmpty { null }?.let { return it }
        return emptyList()
    }

    private companion object {
        /** Before a timed event Luma adds, as calendar apps do for their own. */
        const val ALERT_MINUTES = 30
        const val SEARCHED_THREADS = 200
        const val SEARCHED_CALLS = 200
    }
}

// ---- What the phone stores, as the assistant knows it ------------------------------------------------------------- //

internal fun time(ms: Long): ZonedDateTime = Instant.ofEpochMilli(ms).atZone(ZoneId.systemDefault())

internal fun LumaNote.ref() = NoteRef(id, text, time(createdMs))
internal fun LumaReminder.ref() = ReminderRef(id, text, time(atMs), repeat?.let { Repeat.parse(it) })

internal fun AgendaEvent.ref(): EventRef {
    val zone = ZoneId.systemDefault()
    return if (allDay) EventRef(title, firstDay().atStartOfDay(zone), lastDay().plusDays(1).atStartOfDay(zone), allDay = true, place = location)
    else EventRef(title, time(beginMs), time(endMs), place = location)
}

internal fun WeatherReport.ref(metric: Boolean) = WeatherRef(
    place, temperatureC, feelsLikeC, windKmh, Sky.valueOf(condition.name), isDay,
    days.map { DayWeather(LocalDate.parse(it.dateIso), it.minC, it.maxC, Sky.valueOf(WeatherService.condition(it.code).name)) }, metric,
)
