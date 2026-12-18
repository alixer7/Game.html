package com.aura.core.design.scene

import android.graphics.Bitmap
import androidx.compose.foundation.Canvas
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.quality.AmbientLevel
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.theme.MotionCategory
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.floor
import kotlin.math.max
import kotlin.math.pow
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.math.sqrt

/** Soft round light sprite shared by every glowing particle (tinted at draw time). */
internal object GlowSprite {
    val image: ImageBitmap by lazy {
        val n = 64
        val px = IntArray(n * n)
        for (y in 0 until n) for (x in 0 until n) {
            val dx = (x + 0.5f) / n * 2f - 1f
            val dy = (y + 0.5f) / n * 2f - 1f
            val d = sqrt(dx * dx + dy * dy)
            val a = if (d >= 1f) 0f else (1f - d).pow(2.2f)
            px[y * n + x] = ((a * 255).roundToInt() shl 24) or 0xFFFFFF
        }
        Bitmap.createBitmap(px, n, n, Bitmap.Config.ARGB_8888).asImageBitmap()
    }
}

private fun hash(i: Int, k: Int): Float {
    val v = sin(i * 12.9898 + k * 78.233 + 0.5) * 43758.5453
    return (v - floor(v)).toFloat()
}

private fun fract(v: Float) = v - floor(v)

/** Particles per page-sized area at density 1. */
private fun baseCount(kind: EffectKind) = when (kind) {
    EffectKind.Particles -> 46
    EffectKind.Fireflies -> 22
    EffectKind.Rain -> 90
    EffectKind.Snow -> 70
    EffectKind.Sparkles -> 18
    EffectKind.Bubbles -> 20
    EffectKind.Stars -> 120
    EffectKind.Dust -> 60
}

/**
 * Procedural environmental effects. Every particle is a pure function of time and its index, so
 * nothing is simulated or allocated per frame; the clock is read only in the draw phase. Without
 * ambient animation (Economy profile, reduced motion) a sparser still frame is drawn once and
 * cached by the layer.
 */
@Composable
fun ParticleField(kind: EffectKind, color: Color, density: Float, speed: Float, modifier: Modifier = Modifier) {
    val theme = Aura.theme
    val quality = theme.quality
    val animate = quality.ambient != AmbientLevel.Off && quality.particles > 0f && theme.motion.enabled(MotionCategory.Ambient)
    val factor = if (quality.particles > 0f) quality.particles else 0.4f
    val time = LocalAmbientTime.current
    val dark = theme.isDark
    val sparkle = remember { Path() }
    Canvas(modifier) {
        val t = if (animate) time.value * speed.coerceIn(0.1f, 4f) else 7.3f
        val area = (size.width * size.height) / (size.width * size.width * 2f)
        val n = (baseCount(kind) * density.coerceIn(0f, 3f) * factor * area.coerceIn(0.05f, 1.5f)).roundToInt()
        val unit = size.width / 400f
        for (i in 0 until n) drawParticle(kind, i, t, color, unit, dark, sparkle)
    }
}

private fun DrawScope.drawParticle(kind: EffectKind, i: Int, t: Float, color: Color, unit: Float, dark: Boolean, sparkle: Path) {
    val r1 = hash(i, 1); val r2 = hash(i, 2); val r3 = hash(i, 3); val r4 = hash(i, 4)
    val w = size.width; val h = size.height
    val tau = (2 * PI).toFloat()
    when (kind) {
        EffectKind.Particles -> {
            val y = fract(r3 - t * 0.012f * (0.4f + r4))
            val x = r1 + 0.02f * sin(t * 0.3f + r2 * tau)
            val a = (0.25f + 0.45f * r2) * (0.6f + 0.4f * sin(t * (0.6f + r4) + r1 * tau))
            drawCircle(color.copy(alpha = color.alpha * a), radius = (1.1f + 1.6f * r4) * unit, center = Offset(x * w, y * h))
        }
        EffectKind.Fireflies -> {
            val x = r1 + 0.05f * sin(t * (0.15f + 0.25f * r2) + r3 * tau)
            val y = r4 + 0.04f * cos(t * (0.12f + 0.22f * r3) + r1 * tau)
            val pulse = (0.5f + 0.5f * sin(t * (0.7f + r2) + r4 * 10f)).pow(2)
            val s = (9f + 7f * r3) * unit
            sprite(Offset(x * w, y * h), s, color, color.alpha * pulse * 0.9f, dark)
            drawCircle(Color.White.copy(alpha = pulse * 0.8f), radius = 1.2f * unit, center = Offset(x * w, y * h))
        }
        EffectKind.Rain -> {
            val y = fract(r2 + t * (0.55f + 0.35f * r3))
            val x = fract(r1 + y * 0.06f)
            val len = (10f + 9f * r4) * unit
            drawLine(color.copy(alpha = color.alpha * (0.22f + 0.25f * r3)), Offset(x * w, y * h), Offset(x * w - len * 0.1f, y * h - len), strokeWidth = 1.1f * unit, cap = StrokeCap.Round)
        }
        EffectKind.Snow -> {
            val y = fract(r2 + t * 0.035f * (0.6f + 0.6f * r3))
            val x = fract(r1 + 0.03f * sin(t * 0.7f * (0.5f + r4) + r3 * tau))
            drawCircle(color.copy(alpha = color.alpha * (0.55f + 0.35f * r4)), radius = (1.4f + 2.2f * r3) * unit, center = Offset(x * w, y * h))
        }
        EffectKind.Sparkles -> {
            val s = max(0f, sin(t * (0.5f + r3) + r4 * tau)).pow(3) * (5f + 5f * r2) * unit
            if (s < 0.3f) return
            val c = Offset(r1 * w, r2 * h)
            sparkle.reset()
            sparkle.moveTo(c.x, c.y - s); sparkle.quadraticTo(c.x, c.y, c.x + s, c.y)
            sparkle.quadraticTo(c.x, c.y, c.x, c.y + s); sparkle.quadraticTo(c.x, c.y, c.x - s, c.y)
            sparkle.quadraticTo(c.x, c.y, c.x, c.y - s); sparkle.close()
            sprite(c, s * 2.2f, color, color.alpha * 0.45f, dark)
            drawPath(sparkle, color.copy(alpha = color.alpha.coerceAtLeast(0.7f)))
        }
        EffectKind.Bubbles -> {
            val y = 1f - fract(r2 + t * 0.03f * (0.5f + r3))
            val x = r1 + 0.02f * sin(t + r4 * tau)
            val rad = (3f + 6f * r4) * unit
            val c = Offset(x * w, y * h)
            drawCircle(color.copy(alpha = color.alpha * 0.35f), radius = rad, center = c, style = Stroke(0.9f * unit))
            drawCircle(Color.White.copy(alpha = 0.35f), radius = rad * 0.22f, center = Offset(c.x - rad * 0.35f, c.y - rad * 0.35f))
        }
        EffectKind.Stars -> {
            val tw = 0.3f + 0.7f * (0.5f + 0.5f * sin(t * (0.4f + r3 * 1.4f) + r4 * tau))
            val c = Offset(r1 * w, r2 * r2 * h * 0.75f)
            val rad = (0.5f + 1.1f * r3 * r3) * unit
            drawCircle(color.copy(alpha = color.alpha * tw), radius = rad, center = c)
            if (r4 > 0.93f) sprite(c, rad * 9f, color, color.alpha * tw * 0.5f, dark)
        }
        EffectKind.Dust -> {
            val x = fract(r1 + t * 0.004f * (r3 - 0.5f))
            val y = fract(r2 + t * 0.003f * (r4 - 0.5f) + 0.01f * sin(t * 0.4f + r1 * tau))
            drawCircle(color.copy(alpha = color.alpha * (0.12f + 0.28f * r4)), radius = (0.7f + 1.1f * r3) * unit, center = Offset(x * w, y * h))
        }
    }
}

private fun DrawScope.sprite(center: Offset, size: Float, color: Color, alpha: Float, dark: Boolean) {
    if (alpha <= 0.01f || size < 0.5f) return
    val img = GlowSprite.image
    val s = size.roundToInt().coerceAtLeast(1)
    drawImage(
        img,
        srcOffset = IntOffset.Zero, srcSize = IntSize(img.width, img.height),
        dstOffset = IntOffset((center.x - s / 2f).roundToInt(), (center.y - s / 2f).roundToInt()), dstSize = IntSize(s, s),
        alpha = alpha.coerceIn(0f, 1f), colorFilter = ColorFilter.tint(color.copy(alpha = 1f), BlendMode.SrcIn),
        blendMode = if (dark) BlendMode.Plus else BlendMode.SrcOver, filterQuality = FilterQuality.Low,
    )
}
