package com.aura.core.comms

/** Phone-number helpers that do not depend on Android (matching, display grouping, T9 search). */
object PhoneNumbers {
    /** Digits only, keeping one leading '+' (and '*' / '#' for service codes). */
    fun normalize(raw: String): String {
        val sb = StringBuilder(raw.length)
        for (ch in raw) {
            val d = asciiDigit(ch)
            when {
                d != null -> sb.append(d)
                ch == '+' && sb.isEmpty() -> sb.append('+')
                ch == '*' || ch == '#' -> sb.append(ch)
            }
        }
        return sb.toString()
    }

    /** Converts Arabic-Indic and Eastern Arabic-Indic digits to ASCII. */
    fun asciiDigit(ch: Char): Char? = when (ch) {
        in '0'..'9' -> ch
        in '\u0660'..'\u0669' -> '0' + (ch - '\u0660')
        in '\u06F0'..'\u06F9' -> '0' + (ch - '\u06F0')
        else -> null
    }

    /**
     * True when two numbers very likely reach the same line: equal after normalising, or equal in
     * their trailing digits when one is written in national form and the other in international
     * form ("0501234567" and "+971501234567"). Numbers shorter than [minMatch] (short codes) must
     * match exactly.
     */
    fun same(a: String, b: String, minMatch: Int = 7): Boolean {
        val x = normalize(a).trimStart('+')
        val y = normalize(b).trimStart('+')
        if (x.isEmpty() || y.isEmpty()) return false
        if (x == y) return true
        if (x.length < minMatch || y.length < minMatch) return false
        // Drop trunk / international-call prefixes ("0", "00") before comparing the tails.
        val xs = x.trimStart('0')
        val ys = y.trimStart('0')
        val n = minOf(xs.length, ys.length)
        return n >= minMatch && xs.takeLast(n) == ys.takeLast(n)
    }

    /** A stable key for grouping a number's call-log entries and conversations. */
    fun key(raw: String): String = normalize(raw).trimStart('+').takeLast(9)

    /** True for strings that look dialable (digits with optional + * # and separators). */
    fun isDialable(raw: String): Boolean {
        val n = normalize(raw)
        return n.isNotEmpty() && n.any { it.isDigit() } && raw.all { asciiDigit(it) != null || it in "+*#()-. /" || it.isWhitespace() }
    }
}

/**
 * Keypad search: names typed as keypad digits ("4357" finds "Helen"). Latin letters follow ITU
 * E.161; Arabic letters follow the common Arabic handset layout. Matching is by word start, so
 * "52" finds "Jo Lee" through "Lee" and "jl" initials through "5 5".
 */
object T9 {
    private val map: Map<Char, Char> = buildMap {
        fun put(digit: Char, letters: String) = letters.forEach { put(it, digit); put(it.uppercaseChar(), digit) }
        put('2', "abc"); put('3', "def"); put('4', "ghi"); put('5', "jkl"); put('6', "mno"); put('7', "pqrs"); put('8', "tuv"); put('9', "wxyz")
        put('2', "بتثة"); put('3', "اأإآءؤئى"); put('4', "سشصض"); put('5', "دذرز"); put('6', "جحخ"); put('7', "نهوي"); put('8', "فقكلم"); put('9', "طظعغ")
        put('2', "àáâãäåç"); put('3', "èéêë"); put('4', "ìíîï"); put('6', "ñòóôõö"); put('8', "ùúûü")
    }

    /** The keypad digits for [text]; characters without a key become word breaks. */
    fun encode(text: String): String = buildString(text.length) {
        for (ch in text) {
            val d = map[ch] ?: PhoneNumbers.asciiDigit(ch)
            append(d ?: ' ')
        }
    }

    /**
     * Match quality of [name] for typed [digits]: 3 = the name (read across word breaks) starts
     * with them, 2 = a later word starts with them, 1 = the initials do, 0 = no match.
     */
    fun match(name: String, digits: String): Int {
        val q = digits.filter { it in '0'..'9' }
        if (q.isEmpty()) return 0
        val words = encode(name).split(' ').filter { it.isNotEmpty() }
        if (words.isEmpty()) return 0
        if (words.joinToString("").startsWith(q)) return 3
        if (words.any { it.startsWith(q) }) return 2
        if (q.length > 1 && words.joinToString("") { it.take(1) }.startsWith(q)) return 1
        return 0
    }
}
