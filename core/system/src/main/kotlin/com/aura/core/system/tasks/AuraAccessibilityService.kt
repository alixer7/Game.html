package com.aura.core.system.tasks

import android.accessibilityservice.AccessibilityService
import android.view.accessibility.AccessibilityEvent
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Optional accessibility service. It performs system navigation actions the user asks for (Recents,
 * Home, split screen, lock screen, screenshot, notification shade), notes which app is in the
 * foreground from window-change events, and hosts the edge panel's windows above other apps. It does not read screen content
 * (`canRetrieveWindowContent` is off) and is only active after the user enables it in Settings.
 */
class AuraAccessibilityService : AccessibilityService() {
    override fun onServiceConnected() {
        instance = this
        _connected.value = true
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (event?.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val pkg = event.packageName?.toString() ?: return
        if (pkg == packageName || pkg in transient) return
        _foreground.value = pkg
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
        private val transient = setOf("com.android.systemui", "android")

        fun perform(action: Int): Boolean = instance?.performGlobalAction(action) ?: false

        /**
         * The running service, for adding `TYPE_ACCESSIBILITY_OVERLAY` windows (the edge panel):
         * they need no "Display over other apps" permission and no foreground notification.
         * Null while the service is off.
         */
        fun overlayContext(): android.content.Context? = instance
    }
}
