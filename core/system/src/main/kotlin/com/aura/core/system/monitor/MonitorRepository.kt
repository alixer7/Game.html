package com.aura.core.system.monitor

import android.content.Context
import android.os.PowerManager
import android.util.AtomicFile
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.TaskManagerPrefs
import com.aura.core.monitor.AlertEngine
import com.aura.core.monitor.AlertEvent
import com.aura.core.monitor.AlertRules
import com.aura.core.monitor.KernelProbe
import com.aura.core.monitor.MetricStore
import com.aura.core.monitor.MonitorEngine
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.ProcessRow
import com.aura.core.monitor.ProcessSampler
import com.aura.core.monitor.SamplingContext
import com.aura.core.monitor.SamplingPolicy
import com.aura.core.monitor.SamplingProfile
import com.aura.core.system.device.DeviceState
import com.aura.core.system.privileged.PrivilegedShell
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

/** Who currently needs live measurements; sampling stops when nobody does. */
enum class MonitorDemand { TaskManager, LiveWidgets, Assistant }

/**
 * Live device measurements for the Task Manager, living widgets and Luma's warnings. Sampling runs
 * only while something visible asks for it and the screen is on (see [SamplingPolicy]); history is
 * kept on disk so graphs survive restarts.
 */
@OptIn(ExperimentalCoroutinesApi::class)
class MonitorRepository(
    context: Context,
    private val scope: CoroutineScope,
    private val device: DeviceState,
    private val privileged: StateFlow<PrivilegedShell?>,
    private val prefs: StateFlow<TaskManagerPrefs>,
    private val profile: StateFlow<PerformanceProfile>,
) {
    private val historyFile = AtomicFile(File(context.filesDir, "monitor/history.aurm"))
    val store = MetricStore(retentionHours = prefs.value.historyRetentionHours)
    private val alertEngine = AlertEngine(rules(prefs.value))
    val engine = MonitorEngine(KernelProbe(DirectKernelReader()), AndroidPlatformProbe(context), store, alertEngine)
    private var processSampler: ProcessSampler? = null

    private val _snapshot = MutableStateFlow<PerformanceSnapshot?>(null)
    val snapshot: StateFlow<PerformanceSnapshot?> = _snapshot.asStateFlow()
    private val _alerts = MutableSharedFlow<AlertEvent>(extraBufferCapacity = 16)
    val alerts: SharedFlow<AlertEvent> = _alerts.asSharedFlow()
    private val demands = MutableStateFlow<Map<MonitorDemand, Int>>(emptyMap())
    private val _launcherVisible = MutableStateFlow(false)
    private var started = false
    private var lastPersist = 0L

    /** Registers a consumer; close the handle when it is no longer visible. */
    fun demand(kind: MonitorDemand): AutoCloseable {
        demands.update { it + (kind to (it[kind] ?: 0) + 1) }
        var closed = false
        return AutoCloseable {
            if (!closed) { closed = true; demands.update { m -> val n = (m[kind] ?: 1) - 1; if (n <= 0) m - kind else m + (kind to n) } }
        }
    }

    fun setLauncherVisible(visible: Boolean) { _launcherVisible.value = visible }

    fun start() {
        if (started) return
        started = true
        scope.launch(Dispatchers.IO) { restoreHistory() }
        scope.launch {
            privileged.collect { shell ->
                engine.setPrivileged(shell?.let { KernelProbe(ShellKernelReader(it)) })
                processSampler = shell?.let { ProcessSampler(ShellKernelReader(it)) }
            }
        }
        scope.launch { prefs.collect { alertEngine.update(rules(it)) } }
        scope.launch {
            combine(demands, device.screenOn, device.powerSave, device.thermalStatus, _launcherVisible) { d, screen, save, thermal, visible ->
                SamplingPolicy.intervalMs(
                    SamplingContext(
                        screenOn = screen,
                        launcherVisible = visible || d.containsKey(MonitorDemand.Assistant),
                        taskManagerVisible = d.containsKey(MonitorDemand.TaskManager),
                        liveWidgetsVisible = d.containsKey(MonitorDemand.LiveWidgets) || d.containsKey(MonitorDemand.Assistant),
                        backgroundSampling = prefs.value.backgroundSampling,
                        profile = when (profile.value) {
                            PerformanceProfile.Economy -> SamplingProfile.Economy
                            PerformanceProfile.Balanced -> SamplingProfile.Balanced
                            PerformanceProfile.Ultra -> SamplingProfile.Ultra
                        },
                        powerSave = save,
                        thermalSevere = thermal >= PowerManager.THERMAL_STATUS_SEVERE,
                    ),
                    prefs.value.sampleIntervalMs,
                )
            }.distinctUntilChanged().collectLatest { interval ->
                if (interval == null) {
                    withContext(Dispatchers.IO) { engine.pause(); persistHistory() }
                    return@collectLatest
                }
                while (isActive) {
                    val snap = withContext(Dispatchers.IO) { runCatching { engine.sample() }.getOrNull() }
                    if (snap != null) {
                        _snapshot.value = snap
                        snap.alerts.forEach { _alerts.tryEmit(it) }
                        if (snap.atMs - lastPersist > PERSIST_EVERY_MS) withContext(Dispatchers.IO) { persistHistory() }
                    }
                    delay(interval)
                }
            }
        }
    }

    /** One process list sample through the privileged shell, or null when none is available. */
    suspend fun processes(): List<ProcessRow>? = withContext(Dispatchers.IO) { processSampler?.sample() }

    /** Takes a sample now even when nothing is visible (used for on-demand assistant answers). */
    suspend fun sampleNow(): PerformanceSnapshot? = withContext(Dispatchers.IO) {
        runCatching { engine.sample() }.getOrNull()?.also { _snapshot.value = it }
    }

    private fun rules(p: TaskManagerPrefs) =
        if (p.alertsEnabled) AlertRules.defaults(p.cpuAlertPercent, p.memoryAlertPercent, p.temperatureAlertC) else emptyList()

    private fun restoreHistory() {
        val keepAfter = System.currentTimeMillis() - prefs.value.historyRetentionHours * 3_600_000L
        runCatching { historyFile.openRead().use { store.read(it, keepAfter) } }
    }

    private fun persistHistory() {
        lastPersist = System.currentTimeMillis()
        historyFile.baseFile.parentFile?.mkdirs()
        val out = runCatching { historyFile.startWrite() }.getOrNull() ?: return
        try {
            store.write(out)
            historyFile.finishWrite(out)
        } catch (_: Exception) {
            historyFile.failWrite(out)
        }
    }

    private companion object {
        const val PERSIST_EVERY_MS = 5 * 60_000L
    }
}
