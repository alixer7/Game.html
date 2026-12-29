package com.aura.core.assistant.proactive

import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.InterruptionLevel
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import java.time.Clock
import java.time.LocalTime
import kotlin.math.roundToInt

/** Measurements and events reported by the monitoring layer (all real readings, never estimates). */
sealed interface DeviceSignal {
    data class Battery(val percent: Int, val charging: Boolean, val tempC: Float?) : DeviceSignal
    data class Thermal(val level: ThermalLevel) : DeviceSignal
    data class Memory(val usedPercent: Int) : DeviceSignal
    data class Storage(val usedPercent: Int, val freeBytes: Long) : DeviceSignal
    data class Notification(val app: String, val title: String, val isMessage: Boolean, val important: Boolean) : DeviceSignal

    /** Something the user asked to be reminded of is due. */
    data class Reminder(val text: String) : DeviceSignal

    /** The app in front, and whether it is fullscreen or categorised as a game. */
    data class Foreground(val packageName: String?, val fullscreen: Boolean, val isGame: Boolean) : DeviceSignal
}

enum class Severity { Info, Low, Medium, High, Critical }

/** How Luma surfaces something: not at all, as a badge on her dock tab, as a bubble, or spoken. */
enum class Presentation { None, Badge, Bubble, Speak }

data class ProactiveDecision(
    val kind: String,
    val severity: Severity,
    val phrase: Phrase,
    val emotion: Emotion,
    val presentation: Presentation,
    /** An action Luma offers alongside the message (always offered, never run automatically). */
    val suggestion: Action? = null,
)

/**
 * Decides when Luma should speak up about device conditions and notifications, honouring the
 * user's interruption level, quiet hours, fullscreen/game rules and per-app visibility rules.
 * Warnings use hysteresis and cooldowns so a value hovering around a threshold does not nag.
 */
class ProactivePolicy(private val clock: Clock, var prefs: LumaPrefs = LumaPrefs(), var lang: Lang = Lang.En) {

    private var foreground = DeviceSignal.Foreground(null, fullscreen = false, isGame = false)
    private var lowWarnedAt: Int? = null
    private var criticalWarned = false
    private var fullAnnounced = false
    private var hotArmed = true
    private var overheatArmed = true
    private var thermalArmed = true
    private var memoryArmed = true
    private var memoryLastMs = Long.MIN_VALUE / 2
    private var storageLastMs = Long.MIN_VALUE / 2
    private val notificationTimes = ArrayDeque<Long>()
    private var burstSummaryMs = Long.MIN_VALUE / 2

    fun onSignal(signal: DeviceSignal): ProactiveDecision? {
        if (!prefs.enabled) return null
        val raw = when (signal) {
            is DeviceSignal.Foreground -> {
                foreground = signal
                null
            }
            is DeviceSignal.Battery -> battery(signal)
            is DeviceSignal.Thermal -> thermal(signal)
            is DeviceSignal.Memory -> memory(signal)
            is DeviceSignal.Storage -> storage(signal)
            is DeviceSignal.Notification -> notification(signal)
            is DeviceSignal.Reminder -> decision("reminder", Severity.High, Phrase("reminder_due", "text" to signal.text), Emotion.Happy)
        } ?: return null
        // With monitoring off, only safety-critical device warnings get through.
        if (!prefs.proactiveMonitoring && raw.kind != "notification" && raw.kind != "reminder" && raw.severity < Severity.Critical) return null
        return raw.copy(presentation = present(raw))
    }

    // ---- Rules ------------------------------------------------------------------------------- //

    private fun battery(b: DeviceSignal.Battery): ProactiveDecision? {
        b.tempC?.let { t -> temperature(t)?.let { return it } }
        if (b.charging) {
            lowWarnedAt = null
            criticalWarned = false
            if (b.percent >= 100 && !fullAnnounced) {
                fullAnnounced = true
                return decision("battery_full", Severity.Info, Phrase("info_charged"), Emotion.Happy)
            }
            return null
        }
        fullAnnounced = false
        if (b.percent <= 5 && !criticalWarned) {
            criticalWarned = true
            lowWarnedAt = b.percent
            return decision("battery_critical", Severity.Critical, Phrase("warn_battery_critical", "level" to b.percent), Emotion.Warning)
        }
        val last = lowWarnedAt
        if (b.percent <= prefs.batteryLowPercent && (last == null || b.percent <= last - 5)) {
            lowWarnedAt = b.percent
            return decision(
                "battery_low", Severity.Medium, Phrase("warn_battery_low", "level" to b.percent), Emotion.Concerned,
                suggestion = Action.SetPerformance(PerformanceProfile.Economy),
            )
        }
        return null
    }

    private fun temperature(t: Float): ProactiveDecision? {
        val warn = prefs.temperatureWarnC
        val over = warn + 6f
        if (t < warn - 2f) hotArmed = true
        if (t < over - 2f) overheatArmed = true
        if (t >= over && overheatArmed) {
            overheatArmed = false
            hotArmed = false
            return decision("overheat", Severity.Critical, Phrase("warn_overheat", "temp" to t.roundToInt()), Emotion.Warning)
        }
        if (t >= warn && hotArmed) {
            hotArmed = false
            return decision("hot", Severity.High, Phrase("warn_hot", "temp" to t.roundToInt()), Emotion.Concerned)
        }
        return null
    }

    private fun thermal(s: DeviceSignal.Thermal): ProactiveDecision? {
        if (s.level < ThermalLevel.Moderate) thermalArmed = true
        if (s.level >= ThermalLevel.Severe && thermalArmed) {
            thermalArmed = false
            val sev = if (s.level >= ThermalLevel.Critical) Severity.Critical else Severity.High
            return decision("thermal", sev, Phrase("warn_thermal", "state" to Names.thermal(s.level, lang)), Emotion.Warning)
        }
        return null
    }

    private fun memory(m: DeviceSignal.Memory): ProactiveDecision? {
        val now = clock.millis()
        if (m.usedPercent < prefs.memoryWarnPercent - 5) memoryArmed = true
        if (m.usedPercent >= prefs.memoryWarnPercent && memoryArmed && now - memoryLastMs >= 30 * 60_000L) {
            memoryArmed = false
            memoryLastMs = now
            return decision("memory", Severity.Low, Phrase("warn_memory", "used" to m.usedPercent), Emotion.Concerned,
                suggestion = Action.Navigate(AuraDestination.TaskManager))
        }
        return null
    }

    private fun storage(s: DeviceSignal.Storage): ProactiveDecision? {
        val now = clock.millis()
        if (s.usedPercent >= prefs.storageWarnPercent && now - storageLastMs >= 24 * 3600_000L) {
            storageLastMs = now
            return decision("storage", Severity.Medium, Phrase("warn_storage", "used" to s.usedPercent, "free" to Phrases.bytes(s.freeBytes, lang)), Emotion.Concerned,
                suggestion = Action.CleanupScan)
        }
        return null
    }

    private fun notification(n: DeviceSignal.Notification): ProactiveDecision? {
        val now = clock.millis()
        notificationTimes.addLast(now)
        while (notificationTimes.isNotEmpty() && now - notificationTimes.first() > 60_000) notificationTimes.removeFirst()
        // Bursts are summarised once a minute instead of announcing each one.
        if (notificationTimes.size > 3) {
            if (now - burstSummaryMs < 60_000) return null
            burstSummaryMs = now
            return decision("notification", Severity.Low, Phrase("notify_count", "count" to notificationTimes.size), Emotion.Curious)
        }
        val phrase = if (n.isMessage) Phrase("notify_message", "title" to n.title, "app" to n.app) else Phrase("notify_generic", "title" to n.title, "app" to n.app)
        return decision("notification", if (n.important) Severity.Medium else Severity.Low, phrase, Emotion.Curious)
    }

    private fun decision(kind: String, severity: Severity, phrase: Phrase, emotion: Emotion, suggestion: Action? = null) =
        ProactiveDecision(kind, severity, phrase, emotion, Presentation.None, suggestion)

    // ---- Presentation -------------------------------------------------------------------------- //

    private fun present(d: ProactiveDecision): Presentation {
        var p = when (prefs.interruption) {
            InterruptionLevel.Silent -> if (d.severity == Severity.Critical) Presentation.Bubble else Presentation.Badge
            InterruptionLevel.Essential -> when {
                d.severity == Severity.Critical -> Presentation.Speak
                d.severity >= Severity.High -> Presentation.Bubble
                else -> Presentation.Badge
            }
            InterruptionLevel.Balanced -> when {
                d.severity >= Severity.High -> Presentation.Speak
                d.severity >= Severity.Medium -> Presentation.Bubble
                else -> Presentation.Badge
            }
            InterruptionLevel.Proactive -> when {
                d.severity >= Severity.Medium -> Presentation.Speak
                else -> Presentation.Bubble
            }
        }
        val critical = d.severity == Severity.Critical
        val rule = foreground.packageName?.let { prefs.appRules[it] }
        val immersive = (prefs.hideInFullscreen && foreground.fullscreen) || (prefs.hideInGames && foreground.isGame) || rule == AppVisibility.Hidden
        when {
            // Fullscreen, games and hidden apps: only critical warnings, as a small bubble.
            immersive -> p = if (critical) Presentation.Bubble else minOf(p, Presentation.Badge)
            rule == AppVisibility.Minimized && !critical -> p = minOf(p, Presentation.Badge)
        }
        if (inQuietHours() && !critical) p = minOf(p, if (d.severity >= Severity.High) Presentation.Bubble else Presentation.Badge)
        if (p == Presentation.Speak && (!prefs.voice || (d.kind == "notification" && !prefs.speakNotifications))) p = Presentation.Bubble
        return p
    }

    fun inQuietHours(): Boolean {
        val start = prefs.quietStart ?: return false
        val end = prefs.quietEnd ?: return false
        if (start == end) return false
        val t = LocalTime.now(clock)
        val m = t.hour * 60 + t.minute
        return if (start < end) m in start until end else m >= start || m < end
    }
}
