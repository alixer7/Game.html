package com.aura.feature.edge

import com.aura.core.data.ConfigStore
import com.aura.core.model.config.EdgePanelPrefs
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

/** An app as the panel shows it. */
data class EdgeApp(
    val packageName: String,
    val label: String,
    val pinned: Boolean,
    /** The app in front right now. */
    val active: Boolean,
    /** Has a task (privileged shell) or is the app in front. */
    val running: Boolean,
)

/** How much the panel can know about recent apps. */
enum class RecentsAccess { Tasks, Usage, None }

data class EdgeState(
    /** The app the window controls act on; null on Aura's home or when Android doesn't say. */
    val current: EdgeApp? = null,
    val pinned: List<EdgeApp> = emptyList(),
    val recents: List<EdgeApp> = emptyList(),
    val recentsAccess: RecentsAccess = RecentsAccess.None,
    val loaded: Boolean = false,
)

sealed interface EdgeView {
    data object Main : EdgeView
    data class App(val packageName: String) : EdgeView
}

enum class EdgeAction { Open, Close, Floating, Split, Minimize, StopBackground, ForceStop, AppInfo }

data class EdgeConfirmation(val action: EdgeAction, val packageName: String, val label: String, val reason: String?)

/** A short result line at the bottom of the panel. */
sealed interface EdgeNotice {
    data class Done(val action: EdgeAction, val label: String, val via: Via) : EdgeNotice
    data class Opened(val screen: SystemScreen) : EdgeNotice
    data class Needs(val capability: Capability) : EdgeNotice
    data class Refused(val reason: String) : EdgeNotice
    data class Failed(val action: EdgeAction, val label: String) : EdgeNotice
    data object NoFloating : EdgeNotice
}

/**
 * The edge panel: which apps it shows (pinned, the app in front, recent and running ones), whether
 * it is open, and the actions on an app. Stopping actions that lose work (stop background, force
 * stop) always ask first; anything Android only allows elsewhere opens the right system screen
 * and says so. Nothing is simulated: without the access an action needs, the panel tells the user.
 */
class EdgePanelController(
    private val config: ConfigStore,
    private val host: EdgePanelHost,
    private val scope: CoroutineScope,
) {
    val prefs: StateFlow<EdgePanelPrefs> = config.state.map { it.edgePanel }.stateIn(scope, SharingStarted.Eagerly, config.current.edgePanel)

    private val _expanded = MutableStateFlow(false)
    val expanded: StateFlow<Boolean> = _expanded.asStateFlow()
    private val _state = MutableStateFlow(EdgeState())
    val state: StateFlow<EdgeState> = _state.asStateFlow()
    private val _view = MutableStateFlow<EdgeView>(EdgeView.Main)
    val view: StateFlow<EdgeView> = _view.asStateFlow()
    private val _confirmation = MutableStateFlow<EdgeConfirmation?>(null)
    val confirmation: StateFlow<EdgeConfirmation?> = _confirmation.asStateFlow()
    private val _notice = MutableStateFlow<EdgeNotice?>(null)
    val notice: StateFlow<EdgeNotice?> = _notice.asStateFlow()
    private val _busy = MutableStateFlow(false)
    val busy: StateFlow<Boolean> = _busy.asStateFlow()

    /** The handle's centre while it is being dragged (fraction of screen height); null otherwise. */
    private val _dragY = MutableStateFlow<Float?>(null)
    val dragY: StateFlow<Float?> = _dragY.asStateFlow()

    private var collapseJob: Job? = null
    private var noticeJob: Job? = null
    private var loadJob: Job? = null

    fun open() {
        if (_expanded.value) return
        _view.value = EdgeView.Main
        _confirmation.value = null
        _expanded.value = true
        refresh()
        touch()
    }

    fun close() {
        collapseJob?.cancel()
        _expanded.value = false
        _confirmation.value = null
    }

    fun toggle() = if (_expanded.value) close() else open()

    /** Any use of the panel postpones the automatic collapse. */
    fun touch() {
        collapseJob?.cancel()
        val ms = prefs.value.autoCollapseMs
        if (ms <= 0 || !_expanded.value) return
        collapseJob = scope.launch {
            delay(ms)
            // Never pull a question away from the user.
            if (_confirmation.value == null && !_busy.value) close()
        }
    }

    fun refresh() {
        loadJob?.cancel()
        loadJob = scope.launch { load() }
    }

    private suspend fun load() {
        val p = prefs.value
        val own = host.ownPackage
        val installed = host.apps.value.mapTo(HashSet()) { it.packageName }
        val current = host.currentApp()?.takeIf { it != own && it in installed }
        val running = host.runningTasks()
        val recent = if (p.showRecents) host.recentApps(p.recentsCount + p.pinned.size + 2) else emptyList()
        val access = when {
            running != null -> RecentsAccess.Tasks
            recent != null -> RecentsAccess.Usage
            else -> RecentsAccess.None
        }
        fun app(pkg: String) = EdgeApp(
            packageName = pkg,
            label = labelOf(pkg),
            pinned = pkg in p.pinned,
            active = pkg == current,
            running = pkg == current || running?.contains(pkg) == true,
        )
        val pinned = p.pinned.filter { it in installed }.map(::app)
        // Most recently used first, then any other running task; never Aura, a pinned app or the app in front.
        val order = LinkedHashSet<String>()
        recent?.forEach { order += it }
        running?.let { r -> order.addAll(r.sortedBy { recent?.indexOf(it)?.takeIf { i -> i >= 0 } ?: Int.MAX_VALUE }) }
        val recents = order.asSequence()
            .filter { it != own && it in installed && it !in p.pinned && it != current }
            .take(p.recentsCount.coerceIn(0, 12))
            .map(::app)
            .toList()
        _state.value = EdgeState(current?.let(::app), pinned, if (p.showRecents) recents else emptyList(), access, loaded = true)
    }

    fun labelOf(packageName: String): String =
        host.apps.value.firstOrNull { it.packageName == packageName && it.mainProfile }?.label
            ?: host.apps.value.firstOrNull { it.packageName == packageName }?.label
            ?: host.label(packageName)
            ?: packageName

    suspend fun icon(packageName: String, sizePx: Int) = host.icon(packageName, sizePx)

    fun showApp(packageName: String) {
        _confirmation.value = null
        _view.value = EdgeView.App(packageName)
        touch()
    }

    /** Back inside the panel: a question first, then the app page; returns false at the top. */
    fun back(): Boolean {
        touch()
        return when {
            _confirmation.value != null -> { _confirmation.value = null; true }
            _view.value != EdgeView.Main -> { _view.value = EdgeView.Main; true }
            else -> false
        }
    }

    fun launch(packageName: String, source: LaunchSource? = null) {
        if (host.launch(packageName, source)) close() else notify(EdgeNotice.Failed(EdgeAction.Open, labelOf(packageName)))
    }

    /** Runs [action] on [packageName]; actions that lose work ask first. */
    fun perform(action: EdgeAction, packageName: String) {
        touch()
        when (action) {
            EdgeAction.Open -> launch(packageName)
            EdgeAction.AppInfo -> { host.openAppInfo(packageName); close() }
            EdgeAction.StopBackground, EdgeAction.ForceStop ->
                _confirmation.value = EdgeConfirmation(action, packageName, labelOf(packageName), if (action == EdgeAction.ForceStop) "force_stop" else null)
            else -> run(action, packageName, confirmed = false)
        }
    }

    fun confirm() {
        val c = _confirmation.value ?: return
        _confirmation.value = null
        run(c.action, c.packageName, confirmed = true)
    }

    fun dismissConfirmation() {
        _confirmation.value = null
        touch()
    }

    private fun run(action: EdgeAction, packageName: String, confirmed: Boolean) {
        if (_busy.value) return
        val label = labelOf(packageName)
        if (action == EdgeAction.Floating && !host.floatingSupported) {
            // Android ignores floating bounds on phones without freeform windows; say so instead of pretending.
            notify(EdgeNotice.NoFloating)
            return
        }
        scope.launch {
            _busy.value = true
            val outcome = try {
                when (action) {
                    EdgeAction.Close -> host.closeTask(packageName, confirmed)
                    EdgeAction.Floating -> host.openFloating(packageName)
                    EdgeAction.Split -> host.openSplit(packageName)
                    EdgeAction.Minimize -> host.minimize()
                    EdgeAction.StopBackground -> host.stopBackground(packageName, confirmed)
                    EdgeAction.ForceStop -> host.forceStop(packageName, confirmed)
                    EdgeAction.Open, EdgeAction.AppInfo -> error("handled in perform")
                }
            } catch (e: Exception) {
                ControlOutcome.Failed(e.message ?: e.javaClass.simpleName)
            } finally {
                _busy.value = false
            }
            when (outcome) {
                is ControlOutcome.Done -> {
                    // Actions that change what is on screen fold the panel away; stops refresh the lists.
                    if (action in leavesPanel) close() else { _view.value = EdgeView.Main; refresh() }
                    notify(EdgeNotice.Done(action, label, outcome.via))
                }
                is ControlOutcome.OpenedSystemScreen -> { close(); notify(EdgeNotice.Opened(outcome.screen)) }
                is ControlOutcome.NeedsCapability -> notify(EdgeNotice.Needs(outcome.capability))
                is ControlOutcome.NeedsConfirmation -> _confirmation.value = EdgeConfirmation(action, packageName, label, outcome.reason)
                is ControlOutcome.Refused -> notify(EdgeNotice.Refused(outcome.reason))
                is ControlOutcome.Failed -> notify(EdgeNotice.Failed(action, label))
            }
        }
    }

    private fun notify(notice: EdgeNotice) {
        noticeJob?.cancel()
        _notice.value = notice
        noticeJob = scope.launch { delay(NOTICE_MS); _notice.value = null }
    }

    fun dismissNotice() {
        noticeJob?.cancel()
        _notice.value = null
    }

    fun isPinned(packageName: String) = packageName in prefs.value.pinned

    fun togglePin(packageName: String) {
        touch()
        config.update { c ->
            val pinned = c.edgePanel.pinned
            val next = if (packageName in pinned) pinned - packageName else (pinned + packageName).takeLast(MAX_PINNED)
            c.copy(edgePanel = c.edgePanel.copy(pinned = next))
        }
        refresh()
    }

    /** Moves a pinned app one place up (-1) or down (+1). */
    fun movePinned(packageName: String, delta: Int) {
        config.update { c ->
            val list = c.edgePanel.pinned.toMutableList()
            val i = list.indexOf(packageName)
            val j = (i + delta).coerceIn(0, list.lastIndex)
            if (i < 0 || i == j) return@update c
            list.add(j, list.removeAt(i))
            c.copy(edgePanel = c.edgePanel.copy(pinned = list))
        }
        refresh()
    }

    /** The user is dragging the handle; [fraction] is its centre as a share of screen height. */
    fun dragHandle(fraction: Float) {
        _dragY.value = fraction.coerceIn(MIN_HANDLE_Y, MAX_HANDLE_Y)
    }

    fun endHandleDrag() {
        val y = _dragY.value ?: return
        config.update { it.copy(edgePanel = it.edgePanel.copy(handleY = y)) }
        _dragY.value = null
    }

    fun openTaskManager() { close(); host.openTaskManager() }
    fun openSettings() { close(); host.openSettings() }
    fun requestCapability(capability: Capability) { close(); host.requestCapability(capability) }

    companion object {
        const val NOTICE_MS = 3_500L
        const val MAX_PINNED = 12
        const val MIN_HANDLE_Y = 0.08f
        const val MAX_HANDLE_Y = 0.92f
        private val leavesPanel = setOf(EdgeAction.Close, EdgeAction.Floating, EdgeAction.Split, EdgeAction.Minimize)
    }
}
