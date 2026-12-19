package com.aura.core.system.tasks

import android.app.AppOpsManager
import android.app.usage.NetworkStats
import android.app.usage.NetworkStatsManager
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.net.ConnectivityManager
import android.os.Process
import com.aura.core.monitor.ForegroundServiceEvents
import com.aura.core.monitor.ScreenTime
import com.aura.core.monitor.StartupFacts
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.time.LocalDate
import java.time.ZoneId

/** A receiver that runs when the phone finishes booting. */
data class BootReceiver(val component: ComponentName, val enabled: Boolean, val directBootAware: Boolean)

/** An app that can start itself after a reboot, with what Android and the privileged shell report. */
data class StartupApp(
    val packageName: String,
    val label: String,
    val system: Boolean,
    val receivers: List<BootReceiver>,
    val facts: StartupFacts,
)

/** Data an app (or a shared system uid) moved over Wi-Fi and mobile networks in a period. */
data class AppDataUsage(
    val uid: Int,
    val packages: List<String>,
    val wifiRx: Long,
    val wifiTx: Long,
    val mobileRx: Long,
    val mobileTx: Long,
) {
    val total: Long get() = wifiRx + wifiTx + mobileRx + mobileTx
    val mobile: Long get() = mobileRx + mobileTx

    companion object {
        /** NetworkStats.Bucket.UID_REMOVED / UID_TETHERING. */
        const val UID_REMOVED = -4
        const val UID_TETHERING = -5
    }
}

/** Screen time per local day (oldest first) plus per-app totals, from usage events. */
data class ScreenTimeReport(val dayStarts: List<Long>, val result: ScreenTime.Result)

/**
 * Read-only facts for the Task Manager that come from public Android services: which apps start at
 * boot, which ran foreground services, screen time and per-app network use. Usage-based facts
 * need usage access and return null without it; nothing is estimated.
 */
class SystemInsights(context: Context) {
    private val app = context.applicationContext
    private val pm = app.packageManager
    private val usage = app.getSystemService(UsageStatsManager::class.java)
    private val appOps = app.getSystemService(AppOpsManager::class.java)

    fun usageAccess(): Boolean = runCatching {
        appOps.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), app.packageName) == AppOpsManager.MODE_ALLOWED
    }.getOrDefault(false)

    /** Apps with BOOT_COMPLETED or LOCKED_BOOT_COMPLETED receivers, including disabled ones. */
    @Suppress("DEPRECATION")
    suspend fun startupApps(includeSystem: Boolean): List<StartupApp> = withContext(Dispatchers.IO) {
        val flags = PackageManager.MATCH_DISABLED_COMPONENTS or PackageManager.MATCH_DIRECT_BOOT_AWARE or PackageManager.MATCH_DIRECT_BOOT_UNAWARE
        val infos = listOf(Intent.ACTION_BOOT_COMPLETED, Intent.ACTION_LOCKED_BOOT_COMPLETED).flatMap { action ->
            runCatching { pm.queryBroadcastReceivers(Intent(action), flags) }.getOrDefault(emptyList())
        }
        infos.mapNotNull { it.activityInfo }
            .filter { it.packageName != app.packageName }
            .groupBy { it.packageName }
            .mapNotNull { (pkg, receivers) ->
                val ai = receivers.first().applicationInfo
                val system = ai.flags and ApplicationInfo.FLAG_SYSTEM != 0
                if (system && !includeSystem) return@mapNotNull null
                val boot = receivers.distinctBy { it.name }.map { r ->
                    val c = ComponentName(r.packageName, r.name)
                    val enabled = when (runCatching { pm.getComponentEnabledSetting(c) }.getOrDefault(PackageManager.COMPONENT_ENABLED_STATE_DEFAULT)) {
                        PackageManager.COMPONENT_ENABLED_STATE_ENABLED -> true
                        PackageManager.COMPONENT_ENABLED_STATE_DEFAULT -> r.enabled && ai.enabled
                        else -> false
                    }
                    BootReceiver(c, enabled, r.directBootAware)
                }
                StartupApp(
                    packageName = pkg,
                    label = runCatching { pm.getApplicationLabel(ai).toString() }.getOrDefault(pkg),
                    system = system,
                    receivers = boot,
                    facts = StartupFacts(boot.size, boot.count { it.enabled }, null, null),
                )
            }
            .sortedBy { it.label.lowercase() }
    }

    /**
     * Apps that came to the front in the last [windowMs], newest first, each once, Aura excluded;
     * null without usage access. This is what Android lets a launcher see without a shell.
     */
    suspend fun recentApps(windowMs: Long): List<Pair<String, Long>>? = withContext(Dispatchers.IO) {
        if (!usageAccess()) return@withContext null
        val end = System.currentTimeMillis()
        val events = runCatching { usage.queryEvents(end - windowMs, end) }.getOrNull() ?: return@withContext null
        val e = UsageEvents.Event()
        val last = HashMap<String, Long>()
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            val pkg = e.packageName ?: continue
            if (e.eventType == ScreenTime.RESUMED && pkg != app.packageName) last[pkg] = e.timeStamp
        }
        last.entries.sortedByDescending { it.value }.map { it.key to it.value }
    }

    /** Foreground services started and stopped in the last [windowMs], per app; null without usage access. */
    suspend fun foregroundServiceUse(windowMs: Long = 24 * 3_600_000L): List<ForegroundServiceEvents.Use>? = withContext(Dispatchers.IO) {
        if (!usageAccess()) return@withContext null
        val end = System.currentTimeMillis()
        val events = runCatching { usage.queryEvents(end - windowMs, end) }.getOrNull() ?: return@withContext null
        val e = UsageEvents.Event()
        val list = ArrayList<ForegroundServiceEvents.Event>()
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            if (e.eventType == ForegroundServiceEvents.START || e.eventType == ForegroundServiceEvents.STOP) {
                list += ForegroundServiceEvents.Event(e.packageName, e.className, e.eventType, e.timeStamp)
            }
        }
        ForegroundServiceEvents.fold(list.asSequence()).filter { it.packageName != app.packageName }
    }

    /** Screen time for the last [days] local days (today included); null without usage access. */
    suspend fun screenTime(days: Int): ScreenTimeReport? = withContext(Dispatchers.IO) {
        if (!usageAccess()) return@withContext null
        val zone = ZoneId.systemDefault()
        val today = LocalDate.now(zone)
        val starts = (days - 1 downTo 0).map { today.minusDays(it.toLong()).atStartOfDay(zone).toInstant().toEpochMilli() }
        val end = System.currentTimeMillis()
        val events = runCatching { usage.queryEvents(starts.first(), end) }.getOrNull() ?: return@withContext null
        val e = UsageEvents.Event()
        val seq = sequence {
            while (events.hasNextEvent()) {
                events.getNextEvent(e)
                when (e.eventType) {
                    ScreenTime.RESUMED, ScreenTime.PAUSED, ScreenTime.STOPPED,
                    ScreenTime.SCREEN_NON_INTERACTIVE, ScreenTime.KEYGUARD_SHOWN, ScreenTime.DEVICE_SHUTDOWN ->
                        yield(ScreenTime.Event(e.packageName ?: "", e.eventType, e.timeStamp))
                }
            }
        }
        ScreenTimeReport(starts, ScreenTime.fold(seq, starts.toLongArray(), end, ignore = setOf(app.packageName)))
    }

    /**
     * Bytes per app over Wi-Fi and mobile networks between [fromMs] and [toMs], largest first;
     * null without usage access. Apps sharing a uid are reported together.
     */
    @Suppress("DEPRECATION")
    suspend fun dataUsage(fromMs: Long, toMs: Long): List<AppDataUsage>? = withContext(Dispatchers.IO) {
        if (!usageAccess()) return@withContext null
        val nsm = app.getSystemService(NetworkStatsManager::class.java) ?: return@withContext null
        val acc = HashMap<Int, LongArray>()
        fun read(type: Int, offset: Int): Boolean = runCatching {
            nsm.querySummary(type, null, fromMs, toMs).use { stats ->
                val b = NetworkStats.Bucket()
                while (stats.hasNextBucket()) {
                    stats.getNextBucket(b)
                    val a = acc.getOrPut(b.uid) { LongArray(4) }
                    a[offset] += b.rxBytes
                    a[offset + 1] += b.txBytes
                }
            }
        }.isSuccess
        val wifi = read(ConnectivityManager.TYPE_WIFI, 0)
        val mobile = read(ConnectivityManager.TYPE_MOBILE, 2)
        if (!wifi && !mobile) return@withContext null
        acc.map { (uid, a) ->
            val packages = if (uid < 0) emptyList() else runCatching { pm.getPackagesForUid(uid)?.toList() }.getOrNull().orEmpty()
            AppDataUsage(uid, packages, a[0], a[1], a[2], a[3])
        }.filter { it.total > 0 }.sortedByDescending { it.total }
    }
}
