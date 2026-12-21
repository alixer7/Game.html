package com.aura.core.assistant

import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.Calculator
import java.time.ZoneId
import java.time.ZonedDateTime
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertNull

class AgentHelpersTest {
    @Test fun calculatorWorksSumsOutExactly() {
        assertEquals("0.3", Calculator.evaluate("0.1 + 0.2"))
        assertEquals("14", Calculator.evaluate("2 + 3 * 4"))
        assertEquals("20", Calculator.evaluate("(2 + 3) * 4"))
        assertEquals("512", Calculator.evaluate("2 ^ 3 ^ 2"))
        assertEquals("-8", Calculator.evaluate("-2^3"))
        assertEquals("37.5", Calculator.evaluate("15% * 250"))
        assertEquals("12", Calculator.evaluate("sqrt(144)"))
        assertEquals("0.3333333333333333".take(17), Calculator.evaluate("1/3").take(17))
        assertEquals("1234567", Calculator.evaluate("1,234,567"))
        assertEquals("٣".let { "3" }, Calculator.evaluate("١ + ٢"))
        assertEquals("6", Calculator.evaluate("2 × 3"))
        assertEquals("0.25", Calculator.evaluate("2^-2"))
        assertFailsWith<Calculator.Error> { Calculator.evaluate("1 / 0") }
        assertFailsWith<Calculator.Error> { Calculator.evaluate("2 +") }
        assertFailsWith<Calculator.Error> { Calculator.evaluate("(1 + 2") }
        assertFailsWith<Calculator.Error> { Calculator.evaluate("drop table") }
    }

    @Test fun timesAreReadTheWayModelsWriteThem() {
        val zone = ZoneId.of("Asia/Riyadh")
        val now = ZonedDateTime.of(2026, 12, 20, 14, 5, 0, 0, zone)
        fun at(s: String) = AgentTime.parse(s, now)?.toLocalDateTime()?.toString()
        assertEquals("2026-12-21T09:30", at("2026-12-21 09:30"))
        assertEquals("2026-12-21T09:30", at("2026-12-21T09:30"))
        assertEquals("2026-12-20T21:30", at("9:30 pm"))
        assertEquals("2026-12-21T09:00", at("09:00")) // passed today: tomorrow
        assertEquals("2026-12-20T18:00", at("18:00"))
        assertEquals("2026-12-21T08:00", at("tomorrow 8am"))
        assertEquals("2026-12-20T14:25", at("in 20 minutes"))
        assertEquals("2026-12-20T16:05", at("بعد 2 ساعة"))
        assertEquals("2026-12-21T08:00", at("غدا 8 ص"))
        assertNull(at("whenever"))
        assertNull(at("25:00"))
        assertNull(at("call mum tomorrow"), "a time and nothing else")
    }

    @Test fun timesAreReadTheWayPeopleSayThem() {
        // A Sunday, five past two in the afternoon.
        val now = ZonedDateTime.of(2026, 12, 20, 14, 5, 0, 0, ZoneId.of("Asia/Riyadh"))
        fun at(s: String) = AgentTime.parse(s, now)?.toLocalDateTime()?.toString()
        assertEquals("2026-12-20T17:00", at("at 5"))
        assertEquals("2026-12-20T22:00", at("at 10"))
        assertEquals("2026-12-21T15:00", at("tomorrow at 3"))
        assertEquals("2026-12-21T10:00", at("tomorrow 10"))
        assertEquals("2026-12-21T09:00", at("tomorrow morning"))
        assertEquals("2026-12-21T19:30", at("tomorrow evening at 7:30"))
        assertEquals("2026-12-20T20:00", at("tonight"))
        assertEquals("2026-12-20T21:00", at("tonight at 9"))
        assertEquals("2026-12-22T09:00", at("tuesday"))
        assertEquals("2026-12-22T13:00", at("on Tuesday at 1pm"))
        assertEquals("2026-12-25T13:00", at("next friday 13:00"))
        assertEquals("2026-12-20T16:00", at("sunday at 4"), "today while it is still ahead")
        assertEquals("2026-12-27T10:00", at("sunday 10:00"), "in a week once passed")
        assertEquals("2026-12-25T09:00", at("december 25"))
        assertEquals("2027-01-03T18:00", at("3rd of January at 6 pm"))
        assertEquals("2026-12-20T14:35", at("in half an hour"))
        assertEquals("2026-12-20T15:35", at("in an hour and a half"))
        assertEquals("2026-12-20T16:05", at("two hours from now"))
        assertEquals("2026-12-23T14:05", at("in 3 days"))
        assertEquals("2026-12-22T08:00", at("in 2 days at 8 am"))
        assertEquals("2026-12-21T12:00", at("tomorrow at noon"))
        // Arabic, formal and spoken.
        assertEquals("2026-12-20T14:35", at("بعد نص ساعة"))
        assertEquals("2026-12-20T14:15", at("بعد عشر دقائق"))
        assertEquals("2026-12-20T16:05", at("بعد ساعتين"))
        assertEquals("2026-12-21T08:00", at("بكرة الساعة ٨ الصبح"))
        assertEquals("2026-12-21T17:00", at("غداً الساعة الخامسة مساءً"))
        assertEquals("2026-12-20T19:30", at("الساعة ٧ ونص"))
        assertEquals("2026-12-24T16:00", at("يوم الخميس الساعة ٤ العصر"))
        assertEquals("2026-12-22T09:00", at("بعد بكرة"))
        assertEquals("2027-01-05T09:00", at("5 يناير"))
        assertEquals("2026-12-20T20:00", at("الليلة"))
    }

    @Test fun theTimeIsFoundInsideASentence() {
        fun split(s: String) = AgentTime.split(s)?.let { it.rest to it.time }
        assertEquals("call the dentist" to "tomorrow at 10", split("call the dentist tomorrow at 10"))
        assertEquals("Call Mom" to "at 5pm", split("Call Mom at 5pm"))
        assertEquals("take the bread out" to "in 20 minutes", split("in 20 minutes take the bread out"))
        assertEquals("buy 2 tickets" to "at 5pm", split("buy 2 tickets at 5pm"))
        assertEquals("call Sara and Omar" to "tomorrow morning", split("call Sara and Omar tomorrow morning"))
        assertEquals("pay the rent" to "on december 28", split("pay the rent on December 28"))
        assertEquals("to call the dentist" to "tomorrow at 10", split("tomorrow to call the dentist at 10"))
        assertEquals("شرب الماء" to "بعد نص ساعه", split("شرب الماء بعد نص ساعة"))
        assertEquals("اتصل بأمي" to "بكره الساعه 8 الصبح", split("بكرة الساعة ٨ الصبح اتصل بأمي"))
        assertEquals("اجتماع" to "يوم الخميس الساعه 4 العصر", split("اجتماع يوم الخميس الساعة ٤ العصر"))
        assertNull(split("buy milk and bread"))
        assertNull(split("I may march in the parade"))
        assertNull(split("read 3 books"))
    }
}
