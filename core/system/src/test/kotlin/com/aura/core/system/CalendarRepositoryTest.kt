package com.aura.core.system

import android.app.Application
import android.net.Uri
import android.provider.CalendarContract
import androidx.test.core.app.ApplicationProvider
import com.aura.core.system.content.CalendarRepository
import com.aura.core.system.content.NewEvent
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowContentResolver
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import java.util.TimeZone
import kotlin.test.assertEquals
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** The user's calendar as Android stores it: all-day events in UTC, repeating ones by their length. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class CalendarRepositoryTest {
    private val app = ApplicationProvider.getApplicationContext<Application>()
    private val home = TimeZone.getDefault()
    private val zone = ZoneId.of("America/Los_Angeles")
    private var calendars = listOf(calendar(1, local = true), calendar(2), calendar(3, primary = true))
    private var events = emptyList<Map<String, Any?>>()
    private val provider = RowsProvider { uri -> if ("instances" in uri.path.orEmpty()) events else calendars }
    private val repo = CalendarRepository(app)

    private fun calendar(id: Long, primary: Boolean = false, local: Boolean = false) = mapOf<String, Any?>(
        CalendarContract.Calendars._ID to id, CalendarContract.Calendars.IS_PRIMARY to if (primary) 1 else 0,
        CalendarContract.Calendars.ACCOUNT_TYPE to if (local) CalendarContract.ACCOUNT_TYPE_LOCAL else "com.google",
    )

    private fun event(title: String, begin: Long, end: Long, allDay: Boolean = false) = mapOf<String, Any?>(
        CalendarContract.Instances.EVENT_ID to 7L, CalendarContract.Instances.TITLE to title, CalendarContract.Instances.BEGIN to begin,
        CalendarContract.Instances.END to end, CalendarContract.Instances.ALL_DAY to if (allDay) 1 else 0,
    )

    private fun local(text: String) = LocalDateTime.parse(text).atZone(zone)
    private fun ms(text: String) = local(text).toInstant().toEpochMilli()
    private fun utc(day: String) = LocalDate.parse(day).atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli()

    @Before fun inCalifornia() {
        TimeZone.setDefault(TimeZone.getTimeZone(zone))
        ShadowContentResolver.registerProviderInternal(CalendarContract.AUTHORITY, provider)
    }

    @After fun backHome() = TimeZone.setDefault(home)

    @Test fun allDayEventsBelongToTheDayOnTheCalendarWhateverTheTimeZone() = runBlocking {
        events = listOf(
            event("Sara's birthday", utc("2026-12-19"), utc("2026-12-20"), allDay = true),
            event("Late dinner", ms("2026-12-19T22:00"), ms("2026-12-20T00:30")),
        )
        suspend fun titles(day: String) = LocalDate.parse(day).let { d -> repo.between(d, d).map { it.title } }
        assertEquals(emptyList(), titles("2026-12-18"), "midnight in UTC is still the 18th in California")
        assertEquals(listOf("Sara's birthday", "Late dinner"), titles("2026-12-19"))
        assertEquals(listOf("Late dinner"), titles("2026-12-20"))
        assertEquals(listOf("Sara's birthday", "Late dinner"), repo.upcoming(now = ms("2026-12-19T20:00")).map { it.title }, "today's all-day event is still on")
        assertEquals(listOf("Late dinner"), repo.upcoming(now = ms("2026-12-20T00:10")).map { it.title })
    }

    @Test fun anEventGoesToThePrimaryCalendarWithItsAlert() = runBlocking {
        val id = repo.add(NewEvent("Dentist", local("2026-12-21T15:00"), local("2026-12-21T16:00"), location = "Main Street 5", alertMinutes = 30))
        assertEquals(101L, id)
        val (event, reminder) = provider.inserted
        assertEquals(CalendarContract.Events.CONTENT_URI, event.first)
        assertEquals(3L, event.second.getAsLong(CalendarContract.Events.CALENDAR_ID))
        assertEquals(ms("2026-12-21T15:00"), event.second.getAsLong(CalendarContract.Events.DTSTART))
        assertEquals(ms("2026-12-21T16:00"), event.second.getAsLong(CalendarContract.Events.DTEND))
        assertEquals("America/Los_Angeles", event.second.getAsString(CalendarContract.Events.EVENT_TIMEZONE))
        assertEquals("Main Street 5", event.second.getAsString(CalendarContract.Events.EVENT_LOCATION))
        assertEquals(101L, reminder.second.getAsLong(CalendarContract.Reminders.EVENT_ID))
        assertEquals(30, reminder.second.getAsInteger(CalendarContract.Reminders.MINUTES))

        assertTrue(repo.delete(101))
        assertEquals(Uri.withAppendedPath(CalendarContract.Events.CONTENT_URI, "101"), provider.deleted.single())
    }

    @Test fun repeatingAndAllDayEventsAreStoredTheWayCalendarsKeepThem() = runBlocking {
        repo.add(NewEvent("Yoga", local("2026-12-21T18:00"), local("2026-12-21T19:30"), rrule = "FREQ=WEEKLY;BYDAY=MO"))
        repo.add(NewEvent("Trip", local("2026-12-24T00:00"), local("2026-12-27T00:00"), allDay = true))
        repo.add(NewEvent("Omar's birthday", local("2026-12-30T00:00"), local("2026-12-31T00:00"), allDay = true, rrule = "FREQ=YEARLY"))
        val (yoga, trip, birthday) = provider.inserted.map { it.second }
        assertEquals("P5400S" to null, yoga.getAsString(CalendarContract.Events.DURATION) to yoga.getAsLong(CalendarContract.Events.DTEND))
        assertEquals(utc("2026-12-24") to utc("2026-12-27"), trip.getAsLong(CalendarContract.Events.DTSTART) to trip.getAsLong(CalendarContract.Events.DTEND))
        assertEquals("UTC", trip.getAsString(CalendarContract.Events.EVENT_TIMEZONE))
        assertEquals("P1D", birthday.getAsString(CalendarContract.Events.DURATION))
    }

    @Test fun withoutACalendarToWriteToNothingIsAdded() = runBlocking {
        calendars = emptyList()
        assertNull(repo.add(NewEvent("Dentist", local("2026-12-21T15:00"), local("2026-12-21T16:00"))))
        assertTrue(provider.inserted.isEmpty())
        calendars = listOf(calendar(1, local = true), calendar(2))
        repo.add(NewEvent("Dentist", local("2026-12-21T15:00"), local("2026-12-21T16:00")))
        assertEquals(1L, provider.inserted.single().second.getAsLong(CalendarContract.Events.CALENDAR_ID), "without a primary one, the first")
    }
}
