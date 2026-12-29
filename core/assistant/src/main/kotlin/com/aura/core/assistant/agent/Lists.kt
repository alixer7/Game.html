package com.aura.core.assistant.agent

import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer

/**
 * Shopping lists, packing lists and the like. A list is one of Luma's notes: its first line is the
 * list's name, each line below it one entry. So lists show up among the notes and can be read,
 * shared or deleted like any other.
 */
object Lists {
    private const val BULLET = "• "

    /** Words people use for the same list, in both languages; the first of each language is its title. */
    private val known = listOf(
        listOf("shopping", "grocery", "groceries", "buy", "supermarket", "store") to listOf("التسوق", "تسوق", "المشتريات", "مشتريات", "المقاضي", "مقاضي", "الاغراض", "اغراض", "البقاله", "بقاله", "السوبرماركت", "الشراء"),
        listOf("to-do", "todo", "to do", "task", "tasks", "do") to listOf("المهام", "مهام", "مهامي", "الاعمال"),
    )

    private val generic = Regex("(?:^|\\s)(?:my|the|a|list|lists|قايمه|القايمه|قايمتي|لسته|اللسته|ليسته|لستتي)(?=\\s|$)")

    /** What a list is called, without "my … list": "shopping". */
    private fun core(name: String): String = TextNormalizer.normalize(name).replace(generic, " ").replace(Regex("\\s+"), " ").trim()

    private fun group(core: String): Int = known.indexOfFirst { core in it.first || core in it.second }

    private fun same(a: String, b: String): Boolean {
        val (x, y) = core(a) to core(b)
        return x == y || (group(x) >= 0 && group(x) == group(y))
    }

    fun title(name: String?, lang: Lang): String {
        val core = core(name.orEmpty())
        val g = if (core.isEmpty()) 0 else group(core)
        return if (lang == Lang.Ar) "قائمة " + (if (g == 0) "التسوق" else if (g == 1) "المهام" else name!!.trim())
        else (if (g == 0) "Shopping" else if (g == 1) "To-do" else core.replaceFirstChar { it.uppercase() }) + " list"
    }

    /** [title] inside a sentence: "your shopping list". Names with capitals of their own keep them. */
    fun inline(title: String): String = if (title.drop(1).any { it.isUpperCase() }) title else title.replaceFirstChar { it.lowercase() }

    private val bareTitle = Regex("(?i).{1,60} list|قائمة .{1,60}")

    /** True when [n] is a list: a title and entries under it, or the title alone once all is ticked off. */
    fun isList(n: NoteRef): Boolean = n.text.lines().let { l -> l.drop(1).any { it.startsWith(BULLET) } || (l.size == 1 && bareTitle.matches(l[0].trim())) }

    /** The list called [name], or the shopping list when none is named and there is one. */
    fun find(name: String?, notes: List<NoteRef>): NoteRef? {
        val lists = notes.filter(::isList).sortedByDescending { it.created }
        return lists.firstOrNull { same(it.text.lineSequence().first(), name ?: "shopping") } ?: if (name == null) lists.singleOrNull() else null
    }

    fun entries(text: String): List<String> = text.lines().drop(1).map { it.removePrefix(BULLET).trim() }.filter { it.isNotEmpty() }

    private fun compose(title: String, entries: List<String>) = title + entries.joinToString("") { "\n$BULLET$it" }

    /** [text] is the list so far, null to begin one called [title]. Entries already on it are not repeated. */
    fun add(text: String?, title: String, items: List<String>): String {
        val old = text?.let(::entries).orEmpty()
        val new = items.filter { i -> old.none { TextNormalizer.normalize(it) == TextNormalizer.normalize(i) } }
        return compose(text?.lineSequence()?.first() ?: title, old + new)
    }

    /** The list without the entries that match [item], and those entries. */
    fun remove(text: String, item: String): Pair<String, List<String>> {
        val all = entries(text)
        val wanted = items(item).map(TextNormalizer::normalize)
        val gone = all.filter { e -> val n = TextNormalizer.normalize(e); wanted.any { w -> n == w || n.split(' ').containsAll(w.split(' ')) } }
        return compose(text.lineSequence().first(), all - gone.toSet()) to gone
    }

    /** The "و" that means "and", not the first letter of "ورق" or "ورد". */
    private const val AND_AR = "و\\s*(?=\\p{IsArabic}{2,})(?!(?:رق|رد|جبه|جبات|جبة|سادة|سائد|لاعة|قود|صلة)(?:\\s|$))"

    /** "milk, eggs and bread", "حليب وبيض وخبز" as entries. */
    fun items(said: String): List<String> = said
        .split(Regex("\\s*[,،;\\n]\\s*(?:and\\s+|$AND_AR)?|\\s+and\\s+|\\s+&\\s+|\\s+$AND_AR"))
        .map { it.trim().trim('.', '-', '•').trim() }.filter { it.isNotEmpty() }
}
