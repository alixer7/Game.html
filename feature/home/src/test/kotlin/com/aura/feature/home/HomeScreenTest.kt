package com.aura.feature.home

import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.longClick
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.swipe
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.nav.AuraNavigator
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ContextMenuPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.widgets.AuraSceneContent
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
import kotlin.test.assertNotNull
import kotlin.test.assertTrue

private class RecordingNavigator : AuraNavigator {
    val actions = mutableListOf<AuraAction>()
    override fun navigate(destination: AuraDestination, argument: String?) { actions += AuraAction.Navigate(destination, argument) }
    override fun back(): Boolean = false
    override fun perform(action: AuraAction) { actions += action }
}

/** The home screen on a small known page: long press, the menu, arrange mode, expansion, the widget sheet. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class HomeScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private val nav = RecordingNavigator()

    @After fun tearDown() = scope.cancel()

    private val page = PageSpec(
        id = "p", name = "p",
        layers = listOf(
            LayerSpec(id = "bg", name = "bg", kind = LayerKind.Background, frame = Frame.FullPage, depth = 0f, content = LayerContent.Solid(ColorRef.of(ColorRole.Background))),
            LayerSpec(
                id = "battery", name = "battery", kind = LayerKind.Widget, frame = Frame(0.1f, 0.1f, 0.5f, 0.3f), depth = 20f, material = "widget",
                content = LayerContent.Widget(WidgetSpec(WidgetType.Battery)), interaction = InteractionSpec(tap = AuraAction.Expand),
            ),
        ),
    )

    private fun setUp(): HomeController {
        val theme = requireNotNull(BuiltInThemes.byId("aura.obsidian"))
        val store = ConfigStore(tmp.root, scope, defaults = { AuraConfig(theme = theme.copy(scene = SceneSpec(listOf(page)))) })
        val controller = HomeController(store, null)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = true, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                CompositionLocalProvider(LocalWidgetEnvironment provides FakeWidgetEnvironment(), LocalAuraNavigator provides nav) {
                    AuraBackground(Modifier.fillMaxSize()) { HomeScreen(controller, Modifier.fillMaxSize(), bottomInset = 80.dp) }
                }
            }
        }
        settle(600)
        return controller
    }

    private fun settle(ms: Long = 400) {
        repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }
    }

    /** A point well below the widget: only the background is there. */
    private fun emptySpot(): Offset {
        val size = compose.onRoot().fetchSemanticsNode().size
        return Offset(size.width * 0.5f, size.height * 0.72f)
    }

    @Test fun longPressOnAnEmptyAreaOpensTheMenuAndItsEntriesNavigate() {
        setUp()
        compose.onRoot().performTouchInput { longClick(emptySpot()) }
        settle(1200)
        compose.onNodeWithContentDescription("Task Manager").assertIsDisplayed()
        compose.onNodeWithContentDescription("Task Manager").performClick()
        settle(800)
        assertEquals(AuraAction.Navigate(AuraDestination.TaskManager), nav.actions.lastOrNull())
        assertTrue(compose.onAllNodesWithContentDescription("Task Manager").fetchSemanticsNodes().isEmpty(), "the menu closes after a choice")
    }

    @Test fun arrangeModeMovesAWidgetWhenItIsDragged() {
        val controller = setUp()
        val before = assertNotNull(controller.page("p")?.layer("battery")).frame
        compose.onRoot().performTouchInput { longClick(emptySpot()) }
        settle(1200)
        compose.onNodeWithContentDescription("Arrange").performClick()
        settle(800)
        compose.onNodeWithText("Drag to move", substring = true).assertExists()
        // The first node is the layer's frame, the second its resize handle.
        compose.onAllNodesWithContentDescription("battery")[0].performTouchInput { swipe(center, center + Offset(0f, 240f), 400) }
        settle(800)
        val after = assertNotNull(controller.page("p")?.layer("battery")).frame
        assertTrue(after.y > before.y + 0.1f, "moved from $before to $after")
        assertEquals(before.x, after.x, 1e-3f)
    }

    @Test fun tappingAWidgetExpandsItAndCloseCollapsesIt() {
        setUp()
        compose.onNodeWithContentDescription("battery").performClick()
        settle(1500)
        compose.onNodeWithText("Battery details").assertExists()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/home-expanded.png")
        compose.onNodeWithContentDescription("Close").performClick()
        settle(1000)
        assertTrue(compose.onAllNodesWithContentDescription("Close").fetchSemanticsNodes().isEmpty())
    }

    @Test fun longPressOnAWidgetOpensItsSheet() {
        setUp()
        compose.onNodeWithContentDescription("battery").performTouchInput { longClick() }
        settle(1200)
        compose.onNodeWithText("Move and resize").assertExists()
        compose.onNodeWithText("Remove from home").assertExists()
    }
}

/** Every menu style, open over the first page of a built-in theme that uses it (Pearl for List). */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class HomeMenuGalleryTest(private val style: MenuStyle) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = MenuStyle.entries.map { arrayOf<Any>(it) }
    }

    @get:Rule val compose = createComposeRule()

    @Test fun menu() {
        val theme: ThemeSpec = BuiltInThemes.all().firstOrNull { it.menu.style == style } ?: requireNotNull(BuiltInThemes.byId("aura.pearl"))
        val dark = theme.id != "aura.pearl" && theme.id != "aura.organic"
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = dark, quality = RenderQuality.forProfile(PerformanceProfile.Ultra), reduceMotion = false) {
                CompositionLocalProvider(LocalWidgetEnvironment provides FakeWidgetEnvironment()) {
                    AuraBackground(Modifier.fillMaxSize()) {
                        BoxWithConstraints(Modifier.fillMaxSize()) {
                            SceneRenderer(theme.scene.pages.first(), Modifier.fillMaxSize(), AuraSceneContent(null), dayPhase = if (dark) 0.92f else 0.45f)
                            val anchor = Offset(constraints.maxWidth * 0.5f, constraints.maxHeight * 0.55f)
                            HomeContextMenu(anchor, rememberMenuItems(ContextMenuPrefs()), style, theme.menu, 1f, onSelect = {}, onDismissed = {})
                        }
                    }
                }
            }
        }
        repeat(50) { compose.mainClock.advanceTimeBy(64); Thread.sleep(25) }
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/home-menu-${style.name.lowercase()}.png")
    }
}
