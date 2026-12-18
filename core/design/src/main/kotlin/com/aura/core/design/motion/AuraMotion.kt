package com.aura.core.design.motion

import androidx.compose.animation.core.FiniteAnimationSpec
import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.Easing
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.snap
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.runtime.Immutable
import com.aura.core.model.theme.EasingKind
import com.aura.core.model.theme.MotionCategory
import com.aura.core.model.theme.MotionSpec
import kotlin.math.roundToInt

/**
 * Resolved motion tokens: the theme's [MotionSpec] combined with reduced-motion preferences and the
 * system animator scale. All Aura animations obtain their specs here, so the Motion Studio settings
 * apply everywhere and reduced motion turns movement into short fades.
 */
@Immutable
data class AuraMotion(
    val spec: MotionSpec = MotionSpec(),
    val reduce: Boolean = false,
    val systemScale: Float = 1f,
) {
    fun enabled(category: MotionCategory): Boolean = !reduce && systemScale > 0f && spec.enabled(category)

    /** Speed multiplier for a category (higher = faster). */
    fun speed(category: MotionCategory): Float =
        (spec.speed * spec.scale(category) / systemScale.coerceAtLeast(0.1f)).coerceIn(0.2f, 5f)

    val intensity: Float get() = if (reduce) 0f else spec.intensity.coerceIn(0f, 2f)

    val easing: Easing get() = when (spec.easing) {
        EasingKind.Standard -> CubicBezierEasing(0.2f, 0f, 0f, 1f)
        EasingKind.Emphasized -> CubicBezierEasing(0.3f, 0f, 0f, 1f)
        EasingKind.Decelerate -> CubicBezierEasing(0f, 0f, 0f, 1f)
        EasingKind.Accelerate -> CubicBezierEasing(0.3f, 0f, 1f, 1f)
        EasingKind.Linear -> LinearEasing
        EasingKind.Custom -> spec.customEasing.let { c ->
            if (c.size == 4) CubicBezierEasing(c[0].coerceIn(0f, 1f), c[1], c[2].coerceIn(0f, 1f), c[3]) else CubicBezierEasing(0.2f, 0f, 0f, 1f)
        }
    }

    /** Interruptible physical motion. Damping follows the spec; intensity adds or removes overshoot. */
    fun <T> spring(category: MotionCategory = MotionCategory.Cards, visibilityThreshold: T? = null): FiniteAnimationSpec<T> {
        if (!enabled(category)) return snap()
        val s = speed(category)
        val damping = (spec.damping + (1f - intensity) * 0.15f).coerceIn(0.35f, 1f)
        return spring(dampingRatio = damping, stiffness = (spec.stiffness * s * s).coerceIn(30f, 20_000f), visibilityThreshold = visibilityThreshold)
    }

    fun durationMs(category: MotionCategory, baseMs: Int): Int =
        if (!enabled(category)) 0 else (baseMs / speed(category)).roundToInt().coerceAtLeast(1)

    fun <T> tween(category: MotionCategory, baseMs: Int, delayMs: Int = 0): FiniteAnimationSpec<T> =
        if (!enabled(category)) snap() else tween(durationMs(category, baseMs), (delayMs / speed(category)).roundToInt(), easing)

    /** Fades remain available under reduced motion (they do not move anything). */
    fun <T> fade(baseMs: Int = 160): FiniteAnimationSpec<T> = if (systemScale <= 0f) snap() else tween(if (reduce) 120 else (baseMs / spec.speed.coerceIn(0.2f, 5f)).roundToInt())

    fun staggerDelay(index: Int): Int = if (spec.stagger && !reduce) index.coerceIn(0, 14) * spec.staggerMs else 0
}
