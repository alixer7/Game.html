package com.aura.core.assistant.text

import kotlin.math.max

/**
 * A rough sound skeleton that Latin and Arabic spellings of the same name share, so a name said
 * in one script finds a name written in the other: "انستقرام" meets "Instagram", "سبوتيفاي" meets
 * "Spotify", "جون" meets "John". It also absorbs the misspellings speech recognition makes
 * ("watsapp" for "WhatsApp").
 *
 * The skeleton keeps consonants only and folds the sounds the two scripts write differently
 * into one class each: g, j, k, q and hard c with ج غ ق ك خ (Arabic writes the English g
 * several ways), s and z with س ص ز, p with b (Arabic has no p), v with f. Vowels, h, w, y and
 * their Arabic counterparts are dropped, because transliterations add or omit them freely.
 * Used for matching only, never for display.
 */
object Phonetic {

    fun key(text: String): String {
        val out = StringBuilder()
        for (word in TextNormalizer.normalize(text).split(' ')) {
            if (word.isEmpty()) continue
            val stemmed = if (word.any { it in '\u0600'..'\u06FF' }) TextNormalizer.stemAr(word) else word
            var i = 0
            while (i < stemmed.length) {
                val c = stemmed[i]
                if (c in 'a'..'z') {
                    var j = i
                    while (j < stemmed.length && stemmed[j] in 'a'..'z') j++
                    latin(stemmed.substring(i, j), out)
                    i = j
                } else {
                    arabic(c)?.let { out.append(it) }
                    if (c.isDigit()) out.append(c)
                    i++
                }
            }
        }
        // Doubled letters are one sound ("Snapp", "Messenger").
        val collapsed = StringBuilder(out.length)
        for (c in out) if (collapsed.isEmpty() || collapsed.last() != c) collapsed.append(c)
        return collapsed.toString()
    }

    /**
     * Similarity 0..1 of two names by sound. Keys must be at least two sounds long, and a two-sound
     * key ("YouTube" is "tb") only counts when it is identical; longer keys also match as a prefix
     * of the candidate ("انستا" → Instagram) or within one edit.
     */
    fun score(query: String, candidate: String): Float {
        val q = key(query)
        val c = key(candidate)
        if (q.length < 2 || c.length < 2) return 0f
        if (q == c) return if (q.length >= 3) EXACT else SHORT
        if (q.length < 3) return 0f
        if (c.startsWith(q)) return PREFIX
        if (q.length >= 5 && c.length >= 5 && Fuzzy.levenshtein(q, c) == 1) return NEAR
        // A name of several words also matches by its own words ("Samsung Notes" for "نوتس").
        val words = TextNormalizer.normalize(candidate).split(' ').filter { it.isNotEmpty() }
        if (words.size > 1) {
            val best = words.maxOf { w -> val k = key(w); if (k.length >= 3 && k == q) WORD else 0f }
            if (best > 0f) return best
        }
        return 0f
    }

    const val EXACT = 0.88f
    const val SHORT = 0.82f
    const val PREFIX = 0.8f
    const val WORD = 0.8f
    const val NEAR = 0.74f

    private fun latin(run: String, out: StringBuilder) {
        // Digraphs first; X (upper case, so never a letter of the run) stands for sh and soft ch.
        val s = run
            .replace("chr", "kr").replace("sch", "X").replace("sh", "X").replace("ch", "X")
            .replace("ph", "f").replace("th", "t").replace("ck", "k").replace("kh", "k")
            .replace("gh", "g").replace("qu", "k").replace("wh", "w")
        for ((i, c) in s.withIndex()) {
            val next = s.getOrNull(i + 1)
            when (c) {
                'c' -> out.append(if (next == 'e' || next == 'i' || next == 'y') 'S' else 'K')
                'g', 'j', 'k', 'q' -> out.append('K')
                's', 'z' -> out.append('S')
                'X' -> out.append('X')
                'x' -> out.append("KS")
                'p', 'b' -> out.append('b')
                'v', 'f' -> out.append('f')
                't' -> out.append('t')
                'd' -> out.append('d')
                'l', 'm', 'n', 'r' -> out.append(c)
                else -> Unit // a e i o u y w h
            }
        }
    }

    /** Arabic letters after [TextNormalizer] (alef, yeh and teh marbuta already unified). */
    private fun arabic(c: Char): Char? = when (c) {
        'ب', 'پ' -> 'b'
        'ت', 'ط', 'ث' -> 't'
        'ج', 'غ', 'ق', 'ك', 'خ', 'گ' -> 'K'
        'د', 'ض', 'ظ', 'ذ' -> 'd'
        'ر' -> 'r'
        'ز', 'س', 'ص' -> 'S'
        'ش' -> 'X'
        'ف', 'ڤ' -> 'f'
        'ل' -> 'l'
        'م' -> 'm'
        'ن' -> 'n'
        else -> null // ا و ي ه ح ع ء and anything else
    }

    /** Best of the spelling score and the sound score. */
    fun best(query: String, candidate: String): Float = max(Fuzzy.score(query, candidate), score(query, candidate))
}
