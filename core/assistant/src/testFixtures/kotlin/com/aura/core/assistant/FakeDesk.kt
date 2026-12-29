package com.aura.core.assistant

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
import com.aura.core.assistant.device.WeatherAccess
import com.aura.core.assistant.device.WeatherRef
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.text.TextNormalizer
import java.time.Clock
import java.time.LocalDate
import java.time.ZonedDateTime

/** A desk kept in memory, over the lists of a [FakeDirectory]. */
class FakeDesk(private val directory: FakeDirectory, private val clock: Clock) : Desk {
    private val now: ZonedDateTime get() = ZonedDateTime.now(clock)

    var calendar = true
    var alertMinutes: Int? = null
    val repeats = LinkedHashMap<String, Repeat>()
    var events: List<EventRef>
        get() = (directory.events as? Lookup.Ok)?.items.orEmpty()
        set(value) { directory.events = Lookup.Ok(value) }
    var messages: List<MessageRef> = emptyList()
    var calls: List<CallRef> = emptyList()
    val replies = ArrayList<Pair<String, String>>()
    val opened = ArrayList<String>()
    var takesReplies = true
    var home: String? = "Riyadh"
    var online = true
    val places = mutableMapOf("riyadh" to 19.0, "cairo" to 17.0, "london" to 6.0)

    override fun addNote(text: String) = NoteRef((directory.notes.maxOfOrNull { it.id } ?: 0) + 1, text, now).also { directory.notes += it }
    override fun updateNote(id: Int, text: String): UndoHandle? {
        val old = directory.notes.firstOrNull { it.id == id } ?: return null
        directory.notes = directory.notes.map { if (it.id == id) it.copy(text = text) else it }
        return UndoHandle { directory.notes = directory.notes.map { if (it.id == id) old else it }; true }
    }
    override fun deleteNote(id: Int): UndoHandle? {
        val old = directory.notes.firstOrNull { it.id == id } ?: return null
        directory.notes -= old
        return UndoHandle { directory.notes += old; true }
    }

    override val exactReminders = true
    override fun addReminder(text: String, at: ZonedDateTime, repeat: Repeat?) =
        ReminderRef((directory.reminders.maxOfOrNull { it.id } ?: 0) + 1, text, at, repeat).also { directory.reminders += it }
    override fun cancelReminder(id: Int): UndoHandle? {
        val old = directory.reminders.firstOrNull { it.id == id } ?: return null
        directory.reminders -= old
        return UndoHandle { directory.reminders += old; true }
    }

    override suspend fun events(days: ClosedRange<LocalDate>) =
        events.filter { it.start.toLocalDate() <= days.endInclusive && it.end.minusNanos(1).toLocalDate() >= days.start }.sortedBy { it.start }
    override suspend fun addEvent(event: EventRef, repeat: Repeat?): Desk.Added? {
        if (!calendar) return null
        events = events + event
        repeat?.let { repeats[event.title] = it }
        return Desk.Added(UndoHandle { events = events - event; true }, alertMinutes.takeIf { !event.allDay })
    }

    override fun openNotification(key: String) = opened.add(key)
    override fun dismissNotifications(keys: List<String>): Int {
        val all = (directory.notifications as? Lookup.Ok)?.items.orEmpty()
        directory.notifications = Lookup.Ok(all.filter { it.key !in keys })
        return all.count { it.key in keys }
    }
    override fun reply(key: String, text: String): Boolean {
        if (takesReplies) replies += key to text
        return takesReplies
    }

    override suspend fun conversations(limit: Int) = messages.sortedByDescending { it.at }.distinctBy { it.with to it.via }.take(limit)
    override suspend fun messagesWith(who: String, limit: Int) =
        messages.filter { TextNormalizer.normalize(who) in TextNormalizer.normalize(it.with) }.sortedByDescending { it.at }.take(limit)
    override suspend fun calls(limit: Int, missedOnly: Boolean) = calls.filter { !missedOnly || it.kind == CallKind.Missed }.sortedByDescending { it.at }.take(limit)

    override suspend fun weather(place: String?): Forecast {
        if (!directory.weather.allowed) return Forecast.Off
        val name = place ?: home ?: return Forecast.NoHome
        if (!online) return Forecast.Unreachable
        val t = places[TextNormalizer.normalize(name)] ?: return Forecast.UnknownPlace
        val today = now.toLocalDate()
        return Forecast.Ready(
            WeatherRef(name, t, t - 1, 11.0, Sky.Clear, isDay = true, days = (0L..9L).map { DayWeather(today.plusDays(it), t - 7 + it, t + 2 + it, if (it == 2L) Sky.Rain else Sky.Clear) }),
        )
    }
    override suspend fun setUpWeather(consent: Boolean, city: String?): Forecast? {
        if (city != null) {
            if (!online) return Forecast.Unreachable
            if (TextNormalizer.normalize(city) !in places) return Forecast.UnknownPlace
            home = city
        }
        directory.weather = WeatherAccess(allowed = directory.weather.allowed || consent, hasPlace = home != null)
        return null
    }
}
