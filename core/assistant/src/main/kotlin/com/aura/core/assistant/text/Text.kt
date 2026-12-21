package com.aura.core.assistant.text

import kotlin.math.max
import kotlin.math.min

/** Language of an utterance or reply. */
enum class Lang(val tag: String) {
    En("en"), Ar("ar");

    companion object {
        fun detect(text: String): Lang = if (text.count { it in '\u0600'..'\u06FF' } * 3 >= text.count { it.isLetter() }.coerceAtLeast(1)) Ar else En
        fun of(tag: String?): Lang = if (tag?.startsWith("ar") == true) Ar else En
    }
}

/**
 * Normalisation for matching (never for display): lower-case, Arabic diacritics/tatweel removed,
 * alef/yeh/teh-marbuta variants unified, Arabic-Indic digits → ASCII, punctuation → spaces.
 */
object TextNormalizer {
    fun normalize(input: String): String = normalizeMapped(input).text

    /** Normalised text plus, for every normalised character, its index in the original input. */
    class Mapped(val text: String, private val origin: IntArray) {
        /** Original index range covered by normalised characters [start, end). */
        fun originalRange(start: Int, end: Int): IntRange = origin[start]..origin[end - 1]
    }

    fun normalizeMapped(input: String): Mapped {
        val sb = StringBuilder(input.length)
        val map = ArrayList<Int>(input.length)
        for ((i, raw) in input.withIndex()) {
            val ch = raw.lowercaseChar()
            val c = when (ch) {
                in '\u064B'..'\u065F', '\u0670', '\u0640' -> continue // tashkeel, superscript alef, tatweel
                'أ', 'إ', 'آ', 'ٱ' -> 'ا'
                'ى' -> 'ي'
                'ة' -> 'ه'
                'ؤ' -> 'و'
                'ئ' -> 'ي'
                in '٠'..'٩' -> '0' + (ch - '٠')
                in '۰'..'۹' -> '0' + (ch - '۰')
                '٪' -> '%'
                '’', '‘', 'ʼ', '`' -> '\''
                '،', '؛', '؟', '!', '?', ',', ';', '"', '“', '”', '«', '»', '(', ')', '[', ']' -> ' '
                else -> ch
            }
            sb.append(c)
            map.add(i)
        }
        // Sentence periods (not decimals or times like 7.30) become spaces.
        for (m in Regex("(?<![0-9])\\.(?=\\s|$)|\\.(?=\\s*$)").findAll(sb)) sb.setCharAt(m.range.first, ' ')
        // Collapse whitespace and trim, keeping the index map aligned.
        val out = StringBuilder(sb.length)
        val outMap = ArrayList<Int>(sb.length)
        var pendingSpace = -1
        for (k in sb.indices) {
            val c = sb[k]
            if (c.isWhitespace()) {
                if (out.isNotEmpty() && pendingSpace < 0) pendingSpace = map[k]
            } else {
                if (pendingSpace >= 0) {
                    out.append(' ')
                    outMap.add(pendingSpace)
                    pendingSpace = -1
                }
                out.append(c)
                outMap.add(map[k])
            }
        }
        return Mapped(out.toString(), outMap.toIntArray())
    }

    /**
     * Finds [fragment] (normalised text taken from a parse) in [original] and returns the original
     * spelling, casing and closing punctuation — used so message bodies are sent exactly as said.
     */
    fun recoverOriginal(fragment: String, original: String): String {
        if (fragment.isEmpty()) return fragment
        val n = normalizeMapped(original)
        val idx = n.text.lastIndexOf(fragment)
        if (idx < 0) return fragment
        val range = n.originalRange(idx, idx + fragment.length)
        var end = range.last + 1
        while (end < original.length && (original[end] in ".!?؟…" || original[end].isWhitespace())) end++
        return original.substring(range.first, end).trim()
    }

    /** Words, after normalisation. */
    fun tokens(input: String): List<String> = normalize(input).split(' ').filter { it.isNotBlank() }

    /** Removes the Arabic definite article and attached prepositions for loose matching. */
    fun stemAr(word: String): String {
        var w = word
        for (p in listOf("وال", "بال", "لل", "فال", "كال", "ال")) if (w.startsWith(p) && w.length > p.length + 1) { w = w.removePrefix(p); break }
        return w
    }
}

/** Parses spoken/written numbers in English and Arabic ("twenty five", "خمسة وعشرين", "١٥"). */
object Numbers {
    private val en = mapOf(
        "zero" to 0, "one" to 1, "a" to 1, "an" to 1, "two" to 2, "three" to 3, "four" to 4, "five" to 5, "six" to 6,
        "seven" to 7, "eight" to 8, "nine" to 9, "ten" to 10, "eleven" to 11, "twelve" to 12, "thirteen" to 13,
        "fourteen" to 14, "fifteen" to 15, "sixteen" to 16, "seventeen" to 17, "eighteen" to 18, "nineteen" to 19,
        "twenty" to 20, "thirty" to 30, "forty" to 40, "fifty" to 50, "sixty" to 60, "seventy" to 70, "eighty" to 80,
        "ninety" to 90, "hundred" to 100, "couple" to 2, "few" to 3,
    )

    // Normalised forms (ة → ه, أ → ا).
    private val ar = mapOf(
        "صفر" to 0, "واحد" to 1, "واحده" to 1, "اثنين" to 2, "اثنان" to 2, "اتنين" to 2, "ثلاث" to 3, "ثلاثه" to 3, "تلات" to 3,
        "اربع" to 4, "اربعه" to 4, "خمس" to 5, "خمسه" to 5, "ست" to 6, "سته" to 6, "سبع" to 7, "سبعه" to 7,
        "ثمان" to 8, "ثماني" to 8, "ثمانيه" to 8, "تمن" to 8, "تسع" to 9, "تسعه" to 9, "عشر" to 10, "عشره" to 10,
        "احدعشر" to 11, "اثناعشر" to 12, "عشرين" to 20, "عشرون" to 20, "ثلاثين" to 30, "ثلاثون" to 30, "اربعين" to 40,
        "اربعون" to 40, "خمسين" to 50, "خمسون" to 50, "ستين" to 60, "ستون" to 60, "سبعين" to 70, "ثمانين" to 80,
        "تسعين" to 90, "مئه" to 100, "ميه" to 100, "مائه" to 100,
    )

    /** Value of a single token, or null. Handles digits ("15", "7.5"). */
    fun token(t: String): Double? {
        t.toDoubleOrNull()?.let { return it }
        en[t]?.let { return it.toDouble() }
        ar[t]?.let { return it.toDouble() }
        if (t.startsWith("و") && t.length > 2) ar[t.substring(1)]?.let { return it.toDouble() }
        return null
    }

    /**
     * Parses a run of number words starting at [start]; returns value and tokens consumed.
     * "twenty five" → 25, "خمسه وعشرين" → 25, "15" → 15.
     */
    fun parse(tokens: List<String>, start: Int): Pair<Double, Int>? {
        var i = start
        var total = 0.0
        var any = false
        while (i < tokens.size) {
            val t = tokens[i]
            if (any && (t == "and" || t == "و")) { i++; continue }
            val v = token(t) ?: break
            if (v == 100.0 && any) total *= 100 else total += v
            any = true
            i++
            if (t.toDoubleOrNull() != null) break
        }
        return if (any) total to (i - start) else null
    }
}

/** Fuzzy name matching used to resolve apps, contacts, themes and files. */
object Fuzzy {
    fun levenshtein(a: String, b: String): Int {
        if (a == b) return 0
        if (a.isEmpty()) return b.length
        if (b.isEmpty()) return a.length
        var prev = IntArray(b.length + 1) { it }
        var cur = IntArray(b.length + 1)
        for (i in 1..a.length) {
            cur[0] = i
            for (j in 1..b.length) {
                val cost = if (a[i - 1] == b[j - 1]) 0 else 1
                cur[j] = min(min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost)
            }
            val t = prev; prev = cur; cur = t
        }
        return prev[b.length]
    }

    /**
     * Similarity 0..1 between a query and a candidate name. Exact, prefix, word-prefix and acronym
     * matches score high; otherwise typo tolerance via edit distance.
     */
    fun score(query: String, candidate: String): Float {
        fun stemWords(t: String) = t.split(' ').joinToString(" ") { TextNormalizer.stemAr(it) }
        val q = stemWords(TextNormalizer.normalize(query))
        val raw = TextNormalizer.normalize(candidate)
        val c = stemWords(raw)
        if (q.isEmpty() || c.isEmpty()) return 0f
        if (q == c || q == raw) return 1f
        val cNoSpace = c.replace(" ", "")
        if (q.replace(" ", "") == cNoSpace) return 0.97f
        if (c.startsWith(q)) return 0.9f + 0.05f * q.length / c.length
        val words = c.split(' ')
        if (words.any { it.startsWith(q) }) return 0.86f
        if (q.length >= 3 && c.contains(q)) return 0.8f
        val acronym = words.mapNotNull { it.firstOrNull() }.joinToString("")
        if (q.length >= 2 && acronym == q) return 0.82f
        // Typo tolerance against the whole name and against each word.
        val whole = 1f - levenshtein(q, c).toFloat() / max(q.length, c.length)
        val best = words.maxOf { w -> 1f - levenshtein(q, w).toFloat() / max(q.length, w.length) }
        return max(whole, best * 0.92f).coerceIn(0f, 0.78f)
    }

    data class Match<T>(val item: T, val score: Float)

    fun <T> rank(query: String, items: Iterable<T>, minScore: Float = 0.6f, names: (T) -> List<String>): List<Match<T>> =
        items.mapNotNull { item ->
            val s = names(item).maxOfOrNull { score(query, it) } ?: 0f
            if (s >= minScore) Match(item, s) else null
        }.sortedByDescending { it.score }
}
