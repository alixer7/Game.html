package com.aura.core.system.monitor

import android.app.ActivityManager
import android.app.usage.StorageStatsManager
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.TrafficStats
import android.os.BatteryManager
import android.os.Build
import android.os.PowerManager
import android.os.StatFs
import android.os.storage.StorageManager
import com.aura.core.monitor.BatteryHealth
import com.aura.core.monitor.BatteryRaw
import com.aura.core.monitor.ChargeStatus
import com.aura.core.monitor.MemorySample
import com.aura.core.monitor.NetworkTotals
import com.aura.core.monitor.PlatformProbe
import com.aura.core.monitor.PlatformSample
import com.aura.core.monitor.PowerSource
import com.aura.core.monitor.VolumeSample

/** Device measurements available to every app through public APIs. */
class AndroidPlatformProbe(context: Context) : PlatformProbe {
    private val app = context.applicationContext
    private val am = app.getSystemService(ActivityManager::class.java)
    private val bm = app.getSystemService(BatteryManager::class.java)
    private val pm = app.getSystemService(PowerManager::class.java)
    private val sm = app.getSystemService(StorageManager::class.java)
    private val stats = app.getSystemService(StorageStatsManager::class.java)
    private var headroom: Float? = null
    private var headroomAt = 0L
    private var volumes: List<VolumeSample> = emptyList()
    private var volumesAt = 0L

    override fun sample(): PlatformSample = PlatformSample(
        memory = memory(),
        battery = battery(),
        network = network(),
        volumes = volumes(),
        thermalStatus = runCatching { pm.currentThermalStatus }.getOrNull(),
        thermalHeadroom = thermalHeadroom(),
    )

    private fun memory(): MemorySample? = runCatching {
        val mi = ActivityManager.MemoryInfo().also { am.getMemoryInfo(it) }
        MemorySample(mi.totalMem, mi.availMem, mi.threshold, mi.lowMemory)
    }.getOrNull()

    fun battery(): BatteryRaw? {
        val i = app.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED)) ?: return null
        val level = i.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = i.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        val pct = if (level >= 0 && scale > 0) level * 100 / scale else bm.getIntProperty(BatteryManager.BATTERY_PROPERTY_CAPACITY).takeIf { it in 0..100 }
        return BatteryRaw(
            levelPercent = pct,
            status = when (i.getIntExtra(BatteryManager.EXTRA_STATUS, -1)) {
                BatteryManager.BATTERY_STATUS_CHARGING -> ChargeStatus.Charging
                BatteryManager.BATTERY_STATUS_DISCHARGING -> ChargeStatus.Discharging
                BatteryManager.BATTERY_STATUS_FULL -> ChargeStatus.Full
                BatteryManager.BATTERY_STATUS_NOT_CHARGING -> ChargeStatus.NotCharging
                else -> ChargeStatus.Unknown
            },
            source = when (i.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0)) {
                BatteryManager.BATTERY_PLUGGED_AC -> PowerSource.Ac
                BatteryManager.BATTERY_PLUGGED_USB -> PowerSource.Usb
                BatteryManager.BATTERY_PLUGGED_WIRELESS -> PowerSource.Wireless
                BatteryManager.BATTERY_PLUGGED_DOCK -> PowerSource.Dock
                else -> PowerSource.None
            },
            health = when (i.getIntExtra(BatteryManager.EXTRA_HEALTH, -1)) {
                BatteryManager.BATTERY_HEALTH_GOOD -> BatteryHealth.Good
                BatteryManager.BATTERY_HEALTH_OVERHEAT -> BatteryHealth.Overheat
                BatteryManager.BATTERY_HEALTH_DEAD -> BatteryHealth.Dead
                BatteryManager.BATTERY_HEALTH_OVER_VOLTAGE -> BatteryHealth.OverVoltage
                BatteryManager.BATTERY_HEALTH_COLD -> BatteryHealth.Cold
                BatteryManager.BATTERY_HEALTH_UNSPECIFIED_FAILURE -> BatteryHealth.Failure
                else -> BatteryHealth.Unknown
            },
            tempDeciC = i.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, Int.MIN_VALUE).takeIf { it != Int.MIN_VALUE },
            voltageMv = i.getIntExtra(BatteryManager.EXTRA_VOLTAGE, -1).takeIf { it > 0 },
            currentNowRaw = longProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_NOW),
            currentAvgRaw = longProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_AVERAGE),
            chargeCounterUah = longProperty(BatteryManager.BATTERY_PROPERTY_CHARGE_COUNTER)?.takeIf { it > 0 },
            cycleCount = if (Build.VERSION.SDK_INT >= 34) i.getIntExtra(BatteryManager.EXTRA_CYCLE_COUNT, -1).takeIf { it >= 0 } else null,
            chargeTimeRemainingMs = runCatching { bm.computeChargeTimeRemaining() }.getOrNull()?.takeIf { it >= 0 },
        )
    }

    private fun longProperty(id: Int): Long? = runCatching { bm.getLongProperty(id) }.getOrNull()
        ?.takeIf { it != Long.MIN_VALUE && it != Int.MIN_VALUE.toLong() }

    private fun network(): NetworkTotals? {
        val rx = TrafficStats.getTotalRxBytes()
        val tx = TrafficStats.getTotalTxBytes()
        return if (rx == TrafficStats.UNSUPPORTED.toLong() || tx == TrafficStats.UNSUPPORTED.toLong()) null else NetworkTotals(rx, tx)
    }

    /** Storage capacity changes slowly; it is refreshed every 30 s. */
    private fun volumes(): List<VolumeSample> {
        val now = System.currentTimeMillis()
        if (now - volumesAt < 30_000 && volumes.isNotEmpty()) return volumes
        volumesAt = now
        volumes = runCatching {
            sm.storageVolumes.mapNotNull { v ->
                val label = v.getDescription(app) ?: "Storage"
                if (v.isPrimary) {
                    val total = stats.getTotalBytes(StorageManager.UUID_DEFAULT)
                    val free = stats.getFreeBytes(StorageManager.UUID_DEFAULT)
                    VolumeSample("primary", label, total, free, removable = false)
                } else {
                    val dir = v.directory ?: return@mapNotNull null
                    val fs = runCatching { StatFs(dir.path) }.getOrNull() ?: return@mapNotNull null
                    VolumeSample(v.uuid ?: dir.name, label, fs.totalBytes, fs.availableBytes, removable = v.isRemovable)
                }
            }
        }.getOrDefault(emptyList())
        return volumes
    }

    /** PowerManager limits headroom queries; refresh at most every 10 s and keep the last value. */
    private fun thermalHeadroom(): Float? {
        val now = System.currentTimeMillis()
        if (now - headroomAt >= 10_000) {
            headroomAt = now
            val h = runCatching { pm.getThermalHeadroom(10) }.getOrNull()
            if (h != null && !h.isNaN()) headroom = h
        }
        return headroom
    }
}
