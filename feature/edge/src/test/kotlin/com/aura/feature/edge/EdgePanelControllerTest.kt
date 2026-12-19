package com.aura.feature.edge

import com.aura.core.data.ConfigStore
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.EdgePanelPrefs
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import com.aura.feature.edge.FakeEdgePanelHost.Companion.CAMERA
import com.aura.feature.edge.FakeEdgePanelHost.Companion.CHAT
import com.aura.feature.edge.FakeEdgePanelHost.Companion.GONE
import com.aura.feature.edge.FakeEdgePanelHost.Companion.MAIL
import com.aura.feature.edge.FakeEdgePanelHost.Companion.MAPS
import com.aura.feature.edge.FakeEdgePanelHost.Companion.MUSIC
import com.aura.feature.edge.FakeEdgePanelHost.Companion.NOTES
import com.aura.feature.edge.FakeEdgePanelHost.Companion.OWN
import com.aura.feature.edge.FakeEdgePanelHost.Companion.QURAN
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class EdgePanelControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private var scope: CoroutineScope? = null
    @After fun tearDown() { scope?.cancel() }

    private lateinit var host: FakeEdgePanelHost
    private lateinit var store: ConfigStore

    private fun TestScope.controller(
        host: FakeEdgePanelHost = FakeEdgePanelHost(),
        prefs: EdgePanelPrefs = EdgePanelPrefs(enabled = true, pinned = listOf(NOTES, GONE)),
    ): EdgePanelController {
        this@EdgePanelControllerTest.host = host
        val dispatcher = StandardTestDispatcher(testScheduler)
        val s = CoroutineScope(backgroundScope.coroutineContext + SupervisorJob(backgroundScope.coroutineContext[Job]) + dispatcher).also { scope = it }
        store = ConfigStore(tmp.newFolder(), s, io = dispatcher, defaults = { AuraConfig(edgePanel = prefs) })
        runCurrent()
        return EdgePanelController(store, host, s).also { runCurrent() }
    }

    private fun TestScope.opened(c: EdgePanelController): EdgePanelController { c.open(); runCurrent(); return c }

    @Test fun openingListsTheAppInFrontPinnedAppsAndRecentsInUseOrder() = runTest {
        val c = opened(controller())
        val s = c.state.value
        assertTrue(c.expanded.value)
        assertTrue(s.loaded)
        assertEquals(RecentsAccess.Tasks, s.recentsAccess)
        assertEquals(EdgeApp(MAPS, "Maps", pinned = false, active = true, running = true), s.current)
        // A pinned app that is no longer installed is left out, not shown broken.
        assertEquals(listOf(EdgeApp(NOTES, "Notes", pinned = true, active = false, running = true)), s.pinned)
        // Most recent first; never Aura, a pinned app, the app in front or an uninstalled one.
        assertEquals(listOf(CHAT, MUSIC, CAMERA, MAIL), s.recents.map { it.packageName })
        assertEquals(listOf(true, true, false, false), s.recents.map { it.running }, "a dot only for apps with a task")
        assertTrue(s.recents.none { it.active || it.pinned })
        assertEquals(6 + 2 + 2, host.lastRecentLimit, "asks for enough history to fill the list after filtering")
    }

    @Test fun runningTasksMissingFromUsageHistoryStillAppearAfterIt() = runTest {
        val c = opened(controller(FakeEdgePanelHost(running = setOf(QURAN, CHAT), recent = listOf(CHAT, MUSIC))))
        assertEquals(listOf(CHAT, MUSIC, QURAN), c.state.value.recents.map { it.packageName })
    }

    @Test fun recentsCountLimitsTheList() = runTest {
        val c = opened(controller(prefs = EdgePanelPrefs(enabled = true, recentsCount = 2)))
        assertEquals(listOf(CHAT, MUSIC), c.state.value.recents.map { it.packageName })
    }

    @Test fun withUsageAccessOnlyNothingButTheAppInFrontIsMarkedRunning() = runTest {
        val c = opened(controller(FakeEdgePanelHost(running = null)))
        val s = c.state.value
        assertEquals(RecentsAccess.Usage, s.recentsAccess)
        assertTrue(s.recents.isNotEmpty())
        assertTrue(s.recents.none { it.running }, "without the task list Aura can't know what is still running")
        assertEquals(true, s.current?.running)
    }

    @Test fun withoutAnyAccessRecentsAreLockedAndTheAllowButtonAsksForUsageAccess() = runTest {
        val c = opened(controller(FakeEdgePanelHost(running = null, recent = null)))
        assertEquals(RecentsAccess.None, c.state.value.recentsAccess)
        assertTrue(c.state.value.recents.isEmpty())
        c.requestCapability(Capability.UsageAccess)
        assertEquals(listOf("request:UsageAccess"), host.actions)
        assertFalse(c.expanded.value, "the permission screen replaces the panel")
    }

    @Test fun hiddenRecentsAreNotLoaded() = runTest {
        val c = opened(controller(prefs = EdgePanelPrefs(enabled = true, showRecents = false)))
        assertTrue(c.state.value.recents.isEmpty())
        assertEquals(-1, host.lastRecentLimit)
    }

    @Test fun onAuraOrAnUnknownPackageThereIsNoCurrentAppToControl() = runTest {
        val c = opened(controller(FakeEdgePanelHost(current = OWN)))
        assertNull(c.state.value.current)
        host.current = GONE
        c.refresh(); runCurrent()
        assertNull(c.state.value.current)
    }

    @Test fun stoppingAsksFirstAndActsOnlyAfterConfirmation() = runTest {
        val c = opened(controller())
        c.perform(EdgeAction.ForceStop, CHAT); runCurrent()
        val q = assertNotNull(c.confirmation.value)
        assertEquals(EdgeConfirmation(EdgeAction.ForceStop, CHAT, "Chat", "force_stop"), q)
        assertTrue(host.actions.isEmpty(), "nothing is stopped before the user says so")
        c.dismissConfirmation(); runCurrent()
        assertTrue(host.actions.isEmpty())

        c.perform(EdgeAction.StopBackground, MUSIC); runCurrent()
        assertEquals(EdgeAction.StopBackground, c.confirmation.value?.action)
        val loadsBefore = host.loads
        c.confirm(); runCurrent()
        assertEquals(listOf("stop_bg:$MUSIC:confirmed"), host.actions)
        assertEquals(EdgeNotice.Done(EdgeAction.StopBackground, "Music", Via.Shizuku), c.notice.value)
        assertTrue(c.expanded.value, "stopping something else keeps the panel open")
        assertTrue(host.loads > loadsBefore, "and refreshes its lists")
    }

    @Test fun windowControlsActAndFoldThePanelAway() = runTest {
        val c = opened(controller())
        c.perform(EdgeAction.Minimize, MAPS); runCurrent()
        assertEquals(listOf("minimize"), host.actions)
        assertFalse(c.expanded.value)
        assertEquals(EdgeNotice.Done(EdgeAction.Minimize, "Maps", Via.Shizuku), c.notice.value)

        opened(c)
        c.perform(EdgeAction.Close, MAPS); runCurrent()
        assertEquals("close:$MAPS", host.actions.last(), "closing a task is not a stop: no confirmation needed")
        assertFalse(c.expanded.value)

        opened(c)
        c.perform(EdgeAction.Floating, CHAT); runCurrent()
        assertEquals("floating:$CHAT", host.actions.last())
        opened(c)
        c.perform(EdgeAction.Split, CHAT); runCurrent()
        assertEquals("split:$CHAT", host.actions.last())
        assertFalse(c.expanded.value)
    }

    @Test fun floatingWithoutFreeformWindowsSaysSoInsteadOfPretending() = runTest {
        val c = opened(controller(FakeEdgePanelHost(floating = false)))
        c.perform(EdgeAction.Floating, CHAT); runCurrent()
        assertEquals(EdgeNotice.NoFloating, c.notice.value)
        assertTrue(host.actions.isEmpty())
        assertTrue(c.expanded.value)
    }

    @Test fun everyOutcomeBecomesAnHonestNotice() = runTest {
        val c = opened(controller())
        host.outcomes["close"] = ControlOutcome.OpenedSystemScreen(SystemScreen.Recents)
        c.perform(EdgeAction.Close, MAPS); runCurrent()
        assertEquals(EdgeNotice.Opened(SystemScreen.Recents), c.notice.value)
        assertFalse(c.expanded.value)

        opened(c)
        host.outcomes["split"] = ControlOutcome.NeedsCapability(Capability.Accessibility)
        c.perform(EdgeAction.Split, CHAT); runCurrent()
        assertEquals(EdgeNotice.Needs(Capability.Accessibility), c.notice.value)
        assertTrue(c.expanded.value)

        host.outcomes["close"] = ControlOutcome.Refused("critical")
        c.perform(EdgeAction.Close, CHAT); runCurrent()
        assertEquals(EdgeNotice.Refused("critical"), c.notice.value)

        host.outcomes["floating"] = ControlOutcome.Failed("boom")
        c.perform(EdgeAction.Floating, CHAT); runCurrent()
        assertEquals(EdgeNotice.Failed(EdgeAction.Floating, "Chat"), c.notice.value)
    }

    @Test fun aWarningFromAndroidTurnsIntoAQuestionAndThenIntoAConfirmedAction() = runTest {
        val c = opened(controller())
        host.outcomes["close"] = ControlOutcome.NeedsConfirmation("system_app")
        c.perform(EdgeAction.Close, CHAT); runCurrent()
        assertEquals(EdgeConfirmation(EdgeAction.Close, CHAT, "Chat", "system_app"), c.confirmation.value)
        host.outcomes.remove("close")
        c.confirm(); runCurrent()
        assertEquals(listOf("close:$CHAT", "close:$CHAT:confirmed"), host.actions)
        assertNull(c.confirmation.value)
    }

    @Test fun aCrashingActionIsReportedAsAFailure() = runTest {
        controller()
        val throwing = object : EdgePanelHost by FakeEdgePanelHost() {
            override fun minimize(): ControlOutcome = throw IllegalStateException("window manager died")
        }
        val c = EdgePanelController(store, throwing, scope!!)
        runCurrent()
        opened(c)
        c.perform(EdgeAction.Minimize, MAPS); runCurrent()
        assertEquals(EdgeNotice.Failed(EdgeAction.Minimize, "Maps"), c.notice.value)
        assertFalse(c.busy.value)
        assertTrue(c.expanded.value, "a failure keeps the panel open")
    }

    @Test fun theNoticeGoesAwayByItself() = runTest {
        val c = opened(controller(FakeEdgePanelHost(floating = false)))
        c.perform(EdgeAction.Floating, CHAT); runCurrent()
        assertNotNull(c.notice.value)
        advanceTimeBy(EdgePanelController.NOTICE_MS - 1); runCurrent()
        assertNotNull(c.notice.value)
        advanceTimeBy(2); runCurrent()
        assertNull(c.notice.value)
    }

    @Test fun thePanelCollapsesWhenLeftAloneButNeverDuringAQuestion() = runTest {
        val c = opened(controller(prefs = EdgePanelPrefs(enabled = true, autoCollapseMs = 5_000)))
        advanceTimeBy(4_000); runCurrent()
        c.touch()
        advanceTimeBy(4_000); runCurrent()
        assertTrue(c.expanded.value, "using the panel postpones the collapse")
        advanceTimeBy(1_100); runCurrent()
        assertFalse(c.expanded.value)

        opened(c)
        c.perform(EdgeAction.ForceStop, CHAT); runCurrent()
        advanceTimeBy(20_000); runCurrent()
        assertTrue(c.expanded.value, "a question is never pulled away from the user")
        assertNotNull(c.confirmation.value)
    }

    @Test fun autoCollapseCanBeTurnedOff() = runTest {
        val c = opened(controller(prefs = EdgePanelPrefs(enabled = true, autoCollapseMs = 0)))
        advanceTimeBy(60_000); runCurrent()
        assertTrue(c.expanded.value)
        c.toggle()
        assertFalse(c.expanded.value)
    }

    @Test fun pinsAreSavedReorderedAndCapped() = runTest {
        val c = opened(controller(prefs = EdgePanelPrefs(enabled = true)))
        c.togglePin(CHAT); runCurrent()
        c.togglePin(MUSIC); runCurrent()
        assertEquals(listOf(CHAT, MUSIC), store.current.edgePanel.pinned)
        assertEquals(listOf(CHAT, MUSIC), c.state.value.pinned.map { it.packageName })
        assertTrue(c.state.value.recents.none { it.packageName == CHAT || it.packageName == MUSIC }, "a pinned app isn't repeated in recents")
        c.movePinned(MUSIC, -1); runCurrent()
        assertEquals(listOf(MUSIC, CHAT), store.current.edgePanel.pinned)
        c.movePinned(MUSIC, -1); runCurrent()
        assertEquals(listOf(MUSIC, CHAT), store.current.edgePanel.pinned, "the first stays first")
        c.togglePin(MUSIC); runCurrent()
        assertEquals(listOf(CHAT), store.current.edgePanel.pinned)

        repeat(15) { c.togglePin("com.example.app$it") }
        runCurrent()
        assertEquals(EdgePanelController.MAX_PINNED, store.current.edgePanel.pinned.size)
        assertEquals("com.example.app14", store.current.edgePanel.pinned.last(), "the oldest pin makes room")
    }

    @Test fun theHandleMovesWithinTheScreenAndRemembersWhereItWasLeft() = runTest {
        val c = controller()
        c.dragHandle(0.01f)
        assertEquals(EdgePanelController.MIN_HANDLE_Y, c.dragY.value)
        c.dragHandle(0.99f)
        assertEquals(EdgePanelController.MAX_HANDLE_Y, c.dragY.value)
        c.dragHandle(0.55f)
        c.endHandleDrag(); runCurrent()
        assertEquals(0.55f, store.current.edgePanel.handleY)
        assertNull(c.dragY.value)
        c.endHandleDrag(); runCurrent()
        assertEquals(0.55f, store.current.edgePanel.handleY, "a release without a drag changes nothing")
    }

    @Test fun launchingClosesThePanelOrSaysItFailed() = runTest {
        val c = opened(controller())
        c.launch(CHAT); runCurrent()
        assertEquals(listOf("launch:$CHAT"), host.actions)
        assertFalse(c.expanded.value)

        opened(c)
        host.launchSucceeds = false
        c.perform(EdgeAction.Open, MUSIC); runCurrent()
        assertEquals(EdgeNotice.Failed(EdgeAction.Open, "Music"), c.notice.value)
        assertTrue(c.expanded.value)
    }

    @Test fun backStepsOutOfTheQuestionThenTheAppPage() = runTest {
        val c = opened(controller())
        c.showApp(CHAT)
        assertEquals(EdgeView.App(CHAT), c.view.value)
        c.perform(EdgeAction.ForceStop, CHAT)
        assertTrue(c.back())
        assertNull(c.confirmation.value)
        assertEquals(EdgeView.App(CHAT), c.view.value)
        assertTrue(c.back())
        assertEquals(EdgeView.Main, c.view.value)
        assertFalse(c.back())
    }

    @Test fun reopeningStartsOnTheMainPage() = runTest {
        val c = opened(controller())
        c.showApp(CHAT)
        c.close()
        opened(c)
        assertEquals(EdgeView.Main, c.view.value)
    }

    @Test fun appInfoTaskManagerAndSettingsOpenAuraOrAndroidAndCloseThePanel() = runTest {
        val c = opened(controller())
        c.perform(EdgeAction.AppInfo, CHAT)
        assertFalse(c.expanded.value)
        opened(c); c.openTaskManager()
        assertFalse(c.expanded.value)
        opened(c); c.openSettings()
        assertEquals(listOf("info:$CHAT", "task_manager", "settings"), host.actions)
    }

    @Test fun labelsComeFromTheCatalogThenTheHostThenThePackageName() = runTest {
        val c = controller()
        assertEquals("Chat", c.labelOf(CHAT))
        assertEquals("com.unknown.thing", c.labelOf("com.unknown.thing"))
    }

    @Test fun aSucceededStopOnTheAppPageReturnsToTheMainPage() = runTest {
        val c = opened(controller())
        c.showApp(CHAT)
        c.perform(EdgeAction.ForceStop, CHAT)
        c.confirm(); runCurrent()
        assertEquals(EdgeView.Main, c.view.value)
        assertIs<EdgeNotice.Done>(c.notice.value)
    }
}
