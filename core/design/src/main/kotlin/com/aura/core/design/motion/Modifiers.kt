package com.aura.core.design.motion

import androidx.compose.animation.core.Animatable
import androidx.compose.foundation.interaction.InteractionSource
import androidx.compose.foundation.interaction.PressInteraction
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.composed
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.unit.dp
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MotionCategory
import kotlinx.coroutines.launch
import kotlin.math.hypot
import kotlin.math.max

/**
 * Touch response shared by every pressable Aura element: spring scale, 3D tilt toward the finger,
 * or a light ripple that spreads from the touch point. Interruptible and reduced-motion aware.
 */
fun Modifier.pressFeedback(
    interactionSource: InteractionSource,
    feedback: PressFeedback = PressFeedback.Scale,
    enabled: Boolean = true,
    rippleColor: Color? = null,
): Modifier = composed {
    if (!enabled || feedback == PressFeedback.None) return@composed this
    val motion = Aura.motion
    val primary = Aura.colors.primary
    val scale = remember { Animatable(1f) }
    val tiltX = remember { Animatable(0f) }
    val tiltY = remember { Animatable(0f) }
    val ripple = remember { Animatable(0f) }
    val rippleAlpha = remember { Animatable(0f) }
    var origin by remember { mutableStateOf(Offset.Unspecified) }
    var size by remember { mutableStateOf(androidx.compose.ui.geometry.Size.Zero) }
    val pressedScale = 1f - 0.045f * motion.intensity.coerceIn(0f, 1.5f)
    val useRipple = feedback == PressFeedback.Ripple || (feedback == PressFeedback.Glow && motion.spec.ripples)

    LaunchedEffect(interactionSource, feedback, motion) {
        interactionSource.interactions.collect { interaction ->
            when (interaction) {
                is PressInteraction.Press -> {
                    origin = interaction.pressPosition
                    if (feedback == PressFeedback.Scale || feedback == PressFeedback.Tilt || feedback == PressFeedback.Glow) {
                        launch { scale.animateTo(pressedScale, motion.spring(MotionCategory.Feedback)) }
                    }
                    if (feedback == PressFeedback.Tilt && size.width > 0f && motion.enabled(MotionCategory.Feedback)) {
                        val nx = (interaction.pressPosition.x / size.width - 0.5f) * 2f
                        val ny = (interaction.pressPosition.y / size.height - 0.5f) * 2f
                        launch { tiltY.animateTo(nx * 7f * motion.intensity, motion.spring(MotionCategory.Feedback)) }
                        launch { tiltX.animateTo(-ny * 7f * motion.intensity, motion.spring(MotionCategory.Feedback)) }
                    }
                    if (useRipple) {
                        launch {
                            ripple.snapTo(0f); rippleAlpha.snapTo(0.28f)
                            ripple.animateTo(1f, motion.tween(MotionCategory.Feedback, 520))
                        }
                    }
                }
                is PressInteraction.Release, is PressInteraction.Cancel -> {
                    launch { scale.animateTo(1f, motion.spring(MotionCategory.Feedback)) }
                    launch { tiltX.animateTo(0f, motion.spring(MotionCategory.Feedback)) }
                    launch { tiltY.animateTo(0f, motion.spring(MotionCategory.Feedback)) }
                    if (useRipple) launch { rippleAlpha.animateTo(0f, motion.fade(420)) }
                }
            }
        }
    }
    this
        .graphicsLayer {
            scaleX = scale.value; scaleY = scale.value
            rotationX = tiltX.value; rotationY = tiltY.value
            cameraDistance = 12f * density
        }
        .drawWithContent {
            size = this.size
            drawContent()
            val a = rippleAlpha.value
            if (useRipple && a > 0.001f && origin != Offset.Unspecified) {
                val maxR = max(hypot(origin.x, origin.y), hypot(this.size.width - origin.x, this.size.height - origin.y))
                val r = (maxR * (0.15f + 0.85f * ripple.value)).coerceAtLeast(1f)
                val c = rippleColor ?: primary
                drawCircle(
                    Brush.radialGradient(listOf(c.copy(alpha = a), c.copy(alpha = a * 0.4f), Color.Transparent), origin, r),
                    radius = r, center = origin, blendMode = BlendMode.SrcOver,
                )
            }
        }
}

/** Staggered entrance (fade + rise) used by lists and card grids. */
fun Modifier.staggeredEntrance(index: Int, category: MotionCategory = MotionCategory.Cards): Modifier = composed {
    val motion = Aura.motion
    val alpha = remember { Animatable(if (motion.enabled(category)) 0f else 1f) }
    val rise = remember { Animatable(if (motion.enabled(category)) 1f else 0f) }
    LaunchedEffect(Unit) {
        val delay = motion.staggerDelay(index)
        launch { alpha.animateTo(1f, motion.tween(category, 260, delay)) }
        launch { rise.animateTo(0f, motion.tween(category, 420, delay)) }
    }
    val dist = 18.dp
    this.graphicsLayer {
        this.alpha = alpha.value
        translationY = rise.value * dist.toPx()
    }
}
