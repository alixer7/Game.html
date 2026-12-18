package com.aura.core.design.util

import android.os.Build
import android.view.HapticFeedbackConstants
import android.view.View
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Stable
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.platform.LocalView

/** Set from the user's general preferences; false silences every Aura haptic. */
val LocalHapticsEnabled = staticCompositionLocalOf { true }

enum class HapticKind { Tap, LongPress, Confirm, Reject, Tick, ToggleOn, ToggleOff, Drag }

/**
 * Haptic feedback through the platform's view constants, so the device's own haptic profile and
 * the system "touch feedback" setting apply. No vibrator permission is needed.
 */
@Stable
class AuraHaptics internal constructor(private val view: View, private val enabled: Boolean) {
    fun perform(kind: HapticKind) {
        if (!enabled) return
        val constant = when (kind) {
            HapticKind.Tap -> HapticFeedbackConstants.VIRTUAL_KEY
            HapticKind.LongPress -> HapticFeedbackConstants.LONG_PRESS
            HapticKind.Confirm -> HapticFeedbackConstants.CONFIRM
            HapticKind.Reject -> HapticFeedbackConstants.REJECT
            HapticKind.Tick -> if (Build.VERSION.SDK_INT >= 34) HapticFeedbackConstants.SEGMENT_FREQUENT_TICK else HapticFeedbackConstants.CLOCK_TICK
            HapticKind.ToggleOn -> if (Build.VERSION.SDK_INT >= 34) HapticFeedbackConstants.TOGGLE_ON else HapticFeedbackConstants.CONTEXT_CLICK
            HapticKind.ToggleOff -> if (Build.VERSION.SDK_INT >= 34) HapticFeedbackConstants.TOGGLE_OFF else HapticFeedbackConstants.CONTEXT_CLICK
            HapticKind.Drag -> if (Build.VERSION.SDK_INT >= 34) HapticFeedbackConstants.DRAG_START else HapticFeedbackConstants.LONG_PRESS
        }
        view.performHapticFeedback(constant)
    }
}

@Composable
fun rememberHaptics(): AuraHaptics {
    val view = LocalView.current
    val enabled = LocalHapticsEnabled.current
    return remember(view, enabled) { AuraHaptics(view, enabled) }
}
