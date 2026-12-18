package com.aura.core.design.components

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.R
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MotionCategory
import kotlin.math.sin

/** Circular gauge with a lit arc; [progress] in 0..1. */
@Composable
fun ProgressRing(
    progress: Float,
    modifier: Modifier = Modifier,
    color: Color = Aura.colors.primary,
    secondColor: Color? = null,
    track: Color = Aura.colors.outline.copy(alpha = 0.2f),
    stroke: Dp = 8.dp,
    size: Dp = 96.dp,
    content: @Composable BoxScope.() -> Unit = {},
) {
    val theme = Aura.theme
    val p by animateFloatAsState(progress.coerceIn(0f, 1f), theme.motion.spring(MotionCategory.Widgets), label = "ring")
    val glow = theme.lighting.glow.coerceIn(0f, 2f)
    Box(modifier.size(size).semantics { progressBarRangeInfo = ProgressBarRangeInfo(progress.coerceIn(0f, 1f), 0f..1f) }, contentAlignment = Alignment.Center) {
        Canvas(Modifier.matchParentSize()) {
            val sw = stroke.toPx()
            val inset = sw / 2f + sw * 0.6f
            val arcSize = Size(this.size.width - inset * 2, this.size.height - inset * 2)
            val tl = Offset(inset, inset)
            drawArc(track, -90f, 360f, false, tl, arcSize, style = Stroke(sw, cap = StrokeCap.Round))
            if (p > 0.001f) {
                val brush = if (secondColor != null) Brush.sweepGradient(listOf(color, secondColor, color)) else androidx.compose.ui.graphics.SolidColor(color)
                if (glow > 0.05f) drawArc(color.copy(alpha = 0.22f * glow.coerceAtMost(1f)), -90f, 360f * p, false, tl, arcSize, style = Stroke(sw * 2.2f, cap = StrokeCap.Round))
                drawArc(brush, -90f, 360f * p, false, tl, arcSize, style = Stroke(sw, cap = StrokeCap.Round))
            }
        }
        content()
    }
}

/** Horizontal illuminated meter (storage, memory, battery). */
@Composable
fun LinearMeter(progress: Float, modifier: Modifier = Modifier, color: Color = Aura.colors.primary, secondColor: Color? = null, height: Dp = 8.dp) {
    val theme = Aura.theme
    val p by animateFloatAsState(progress.coerceIn(0f, 1f), theme.motion.spring(MotionCategory.Widgets), label = "meter")
    val track = theme.colors.outline.copy(alpha = 0.2f)
    Box(
        modifier.fillMaxWidth().height(height)
            .semantics { progressBarRangeInfo = ProgressBarRangeInfo(progress.coerceIn(0f, 1f), 0f..1f) }
            .drawBehind {
                val r = CornerRadius(size.height / 2f)
                drawRoundRect(track, cornerRadius = r)
                val w = size.width * p
                if (w > 0.5f) {
                    val x = if (layoutDirection == LayoutDirection.Rtl) size.width - w else 0f
                    drawRoundRect(color.copy(alpha = 0.25f), Offset(x, -size.height * 0.35f), Size(w, size.height * 1.7f), CornerRadius(size.height))
                    drawRoundRect(if (secondColor != null) Brush.horizontalGradient(listOf(color, secondColor)) else androidx.compose.ui.graphics.SolidColor(color), Offset(x, 0f), Size(w, size.height), r)
                }
            },
    )
}

/** Three softly pulsing dots for waiting states; static under reduced motion. */
@Composable
fun LoadingDots(modifier: Modifier = Modifier, color: Color = Aura.colors.primary) {
    val time = LocalAmbientTime.current
    val motion = Aura.motion
    val label = stringResource(R.string.aura_loading)
    Row(modifier.semantics { contentDescription = label }, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        repeat(3) { i ->
            Box(
                Modifier.size(8.dp).graphicsLayer {
                    val t = if (motion.enabled(MotionCategory.Feedback)) time.value else 0f
                    val k = 0.5f + 0.5f * sin(t * 5f - i * 0.9f)
                    alpha = 0.35f + 0.65f * k
                    scaleX = 0.75f + 0.25f * k; scaleY = scaleX
                }.drawBehind { drawCircle(color) },
            )
        }
    }
}
