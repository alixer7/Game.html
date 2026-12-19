package com.aura.app.env

import android.app.Activity
import android.app.ActivityManager
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Canvas
import android.os.Build
import android.os.Debug
import android.os.Process
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.app.AuraGraph
import com.aura.core.model.action.AuraDestination
import com.aura.core.monitor.Availability
import com.aura.core.monitor.Bucket
import com.aura.core.monitor.Feature
import com.aura.core.monitor.ForegroundServiceEvents
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.ProcessRow
import com.aura.core.monitor.RunningService
import com.aura.core.monitor.Sample
import com.aura.core.monitor.Source
import com.aura.core.monitor.StartupFacts
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.monitor.AlertRecord
import com.aura.core.system.monitor.MonitorDemand
import com.aura.core.system.tasks.AppDataUsage
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.ScreenTimeReport
import com.aura.core.system.tasks.StartupApp
import com.aura.feature.tasks.AccessLevel
import com.aura.feature.tasks.DeviceInfo
import com.aura.feature.tasks.RecentApp
import com.aura.feature.tasks.TaskManagerHost
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.withContext
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap

/**
 * The Task Manager over Android: live samples and history from [AuraGraph.monitor], the process
 * table and services through the privileged shell (Shizuku or root) when the user set one up,
 * usage history and network statistics with usage access, and task control through
 * [AuraGraph.tasks]. Every stop arrives here already confirmed by the Task Manager's dialog;
 * [com.aura.core.system.tasks.TaskController] refuses unconfirmed destructive actions anyway.
 */
class AndroidTaskManagerHost(
    private val activity: Activity,
    private val graph: AuraGraph,
    scope: CoroutineScope,
    private val request: (Capability) -> Unit,
    private val navigate: (AuraDestination, String?) -> Unit,
) : TaskManagerHost {
    private val app = activity.applicationContext
    private val pm = app.packageManager
    private val monitor = graph.monitor
    private val userId = Process.myUserHandle().hashCode()
    private val labels = ConcurrentHashMap<String, String>()
    private val systemFlags = ConcurrentHashMap<String, Boolean>()

    override val snapshot: StateFlow<PerformanceSnapshot?> get() = monitor.snapshot

    override fun watch(): AutoCloseable = monitor.demand(MonitorDemand.TaskManager)

    override fun live(metric: String, windowMs: Long): List<Sample> = monitor.store.live(metric, System.currentTimeMillis() - windowMs)

    override fun history(metric: String, fromMs: Long, toMs: Long, buckets: Int): List<Bucket?> = monitor.store.history(metric, fromMs, toMs, buckets)

    override fun appHistory(metric: String, windowMs: Long): List<Sample> {
        val from = System.currentTimeMillis() - windowMs
        // The live tier holds the last few minutes at the process-list rate; older points come from the 2-minute tier.
        val live = monitor.appStore.live(metric, from)
        val oldest = live.firstOrNull()?.timeMs ?: Long.MAX_VALUE
        val older = monitor.appStore.history(metric, from, minOf(oldest, System.currentTimeMillis()), HISTORY_POINTS)
            .filterNotNull().map { Sample((it.startMs + it.endMs) / 2, it.avg) }
            .filter { it.timeMs < oldest }
        return older + live
    }

    override suspend fun availability(): Map<Feature, Availability> = monitor.availability(graph.insights.usageAccess())

    override val access: StateFlow<AccessLevel> = graph.privileged.shell
        .map { shell ->
            when (shell?.takeIf { it.alive }?.source) {
                Source.Root -> AccessLevel.Root
                Source.Shizuku -> AccessLevel.Shizuku
                else -> AccessLevel.Standard
            }
        }
        .stateIn(scope, SharingStarted.WhileSubscribed(5_000), AccessLevel.Standard)

    override val capabilities: StateFlow<Map<Capability, CapabilityInfo>> get() = graph.capabilities.state

    override fun request(capability: Capability) = request.invoke(capability)

    override fun openAdvancedAccess() = navigate(AuraDestination.Settings, "advanced")

    override val apps: StateFlow<List<AppEntry>> get() = graph.catalog.apps

    override suspend fun icon(packageName: String, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        val entry = graph.catalog.forPackage(packageName).let { list -> list.firstOrNull { it.mainProfile } ?: list.firstOrNull() }
        if (entry != null) return@withContext graph.catalog.icon(entry, sizePx)?.asImageBitmap()
        // Packages without a launcher entry (system processes, services): the package manager's icon.
        val drawable = runCatching { pm.getApplicationIcon(packageName) }.getOrNull() ?: return@withContext null
        runCatching {
            val bitmap = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
            drawable.setBounds(0, 0, sizePx, sizePx)
            drawable.draw(Canvas(bitmap))
            bitmap.asImageBitmap()
        }.getOrNull()
    }

    override fun label(packageName: String): String? = labels[packageName] ?: runCatching {
        pm.getApplicationLabel(pm.getApplicationInfo(packageName, 0)).toString()
    }.getOrNull()?.also { labels[packageName] = it }

    override fun isSystemApp(packageName: String): Boolean = systemFlags.getOrPut(packageName) {
        val info = runCatching { pm.getApplicationInfo(packageName, PackageManager.MATCH_UNINSTALLED_PACKAGES) }.getOrNull()
        // Processes without a package (kernel threads, native daemons) belong to the system too.
        info == null || info.flags and ApplicationInfo.FLAG_SYSTEM != 0
    }

    override suspend fun processes(): List<ProcessRow>? = monitor.processes()

    override suspend fun recentApps(windowMs: Long): List<RecentApp>? =
        graph.insights.recentApps(windowMs)?.map { (pkg, at) -> RecentApp(pkg, at) }

    override suspend fun currentApp(): String? = graph.tasks.currentApp()

    override suspend fun ownMemoryBytes(): Long? = withContext(Dispatchers.IO) {
        runCatching { Debug.getPss() * 1024L }.getOrNull()?.takeIf { it > 0 }
    }

    override val device: DeviceInfo by lazy {
        val am = app.getSystemService(ActivityManager::class.java)
        val mem = ActivityManager.MemoryInfo().also { am?.getMemoryInfo(it) }
        val soc = listOf(Build.SOC_MANUFACTURER, Build.SOC_MODEL)
            .filter { it.isNotBlank() && it != Build.UNKNOWN }
            .joinToString(" ")
            .ifBlank { null }
        val display = runCatching { activity.display }.getOrNull()
        DeviceInfo(
            model = deviceName(),
            soc = soc,
            cores = Runtime.getRuntime().availableProcessors(),
            totalRamBytes = mem.totalMem.takeIf { it > 0 },
            android = Build.VERSION.RELEASE,
            sdk = Build.VERSION.SDK_INT,
            refreshRateHz = display?.supportedModes?.maxOfOrNull { it.refreshRate } ?: display?.refreshRate,
        )
    }

    override suspend fun screenTime(days: Int): ScreenTimeReport? = graph.insights.screenTime(days)

    override suspend fun dataUsage(fromMs: Long, toMs: Long): List<AppDataUsage>? = graph.insights.dataUsage(fromMs, toMs)

    override suspend fun startupApps(includeSystem: Boolean): List<StartupApp> = graph.insights.startupApps(includeSystem)

    override suspend fun startupFacts(packages: List<String>): Map<String, StartupFacts> = graph.tasks.startupFacts(packages, userId)

    override suspend fun runningServices(): List<RunningService>? = graph.tasks.runningServices()

    override suspend fun foregroundServiceUse(): List<ForegroundServiceEvents.Use>? = graph.insights.foregroundServiceUse()

    override suspend fun endTask(packageName: String, confirmed: Boolean): ControlOutcome = graph.tasks.closeTask(packageName, confirmed)

    override suspend fun stopBackground(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome =
        graph.tasks.stopBackground(packageName, userId, confirmed)

    override suspend fun forceStop(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome =
        graph.tasks.forceStop(packageName, userId, confirmed)

    override suspend fun stopService(service: RunningService, confirmed: Boolean): ControlOutcome = graph.tasks.stopService(service, confirmed)

    override suspend fun setStartupEnabled(app: StartupApp, enabled: Boolean, confirmed: Boolean): ControlOutcome =
        graph.tasks.setStartupEnabled(app.packageName, app.receivers.map { it.component }, enabled, userId, confirmed)

    override suspend fun setBackgroundAllowed(packageName: String, allowed: Boolean, confirmed: Boolean): ControlOutcome =
        graph.tasks.setBackgroundAllowed(packageName, allowed, userId, confirmed)

    override fun openAppInfo(packageName: String) {
        graph.tasks.openAppInfo(packageName)
    }

    override fun launch(packageName: String): Boolean {
        val entry = graph.catalog.forPackage(packageName).let { list -> list.firstOrNull { it.mainProfile } ?: list.firstOrNull() }
        if (entry != null) return graph.catalog.launch(entry)
        val intent = pm.getLaunchIntentForPackage(packageName)?.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK) ?: return false
        return runCatching { activity.startActivity(intent) }.isSuccess
    }

    override val alertLog: StateFlow<List<AlertRecord>> get() = monitor.alertLog

    override fun clearAlertLog() = monitor.clearAlertLog()

    private fun deviceName(): String {
        val maker = Build.MANUFACTURER.replaceFirstChar { if (it.isLowerCase()) it.titlecase(Locale.ROOT) else it.toString() }
        val model = Build.MODEL
        return if (model.startsWith(Build.MANUFACTURER, ignoreCase = true)) model else "$maker $model"
    }

    private companion object {
        const val HISTORY_POINTS = 180
    }
}
