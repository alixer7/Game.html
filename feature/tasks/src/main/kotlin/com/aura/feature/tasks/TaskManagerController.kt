package com.aura.feature.tasks

import com.aura.core.comms.ContactSearch
import com.aura.core.data.ConfigStore
import com.aura.core.model.config.TaskManagerPrefs
import com.aura.core.model.config.TaskManagerTab
import com.aura.core.monitor.Availability
import com.aura.core.monitor.Bucket
import com.aura.core.monitor.Feature
import com.aura.core.monitor.ForegroundServiceEvents
import com.aura.core.monitor.ProcessCategory
import com.aura.core.monitor.ProcessRow
import com.aura.core.monitor.ProcessSampler
import com.aura.core.monitor.RunningService
import com.aura.core.monitor.Sample
import com.aura.core.monitor.StartupFacts
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.AppDataUsage
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.ScreenTimeReport
import com.aura.core.system.tasks.StartupApp
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/** A device resource with its own Performance page. */
enum class Resource(val key: String, val feature: Feature) {
    Cpu("cpu", Feature.CpuTotal),
    Gpu("gpu", Feature.GpuLoad),
    Memory("memory", Feature.Memory),
    Storage("storage", Feature.StorageCapacity),
    Network("network", Feature.NetworkTotal),
    Battery("battery", Feature.Battery),
    Thermal("thermal", Feature.ThermalStatus),
    ;

    companion object {
        fun of(key: String): Resource? = entries.firstOrNull { it.key == key }
    }
}

sealed interface TaskPage {
    data class ResourceDetail(val resource: Resource) : TaskPage
    data class AppDetail(val packageName: String) : TaskPage
}

enum class ProcessSort { Cpu, Memory, Name }
enum class ProcessFilter { All, Apps, Background, System }
enum class HistoryRange(val days: Int) { Today(1), Week(7) }
enum class ChartRange(val windowMs: Long) { Live(2 * 60_000L), Hour(3_600_000L), Day(86_400_000L) }

/** One line of the Processes list: an app with its processes, or a system process on its own. */
data class AppRow(
    val key: String,
    val packageName: String?,
    val label: String,
    val category: ProcessCategory,
    val processes: List<ProcessRow>,
    val rssBytes: Long,
    val cpuPercent: Float?,
    val userId: Int,
)

data class RecentRow(val packageName: String, val label: String, val lastUsedMs: Long, val inFront: Boolean, val foregroundService: Boolean)

sealed interface ProcessesState {
    data object Loading : ProcessesState

    /** The real process table, through Shizuku or root. */
    data class Live(val rows: List<AppRow>, val processCount: Int, val atMs: Long) : ProcessesState

    /** Without a privileged shell: apps from usage history, and Aura's own memory. */
    data class Recent(val rows: List<RecentRow>, val ownMemoryBytes: Long?) : ProcessesState

    /** Neither usage access nor a privileged shell. */
    data class NoAccess(val ownMemoryBytes: Long?) : ProcessesState
}

data class HistoryRow(val packageName: String, val label: String, val foregroundMs: Long, val opens: Int, val dataBytes: Long?, val mobileBytes: Long?, val lastUsedMs: Long?)

sealed interface HistoryState {
    data object Loading : HistoryState
    data object NoAccess : HistoryState
    data class Ready(val range: HistoryRange, val rows: List<HistoryRow>, val dayTotals: List<Long>, val dayStarts: List<Long>, val dataAvailable: Boolean) : HistoryState {
        val totalForegroundMs: Long get() = rows.sumOf { it.foregroundMs }
        val totalDataBytes: Long get() = rows.sumOf { it.dataBytes ?: 0L }
    }
}

data class StartupRow(val app: StartupApp, val facts: StartupFacts)

sealed interface StartupState {
    data object Loading : StartupState
    data class Ready(val rows: List<StartupRow>, val privileged: Boolean) : StartupState
}

data class ServiceGroup(val packageName: String, val label: String, val services: List<RunningService>, val system: Boolean) {
    val foreground: Int get() = services.count { it.foreground }
}

sealed interface ServicesState {
    data object Loading : ServicesState

    /** Every running service, from the system's own list (Shizuku or root). */
    data class Running(val groups: List<ServiceGroup>, val total: Int) : ServicesState

    /** Foreground services seen in usage history over the last day (no privileged shell). */
    data class FromHistory(val uses: List<ForegroundServiceEvents.Use>) : ServicesState

    data object NoAccess : ServicesState
}

/** One app's screen time, opens and data over today and the last seven days. */
data class AppUsageSummary(val todayMs: Long, val weekMs: Long, val opensWeek: Int, val lastUsedMs: Long?, val dataWeek: Long?, val mobileWeek: Long?)

enum class TaskAction { EndTask, StopBackground, ForceStop, StopService, DisableStartup, EnableStartup, RestrictBackground, AllowBackground }

/** An action that needs the user's go-ahead first; [reason] is the policy key ("force_stop", "system_app", …). */
class Confirmation internal constructor(
    val action: TaskAction,
    val label: String,
    val reason: String,
    internal val key: String,
    internal val run: suspend (Boolean) -> ControlOutcome,
)

sealed interface TaskMessage {
    data class Done(val action: TaskAction, val label: String, val via: Via) : TaskMessage
    data class Opened(val action: TaskAction, val screen: SystemScreen) : TaskMessage
    data class Needs(val capability: Capability) : TaskMessage
    data class Refused(val reason: String) : TaskMessage
    data class Failed(val action: TaskAction, val message: String) : TaskMessage
}

/**
 * State and actions of the Task Manager. Live work (sampling, process polling) runs only while
 * a screen holds [attach]; every action reports what actually happened, including when Android
 * only let Aura open a system screen.
 */
@OptIn(ExperimentalCoroutinesApi::class)
class TaskManagerController(
    private val config: ConfigStore,
    private val host: TaskManagerHost,
    private val scope: CoroutineScope,
    private val clock: () -> Long = System::currentTimeMillis,
) {
    val prefs: StateFlow<TaskManagerPrefs> = config.state.map { it.taskManager }.stateIn(scope, SharingStarted.Eagerly, config.current.taskManager)

    private val _tab = MutableStateFlow(config.current.taskManager.defaultTab)
    val tab: StateFlow<TaskManagerTab> = _tab.asStateFlow()
    private val _pages = MutableStateFlow<List<TaskPage>>(emptyList())
    val pages: StateFlow<List<TaskPage>> = _pages.asStateFlow()

    private val _query = MutableStateFlow("")
    val query: StateFlow<String> = _query.asStateFlow()
    private val _sort = MutableStateFlow(ProcessSort.Cpu)
    val sort: StateFlow<ProcessSort> = _sort.asStateFlow()
    private val _filter = MutableStateFlow(ProcessFilter.All)
    val filter: StateFlow<ProcessFilter> = _filter.asStateFlow()

    private val _processes = MutableStateFlow<ProcessesState>(ProcessesState.Loading)
    val processes: StateFlow<ProcessesState> = _processes.asStateFlow()
    private val _availability = MutableStateFlow<Map<Feature, Availability>>(emptyMap())
    val availability: StateFlow<Map<Feature, Availability>> = _availability.asStateFlow()
    private val _historyRange = MutableStateFlow(HistoryRange.Today)
    val historyRange: StateFlow<HistoryRange> = _historyRange.asStateFlow()
    private val _history = MutableStateFlow<HistoryState>(HistoryState.Loading)
    val history: StateFlow<HistoryState> = _history.asStateFlow()
    private val _startup = MutableStateFlow<StartupState>(StartupState.Loading)
    val startup: StateFlow<StartupState> = _startup.asStateFlow()
    private val _services = MutableStateFlow<ServicesState>(ServicesState.Loading)
    val services: StateFlow<ServicesState> = _services.asStateFlow()
    private val _includeSystem = MutableStateFlow(false)
    val includeSystem: StateFlow<Boolean> = _includeSystem.asStateFlow()

    private val _confirmation = MutableStateFlow<Confirmation?>(null)
    val confirmation: StateFlow<Confirmation?> = _confirmation.asStateFlow()
    private val _busy = MutableStateFlow<Set<String>>(emptySet())
    val busy: StateFlow<Set<String>> = _busy.asStateFlow()
    private val _messages = MutableSharedFlow<TaskMessage>(extraBufferCapacity = 8)
    val messages: SharedFlow<TaskMessage> = _messages.asSharedFlow()

    /** Bumped to make the current tab load again (refresh button, after an action). */
    private val reload = MutableStateFlow(0)
    private var attached = 0
    private var loop: Job? = null
    private var watch: AutoCloseable? = null

    val access get() = host.access
    val snapshot get() = host.snapshot
    val device: DeviceInfo get() = host.device
    val alertLog get() = host.alertLog
    val capabilities get() = host.capabilities

    /** Starts live sampling and polling for as long as the returned handle is open. */
    fun attach(): AutoCloseable {
        attached++
        if (attached == 1) {
            watch = host.watch()
            loop = scope.launch { runLoop() }
        }
        var closed = false
        return AutoCloseable {
            if (!closed) {
                closed = true
                attached--
                if (attached == 0) {
                    watch?.close(); watch = null
                    loop?.cancel(); loop = null
                }
            }
        }
    }

    private suspend fun runLoop() {
        combine(_tab, _pages, reload, _historyRange, _includeSystem) { t, p, _, _, _ -> t to p.lastOrNull() }.collectLatest { (t, page) ->
            refreshAvailability()
            when {
                page is TaskPage.AppDetail || (page == null && t == TaskManagerTab.Processes) -> pollProcesses(page as? TaskPage.AppDetail)
                page is TaskPage.ResourceDetail || t == TaskManagerTab.Performance -> Unit // charts follow the live snapshot
                t == TaskManagerTab.History -> loadHistory()
                t == TaskManagerTab.Startup -> loadStartup()
                t == TaskManagerTab.Services -> loadServices()
                t == TaskManagerTab.Alerts -> Unit
            }
        }
    }

    private suspend fun refreshAvailability() {
        _availability.value = runCatching { host.availability() }.getOrDefault(_availability.value)
    }

    private suspend fun pollProcesses(detail: TaskPage.AppDetail?) {
        while (currentCoroutineContextActive()) {
            val rows = host.processes()
            if (rows != null) {
                val front = setOfNotNull(host.currentApp())
                _processes.value = ProcessesState.Live(buildRows(rows, front), rows.size, clock())
                delay(prefs.value.sampleIntervalMs.coerceIn(1_500, 10_000))
            } else {
                val recent = host.recentApps(RECENT_WINDOW_MS)
                _processes.value = if (recent == null) ProcessesState.NoAccess(host.ownMemoryBytes()) else {
                    val front = host.currentApp()
                    val fgs = host.foregroundServiceUse()?.filter { it.active }?.map { it.packageName }?.toSet().orEmpty()
                    ProcessesState.Recent(
                        recent.map { r -> RecentRow(r.packageName, labelOf(r.packageName), r.lastUsedMs, r.packageName == front, r.packageName in fgs) },
                        host.ownMemoryBytes(),
                    )
                }
                // Usage history changes slowly; the detail page has nothing live to show without a shell.
                delay(if (detail != null) 15_000 else 10_000)
            }
        }
    }

    private suspend fun currentCoroutineContextActive(): Boolean = currentCoroutineContext().isActive

    private fun buildRows(rows: List<ProcessRow>, front: Set<String>): List<AppRow> {
        val installed = host.apps.value.map { it.packageName }.toSet()
        return ProcessSampler.group(rows, front, installed).map { g ->
            val pkg = g.processes.firstNotNullOfOrNull { it.packageName }?.takeIf { it == g.packageName }
            AppRow(
                key = g.packageName,
                packageName = pkg,
                label = if (pkg != null) labelOf(pkg) else g.packageName,
                category = g.category,
                processes = g.processes,
                rssBytes = g.rssBytes,
                cpuPercent = g.cpuPercent,
                userId = g.processes.firstNotNullOfOrNull { p -> p.user?.let { USER.find(it)?.groupValues?.get(1)?.toIntOrNull() } } ?: 0,
            )
        }
    }

    /** Rows after search, filter and sort; grouped by category when the filter is All. */
    fun visibleRows(state: ProcessesState.Live, query: String, filter: ProcessFilter, sort: ProcessSort): List<AppRow> {
        val q = ContactSearch.fold(query.trim())
        val filtered = state.rows.filter { r ->
            val f = when (filter) {
                ProcessFilter.All -> true
                ProcessFilter.Apps -> r.category == ProcessCategory.App
                ProcessFilter.Background -> r.category == ProcessCategory.Background
                ProcessFilter.System -> r.category == ProcessCategory.System
            }
            f && (q.isEmpty() || ContactSearch.fold(r.label).contains(q) || r.key.lowercase().contains(q) || r.processes.any { it.name.lowercase().contains(q) })
        }
        val order = when (sort) {
            ProcessSort.Cpu -> compareByDescending<AppRow> { it.cpuPercent ?: -1f }.thenByDescending { it.rssBytes }
            ProcessSort.Memory -> compareByDescending<AppRow> { it.rssBytes }.thenByDescending { it.cpuPercent ?: -1f }
            ProcessSort.Name -> compareBy<AppRow> { ContactSearch.fold(it.label) }
        }
        return filtered.sortedWith(compareBy<AppRow> { if (filter == ProcessFilter.All) it.category.ordinal else 0 }.then(order))
    }

    fun visibleRecent(state: ProcessesState.Recent, query: String): List<RecentRow> {
        val q = ContactSearch.fold(query.trim())
        return state.rows.filter { q.isEmpty() || ContactSearch.fold(it.label).contains(q) || it.packageName.contains(q) }
    }

    private suspend fun loadHistory() {
        val range = _historyRange.value
        if (_history.value !is HistoryState.Ready || (_history.value as HistoryState.Ready).range != range) _history.value = HistoryState.Loading
        val report = host.screenTime(range.days)
        if (report == null) { _history.value = HistoryState.NoAccess; return }
        val from = report.dayStarts.first()
        val data = host.dataUsage(from, clock())
        _history.value = buildHistory(range, report, data)
    }

    private fun buildHistory(range: HistoryRange, report: ScreenTimeReport, data: List<AppDataUsage>?): HistoryState.Ready {
        val r = report.result
        val installed = host.apps.value.map { it.packageName }.toSet()
        // Data usage is per uid; credit it to the uid's launchable app when there is one.
        val dataByPkg = HashMap<String, Pair<Long, Long>>()
        data?.forEach { u ->
            val pkg = u.packages.firstOrNull { it in installed } ?: u.packages.firstOrNull() ?: return@forEach
            val prev = dataByPkg[pkg] ?: (0L to 0L)
            dataByPkg[pkg] = (prev.first + u.total) to (prev.second + u.mobile)
        }
        val packages = (r.perDay.flatMap { it.keys } + dataByPkg.keys).toSet()
        val rows = packages.map { pkg ->
            HistoryRow(
                packageName = pkg,
                label = labelOf(pkg),
                foregroundMs = r.total(pkg),
                opens = r.opens[pkg] ?: 0,
                dataBytes = dataByPkg[pkg]?.first ?: if (data != null) 0L else null,
                mobileBytes = dataByPkg[pkg]?.second ?: if (data != null) 0L else null,
                lastUsedMs = r.lastUsed[pkg],
            )
        }.filter { it.foregroundMs >= 1_000 || (it.dataBytes ?: 0L) > 0 }
            .sortedWith(compareByDescending<HistoryRow> { it.foregroundMs }.thenByDescending { it.dataBytes ?: 0L })
        return HistoryState.Ready(range, rows, r.dayTotals(), report.dayStarts, data != null)
    }

    private suspend fun loadStartup() {
        if (_startup.value !is StartupState.Ready) _startup.value = StartupState.Loading
        val apps = host.startupApps(_includeSystem.value)
        val privileged = host.access.value != AccessLevel.Standard
        val facts = if (privileged) host.startupFacts(apps.map { it.packageName }) else emptyMap()
        _startup.value = StartupState.Ready(
            apps.map { a ->
                val f = facts[a.packageName]
                StartupRow(a, a.facts.copy(backgroundAllowed = f?.backgroundAllowed, standbyBucket = f?.standbyBucket))
            },
            privileged,
        )
    }

    private suspend fun loadServices() {
        if (_services.value is ServicesState.NoAccess) _services.value = ServicesState.Loading
        val running = host.runningServices()
        if (running != null) {
            val showSystem = _includeSystem.value
            val groups = running.groupBy { it.packageName }.map { (pkg, list) ->
                ServiceGroup(pkg, labelOf(pkg), list.sortedWith(compareByDescending<RunningService> { it.foreground }.thenBy { it.shortName }), host.isSystemApp(pkg))
            }.filter { showSystem || !it.system }
                .sortedWith(compareByDescending<ServiceGroup> { it.foreground }.thenByDescending { it.services.size }.thenBy { it.label.lowercase() })
            _services.value = ServicesState.Running(groups, groups.sumOf { it.services.size })
            return
        }
        val uses = host.foregroundServiceUse()
        _services.value = if (uses == null) ServicesState.NoAccess else ServicesState.FromHistory(uses)
    }

    suspend fun icon(packageName: String, sizePx: Int) = host.icon(packageName, sizePx)

    /** Usage of one app for its detail page; null without usage access. */
    suspend fun appUsage(packageName: String): AppUsageSummary? {
        val report = host.screenTime(7) ?: return null
        val r = report.result
        val data = host.dataUsage(report.dayStarts.first(), clock())
        val mine = data?.filter { packageName in it.packages }
        return AppUsageSummary(
            todayMs = r.perDay.lastOrNull()?.get(packageName) ?: 0L,
            weekMs = r.total(packageName),
            opensWeek = r.opens[packageName] ?: 0,
            lastUsedMs = r.lastUsed[packageName],
            dataWeek = mine?.sumOf { it.total },
            mobileWeek = mine?.sumOf { it.mobile },
        )
    }

    fun labelOf(packageName: String): String =
        host.apps.value.firstOrNull { it.packageName == packageName && it.mainProfile }?.label
            ?: host.apps.value.firstOrNull { it.packageName == packageName }?.label
            ?: host.label(packageName)
            ?: packageName

    /**
     * Opens a part of the Task Manager from a navigation argument: a tab key ("processes",
     * "performance", "history", "startup", "services", "alerts"), "performance:<resource>" or
     * "app:<package>".
     */
    fun handle(argument: String?) {
        if (argument.isNullOrBlank()) return
        val kind = argument.substringBefore(':')
        val value = argument.substringAfter(':', "")
        when (kind) {
            "app" -> if (value.isNotBlank()) { _tab.value = TaskManagerTab.Processes; _pages.value = listOf(TaskPage.AppDetail(value)) }
            "performance" -> {
                _tab.value = TaskManagerTab.Performance
                _pages.value = Resource.of(value)?.let { listOf(TaskPage.ResourceDetail(it)) } ?: emptyList()
            }
            else -> TaskManagerTab.entries.firstOrNull { it.name.equals(kind, ignoreCase = true) }?.let { _tab.value = it; _pages.value = emptyList() }
        }
    }

    fun selectTab(tab: TaskManagerTab) {
        _pages.value = emptyList()
        _tab.value = tab
    }

    fun open(page: TaskPage) { _pages.update { it + page } }

    /** Closes the top page; false when there was none (the caller leaves the Task Manager). */
    fun back(): Boolean {
        if (_pages.value.isEmpty()) return false
        _pages.update { it.dropLast(1) }
        return true
    }

    fun setQuery(q: String) { _query.value = q.take(80) }
    fun setSort(s: ProcessSort) { _sort.value = s }
    fun setFilter(f: ProcessFilter) { _filter.value = f }
    fun setHistoryRange(r: HistoryRange) { _historyRange.value = r }
    fun setIncludeSystem(on: Boolean) { _includeSystem.value = on }
    fun refresh() { reload.update { it + 1 } }

    // Actions -------------------------------------------------------------------------------

    fun endTask(packageName: String) = act(TaskAction.EndTask, "end:$packageName", labelOf(packageName)) { host.endTask(packageName, it) }

    fun stopBackground(packageName: String, userId: Int = 0) =
        act(TaskAction.StopBackground, "bg:$packageName", labelOf(packageName)) { host.stopBackground(packageName, userId, it) }

    fun forceStop(packageName: String, userId: Int = 0) =
        act(TaskAction.ForceStop, "stop:$packageName", labelOf(packageName)) { host.forceStop(packageName, userId, it) }

    fun stopService(service: RunningService) =
        act(TaskAction.StopService, "svc:${service.userId}:${service.component}", service.shortName) { host.stopService(service, it) }

    fun setStartupEnabled(app: StartupApp, enabled: Boolean) =
        act(if (enabled) TaskAction.EnableStartup else TaskAction.DisableStartup, "boot:${app.packageName}", app.label) { host.setStartupEnabled(app, enabled, it) }

    fun setBackgroundAllowed(packageName: String, allowed: Boolean) =
        act(if (allowed) TaskAction.AllowBackground else TaskAction.RestrictBackground, "run:$packageName", labelOf(packageName)) { host.setBackgroundAllowed(packageName, allowed, it) }

    fun openAppInfo(packageName: String) = host.openAppInfo(packageName)
    fun launch(packageName: String) = host.launch(packageName)
    fun request(capability: Capability) = host.request(capability)
    fun openAdvancedAccess() = host.openAdvancedAccess()

    private fun act(action: TaskAction, key: String, label: String, run: suspend (Boolean) -> ControlOutcome) {
        if (key in _busy.value) return
        scope.launch { execute(action, key, label, run, confirmed = false) }
    }

    fun confirm() {
        val c = _confirmation.value ?: return
        _confirmation.value = null
        scope.launch { execute(c.action, c.key, c.label, c.run, confirmed = true) }
    }

    fun dismissConfirmation() { _confirmation.value = null }

    private suspend fun execute(action: TaskAction, key: String, label: String, run: suspend (Boolean) -> ControlOutcome, confirmed: Boolean) {
        _busy.update { it + key }
        val outcome = try { run(confirmed) } catch (e: Exception) { ControlOutcome.Failed(e.message ?: e.javaClass.simpleName) }
        _busy.update { it - key }
        when (outcome) {
            is ControlOutcome.Done -> { _messages.emit(TaskMessage.Done(action, label, outcome.via)); afterChange(action) }
            is ControlOutcome.OpenedSystemScreen -> _messages.emit(TaskMessage.Opened(action, outcome.screen))
            is ControlOutcome.NeedsCapability -> _messages.emit(TaskMessage.Needs(outcome.capability))
            is ControlOutcome.Refused -> _messages.emit(TaskMessage.Refused(outcome.reason))
            is ControlOutcome.NeedsConfirmation -> _confirmation.value = Confirmation(action, label, outcome.reason, key, run)
            is ControlOutcome.Failed -> _messages.emit(TaskMessage.Failed(action, outcome.message))
        }
    }

    private fun afterChange(action: TaskAction) {
        // Lists that changed are read again; the process table refreshes on its own.
        if (action != TaskAction.EndTask) refresh()
    }

    // Charts --------------------------------------------------------------------------------

    /** Values of [metric] over [range] (live samples or minute averages), NaN where nothing was measured. */
    fun series(metric: String, range: ChartRange, points: Int = 120): FloatArray {
        val now = clock()
        return if (range == ChartRange.Live) {
            host.live(metric, range.windowMs).map { it.value }.toFloatArray()
        } else {
            host.history(metric, now - range.windowMs, now, points).map { it?.avg ?: Float.NaN }.toFloatArray()
        }
    }

    /** Minimum, average and maximum of [metric] over [range]; null when nothing was recorded. */
    fun stats(metric: String, range: ChartRange): Triple<Float, Float, Float>? {
        val now = clock()
        if (range == ChartRange.Live) {
            val v = host.live(metric, range.windowMs).map(Sample::value)
            if (v.isEmpty()) return null
            return Triple(v.min(), v.average().toFloat(), v.max())
        }
        val b: List<Bucket> = host.history(metric, now - range.windowMs, now, 60).filterNotNull()
        if (b.isEmpty()) return null
        return Triple(b.minOf { it.min }, (b.sumOf { it.avg.toDouble() * it.count } / b.sumOf { it.count }.coerceAtLeast(1)).toFloat(), b.maxOf { it.max })
    }

    fun appSeries(metric: String, windowMs: Long = 10 * 60_000L): FloatArray = host.appHistory(metric, windowMs).map { it.value }.toFloatArray()

    // Alerts --------------------------------------------------------------------------------

    fun updatePrefs(transform: (TaskManagerPrefs) -> TaskManagerPrefs) = config.update { it.copy(taskManager = transform(it.taskManager)) }

    fun clearAlertLog() = host.clearAlertLog()

    private companion object {
        const val RECENT_WINDOW_MS = 3 * 3_600_000L
        val USER = Regex("^u(\\d+)_")
    }
}
