package com.aura.core.assistant.text

/**
 * Finds what a few spoken words refer to among texts the user wrote themselves: "the dentist one"
 * among reminders, "wifi password" among notes, "my meeting with Omar" among calendar events.
 */
object TextMatch {
    private val stop = setOf(
        "my", "the", "a", "an", "about", "to", "for", "of", "on", "at", "in", "and", "with", "that", "this", "is", "was", "one", "me", "i", "have", "has", "do", "does", "it", "what", "when", "where", "our", "says",
        "عن", "في", "علي", "من", "الي", "مع", "هذا", "هذي", "هذه", "ان", "اني", "حق", "تبع", "اللي", "هو", "هي", "الخاص", "بخصوص", "ما", "وش", "شو", "متي", "لي",
    )

    /** Words that say what kind of thing it is: they only decide when nothing else was said. */
    private val kinds = setOf("reminder", "reminders", "note", "notes", "meeting", "appointment", "event", "thing", "تذكير", "ملاحظه", "موعد", "اجتماع", "حدث", "شي")

    /** The [items] that fit [query] best, in their own order; empty when none does. */
    fun <T> find(query: String, items: List<T>, text: (T) -> String): List<T> {
        val said = words(query)
        val names = said.filter { it !in kinds }
        val wanted = names.ifEmpty { said }
        if (wanted.isEmpty()) return emptyList()
        val scored = items.map { item ->
            val own = words(text(item))
            item to wanted.count { w -> own.any { same(w, it) } }
        }
        val best = scored.maxOfOrNull { it.second } ?: 0
        // At least half of the words said have to be there, so one shared word in five is no match.
        return if (best == 0 || best * 2 < wanted.size) emptyList() else scored.filter { it.second == best }.map { it.first }
    }

    private fun words(s: String): List<String> =
        TextNormalizer.normalize(s).split(Regex("[^\\p{L}\\p{N}]+")).filter { it.isNotEmpty() && it !in stop }.map { TextNormalizer.stemAr(it) }

    private fun same(a: String, b: String): Boolean {
        if (a == b) return true
        val short = minOf(a.length, b.length)
        return (short >= 4 && (a.startsWith(b) || b.startsWith(a))) || (short >= 5 && Fuzzy.levenshtein(a, b) <= 1)
    }
}
