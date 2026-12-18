package com.aura.core.design.scene

import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VectorCanvas
import com.aura.core.model.theme.GradientKind
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.LightingSpec
import com.aura.core.model.theme.Palette
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.sin

/**
 * Painting of the simple layer contents (gradients, solid fills, lights) in layer units (width = 1,
 * height = aspect). Shared by the live renderer and the backdrop snapshot so both match exactly.
 */
object ScenePaint {
    fun gradient(canvas: VectorCanvas, g: GradientSpec, palette: Palette, lighting: LightingSpec, aspect: Float) {
        if (g.stops.isEmpty()) return
        val colors = g.stops.map { palette.resolve(it.color, lighting).argb }.toIntArray()
        val stops = g.stops.map { it.offset.coerceIn(0f, 1f) }.toFloatArray()
        val fill = when (g.kind) {
            GradientKind.Radial, GradientKind.Sweep -> VFill.Radial(g.centerX, g.centerY * aspect, g.radius * max(1f, aspect), colors, stops)
            GradientKind.Linear -> {
                val a = Math.toRadians(g.angle.toDouble())
                val dx = cos(a).toFloat() * 0.5f
                val dy = sin(a).toFloat() * 0.5f * aspect
                VFill.Linear(0.5f - dx, aspect / 2f - dy, 0.5f + dx, aspect / 2f + dy, colors, stops)
            }
        }
        canvas.drawPath(VPath().addRoundRect(0f, 0f, 1f, aspect, 0f), VPaint(fill))
    }

    fun solid(canvas: VectorCanvas, argb: Int, aspect: Float) =
        canvas.drawPath(VPath().addRoundRect(0f, 0f, 1f, aspect, 0f), VPaint.solid(argb))

    fun light(canvas: VectorCanvas, argb: Int, intensity: Float, falloff: Float, aspect: Float) {
        val r = max(1f, aspect) * 0.5f * falloff.coerceIn(0.1f, 3f)
        val center = (((argb ushr 24) * (0.6f * intensity).coerceIn(0f, 1f)).toInt() shl 24) or (argb and 0xFFFFFF)
        canvas.drawOval(0.5f, aspect / 2f, 0.5f, aspect / 2f, VPaint(VFill.Radial(0.5f, aspect / 2f, r, intArrayOf(center, argb and 0xFFFFFF), floatArrayOf(0f, 1f))))
    }
}
