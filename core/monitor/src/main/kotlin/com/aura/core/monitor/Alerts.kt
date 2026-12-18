package com.aura.core.monitor

/**
 * A sustained-threshold rule: raised when [metric] stays beyond [threshold] for [forMs], cleared
 * once it returns past the threshold by [hysteresis]. [cooldownMs] limits how often the same rule
 * can be raised again.
 */
data class AlertRule(
    val id: String,
    val metric: String,
    val threshold: Float,
    val above: Boolean = true,
    val forMs: Long = 30_000,
    val hysteresis: Float = 5f,
    val cooldownMs: Long = 10 * 60_000,
    /** A gap between samples longer than this restarts the sustained-time measurement. */
    val maxGapMs: Long = 15_000,
)

sealed interface AlertEvent {
    val rule: AlertRule
    val value: Float
    val atMs: Long

    data class Raised(override val rule: AlertRule, override val value: Float, override val atMs: Long, val sinceMs: Long) : AlertEvent
    data class Cleared(override val rule: AlertRule, override val value: Float, override val atMs: Long) : AlertEvent
}

object AlertRules {
    const val CPU = "alert.cpu"
    const val MEMORY = "alert.memory"
    const val BATTERY_TEMP = "alert.battery_temp"
    const val THERMAL = "alert.thermal_headroom"

    fun defaults(cpuPercent: Int, memoryPercent: Int, temperatureC: Float): List<AlertRule> = listOf(
        AlertRule(CPU, Metrics.CPU_TOTAL, cpuPercent.toFloat(), forMs = 30_000, hysteresis = 10f),
        AlertRule(MEMORY, Metrics.MEM_USED_PERCENT, memoryPercent.toFloat(), forMs = 60_000, hysteresis = 4f),
        AlertRule(BATTERY_TEMP, Metrics.BATTERY_TEMP, temperatureC, forMs = 30_000, hysteresis = 2f),
        // PowerManager headroom ≥ 1.0 means the device is expected to throttle severely.
        AlertRule(THERMAL, Metrics.THERMAL_HEADROOM, 0.95f, forMs = 10_000, hysteresis = 0.1f),
    )
}

class AlertEngine(rules: List<AlertRule>) {
    private class State {
        var breachSince: Long? = null
        var lastSeen: Long? = null
        var active = false
        var lastRaised = Long.MIN_VALUE
    }

    @Volatile var rules: List<AlertRule> = rules
        private set
    private val states = HashMap<String, State>()

    fun update(rules: List<AlertRule>) = synchronized(states) {
        this.rules = rules
        states.keys.retainAll(rules.map { it.id }.toSet())
    }

    val active: List<AlertRule> get() = synchronized(states) { rules.filter { states[it.id]?.active == true } }

    fun observe(metric: String, value: Float, atMs: Long): List<AlertEvent> = synchronized(states) {
        if (!value.isFinite()) return emptyList()
        val out = ArrayList<AlertEvent>(1)
        for (rule in rules) {
            if (rule.metric != metric) continue
            val s = states.getOrPut(rule.id) { State() }
            val gap = s.lastSeen?.let { atMs - it } ?: 0
            s.lastSeen = atMs
            if (gap > rule.maxGapMs) s.breachSince = null
            val beyond = if (rule.above) value >= rule.threshold else value <= rule.threshold
            val recovered = if (rule.above) value < rule.threshold - rule.hysteresis else value > rule.threshold + rule.hysteresis
            if (s.active) {
                if (recovered) {
                    s.active = false
                    s.breachSince = null
                    out += AlertEvent.Cleared(rule, value, atMs)
                }
                continue
            }
            if (!beyond) { s.breachSince = null; continue }
            val since = s.breachSince ?: atMs.also { s.breachSince = it }
            if (atMs - since >= rule.forMs && (s.lastRaised == Long.MIN_VALUE || atMs - s.lastRaised >= rule.cooldownMs)) {
                s.active = true
                s.lastRaised = atMs
                out += AlertEvent.Raised(rule, value, atMs, since)
            }
        }
        out
    }

    /** Sampling stopped (screen off, launcher hidden): sustained measurements restart afterwards. */
    fun pause() = synchronized(states) { states.values.forEach { it.breachSince = null; it.lastSeen = null } }
}
