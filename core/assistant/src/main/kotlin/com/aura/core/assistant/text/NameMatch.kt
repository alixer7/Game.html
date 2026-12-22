package com.aura.core.assistant.text

/**
 * Compares a person's name in Arabic letters with one in Latin letters, sound by sound: "سارة" is
 * Sara or Sarah, "خالد" Khaled or Khalid, "عبد الرحمن" Abdulrahman. [Phonetic]'s skeletons drop all
 * vowels, which is too coarse for short names; here the long vowels, which both scripts write, have
 * to agree, and only the short ones Arabic leaves out may come and go.
 */
object NameMatch {
    private const val EXACT = 0.92f
    private const val STEP = 0.05f
    /** Off when the name has more words than were said: "سارة" for "Sara Ahmed". */
    private const val PARTIAL = 0.05f

    /** 0..1; always 0 for two names in the same script, which spelling compares better. */
    fun score(query: String, candidate: String): Float {
        val said = words(query)
        val saved = words(candidate)
        val q = said.map(::bare)
        val c = saved.map(::bare)
        if (q.isEmpty() || c.isEmpty() || q.any(::arabic) == c.any(::arabic)) return 0f
        val free = c.toMutableList()
        var sum = 0f
        for (w in q) {
            val best = free.map { it to word(w, it) }.maxByOrNull { it.second }?.takeIf { it.second > 0f }
                // "عبد الرحمن" is one word in Latin letters, article and all.
                ?: return word(said.joinToString(""), saved.joinToString(""))
            free -= best.first
            sum += best.second
        }
        return sum / q.size - if (free.isEmpty()) 0f else PARTIAL
    }

    private fun arabic(w: String) = w.any { it in '\u0600'..'\u06FF' }

    private fun words(s: String) = TextNormalizer.normalize(s).split(Regex("[^\\p{L}\\p{N}'-]+")).map { it.trim('-', '\'') }.filter { it.isNotEmpty() }

    /** [w] without its article: "الرحمن", "al-Rahman". */
    private fun bare(w: String) = (if (arabic(w)) w.removePrefix("ال") else w.replace(Regex("^(?:al|el)-"), "")).ifEmpty { w }

    private fun word(a: String, b: String): Float {
        val (ar, la) = if (arabic(a)) a to b else b to a
        if (!arabic(ar) || arabic(la)) return if (a == b) EXACT else 0f
        val cost = Alignment(ar, la.replace("'", "")).cost(0, 0)
        return if (cost > (if (ar.length >= 4) 2 else if (ar.length == 3) 1 else 0)) 0f else EXACT - STEP * cost
    }

    /** How each Arabic letter is written in Latin ones; those after "|" are unusual and cost a point. */
    private val sounds: Map<Char, Pair<List<String>, List<String>>> = buildMap {
        fun l(c: Char, spec: String) { val (usual, rare) = (spec + "|").split('|').let { it[0] to it[1] }; put(c, usual.split(' ') to rare.split(' ').filter { it.isNotEmpty() }) }
        l('ا', "a aa|e i o u"); l('ب', "b bb p"); l('پ', "p b"); l('ت', "t tt|th"); l('ث', "th t|s"); l('ج', "j jj g dj|gh"); l('ح', "h hh 7"); l('خ', "kh 5|k h x")
        l('د', "d dd"); l('ذ', "th dh z|d"); l('ر', "r rr"); l('ز', "z zz|s"); l('س', "s ss c"); l('ش', "sh ch sch|s"); l('ص', "s ss"); l('ض', "d dh dd|z"); l('ط', "t tt")
        l('ظ', "z dh|th"); l('ع', "a aa e i o u 3"); l('غ', "gh g|q"); l('ف', "f ff ph v"); l('ڤ', "v"); l('ق', "q k g|gh c"); l('ك', "k c ck kk|g ch"); l('ل', "l ll")
        l('م', "m mm"); l('ن', "n nn"); l('ه', "h"); l('و', "w o u ou oo au aw ow uw|v"); l('ي', "y i ee ie ei ey ay ai iy ea e yy|a")
    }

    private class Alignment(private val ar: String, private val la: String) {
        private val memo = HashMap<Int, Int>()

        /** The fewest unusual spellings that turn [ar] from [i] on into [la] from [j] on. */
        fun cost(i: Int, j: Int, skipped: Int = 0): Int {
            if (i == ar.length && j == la.length) return 0
            val key = (i shl 12) or (j shl 4) or skipped
            memo[key]?.let { return it }
            memo[key] = NO
            var best = NO
            fun consider(c: Int) { if (c < best) best = c }
            if (i < ar.length) {
                val c = ar[i]
                val last = i == ar.length - 1
                val (usual, rare) = sounds[c] ?: (listOf(c.toString()) to emptyList())
                for (s in usual) if (la.startsWith(s, j)) consider(cost(i + 1, j + s.length))
                for (s in rare) if (la.startsWith(s, j)) consider((if (i == 0 && c == 'ا') 0 else 1) + cost(i + 1, j + s.length))
                when {
                    // The ending of "سارة", "نورا" or "منى": -a, -ah, -eh.
                    last && c in "هاي" -> for (s in listOf("a", "ah", "eh", "e", "")) if (la.length - j == s.length && la.startsWith(s, j)) consider(if (s.isEmpty() && c != 'ه') 1 else 0)
                    // Not said by itself: the glottal ع next to a vowel, the ا of "مايك", the و of "عمرو".
                    c == 'ع' -> consider(cost(i + 1, j))
                    c == 'ح' || c == 'ه' || (c == 'ا' && ar.getOrNull(i + 1) in setOf('ي', 'و')) || (c == 'و' && last) -> consider(1 + cost(i + 1, j))
                }
            }
            if (j < la.length && skipped < 2) {
                val c = la[j]
                // A short vowel Arabic does not write, the h of "John", the e of "Mike".
                if (c in "aeiou") consider((if (j == la.length - 1 && c != 'e') 1 else 0) + cost(i, j + 1, skipped + 1))
                else if (c == 'h' && j > 0) consider(cost(i, j + 1, skipped + 1))
                else if (c == '-') consider(cost(i, j + 1, skipped))
            }
            memo[key] = best
            return best
        }
    }

    private const val NO = 99
}
