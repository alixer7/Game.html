package com.aura.core.design.lighting

import android.graphics.BlurMaskFilter
import androidx.compose.foundation.Canvas
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.addOutline
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.asAndroidPath
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.quality.AmbientLevel
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.AmbientLight
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.roundToInt
import kotlin.math.sin

/**
 * Neon light that bleeds onto whatever is behind an element: a blurred, tinted copy of the shape.
 * Respects the theme's glow and bleed controls.
 */
fun Modifier.neonGlow(color: Color, shape: Shape, radius: Dp = 18.dp, intensity: Float = 0.6f, enabled: Boolean = true): Modifier =
    if (!enabled || intensity <= 0.01f) this else drawWithCache {
        val path = Path().apply { addOutline(shape.createOutline(size, layoutDirection, this@drawWithCache)) }.asAndroidPath()
        val paint = android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply {
            this.color = color.toArgb()
            alpha = (intensity.coerceIn(0f, 1f) * color.alpha * 255).roundToInt()
            maskFilter = BlurMaskFilter(radius.toPx().coerceAtLeast(1f), BlurMaskFilter.Blur.NORMAL)
        }
        onDrawBehind { drawIntoCanvas { it.nativeCanvas.drawPath(path, paint) } }
    }

/**
 * The theme's ambient lights: soft coloured light pools that slowly drift. Additive on dark
 * palettes, gentle translucent tints on light ones (additive light vanishes on white).
 */
@Composable
fun AmbientLights(lights: List<AmbientLight>, modifier: Modifier = Modifier) {
    val theme = Aura.theme
    val time = LocalAmbientTime.current
    val animate = theme.quality.ambient != AmbientLevel.Off && theme.motion.enabled(com.aura.core.model.theme.MotionCategory.Ambient)
    val strength = theme.lighting.ambient.coerceIn(0f, 2f)
    if (lights.isEmpty() || strength <= 0.01f) return
    val resolved = lights.map { theme.color(it.color) to it }
    val dark = theme.isDark
    Canvas(modifier) {
        val t = if (animate) time.value else 0f
        for ((c, l) in resolved) {
            val phase = (2 * PI * t / l.periodSec.coerceAtLeast(1f)).toFloat()
            val cx = (l.x + l.drift * sin(phase)) * size.width
            val cy = (l.y + l.drift * cos(phase * 0.8f)) * size.height
            val r = l.radius * max(size.width, size.height)
            val a = (l.intensity * strength * (if (dark) 0.75f else 0.35f)).coerceIn(0f, 1f)
            drawCircle(
                Brush.radialGradient(listOf(c.copy(alpha = a), c.copy(alpha = a * 0.35f), Color.Transparent), Offset(cx, cy), r.coerceAtLeast(1f)),
                radius = r, center = Offset(cx, cy), blendMode = if (dark) BlendMode.Plus else BlendMode.SrcOver,
            )
        }
    }
}
