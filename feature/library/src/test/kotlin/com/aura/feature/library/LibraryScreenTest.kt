package com.aura.feature.library

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.longClick
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.nav.AuraNavigator
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.LibraryPresentation
import com.aura.core.model.config.LibraryPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import com.aura.core.widgets.FakeWidgetEnvironment
import com.aura.core.widgets.LocalWidgetEnvironment
import com.github.takahirom.roborazzi.captureRoboImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertTrue

private class RecordingNavigator : AuraNavigator {
    val actions = mutableListOf<AuraAction>()
    override fun navigate(destination: AuraDestination, argument: String?) { actions += AuraAction.Navigate(destination, argument) }
    override fun back(): Boolean = false
    override fun perform(action: AuraAction) { actions += action }
}

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** Renders the library or search screen with sample apps on a theme. */
private class LibraryHarness(
    private val compose: ComposeContentTestRule,
    private val tmp: TemporaryFolder,
    private val scope: CoroutineScope,
) {
    val env = FakeWidgetEnvironment()
    val nav = RecordingNavigator()

    fun start(themeId: String = BuiltInThemes.OBSIDIAN, prefs: (LibraryPrefs) -> LibraryPrefs = { it }, search: SearchSources? = null, searchQuery: String? = null): LibraryController {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        val store = ConfigStore(tmp.root, scope, defaults = { AuraConfig(theme = theme).let { c -> c.copy(library = prefs(c.library)) } })
        val controller = LibraryController(store)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                CompositionLocalProvider(LocalWidgetEnvironment provides env, LocalAuraNavigator provides nav, LocalSearchSources provides search) {
                    AuraBackground(Modifier.fillMaxSize()) {
                        if (searchQuery == null) LibraryScreen(controller, Modifier.fillMaxSize(), bottomInset = 80.dp)
                        else SearchScreen(controller, searchQuery, Modifier.fillMaxSize(), bottomInset = 80.dp) { }
                    }
                }
            }
        }
        compose.settle(800)
        return controller
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LibraryScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private val h by lazy { LibraryHarness(compose, tmp, scope) }

    @After fun tearDown() = scope.cancel()

    @Test fun typingFiltersAppsAndOffersUniversalSearch() {
        h.start(prefs = { it.copy(presentation = LibraryPresentation.List) })
        compose.onNode(hasSetTextAction()).performTextInput("no")
        compose.settle(600)
        compose.onNodeWithText("Notebook").assertIsDisplayed()
        assertTrue(compose.onAllNodesWithText("Ledger").fetchSemanticsNodes().isEmpty(), "apps that do not match are filtered out")
        compose.onNodeWithText("Search everywhere for “no”").performClick()
        compose.settle()
        assertEquals(AuraDestination.Search to "no", h.env.navigations.last())
    }

    @Test fun tapLaunchesAndLongPressOpensTheAppsOptions() {
        h.start(prefs = { it.copy(presentation = LibraryPresentation.List) })
        compose.onNodeWithText("Mail").performClick()
        compose.settle()
        assertEquals(listOf("com.example.mail"), h.env.launched)
        compose.onNodeWithText("Atlas").performTouchInput { longClick() }
        compose.settle()
        assertEquals(listOf("com.example.maps"), h.env.appActions)
    }

    @Test fun thePresentationMenuSwitchesTheLayout() {
        val controller = h.start()
        compose.onNodeWithContentDescription("Presentation").performClick()
        compose.settle()
        compose.onNodeWithText("Categories").performClick()
        compose.settle(800)
        assertEquals(LibraryPresentation.Categories, controller.prefs.presentation)
        compose.onNodeWithText("Communication").assertIsDisplayed()
    }

    @Test fun hiddenAppsLeaveTheLibraryAndHaveTheirOwnView() {
        h.start(prefs = { it.copy(presentation = LibraryPresentation.List, hidden = setOf("com.example.bank")) })
        assertTrue(compose.onAllNodesWithText("Ledger").fetchSemanticsNodes().isEmpty())
        compose.onNodeWithContentDescription("More options").performClick()
        compose.settle()
        compose.onNodeWithText("Hidden apps").performClick()
        compose.settle(800)
        compose.onNodeWithText("Ledger").assertIsDisplayed()
        assertTrue(compose.onAllNodesWithText("Mail").fetchSemanticsNodes().isEmpty())
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class SearchScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private val h by lazy { LibraryHarness(compose, tmp, scope) }

    @After fun tearDown() = scope.cancel()

    private val sources = object : SearchSources {
        override suspend fun contacts(query: String, limit: Int) =
            listOf(ContactCard(1, "k1", "Maya Haddad", null, true, "+1 555 0100")).filter { SearchText.score(query, it.name) > 0 }
        override suspend fun files(query: String, limit: Int): List<MediaItem>? = null
    }

    @Test fun findsAppsPeopleAndSettingsAndAsksForMissingAccess() {
        h.start(search = sources, searchQuery = "ma")
        compose.settle(800)
        compose.onNodeWithText("Maya Haddad").assertIsDisplayed()
        compose.onNodeWithText("Allow media and files to find files").assertIsDisplayed()
        compose.onAllNodesWithText("Allow")[0].performClick()
        compose.settle()
        assertEquals(listOf(Capability.Media), h.env.requested)
        compose.onNodeWithText("Ask Luma: “ma”").assertExists()
    }

    @Test fun settingsMatchByNameAndKeyword() {
        h.start(search = sources, searchQuery = "batt")
        compose.settle(800)
        compose.onNodeWithText("Battery").performClick()
        compose.settle()
        val action = h.nav.actions.last()
        assertTrue(action is AuraAction.Navigate && action.destination == AuraDestination.Settings, "opens Settings, got $action")
        compose.onNodeWithText("Allow contacts to find people").assertDoesNotExistOrFail()
    }

    private fun androidx.compose.ui.test.SemanticsNodeInteraction.assertDoesNotExistOrFail() = assertDoesNotExist()
}

/** Screenshots of every presentation on several themes, for review and the docs. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LibraryGalleryTest(private val presentation: LibraryPresentation, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf(LibraryPresentation.Cards, BuiltInThemes.OBSIDIAN),
            arrayOf(LibraryPresentation.Cards, BuiltInThemes.PEARL),
            arrayOf(LibraryPresentation.Cards, BuiltInThemes.AURORA),
            arrayOf(LibraryPresentation.Cards, BuiltInThemes.CRYSTAL),
            arrayOf(LibraryPresentation.List, BuiltInThemes.PEARL),
            arrayOf(LibraryPresentation.Categories, BuiltInThemes.ORGANIC),
            arrayOf(LibraryPresentation.Spaces, BuiltInThemes.OBSIDIAN),
            arrayOf(LibraryPresentation.Compact, BuiltInThemes.LIVING_WORLD),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun render() {
        val h = LibraryHarness(compose, tmp, scope)
        h.start(themeId, prefs = { p ->
            p.copy(
                presentation = presentation,
                favorites = listOf("com.example.chat", "com.example.music", "com.example.maps"),
                spaces = p.spaces.mapIndexed { i, s -> s.copy(apps = if (i == 0) listOf("com.example.mail", "com.example.notes", "com.example.bank") else listOf("com.example.video", "com.example.music")) },
            )
        })
        compose.settle(1200)
        val name = "library-${presentation.name.lowercase()}-${themeId.substringAfter('.')}"
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/$name.png")
    }
}
