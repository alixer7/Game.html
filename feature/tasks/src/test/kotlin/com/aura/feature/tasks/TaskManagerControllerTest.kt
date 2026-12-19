package com.aura.feature.tasks

import com.aura.core.data.ConfigStore
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.TaskManagerTab
import com.aura.core.monitor.ProcessCategory
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.CHAT
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.CLOCK
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.MAPS
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.MUSIC
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.PHONE
import com.aura.feature.tasks.FakeTaskManagerHost.Companion.QURAN
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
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
class TaskManagerControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private var scope: CoroutineScope? = null
    private var handle: AutoCloseable? = null
    @After fun tearDown() { handle?.close(); scope?.cancel() }

    private lateinit var host: FakeTaskManagerHost

    private fun TestScope.controller(host: FakeTaskManagerHost = FakeTaskManagerHost(), config: AuraConfig = AuraConfig()): TaskManagerController {
        this@TaskManagerControllerTest.host = host
        val dispatcher = StandardTestDispatcher(testScheduler)
        // A child of backgroundScope: runTest cancels it before draining the scheduler, so the
        // controller's endless polling loop cannot keep the test running.
        val s = CoroutineScope(backgroundScope.coroutineContext + SupervisorJob(backgroundScope.coroutineContext[Job]) + dispatcher).also { scope = it }
        val store = ConfigStore(tmp.newFolder(), s, io = dispatcher, clock = { host.now }, defaults = { config })
        return TaskManagerController(store, host, s, clock = { host.now })
    }

    private fun TestScope.events(c: TaskManagerController): MutableList<TaskMessage> {
        val list = mutableListOf<TaskMessage>()
        scope!!.launch { c.messages.collect { list += it } }
        runCurrent()
        return list
    }

    private fun TestScope.attach(c: TaskManagerController) { handle = c.attach(); runCurrent() }

    @Test fun theProcessTableGroupsAppsAndSystemProcesses() = runTest {
        val c = controller()
        attach(c)
        val live = assertIs<ProcessesState.Live>(c.processes.value)
        assertEquals(10, live.processCount)

        val all = c.visibleRows(live, "", ProcessFilter.All, ProcessSort.Cpu)
        assertEquals(listOf(ProcessCategory.App), all.takeWhile { it.category == ProcessCategory.App }.map { it.category }.distinct())
        val maps = all.first()
        assertEquals(MAPS, maps.packageName, "the app in front comes first")
        assertEquals(2, maps.processes.size, "an app's processes are grouped")
        assertEquals((412L + 64) * 1_048_576, maps.rssBytes)
        assertEquals(ProcessCategory.System, all.last().category)
        assertNull(all.first { it.key == "system_server" }.packageName, "a system process has no app to open")
        assertEquals(listOf(ProcessCategory.App, ProcessCategory.Background, ProcessCategory.System), all.map { it.category }.distinct())

        val byMemory = c.visibleRows(live, "", ProcessFilter.Background, ProcessSort.Memory).map { it.label }
        assertEquals(listOf("System UI", "Chat", "Music", "قارئ القرآن"), byMemory)
        assertEquals(listOf("Chat"), c.visibleRows(live, "push", ProcessFilter.All, ProcessSort.Cpu).map { it.label }, "process names are searched too")
        assertEquals(listOf(QURAN), c.visibleRows(live, "القران", ProcessFilter.All, ProcessSort.Name).map { it.key }, "Arabic search ignores hamza and diacritics")
    }

    @Test fun withoutAShellRecentAppsComeFromUsageHistory() = runTest {
        val c = controller(FakeTaskManagerHost(access = AccessLevel.Standard))
        attach(c)
        val recent = assertIs<ProcessesState.Recent>(c.processes.value)
        assertEquals(listOf(MAPS, CHAT, MUSIC, FakeTaskManagerHost.NOTES), recent.rows.map { it.packageName })
        assertTrue(recent.rows.first().inFront)
        assertTrue(recent.rows.first { it.packageName == MUSIC }.foregroundService, "music runs a foreground service")
        assertEquals(182L * 1_048_576, recent.ownMemoryBytes)
        assertEquals(listOf(CHAT), c.visibleRecent(recent, "cha").map { it.packageName })
    }

    @Test fun withNeitherAccessNothingIsInvented() = runTest {
        val c = controller(FakeTaskManagerHost(access = AccessLevel.Standard, usageAccess = false))
        attach(c)
        val none = assertIs<ProcessesState.NoAccess>(c.processes.value)
        assertEquals(182L * 1_048_576, none.ownMemoryBytes, "only Aura's own memory is shown")
    }

    @Test fun pollingRunsOnlyWhileAttached() = runTest {
        val c = controller()
        attach(c)
        assertEquals(1, host.watching, "live sampling is requested while the Task Manager is open")
        advanceTimeBy(4_600); runCurrent()
        val calls = host.processCalls
        assertTrue(calls >= 3, "the table refreshes on its own ($calls)")
        handle!!.close(); handle = null
        runCurrent()
        assertEquals(0, host.watching)
        advanceTimeBy(30_000); runCurrent()
        assertEquals(calls, host.processCalls, "nothing polls once the screen is gone")
    }

    @Test fun forceStopAsksFirstAndRunsOnlyAfterConfirming() = runTest {
        val c = controller()
        val events = events(c)
        c.forceStop(MAPS); runCurrent()
        val pending = assertNotNull(c.confirmation.value)
        assertEquals(TaskAction.ForceStop, pending.action)
        assertEquals("force_stop", pending.reason)
        assertEquals("Maps", pending.label)
        assertTrue(host.actions.isEmpty(), "nothing happens before the user agrees")

        c.confirm(); runCurrent()
        assertNull(c.confirmation.value)
        assertEquals(listOf("stop:$MAPS:confirmed"), host.actions)
        assertEquals(TaskMessage.Done(TaskAction.ForceStop, "Maps", Via.Shizuku), events.last())

        c.forceStop(CHAT); runCurrent()
        c.dismissConfirmation(); runCurrent()
        assertEquals(1, host.actions.size, "a dismissed confirmation does nothing")
    }

    @Test fun endTaskSaysWhichScreenItOpened() = runTest {
        val c = controller()
        val events = events(c)
        c.endTask(MAPS); runCurrent()
        assertEquals(TaskMessage.Opened(TaskAction.EndTask, SystemScreen.Recents), events.single())
    }

    @Test fun argumentsOpenTabsAndPages() = runTest {
        val c = controller()
        c.handle("performance:battery")
        assertEquals(TaskManagerTab.Performance, c.tab.value)
        assertEquals(listOf<TaskPage>(TaskPage.ResourceDetail(Resource.Battery)), c.pages.value)
        c.handle("app:$CHAT")
        assertEquals(TaskManagerTab.Processes, c.tab.value)
        assertEquals(listOf<TaskPage>(TaskPage.AppDetail(CHAT)), c.pages.value)
        assertTrue(c.back())
        assertFalse(c.back(), "with no page left the caller leaves the Task Manager")
        c.handle("startup")
        assertEquals(TaskManagerTab.Startup, c.tab.value)
        c.handle("nonsense")
        assertEquals(TaskManagerTab.Startup, c.tab.value, "unknown arguments are ignored")
    }

    @Test fun historyCombinesScreenTimeAndDataPerApp() = runTest {
        val c = controller()
        c.selectTab(TaskManagerTab.History)
        attach(c)
        val today = assertIs<HistoryState.Ready>(c.history.value)
        assertEquals(HistoryRange.Today, today.range)
        assertEquals(CHAT, today.rows.first().packageName, "the most used app comes first")
        val maps = today.rows.first { it.packageName == MAPS }
        assertEquals(292_000_000L, maps.dataBytes)
        assertEquals(100_000_000L, maps.mobileBytes)
        assertEquals(9, maps.opens)

        c.setHistoryRange(HistoryRange.Week); runCurrent()
        val week = assertIs<HistoryState.Ready>(c.history.value)
        assertEquals(7, week.dayTotals.size)
        assertEquals(week.rows.sumOf { it.foregroundMs }, week.dayTotals.sum())
    }

    @Test fun historyWithoutUsageAccessSaysSo() = runTest {
        val c = controller(FakeTaskManagerHost(usageAccess = false))
        c.selectTab(TaskManagerTab.History)
        attach(c)
        assertEquals(HistoryState.NoAccess, c.history.value)
    }

    @Test fun startupShowsWhatTheShellReportsAndTogglesBootReceivers() = runTest {
        val c = controller()
        c.selectTab(TaskManagerTab.Startup)
        attach(c)
        val s = assertIs<StartupState.Ready>(c.startup.value)
        assertTrue(s.privileged)
        assertEquals(listOf(CHAT, MUSIC, MAPS), s.rows.map { it.app.packageName })
        val music = s.rows.first { it.app.packageName == MUSIC }.facts
        assertEquals(false, music.backgroundAllowed)
        assertTrue(music.restricted)
        assertFalse(music.startsAtBoot, "a restricted app can't start at boot")
        assertFalse(s.rows.first { it.app.packageName == MAPS }.facts.startsAtBoot)

        c.setIncludeSystem(true); runCurrent()
        assertTrue(assertIs<StartupState.Ready>(c.startup.value).rows.any { it.app.packageName == CLOCK })

        c.setStartupEnabled(s.rows.first().app, false); runCurrent()
        assertEquals("boot:$CHAT:false", host.actions.last())
    }

    @Test fun servicesHideSystemAppsUnlessAskedAndProtectThem() = runTest {
        val c = controller()
        c.selectTab(TaskManagerTab.Services)
        attach(c)
        val running = assertIs<ServicesState.Running>(c.services.value)
        assertEquals(listOf(MAPS, MUSIC, CHAT), running.groups.map { it.packageName }, "apps with foreground services first")
        assertTrue(running.groups.none { it.packageName == PHONE })
        assertEquals(4, running.total)
        assertEquals(1, running.groups.first { it.packageName == CHAT }.services.count { !it.foreground && it.startRequested })

        c.setIncludeSystem(true); runCurrent()
        val all = assertIs<ServicesState.Running>(c.services.value)
        val phone = all.groups.first { it.packageName == PHONE }
        assertTrue(phone.system)
        c.stopService(phone.services.single()); runCurrent()
        assertEquals("system_app", c.confirmation.value?.reason, "a system service needs confirmation")
        c.confirm(); runCurrent()
        assertTrue(host.actions.last().endsWith(":confirmed"))
    }

    @Test fun servicesFallBackToForegroundUsageWithoutAShell() = runTest {
        val c = controller(FakeTaskManagerHost(access = AccessLevel.Standard))
        c.selectTab(TaskManagerTab.Services)
        attach(c)
        val history = assertIs<ServicesState.FromHistory>(c.services.value)
        assertTrue(history.uses.first { it.packageName == MUSIC }.active)
    }

    @Test fun appUsageSumsTheLastWeek() = runTest {
        val c = controller()
        val u = assertNotNull(c.appUsage(MAPS))
        assertEquals(292_000_000L, u.dataWeek)
        assertEquals(100_000_000L, u.mobileWeek)
        assertEquals(63, u.opensWeek)
        assertTrue(u.weekMs > u.todayMs && u.todayMs > 0)
        assertNull(controller(FakeTaskManagerHost(usageAccess = false)).appUsage(MAPS))
    }

    @Test fun chartsReadLiveSamplesAndMinuteHistory() = runTest {
        val c = controller()
        assertEquals(120, c.series(com.aura.core.monitor.Metrics.CPU_TOTAL, ChartRange.Live).size)
        val hour = c.series(com.aura.core.monitor.Metrics.CPU_TOTAL, ChartRange.Hour)
        assertTrue(hour.first().isNaN(), "minutes Aura did not measure stay empty")
        assertFalse(hour.last().isNaN())
        val (min, avg, max) = assertNotNull(c.stats(com.aura.core.monitor.Metrics.CPU_TOTAL, ChartRange.Live))
        assertTrue(min <= avg && avg <= max)
    }

    @Test fun alertSettingsAreSavedAndTheLogCanBeCleared() = runTest {
        val c = controller()
        c.updatePrefs { it.copy(cpuAlertPercent = 80, backgroundSampling = true) }
        runCurrent()
        assertEquals(80, c.prefs.value.cpuAlertPercent)
        assertTrue(c.prefs.value.backgroundSampling)
        c.clearAlertLog()
        assertTrue(c.alertLog.value.isEmpty())
    }
}
