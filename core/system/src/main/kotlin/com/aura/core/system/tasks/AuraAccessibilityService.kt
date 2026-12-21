package com.aura.core.system.tasks

import android.accessibilityservice.AccessibilityService
import android.view.accessibility.AccessibilityEvent
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Optional accessibility service, active only after the user enables it in Settings. It performs
 * system navigation actions the user asks for (Recents, Home, split screen, lock screen,
 * screenshot, notification shade), notes which app is in the foreground from window-change events,
 * hosts the edge panel's windows above other apps, and lets Luma's screen tools
 * ([com.aura.core.system.agent.ScreenControl]) read and operate the app on screen on request.
 * Screen content is pulled only when a tool asks for it; the service subscribes to window-state
 * changes alone.
 */
class AuraAccessibilityService : AccessibilityService() {
    override fun onServiceConnected() {
        instance = this
        _connected.value = true
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (event?.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val pkg = event.packageName?.toString() ?: return
        if (pkg in transient) return
        if (pkg == packageName) {
            // Aura's own overlays (floating Luma, the edge panel) float over another app: only its screens count.
            if (event.className?.toString()?.startsWith("android.") == true) return
            _front.value = pkg
            return
        }
        foregroundAtMs = System.currentTimeMillis()
        _foreground.value = pkg
        _front.value = pkg
    }

    override fun onInterrupt() = Unit

    override fun onDestroy() {
        if (instance === this) instance = null
        _connected.value = false
        super.onDestroy()
    }

    companion object {
        @Volatile private var instance: AuraAccessibilityService? = null
        private val _connected = MutableStateFlow(false)
        val connected: StateFlow<Boolean> = _connected.asStateFlow()
        private val _foreground = MutableStateFlow<String?>(null)
        /** Package of the most recent full-screen window (null until an event arrives). */
        val foreground: StateFlow<String?> = _foreground.asStateFlow()
        /** When [foreground] last changed (wall clock). */
        @Volatile var foregroundAtMs: Long = 0L
            private set
        private val _front = MutableStateFlow<String?>(null)
        /** Package of the screen in front, Aura's own screens included (unlike [foreground]). */
        val front: StateFlow<String?> = _front.asStateFlow()
        private val transient = setOf("com.android.systemui", "android")

        fun perform(action: Int): Boolean = instance?.performGlobalAction(action) ?: false

        /**
         * The running service, for adding `TYPE_ACCESSIBILITY_OVERLAY` windows (the edge panel):
         * they need no "Display over other apps" permission and no foreground notification.
         * Null while the service is off.
         */
        fun overlayContext(): android.content.Context? = instance

        /** The running service for screen reading and gestures, or null while it is off. */
        internal fun service(): AuraAccessibilityService? = instance
    }
}
