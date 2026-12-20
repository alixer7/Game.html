package com.aura.feature.studio

import androidx.activity.ComponentActivity
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.assertIsSelected
import androidx.compose.ui.test.junit4.AndroidComposeTestRule
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.unit.LayoutDirection
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.RenderWork
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.widgets.AuraEditorSceneContent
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

private typealias StudioRule = AndroidComposeTestRule<*, ComponentActivity>

/** The Studio over in-memory storage, live widgets with fake data and a fake Android host. */
private class StudioHarness(private val compose: StudioRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    val host = FakeStudioHost(AuraEditorSceneContent(null))
    lateinit var store: ConfigStore
    lateinit var library: ThemeLibrary
    lateinit var controller: StudioController
    var backs = 0

    fun start(themeId: String, argument: String? = null, rtl: Boolean = false): StudioController {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        store = ConfigStore(tmp.newFolder(), scope, defaults = { AuraConfig(theme = theme) })
        library = ThemeLibrary(tmp.newFolder())
        controller = StudioController(store, library, StudioStorage(tmp.newFolder()), host, scope)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(
                    LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr,
                    LocalWidgetEnvironment provides FakeWidgetEnvironment(),
                ) {
                    StudioScreen(controller, Modifier.fillMaxSize(), argument = argument, onBack = { backs++ })
                }
            }
        }
        settleIo()
        return controller
    }

    fun settle(ms: Long = 400) = repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }

    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); settle(200) }

    /** Waits until no off-thread painting (theme artwork) is running. */
    fun drain(maxRounds: Int = 400) {
        var quiet = 0
        repeat(maxRounds) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(30)
            quiet = if (RenderWork.pending == 0) quiet + 1 else 0
            if (quiet >= 10) return
        }
    }

    fun back() {
        compose.runOnUiThread { compose.activity.onBackPressedDispatcher.onBackPressed() }
        settleIo(2)
    }

    companion object {
        /** "layer:<page>:<layer>" for the first widget on the theme's home page, as Home sends it. */
        fun firstWidget(theme: ThemeSpec): String {
            val page = theme.scene.pages[theme.scene.homePage]
            return "layer:${page.id}:${page.layers.first { it.kind == LayerKind.Widget }.id}"
        }
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class StudioScreenTest {
    @get:Rule val compose = createAndroidComposeRule<ComponentActivity>()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: StudioHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    private fun harness() = StudioHarness(compose, tmp, scope).also { harness = it }

    @Test fun opensOnTheRequestedModuleAndSwitchesModulesFromTheTabs() {
        val h = harness()
        h.start(BuiltInThemes.OBSIDIAN, argument = "lighting")
        compose.onNodeWithText("Design Studio").assertExists()
        compose.onNodeWithText("Lighting").assertIsSelected()
        compose.onNodeWithText("Material").performClick()
        h.settleIo(2)
        assertEquals(StudioModule.Material, h.controller.module.value)
        // Opening a module from elsewhere brings its tab, here the last one, into view.
        compose.runOnUiThread { h.controller.showModule(StudioModule.Themes) }
        h.settleIo(4)
        compose.onNode(hasText("Themes") and SemanticsMatcher.expectValue(SemanticsProperties.Role, Role.Tab)).assertIsSelected()
        compose.onNodeWithText("Templates").assertExists()
    }

    @Test fun undoAndRedoFollowTheEditHistory() {
        val h = harness()
        val c = h.start(BuiltInThemes.AURORA)
        val glow = c.draft.value.lighting.glow
        compose.onNodeWithContentDescription("Undo").assertIsNotEnabled()
        compose.runOnUiThread { c.editTheme("Glow", "lighting.glow") { it.copy(lighting = it.lighting.copy(glow = 0.12f)) } }
        h.settleIo(2)
        compose.onNodeWithContentDescription("Undo: Glow").assertIsEnabled().performClick()
        h.settleIo(2)
        assertEquals(glow, c.draft.value.lighting.glow)
        compose.onNodeWithContentDescription("Redo: Glow").assertIsEnabled().performClick()
        h.settleIo(2)
        assertEquals(0.12f, c.draft.value.lighting.glow)
    }

    @Test fun backClearsTheSelectionBeforeLeaving() {
        val h = harness()
        val theme = requireNotNull(BuiltInThemes.byId(BuiltInThemes.OBSIDIAN))
        val c = h.start(theme.id, argument = StudioHarness.firstWidget(theme))
        assertTrue(c.selection.value.isNotEmpty())
        assertEquals(StudioModule.Layers, c.module.value)
        h.back()
        assertTrue(c.selection.value.isEmpty())
        assertEquals(0, h.backs, "the first Back only clears the selection")
    }

    @Test fun savingFromTheLibraryConfirmsAndStoresTheDesign() {
        val h = harness()
        val c = h.start(BuiltInThemes.CRYSTAL, argument = "themes")
        compose.onAllNodesWithText("Save").onFirst().assertIsNotEnabled()
        compose.runOnUiThread { c.editTheme("Glow", "lighting.glow") { it.copy(lighting = it.lighting.copy(glow = 0.4f)) } }
        h.settleIo(3)
        compose.onAllNodesWithText("Save").onFirst().assertIsEnabled().performClick()
        h.settleIo(4)
        assertTrue(h.library.entries.value.any { !it.builtIn && it.theme.lighting.glow == 0.4f })
        assertTrue(compose.onAllNodesWithText("Saved", substring = true).fetchSemanticsNodes().isNotEmpty())
    }
}

/** Every module, across the built-in themes. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class StudioGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("layers", BuiltInThemes.OBSIDIAN),
            arrayOf("layers-selected", BuiltInThemes.PEARL),
            arrayOf("widgets", BuiltInThemes.AURORA),
            arrayOf("wallpaper", BuiltInThemes.LIVING_WORLD),
            arrayOf("color", BuiltInThemes.CRYSTAL),
            arrayOf("lighting", BuiltInThemes.OBSIDIAN),
            arrayOf("material", BuiltInThemes.PEARL),
            arrayOf("shapes", BuiltInThemes.ORGANIC),
            arrayOf("motion", BuiltInThemes.AURORA),
            arrayOf("interaction", BuiltInThemes.OBSIDIAN),
            arrayOf("themes", BuiltInThemes.CRYSTAL),
            arrayOf("recovery", BuiltInThemes.OBSIDIAN),
            arrayOf("templates", BuiltInThemes.LIVING_WORLD),
        )
    }

    @get:Rule val compose = createAndroidComposeRule<ComponentActivity>()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: StudioHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = StudioHarness(compose, tmp, scope).also { harness = it }
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        when (name) {
            "layers-selected", "interaction" -> {
                h.start(themeId, argument = StudioHarness.firstWidget(theme))
                if (name == "interaction") { compose.runOnUiThread { h.controller.showModule(StudioModule.Interaction) }; h.settleIo(2) }
            }
            "recovery", "templates" -> {
                h.start(themeId, argument = "themes")
                compose.runOnUiThread { h.controller.saveCheckpoint() }
                h.settleIo(3)
                compose.onNodeWithText(if (name == "recovery") "Recovery" else "Templates").performClick()
            }
            else -> h.start(themeId, argument = name)
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/studio-$name-${themeId.substringAfter('.')}.png")
    }
}

/** Arabic, right-to-left: the panel, tabs, sliders and layer rows mirror. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class StudioArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("layers"), arrayOf("color"), arrayOf("interaction"), arrayOf("themes"))
    }

    @get:Rule val compose = createAndroidComposeRule<ComponentActivity>()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: StudioHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = StudioHarness(compose, tmp, scope).also { harness = it }
        when (name) {
            "layers" -> h.start(BuiltInThemes.AURORA, argument = "layers", rtl = true)
            "color" -> h.start(BuiltInThemes.PEARL, argument = "color", rtl = true)
            "interaction" -> {
                val theme = requireNotNull(BuiltInThemes.byId(BuiltInThemes.OBSIDIAN))
                h.start(theme.id, argument = StudioHarness.firstWidget(theme), rtl = true)
                compose.runOnUiThread { h.controller.showModule(StudioModule.Interaction) }
            }
            "themes" -> h.start(BuiltInThemes.CRYSTAL, argument = "themes", rtl = true)
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/studio-ar-$name.png")
    }
}
