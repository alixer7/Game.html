package com.aura.app

import android.app.Application
import android.os.Looper
import android.view.View
import android.view.WindowManager
import androidx.test.core.app.ApplicationProvider
import com.aura.app.overlay.OverlayReason
import com.aura.app.overlay.OverlayService
import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactiveDecision
import com.aura.core.assistant.proactive.Severity
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Phrase
import com.aura.core.system.capability.Capability
import com.aura.core.system.edge.EdgePanelHosting
import java.time.Duration
import org.junit.After
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import org.robolectric.shadow.api.Shadow
import org.robolectric.shadows.ShadowChoreographer
import org.robolectric.shadows.ShadowSettings
import org.robolectric.shadows.ShadowWindowManagerImpl
import kotlin.test.assertEquals
import kotlin.test.assertTrue

/**
 * Floating Luma with the real graph: which way she is hosted, the foreground service she shares
 * with the edge panel, her real windows, stepping aside while Aura is visible, and bubbles.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class FloatingLumaOverlayTest {
    private val context: Application get() = ApplicationProvider.getApplicationContext()
    private val graph get() = context.auraGraph

    /** Every window Aura has added to the screen (Robolectric keeps one list per display). */
    private fun windows(): List<View> = Shadow.extract<ShadowWindowManagerImpl>(context.getSystemService(WindowManager::class.java)).views

    private fun params(v: View) = v.layoutParams as WindowManager.LayoutParams

    /**
     * Her figure animates for as long as she is on screen, so the looper is never idle: time is
     * advanced a frame at a time instead of waiting for an idle that never comes.
     */
    private fun frames(n: Int = 1) = repeat(n) { shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(16)) }

    private fun waitUntil(what: String, condition: () -> Boolean) {
        repeat(1_500) {
            frames()
            if (condition()) return
        }
        error("Timed out waiting until $what")
    }

    private fun setFloating(on: Boolean) {
        graph.config.update { it.copy(luma = it.luma.copy(enabled = true, floating = on)) }
    }

    @Before fun loaded() {
        // Frames follow the clock, one per 16 ms, instead of firing again on every vsync request.
        ShadowChoreographer.setPaused(true)
        ShadowChoreographer.setFrameDelay(Duration.ofMillis(16))
        waitUntil("the configuration is loaded") { graph.config.isLoaded }
        // The edge panel has windows of its own over other apps.
        graph.config.update { it.copy(edgePanel = it.edgePanel.copy(enabled = false)) }
    }

    @After fun switchOff() {
        // The service's reasons live in a companion object, shared by every test in this JVM.
        setFloating(false)
        waitUntil("she has left the screen") { graph.floatingLuma.hosting.value == EdgePanelHosting.Off }
        ShadowSettings.setCanDrawOverlays(false)
    }

    @Test fun withoutAccessSheWaitsAndSaysWhatSheNeeds() {
        ShadowSettings.setCanDrawOverlays(false)
        graph.capabilities.refresh()
        setFloating(true)
        waitUntil("a missing permission is reported") { graph.floatingLuma.hosting.value == EdgePanelHosting.NeedsPermission }
        assertTrue(windows().isEmpty(), "no window without permission")
        assertTrue(OverlayReason.Luma !in OverlayService.reasons.value, "no notification for nothing")
    }

    @Test fun anOverlayFloatsUnderTheSharedNotificationAndStepsAsideForAura() {
        ShadowSettings.setCanDrawOverlays(true)
        graph.capabilities.refresh()
        assertTrue(graph.capabilities.state.value[Capability.Overlay]?.granted == true)
        graph.onBackground()
        setFloating(true)
        waitUntil("she runs as an overlay") { graph.floatingLuma.hosting.value == EdgePanelHosting.Overlay }
        assertEquals(setOf(OverlayReason.Luma), OverlayService.reasons.value)
        assertEquals(OverlayService::class.java.name, shadowOf(context).nextStartedService?.component?.className, "the service keeps her process alive")

        // Over another app she is a real window of her own size (88 dp at 2x, scaled by her size setting).
        val figure = windows().single()
        val size = (88 * 2 * graph.config.current.luma.size).toInt()
        waitUntil("she takes her place") { params(figure).width in size - 2..size + 2 }
        assertEquals(WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, params(figure).type)
        assertTrue(params(figure).flags and WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE != 0, "she never takes the keyboard from the app")

        // Aura in front: she hides, but her window stays as an invisible 1 px sentinel that keeps
        // reporting full-screen changes.
        graph.onForeground()
        waitUntil("she steps aside") { params(figure).width == 1 }
        assertEquals(0f, params(figure).alpha)
        assertTrue(params(figure).flags and WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE != 0, "taps go through to Aura")

        // A warning that arrives meanwhile waits: Aura shows it on Luma's own page and widget.
        val warning = AssistantOutput.Proactive(
            ProactiveDecision("battery_low", Severity.High, Phrase("battery_low"), Emotion.Warning, Presentation.Bubble),
            "Battery at 9%. Shall I turn on Economy?",
        )
        graph.luma.session.onOutput(warning)
        frames(30)
        assertEquals(1, windows().size, "no bubble while Aura is visible")

        // Back over another app, she returns and the next warning comes in a bubble beside her.
        graph.onBackground()
        waitUntil("she is back") { params(figure).width in size - 2..size + 2 }
        graph.luma.session.onOutput(warning)
        waitUntil("a bubble window appears") { windows().size == 2 }
        val bubble = windows().last()
        assertTrue(params(bubble).flags and WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE != 0)

        // Switching her off removes every window and releases the service.
        setFloating(false)
        waitUntil("her windows are gone") { windows().isEmpty() }
        assertEquals(EdgePanelHosting.Off, graph.floatingLuma.hosting.value)
        assertTrue(OverlayService.reasons.value.isEmpty())
        assertEquals(OverlayService::class.java.name, shadowOf(context).nextStoppedService?.component?.className)
    }
}
