package com.aura.feature.library

import android.os.Process
import com.aura.core.model.config.AppSpace
import com.aura.core.model.config.LibraryPrefs
import com.aura.core.model.config.LibrarySort
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.apps.AppUsage
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.util.Locale
import kotlin.test.assertEquals
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class LibraryModelTest {
    private val user = Process.myUserHandle()
    private fun entry(pkg: String, label: String, cat: AppCategory = AppCategory.Other, installed: Long = 0) =
        AppEntry(pkg, "$pkg.Main", label, user, 0, true, cat, installed, installed, false, false)

    private val maps = entry("com.google.maps", "Google Maps", AppCategory.Travel, 30)
    private val mail = entry("com.example.mail", "Mail", AppCategory.Communication, 20)
    private val cafe = entry("com.example.cafe", "Café Finder", AppCategory.Shopping, 10)
    private val arabic = entry("com.example.quran", "أذكار", AppCategory.Education, 40)
    private val digits = entry("com.example.two", "2048", AppCategory.Games, 5)
    private val apps = listOf(maps, mail, cafe, arabic, digits)
    private val collator = LibraryModel.collator(Locale.ENGLISH)

    private fun build(prefs: LibraryPrefs = LibraryPrefs(), usage: Map<String, AppUsage>? = null) =
        LibraryModel.build(apps, prefs, usage) { it.category }

    @Test fun normalizationIgnoresCaseAccentsAndArabicVariants() {
        assertEquals("cafe", SearchText.normalize("Café"))
        assertEquals("احمد", SearchText.normalize("أحمد"))
        assertEquals("محمد", SearchText.normalize("مُحَمَّد"))
        assertEquals("مدرسه", SearchText.normalize("مدرســة"))
        assertEquals("مستشفي", SearchText.normalize("مستشفى"))
    }

    @Test fun scoresRankExactThenPrefixThenWordsThenInitialsThenSubstring() {
        val exact = SearchText.score("mail", "Mail")
        val prefix = SearchText.score("goo", "Google Maps")
        val word = SearchText.score("maps", "Google Maps")
        val initials = SearchText.score("gm", "Google Maps")
        val contains = SearchText.score("ogle", "Google Maps")
        val pkg = SearchText.score("cafe", "Finder", "com.example.cafe")
        assertTrue(exact > prefix && prefix > word && word > initials && initials > contains && contains > pkg && pkg > 0)
        assertEquals(0, SearchText.score("xyz", "Google Maps", "com.google.maps"))
        assertTrue(SearchText.score("اذكار", "أذكار") == 100, "Arabic hamza variants match exactly")
    }

    @Test fun searchReturnsBestMatchesFirst() {
        val result = LibraryModel.search(build(), "ma")
        assertEquals(listOf("Mail", "Google Maps"), result.map { it.label })
        assertEquals(apps.size, LibraryModel.search(build(), "  ").size, "a blank query keeps every app")
    }

    @Test fun userLabelsCategoriesFavouritesAndHiddenAreApplied() {
        val prefs = LibraryPrefs(
            labels = mapOf(mail.key to "Inbox", cafe.packageName to "Coffee"),
            categoryOverrides = mapOf(maps.key to "Productivity"),
            favorites = listOf(mail.packageName),
            hidden = setOf(digits.key),
        )
        val built = build(prefs).associateBy { it.entry.packageName }
        assertEquals("Inbox", built.getValue(mail.packageName).label)
        assertEquals("Coffee", built.getValue(cafe.packageName).label, "a label may name only the package")
        assertEquals(AppCategory.Productivity, built.getValue(maps.packageName).category)
        assertTrue(built.getValue(mail.packageName).favorite)
        assertTrue(built.getValue(digits.packageName).hidden)
        assertEquals("Google Maps", build(LibraryPrefs(labels = mapOf(maps.key to "  "))).first().label, "a blank label is ignored")
    }

    @Test fun sortsByNameUsageRecencyAndInstallTime() {
        val usage = mapOf(
            mail.packageName to AppUsage(mail.packageName, 50_000, 900, 4),
            cafe.packageName to AppUsage(cafe.packageName, 90_000, 100, 2),
        )
        val built = build(usage = usage)
        assertEquals(listOf("2048", "Café Finder", "Google Maps", "Mail", "أذكار"), LibraryModel.sort(built, LibrarySort.Name, collator).map { it.label })
        assertEquals(listOf("Café Finder", "Mail"), LibraryModel.sort(built, LibrarySort.MostUsed, collator).take(2).map { it.label })
        assertEquals(listOf("Mail", "Café Finder"), LibraryModel.sort(built, LibrarySort.RecentlyUsed, collator).take(2).map { it.label })
        assertEquals("2048", LibraryModel.sort(built, LibrarySort.MostUsed, collator)[2].label, "apps without usage follow, by name")
        assertEquals(listOf("أذكار", "Google Maps", "Mail"), LibraryModel.sort(built, LibrarySort.RecentlyInstalled, collator).take(3).map { it.label })
    }

    @Test fun alphabetSectionsPutSymbolsLast() {
        val sections = LibraryModel.alphabetSections(LibraryModel.sort(build(), LibrarySort.Name, collator))
        assertEquals(listOf("C", "G", "M", "ا", "#"), sections.map { it.first })
        assertEquals("C", LibraryModel.sectionKey("café"))
        assertEquals("#", LibraryModel.sectionKey(" "))
    }

    @Test fun categoriesFollowTheCategoryOrder() {
        val groups = LibraryModel.byCategory(build())
        assertEquals(listOf(AppCategory.Communication, AppCategory.Games, AppCategory.Travel, AppCategory.Shopping, AppCategory.Education), groups.map { it.first })
    }

    @Test fun spacesKeepTheirOrderAndTheRestComeLast() {
        val spaces = listOf(
            AppSpace("w", "Work", apps = listOf(mail.packageName, maps.key, "com.missing")),
            AppSpace("p", "Play", apps = listOf(digits.packageName, mail.key)),
        )
        val grouped = LibraryModel.bySpace(build(), spaces)
        assertEquals(listOf("Mail", "Google Maps"), grouped[0].second.map { it.label })
        assertEquals(listOf("2048", "Mail"), grouped[1].second.map { it.label }, "an app may be in more than one space")
        assertEquals(null, grouped.last().first)
        assertEquals(setOf("Café Finder", "أذكار"), grouped.last().second.map { it.label }.toSet())
    }

    @Test fun favouritesFollowTheSavedOrder() {
        val favs = LibraryModel.favorites(build(), listOf(cafe.key, "com.gone", mail.packageName, cafe.packageName))
        assertEquals(listOf("Café Finder", "Mail"), favs.map { it.label })
    }
}
