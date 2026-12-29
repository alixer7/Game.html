package com.aura.core.system

import android.app.AlarmManager
import android.app.Application
import android.app.NotificationManager
import android.content.Intent
import androidx.test.core.app.ApplicationProvider
import com.aura.core.assistant.agent.Repeat
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.agent.ReminderReceiver
import org.junit.After
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowAlarmManager
import java.time.LocalDateTime
import java.time.ZoneId
import java.util.TimeZone
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** Luma's notes and reminders: kept across a restart, and going off at the time the user means. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class LumaNotebookTest {
    private val app = ApplicationProvider.getApplicationContext<Application>()
    private val alarms = shadowOf(app.getSystemService(AlarmManager::class.java))
    private val shade = shadowOf(app.getSystemService(NotificationManager::class.java))
    private val home = TimeZone.getDefault()
    private var now = 0L
    private val book by lazy { LumaNotebook(app) { now } }

    private fun at(text: String, zone: String = "Asia/Riyadh"): Long = LocalDateTime.parse(text).atZone(ZoneId.of(zone)).toInstant().toEpochMilli()
    private fun wall(ms: Long): String = java.time.Instant.ofEpochMilli(ms).atZone(ZoneId.systemDefault()).toLocalDateTime().toString()
    private fun due() = alarms.scheduledAlarms.map { wall(it.triggerAtMs) }.sorted()

    @Before fun friday() {
        TimeZone.setDefault(TimeZone.getTimeZone("Asia/Riyadh"))
        ShadowAlarmManager.setCanScheduleExactAlarms(true)
        now = at("2026-12-18T10:30")
    }

    @After fun backHome() = TimeZone.setDefault(home)

    @Test fun aReminderGoesOffOnceWithSnoozeAndIsGone() {
        val r = book.addReminder("call mom", at("2026-12-18T17:00"))
        assertEquals(listOf("2026-12-18T17:00"), due())
        assertTrue(book.exact)

        now = at("2026-12-18T17:00")
        book.fire(r.id)
        assertTrue(book.reminders().isEmpty())
        val n = shade.allNotifications.single()
        assertEquals("call mom", shadowOf(n).contentText)

        // "Remind me again": ten minutes later, and the notification goes.
        val again = shadowOf(n.actions.single().actionIntent).savedIntent
        ReminderReceiver().onReceive(app, again)
        assertTrue(shade.allNotifications.isEmpty())
        assertEquals("call mom", LumaNotebook(app).reminders().single().text)
    }

    @Test fun onesThatRepeatSetTheirNextTime() {
        val daily = book.addReminder("vitamins", at("2026-12-19T08:00"), Repeat.parse("daily"))
        val monthly = book.addReminder("pay the rent", at("2026-12-31T09:00"), Repeat.parse("monthly"))
        now = at("2026-12-19T08:00")
        book.fire(daily.id)
        assertEquals("2026-12-20T08:00", wall(book.reminders().first { it.id == daily.id }.atMs))
        // The 31st again, in months that have one, and the last day in those that don't.
        now = at("2026-12-31T09:00")
        book.fire(monthly.id)
        assertEquals("2027-01-31T09:00", wall(book.reminders().first { it.id == monthly.id }.atMs))
        now = at("2027-01-31T09:00")
        book.fire(monthly.id)
        assertEquals("2027-02-28T09:00", wall(book.reminders().first { it.id == monthly.id }.atMs))
        now = at("2027-02-28T09:00")
        book.fire(monthly.id)
        assertEquals("2027-03-31T09:00", wall(book.reminders().first { it.id == monthly.id }.atMs))
    }

    @Test fun nineInTheMorningStaysNineInTheMorningAbroad() {
        val daily = book.addReminder("vitamins", at("2026-12-19T09:00"), Repeat.parse("daily"))
        val once = book.addReminder("the call with Omar", at("2026-12-19T15:00"))
        TimeZone.setDefault(TimeZone.getTimeZone("Europe/London"))
        book.rescheduleAll(moved = true)
        assertEquals("2026-12-19T09:00", wall(book.reminders().first { it.id == daily.id }.atMs))
        assertEquals("2026-12-19T12:00", wall(book.reminders().first { it.id == once.id }.atMs), "a moment stays that moment")
    }

    @Test fun whatCameDueWhileThePhoneWasOffIsSaidAfterwards() {
        book.addReminder("take the bread out", at("2026-12-18T11:00"))
        book.addReminder("call mom", at("2026-12-18T17:00"))
        alarms.scheduledAlarms.toList().forEach { app.getSystemService(AlarmManager::class.java).cancel(it.operation!!) }
        now = at("2026-12-18T12:00")
        book.rescheduleAll()
        assertEquals("take the bread out", shadowOf(shade.allNotifications.single()).contentText)
        assertEquals(listOf("2026-12-18T17:00"), due())
    }

    @Test fun cancellingTakesTheAlarmBackAndUndoRestoresIt() {
        val r = book.addReminder("call mom", at("2026-12-18T17:00"))
        val gone = assertNotNull(book.cancelReminder(r.id))
        assertTrue(due().isEmpty() && book.reminders().isEmpty())
        assertNull(book.cancelReminder(r.id))
        book.restoreReminder(gone)
        assertEquals(listOf("2026-12-18T17:00"), due())
        assertEquals(listOf(r), book.reminders())
    }

    @Test fun withoutExactAlarmsItSaysSo() {
        ShadowAlarmManager.setCanScheduleExactAlarms(false)
        book.addReminder("call mom", at("2026-12-18T17:00"))
        assertFalse(book.exact)
        assertEquals(1, alarms.scheduledAlarms.size, "scheduled all the same, as close as Android allows")
    }

    @Test fun notesAreKeptChangedAndPutBack() {
        val list = book.addNote("Shopping: milk")
        val wifi = book.addNote("Wi-Fi password: orange-42")
        val before = assertNotNull(book.updateNote(list.id, "Shopping: milk, bread"))
        assertEquals(listOf("Shopping: milk, bread", wifi.text), LumaNotebook(app).notes().map { it.text }, "a second instance reads the same file")
        book.restoreNote(before)
        assertEquals("Shopping: milk", book.notes().first().text)
        val gone = assertNotNull(book.deleteNote(list.id))
        assertEquals(listOf(wifi), book.notes())
        book.restoreNote(gone)
        assertEquals(listOf(list, wifi), book.notes())
        assertNull(book.updateNote(99, "x"))
    }

    @Test fun theReceiverActsOnlyOnItsOwnIntents() {
        ReminderReceiver().onReceive(app, Intent("com.example.OTHER"))
        assertTrue(shade.allNotifications.isEmpty() && due().isEmpty())
    }
}
