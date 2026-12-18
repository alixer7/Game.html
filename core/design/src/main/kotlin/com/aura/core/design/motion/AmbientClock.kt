package com.aura.core.design.motion

import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.runtime.withFrameNanos
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import com.aura.core.design.quality.AmbientLevel
import kotlinx.coroutines.isActive

/**
 * Seconds of ambient animation time. Ticks only while the host is resumed (so nothing animates
 * with the launcher hidden or the screen off) and only when the quality level allows ambient
 * motion; Low quality updates at about 30 fps. Read it inside draw or graphicsLayer blocks so only
 * drawing, not composition, follows the clock.
 */
val LocalAmbientTime = staticCompositionLocalOf<State<Float>> { mutableFloatStateOf(0f) }

@Composable
fun rememberAmbientTime(level: AmbientLevel): State<Float> {
    val time = remember { mutableFloatStateOf(0f) }
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    LaunchedEffect(level, lifecycle) {
        if (level == AmbientLevel.Off) return@LaunchedEffect
        val minFrameNs = if (level == AmbientLevel.Low) 32_000_000L else 0L
        lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) {
            val base = time.floatValue
            var start = -1L
            var last = 0L
            while (isActive) {
                withFrameNanos { now ->
                    if (start < 0) start = now
                    if (now - last >= minFrameNs) {
                        time.floatValue = base + (now - start) / 1_000_000_000f
                        last = now
                    }
                }
            }
        }
    }
    return time
}
