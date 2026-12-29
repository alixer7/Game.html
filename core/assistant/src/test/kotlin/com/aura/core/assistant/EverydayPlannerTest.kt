package com.aura.core.assistant

import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.WeatherAccess
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.PlanResult
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.plan.PlannerSettings
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.SpeakingStyle
import java.time.DayOfWeek
import java.time.ZonedDateTime
import kotlin.test.BeforeTest
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertTrue

/** What everyday requests lead to: the tool calls, questions and answers. It is Friday 18 December 2026, 10:30. */
class EverydayPlannerTest {
    private val clock = MutableClock()
    private val dir = FakeDirectory()
    private val parser = IntentParser()
    private var settings = PlannerSettings()
    private val planner = Planner(dir, clock) { settings }

    private fun at(s: String): ZonedDateTime = ZonedDateTime.parse("${s}Z")

    @BeforeTest
    fun fill() {
        dir.reminders = listOf(ReminderRef(1, "take the medicine", at("2026-12-18T17:00:00")), ReminderRef(2, "call the dentist", at("2026-12-19T09:00:00")))
        dir.notes = listOf(NoteRef(1, "The door code is 4471", at("2026-12-10T08:00:00")), NoteRef(2, "Wifi password: sunflower", at("2026-12-12T08:00:00")))
        dir.notifications = Lookup.Ok(
            listOf(
                NotificationRef("k1", "WhatsApp", "Sara Ahmed", "where are you?", canReply = true, at = at("2026-12-18T10:26:00")),
                NotificationRef("k2", "Telegram", "خالد", "وينك", canReply = true, at = at("2026-12-18T10:10:00")),
                NotificationRef("k3", "Gmail", "Invoice", "Your invoice", canReply = false, at = at("2026-12-18T10:29:00")),
            ),
        )
        dir.events = Lookup.Ok(listOf(EventRef("Dentist", at("2026-12-21T15:00:00"), at("2026-12-21T16:00:00")), EventRef("Team meeting", at("2026-12-18T14:00:00"), at("2026-12-18T15:00:00"))))
    }

    private fun plan(text: String): PlanResult {
        val u = parser.parse(text)
        return planner.plan(planner.combine(u.intents).single(), u.lang)
    }

    /** A plan on one line: `tool{args}`, "says …" or "asks key"; "?" marks a step that waits for a yes. */
    private fun line(r: PlanResult?, lang: Lang): String = when (r) {
        null -> "(no answer to the question)"
        is PlanResult.Steps -> r.steps.joinToString(" + ") { s ->
            val a = s.action
            (if (a is Action.Agent) a.tool + a.args else a.toString()) + if (s.risk == Risk.Sensitive) " ?" else ""
        }
        is PlanResult.Answer -> "says " + Phrases.render(r.phrase, lang, SpeakingStyle.Calm)
        is PlanResult.Clarify -> "asks ${r.question.key}" + if (r.options.isEmpty()) "" else r.options.joinToString(" | ", " [", "]")
    }

    /** Each request with the plan it should lead to; every mismatch is reported at once. */
    private fun check(vararg cases: Pair<String, String>) = report(cases.map { (said, want) -> Triple(said, want, line(plan(said), Lang.detect(said))) })

    /** A request, the answer given to the question it leads to, and the plan after that. */
    private fun answers(vararg cases: Triple<String, String, String>) = report(
        cases.map { (said, answer, want) ->
            val q = plan(said)
            val lang = Lang.detect(said)
            Triple("$said … $answer", want, if (q is PlanResult.Clarify) line(planner.resume(q.pending, answer, lang), lang) else "no question: ${line(q, lang)}")
        },
    )

    private fun report(all: List<Triple<String, String, String>>) {
        val wrong = all.filter { it.second != it.third }
        assertTrue(wrong.isEmpty(), wrong.joinToString("\n", prefix = "\n") { "\"${it.first}\"\n    wanted ${it.second}\n    got    ${it.third}" })
    }

    @Test
    fun remindersCarryTheirTimeAndWords() = check(
        "remind me to call mom tomorrow at 5" to """add_reminder{"text":"call mom","at":"2026-12-19 17:00:00"}""",
        "remind me in 20 minutes to check the oven" to """add_reminder{"text":"check the oven","at":"2026-12-18 10:50:00"}""",
        "ذكرني أتصل بأمي بكرة الساعة ٥" to """add_reminder{"text":"أتصل بأمي","at":"2026-12-19 17:00:00"}""",
        "ذكريني بعد نص ساعة أطفي الفرن" to """add_reminder{"text":"أطفي الفرن","at":"2026-12-18 11:00:00"}""",
        "remind me every day at 8 to take my medicine" to """add_reminder{"text":"take my medicine","at":"2026-12-19 08:00:00","repeat":"daily"}""",
        "remind me every sunday to thursday at 5 to water the plants" to """add_reminder{"text":"water the plants","at":"2026-12-20 17:00:00","repeat":"mon,tue,wed,thu,sun"}""",
        "remind me every 2 hours to drink water" to """add_reminder{"text":"drink water","at":"2026-12-18 12:30:00","repeat":"every 2 hours"}""",
        "ذكرني كل خميس الساعة 6 بالتمرين" to """add_reminder{"text":"التمرين","at":"2026-12-24 18:00:00","repeat":"thu"}""",
        "remind me on the 1st of every month to pay the rent" to """add_reminder{"text":"pay the rent","at":"2027-01-01 09:00:00","repeat":"monthly"}""",
        // From the calendar.
        "remind me an hour before my dentist appointment" to """add_reminder{"text":"Dentist at 3:00 PM","at":"2026-12-21 14:00:00"}""",
        "remind me" to "asks remind_what",
        "remind me to buy milk" to "asks remind_when",
        "remind me that the meeting moved from sunday to tuesday" to "asks remind_when",
        "remind me at 9 am today to stretch" to "asks time_passed",
    )

    @Test
    fun remindersAskForWhatIsMissing() = answers(
        Triple("remind me to buy milk", "at 6", """add_reminder{"text":"buy milk","at":"2026-12-18 18:00:00"}"""),
        Triple("remind me to buy milk", "5", """add_reminder{"text":"buy milk","at":"2026-12-18 17:00:00"}"""),
        Triple("remind me to buy milk", "in 20 minutes", """add_reminder{"text":"buy milk","at":"2026-12-18 10:50:00"}"""),
        Triple("remind me to buy milk", "every friday at 4", """add_reminder{"text":"buy milk","at":"2026-12-18 16:00:00","repeat":"fri"}"""),
        Triple("remind me to buy milk", "the blue one", "(no answer to the question)"),
        Triple("remind me tomorrow at 8", "water the plants", """add_reminder{"text":"water the plants","at":"2026-12-19 08:00:00"}"""),
        Triple("ذكرني أشتري حليب", "بكرة الصبح", """add_reminder{"text":"أشتري حليب","at":"2026-12-19 09:00:00"}"""),
    )

    @Test
    fun remindersAreCancelledByWordsOrTime() {
        check(
            "cancel my reminder about the dentist" to """cancel_reminder{"id":2}""",
            "cancel my 5pm reminder" to """cancel_reminder{"id":1}""",
            "الغي التذكير عن الدواء" to "says لم أجد تذكيرًا عن \"الدواء\".",
            "cancel my reminder about the car" to "says I couldn't find a reminder about \"the car\".",
            // Several at once is not something to get wrong.
            "delete all my reminders" to """cancel_reminder{"id":"all"} ?""",
        )
        val q = plan("cancel my reminder")
        assertIs<PlanResult.Clarify>(q)
        assertEquals(2, q.options.size)
        assertEquals("""cancel_reminder{"id":2}""", line(planner.choose(q.pending, 1, Lang.En), Lang.En))
        dir.reminders = dir.reminders.take(1)
        check("delete all my reminders" to """cancel_reminder{"id":"all"}""")
        dir.reminders = emptyList()
        check("cancel my reminder" to "says You have no reminders.")
    }

    @Test
    fun notesAndLists() {
        check(
            "note that the door code is 4471" to """add_note{"text":"the door code is 4471"}""",
            "show my notes about wifi" to """find_notes{"query":"wifi"}""",
            "delete the note about the door" to """delete_note{"id":1}""",
            "delete my last note" to """delete_note{"id":2}""",
            "add milk, eggs and bread to my shopping list" to """add_to_list{"items":"milk, eggs, bread","list":"shopping"}""",
            "ضيف حليب وبيض لقائمة التسوق" to """add_to_list{"items":"حليب، بيض","list":"التسوق"}""",
            "add mac and cheese to the list" to """add_to_list{"items":"mac, cheese"}""",
            "remove milk from my shopping list" to """remove_from_list{"item":"milk","list":"shopping"}""",
            "clear my shopping list" to """remove_from_list{"item":"all","list":"shopping"}""",
            "what's on my shopping list" to """show_list{"list":"shopping"}""",
        )
        answers(
            Triple("take a note", "buy a birthday card", """add_note{"text":"buy a birthday card"}"""),
            Triple("add to my shopping list", "rice and salt", """add_to_list{"items":"rice, salt","list":"shopping"}"""),
        )
    }

    @Test
    fun theCalendar() = check(
        "what's on my calendar tomorrow" to """list_events{"when":"2026-12-19 to 2026-12-19"}""",
        "am i free on friday" to """list_events{"when":"2026-12-25 to 2026-12-25"}""",
        "when's my next meeting" to """list_events{"next":true}""",
        "when is my dentist appointment" to """list_events{"about":"dentist"}""",
        "وش عندي بكرة" to """list_events{"when":"2026-12-19 to 2026-12-19"}""",
        "schedule a meeting with Omar on monday at 3" to """add_event{"title":"Meeting with Omar","start":"2026-12-21 15:00:00"}""",
        "add gym to my calendar tomorrow from 6 to 7 pm" to """add_event{"title":"Gym","start":"2026-12-19 18:00:00","end":"2026-12-19 19:00:00"}""",
        "add gym to my calendar every monday at 6 pm" to """add_event{"title":"Gym","start":"2026-12-21 18:00:00","repeat":"mon"}""",
        "اضف اجتماع كل احد الساعة 10" to """add_event{"title":"اجتماع","start":"2026-12-20 10:00:00","repeat":"sun"}""",
        "add Mona's birthday to my calendar on 5 march" to """add_event{"title":"Mona's birthday","start":"2027-03-05","all_day":true,"repeat":"yearly"}""",
        "أضف موعد الأسنان بكرة الساعة ١٠" to """add_event{"title":"موعد الأسنان","start":"2026-12-19 10:00:00"}""",
        "add dentist to my calendar on monday" to "asks event_hour",
        "add dentist to my calendar" to "asks event_when",
    )

    @Test
    fun theCalendarAsksForWhatIsMissing() = answers(
        Triple("add dentist to my calendar on monday", "3 pm", """add_event{"title":"Dentist","start":"2026-12-21 15:00:00"}"""),
        Triple("add dentist to my calendar on monday", "all day", """add_event{"title":"Dentist","start":"2026-12-21","all_day":true}"""),
        Triple("add dentist to my calendar", "tomorrow at 11", """add_event{"title":"Dentist","start":"2026-12-19 11:00:00"}"""),
    )

    @Test
    fun alarmsRingOnTheRightDay() {
        check(
            "set an alarm for 7 am" to "SetAlarm(hour=7, minute=0, label=null, days=null)",
            "set an alarm for 7 am tomorrow" to "SetAlarm(hour=7, minute=0, label=null, days=null)",
            "wake me up on weekdays at 6" to "SetAlarm(hour=6, minute=0, label=null, days=mon,tue,wed,thu,fri)",
            "اضبط منبه الساعة 7 كل يوم" to "SetAlarm(hour=7, minute=0, label=null, days=daily)",
            "wake me up at 6:30 on monday" to "asks alarm_day [Every Monday | Remind me on Monday]",
            "wake me up in 30 minutes" to "SetTimer(seconds=1800, label=Wake up)",
            "صحيني بعد ساعتين" to "SetAlarm(hour=12, minute=30, label=null, days=null)",
        )
        answers(
            Triple("wake me up at 6:30 on monday", "every monday", "SetAlarm(hour=6, minute=30, label=null, days=mon)"),
            Triple("wake me up at 6:30 on monday", "just remind me", """add_reminder{"text":"Wake up","at":"2026-12-21 06:30:00"}"""),
        )
        // The working week is the country's own.
        settings = PlannerSettings(weekend = setOf(DayOfWeek.FRIDAY, DayOfWeek.SATURDAY))
        check("wake me up on weekdays at 6" to "SetAlarm(hour=6, minute=0, label=null, days=mon,tue,wed,thu,sun)")
    }

    @Test
    fun soundScreenAndSwitches() = check(
        "volume down" to """set_volume{"stream":"media","change":-15}""",
        "ارفع الصوت للآخر" to """set_volume{"stream":"media","percent":100}""",
        "set brightness to 50%" to """set_brightness{"percent":50}""",
        "put my phone on vibrate" to """set_ringer{"mode":"vibrate"}""",
        "keep the screen on for 5 minutes" to """set_screen_timeout{"seconds":300}""",
        "turn on wifi" to """switch_setting{"setting":"wifi","on":true}""",
        "turn on airplane mode" to """switch_setting{"setting":"airplane_mode","on":true} ?""",
        "turn off airplane mode" to """switch_setting{"setting":"airplane_mode","on":false}""",
        "is wifi on" to """check_setting{"setting":"wifi"}""",
        "restart my phone" to """power_menu{}""",
    )

    @Test
    fun musicOpensTheAppThatIsMeant() = check(
        "pause" to """media{"action":"pause"}""",
        "play Fairuz" to """play_media{"query":"Fairuz"}""",
        "play Midnight City on Spotify" to """play_media{"query":"Midnight City","app":"Spotify"}""",
        "open spotify and play Fairuz" to """play_media{"query":"Fairuz","app":"Spotify"}""",
        "play some music" to "play_media{}",
        "play some music on Spotify" to """play_media{"app":"Spotify"}""",
        "شغل اغاني فيروز" to """play_media{"query":"فيروز"}""",
        "شغل سبوتيفاي" to "OpenApp(packageName=com.spotify.music, label=Spotify, activity=null)",
    )

    @Test
    fun repliesFindWhoWrote() {
        check(
            "reply I'm on my way" to """reply_notification{"key":"k1","text":"I'm on my way"} ?""",
            "reply Sara on my way" to """reply_notification{"key":"k1","text":"on my way"} ?""",
            "reply to Khaled yes I'm coming" to """reply_notification{"key":"k2","text":"yes I'm coming"} ?""",
            "رد على خالد جاي" to """reply_notification{"key":"k2","text":"جاي"} ?""",
            "رد سارة تمام" to """reply_notification{"key":"k1","text":"تمام"} ?""",
            "reply to Khaled" to "asks reply_what",
            // No message from them: a new one.
            "reply to mom that I'm late" to "SendMessage(number=+15550001, displayName=Mom ❤, body=I'm late) ?",
        )
        answers(Triple("reply to Khaled", "five minutes", """reply_notification{"key":"k2","text":"five minutes"} ?"""))
        dir.notifications = Lookup.Ok(emptyList())
        check("reply I'm on my way" to "says I don't see a message to reply to.")
        // Without the permission the tool itself says what to allow.
        dir.notifications = Lookup.PermissionMissing("notifications.listener")
        check("reply I'm on my way" to "list_notifications{}")
    }

    @Test
    fun messagesFindWhereTheNameEnds() {
        check(
            "text mom dinner is ready" to "SendMessage(number=+15550001, displayName=Mom ❤, body=dinner is ready) ?",
            "ارسل لسارة احمد انا في الطريق" to "SendMessage(number=+15550002, displayName=Sara Ahmed, body=انا في الطريق) ?",
            "whatsapp Khaled where are you" to "SendViaApp(packageName=com.whatsapp, label=WhatsApp, recipient=خالد, number=+966500000002, body=where are you, contactId=5) ?",
            "text 0501234567 5 minutes late" to "SendMessage(number=0501234567, displayName=0501234567, body=5 minutes late) ?",
            "ارسل ل ٠٥٠١٢٣٤٥٦٧ وصلت" to "SendMessage(number=0501234567, displayName=0501234567, body=وصلت) ?",
            "text mom and khaled dinner is ready" to
                "SendMessage(number=+15550001, displayName=Mom ❤, body=dinner is ready) ? + SendMessage(number=+966500000002, displayName=خالد, body=dinner is ready) ?",
            "tell Omar the meeting moved to 4" to "asks which_number [mobile •••0004 | work •••0005]",
        )
        // A question about one of them forgets neither the other nor the words.
        answers(
            Triple(
                "text Omar and mom dinner is ready", "work",
                "SendMessage(number=+15550005, displayName=Omar, body=dinner is ready) ? + SendMessage(number=+15550001, displayName=Mom ❤, body=dinner is ready) ?",
            ),
        )
        // Someone without a number keeps nobody else from getting theirs, and is mentioned.
        val r = plan("text mom and lina dinner is ready")
        assertIs<PlanResult.Steps>(r)
        assertEquals(listOf("contact_no_number"), r.notes.map { it.key })
        assertEquals(1, r.steps.size)
    }

    @Test
    fun filesGoToTheRightAppAndPerson() = check(
        "send the last photo to Khaled" to """share{"path":"/storage/emulated/0/DCIM/Camera/IMG_20261217_120000.jpg","app":"WhatsApp","to":"خالد"}""",
        "send my latest screenshot to John" to """share{"path":"/storage/emulated/0/Pictures/Screenshots/Screenshot_20261218-090000.png","app":"WhatsApp","to":"John Smith"}""",
        "send the tax pdf to John" to """share{"path":"/storage/emulated/0/Documents/tax-2026.pdf","app":"WhatsApp","to":"John Smith"}""",
        "send the 2026 tax file to John" to """share{"path":"/storage/emulated/0/Documents/tax-2026.pdf","app":"WhatsApp","to":"John Smith"}""",
        "ارسل اخر صورة لخالد" to """share{"path":"/storage/emulated/0/DCIM/Camera/IMG_20261217_120000.jpg","app":"WhatsApp","to":"خالد"}""",
        "send the last video to John" to "says I couldn't find any videos.",
    )

    @Test
    fun weatherAsksBeforeGoingOnline() {
        check(
            "will it rain tomorrow" to """weather{"when":"2026-12-19 to 2026-12-19","about":"rain"}""",
            "what's the weather in Paris" to """weather{"place":"Paris"}""",
        )
        dir.weather = WeatherAccess(allowed = false, hasPlace = false)
        check("will it rain tomorrow" to "asks weather_consent [Allow | Not now]")
        answers(
            Triple("will it rain tomorrow", "yes", "asks weather_place"),
            Triple("will it rain tomorrow", "no", "(no answer to the question)"),
        )
        val consent = plan("will it rain tomorrow") as PlanResult.Clarify
        val place = planner.choose(consent.pending, 0, Lang.En) as PlanResult.Clarify
        assertEquals(
            """weather_setup{"consent":true,"city":"Riyadh"} + weather{"when":"2026-12-19 to 2026-12-19","about":"rain"}""",
            line(planner.resume(place.pending, "I live in Riyadh", Lang.En), Lang.En),
        )
        assertEquals("says Okay, cancelled.", line(planner.choose(consent.pending, 1, Lang.En), Lang.En))
    }

    @Test
    fun answersThatNeedNoTool() = check(
        "what's 15% of 240?" to "says That's 36.",
        "كم ١٢ ضرب ٧" to "says الناتج 84.",
        "convert 5 miles to km" to "says 5 miles = 8.05 km",
        "كم كيلو في ١٠ أميال" to "says 10 ميل = 16.09 كم",
        "what time is it in Tokyo" to "says It's 7:30 PM in Tokyo.",
        "how many days until christmas" to "says 7 days until Christmas: Friday 25 December.",
        "how many days until my dentist appointment" to "says 3 days until Dentist: Monday 21 December.",
    )

    @Test
    fun restOfTheDay() = check(
        "what's the price of the iPhone 17" to """web_search{"query":"what's the price of the iPhone 17"}""",
        "nearest pharmacy" to """find_places{"query":"pharmacy"}""",
        "email Omar about the invoice" to """compose_email{"to":"Omar","subject":"The invoice"}""",
        "did I miss any calls" to """recent_calls{"missed":true}""",
        "take a selfie" to """open_camera{"mode":"selfie"}""",
        "open the camera and take a photo" to """open_camera{"mode":"photo"}""",
        "cancel my 7 am alarm" to """clock{"what":"alarms","action":"cancel"}""",
        "brief me" to "briefing{}",
        "take me home" to "Directions(place=home, walking=false, packageName=null)",
        "خذني للبيت" to "Directions(place=home, walking=false, packageName=null)",
        "take me to the airport" to "Directions(place=the airport, walking=false, packageName=null)",
        "open maps and take me to the airport" to "Directions(place=the airport, walking=false, packageName=com.google.android.apps.maps)",
        "call mom on speaker" to "PlaceCall(number=+15550001, displayName=Mom ❤, speaker=true) ?",
    )
}
