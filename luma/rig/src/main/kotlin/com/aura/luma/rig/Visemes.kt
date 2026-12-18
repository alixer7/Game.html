package com.aura.luma.rig

/**
 * Mouth shapes used for lip-sync. Values drive MOUTH_OPEN, MOUTH_WIDTH and MOUTH_ROUND; the mood's
 * MOUTH_CURVE is kept, so Luma can smile (or frown) while talking.
 */
enum class Viseme(val open: Float, val width: Float, val round: Float, val vowel: Boolean, val seconds: Float) {
    REST(0f, 1f, 0f, false, 0.06f),
    A(0.78f, 1.08f, 0.08f, true, 0.11f),
    E(0.46f, 1.26f, 0f, true, 0.10f),
    I(0.26f, 1.36f, 0f, true, 0.09f),
    O(0.62f, 0.86f, 0.85f, true, 0.11f),
    U(0.30f, 0.70f, 1f, true, 0.10f),
    MBP(0f, 0.92f, 0f, false, 0.08f),
    FV(0.10f, 1.06f, 0f, false, 0.07f),
    TH(0.20f, 1.04f, 0f, false, 0.07f),
    L(0.32f, 1.02f, 0.06f, false, 0.06f),
    S(0.16f, 1.16f, 0.12f, false, 0.07f),
    K(0.38f, 1.00f, 0.12f, false, 0.06f),
    R(0.26f, 0.88f, 0.45f, false, 0.06f),
}

data class MouthShape(val open: Float, val width: Float, val round: Float) {
    companion object {
        val Rest = MouthShape(0f, 1f, 0f)
        fun of(v: Viseme, weight: Float = 1f) = MouthShape(v.open * weight, 1f + (v.width - 1f) * weight, v.round * weight)
    }

    fun lerp(o: MouthShape, t: Float) = MouthShape(open + (o.open - open) * t, width + (o.width - width) * t, round + (o.round - round) * t)
}

/** A timed sequence of visemes for one utterance, with a char-index map for resynchronisation. */
class VisemeTrack internal constructor(private val segs: List<Seg>, val duration: Float) {
    internal class Seg(val viseme: Viseme, val start: Float, val end: Float, val weight: Float, val charIndex: Int)

    val size: Int get() = segs.size
    val visemes: List<Viseme> get() = segs.map { it.viseme }

    fun sample(t: Float): MouthShape {
        if (segs.isEmpty() || t < 0f || t >= duration) return MouthShape.Rest
        var lo = 0
        var hi = segs.size - 1
        while (lo < hi) {
            val mid = (lo + hi + 1) ushr 1
            if (segs[mid].start <= t) lo = mid else hi = mid - 1
        }
        val s = segs[lo]
        val cur = MouthShape.of(s.viseme, s.weight)
        val u = ((t - s.start) / (s.end - s.start).coerceAtLeast(1e-4f)).coerceIn(0f, 1f)
        // Co-articulation: start moving towards the next shape during the last third of each segment.
        if (u > 0.62f && lo + 1 < segs.size) {
            val n = segs[lo + 1]
            val k = ((u - 0.62f) / 0.38f).let { it * it * (3f - 2f * it) }
            return cur.lerp(MouthShape.of(n.viseme, n.weight), k)
        }
        return cur
    }

    /** Estimated time at which the character at [index] is spoken. */
    fun timeOfChar(index: Int): Float {
        var best = 0f
        for (s in segs) {
            if (s.charIndex > index) break
            best = s.start
        }
        return best
    }
}

/**
 * Text → viseme estimation for English and Arabic. Engines that report word ranges (Android's
 * UtteranceProgressListener.onRangeStart) resynchronise the clock through [VisemeTrack.timeOfChar];
 * otherwise the estimate runs on its own, scaled by the speech rate.
 */
object LipSync {

    fun isArabic(text: String): Boolean = text.any { isArabicChar(it) }

    private fun isArabicChar(c: Char) = c in '\u0600'..'\u06FF' || c in '\u0750'..'\u077F' || c in '\uFB50'..'\uFDFF' || c in '\uFE70'..'\uFEFF'

    private fun isWordChar(c: Char) = c.isLetter() || isArabicChar(c) || c == '\''

    fun build(text: String, rate: Float = 1f): VisemeTrack {
        val r = rate.coerceIn(0.3f, 3f)
        val segs = ArrayList<VisemeTrack.Seg>()
        var t = 0f
        fun add(v: Viseme, weight: Float, charIndex: Int, seconds: Float = v.seconds) {
            val d = seconds / r
            val last = segs.lastOrNull()
            if (last != null && last.viseme == v && v != Viseme.REST && v != Viseme.MBP) {
                // Merge repeats into one longer shape.
                segs[segs.size - 1] = VisemeTrack.Seg(v, last.start, t + d, maxOf(last.weight, weight), last.charIndex)
            } else {
                segs += VisemeTrack.Seg(v, t, t + d, weight, charIndex)
            }
            t += d
        }
        var i = 0
        while (i < text.length) {
            val c = text[i]
            when {
                isWordChar(c) -> {
                    val start = i
                    while (i < text.length && (isWordChar(text[i]) || text[i] in '\u064B'..'\u0652')) i++
                    val word = text.substring(start, i)
                    val visemes = if (isArabic(word)) arabicWord(word) else englishWord(word)
                    visemes.forEach { (v, w) -> add(v, w, start) }
                    continue
                }
                c.isDigit() -> { add(Viseme.E, 0.7f, i); add(Viseme.L, 0.6f, i) }
                c == ',' || c == '،' || c == ';' || c == ':' -> add(Viseme.REST, 1f, i, 0.2f)
                c == '.' || c == '!' || c == '?' || c == '؟' || c == '…' || c == '\n' -> add(Viseme.REST, 1f, i, 0.34f)
                c.isWhitespace() -> add(Viseme.REST, 1f, i, 0.035f)
            }
            i++
        }
        return VisemeTrack(segs, t)
    }

    // ---------------------------------------------------------------------------------------- //

    internal fun englishWord(raw: String): List<Pair<Viseme, Float>> {
        val w = raw.lowercase().filter { it.isLetter() }
        val out = ArrayList<Pair<Viseme, Float>>()
        var i = 0
        fun at(k: Int) = w.getOrNull(k)
        while (i < w.length) {
            val c = w[i]
            val next = at(i + 1)
            val pair = if (next != null) "$c$next" else ""
            // Silent final 'e' (make, time) — but keep it in short words (be, he, the).
            if (c == 'e' && i == w.length - 1 && w.length > 3 && w[i - 1] !in "aeiou") { i++; continue }
            val v: Viseme? = when (pair) {
                "th" -> Viseme.TH
                "sh", "ch" -> Viseme.S
                "ph" -> Viseme.FV
                "wh" -> Viseme.U
                "ng", "ck" -> Viseme.K
                "oo", "ew" -> Viseme.U
                "ee", "ea", "ie" -> Viseme.I
                "ou", "ow", "oa" -> Viseme.O
                "ai", "ay", "ei" -> Viseme.E
                "au", "aw" -> Viseme.O
                else -> null
            }
            if (v != null) { out += v to 1f; i += 2; continue }
            out += when (c) {
                'a' -> Viseme.A to 1f
                'e' -> Viseme.E to 1f
                'i' -> Viseme.I to 1f
                'o' -> Viseme.O to 1f
                'u' -> Viseme.U to 0.9f
                'y' -> (if (i == 0) Viseme.I to 0.6f else Viseme.I to 1f)
                'b', 'm', 'p' -> Viseme.MBP to 1f
                'f', 'v' -> Viseme.FV to 1f
                'l', 'n', 't', 'd' -> Viseme.L to 1f
                's', 'z', 'x', 'j' -> Viseme.S to 1f
                'c' -> (if (next == 'e' || next == 'i' || next == 'y') Viseme.S else Viseme.K) to 1f
                'k', 'g', 'q', 'h' -> Viseme.K to 0.8f
                'r' -> Viseme.R to 1f
                'w' -> Viseme.U to 1f
                else -> Viseme.K to 0.5f
            }
            i++
        }
        return out
    }

    internal fun arabicWord(word: String): List<Pair<Viseme, Float>> {
        val out = ArrayList<Pair<Viseme, Float>>()
        var lastWasConsonant = false
        for ((idx, c) in word.withIndex()) {
            val next = word.getOrNull(idx + 1)
            when (c) {
                '\u064E' -> { out += Viseme.A to 0.9f; lastWasConsonant = false; continue } // fatha
                '\u064F' -> { out += Viseme.U to 0.9f; lastWasConsonant = false; continue } // damma
                '\u0650' -> { out += Viseme.I to 0.9f; lastWasConsonant = false; continue } // kasra
                '\u064B' -> { out += Viseme.A to 0.9f; out += Viseme.L to 0.8f; continue } // tanween fath
                '\u064C' -> { out += Viseme.U to 0.9f; out += Viseme.L to 0.8f; continue }
                '\u064D' -> { out += Viseme.I to 0.9f; out += Viseme.L to 0.8f; continue }
                '\u0651' -> { out.lastOrNull()?.let { out += it }; continue } // shadda: hold the consonant
                '\u0652' -> { lastWasConsonant = false; continue } // sukun
            }
            val v: Viseme? = when (c) {
                'ا', 'أ', 'إ', 'آ', 'ى', 'ة', 'ع' -> Viseme.A
                'و', 'ؤ' -> Viseme.U
                'ي', 'ئ' -> Viseme.I
                'ب', 'م' -> Viseme.MBP
                'ف' -> Viseme.FV
                'ث', 'ذ', 'ظ' -> Viseme.TH
                'ت', 'د', 'ط', 'ض', 'ل', 'ن' -> Viseme.L
                'ر' -> Viseme.R
                'س', 'ص', 'ز', 'ش', 'ج' -> Viseme.S
                'ك', 'ق', 'غ', 'خ', 'ح', 'ه', 'ء' -> Viseme.K
                else -> null
            }
            v ?: continue
            if (!v.vowel && lastWasConsonant) {
                // Unvocalised text: insert a light implied short vowel between consonants.
                out += Viseme.A to 0.55f
            }
            out += v to 1f
            lastWasConsonant = !v.vowel
            if (!v.vowel && next == null) lastWasConsonant = false
        }
        return out
    }
}
