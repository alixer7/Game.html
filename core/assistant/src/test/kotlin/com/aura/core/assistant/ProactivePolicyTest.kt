package com.aura.core.assistant

import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.proactive.DeviceSignal
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactivePolicy
import com.aura.core.assistant.proactive.Severity
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.InterruptionLevel
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull

class ProactivePolicyTest {
    private val clock = MutableClock() // 10:30, outside default quiet hours (23:00–07:00)
    private val policy = ProactivePolicy(clock)

    private fun battery(p: Int, charging: Boolean = false, temp: Float? = 30f) = policy.onSignal(DeviceSignal.Battery(p, charging, temp))

    @Test
    fun lowBatteryWarnsOnceThenEveryFivePercent() {
        assertNull(battery(40))
        val low = assertNotNull(battery(15))
        assertEquals("battery_low", low.kind)
        assertEquals(Severity.Medium, low.severity)
        assertEquals(Presentation.Bubble, low.presentation) // Balanced: medium → bubble
        assertEquals(Action.SetPerformance(PerformanceProfile.Economy), low.suggestion)
        assertNull(battery(14))
        assertNull(battery(11))
        assertEquals("battery_low", battery(10)?.kind)
        assertEquals("battery_critical", battery(5)?.kind)
        assertNull(battery(4))
        // Plugging in re-arms the warnings and announces a full charge once.
        assertNull(battery(20, charging = true))
        assertEquals("battery_full", battery(100, charging = true)?.kind)
        assertNull(battery(100, charging = true))
        assertEquals("battery_low", battery(15)?.kind)
    }

    @Test
    fun temperatureUsesHysteresis() {
        val hot = assertNotNull(battery(60, temp = 42.5f))
        assertEquals("hot", hot.kind)
        assertEquals(Presentation.Speak, hot.presentation) // Balanced: high → speak
        assertNull(battery(60, temp = 41.5f))
        assertNull(battery(60, temp = 42.6f), "still hot: no repeat")
        assertEquals("overheat", battery(60, temp = 48.2f)?.kind)
        assertNull(battery(60, temp = 39.5f))
        assertEquals("hot", battery(60, temp = 43f)?.kind, "re-armed after cooling 2°C below the limit")
        assertEquals("thermal", policy.onSignal(DeviceSignal.Thermal(ThermalLevel.Severe))?.kind)
        assertNull(policy.onSignal(DeviceSignal.Thermal(ThermalLevel.Critical)), "no repeat until it calms down")
    }

    @Test
    fun interruptionLevelsShapePresentation() {
        policy.prefs = LumaPrefs(interruption = InterruptionLevel.Silent)
        assertEquals(Presentation.Badge, battery(15)?.presentation)
        assertEquals(Presentation.Bubble, battery(5)?.presentation)
        val p2 = ProactivePolicy(clock, LumaPrefs(interruption = InterruptionLevel.Proactive))
        assertEquals(Presentation.Speak, p2.onSignal(DeviceSignal.Battery(15, false, 30f))?.presentation)
        val p3 = ProactivePolicy(clock, LumaPrefs(interruption = InterruptionLevel.Proactive, voice = false))
        assertEquals(Presentation.Bubble, p3.onSignal(DeviceSignal.Battery(15, false, 30f))?.presentation)
    }

    @Test
    fun quietHoursAndImmersiveAppsOnlyLetCriticalThrough() {
        clock.ms = BASE_MS + 13 * HOUR // 23:30
        assertEquals(Presentation.Badge, battery(15)?.presentation)
        assertEquals(Presentation.Speak, battery(5)?.presentation, "critical breaks quiet hours")

        clock.ms = BASE_MS
        val game = ProactivePolicy(clock)
        game.onSignal(DeviceSignal.Foreground("com.game", fullscreen = true, isGame = true))
        assertEquals(Presentation.Badge, game.onSignal(DeviceSignal.Battery(60, false, 42.5f))?.presentation)
        assertEquals(Presentation.Bubble, game.onSignal(DeviceSignal.Battery(60, false, 49f))?.presentation, "critical shows as a small bubble only")

        val ruled = ProactivePolicy(clock, LumaPrefs(appRules = mapOf("com.bank" to AppVisibility.Hidden)))
        ruled.onSignal(DeviceSignal.Foreground("com.bank", fullscreen = false, isGame = false))
        assertEquals(Presentation.Badge, ruled.onSignal(DeviceSignal.Battery(15, false, 30f))?.presentation)
    }

    @Test
    fun notificationsAreSummarisedInBursts() {
        val first = assertNotNull(policy.onSignal(DeviceSignal.Notification("WhatsApp", "Sara", isMessage = true, important = true)))
        assertEquals(Presentation.Bubble, first.presentation, "not spoken unless speakNotifications is on")
        assertEquals("notify_message", first.phrase.key)
        policy.onSignal(DeviceSignal.Notification("Mail", "Invoice", isMessage = false, important = false))
        policy.onSignal(DeviceSignal.Notification("Mail", "Receipt", isMessage = false, important = false))
        val burst = assertNotNull(policy.onSignal(DeviceSignal.Notification("Mail", "News", isMessage = false, important = false)))
        assertEquals("notify_count", burst.phrase.key)
        assertNull(policy.onSignal(DeviceSignal.Notification("Mail", "More", isMessage = false, important = false)))
        clock.ms += 61_000
        assertEquals("notify_message", policy.onSignal(DeviceSignal.Notification("WhatsApp", "Omar", isMessage = true, important = true))?.phrase?.key)
    }

    @Test
    fun disabledMonitoringKeepsOnlySafetyWarnings() {
        policy.prefs = LumaPrefs(proactiveMonitoring = false)
        assertNull(battery(15))
        assertEquals("battery_critical", battery(5)?.kind)
        policy.prefs = LumaPrefs(enabled = false)
        assertNull(battery(60, temp = 50f))
    }
}
