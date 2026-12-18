package com.aura.core.design.scene

import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.Stable
import androidx.compose.runtime.State
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import java.time.LocalTime
import kotlin.math.atan2
import kotlin.math.sqrt

/**
 * Device tilt for parallax, each axis in -1..1 relative to how the phone is being held (the neutral
 * position slowly follows the user's grip, so holding the phone at any angle reads as centred).
 * Read [x] and [y] inside graphicsLayer or draw blocks so tilt only re-renders layer transforms.
 */
@Stable
class ParallaxState internal constructor() {
    internal val xs = mutableFloatStateOf(0f)
    internal val ys = mutableFloatStateOf(0f)
    val x: Float get() = xs.floatValue
    val y: Float get() = ys.floatValue

    internal fun reset() { xs.floatValue = 0f; ys.floatValue = 0f }
}

/** Tilt range mapped to the full -1..1 output. */
private const val MAX_TILT_RAD = 0.32f

/**
 * Listens to the game rotation vector (gyroscope + accelerometer, no magnetometer) only while the
 * host is resumed and [enabled]; nothing is registered with the launcher hidden or the screen off.
 */
@Composable
fun rememberParallax(enabled: Boolean): ParallaxState {
    val state = remember { ParallaxState() }
    val context = LocalContext.current
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    LaunchedEffect(enabled, lifecycle) {
        state.reset()
        if (!enabled) return@LaunchedEffect
        val sm = context.getSystemService(SensorManager::class.java) ?: return@LaunchedEffect
        val rotation = sm.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR)
        val sensor = rotation ?: sm.getDefaultSensor(Sensor.TYPE_ACCELEROMETER) ?: return@LaunchedEffect
        lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) {
            val matrix = FloatArray(9)
            val orientation = FloatArray(3)
            var basePitch = Float.NaN
            var baseRoll = 0f
            var lastNs = 0L
            val listener = object : SensorEventListener {
                override fun onSensorChanged(e: SensorEvent) {
                    val pitch: Float
                    val roll: Float
                    if (e.sensor.type == Sensor.TYPE_GAME_ROTATION_VECTOR) {
                        SensorManager.getRotationMatrixFromVector(matrix, e.values)
                        SensorManager.getOrientation(matrix, orientation)
                        pitch = orientation[1]; roll = orientation[2]
                    } else {
                        val (ax, ay, az) = Triple(e.values[0], e.values[1], e.values[2])
                        pitch = atan2(ay, sqrt(ax * ax + az * az)); roll = atan2(-ax, az)
                    }
                    if (basePitch.isNaN()) { basePitch = pitch; baseRoll = roll; lastNs = e.timestamp; return }
                    val dt = ((e.timestamp - lastNs) / 1e9f).coerceIn(0f, 0.2f)
                    lastNs = e.timestamp
                    // The neutral grip drifts toward the current one with a ~2.5 s time constant.
                    val follow = (dt / 2.5f).coerceIn(0f, 1f)
                    basePitch += (pitch - basePitch) * follow
                    baseRoll += (wrap(roll - baseRoll)) * follow
                    val tx = (wrap(roll - baseRoll) / MAX_TILT_RAD).coerceIn(-1f, 1f)
                    val ty = ((pitch - basePitch) / MAX_TILT_RAD).coerceIn(-1f, 1f)
                    // Light smoothing removes sensor jitter without adding visible lag.
                    state.xs.floatValue += (tx - state.xs.floatValue) * 0.35f
                    state.ys.floatValue += (ty - state.ys.floatValue) * 0.35f
                }

                override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit
            }
            sm.registerListener(listener, sensor, SensorManager.SENSOR_DELAY_GAME)
            try { awaitCancellation() } finally {
                sm.unregisterListener(listener)
                state.reset()
            }
        }
    }
    return state
}

private fun wrap(a: Float): Float {
    var v = a
    while (v > Math.PI) v -= (2 * Math.PI).toFloat()
    while (v < -Math.PI) v += (2 * Math.PI).toFloat()
    return v
}

/** Fraction of the local day (0 = midnight, 0.5 = noon). */
fun currentDayPhase(): Float = LocalTime.now().toSecondOfDay() / 86_400f

/**
 * The time of day for time-following artwork and lighting, refreshed each minute while the host is
 * started. Artwork re-renders only when its 5-minute bucket changes.
 */
@Composable
fun rememberDayPhase(): State<Float> {
    val state = remember { mutableFloatStateOf(currentDayPhase()) }
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    LaunchedEffect(lifecycle) {
        lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (isActive) {
                state.floatValue = currentDayPhase()
                delay(60_000L - System.currentTimeMillis() % 60_000L + 50L)
            }
        }
    }
    return state
}
