package com.aura.feature.tasks

import android.content.ComponentName
import android.os.Process
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.monitor.Access
import com.aura.core.monitor.AlertRules
import com.aura.core.monitor.Availability
import com.aura.core.monitor.BatteryHealth
import com.aura.core.monitor.BatteryState
import com.aura.core.monitor.Bucket
import com.aura.core.monitor.ChargeStatus
import com.aura.core.monitor.CoreSnapshot
import com.aura.core.monitor.CpuSnapshot
import com.aura.core.monitor.Feature
import com.aura.core.monitor.ForegroundServiceEvents
import com.aura.core.monitor.GpuSnapshot
import com.aura.core.monitor.MemorySnapshot
import com.aura.core.monitor.Metrics
import com.aura.core.monitor.NetworkSnapshot
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.PowerSource
import com.aura.core.monitor.ProcessRow
import com.aura.core.monitor.RunningService
import com.aura.core.monitor.Sample
import com.aura.core.monitor.ScreenTime
import com.aura.core.monitor.Shell
import com.aura.core.monitor.Source
import com.aura.core.monitor.StartupFacts
import com.aura.core.monitor.StorageSnapshot
import com.aura.core.monitor.ThermalSnapshot
import com.aura.core.monitor.ThermalZone
import com.aura.core.monitor.VolumeSample
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.monitor.AlertRecord
import com.aura.core.system.tasks.AppDataUsage
import com.aura.core.system.tasks.BootReceiver
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.ScreenTimeReport
import com.aura.core.system.tasks.StartupApp
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import kotlinx.coroutines.flow.MutableStateFlow
import kotlin.math.PI
import kotlin.math.sin

/**
 * In-memory Android for Task Manager tests. Every number here is made up for the tests and the
 * documentation screenshots (the device calls itself a test device); actions are recorded, not run.
 */
class FakeTaskManagerHost(
    access: AccessLevel = AccessLevel.Shizuku,
    var usageAccess: Boolean = true,
    /** The fake's clock: the real time to the minute, so "5 min ago" reads as it would on a phone. */
    val now: Long = System.currentTimeMillis() / 60_000 * 60_000,
) : TaskManagerHost {
    override val access = MutableStateFlow(access)
    private val privileged get() = access.value != AccessLevel.Standard

    override val snapshot = MutableStateFlow<PerformanceSnapshot?>(snapshotAt(now))
    var watching = 0
    override fun watch(): AutoCloseable { watching++; return AutoCloseable { watching-- } }

    /** A smooth, metric-specific wave so charts look like real traces and stay deterministic. */
    private fun wave(metric: String, i: Int): Float {
        val seed = (metric.hashCode() and 0xff) / 255f
        val base = when {
            metric == Metrics.CPU_TOTAL -> 34f
            metric.startsWith("cpu.core") -> 30f
            metric == Metrics.GPU_LOAD -> 22f
            metric == Metrics.GPU_FREQ -> 520f
            metric == Metrics.MEM_USED_PERCENT -> 63f
            metric == Metrics.SWAP_USED_PERCENT -> 18f
            metric == Metrics.STORAGE_READ -> 2_400_000f
            metric == Metrics.STORAGE_WRITE -> 900_000f
            metric == Metrics.NET_RX -> 1_800_000f
            metric == Metrics.NET_TX -> 240_000f
            metric == Metrics.BATTERY_LEVEL -> 78f
            metric == Metrics.BATTERY_TEMP -> 31.5f
            metric == Metrics.BATTERY_POWER -> 3.1f
            metric == Metrics.THERMAL_HEADROOM -> 0.42f
            else -> 10f
        }
        val amp = if (metric == Metrics.BATTERY_LEVEL || metric == Metrics.MEM_USED_PERCENT || metric == Metrics.BATTERY_TEMP) 0.04f else 0.45f
        val v = base * (1f + amp * sin(i / 9f + seed * 6f).toFloat() + amp * 0.5f * sin(i / 3.1f + seed * 2f).toFloat())
        return if (metric == Metrics.BATTERY_LEVEL) v.coerceAtMost(100f) else v.coerceAtLeast(0f)
    }

    override fun live(metric: String, windowMs: Long): List<Sample> {
        if (!privileged && metric == Metrics.GPU_LOAD) return emptyList()
        val n = (windowMs / 1_000).toInt().coerceAtMost(120)
        return List(n) { i -> Sample(now - (n - 1 - i) * 1_000L, wave(metric, i)) }
    }

    override fun history(metric: String, fromMs: Long, toMs: Long, buckets: Int): List<Bucket?> {
        val step = (toMs - fromMs) / buckets
        // The first third has no data: Aura was not measuring then.
        return List(buckets) { i ->
            if (i < buckets / 3 || (!privileged && metric == Metrics.GPU_LOAD)) null
            else { val v = wave(metric, i * 3); Bucket(fromMs + i * step, fromMs + (i + 1) * step, v * 0.8f, v * 1.2f, v, 30) }
        }
    }

    override fun appHistory(metric: String, windowMs: Long): List<Sample> =
        if (!privileged) emptyList() else List(40) { i -> Sample(now - (39 - i) * 2_000L, wave(metric, i) * if (metric.startsWith("app.rss")) 12f else 0.5f) }

    override suspend fun availability(): Map<Feature, Availability> = Feature.entries.associateWith { f ->
        when (f) {
            Feature.GpuLoad, Feature.GpuFrequency -> if (privileged) Availability.Available(Source.Shizuku) else Availability.NeedsAccess(listOf(Access.Shizuku, Access.Root))
            Feature.Processes, Feature.ProcessCpu, Feature.StartupControl, Feature.ForceStop, Feature.StopBackground ->
                if (privileged) Availability.Available(Source.Shizuku) else Availability.NeedsAccess(listOf(Access.Shizuku, Access.Root))
            Feature.AppUsage, Feature.NetworkPerApp -> if (usageAccess) Availability.Available(Source.UsageStats) else Availability.NeedsAccess(listOf(Access.UsageAccess))
            Feature.CpuTotal, Feature.CpuPerCore, Feature.Memory, Feature.MemoryDetail -> Availability.Available(Source.Procfs)
            Feature.CpuFrequency, Feature.ThermalZones -> Availability.Available(Source.Sysfs)
            else -> Availability.Available(Source.PublicApi)
        }
    }

    override val capabilities = MutableStateFlow(capabilityMap(notifications = true))
    fun capabilityMap(notifications: Boolean) = Capability.entries.associateWith { c ->
        val granted = (c == Capability.PostNotifications && notifications) || (c == Capability.UsageAccess && usageAccess)
        CapabilityInfo(c, if (granted) CapStatus.Granted else CapStatus.Missing(), GrantRoute.Runtime(emptyList()))
    }
    val requested = mutableListOf<Capability>()
    override fun request(capability: Capability) { requested += capability }
    var advancedOpened = 0
    override fun openAdvancedAccess() { advancedOpened++ }

    private val user = Process.myUserHandle()
    private fun app(pkg: String, label: String, system: Boolean = false, cat: AppCategory = AppCategory.Other) =
        AppEntry(pkg, "$pkg.Main", label, user, 0, true, cat, installedMs = 1_700_000_000_000, updatedMs = 1_700_000_000_000, system = system, suspended = false)

    override val apps = MutableStateFlow(
        listOf(
            app(MAPS, "Maps", cat = AppCategory.Travel),
            app(CHAT, "Chat", cat = AppCategory.Communication),
            app(MUSIC, "Music", cat = AppCategory.Media),
            app(NOTES, "Notes", cat = AppCategory.Productivity),
            app(CAMERA, "Camera", system = true, cat = AppCategory.Photos),
            app(QURAN, "قارئ القرآن", cat = AppCategory.Education),
        ),
    )
    override suspend fun icon(packageName: String, sizePx: Int): ImageBitmap? = null
    override fun label(packageName: String): String? = mapOf("com.android.systemui" to "System UI", CLOCK to "Clock", PHONE to "Phone services")[packageName]
    override fun isSystemApp(packageName: String) = packageName in setOf(CAMERA, CLOCK, PHONE, "com.android.systemui")

    private fun proc(pid: Int, name: String, pkg: String?, user: String, rssMb: Int, cpu: Float?, threads: Int = 40) =
        ProcessRow(pid, 1, name, pkg, user, rssMb * 1_048_576L, cpu, "S", threads)

    var processCalls = 0
    override suspend fun processes(): List<ProcessRow>? {
        processCalls++
        if (!privileged) return null
        return listOf(
            proc(4100, MAPS, MAPS, "u0_a201", 412, 18.5f, 96),
            proc(4130, "$MAPS:location", MAPS, "u0_a201", 64, 1.2f),
            proc(4200, MUSIC, MUSIC, "u0_a202", 188, 4.1f),
            proc(4300, CHAT, CHAT, "u0_a203", 240, 0.6f),
            proc(4310, "$CHAT:push", CHAT, "u0_a203", 48, 0.1f),
            proc(4400, QURAN, QURAN, "u0_a205", 96, 0f),
            proc(2100, "com.android.systemui", "com.android.systemui", "u0_a60", 310, 2.4f),
            proc(1500, "system_server", null, "system", 520, 6.3f, 210),
            proc(900, "surfaceflinger", null, "system", 120, 3.2f),
            proc(120, "kswapd0", null, "root", 0, 0.4f, 1),
        )
    }

    override suspend fun recentApps(windowMs: Long): List<RecentApp>? = if (!usageAccess) null else listOf(
        RecentApp(MAPS, now - 5_000), RecentApp(CHAT, now - 5 * 60_000), RecentApp(MUSIC, now - 20 * 60_000), RecentApp(NOTES, now - 70 * 60_000),
    )
    override suspend fun currentApp(): String? = if (usageAccess || privileged) MAPS else null
    override suspend fun ownMemoryBytes(): Long = 182L * 1_048_576
    override val device = DeviceInfo("Aura test device", "fake data", 8, 12L * 1_073_741_824, "16", 36, 120f)

    override suspend fun screenTime(days: Int): ScreenTimeReport? {
        if (!usageAccess) return null
        val dayMs = 86_400_000L
        val today = now - now % dayMs
        val starts = List(days) { today - (days - 1 - it) * dayMs }
        val perDay = List(days) { d ->
            val f = 0.6f + 0.4f * sin((d + 1) * 1.7f).toFloat().let { it * it }
            mapOf(
                MAPS to (52 * 60_000 * f).toLong(), CHAT to (95 * 60_000 * f).toLong(), MUSIC to (18 * 60_000 * f).toLong(),
                NOTES to (12 * 60_000 * f).toLong(), QURAN to (25 * 60_000 * f).toLong(),
            )
        }
        val opens = mapOf(MAPS to 9 * days, CHAT to 41 * days, MUSIC to 4 * days, NOTES to 6 * days, QURAN to 3 * days)
        val last = mapOf(MAPS to now - 5_000, CHAT to now - 5 * 60_000, MUSIC to now - 20 * 60_000, NOTES to now - 70 * 60_000, QURAN to now - 3 * 3_600_000)
        return ScreenTimeReport(starts, ScreenTime.Result(perDay, opens, last))
    }

    override suspend fun dataUsage(fromMs: Long, toMs: Long): List<AppDataUsage>? = if (!usageAccess) null else listOf(
        AppDataUsage(10201, listOf(MAPS), 180_000_000, 12_000_000, 96_000_000, 4_000_000),
        AppDataUsage(10202, listOf(MUSIC), 420_000_000, 3_000_000, 0, 0),
        AppDataUsage(10203, listOf(CHAT), 64_000_000, 22_000_000, 18_000_000, 9_000_000),
    )

    private fun boot(pkg: String, cls: String, enabled: Boolean = true, direct: Boolean = false) = BootReceiver(ComponentName(pkg, "$pkg.$cls"), enabled, direct)

    override suspend fun startupApps(includeSystem: Boolean): List<StartupApp> {
        val all = listOf(
            StartupApp(CHAT, "Chat", false, listOf(boot(CHAT, "BootReceiver"), boot(CHAT, "PushRestore")), StartupFacts(2, 2, null, null)),
            StartupApp(MUSIC, "Music", false, listOf(boot(MUSIC, "Resume", direct = true)), StartupFacts(1, 1, null, null)),
            StartupApp(MAPS, "Maps", false, listOf(boot(MAPS, "Boot", enabled = false)), StartupFacts(1, 0, null, null)),
            StartupApp(CLOCK, "Clock", true, listOf(boot(CLOCK, "AlarmRestore", direct = true)), StartupFacts(1, 1, null, null)),
        )
        return if (includeSystem) all else all.filter { !it.system }
    }

    override suspend fun startupFacts(packages: List<String>): Map<String, StartupFacts> = mapOf(
        CHAT to StartupFacts(2, 2, true, Shell.StandbyBucket.Active),
        MUSIC to StartupFacts(1, 1, false, Shell.StandbyBucket.Restricted),
        MAPS to StartupFacts(1, 0, true, Shell.StandbyBucket.WorkingSet),
        CLOCK to StartupFacts(1, 1, true, Shell.StandbyBucket.Exempted),
    ).filterKeys { it in packages }

    override suspend fun runningServices(): List<RunningService>? = if (!privileged) null else listOf(
        RunningService(0, MAPS, "$MAPS.nav.NavigationService", "$MAPS:location", 4130, true, true, 1, 3_840_000),
        RunningService(0, MUSIC, "$MUSIC.PlaybackService", MUSIC, 4200, true, true, 2, 1_260_000),
        RunningService(0, CHAT, "$CHAT.push.PushService", "$CHAT:push", 4310, false, true, 0, 9_000_000),
        RunningService(0, CHAT, "$CHAT.SyncService", CHAT, 4300, false, false, 1, 120_000),
        RunningService(0, PHONE, "$PHONE.TelephonyService", PHONE, 1700, false, false, 6, 86_000_000),
    )

    override suspend fun foregroundServiceUse(): List<ForegroundServiceEvents.Use>? = if (!usageAccess) null else listOf(
        ForegroundServiceEvents.Use(MUSIC, setOf("$MUSIC.PlaybackService"), 3, now - 1_260_000, null),
        ForegroundServiceEvents.Use(MAPS, emptySet(), 2, now - 7_200_000, now - 3_000_000),
    )

    /** Every action asked of Android, as "action:target[:confirmed]". */
    val actions = mutableListOf<String>()
    override suspend fun endTask(packageName: String, confirmed: Boolean): ControlOutcome {
        actions += "end:$packageName"
        return ControlOutcome.OpenedSystemScreen(SystemScreen.Recents)
    }
    override suspend fun stopBackground(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome {
        actions += "bg:$packageName"
        return ControlOutcome.Done(if (privileged) Via.Shizuku else Via.PublicApi)
    }
    override suspend fun forceStop(packageName: String, userId: Int, confirmed: Boolean): ControlOutcome {
        if (!confirmed) return ControlOutcome.NeedsConfirmation("force_stop")
        actions += "stop:$packageName:confirmed"
        return if (privileged) ControlOutcome.Done(Via.Shizuku) else ControlOutcome.OpenedSystemScreen(SystemScreen.AppInfo)
    }
    override suspend fun stopService(service: RunningService, confirmed: Boolean): ControlOutcome {
        if (isSystemApp(service.packageName) && !confirmed) return ControlOutcome.NeedsConfirmation("system_app")
        actions += "svc:${service.component}" + if (confirmed) ":confirmed" else ""
        return ControlOutcome.Done(Via.Shizuku)
    }
    override suspend fun setStartupEnabled(app: StartupApp, enabled: Boolean, confirmed: Boolean): ControlOutcome {
        actions += "boot:${app.packageName}:$enabled"
        return if (privileged) ControlOutcome.Done(Via.Shizuku) else ControlOutcome.NeedsCapability(Capability.Shizuku)
    }
    override suspend fun setBackgroundAllowed(packageName: String, allowed: Boolean, confirmed: Boolean): ControlOutcome {
        actions += "run:$packageName:$allowed"
        return ControlOutcome.Done(Via.Shizuku)
    }
    override fun openAppInfo(packageName: String) { actions += "info:$packageName" }
    override fun launch(packageName: String): Boolean { actions += "launch:$packageName"; return true }

    override val alertLog = MutableStateFlow(
        listOf(
            AlertRecord(now - 4 * 60_000, AlertRules.CPU, Metrics.CPU_TOTAL, 71f, 90f, raised = false),
            AlertRecord(now - 9 * 60_000, AlertRules.CPU, Metrics.CPU_TOTAL, 94f, 90f, raised = true),
            AlertRecord(now - 3 * 3_600_000, AlertRules.BATTERY_TEMP, Metrics.BATTERY_TEMP, 44.6f, 44f, raised = true),
        ),
    )
    override fun clearAlertLog() { alertLog.value = emptyList() }

    companion object {
        const val MAPS = "com.example.maps"
        const val CHAT = "com.example.chat"
        const val MUSIC = "com.example.music"
        const val NOTES = "com.example.notes"
        const val CAMERA = "com.example.camera"
        const val QURAN = "com.example.quran"
        const val CLOCK = "com.example.clock"
        const val PHONE = "com.android.phone"

        fun snapshotAt(t: Long): PerformanceSnapshot {
            val clusters = listOf(2_200f to 2_016f, 2_900f to 2_900f, 3_100f to 3_150f, 3_390f to 3_390f)
            val cores = List(8) { i ->
                val (max, _) = when (i) { 0, 1 -> clusters[0]; 2, 3 -> clusters[1]; 4, 5, 6 -> clusters[2]; else -> clusters[3] }
                val load = (22f + 38f * ((sin(i * PI / 3.5) + 1) / 2).toFloat()).coerceIn(0f, 100f)
                CoreSnapshot(i, load, max * (0.45f + load / 220f), 400f, max, online = i != 6)
            }
            return PerformanceSnapshot(
                atMs = t,
                cpu = CpuSnapshot(34.2f, cores, Source.Procfs, Source.Sysfs),
                gpu = GpuSnapshot(22f, 520f, 1_000f, Source.Shizuku),
                memory = MemorySnapshot(12L * 1_073_741_824, 4_520_000_000, 2_100_000_000, 8L * 1_073_741_824, 1_500_000_000, false),
                storage = StorageSnapshot(
                    listOf(VolumeSample("primary", "Internal storage", 256_000_000_000, 98_400_000_000), VolumeSample("sd", "SD card", 128_000_000_000, 77_000_000_000, removable = true)),
                    2_400_000f, 900_000f,
                ),
                network = NetworkSnapshot(1_800_000f, 240_000f, 9_800_000_000, 1_200_000_000),
                battery = BatteryState(78, ChargeStatus.Discharging, PowerSource.None, BatteryHealth.Good, 31.5f, 3.91f, -820f, 3.2f, 212, 4_710, 94, null, false),
                thermal = ThermalSnapshot(0, 0.42f, listOf(ThermalZone("cpu-big", 47.5f), ThermalZone("gpu", 41.0f), ThermalZone("battery", 31.5f), ThermalZone("skin", 34.2f), ThermalZone("modem", 38.9f))),
                alerts = emptyList(),
            )
        }
    }
}
