package com.aura.app.luma

import android.app.Application
import android.hardware.display.DisplayManager
import android.view.Display
import android.view.WindowManager
import com.aura.app.AuraGraph
import com.aura.app.overlay.OverlayReason
import com.aura.app.overlay.OverlayService
import com.aura.core.system.capability.Capability
import com.aura.core.system.edge.EdgePanelHosting
import com.aura.core.system.tasks.AuraAccessibilityService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

/**
 * Runs floating Luma where it costs the user least, like the edge panel: inside Aura's
 * accessibility service when it is on (no notification, no extra permission), otherwise as an app
 * overlay ("Display over other apps") kept alive by [OverlayService]. [hosting] says which, or
 * that a permission is missing.
 */
class FloatingLumaManager(private val app: Application, private val graph: AuraGraph, private val scope: CoroutineScope) {
    private val _hosting = MutableStateFlow(EdgePanelHosting.Off)
    val hosting: StateFlow<EdgePanelHosting> = _hosting.asStateFlow()

    private var overlay: FloatingLumaOverlay? = null
    private var mode: EdgePanelHosting? = null
    private var serviceHeld = false

    fun start() {
        scope.launch {
            graph.config.awaitLoaded()
            combine(
                graph.config.state.map { it.luma.enabled && it.luma.floating }.distinctUntilChanged(),
                AuraAccessibilityService.connected,
                graph.capabilities.state.map { it[Capability.Overlay]?.granted == true }.distinctUntilChanged(),
            ) { on, accessibility, canOverlay ->
                when {
                    !on -> EdgePanelHosting.Off
                    accessibility -> EdgePanelHosting.Accessibility
                    canOverlay -> EdgePanelHosting.Overlay
                    else -> EdgePanelHosting.NeedsPermission
                }
            }.distinctUntilChanged().collect(::host)
        }
    }

    private fun host(target: EdgePanelHosting) {
        if (target == mode && overlay != null) return
        overlay?.stop()
        overlay = null
        mode = null
        if (target != EdgePanelHosting.Overlay) release()
        val started = when (target) {
            EdgePanelHosting.Accessibility -> AuraAccessibilityService.overlayContext()
                ?.let { FloatingLumaOverlay(it, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY, graph) }
            EdgePanelHosting.Overlay -> {
                // A window context: the configuration (size, density, dark mode) of overlay windows.
                val display = app.getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY)
                FloatingLumaOverlay(app.createWindowContext(display, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, null), WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, graph)
            }
            else -> null
        }?.takeIf { it.start() }
        overlay = started
        mode = if (started != null) target else null
        if (started != null && target == EdgePanelHosting.Overlay) hold()
        _hosting.value = when {
            target == EdgePanelHosting.Off -> EdgePanelHosting.Off
            started != null -> target
            else -> EdgePanelHosting.NeedsPermission
        }
    }

    /**
     * Aura is in front: a foreground service can always be started now. In the background Android
     * may refuse it; the visible overlay still keeps Aura running until then.
     */
    fun onForeground() {
        if (mode == EdgePanelHosting.Overlay && !serviceHeld) hold()
    }

    private fun hold() { serviceHeld = OverlayService.hold(app, OverlayReason.Luma, true) }

    private fun release() {
        OverlayService.hold(app, OverlayReason.Luma, false)
        serviceHeld = false
    }
}
