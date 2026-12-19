package com.aura.feature.edge

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.test.click
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.longClick
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.RenderWork
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.EdgePanelPrefs
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.PanelAnimation
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.SystemScreen
import com.aura.feature.edge.FakeEdgePanelHost.Companion.CHAT
import com.aura.feature.edge.FakeEdgePanelHost.Companion.MAPS
import com.aura.feature.edge.FakeEdgePanelHost.Companion.MUSIC
import com.aura.feature.edge.FakeEdgePanelHost.Companion.NOTES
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
import kotlin.test.assertFalse
import kotlin.test.assertTrue

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** A stand-in for another app under the panel: a map with roads, a park, a river and a search bar. */
@Composable
private fun OtherApp(dark: Boolean) {
    val ground = if (dark) Color(0xFF151B22) else Color(0xFFEDEFE9)
    val road = if (dark) Color(0xFF2A3440) else Color(0xFFFFFFFF)
    val park = if (dark) Color(0xFF16352A) else Color(0xFFCDE8C9)
    val water = if (dark) Color(0xFF14304A) else Color(0xFFB7D7F2)
    val card = if (dark) Color(0xFF222B35) else Color(0xFFFFFFFF)
    val ink = if (dark) Color(0xFF8D99A6) else Color(0xFF8A9099)
    Canvas(Modifier.fillMaxSize().background(ground)) {
        val w = size.width
        val h = size.height
        drawRoundRect(park, Offset(w * 0.08f, h * 0.18f), Size(w * 0.4f, h * 0.16f), CornerRadius(40f))
        drawRoundRect(park, Offset(w * 0.55f, h * 0.62f), Size(w * 0.32f, h * 0.2f), CornerRadius(40f))
        val river = Path().apply {
            moveTo(-20f, h * 0.48f)
            cubicTo(w * 0.3f, h * 0.40f, w * 0.55f, h * 0.60f, w + 20f, h * 0.52f)
        }
        drawPath(river, water, style = Stroke(width = 46f, cap = StrokeCap.Round))
        listOf(0.25f, 0.58f, 0.86f).forEach { drawLine(road, Offset(0f, h * it), Offset(w, h * it - 60f), strokeWidth = 22f) }
        listOf(0.22f, 0.64f).forEach { drawLine(road, Offset(w * it, 0f), Offset(w * it + 80f, h), strokeWidth = 20f) }
        drawCircle(Color(0xFF3B82F6), 18f, Offset(w * 0.47f, h * 0.55f))
        drawCircle(Color(0xFF3B82F6).copy(alpha = 0.2f), 60f, Offset(w * 0.47f, h * 0.55f))
        drawRoundRect(card, Offset(w * 0.05f, h * 0.06f), Size(w * 0.9f, 120f), CornerRadius(60f))
        drawRoundRect(ink.copy(alpha = 0.5f), Offset(w * 0.14f, h * 0.06f + 50f), Size(w * 0.4f, 20f), CornerRadius(10f))
        drawRoundRect(card, Offset(0f, h * 0.88f), Size(w, h * 0.12f + 40f), CornerRadius(56f))
        drawRoundRect(ink.copy(alpha = 0.5f), Offset(w * 0.08f, h * 0.91f), Size(w * 0.5f, 22f), CornerRadius(11f))
    }
}

/** The handle and the panel laid out the way their overlay windows place them, over [OtherApp]. */
@Composable
private fun Stage(controller: EdgePanelController, dark: Boolean, onHidden: () -> Unit) {
    val prefs by controller.prefs.collectAsState()
    val expanded by controller.expanded.collectAsState()
    BoxWithConstraints(Modifier.fillMaxSize()) {
        OtherApp(dark)
        val y = maxHeight * prefs.handleY - prefs.handleHeight.dp / 2
        EdgeHandle(
            prefs, onOpen = controller::open, onMove = {}, onMoveEnd = {},
            modifier = Modifier
                .align(if (prefs.side == EdgeSide.Right) AbsoluteAlignment.TopRight else AbsoluteAlignment.TopLeft)
                .offset(y = y)
                .alpha(if (expanded) 0f else 1f),
        )
        EdgePanelLayer(controller, onHidden = onHidden)
        EdgeNoticeBubble(controller, Modifier.align(Alignment.BottomCenter).padding(bottom = 120.dp))
    }
}

private class EdgeHarness(private val compose: ComposeContentTestRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    lateinit var host: FakeEdgePanelHost
    lateinit var controller: EdgePanelController
    lateinit var store: ConfigStore
    var hidden = 0

    fun start(
        themeId: String,
        host: FakeEdgePanelHost = FakeEdgePanelHost(),
        prefs: EdgePanelPrefs = EdgePanelPrefs(enabled = true, pinned = listOf(NOTES, CHAT), autoCollapseMs = 0),
        rtl: Boolean = false,
        open: Boolean = true,
    ): EdgePanelController {
        this.host = host
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        store = ConfigStore(tmp.newFolder(), scope, defaults = { AuraConfig(theme = theme, edgePanel = prefs) })
        controller = EdgePanelController(store, host, scope)
        compose.mainClock.autoAdvance = false
        val dark = themeId != BuiltInThemes.PEARL
        compose.setContent {
            AuraTheme(theme, systemDark = dark, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                    Box(Modifier.fillMaxSize()) { Stage(controller, dark) { hidden++ } }
                }
            }
        }
        settleIo()
        if (open) { controller.open(); settleIo() }
        return controller
    }

    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); compose.settle(200) }

    fun drain(maxRounds: Int = 400) {
        var quiet = 0
        repeat(maxRounds) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(30)
            quiet = if (RenderWork.pending == 0) quiet + 1 else 0
            if (quiet >= 10) return
        }
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class EdgePanelScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: EdgeHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    private fun harness() = EdgeHarness(compose, tmp, scope).also { harness = it }

    @Test fun tappingTheHandleOpensThePanel() {
        val h = harness()
        val c = h.start(BuiltInThemes.OBSIDIAN, open = false)
        assertFalse(c.expanded.value)
        compose.onNodeWithContentDescription("Edge panel").performClick()
        h.settleIo()
        assertTrue(c.expanded.value)
        compose.onNodeWithText("Notes").assertExists()
        compose.onNodeWithContentDescription("Close Maps").assertExists()
    }

    @Test fun theCloseControlClosesTheAppInFrontAndThePanelGoesAway() {
        val h = harness()
        val c = h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithContentDescription("Close Maps").performClick()
        h.settleIo()
        assertEquals(listOf("close:$MAPS"), h.host.actions)
        assertFalse(c.expanded.value)
        assertTrue(h.hidden > 0, "the window can go once the panel has slid away")
    }

    @Test fun minimizeAndFloatingAreTheOtherWindowControls() {
        val h = harness()
        h.start(BuiltInThemes.PEARL)
        compose.onNodeWithContentDescription("Minimize Maps").performClick()
        h.settleIo()
        h.controller.open(); h.settleIo()
        compose.onNodeWithContentDescription("Open Maps in a floating window").performClick()
        h.settleIo()
        assertEquals(listOf("minimize", "floating:$MAPS"), h.host.actions)
    }

    @Test fun holdingAnAppShowsEveryActionAndForceStopAsksFirst() {
        val h = harness()
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("Chat").performTouchInput { longClick() }
        h.settleIo()
        compose.onNodeWithText("Stops everything the app is doing at once. Unsaved work may be lost.").assertExists()
        compose.onNodeWithText("Force stop").performClick()
        h.settleIo()
        compose.onNodeWithText("Force stop Chat?").assertExists()
        assertTrue(h.host.actions.isEmpty(), "nothing is stopped before the user confirms")
        // The confirming button names the action again.
        compose.onAllNodesWithText("Force stop").onLast().performClick()
        h.settleIo()
        assertEquals(listOf("force:$CHAT:confirmed"), h.host.actions)
        compose.onNodeWithText("Force stopped Chat").assertExists()
    }

    @Test fun pinningFromTheAppPageUpdatesThePageAtOnce() {
        val h = harness()
        h.start(BuiltInThemes.AURORA)
        compose.onNodeWithText("Music").performTouchInput { longClick() }
        h.settleIo()
        compose.onNodeWithText("Pin to the panel").performClick()
        h.settleIo()
        compose.onNodeWithText("Unpin").assertExists()
        compose.onNodeWithContentDescription("Move up").assertExists()
        assertEquals(listOf(NOTES, CHAT, MUSIC), h.store.current.edgePanel.pinned)
    }

    @Test fun lockedRecentsOfferUsageAccess() {
        val h = harness()
        h.start(BuiltInThemes.ORGANIC, host = FakeEdgePanelHost(running = null, recent = null))
        compose.onNodeWithText("Allow usage access to see recent apps").assertExists()
        compose.onNodeWithText("Allow").performClick()
        h.settleIo()
        assertEquals(listOf("request:UsageAccess"), h.host.actions)
    }

    @Test fun aTapOutsideThePanelClosesItButATapOnItsBackgroundDoesNot() {
        val h = harness()
        val c = h.start(BuiltInThemes.CRYSTAL)
        // The panel's own surface, just below its last button row, is not a control.
        compose.onNodeWithContentDescription("Task Manager").performTouchInput { click(Offset(centerX, bottom + 12f)) }
        h.settleIo()
        assertTrue(c.expanded.value)
        compose.onRoot().performTouchInput { click(Offset(60f, centerY)) }
        h.settleIo()
        assertFalse(c.expanded.value)
        assertTrue(h.host.actions.isEmpty())
    }

    @Test fun whenAccessIsMissingTheNoticeOutlivesThePanelAndLeadsToSetUp() {
        val h = harness()
        val host = FakeEdgePanelHost().apply { outcomes["close"] = ControlOutcome.NeedsCapability(Capability.Shizuku) }
        h.start(BuiltInThemes.OBSIDIAN, host = host)
        compose.onNodeWithContentDescription("Close Maps").performClick()
        h.settleIo()
        compose.onNodeWithText("Needs Shizuku or root (Aura settings › Advanced)").assertExists()
        compose.onNodeWithText("Set up").performClick()
        h.settleIo()
        assertEquals(listOf("close:$MAPS", "request:Shizuku"), h.host.actions)
        assertFalse(h.controller.expanded.value)
        assertEquals(null, h.controller.notice.value)
    }

    @Test fun aSystemScreenOpenedInsteadIsExplainedAfterThePanelFolds() {
        val h = harness()
        val host = FakeEdgePanelHost().apply { outcomes["close"] = ControlOutcome.OpenedSystemScreen(SystemScreen.Recents) }
        h.start(BuiltInThemes.PEARL, host = host)
        compose.onNodeWithContentDescription("Close Maps").performClick()
        h.settleIo()
        assertFalse(h.controller.expanded.value)
        compose.onNodeWithText("Opened Recents: swipe the app away to close it").assertExists()
    }

    @Test fun theFooterOpensTheTaskManagerAndSettings() {
        val h = harness()
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithContentDescription("Task Manager").performClick()
        h.settleIo()
        h.controller.open(); h.settleIo()
        compose.onNodeWithContentDescription("Edge panel settings").performClick()
        h.settleIo()
        assertEquals(listOf("task_manager", "settings"), h.host.actions)
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class EdgePanelGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("handle", BuiltInThemes.OBSIDIAN),
            arrayOf("main", BuiltInThemes.OBSIDIAN),
            arrayOf("main-left", BuiltInThemes.PEARL),
            arrayOf("app", BuiltInThemes.AURORA),
            arrayOf("confirm", BuiltInThemes.CRYSTAL),
            arrayOf("locked", BuiltInThemes.ORGANIC),
            arrayOf("notice", BuiltInThemes.LIVING_WORLD),
            arrayOf("needs", BuiltInThemes.PEARL),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: EdgeHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = EdgeHarness(compose, tmp, scope).also { harness = it }
        val base = EdgePanelPrefs(enabled = true, pinned = listOf(NOTES, CHAT), autoCollapseMs = 0)
        when (name) {
            "handle" -> h.start(themeId, open = false)
            "main" -> h.start(themeId)
            "main-left" -> h.start(themeId, prefs = base.copy(side = EdgeSide.Left, handleY = 0.45f, animation = PanelAnimation.Slide))
            "app" -> {
                h.start(themeId, prefs = base.copy(pinned = listOf(NOTES, CHAT, MUSIC)))
                h.controller.showApp(MUSIC)
            }
            "confirm" -> {
                h.start(themeId)
                h.controller.showApp(CHAT)
                h.controller.perform(EdgeAction.ForceStop, CHAT)
            }
            "locked" -> h.start(themeId, host = FakeEdgePanelHost(running = null, recent = null), prefs = base.copy(pinned = emptyList()))
            "notice" -> {
                h.start(themeId, host = FakeEdgePanelHost(floating = false))
                h.controller.perform(EdgeAction.Floating, MAPS)
            }
            "needs" -> {
                h.start(themeId, host = FakeEdgePanelHost().apply { outcomes["close"] = ControlOutcome.NeedsCapability(Capability.Shizuku) })
                h.controller.perform(EdgeAction.Close, MAPS)
            }
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/edge-$name-${themeId.substringAfter('.')}.png")
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class EdgePanelArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("main"), arrayOf("app"))
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: EdgeHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = EdgeHarness(compose, tmp, scope).also { harness = it }
        val prefs = EdgePanelPrefs(enabled = true, pinned = listOf(FakeEdgePanelHost.QURAN, CHAT), autoCollapseMs = 0)
        h.start(BuiltInThemes.OBSIDIAN, prefs = prefs, rtl = true)
        if (name == "app") h.controller.showApp(FakeEdgePanelHost.QURAN)
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/edge-ar-$name.png")
    }
}
