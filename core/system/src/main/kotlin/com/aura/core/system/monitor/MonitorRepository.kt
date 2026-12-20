package com.aura.core.system.monitor

import android.content.Context
import android.os.PowerManager
import android.util.AtomicFile
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.TaskManagerPrefs
import com.aura.core.monitor.AlertEngine
import com.aura.core.monitor.AlertEvent
import com.aura.core.monitor.AlertRules
import com.aura.core.monitor.Availability
import com.aura.core.monitor.CapabilityMatrix
import com.aura.core.monitor.Feature
import com.aura.core.monitor.ProbeResult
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

/** An alert as it was raised or cleared, kept for the Task Manager's Alerts page. */
private class Signals(val demands: Map<MonitorDemand, Int>, val screenOn: Boolean, val powerSave: Boolean, val thermal: Int, val launcherVisible: Boolean)

data class AlertRecord(val atMs: Long, val ruleId: String, val metric: String, val value: Float, val threshold: Float, val raised: Boolean)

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
    private val alertFile = AtomicFile(File(context.filesDir, "monitor/alerts.tsv"))
    val store = MetricStore(retentionHours = prefs.value.historyRetentionHours)

    /**
     * Per-app memory (MB) and CPU (%) recorded from process samples while the Task Manager shows
     * them (`app.rss.<package>`, `app.cpu.<package>`); in memory only, six hours at most.
     */
    val appStore = MetricStore(liveCapacity = 120, retentionHours = 6, minuteMs = 120_000)
    private var processesWork: Boolean? = null
    private val _alertLog = MutableStateFlow<List<AlertRecord>>(emptyList())
    /** Newest first, at most [ALERT_LOG_SIZE]; survives restarts. */
    val alertLog: StateFlow<List<AlertRecord>> = _alertLog.asStateFlow()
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

    /** Starts restoring and sampling; call once the configuration has loaded, so retention and alert limits are the user's. */
    fun start() {
        if (started) return
        started = true
        store.setRetention(prefs.value.historyRetentionHours)
        scope.launch(Dispatchers.IO) { restoreHistory(); restoreAlerts() }
        scope.launch {
            privileged.collect { shell ->
                engine.setPrivileged(shell?.let { KernelProbe(ShellKernelReader(it)) })
                processSampler = shell?.let { ProcessSampler(ShellKernelReader(it)) }
            }
        }
        scope.launch {
            prefs.collect { p ->
                alertEngine.update(rules(p))
                store.setRetention(p.historyRetentionHours)
                store.prune(System.currentTimeMillis() - p.historyRetentionHours * 3_600_000L)
            }
        }
        scope.launch {
            val signals = combine(demands, device.screenOn, device.powerSave, device.thermalStatus, _launcherVisible) { d, screen, save, thermal, visible ->
                Signals(d, screen, save, thermal, visible)
            }
            // The user's interval, background-sampling choice and profile apply as soon as they change.
            combine(signals, prefs, profile) { sig, p, prof ->
                SamplingPolicy.intervalMs(
                    SamplingContext(
                        screenOn = sig.screenOn,
                        launcherVisible = sig.launcherVisible || sig.demands.containsKey(MonitorDemand.Assistant),
                        taskManagerVisible = sig.demands.containsKey(MonitorDemand.TaskManager),
                        liveWidgetsVisible = sig.demands.containsKey(MonitorDemand.LiveWidgets) || sig.demands.containsKey(MonitorDemand.Assistant),
                        backgroundSampling = p.backgroundSampling,
                        profile = when (prof) {
                            PerformanceProfile.Economy -> SamplingProfile.Economy
                            PerformanceProfile.Balanced -> SamplingProfile.Balanced
                            PerformanceProfile.Ultra -> SamplingProfile.Ultra
                        },
                        powerSave = sig.powerSave,
                        thermalSevere = sig.thermal >= PowerManager.THERMAL_STATUS_SEVERE,
                    ),
                    p.sampleIntervalMs,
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
                        if (snap.alerts.isNotEmpty()) logAlerts(snap.alerts)
                        if (snap.atMs - lastPersist > PERSIST_EVERY_MS) withContext(Dispatchers.IO) { persistHistory() }
                    }
                    delay(interval)
                }
            }
        }
    }

    /**
     * One process list sample through the privileged shell, or null when none is available. Each
     * app's memory and CPU are recorded in [appStore].
     */
    suspend fun processes(): List<ProcessRow>? = withContext(Dispatchers.IO) {
        val sampler = processSampler ?: return@withContext null
        val rows = runCatching { sampler.sample() }.getOrNull()
        processesWork = !rows.isNullOrEmpty()
        if (rows != null) {
            val now = System.currentTimeMillis()
            rows.filter { it.packageName != null && it.isAppProcess }.groupBy { it.packageName!! }.forEach { (pkg, procs) ->
                procs.mapNotNull { it.rssBytes }.takeIf { it.isNotEmpty() }?.let { appStore.record("app.rss.$pkg", now, it.sum() / 1_048_576f) }
                procs.mapNotNull { it.cpuPercent }.takeIf { it.isNotEmpty() }?.let { appStore.record("app.cpu.$pkg", now, it.sum()) }
            }
        }
        rows
    }

    /**
     * What the Task Manager can measure on this phone and why not, from the files Aura and the
     * privileged shell can read ([CapabilityMatrix]).
     */
    suspend fun availability(usageAccess: Boolean): Map<Feature, Availability> = withContext(Dispatchers.IO) {
        val (direct, priv) = runCatching { engine.plans() }.getOrElse { com.aura.core.monitor.KernelPlan() to null }
        CapabilityMatrix.evaluate(
            ProbeResult(
                direct = direct,
                privileged = priv,
                privilegedSource = privileged.value?.source,
                processes = processSampler != null && processesWork != false,
                usageAccess = usageAccess,
                batteryCurrentReported = _snapshot.value?.battery?.currentMa != null,
                thermalStatusApi = true,
            ),
        )
    }

    fun clearAlertLog() {
        _alertLog.value = emptyList()
        scope.launch(Dispatchers.IO) { persistAlerts() }
    }

    private fun logAlerts(events: List<AlertEvent>) {
        val records = events.map { e ->
            AlertRecord(e.atMs, e.rule.id, e.rule.metric, e.value, e.rule.threshold, e is AlertEvent.Raised)
        }
        _alertLog.update { (records.reversed() + it).take(ALERT_LOG_SIZE) }
        scope.launch(Dispatchers.IO) { persistAlerts() }
    }

    private fun restoreAlerts() {
        val text = runCatching { alertFile.openRead().use { it.readBytes().toString(Charsets.UTF_8) } }.getOrNull() ?: return
        val records = text.lineSequence().mapNotNull { line ->
            val f = line.split('\t')
            if (f.size != 6) null else runCatching {
                AlertRecord(f[0].toLong(), f[1], f[2], f[3].toFloat(), f[4].toFloat(), f[5] == "1")
            }.getOrNull()
        }.toList()
        _alertLog.update { (it + records).distinct().sortedByDescending { r -> r.atMs }.take(ALERT_LOG_SIZE) }
    }

    @Synchronized
    private fun persistAlerts() {
        alertFile.baseFile.parentFile?.mkdirs()
        val out = runCatching { alertFile.startWrite() }.getOrNull() ?: return
        try {
            val text = _alertLog.value.joinToString("\n") { r -> listOf(r.atMs, r.ruleId, r.metric, r.value, r.threshold, if (r.raised) 1 else 0).joinToString("\t") }
            out.write(text.toByteArray(Charsets.UTF_8))
            alertFile.finishWrite(out)
        } catch (_: Exception) {
            alertFile.failWrite(out)
        }
    }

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
        store.prune(lastPersist - prefs.value.historyRetentionHours * 3_600_000L)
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
        const val ALERT_LOG_SIZE = 100
    }
}
