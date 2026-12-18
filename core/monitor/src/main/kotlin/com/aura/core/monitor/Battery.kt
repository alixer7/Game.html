package com.aura.core.monitor

import kotlin.math.abs

enum class ChargeStatus { Charging, Discharging, Full, NotCharging, Unknown }

enum class PowerSource { None, Ac, Usb, Wireless, Dock }

enum class BatteryHealth { Good, Overheat, Dead, OverVoltage, Cold, Failure, Unknown }

/** Raw values as reported by BatteryManager / ACTION_BATTERY_CHANGED; null when not reported. */
data class BatteryRaw(
    val levelPercent: Int?,
    val status: ChargeStatus,
    val source: PowerSource,
    val health: BatteryHealth,
    val tempDeciC: Int?,
    val voltageMv: Int?,
    /** BATTERY_PROPERTY_CURRENT_NOW; documented as µA but some vendors report mA. */
    val currentNowRaw: Long?,
    val currentAvgRaw: Long?,
    /** BATTERY_PROPERTY_CHARGE_COUNTER (µAh). */
    val chargeCounterUah: Long?,
    val cycleCount: Int?,
    val chargeTimeRemainingMs: Long?,
    /** Rated capacity if the platform exposes it; null otherwise. */
    val designCapacityMah: Int? = null,
)

data class BatteryState(
    val levelPercent: Int?,
    val status: ChargeStatus,
    val source: PowerSource,
    val health: BatteryHealth,
    val temperatureC: Float?,
    val voltageV: Float?,
    /** Positive = into the battery (charging), negative = drawn from it. */
    val currentMa: Float?,
    val powerW: Float?,
    val cycleCount: Int?,
    /** Full-charge capacity derived from charge counter ÷ level; an estimate, labelled as such. */
    val estimatedCapacityMah: Int?,
    /** Estimated capacity ÷ design capacity, only when both are known. */
    val healthPercent: Int?,
    val chargeTimeRemainingMin: Int?,
    /** True when the current's unit or sign had to be corrected for this device. */
    val currentNormalized: Boolean,
)

/** Unit of BATTERY_PROPERTY_CURRENT_NOW on this device (documented µA; several vendors use mA). */
enum class CurrentUnit { Auto, MicroAmps, MilliAmps }

/** Locks the unit once a reading is only plausible in one of them. */
class CurrentUnitDetector {
    var unit = CurrentUnit.Auto
        private set

    fun observe(raw: Long?) {
        if (raw == null || raw == Int.MIN_VALUE.toLong() || raw == Long.MIN_VALUE || unit != CurrentUnit.Auto) return
        val a = abs(raw)
        when {
            a >= 100_000 -> unit = CurrentUnit.MicroAmps // 100 A is impossible for a phone
            a in 1..999 -> unit = CurrentUnit.MilliAmps // under 1 mA is implausible while the screen is on
        }
    }
}

object BatteryMath {
    private const val INVALID = Int.MIN_VALUE.toLong()

    /**
     * Converts the reported current to mA with Android's sign convention (positive = charging).
     * In [CurrentUnit.Auto], values of 20 000 and above are taken as µA. A sign that contradicts
     * the charge status is flipped. The flag tells whether a correction was applied.
     */
    fun currentMa(raw: Long?, status: ChargeStatus, unit: CurrentUnit = CurrentUnit.Auto): Pair<Float, Boolean>? {
        if (raw == null || raw == INVALID || raw == Long.MIN_VALUE) return null
        val micro = when (unit) {
            CurrentUnit.MicroAmps -> true
            CurrentUnit.MilliAmps -> false
            CurrentUnit.Auto -> abs(raw) >= 20_000
        }
        var normalized = !micro && raw != 0L
        var ma = if (micro) raw / 1000f else raw.toFloat()
        if ((status == ChargeStatus.Charging && ma < 0) || (status == ChargeStatus.Discharging && ma > 0)) {
            ma = -ma
            normalized = true
        }
        return ma to normalized
    }

    fun state(r: BatteryRaw, unit: CurrentUnit = CurrentUnit.Auto): BatteryState {
        val current = currentMa(r.currentNowRaw, r.status, unit) ?: currentMa(r.currentAvgRaw, r.status, unit)
        val voltage = r.voltageMv?.takeIf { it in 2_500..5_500 }?.let { it / 1000f }
        val power = if (current != null && voltage != null) voltage * current.first / 1000f else null
        val estCapacity = if (r.chargeCounterUah != null && r.chargeCounterUah > 0 && r.levelPercent != null && r.levelPercent >= 20) {
            (r.chargeCounterUah / 1000.0 / (r.levelPercent / 100.0)).toInt().takeIf { it in 500..20_000 }
        } else null
        return BatteryState(
            levelPercent = r.levelPercent?.takeIf { it in 0..100 },
            status = r.status,
            source = r.source,
            health = r.health,
            temperatureC = r.tempDeciC?.let { it / 10f }?.takeIf { it > -40f && it < 120f },
            voltageV = voltage,
            currentMa = current?.first,
            powerW = power,
            cycleCount = r.cycleCount?.takeIf { it >= 0 },
            estimatedCapacityMah = estCapacity,
            healthPercent = if (estCapacity != null && r.designCapacityMah != null && r.designCapacityMah > 0) (estCapacity * 100 / r.designCapacityMah).coerceAtMost(120) else null,
            chargeTimeRemainingMin = r.chargeTimeRemainingMs?.takeIf { it > 0 }?.let { (it / 60_000).toInt() },
            currentNormalized = current?.second ?: false,
        )
    }
}

/** Turns monotonically increasing counters (bytes, sectors) into per-second rates. */
class RateMeter {
    private var lastValue: Long? = null
    private var lastMs = 0L

    /** Returns units per second, or null for the first sample or after a counter reset. */
    fun update(value: Long, atMs: Long): Float? {
        val prev = lastValue
        val prevMs = lastMs
        lastValue = value
        lastMs = atMs
        if (prev == null || atMs <= prevMs || value < prev) return null
        return (value - prev) * 1000f / (atMs - prevMs)
    }
}
