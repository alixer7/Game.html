package com.aura.feature.library

import com.aura.core.model.config.AppSpace
import com.aura.core.model.config.LibraryPrefs
import com.aura.core.model.config.LibrarySort
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.apps.AppUsage
import java.text.Collator
import java.text.Normalizer
import java.util.Locale

/** One app as the library shows it: the user's label and category, its usage and its place in the user's lists. */
data class LibraryApp(
    val entry: AppEntry,
    val label: String,
    val category: AppCategory,
    val usage: AppUsage?,
    val favorite: Boolean,
    val hidden: Boolean,
) {
    val key: String get() = entry.key
}

/**
 * Text matching for search in Arabic and English: case, Latin accents, Arabic diacritics and
 * tatweel are ignored, and the alef, hamza, taa marbuta and alef maqsura variants are unified, so
 * "cafe" finds "Café" and "احمد" finds "أحمد".
 */
object SearchText {
    private val marks = Regex("[\\p{Mn}\\u0640]+")

    fun normalize(text: String): String {
        val decomposed = Normalizer.normalize(text, Normalizer.Form.NFD)
        val sb = StringBuilder(decomposed.length)
        for (ch in marks.replace(decomposed, "")) {
            sb.append(
                when (ch) {
                    'أ', 'إ', 'آ', 'ٱ' -> 'ا'
                    'ة' -> 'ه'
                    'ى' -> 'ي'
                    'ؤ' -> 'و'
                    'ئ' -> 'ي'
                    else -> ch
                },
            )
        }
        return sb.toString().lowercase(Locale.ROOT).trim()
    }

    private fun words(normalized: String) = normalized.split(' ', '-', '_', '.', '&', '+').filter { it.isNotEmpty() }

    /**
     * How well [query] matches [label] (0 = not at all): exact, prefix, word prefix, initials
     * ("gm" for "Google Maps"), substring, then a match in [extra] (the package name).
     */
    fun score(query: String, label: String, extra: String = ""): Int {
        val q = normalize(query)
        if (q.isEmpty()) return 1
        val l = normalize(label)
        val w = words(l)
        return when {
            l == q -> 100
            l.startsWith(q) -> 80
            w.any { it.startsWith(q) } -> 60
            w.size > 1 && w.joinToString("") { it.take(1) }.startsWith(q) -> 50
            l.contains(q) -> 40
            extra.isNotEmpty() && normalize(extra).contains(q) -> 20
            else -> 0
        }
    }
}

object LibraryModel {
    /** The apps with the user's labels, categories, favourites and hidden flags applied. */
    fun build(
        apps: List<AppEntry>,
        prefs: LibraryPrefs,
        usage: Map<String, AppUsage>?,
        categoryOf: (AppEntry) -> AppCategory,
    ): List<LibraryApp> = apps.map { e ->
        val override = prefs.categoryOverrides[e.key] ?: prefs.categoryOverrides[e.packageName]
        LibraryApp(
            entry = e,
            label = prefs.labels[e.key]?.takeIf { it.isNotBlank() } ?: prefs.labels[e.packageName]?.takeIf { it.isNotBlank() } ?: e.label,
            category = override?.let { o -> AppCategory.entries.firstOrNull { it.name.equals(o, true) } } ?: categoryOf(e),
            usage = usage?.get(e.packageName),
            favorite = prefs.favorites.any { e.matches(it) },
            hidden = prefs.hidden.any { e.matches(it) },
        )
    }

    fun collator(locale: Locale = Locale.getDefault()): Collator = Collator.getInstance(locale).apply { strength = Collator.PRIMARY }

    fun sort(apps: List<LibraryApp>, sort: LibrarySort, collator: Collator): List<LibraryApp> {
        val byName = Comparator<LibraryApp> { a, b -> collator.compare(a.label, b.label) }
        return when (sort) {
            LibrarySort.Name -> apps.sortedWith(byName)
            LibrarySort.MostUsed -> apps.sortedWith(compareByDescending<LibraryApp> { it.usage?.foregroundMs ?: -1L }.then(byName))
            LibrarySort.RecentlyUsed -> apps.sortedWith(compareByDescending<LibraryApp> { it.usage?.lastUsedMs ?: -1L }.then(byName))
            LibrarySort.RecentlyInstalled -> apps.sortedWith(compareByDescending<LibraryApp> { it.entry.installedMs }.then(byName))
        }
    }

    /** Apps matching [query], best first; every app when the query is blank. */
    fun search(apps: List<LibraryApp>, query: String): List<LibraryApp> {
        if (query.isBlank()) return apps
        return apps.map { it to SearchText.score(query, it.label, it.entry.packageName) }
            .filter { it.second > 0 }
            .sortedByDescending { it.second }
            .map { it.first }
    }

    /** Section key for the alphabetical list: the first letter, or "#" for digits and symbols. */
    fun sectionKey(label: String): String {
        val first = SearchText.normalize(label).firstOrNull { !it.isWhitespace() } ?: return "#"
        return if (first.isLetter()) first.uppercaseChar().toString() else "#"
    }

    fun alphabetSections(sortedByName: List<LibraryApp>): List<Pair<String, List<LibraryApp>>> {
        val groups = LinkedHashMap<String, MutableList<LibraryApp>>()
        for (a in sortedByName) groups.getOrPut(sectionKey(a.label)) { mutableListOf() } += a
        val hash = groups.remove("#")
        return groups.map { it.key to it.value.toList() } + listOfNotNull(hash?.let { "#" to it.toList() })
    }

    fun byCategory(apps: List<LibraryApp>): List<Pair<AppCategory, List<LibraryApp>>> =
        AppCategory.entries.mapNotNull { c -> apps.filter { it.category == c }.takeIf { it.isNotEmpty() }?.let { c to it } }

    /** Each space with its apps in the space's own order, then (null) the apps in no space. */
    fun bySpace(apps: List<LibraryApp>, spaces: List<AppSpace>): List<Pair<AppSpace?, List<LibraryApp>>> {
        val placed = HashSet<String>()
        val out = spaces.map { space ->
            space to space.apps.mapNotNull { k -> apps.firstOrNull { it.entry.matches(k) } }.distinctBy { it.key }.also { l -> l.forEach { placed += it.key } }
        }
        return out + (null to apps.filter { it.key !in placed })
    }

    fun favorites(apps: List<LibraryApp>, order: List<String>): List<LibraryApp> =
        order.mapNotNull { k -> apps.firstOrNull { it.entry.matches(k) } }.distinctBy { it.key }
}
