package com.aura.core.comms

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class PhoneNumbersTest {
    @Test
    fun normalizeKeepsDigitsPlusAndServiceCodes() {
        assertEquals("+971501234567", PhoneNumbers.normalize("+971 (50) 123-4567"))
        assertEquals("0501234567", PhoneNumbers.normalize("٠٥٠١٢٣٤٥٦٧"))
        assertEquals("0501234567", PhoneNumbers.normalize("۰۵۰۱۲۳۴۵۶۷"))
        assertEquals("*100#", PhoneNumbers.normalize("*100#"))
        assertEquals("123", PhoneNumbers.normalize("1+2+3"))
    }

    @Test
    fun sameMatchesNationalAndInternationalForms() {
        assertTrue(PhoneNumbers.same("+971 50 123 4567", "050-123-4567"))
        assertTrue(PhoneNumbers.same("+1 (555) 010-0199", "5550100199"))
        assertFalse(PhoneNumbers.same("+971501234567", "+971501234568"))
        assertTrue(PhoneNumbers.same("911", "911"))
        assertFalse(PhoneNumbers.same("911", "1911"))
        assertFalse(PhoneNumbers.same("", ""))
        assertEquals(PhoneNumbers.key("+971501234567"), PhoneNumbers.key("0501234567"))
    }

    @Test
    fun dialable() {
        assertTrue(PhoneNumbers.isDialable("+1 555 0100"))
        assertTrue(PhoneNumbers.isDialable("*#06#"))
        assertFalse(PhoneNumbers.isDialable("call mom"))
        assertFalse(PhoneNumbers.isDialable(""))
    }

    @Test
    fun t9EncodesLatinAndArabic() {
        assertEquals("43556", T9.encode("hello"))
        assertEquals("56 533", T9.encode("Jo Lee"))
        // أحمد: alef(3) hah(6) meem(8) dal(5)
        assertEquals("3685", T9.encode("أحمد"))
    }

    @Test
    fun t9RanksWholeNameThenWordThenInitials() {
        assertEquals(3, T9.match("Jo Lee", "565"))
        assertEquals(2, T9.match("Jo Lee", "533"))
        assertEquals(1, T9.match("Ann Smith Lee", "275"))
        assertEquals(0, T9.match("Jo Lee", "9"))
        assertEquals(3, T9.match("أحمد علي", "368"))
    }
}
