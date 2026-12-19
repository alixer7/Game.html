package com.aura.feature.library

import com.aura.core.data.ConfigStore
import com.aura.core.model.config.LibraryPresentation
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.system.apps.AppCategory
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class LibraryControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    private fun controller() = LibraryController(ConfigStore(tmp.root, scope))

    @Test fun presentationPreferencesAreStored() {
        val c = controller()
        c.setPresentation(LibraryPresentation.Spaces)
        c.setColumns(7)
        c.setCardArt(CardArtStyle.Poster)
        assertEquals(LibraryPresentation.Spaces, c.prefs.presentation)
        assertEquals(3, c.prefs.columns, "columns are limited to 1..3")
        assertEquals(CardArtStyle.Poster, c.prefs.cardArt)
        c.setCardArt(null)
        assertNull(c.prefs.cardArt, "null follows the theme again")
    }

    @Test fun favouritesToggleReorderAndLeaveWhenHidden() {
        val c = controller()
        c.toggleFavorite("a"); c.toggleFavorite("b"); c.toggleFavorite("c")
        c.moveFavorite("c", 0)
        assertEquals(listOf("c", "a", "b"), c.prefs.favorites)
        c.toggleFavorite("a")
        assertEquals(listOf("c", "b"), c.prefs.favorites)
        c.setHidden("b", true)
        assertTrue("b" in c.prefs.hidden)
        assertFalse("b" in c.prefs.favorites, "a hidden app is no longer a favourite")
        c.setHidden("b", false)
        assertFalse("b" in c.prefs.hidden)
    }

    @Test fun labelsAndCategoriesCanBeRestored() {
        val c = controller()
        c.rename("a", "  Work mail ")
        c.setCategory("a", AppCategory.Productivity)
        assertEquals("Work mail", c.prefs.labels["a"])
        assertEquals("Productivity", c.prefs.categoryOverrides["a"])
        c.rename("a", " ")
        c.setCategory("a", null)
        assertFalse("a" in c.prefs.labels)
        assertFalse("a" in c.prefs.categoryOverrides)
    }

    @Test fun spacesAreCreatedFilledStyledAndDeleted() {
        val c = controller()
        val before = c.prefs.spaces.size
        val id = c.createSpace("  Study ", "note", ColorRef.of(ColorRole.Emerald))
        c.addToSpace(id, "a"); c.addToSpace(id, "a"); c.addToSpace(id, "b")
        assertEquals(listOf("a", "b"), c.prefs.spaces.first { it.id == id }.apps, "an app is added once")
        c.removeFromSpace(id, "a")
        c.renameSpace(id, "Exams")
        c.renameSpace(id, "   ")
        c.setSpaceStyle(id, "book", ColorRef.of(ColorRole.Rose))
        val space = c.prefs.spaces.first { it.id == id }
        assertEquals("Exams", space.name)
        assertEquals(listOf("b"), space.apps)
        assertEquals("book", space.icon)
        assertEquals(ColorRef.of(ColorRole.Rose), space.accent)
        c.deleteSpace(id)
        assertEquals(before, c.prefs.spaces.size)
    }
}
