package com.aura.core.assistant

import com.aura.core.assistant.agent.Countdown
import com.aura.core.assistant.agent.Lists
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.agent.Units
import com.aura.core.assistant.agent.WorldTime
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.NameMatch
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.ZonedDateTime
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** Repeats, countdowns, clocks elsewhere, units, lists and names in two scripts. It is Friday 18 December 2026, 10:30. */
class EverydayHelpersTest {
    private val now = ZonedDateTime.parse("2026-12-18T10:30:00Z")

    private fun at(s: String): ZonedDateTime = ZonedDateTime.parse("${s}Z")

    private fun <T> check(vararg cases: Pair<String, T>, got: (String) -> T) {
        val wrong = cases.map { (said, want) -> Triple(said, want, got(said)) }.filter { it.second != it.third }
        assertTrue(wrong.isEmpty(), wrong.joinToString("\n", prefix = "\n") { "\"${it.first}\" wanted ${it.second}, got ${it.third}" })
    }

    @Test
    fun repeatsAreFoundInWhatPeopleSay() = check(
        "every day at 9 to drink water" to "daily | at 9 to drink water",
        "every morning to stretch" to "daily | in the morning to stretch",
        "on mondays and wednesdays gym" to "mon,wed | gym",
        "every weekday at 7" to "mon,tue,wed,thu,fri | at 7",
        "every day from sunday to thursday at 8" to "mon,tue,wed,thu,sun | at 8",
        "every 2 hours drink water" to "every 2 hours | drink water",
        "every other day water the plants" to "every 2 days | water the plants",
        "every half hour stand up" to "every 30 minutes | stand up",
        "pay the rent on the 1st of every month" to "monthly | pay the rent on the 1st",
        "weekly team meeting" to "weekly | team meeting",
        "كل يوم خميس الساعة 6" to "thu | الساعة 6",
        "كل يوم الصبح" to "daily | الصبح",
        "كل يومين اسقي الزرع" to "every 2 days | اسقي الزرع",
        "كل يوم من الأحد إلى الخميس الساعة ٨" to "mon,tue,wed,thu,sun | الساعة ٨",
        "يوميا الساعة 10" to "daily | الساعة 10",
        "call me on monday" to null,
        "everything is ready" to null,
        "the meeting moved from sunday to tuesday" to null,
        "كلمني يوم الاحد" to null,
    ) { Repeat.find(it)?.let { f -> "${f.repeat} | ${f.rest}" } }

    @Test
    fun repeatsKeepToTheirSeries() {
        // The 31st slides to a shorter month's end and comes back.
        val monthly = Repeat(Repeat.Every.Month)
        assertEquals(at("2027-02-28T09:00:00"), monthly.after(at("2026-12-31T09:00:00"), at("2027-02-01T00:00:00")))
        assertEquals(at("2027-03-31T09:00:00"), monthly.after(at("2026-12-31T09:00:00"), at("2027-02-28T09:00:00")))
        val gym = Repeat(Repeat.Every.Week, days = setOf(DayOfWeek.MONDAY, DayOfWeek.THURSDAY))
        assertEquals(at("2026-12-21T18:00:00"), gym.after(at("2026-12-18T18:00:00"), now))
        assertEquals(at("2026-12-24T18:00:00"), gym.after(at("2026-12-18T18:00:00"), at("2026-12-21T18:00:00")))
        // Missed while the phone was off: the next one, not a pile of old ones.
        assertEquals(at("2026-12-19T08:00:00"), Repeat(Repeat.Every.Day).after(at("2026-12-01T08:00:00"), now))
        // What is stored reads back as what was meant.
        for (r in listOf(monthly, gym, Repeat(Repeat.Every.Day), Repeat(Repeat.Every.Hour, 2), Repeat(Repeat.Every.Minute, 30), Repeat(Repeat.Every.Week, 2), Repeat(Repeat.Every.Year))) assertEquals(r, Repeat.parse(r.toString()), "$r")
        assertNull(Repeat.parse("never"))
        assertEquals("FREQ=WEEKLY;BYDAY=MO,TH", gym.rrule())
        assertEquals("FREQ=WEEKLY;INTERVAL=2", Repeat(Repeat.Every.Week, 2).rrule())
        assertNull(Repeat(Repeat.Every.Hour, 2).rrule())
    }

    @Test
    fun repeatsAreSaidShortly() {
        fun said(code: String, lang: Lang) = Names.repeat(assertNotNull(Repeat.parse(code)), lang)
        assertEquals("every day from Sunday to Thursday", said("sun,mon,tue,wed,thu", Lang.En))
        assertEquals("كل يوم من الأحد إلى الخميس", said("sun,mon,tue,wed,thu", Lang.Ar))
        assertEquals("every Monday and Wednesday", said("mon,wed", Lang.En))
        assertEquals("كل اثنين وأربعاء", said("mon,wed", Lang.Ar))
    }

    @Test
    fun countdownsKnowBothCalendars() {
        fun date(s: String) = LocalDate.parse(s)
        check(
            "christmas" to date("2026-12-25"),
            "new year" to date("2027-01-01"),
            "valentine's day" to date("2027-02-14"),
            "Ramadan" to date("2027-02-08"),
            "رمضان" to date("2027-02-08"),
            "عيد الفطر" to date("2027-03-09"),
            "eid al-adha" to date("2027-05-16"),
            "5 march" to date("2027-03-05"),
            "my birthday" to null,
        ) { Countdown.find(it, now)?.date }
        assertTrue(Countdown.find("ramadan", now)!!.moon)
        assertTrue(!Countdown.find("christmas", now)!!.moon)
        // The day itself still counts.
        assertEquals(date("2026-12-25"), Countdown.find("christmas", at("2026-12-25T08:00:00"))?.date)
    }

    @Test
    fun citiesAndCountriesHaveTheirTime() = check(
        "Tokyo" to "Asia/Tokyo",
        "new york" to "America/New_York",
        "لندن" to "Europe/London",
        "دبي" to "Asia/Dubai",
        "الرياض" to "Asia/Riyadh",
        "Egypt" to "Africa/Cairo",
        "Los Angeles" to "America/Los_Angeles",
        "my kitchen" to null,
    ) { WorldTime.zone(it)?.id }

    @Test
    fun unitsConvertInBothLanguages() {
        check(
            "5 miles to km" to "5 miles = 8.05 km",
            "how many grams are in a pound" to "1 lb = 453.6 g",
            "100 f to c" to "100 °F = 37.78 °C",
            "37 celsius in fahrenheit" to "37 °C = 98.6 °F",
            "half a mile to miles" to null,
            "5 miles to kg" to null,
        ) { Units.convert(it, Lang.En) }
        check(
            "كم كيلو في ١٠ أميال" to "10 ميل = 16.09 كم",
            "كم كيلو في 10 باوند" to "10 رطل = 4.54 كجم",
            "حول 100 فهرنهايت الى مئوي" to "100 °ف = 37.78 °م",
        ) { Units.convert(it, Lang.Ar) }
    }

    @Test
    fun listsAreNotesWithEntries() {
        val first = Lists.add(null, Lists.title("shopping", Lang.En), Lists.items("milk, eggs and bread"))
        assertEquals("Shopping list\n• milk\n• eggs\n• bread", first)
        // Again is not twice.
        assertEquals("Shopping list\n• milk\n• eggs\n• bread\n• rice", Lists.add(first, "ignored", Lists.items("Milk and rice")))
        assertEquals("Shopping list\n• eggs\n• bread" to listOf("milk"), Lists.remove(first, "milk"))
        assertEquals(emptyList(), Lists.remove(first, "tea").second)
        assertEquals(listOf("حليب", "بيض", "خبز"), Lists.items("حليب وبيض وخبز"))
        assertEquals(listOf("ورق عنب", "ورد"), Lists.items("ورق عنب، ورد"))

        fun note(id: Int, text: String) = NoteRef(id, text, now)
        val notes = listOf(note(1, "Call the bank"), note(2, first), note(3, "Packing list\n• socks"))
        // One list by any of its names, in either language.
        for (name in listOf("shopping", "my grocery list", "buy", "المقاضي", null)) assertEquals(2, Lists.find(name, notes)?.id, "$name")
        assertEquals(3, Lists.find("packing", notes)?.id)
        assertNull(Lists.find("to-do", notes))
        assertTrue(!Lists.isList(notes[0]))
    }

    @Test
    fun namesMatchAcrossScripts() {
        fun same(a: String, b: String) = NameMatch.score(a, b) >= 0.8f
        for ((ar, en) in listOf("سارة" to "Sara", "سارة" to "Sarah", "خالد" to "Khaled", "خالد" to "Khalid", "محمد" to "Mohammed", "عبد الرحمن" to "Abdulrahman", "نورا" to "Noura", "مايك" to "Mike", "عمر" to "Omar", "فاطمة" to "Fatima"))
            assertTrue(same(ar, en) && same(en, ar), "$ar / $en: ${NameMatch.score(ar, en)}")
        for ((ar, en) in listOf("سارة" to "Sami", "خالد" to "Hala", "محمد" to "Ahmad", "عمر" to "Emma", "نورا" to "Nadia")) assertTrue(!same(ar, en), "$ar / $en: ${NameMatch.score(ar, en)}")
        assertTrue(same("سارة", "Sara Ahmed"))
    }
}
