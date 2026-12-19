package com.aura.feature.tasks

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.test.hasScrollAction
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.longClick
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.swipeUp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.RenderWork
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.ExperimentalRoborazziApi
import org.robolectric.shadows.ShadowLooper
import com.github.takahirom.roborazzi.captureRoboImage
import com.github.takahirom.roborazzi.captureScreenRoboImage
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

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** The Task Manager over the in-memory Android. */
private class TaskHarness(private val compose: ComposeContentTestRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    lateinit var host: FakeTaskManagerHost
    lateinit var controller: TaskManagerController
    var backs = 0

    fun start(
        themeId: String,
        host: FakeTaskManagerHost = FakeTaskManagerHost(),
        argument: String? = null,
        rtl: Boolean = false,
        before: (TaskManagerController) -> Unit = {},
    ): TaskManagerController {
        this.host = host
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        val store = ConfigStore(tmp.newFolder(), scope, defaults = { AuraConfig(theme = theme) })
        controller = TaskManagerController(store, host, scope, clock = { host.now })
        before(controller)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                    AuraBackground(Modifier.fillMaxSize()) {
                        TaskManagerScreen(controller, Modifier.fillMaxSize(), argument = argument, bottomInset = 80.dp, onBack = { backs++ })
                    }
                }
            }
        }
        settleIo()
        return controller
    }

    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); compose.settle(200) }

    /** Waits until no off-thread painting is running (see the Settings tests). */
    fun drain(maxRounds: Int = 400) {
        var quiet = 0
        repeat(maxRounds) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(30)
            quiet = if (RenderWork.pending == 0) quiet + 1 else 0
            if (quiet >= 10) return
        }
    }

    fun scrollTo(text: String) {
        repeat(12) {
            if (compose.onAllNodesWithText(text).fetchSemanticsNodes().isNotEmpty()) return
            compose.onAllNodes(hasScrollAction()).onLast().performTouchInput { swipeUp() }
            settleIo(2)
        }
        error("\"$text\" never appeared")
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class TaskManagerScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: TaskHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun longPressExplainsEachStopAndForceStopNeedsConfirmation() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("Chat").performTouchInput { longClick() }
        h.settleIo(3)
        compose.onNodeWithText("End task").assertExists()
        compose.onNodeWithText("Stop background").assertExists()
        compose.onNodeWithText("Stops every process, service, alarm and job of the app at once. It won't run again until you open it, and may lose unsaved work.").assertExists()
        compose.onNodeWithText("Force stop").performClick()
        h.settleIo(3)
        compose.onNodeWithText("Force stop: Chat?").assertExists()
        assertTrue(h.host.actions.isEmpty(), "nothing is stopped before the user confirms")
        compose.onAllNodesWithText("Force stop").onLast().performClick()
        h.settleIo(3)
        assertEquals(listOf("stop:${FakeTaskManagerHost.CHAT}:confirmed"), h.host.actions)
    }

    @Test fun aResourceCardOpensItsPageAndBackReturns() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        val c = h.start(BuiltInThemes.CRYSTAL)
        compose.onNodeWithText("Performance").performClick()
        h.settleIo(3)
        compose.onNodeWithText("Aura test device", substring = true).assertExists()
        h.scrollTo("Battery")
        compose.onAllNodesWithText("Battery").onFirst().performClick()
        h.settleIo(4)
        assertEquals(listOf<TaskPage>(TaskPage.ResourceDetail(Resource.Battery)), c.pages.value)
        h.scrollTo("Charge cycles")
        compose.onNodeWithText("212").assertExists()
        compose.onAllNodesWithContentDescription("Back").onFirst().performClick()
        h.settleIo(3)
        assertTrue(c.pages.value.isEmpty())
        assertEquals(0, h.backs, "back closed the page, not the Task Manager")
    }

    @Test fun withoutAShellStartupOffersAppInfoInstead() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.PEARL, host = FakeTaskManagerHost(access = AccessLevel.Standard), argument = "startup")
        compose.onNodeWithText("Turning startup off needs Shizuku or root. Without them, App info lets you restrict the app's battery use instead.").assertExists()
        compose.onAllNodesWithContentDescription("App info").onFirst().performClick()
        h.settleIo(2)
        assertEquals("info:${FakeTaskManagerHost.CHAT}", h.host.actions.single())
    }

    @Test fun theProcessListAsksForAccessInsteadOfGuessing() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.AURORA, host = FakeTaskManagerHost(access = AccessLevel.Standard, usageAccess = false))
        compose.onNodeWithText("Processes are hidden").assertExists()
        compose.onNodeWithText("Allow usage access").performClick()
        h.settleIo(2)
        assertEquals(listOf(com.aura.core.system.capability.Capability.UsageAccess), h.host.requested)
    }

    @Test fun backgroundMeasuringIsSavedFromAlerts() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        val c = h.start(BuiltInThemes.OBSIDIAN, argument = "alerts")
        h.scrollTo("Measure in the background")
        compose.onNodeWithText("Measure in the background").performClick()
        h.settleIo(3)
        assertTrue(c.prefs.value.backgroundSampling)
        h.scrollTo("Recent alerts")
        compose.onNodeWithText("Clear").performClick()
        h.settleIo(2)
        assertTrue(h.host.alertLog.value.isEmpty())
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
@OptIn(ExperimentalRoborazziApi::class)
class TaskManagerGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("processes", BuiltInThemes.OBSIDIAN),
            arrayOf("processes", BuiltInThemes.PEARL),
            arrayOf("processes-recent", BuiltInThemes.AURORA),
            arrayOf("processes-locked", BuiltInThemes.ORGANIC),
            arrayOf("actions", BuiltInThemes.OBSIDIAN),
            arrayOf("app-detail", BuiltInThemes.CRYSTAL),
            arrayOf("performance", BuiltInThemes.OBSIDIAN),
            arrayOf("performance", BuiltInThemes.LIVING_WORLD),
            arrayOf("cpu", BuiltInThemes.AURORA),
            arrayOf("memory", BuiltInThemes.PEARL),
            arrayOf("network", BuiltInThemes.OBSIDIAN),
            arrayOf("battery", BuiltInThemes.ORGANIC),
            arrayOf("thermal", BuiltInThemes.CRYSTAL),
            arrayOf("gpu-locked", BuiltInThemes.OBSIDIAN),
            arrayOf("history", BuiltInThemes.PEARL),
            arrayOf("startup", BuiltInThemes.AURORA),
            arrayOf("services", BuiltInThemes.OBSIDIAN),
            arrayOf("services-history", BuiltInThemes.LIVING_WORLD),
            arrayOf("alerts", BuiltInThemes.CRYSTAL),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: TaskHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        val standard = FakeTaskManagerHost(access = AccessLevel.Standard)
        when (name) {
            "processes" -> h.start(themeId)
            "processes-recent" -> h.start(themeId, host = standard)
            "processes-locked" -> h.start(themeId, host = FakeTaskManagerHost(access = AccessLevel.Standard, usageAccess = false))
            "actions" -> {
                h.start(themeId)
                compose.onNodeWithText("Maps").performTouchInput { longClick() }
                h.settleIo(4)
                compose.onNodeWithText("Force stop").assertExists()
                // The sheet is a dialog window: let the main looper lay it out before the screen capture.
                compose.waitForIdle()
                ShadowLooper.idleMainLooper()
            }
            "app-detail" -> h.start(themeId, argument = "app:${FakeTaskManagerHost.MAPS}")
            "performance" -> h.start(themeId, argument = "performance")
            "cpu" -> h.start(themeId, argument = "performance:cpu")
            "memory" -> h.start(themeId, argument = "performance:memory")
            "network" -> h.start(themeId, argument = "performance:network")
            "battery" -> h.start(themeId, argument = "performance:battery")
            "thermal" -> h.start(themeId, argument = "performance:thermal")
            "gpu-locked" -> h.start(themeId, host = standard, argument = "performance:gpu")
            "history" -> h.start(themeId, argument = "history") { it.setHistoryRange(HistoryRange.Week) }
            "startup" -> h.start(themeId, argument = "startup")
            "services" -> h.start(themeId, argument = "services")
            "services-history" -> h.start(themeId, host = standard, argument = "services")
            "alerts" -> h.start(themeId, argument = "alerts")
        }
        h.settleIo(4)
        h.drain()
        val file = "build/outputs/roborazzi/tasks-$name-${themeId.substringAfter('.')}.png"
        // The action sheet is its own window, which only a whole-screen capture includes.
        if (name == "actions") captureScreenRoboImage(file) else compose.onRoot().captureRoboImage(file)
    }
}

/** Arabic, right-to-left: tabs, charts, rows and numbers mirror correctly. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class TaskManagerArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("processes"), arrayOf("performance"), arrayOf("cpu"), arrayOf("history"), arrayOf("startup"))
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: TaskHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = TaskHarness(compose, tmp, scope).also { harness = it }
        when (name) {
            "processes" -> h.start(BuiltInThemes.OBSIDIAN, rtl = true)
            "performance" -> h.start(BuiltInThemes.AURORA, rtl = true, argument = "performance")
            "cpu" -> h.start(BuiltInThemes.PEARL, rtl = true, argument = "performance:cpu")
            "history" -> h.start(BuiltInThemes.CRYSTAL, rtl = true, argument = "history") { it.setHistoryRange(HistoryRange.Week) }
            "startup" -> h.start(BuiltInThemes.ORGANIC, rtl = true, argument = "startup")
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/tasks-ar-$name.png")
    }
}
