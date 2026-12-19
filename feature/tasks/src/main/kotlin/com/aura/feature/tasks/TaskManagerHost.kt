package com.aura.feature.tasks

import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.monitor.Availability
import com.aura.core.monitor.Bucket
import com.aura.core.monitor.Feature
import com.aura.core.monitor.ForegroundServiceEvents
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.ProcessRow
import com.aura.core.monitor.RunningService
import com.aura.core.monitor.Sample
import com.aura.core.monitor.StartupFacts
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.monitor.AlertRecord
import com.aura.core.system.tasks.AppDataUsage
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.ScreenTimeReport
import com.aura.core.system.tasks.StartupApp
import kotlinx.coroutines.flow.StateFlow

/** An app that was in front recently, from usage history (no privileged shell needed). */
data class RecentApp(val packageName: String, val lastUsedMs: Long)

/** What the phone says about itself, for the Performance header. */
data class DeviceInfo(
    val model: String,
    /** SoC manufacturer and model (Build.SOC_*), null when the build leaves them empty. */
    val soc: String?,
    val cores: Int,
    val totalRamBytes: Long?,
    val android: String,
    val sdk: Int,
    val refreshRateHz: Float?,
)

/** How much more Aura could see, for the access banner. */
enum class AccessLevel { Standard, Shizuku, Root }

/**
 * The Task Manager's window onto Android: live measurements and history from the monitor, the
 * process table and services through Shizuku/root, usage history, and task control. The app
 * implements it over Aura's services; tests use an in-memory fake.
 */
interface TaskManagerHost {
    val snapshot: StateFlow<PerformanceSnapshot?>

    /** Keeps live sampling running while the Task Manager is on screen; close when it leaves. */
    fun watch(): AutoCloseable
    fun live(metric: String, windowMs: Long): List<Sample>
    fun history(metric: String, fromMs: Long, toMs: Long, buckets: Int): List<Bucket?>

    /** Per-app memory (MB) or CPU (%) recorded while processes were sampled (`app.rss.*`, `app.cpu.*`). */
    fun appHistory(metric: String, windowMs: Long): List<Sample>
    suspend fun availability(): Map<Feature, Availability>
    val access: StateFlow<AccessLevel>
    val capabilities: StateFlow<Map<Capability, CapabilityInfo>>
    fun request(capability: Capability)

    /** Opens Settings › Advanced, where Shizuku and root are set up. */
    fun openAdvancedAccess()

    val apps: StateFlow<List<AppEntry>>
    suspend fun icon(packageName: String, sizePx: Int): ImageBitmap?

    /** The app label from the package manager, for packages without a launcher entry. */
    fun label(packageName: String): String?
    fun isSystemApp(packageName: String): Boolean
    suspend fun processes(): List<ProcessRow>?

    /** Apps in front during [windowMs], newest first; null without usage access. */
    suspend fun recentApps(windowMs: Long): List<RecentApp>?
    suspend fun currentApp(): String?

    /** Aura's own memory use (PSS), the one process Android always lets it measure. */
    suspend fun ownMemoryBytes(): Long?
    val device: DeviceInfo

    suspend fun screenTime(days: Int): ScreenTimeReport?
    suspend fun dataUsage(fromMs: Long, toMs: Long): List<AppDataUsage>?
    suspend fun startupApps(includeSystem: Boolean): List<StartupApp>
    suspend fun startupFacts(packages: List<String>): Map<String, StartupFacts>
    suspend fun runningServices(): List<RunningService>?
    suspend fun foregroundServiceUse(): List<ForegroundServiceEvents.Use>?

    suspend fun endTask(packageName: String, confirmed: Boolean): ControlOutcome
    suspend fun stopBackground(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome
    suspend fun forceStop(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome
    suspend fun stopService(service: RunningService, confirmed: Boolean): ControlOutcome
    suspend fun setStartupEnabled(app: StartupApp, enabled: Boolean, confirmed: Boolean): ControlOutcome
    suspend fun setBackgroundAllowed(packageName: String, allowed: Boolean, confirmed: Boolean): ControlOutcome
    fun openAppInfo(packageName: String)
    fun launch(packageName: String): Boolean

    val alertLog: StateFlow<List<AlertRecord>>
    fun clearAlertLog()
}
