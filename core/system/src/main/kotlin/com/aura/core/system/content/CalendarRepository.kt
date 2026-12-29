package com.aura.core.system.content

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.provider.CalendarContract
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.time.Duration
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.ZoneOffset
import java.time.ZonedDateTime

data class AgendaEvent(
    val eventId: Long,
    val title: String,
    /** For an all-day event midnight in UTC, as calendars store it: read its days with [firstDay] and [lastDay]. */
    val beginMs: Long,
    val endMs: Long,
    val allDay: Boolean,
    val location: String?,
    val color: Int?,
) {
    fun firstDay(zone: ZoneId = ZoneId.systemDefault()): LocalDate = Instant.ofEpochMilli(beginMs).atZone(if (allDay) ZoneOffset.UTC else zone).toLocalDate()

    /** The last day it touches; an all-day event ends at the midnight after it. */
    fun lastDay(zone: ZoneId = ZoneId.systemDefault()): LocalDate =
        Instant.ofEpochMilli((endMs - 1).coerceAtLeast(beginMs)).atZone(if (allDay) ZoneOffset.UTC else zone).toLocalDate()
}

/** An event to add. An all-day one runs from the day of [start] to the day before [end], or for that one day. */
data class NewEvent(
    val title: String,
    val start: ZonedDateTime,
    val end: ZonedDateTime,
    val allDay: Boolean = false,
    val location: String? = null,
    /** How it repeats, in the calendar's own notation ("FREQ=WEEKLY;BYDAY=MO"). */
    val rrule: String? = null,
    /** Minutes before it to alert the user; null for no alert. */
    val alertMinutes: Int? = null,
)

/** Events of the user's visible calendars (requires READ_CALENDAR; adding and deleting WRITE_CALENDAR). */
class CalendarRepository(context: Context) {
    private val resolver = context.applicationContext.contentResolver

    /** What is still to come in the next [days], soonest first; all-day events of today included. */
    suspend fun upcoming(days: Int = 7, limit: Int = 30, now: Long = System.currentTimeMillis()): List<AgendaEvent> {
        val today = Instant.ofEpochMilli(now).atZone(ZoneId.systemDefault()).toLocalDate()
        return instances(now - DAY_MS / 2, now + days * DAY_MS) { if (it.allDay) !it.lastDay().isBefore(today) else it.endMs >= now }.take(limit)
    }

    /** Everything on the calendar from [first] to [last], both included. */
    suspend fun between(first: LocalDate, last: LocalDate, limit: Int = 200): List<AgendaEvent> {
        val zone = ZoneId.systemDefault()
        // All-day events are kept in UTC, up to 14 hours off the days they mean here.
        val from = first.atStartOfDay(zone).toInstant().toEpochMilli() - DAY_MS / 2
        val to = last.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli() + DAY_MS / 2
        return instances(from, to) { !it.lastDay().isBefore(first) && !it.firstDay().isAfter(last) }.take(limit)
    }

    private suspend fun instances(fromMs: Long, toMs: Long, keep: (AgendaEvent) -> Boolean): List<AgendaEvent> = withContext(Dispatchers.IO) {
        val builder = CalendarContract.Instances.CONTENT_URI.buildUpon()
        ContentUris.appendId(builder, fromMs)
        ContentUris.appendId(builder, toMs)
        val out = ArrayList<AgendaEvent>()
        resolver.query(
            builder.build(),
            arrayOf(
                CalendarContract.Instances.EVENT_ID, CalendarContract.Instances.TITLE, CalendarContract.Instances.BEGIN,
                CalendarContract.Instances.END, CalendarContract.Instances.ALL_DAY, CalendarContract.Instances.EVENT_LOCATION,
                CalendarContract.Instances.DISPLAY_COLOR,
            ),
            "${CalendarContract.Instances.VISIBLE} = 1", null, "${CalendarContract.Instances.BEGIN} ASC",
        )?.use { c ->
            while (c.moveToNext()) {
                val e = AgendaEvent(
                    c.getLong(0), c.getString(1)?.takeIf { it.isNotBlank() } ?: "—", c.getLong(2), c.getLong(3), c.getInt(4) == 1,
                    c.getString(5)?.takeIf { it.isNotBlank() }, if (c.isNull(6)) null else c.getInt(6),
                )
                if (keep(e)) out += e
            }
        }
        out
    }

    /**
     * Adds [e] to the calendar the user's own events go to: the primary one of their account, else
     * the first they can write to. Returns the event's id, or null without a writable calendar.
     */
    suspend fun add(e: NewEvent): Long? = withContext(Dispatchers.IO) {
        val calendarId = writableCalendar() ?: return@withContext null
        val zone = if (e.allDay) ZoneOffset.UTC else e.start.zone
        val begin = if (e.allDay) e.start.toLocalDate().atStartOfDay(zone).toInstant() else e.start.toInstant()
        val end = if (e.allDay) maxOf(e.end.toLocalDate(), e.start.toLocalDate().plusDays(1)).atStartOfDay(zone).toInstant() else e.end.toInstant()
        val seconds = Duration.between(begin, end).seconds
        val values = ContentValues().apply {
            put(CalendarContract.Events.CALENDAR_ID, calendarId)
            put(CalendarContract.Events.TITLE, e.title)
            put(CalendarContract.Events.DTSTART, begin.toEpochMilli())
            put(CalendarContract.Events.EVENT_TIMEZONE, if (e.allDay) "UTC" else zone.id)
            if (e.allDay) put(CalendarContract.Events.ALL_DAY, 1)
            // A repeating event has a length instead of an end.
            if (e.rrule != null) {
                put(CalendarContract.Events.RRULE, e.rrule)
                put(CalendarContract.Events.DURATION, if (e.allDay) "P${seconds / 86_400}D" else "P${seconds}S")
            } else put(CalendarContract.Events.DTEND, end.toEpochMilli())
            if (!e.location.isNullOrBlank()) put(CalendarContract.Events.EVENT_LOCATION, e.location)
        }
        val id = resolver.insert(CalendarContract.Events.CONTENT_URI, values)?.let { ContentUris.parseId(it) }
        if (id != null && e.alertMinutes != null) {
            // The event stands even when its alert can't be added.
            runCatching {
                resolver.insert(CalendarContract.Reminders.CONTENT_URI, ContentValues().apply {
                    put(CalendarContract.Reminders.EVENT_ID, id)
                    put(CalendarContract.Reminders.MINUTES, e.alertMinutes)
                    put(CalendarContract.Reminders.METHOD, CalendarContract.Reminders.METHOD_ALERT)
                })
            }
        }
        id
    }

    private fun writableCalendar(): Long? = resolver.query(
        CalendarContract.Calendars.CONTENT_URI,
        arrayOf(CalendarContract.Calendars._ID, CalendarContract.Calendars.IS_PRIMARY, CalendarContract.Calendars.ACCOUNT_TYPE),
        "${CalendarContract.Calendars.CALENDAR_ACCESS_LEVEL} >= ${CalendarContract.Calendars.CAL_ACCESS_CONTRIBUTOR} AND ${CalendarContract.Calendars.VISIBLE} = 1",
        null, null,
    )?.use { c ->
        val found = ArrayList<Triple<Long, Boolean, Boolean>>()
        while (c.moveToNext()) found += Triple(c.getLong(0), !c.isNull(1) && c.getInt(1) == 1, c.getString(2) != CalendarContract.ACCOUNT_TYPE_LOCAL)
        // One kept in an account is on the user's other devices too.
        (found.firstOrNull { it.second && it.third } ?: found.firstOrNull { it.second } ?: found.firstOrNull())?.first
    }

    /** Deletes an event this app added (undo for [add]). */
    suspend fun delete(eventId: Long): Boolean = withContext(Dispatchers.IO) {
        resolver.delete(ContentUris.withAppendedId(CalendarContract.Events.CONTENT_URI, eventId), null, null) > 0
    }

    /** Days of [year]/[month] (1-12) that have at least one event, for the month view. */
    suspend fun busyDays(year: Int, month: Int): Set<Int> = withContext(Dispatchers.IO) {
        val cal = java.util.Calendar.getInstance().apply { clear(); set(year, month - 1, 1) }
        val start = cal.timeInMillis
        cal.add(java.util.Calendar.MONTH, 1)
        val end = cal.timeInMillis
        val builder = CalendarContract.Instances.CONTENT_URI.buildUpon()
        ContentUris.appendId(builder, start)
        ContentUris.appendId(builder, end)
        val days = HashSet<Int>()
        resolver.query(builder.build(), arrayOf(CalendarContract.Instances.START_DAY), "${CalendarContract.Instances.VISIBLE} = 1", null, null)?.use { c ->
            val julianStart = android.text.format.Time.getJulianDay(start, java.util.TimeZone.getDefault().getOffset(start) / 1000L)
            while (c.moveToNext()) days += c.getInt(0) - julianStart + 1
        }
        days
    }

    private companion object {
        const val DAY_MS = 86_400_000L
    }
}
