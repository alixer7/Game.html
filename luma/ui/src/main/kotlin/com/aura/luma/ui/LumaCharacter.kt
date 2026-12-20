package com.aura.luma.ui

import android.graphics.Canvas
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.Spacer
import androidx.compose.runtime.Composable
import com.aura.core.design.motion.LocalContentVisible
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalViewConfiguration
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.IntSize
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import com.aura.core.design.canvas.AndroidVectorCanvas
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.PerformanceProfile
import com.aura.luma.rig.LumaEvent
import com.aura.luma.rig.LumaPainter
import com.aura.luma.rig.LumaState
import com.aura.luma.rig.LumaStyle
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlin.math.min

/**
 * Draws Luma from [puppet] every frame while this composable is on screen and its lifecycle is
 * started. The loop stops while she is hidden or the screen is not visible, and slows to a
 * dozen frames a second while she sleeps.
 *
 * @param fill share of the box the figure's full extent (halo and effects included) occupies.
 * @param maxFps frame-rate cap for small or secondary renderings (0 = every display frame).
 * @param interactive taps poke her and a held finger draws her gaze.
 */
@Composable
fun LumaCharacter(
    puppet: LumaPuppet,
    modifier: Modifier = Modifier,
    fill: Float = 1f,
    maxFps: Int = 0,
    interactive: Boolean = true,
    description: String? = null,
    onTap: (() -> Unit)? = null,
) {
    val dark = Aura.colors.isDark
    val quality = Aura.quality
    val motion = Aura.motion
    val glow = quality.blur
    val style = remember(dark, glow) { LumaStyle(darkBackground = dark, blur = glow, glowScale = if (dark) 1f else 0.85f) }
    val cap = when {
        maxFps > 0 -> maxFps
        quality.profile == PerformanceProfile.Economy -> 60
        else -> 0
    }
    SideEffect {
        val animator = puppet.controller.animator
        animator.reducedMotion = motion.reduce
        animator.motionScale = if (motion.reduce) 0.35f else motion.intensity.coerceIn(0.35f, 1.5f)
    }

    val lifecycle = LocalLifecycleOwner.current.lifecycle
    val visible = LocalContentVisible.current
    LaunchedEffect(puppet, cap, visible) {
        if (!visible) return@LaunchedEffect
        lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (true) {
                if (puppet.hidden) puppet.state.first { it != LumaState.Hidden }
                androidx.compose.runtime.withFrameNanos { puppet.advance(it) }
                val gapMs = when {
                    puppet.state.value == LumaState.Sleeping -> 80L
                    cap > 0 -> 1000L / cap - 4L
                    else -> 0L
                }
                if (gapMs > 0) delay(gapMs)
            }
        }
    }

    val canvasHolder = remember { CanvasHolder() }
    val tap = rememberUpdatedState(onTap)
    val touch = if (!interactive) Modifier else Modifier.pointerInput(puppet) {
        val slop = viewConfiguration.touchSlop
        awaitEachGesture {
            val down = awaitFirstDown(requireUnconsumed = false)
            puppet.handle(look(down.position, size, fill))
            var moved = false
            while (true) {
                val event = awaitPointerEvent()
                val change = event.changes.firstOrNull { it.id == down.id } ?: break
                if (!change.pressed) {
                    puppet.handle(LumaEvent.LookAway)
                    if (!moved) {
                        val (x, y) = units(change.position, size, fill)
                        puppet.handle(LumaEvent.Tap(x, y))
                        tap.value?.invoke()
                    }
                    break
                }
                if ((change.position - down.position).getDistance() > slop) moved = true
                puppet.handle(look(change.position, size, fill))
            }
        }
    }
    val semantics = if (description == null) Modifier else Modifier.semantics { contentDescription = description }
    Spacer(
        modifier.then(semantics).then(touch).drawBehind {
            puppet.frame.longValue // Redraw on every advanced frame.
            drawLuma(puppet, style, fill, canvasHolder)
        },
    )
}

private class CanvasHolder { var canvas: AndroidVectorCanvas? = null }

private fun DrawScope.drawLuma(puppet: LumaPuppet, style: LumaStyle, fill: Float, holder: CanvasHolder) {
    val box = min(size.width, size.height)
    if (box <= 0f) return
    val unit = box * fill / (2f * LumaPainter.EXTENT)
    drawIntoCanvas { c ->
        val native: Canvas = c.nativeCanvas
        val vc = holder.canvas?.also { it.begin(native, unit, size.width / 2f, size.height / 2f) }
            ?: AndroidVectorCanvas(native, unit, size.width / 2f, size.height / 2f).also { holder.canvas = it }
        try {
            LumaPainter.paint(vc, puppet.pose, style)
        } finally {
            vc.finish()
        }
    }
}

/** A pointer position as character units around the body centre. */
private fun units(p: Offset, size: IntSize, fill: Float): Pair<Float, Float> {
    val box = min(size.width, size.height).coerceAtLeast(1)
    val unit = box * fill / (2f * LumaPainter.EXTENT)
    return (p.x - size.width / 2f) / unit to (p.y - size.height / 2f) / unit
}

private fun look(p: Offset, size: IntSize, fill: Float): LumaEvent {
    val (x, y) = units(p, size, fill)
    return LumaEvent.LookAt(x, y)
}

/**
 * Luma in a widget or another small place: the same character as on her page (one puppet), no
 * touch handling of her own, and at most 30 frames per second.
 */
@Composable
fun LumaAvatar(session: LumaSession, modifier: Modifier = Modifier) {
    DisposableEffect(session) {
        val release = session.appear(Surface.Widget)
        onDispose { release() }
    }
    LumaCharacter(session.puppet, modifier, fill = 0.96f, maxFps = 30, interactive = false)
}
