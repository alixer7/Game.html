package com.aura.feature.settings

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.hasScrollAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onLast
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.swipe
import androidx.compose.ui.test.swipeUp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.RenderWork
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.GeneralPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.ProviderKind
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.edge.EdgePanelHosting
import com.aura.core.system.privileged.ShizukuManager
import com.github.takahirom.roborazzi.captureRoboImage
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue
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

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** Settings (or the first-run setup) over the in-memory Android. */
private class SettingsHarness(private val compose: ComposeContentTestRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    val host = FakeSettingsHost()
    lateinit var controller: SettingsController
    lateinit var store: ConfigStore

    fun start(
        themeId: String,
        argument: String? = null,
        rtl: Boolean = false,
        onboarding: Boolean = false,
        config: (AuraConfig) -> AuraConfig = { it },
        before: (SettingsController) -> Unit = {},
    ): SettingsController {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        store = ConfigStore(tmp.newFolder("config"), scope, defaults = { config(AuraConfig(theme = theme, general = GeneralPrefs(onboardingDone = !onboarding))) })
        controller = SettingsController(store, ThemeLibrary(tmp.newFolder("themes")), host, scope)
        before(controller)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(LocalSettingsHost provides host, LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                    AuraBackground(Modifier.fillMaxSize()) {
                        if (onboarding) OnboardingScreen(controller, Modifier.fillMaxSize())
                        else SettingsScreen(controller, Modifier.fillMaxSize(), bottomInset = 80.dp, argument = argument)
                    }
                }
            }
        }
        settleIo()
        return controller
    }

    /** Lets work on background dispatchers finish while the UI clock advances. */
    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); compose.settle(200) }

    /**
     * Theme artwork and frosted backdrops are painted off the main thread; wait until none has been
     * running for a while before capturing or ending the test (a painting that outlives its test
     * would touch a torn-down graphics runtime).
     */
    fun drain(maxRounds: Int = 400) {
        var quiet = 0
        repeat(maxRounds) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(30)
            quiet = if (RenderWork.pending == 0) quiet + 1 else 0
            if (quiet >= 10) return
        }
    }

    /**
     * Scrolls the page with real swipes (the test clock is manual) until [text] is composed, then
     * lets the fling run out: a tap during a fling only stops the scroll and never reaches the row.
     */
    fun scrollTo(text: String) {
        var swiped = false
        repeat(12) {
            if (compose.onAllNodesWithText(text).fetchSemanticsNodes().isNotEmpty()) {
                if (swiped) settleIo(8)
                return
            }
            compose.onAllNodes(hasScrollAction()).onFirst().performTouchInput { swipeUp() }
            swiped = true
            settleIo(2)
        }
        error("\"$text\" never appeared")
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class SettingsScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: SettingsHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun searchFindsASettingAndOpensItsPage() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("Search settings").performTextInput("dark mode"); h.settleIo(3)
        compose.onNodeWithText("Light or dark").performClick(); h.settleIo(3)
        assertEquals(SettingsPage.Appearance, h.controller.page)
        compose.onNodeWithText("Keep my layout when switching themes").assertExists()
        h.drain()
    }

    @Test fun forceStopAsksFirstAndPassesTheConfirmationOn() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.PEARL, argument = "apps:com.example.notes"); h.settleIo()
        h.scrollTo("Force stop")
        compose.onNodeWithText("Force stop").performClick(); h.settleIo(2)
        compose.onNodeWithText("Force stop Notes?").assertExists()
        assertTrue(h.host.stops.isEmpty(), "nothing is stopped before the user confirms")
        compose.onAllNodesWithText("Force stop").onLast().performClick(); h.settleIo(3)
        assertEquals(listOf("com.example.notes" to true), h.host.stops)
    }

    @Test fun claudeIsChosenOnlyAfterTheUserAgrees() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.AURORA, argument = "assistant")
        h.scrollTo("Claude")
        compose.onNodeWithText("Claude").performClick(); h.settleIo(2)
        compose.onNodeWithText("Use Claude for Luma?").assertExists()
        assertEquals(ProviderKind.Local, h.store.current.luma.provider.kind)
        compose.onNodeWithText("I agree").performClick(); h.settleIo(2)
        assertEquals(ProviderKind.Claude, h.store.current.luma.provider.kind)
        assertTrue(h.store.current.luma.provider.consentGiven)
    }

    @Test fun aFocusedPermissionCanBeRequested() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.CRYSTAL, argument = "permissions:calendar"); h.settleIo()
        compose.onAllNodesWithText("Allow").onFirst().performClick(); h.settleIo(2)
        assertEquals(listOf(Capability.Calendar), h.host.requested)
    }

    @Test fun edgePanelPageSaysWhatItNeedsAndWhatEachControlDoes() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.host.edgePanel.value = EdgePanelHosting.NeedsPermission
        h.start(BuiltInThemes.OBSIDIAN, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true)) })
        compose.onNodeWithText("Needs permission to appear over other apps").assertExists()
        compose.onNodeWithText("Show panel now").assertDoesNotExist()
        compose.onNodeWithText("Turn on Aura's accessibility service").performClick(); h.settleIo(1)
        assertEquals(listOf(Capability.Accessibility), h.host.requested)
        h.scrollTo("X · Close")
        compose.onNodeWithText("Needs Shizuku, root or the accessibility service", substring = true).assertExists()
        h.scrollTo("□ · Floating window")
        compose.onNodeWithText("This phone doesn't offer floating windows", substring = true).assertExists()
    }

    @Test fun aHostedEdgePanelCanBeShownAndItsControlsAreExplained() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.host.capabilities.value += Capability.Accessibility to CapabilityInfo(Capability.Accessibility, CapStatus.Granted, GrantRoute.Runtime(emptyList()))
        h.host.edgePanel.value = EdgePanelHosting.Accessibility
        h.host.floatingWindows = true
        h.start(BuiltInThemes.PEARL, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true)) })
        compose.onNodeWithText("Running through Aura's accessibility service").assertExists()
        compose.onNodeWithText("Turn on Aura's accessibility service").assertDoesNotExist()
        compose.onNodeWithText("Show panel now").performClick(); h.settleIo(1)
        assertEquals(1, h.host.edgeShown)
        // Switching the panel off is saved for the running panel to follow.
        compose.onNodeWithText("Use the edge panel").performClick(); h.settleIo(2)
        assertFalse(h.store.current.edgePanel.enabled)
        h.scrollTo("Opens the app in a resizable floating window.")
        compose.onNodeWithText("so X opens Recents", substring = true).assertExists()
    }

    @Test fun floatingLumaSaysWhereSheRunsAndKeepsPerAppRules() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.host.floatingLuma.value = EdgePanelHosting.NeedsPermission
        h.start(BuiltInThemes.OBSIDIAN, argument = "assistant", config = {
            it.copy(luma = it.luma.copy(floating = true, appRules = mapOf("com.example.chat" to AppVisibility.Minimized, "com.example.gone" to AppVisibility.Show)))
        })
        // Exact scrolling: these sections are taller than one swipe.
        // Slow drags that leave no fling, until the text sits inside the page: these sections are
        // taller than one swipe, and a fling would carry them past. Text that is not composed at
        // all is searched for down the page first, then back up once the list stops moving.
        fun reveal(text: String) {
            val list = compose.onAllNodes(SemanticsMatcher.keyIsDefined(SemanticsProperties.VerticalScrollAxisRange)).onFirst()
            fun offset() = list.fetchSemanticsNode().config[SemanticsProperties.VerticalScrollAxisRange].value()
            var down = true
            repeat(60) {
                val view = list.fetchSemanticsNode().boundsInRoot
                // A prefetched item is composed but not placed yet: it has no size.
                val target = compose.onAllNodesWithText(text, substring = true).fetchSemanticsNodes().map { it.boundsInRoot }.firstOrNull { it.width > 0f && it.height > 0f }
                if (target != null && target.top >= view.top && target.bottom <= view.bottom - 200f) return
                if (target != null) down = target.top >= view.top
                val before = offset()
                list.performTouchInput {
                    val (from, to) = if (down) centerY + 150f to centerY - 150f else centerY - 150f to centerY + 150f
                    swipe(Offset(centerX, from), Offset(centerX, to), durationMillis = 900)
                }
                h.settleIo(3)
                if (target == null && offset() == before) down = !down
            }
            error("\"$text\" never came into view")
        }
        reveal("Keeps a quiet notification while Luma floats")
        compose.onNodeWithText("Needs permission to appear over other apps").assertExists()
        compose.onNodeWithText("Turn on Aura's accessibility service").performClick(); h.settleIo(1)
        assertEquals(listOf(Capability.Accessibility), h.host.requested)
        // Rules only work when Aura can tell which app is in front.
        reveal("only it can tell which app is in front")
        reveal("Not installed")
        // Rows are sorted by name: Chat first, then the missing package.
        compose.onAllNodesWithText("Hidden")[0].performClick(); h.settleIo(2)
        assertEquals(AppVisibility.Hidden, h.store.current.luma.appRules["com.example.chat"])
        compose.onAllNodesWithContentDescription("Remove rule")[1].performClick(); h.settleIo(2)
        assertEquals(mapOf("com.example.chat" to AppVisibility.Hidden), h.store.current.luma.appRules)
        reveal("Add an app")
        compose.onNodeWithText("Add an app").performClick(); h.settleIo(3)
        compose.onAllNodesWithText("Maps").onLast().performClick(); h.settleIo(3)
        assertEquals(AppVisibility.Hidden, h.store.current.luma.appRules["com.example.maps"], "a new rule hides her in that app")
        // Once the accessibility service hosts her, the status says so and the rules apply.
        h.host.capabilities.value += Capability.Accessibility to CapabilityInfo(Capability.Accessibility, CapStatus.Granted, GrantRoute.Runtime(emptyList()))
        h.host.floatingLuma.value = EdgePanelHosting.Accessibility
        h.settleIo(2)
        reveal("per-app rules apply")
        compose.onNodeWithText("Running through Aura's accessibility service").assertExists()
        compose.onNodeWithText("Turn on Aura's accessibility service").assertDoesNotExist()
        compose.onNodeWithText("only it can tell which app is in front", substring = true).assertDoesNotExist()
    }

    @Test fun pinnedAppsCanBeAddedReorderedAndRemoved() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.AURORA, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(pinned = listOf("com.example.notes", "com.example.gone"))) })
        h.scrollTo("Pinned apps (2 of 12)")
        compose.onNodeWithText("Not installed").assertExists()
        h.scrollTo("Pin an app")
        compose.onNodeWithText("Pin an app").performClick(); h.settleIo(3)
        compose.onNodeWithText("Notes").assertExists() // the pinned row behind the sheet
        compose.onAllNodesWithText("Maps").onLast().performClick(); h.settleIo(3)
        assertEquals(listOf("com.example.notes", "com.example.gone", "com.example.maps"), h.store.current.edgePanel.pinned)
        h.scrollTo("Pinned apps (3 of 12)")
        compose.onAllNodesWithContentDescription("Move up")[2].performClick(); h.settleIo(2)
        assertEquals(listOf("com.example.notes", "com.example.maps", "com.example.gone"), h.store.current.edgePanel.pinned)
        compose.onAllNodesWithContentDescription("Unpin")[2].performClick(); h.settleIo(2)
        assertEquals(listOf("com.example.notes", "com.example.maps"), h.store.current.edgePanel.pinned)
    }

    @Test fun tilesCanBeAssignedAddedAndThePanelArranged() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN, argument = "tiles", config = { it.copy(quickTiles = it.quickTiles.copy(tools = listOf(QuickToolId.Flashlight, QuickToolId.TaskManager))) })
        compose.onNodeWithText("Opens the tools panel over the app you're using").assertExists()
        // The main tile can run one tool instead of opening the panel.
        compose.onNodeWithText("Aura Tools").performClick(); h.settleIo(3)
        compose.onNodeWithText("When Aura Tools is tapped").assertExists()
        compose.onAllNodesWithText("Flashlight").onLast().performClick(); h.settleIo(3)
        assertEquals(QuickToolId.Flashlight, h.store.current.quickTiles.primaryAction)
        compose.onNodeWithText("Runs Flashlight").assertExists()
        // A shortcut tile can be left without a tool.
        compose.onNodeWithText("Aura shortcut 2").performClick(); h.settleIo(3)
        compose.onNodeWithText("No tool (opens this page)").performClick(); h.settleIo(3)
        assertEquals(listOf(QuickToolId.EdgePanel, null, QuickToolId.Luma), h.store.current.quickTiles.slots)
        // Android is asked to add a tile, with the tile it names.
        compose.onAllNodesWithText("Add")[1].performClick(); h.settleIo(2)
        assertEquals(listOf(1), h.host.tileRequests)
        compose.onNodeWithText("Added to Quick Settings").assertExists()
        // The panel's tools: added, moved and removed.
        h.scrollTo("Add a tool")
        compose.onNodeWithText("Add a tool").performClick(); h.settleIo(3)
        compose.onAllNodesWithText("Needs Aura's accessibility service").onFirst().assertExists()
        compose.onAllNodesWithText("Screenshot").onLast().performClick(); h.settleIo(3)
        assertEquals(listOf(QuickToolId.Flashlight, QuickToolId.TaskManager, QuickToolId.Screenshot), h.store.current.quickTiles.tools)
        h.scrollTo("Tools panel (3)")
        compose.onAllNodesWithContentDescription("Move up")[2].performClick(); h.settleIo(2)
        assertEquals(listOf(QuickToolId.Flashlight, QuickToolId.Screenshot, QuickToolId.TaskManager), h.store.current.quickTiles.tools)
        compose.onAllNodesWithContentDescription("Remove")[0].performClick(); h.settleIo(2)
        assertEquals(listOf(QuickToolId.Screenshot, QuickToolId.TaskManager), h.store.current.quickTiles.tools)
    }

    @Test fun firstRunSetupCanBeSkippedAtAnyStep() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        h.host.capabilities.value += Capability.HomeRole to CapabilityInfo(Capability.HomeRole, CapStatus.Missing(), GrantRoute.Role("android.app.role.HOME"))
        h.start(BuiltInThemes.AURORA, onboarding = true)
        compose.onNodeWithText("Welcome to Aura").assertExists()
        compose.onNodeWithText("Next").performClick(); h.settleIo(2)
        compose.onNodeWithText("Make Aura your home").assertExists()
        compose.onNodeWithText("Set as home app").performClick(); h.settleIo(1)
        assertEquals(listOf(Capability.HomeRole), h.host.requested)
        assertFalse(h.store.current.general.onboardingDone)
        compose.onNodeWithText("Skip").performClick(); h.settleIo(2)
        assertTrue(h.store.current.general.onboardingDone)
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class SettingsGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("overview", BuiltInThemes.PEARL),
            arrayOf("overview", BuiltInThemes.OBSIDIAN),
            arrayOf("permissions", BuiltInThemes.OBSIDIAN),
            arrayOf("apps", BuiltInThemes.AURORA),
            arrayOf("app-detail", BuiltInThemes.CRYSTAL),
            arrayOf("appearance", BuiltInThemes.ORGANIC),
            arrayOf("home-menu", BuiltInThemes.LIVING_WORLD),
            arrayOf("performance", BuiltInThemes.OBSIDIAN),
            arrayOf("assistant", BuiltInThemes.PEARL),
            arrayOf("integrated", BuiltInThemes.AURORA),
            arrayOf("weather", BuiltInThemes.CRYSTAL),
            arrayOf("language", BuiltInThemes.ORGANIC),
            arrayOf("advanced", BuiltInThemes.OBSIDIAN),
            arrayOf("system", BuiltInThemes.LIVING_WORLD),
            arrayOf("data", BuiltInThemes.PEARL),
            arrayOf("about", BuiltInThemes.AURORA),
            arrayOf("edge", BuiltInThemes.OBSIDIAN),
            arrayOf("edge-needs", BuiltInThemes.PEARL),
            arrayOf("edge-look", BuiltInThemes.CRYSTAL),
            arrayOf("tiles", BuiltInThemes.AURORA),
            arrayOf("onboarding-welcome", BuiltInThemes.AURORA),
            arrayOf("onboarding-look", BuiltInThemes.PEARL),
            arrayOf("onboarding-access", BuiltInThemes.OBSIDIAN),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: SettingsHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        when (name) {
            "overview" -> h.start(themeId)
            "permissions" -> h.start(themeId, argument = "permissions")
            "apps" -> h.start(themeId, argument = "apps")
            "app-detail" -> h.start(themeId, argument = "apps:com.example.maps")
            "appearance" -> h.start(themeId, argument = "appearance")
            "home-menu" -> h.start(themeId, argument = "home")
            "performance" -> h.start(themeId, argument = "performance")
            "assistant" -> h.start(themeId, argument = "assistant", config = { c ->
                c.copy(luma = c.luma.copy(floating = true, provider = c.luma.provider.copy(kind = ProviderKind.Claude, consentGiven = true)))
            })
            "integrated" -> h.start(themeId, argument = "phone")
            "weather" -> {
                val c = h.start(themeId, argument = "weather", config = { it.copy(weather = it.weather.copy(consented = true, city = "Amman, Jordan")) })
                c.searchPlaces("Am"); Thread.sleep(600)
            }
            "language" -> h.start(themeId, argument = "language")
            "advanced" -> {
                h.host.shizuku.value = ShizukuManager.Status.PermissionRequired(canAsk = true)
                h.start(themeId, argument = "advanced")
            }
            "system" -> h.start(themeId, argument = "system")
            "data" -> {
                val c = h.start(themeId)
                c.createBackup(); h.settleIo(3)
                c.handle("data")
            }
            "about" -> h.start(themeId, argument = "about")
            "edge" -> {
                h.host.capabilities.value += Capability.Accessibility to CapabilityInfo(Capability.Accessibility, CapStatus.Granted, GrantRoute.Runtime(emptyList()))
                h.host.edgePanel.value = EdgePanelHosting.Accessibility
                h.host.floatingWindows = true
                h.start(themeId, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true, pinned = listOf("com.example.chat", "com.example.maps"))) })
            }
            "edge-needs" -> {
                h.host.edgePanel.value = EdgePanelHosting.NeedsPermission
                h.start(themeId, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true)) })
            }
            "edge-look" -> {
                h.start(themeId, argument = "edge", config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true, pinned = listOf("com.example.notes", "com.example.gone"))) })
                h.scrollTo("Pinned apps (2 of 12)")
            }
            "tiles" -> h.start(themeId, argument = "tiles", config = { it.copy(quickTiles = it.quickTiles.copy(primaryAction = QuickToolId.Flashlight)) })
            "onboarding-welcome" -> h.start(themeId, onboarding = true)
            "onboarding-look" -> {
                h.start(themeId, onboarding = true)
                repeat(2) { compose.onNodeWithText("Next").performClick(); h.settleIo(2) }
            }
            "onboarding-access" -> {
                h.start(themeId, onboarding = true)
                repeat(3) { compose.onNodeWithText("Next").performClick(); h.settleIo(2) }
            }
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/settings-$name-${themeId.substringAfter('.')}.png")
    }
}

/** Arabic, right-to-left: rows, switches, sliders and the setup flow mirror correctly. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class SettingsArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("overview"), arrayOf("assistant"), arrayOf("app-detail"), arrayOf("onboarding"), arrayOf("edge"), arrayOf("tiles"))
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private var harness: SettingsHarness? = null
    @After fun tearDown() { harness?.drain(); scope.cancel() }

    @Test fun render() {
        val h = SettingsHarness(compose, tmp, scope).also { harness = it }
        when (name) {
            "overview" -> h.start(BuiltInThemes.OBSIDIAN, rtl = true)
            "assistant" -> h.start(BuiltInThemes.PEARL, argument = "assistant", rtl = true)
            "app-detail" -> h.start(BuiltInThemes.AURORA, argument = "apps:com.example.arabic", rtl = true)
            "onboarding" -> h.start(BuiltInThemes.AURORA, rtl = true, onboarding = true)
            "tiles" -> h.start(BuiltInThemes.OBSIDIAN, argument = "tiles", rtl = true)
            "edge" -> {
                h.host.edgePanel.value = EdgePanelHosting.Overlay
                h.host.capabilities.value += Capability.Overlay to CapabilityInfo(Capability.Overlay, CapStatus.Granted, GrantRoute.Runtime(emptyList()))
                h.start(BuiltInThemes.LIVING_WORLD, argument = "edge", rtl = true, config = { it.copy(edgePanel = it.edgePanel.copy(enabled = true, side = EdgeSide.Left)) })
            }
        }
        h.settleIo(4)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/settings-ar-$name.png")
    }
}
