package com.aura.core.assistant

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.DeskTools
import com.aura.core.assistant.agent.Lists
import com.aura.core.assistant.agent.ModelArguments
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.device.CallKind
import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.WeatherAccess
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.ZonedDateTime
import kotlin.test.Test
import kotlin.test.assertContains
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** The tools that look after the user's day, over a desk kept in memory. It is Friday 18 December 2026, 10:30. */
class DeskToolsTest {
    private val clock = MutableClock()
    private val directory = FakeDirectory()
    private val desk = FakeDesk(directory, clock)
    private var lang = Lang.En
    private val allowed = mutableSetOf("calendar.read", "notifications.read", "calllog.read", "sms.read")
    private val now: ZonedDateTime get() = ZonedDateTime.now(clock)
    private val tools = DeskTools(desk, directory, now = { now }, lang = { lang }, can = { it in allowed })

    private fun args(vararg a: Pair<String, Any?>) = JsonObject(a.filter { it.second != null }.associate { (k, v) -> k to when (v) { is Number -> JsonPrimitive(v); is Boolean -> JsonPrimitive(v); else -> JsonPrimitive(v.toString()) } })
    private fun run(tool: String, vararg a: Pair<String, Any?>): ActionResult = runBlocking { tools.run(AgentCall(tool, args(*a))) }
    private fun done(tool: String, vararg a: Pair<String, Any?>): ActionResult.Done = assertIs(run(tool, *a), "$tool failed")
    private fun said(tool: String, vararg a: Pair<String, Any?>): String = done(tool, *a).phrase!!.args.getValue("text").toString()
    private fun undo(r: ActionResult.Done) = runBlocking { assertTrue(assertNotNull(r.undo).undo()) }
    private fun at(day: Int, hour: Int, minute: Int = 0) = now.withDayOfMonth(day).withHour(hour).withMinute(minute).withSecond(0).withNano(0)

    @Test fun remindersAreSetListedCancelledAndPutBack() {
        val set = done("add_reminder", "text" to "call the bank", "at" to "2026-12-18 17:00:00")
        assertEquals("Okay, I'll remind you today at 5:00 PM: call the bank.", set.phrase!!.args["text"])
        assertEquals("Reminder 1 set for Fri 18 Dec 17:00: call the bank.", set.output)
        done("add_reminder", "text" to "vitamins", "at" to "2026-12-19 09:00:00", "repeat" to "daily")
        assertEquals(Repeat(Repeat.Every.Day), directory.reminders[1].repeat)
        assertEquals("You have 2 reminders:\nToday at 5:00 PM: call the bank\nEvery day at 9:00 AM: vitamins", said("list_reminders"))
        val gone = done("cancel_reminder", "id" to 1)
        assertEquals(listOf("vitamins"), directory.reminders.map { it.text })
        undo(gone)
        assertEquals(setOf("vitamins", "call the bank"), directory.reminders.map { it.text }.toSet())
        assertEquals("Cancelled all 2 reminders.", said("cancel_reminder", "id" to "all"))
        assertTrue(directory.reminders.isEmpty())
    }

    @Test fun aListIsMadeGrownShortenedAndCleared() {
        assertEquals("I started a shopping list with milk and eggs.", said("add_to_list", "items" to "milk, eggs"))
        assertEquals("Added bread to your shopping list.", said("add_to_list", "items" to "bread, milk"))
        assertEquals("That's already on your shopping list.", said("add_to_list", "items" to "Eggs"))
        assertEquals(listOf("milk", "eggs", "bread"), Lists.entries(directory.notes.single().text))
        val off = done("remove_from_list", "item" to "eggs")
        assertEquals("Took eggs off your shopping list.", off.phrase!!.args["text"])
        undo(off)
        assertEquals("Shopping list:\n• milk\n• eggs\n• bread", said("show_list"))
        assertEquals("You have no packing list. You have: shopping list.", said("show_list", "list" to "packing"))
        assertEquals("“cheese” isn't on your shopping list.", said("remove_from_list", "item" to "cheese"))
        assertEquals("Your shopping list is empty now. I took off milk, eggs and bread.", said("remove_from_list", "item" to "all"))
        assertEquals("Your shopping list is empty.", said("show_list"))
        assertEquals("Your shopping list was empty already.", said("remove_from_list", "item" to "all"))
    }

    @Test fun notesAreFoundByWhatTheySay() {
        done("add_note", "text" to "The wifi password is sunshine42")
        done("add_note", "text" to "Buy a gift for Lina")
        assertEquals("Your note says: “The wifi password is sunshine42”.", said("find_notes", "query" to "wifi password"))
        assertEquals("I have no note about “parking”.", said("find_notes", "query" to "parking"))
        undo(done("delete_note", "id" to 1))
        assertEquals(2, directory.notes.size)
        assertEquals("no note with that id; list the notes again", tools.preview(AgentCall("delete_note", args("id" to 9))).error)
    }

    @Test fun theCalendarAnswersByDayByNameAndByWhatIsNext() {
        desk.events = listOf(
            EventRef("Team standup", at(18, 9), at(18, 9, 15)),
            EventRef("Dentist", at(18, 15), at(18, 16), place = "Olaya clinic"),
            EventRef("National holiday", at(19, 0), at(20, 0), allDay = true),
            EventRef("Team standup", at(21, 9), at(21, 9, 15)),
            EventRef("Flight to Cairo", now.plusDays(40), now.plusDays(40).plusHours(3)),
        )
        assertEquals("You have 1 thing today:\n3:00 PM to 4:00 PM: Dentist, Olaya clinic", said("list_events", "when" to "2026-12-18 to 2026-12-18"))
        assertEquals("You have 1 thing tomorrow:\nAll day: National holiday", said("list_events", "when" to "tomorrow"))
        assertEquals("Next is Dentist, today at 3:00 PM, Olaya clinic.", said("list_events", "next" to true))
        assertEquals("Team standup is on Monday at 9:00 AM.", said("list_events", "about" to "standup"))
        assertContains(said("list_events", "about" to "flight"), "Flight to Cairo is on Wednesday 27 January")
        assertEquals("Your calendar is free on Tuesday.", said("list_events", "when" to "2026-12-22 to 2026-12-22"))
        assertEquals("I couldn't find “gym” in your calendar.", said("list_events", "about" to "gym"))
    }

    @Test fun eventsGoOnTheCalendarWithALengthARepeatOrForWholeDays() {
        val lunch = done("add_event", "title" to "Lunch with Sara", "start" to "2026-12-19 13:00:00")
        assertEquals("Added to your calendar: Lunch with Sara, tomorrow at 1:00 PM.", lunch.phrase!!.args["text"])
        assertEquals(at(19, 14), desk.events.single().end)
        undo(lunch)
        assertTrue(desk.events.isEmpty())
        done("add_event", "title" to "Trip", "start" to "2026-12-24", "end" to "2026-12-26", "all_day" to true)
        assertEquals(at(24, 0) to at(27, 0), desk.events.single().let { it.start to it.end })
        done("add_event", "title" to "Gym", "start" to "2026-12-21 18:00:00", "end" to "2026-12-21 19:30:00", "repeat" to "mon,wed")
        assertEquals("mon,wed", desk.repeats.getValue("Gym").toString())
        desk.calendar = false
        val none = assertIs<ActionResult.Failed>(run("add_event", "title" to "X", "start" to "2026-12-19 13:00:00"))
        assertContains(none.phrase!!.args["text"].toString(), "no calendar on this phone")
    }

    @Test fun notificationsHaveShortNamesAndTakeReplies() {
        directory.notifications = Lookup.Ok(listOf(
            NotificationRef("0|com.whatsapp|1|a", "WhatsApp", "Khaled", "Where are you?", true, now.minusMinutes(5)),
            NotificationRef("0|com.spotify.music|2|b", "Spotify", "New album", "By Fairuz", false, now.minusMinutes(50)),
        ))
        val listed = done("list_notifications")
        assertEquals("You have 2 notifications:\nKhaled on WhatsApp: Where are you?\nNew album on Spotify: By Fairuz", listed.phrase!!.args["text"])
        assertContains(listed.output!!, "n1 · WhatsApp · Khaled: Where are you? (can reply) · 5m ago")
        val asked = tools.preview(AgentCall("reply_notification", args("key" to "n1", "text" to "On my way")))
        assertEquals(Risk.Sensitive, asked.risk)
        assertEquals("Reply to Khaled on WhatsApp: “On my way”", asked.summary)
        assertEquals("Replied to Khaled.", said("reply_notification", "key" to "n1", "text" to "On my way"))
        assertEquals(listOf("0|com.whatsapp|1|a" to "On my way"), desk.replies.toList())
        assertContains(tools.preview(AgentCall("reply_notification", args("key" to "n2", "text" to "hi"))).error!!, "takes no reply")
        assertContains(tools.preview(AgentCall("open_notification", args("key" to "n7"))).error!!, "list the notifications again")
        desk.takesReplies = false
        assertIs<ActionResult.Failed>(run("reply_notification", "key" to "n1", "text" to "On my way"))
        assertEquals("Cleared 1 notification from Spotify.", said("clear_notifications", "app" to "spotify"))
        assertEquals("Cleared 1 notification.", said("clear_notifications"))
        assertEquals("There was nothing to clear.", said("clear_notifications"))
    }

    @Test fun messagesComeFromTextsAndChatsWhicheverMayBeRead() {
        desk.messages = listOf(
            MessageRef("Sara Ahmed", "Can we move lunch?", now.minusHours(2), unread = 1),
            MessageRef("Omar", "Thanks!", now.minusHours(4), via = "WhatsApp"),
            MessageRef("Sara Ahmed", "See you at 1", now.minusHours(3), outgoing = true),
        )
        assertEquals("A new message from Sara Ahmed, 2 hours ago: Can we move lunch?", said("read_messages"))
        assertEquals("Omar on WhatsApp, 4 hours ago: Thanks!", said("read_messages", "who" to "Omar"))
        allowed -= "sms.read"
        done("read_messages")
        allowed -= "notifications.read"
        assertEquals("notifications.read", assertIs<ActionResult.Failed>(run("read_messages")).capability)
    }

    @Test fun missedCallsAreThoseOfTheLastWeek() {
        desk.calls = listOf(
            CallRef("Omar", CallKind.Missed, now.minusMinutes(40)), CallRef("Mom ❤", CallKind.Incoming, now.minusHours(3), 250), CallRef("Bank", CallKind.Missed, now.minusDays(9)),
        )
        assertEquals("You missed a call from Omar, 40 minutes ago.", said("recent_calls", "missed" to true))
        assertContains(done("recent_calls").output!!, "Mom ❤ · incoming · 3h ago · 4m 10s")
    }

    @Test fun theWeatherNeedsConsentAPlaceAndTheService() {
        assertEquals("It's 19° and sunny in Riyadh. Today: 12° to 21°.", said("weather"))
        assertEquals("Yes: on Sunday looks rainy in Cairo, 12° to 21°.", said("weather", "place" to "Cairo", "when" to "this week", "about" to "rain"))
        assertContains(assertIs<ActionResult.Failed>(run("weather", "place" to "Atlantis")).phrase!!.args["text"].toString(), "Atlantis")
        desk.online = false
        assertContains(assertIs<ActionResult.Failed>(run("weather")).output!!, "can't be reached")
        desk.online = true
        directory.weather = WeatherAccess(allowed = false)
        assertContains(assertIs<ActionResult.Failed>(run("weather")).output!!, "has not allowed")
        done("weather_setup", "consent" to true, "city" to "Cairo")
        assertContains(said("weather"), "in Cairo")
    }

    @Test fun theBriefingLeavesOutWhatItMayNotReadAndSaysSo() {
        desk.events = listOf(EventRef("Dentist", at(18, 15), at(18, 16)))
        desk.calls = listOf(CallRef("Omar", CallKind.Missed, now.minusMinutes(40)))
        directory.notifications = Lookup.Ok(listOf(NotificationRef("k", "WhatsApp", "Khaled", "Where are you?", true, now)))
        val full = said("briefing")
        for (part in listOf("Good morning!", "19°", "Dentist at 3:00 PM", "You missed 1 call from Omar", "Khaled on WhatsApp: Where are you?")) assertContains(full, part)
        allowed -= "calendar.read"
        val less = said("briefing")
        assertTrue("Dentist" !in less)
        assertContains(less, "I'm not allowed to see your calendar yet.")
        assertEquals("You missed 1 call from Omar.\nKhaled on WhatsApp: Where are you?", said("briefing", "missed" to true))
    }

    @Test fun reportsFollowTheUsersLanguage() {
        lang = Lang.Ar
        assertEquals("أنشأت قائمة التسوق وفيها: حليب وخبز.", said("add_to_list", "items" to "حليب، خبز"))
        assertContains(said("add_reminder", "text" to "أخذ الدواء", "at" to "2026-12-19 09:00:00", "repeat" to "daily"), "كل يوم")
        assertContains(said("list_events", "when" to "2026-12-18 to 2026-12-18"), "تقويمك فارغ اليوم")
    }

    // ---- What a model writes ----------------------------------------------------------------------- //

    private fun settle(tool: String, said: String, vararg a: Pair<String, Any?>) = ModelArguments.settle(AgentCall(tool, args(*a)), said, now)

    @Test fun aModelsTimesAreCheckedAgainstTheUsersWords() {
        fun reminder(said: String, vararg a: Pair<String, Any?>) = settle("add_reminder", said, *a).let { s -> assertNull(s.error, "$a"); AgentCall("add_reminder", s.args) }
        reminder("remind me tomorrow at 5 to call mum", "text" to "call mum tomorrow at 5", "at" to "2026-12-18 17:00").let {
            assertEquals("2026-12-19 17:00:00", it.str("at"), "the model lost the day")
            assertEquals("call mum", it.str("text"))
        }
        assertEquals("2026-12-18 10:50:00", reminder("remind me in 20 minutes to stretch", "text" to "stretch", "at" to "2026-12-18 11:20").str("at"))
        // Two times in one request: the model says which is which.
        assertEquals("2026-12-18 19:00:00", reminder("remind me at 5 to call mum and at 7 to water the plants", "text" to "water the plants", "at" to "2026-12-18 19:00").str("at"))
        assertEquals("2026-12-19 09:00:00", reminder("call the bank in 5 minutes and remind me tomorrow at 9 to pay rent", "text" to "pay rent", "at" to "2026-12-19 09:00").str("at"))
        // The appointment's own time stays in the text.
        assertEquals("dentist at 5pm", reminder("remind me an hour before the dentist at 5pm", "text" to "dentist at 5pm", "at" to "2026-12-18 16:00").str("text"))
        assertEquals("2026-12-19 08:00:00", reminder("vitamins every day at 8", "text" to "vitamins", "at" to "2026-12-18 08:00", "repeat" to "daily").str("at"))
        // Mondays and Wednesdays: the coming one, whatever day the model put.
        assertEquals("2026-12-21 18:00:00", reminder("gym on mondays and wednesdays at 6pm", "text" to "gym", "at" to "2026-12-19 18:00", "repeat" to "mon,wed").str("at"))
        assertContains(settle("add_reminder", "", "text" to "x", "at" to "soonish").error!!, "at must be")
        // Counted from something else than now: when that is has to be looked up first.
        for (at in listOf("1 hour before", "one hour before the dentist", "30 minutes prior", "قبل الموعد بساعة", "قبل ساعة من الموعد", "قبل الاجتماع بنص ساعة")) {
            assertContains(settle("add_reminder", "remind me one hour before my dentist appointment", "text" to "dentist", "at" to at).error ?: "taken as a time: $at", "list_events")
        }
        // A time given without having looked is a guess.
        val guess = AgentCall("add_reminder", args("text" to "dentist", "at" to "2026-12-18 16:00"))
        for (said in listOf("remind me one hour before my dentist appointment", "ذكرني قبل موعد الاسنان بساعة", "remind me to pack the day before my flight")) {
            assertContains(ModelArguments.settle(guess, said, now, lookedUp = false).error ?: "taken: $said", "list_events")
            assertNull(ModelArguments.settle(guess, said, now, lookedUp = true).error)
        }
        for (said in listOf("remind me an hour before the dentist at 5pm", "remind me at 4 to call the dentist", "ذكرني الساعة 4 اكلم الدكتور")) {
            assertNull(ModelArguments.settle(guess, said, now, lookedUp = false).error, said)
        }
        assertNull(settle("add_reminder", "", "text" to "x", "at" to "الساعة 5").error)
        assertContains(settle("add_reminder", "", "text" to "x", "at" to "2026-12-17 09:00").error!!, "has passed")
        assertContains(settle("add_reminder", "", "text" to "x", "at" to "2026-12-19 09:00", "repeat" to "sometimes").error!!, "repeat must be")
    }

    @Test fun aModelsEventsAndDaysAreWrittenOut() {
        val s = settle("add_event", "lunch with Sara tomorrow from 1 to 2:30", "title" to "Lunch with Sara", "start" to "2026-12-19 13:00", "end" to "14:30", "repeat" to "none")
        assertEquals("2026-12-19 13:00:00", AgentCall("", s.args).str("start"))
        assertEquals("2026-12-19 14:30:00", AgentCall("", s.args).str("end"))
        assertNull(s.args["repeat"])
        assertEquals("2026-12-24", AgentCall("", settle("add_event", "", "title" to "Trip", "start" to "2026-12-24", "all_day" to true).args).str("start"))
        assertEquals("2026-12-19 to 2026-12-19", AgentCall("", settle("list_events", "", "when" to "tomorrow").args).str("when"))
        assertNull(settle("weather", "", "when" to "now").args["when"])
        assertContains(settle("list_events", "", "when" to "blue").error!!, "'when' names days")
        assertContains(settle("set_volume", "", "stream" to "media").error!!, "percent or change")
    }
}
