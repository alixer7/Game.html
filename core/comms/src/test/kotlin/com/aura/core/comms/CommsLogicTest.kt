package com.aura.core.comms

import java.time.LocalDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class CommsLogicTest {
    private val zone: ZoneId = ZoneOffset.UTC

    private fun at(day: Int, hour: Int) = LocalDateTime.of(2026, 12, day, hour, 0).toInstant(ZoneOffset.UTC).toEpochMilli()

    private fun call(id: Long, number: String, day: Int, hour: Int, dir: CallDirection = CallDirection.Incoming, new: Boolean = false) =
        CallRecord(id, number, direction = dir, timestamp = at(day, hour), isNew = new)

    @Test
    fun groupsConsecutiveSameNumberSameDay() {
        val records = listOf(
            call(1, "+971501234567", 19, 18),
            call(2, "0501234567", 19, 17, CallDirection.Outgoing),
            call(3, "0501234567", 19, 9, CallDirection.Missed, new = true),
            call(4, "0501234567", 19, 8, CallDirection.Missed),
            call(5, "+15550100", 19, 7),
            call(6, "0501234567", 18, 23),
            call(7, "", 18, 22),
            call(8, "", 18, 21),
        )
        val groups = CallGrouping.group(records, zone)
        assertEquals(listOf(2, 2, 1, 1, 1, 1), groups.map { it.count })
        assertEquals(1, groups[1].unseen)
        assertTrue(groups[1].missed)
    }

    @Test
    fun sections() {
        val now = at(19, 12)
        assertEquals(DaySection.Today, CallGrouping.section(at(19, 1), now, zone))
        assertEquals(DaySection.Yesterday, CallGrouping.section(at(18, 23), now, zone))
        assertEquals(DaySection.ThisWeek, CallGrouping.section(at(14, 9), now, zone))
        assertEquals(DaySection.Older, CallGrouping.section(at(1, 9), now, zone))
    }

    private val contacts = listOf(
        Contact(1, "a", "Helen Park", phones = listOf(ContactPhone("+1 555 0100", PhoneKind.Mobile))),
        Contact(2, "b", "Ahmed Saeed", starred = true, phones = listOf(ContactPhone("+971 50 123 4567"), ContactPhone("04 555 1234", PhoneKind.Work))),
        Contact(3, "c", "سارة أحمد", phones = listOf(ContactPhone("+971 55 999 0000"))),
        Contact(4, "d", "José Núñez", emails = listOf(ContactEmail("jose@example.com"))),
    )

    @Test
    fun dialSearchMatchesNamesAndNumbers() {
        val byName = DialSearch.search("4353", contacts, emptyList())
        assertEquals("Helen Park", byName.first().name)
        assertTrue(byName.first().byName)

        val byNumber = DialSearch.search("0501234", contacts, emptyList())
        assertEquals("Ahmed Saeed", byNumber.first().name)

        // Arabic name on the keypad: سارة = 4 3 5 2
        assertEquals("سارة أحمد", DialSearch.search("4352", contacts, emptyList()).first().name)

        val recent = listOf(CallRecord(9, "+44 20 7946 0000", direction = CallDirection.Incoming, timestamp = 0))
        val unknown = DialSearch.search("7946", contacts, recent)
        assertEquals("+44 20 7946 0000", unknown.single().number)
        assertEquals(null, unknown.single().name)
    }

    @Test
    fun contactSearchFoldsAccentsAndArabicLetterForms() {
        assertEquals("José Núñez", ContactSearch.filter(contacts, "jose nu").firstOrNull()?.name ?: ContactSearch.filter(contacts, "nunez").first().name)
        assertEquals("José Núñez", ContactSearch.filter(contacts, "nunez").first().name)
        assertEquals("سارة أحمد", ContactSearch.filter(contacts, "احمد").first().name)
        assertEquals("Ahmed Saeed", ContactSearch.filter(contacts, "1234567").first().name)
        assertEquals(4, ContactSearch.filter(contacts, "").size)
        assertEquals("José Núñez", ContactSearch.filter(contacts, "example").single().name)
    }

    @Test
    fun draftValidation() {
        assertTrue(!ContactDraft().isValid)
        assertTrue(ContactDraft(phones = listOf(ContactPhone("+1 555"))).isValid)
        val draft = ContactDraft.from(contacts[1])
        assertEquals(2, draft.cleanPhones.size)
        assertEquals("A", contacts[1].indexLetter)
        assertEquals("س", contacts[2].indexLetter)
    }
}

class SmsCounterAndIndexTest {
    @Test
    fun countsGsmAndUnicodeSegments() {
        assertEquals(SmsCounter.Count(1, 155, false), SmsCounter.count("Hello"))
        assertEquals(SmsCounter.Count(1, 0, false), SmsCounter.count("a".repeat(160)))
        assertEquals(SmsCounter.Count(2, 145, false), SmsCounter.count("a".repeat(161)))
        // Extension characters take two septets.
        assertEquals(SmsCounter.Count(1, 156, false), SmsCounter.count("€{"))
        assertEquals(SmsCounter.Count(1, 65, true), SmsCounter.count("مرحبا"))
        assertEquals(SmsCounter.Count(2, 63, true), SmsCounter.count("م".repeat(71)))
        assertEquals(true, SmsCounter.count("Hi 😀").unicode)
    }

    @Test
    fun indexResolvesNumbersAcrossFormatsAndEmails() {
        val contacts = listOf(
            Contact(1, "a", "Ahmed", phones = listOf(ContactPhone("+971 50 123 4567")), emails = listOf(ContactEmail("Ahmed@Example.com"))),
            Contact(2, "b", "Lina", phones = listOf(ContactPhone("050 765 4321"))),
        )
        val index = NameIndex(contacts)
        assertEquals("Ahmed", index.name("0501234567"))
        assertEquals("Lina", index.name("+971507654321"))
        assertEquals("Ahmed", index.name("ahmed@example.com"))
        assertEquals(null, index.name("+971500000000"))
    }
}
