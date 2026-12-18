package com.aura.core.system.content

import android.content.ContentUris
import android.content.Context
import android.provider.CalendarContract
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

data class AgendaEvent(
    val eventId: Long,
    val title: String,
    val beginMs: Long,
    val endMs: Long,
    val allDay: Boolean,
    val location: String?,
    val color: Int?,
)

/** Upcoming events from visible calendars (requires READ_CALENDAR). */
class CalendarRepository(context: Context) {
    private val resolver = context.applicationContext.contentResolver

    suspend fun upcoming(days: Int = 7, limit: Int = 30, now: Long = System.currentTimeMillis()): List<AgendaEvent> = withContext(Dispatchers.IO) {
        val builder = CalendarContract.Instances.CONTENT_URI.buildUpon()
        ContentUris.appendId(builder, now - 12 * 3_600_000L)
        ContentUris.appendId(builder, now + days * 86_400_000L)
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
                val end = c.getLong(3)
                val allDay = c.getInt(4) == 1
                if (end < now && !allDay) continue
                out += AgendaEvent(c.getLong(0), c.getString(1)?.takeIf { it.isNotBlank() } ?: "—", c.getLong(2), end, allDay, c.getString(5)?.takeIf { it.isNotBlank() }, if (c.isNull(6)) null else c.getInt(6))
                if (out.size >= limit) break
            }
        }
        out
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
}
