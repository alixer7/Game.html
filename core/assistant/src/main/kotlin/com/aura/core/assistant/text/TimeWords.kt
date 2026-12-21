package com.aura.core.assistant.text

/** Durations and times of day as people say them, in English and Arabic (after [TextNormalizer]). */
object TimeWords {
    /** Seconds in "20 minutes", "an hour and a half", "نص ساعة"… (normalised text), or null. */
    fun duration(s: String): Int? {
        val toks = s.split(' ')
        var total = 0.0
        var found = false
        var lastUnit = 0.0
        var i = 0
        while (i < toks.size) {
            val t = toks[i]
            when {
                t == "half" && toks.getOrNull(i + 1) in setOf("an", "a") && toks.getOrNull(i + 2)?.startsWith("hour") == true -> { total += 1800; found = true; i += 3; continue }
                t == "quarter" && toks.getOrNull(i + 2)?.startsWith("hour") == true -> { total += 900; found = true; i += 3; continue }
                t == "ربع" && toks.getOrNull(i + 1) == "ساعه" -> { total += 900; found = true; i += 2; continue }
                (t == "نص" || t == "نصف") && toks.getOrNull(i + 1) == "ساعه" -> { total += 1800; found = true; i += 2; continue }
                t == "دقيقتين" -> { total += 120; found = true; i++; continue }
                t == "ساعتين" -> { total += 7200; found = true; i++; continue }
                t == "and" && toks.getOrNull(i + 1) == "a" && toks.getOrNull(i + 2) == "half" -> { total += lastUnit / 2; i += 3; continue }
                (t == "ونص" || t == "ونصف") && found -> { total += lastUnit / 2; i++; continue }
            }
            val unitOnly = unit(t)
            if (unitOnly != null && (t == "دقيقه" || t == "ساعه" || t == "ثانيه") && (i == 0 || Numbers.token(toks[i - 1]) == null)) {
                total += unitOnly; lastUnit = unitOnly; found = true; i++; continue
            }
            val n = Numbers.parse(toks, i)
            if (n != null) {
                val (value, used) = n
                // Allow "5min" style tokens and units after the number.
                val u = unit(toks.getOrNull(i + used) ?: "")
                if (u != null) {
                    total += value * u
                    lastUnit = u
                    found = true
                    i += used + 1
                    continue
                }
            }
            Regex("^(\\d+(?:\\.\\d+)?)(s|sec|secs|m|min|mins|h|hr|hrs)$").find(t)?.let { r ->
                total += r.groupValues[1].toDouble() * (unit(r.groupValues[2]) ?: 1.0)
                found = true
            }
            i++
        }
        return if (found && total > 0) total.toInt() else null
    }

    private fun unit(t: String): Double? = when (t) {
        "s", "sec", "secs", "second", "seconds", "ثانيه", "ثواني", "ثانيتين" -> 1.0
        "m", "min", "mins", "minute", "minutes", "دقيقه", "دقايق" -> 60.0
        "h", "hr", "hrs", "hour", "hours", "ساعه", "ساعات" -> 3600.0
        else -> null
    }

    private val arHours = mapOf(
        "الواحده" to 1, "الثانيه" to 2, "الثالثه" to 3, "الرابعه" to 4, "الخامسه" to 5, "السادسه" to 6,
        "السابعه" to 7, "الثامنه" to 8, "التاسعه" to 9, "العاشره" to 10, "الحاديه عشر" to 11, "الثانيه عشر" to 12,
    )

    /** The time of day in normalised text ("at 7:30 pm", "الساعه السابعه مساء"): hour 0..23 and minute. */
    fun timeOfDay(raw: String): Pair<Int, Int>? {
        val s = " $raw "
        var hour: Int? = null
        var minute = 0
        Regex("(\\d{1,2})[:.](\\d{2})").find(s)?.let { hour = it.groupValues[1].toInt(); minute = it.groupValues[2].toInt() }
        if (hour == null) Regex("\\b(\\d{1,2})\\s*(am|pm|a\\.m|p\\.m)\\b").find(s)?.let { hour = it.groupValues[1].toInt() }
        if (hour == null) Regex("\\b(\\d{1,2})\\s+(\\d{2})\\b").find(s)?.let { hour = it.groupValues[1].toInt(); minute = it.groupValues[2].toInt() }
        if (hour == null) Regex("(?:at|الساعه|ساعه)\\s+(\\d{1,2})\\b").find(s)?.let { hour = it.groupValues[1].toInt() }
        if (hour == null) for ((k, v) in arHours.entries.sortedByDescending { it.key.length }) if (s.contains(k)) { hour = v; break }
        if (hour == null) {
            // Spoken English: "seven thirty", "six".
            val toks = raw.split(' ')
            for (i in toks.indices) {
                val v = Numbers.token(toks[i])?.toInt() ?: continue
                if (v in 1..12 && toks[i] !in setOf("a", "an")) {
                    hour = v
                    val next = toks.getOrNull(i + 1)?.let { Numbers.parse(toks, i + 1) }
                    if (next != null && next.first.toInt() in 0..59) minute = next.first.toInt()
                    break
                }
            }
        }
        if (Regex("\\bnoon\\b|الظهر$").containsMatchIn(raw) && hour == null) hour = 12
        if (Regex("\\bmidnight\\b|منتصف الليل").containsMatchIn(raw) && hour == null) hour = 0
        var h = hour ?: return null
        if (s.contains(" ونص") || s.contains(" والنصف") || s.contains("half past")) minute = 30
        if (s.contains(" وربع") || s.contains("quarter past")) minute = 15
        if (s.contains(" الا ربع") || s.contains("quarter to")) { minute = 45; h = (h + 11) % 12 }
        val pm = Regex("\\b(pm|p\\.m|tonight|evening|afternoon)\\b|مساء|بالليل|العصر|المغرب|الليل").containsMatchIn(raw)
        val am = Regex("\\b(am|a\\.m|morning)\\b|صباحا|الصبح|الفجر|صباح").containsMatchIn(raw)
        if (pm && h in 1..11) h += 12
        if (am && h == 12) h = 0
        if (h !in 0..23 || minute !in 0..59) return null
        return h to minute
    }
}
