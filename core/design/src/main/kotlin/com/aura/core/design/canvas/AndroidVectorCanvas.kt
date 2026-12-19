package com.aura.core.design.canvas

import android.graphics.BlendMode
import android.graphics.BlurMaskFilter
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RadialGradient
import android.graphics.Shader
import com.aura.core.graphics.VBlend
import com.aura.core.graphics.VCap
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import com.aura.core.graphics.VectorCanvas
import kotlin.math.abs
import kotlin.math.sqrt

/**
 * [VectorCanvas] on an Android [Canvas]: the same painters that produce Luma's exported artwork and
 * the theme previews draw on device. Painter units map to pixels through [unitScale].
 *
 * Blurred paints are drawn in pixel space: Android converts a blur radius to a sigma as
 * `0.577 r + 0.5` in the canvas's *local* units, so under the painter-unit scale that constant
 * alone would blur by half the page width. The wrapper therefore mirrors the transform it
 * applies, maps blurred shapes to pixels and gives the mask filter a radius in pixels, matching
 * the JVM renderer that produces the previews.
 */
class AndroidVectorCanvas(
    canvas: Canvas,
    unitScale: Float,
    originX: Float = 0f,
    originY: Float = 0f,
) : VectorCanvas {
    private var canvas: Canvas = canvas
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG or Paint.DITHER_FLAG)
    private val path = Path()
    private val devPath = Path()
    private var baseCount = 0
    /** Painter units to the canvas's space at construction (what this wrapper added). */
    private val matrix = Matrix()
    private val inverse = Matrix()
    private val values = FloatArray(9)
    private val stack = ArrayDeque<Matrix>()

    init {
        begin(canvas, unitScale, originX, originY)
    }

    /**
     * Points this wrapper at [canvas] for another frame, so a renderer that draws every frame (Luma)
     * reuses its paint, paths and matrices instead of allocating new ones. Call [finish] first.
     */
    fun begin(canvas: Canvas, unitScale: Float, originX: Float = 0f, originY: Float = 0f) {
        this.canvas = canvas
        stack.clear()
        baseCount = canvas.save()
        canvas.translate(originX, originY)
        canvas.scale(unitScale, unitScale)
        matrix.setTranslate(originX, originY)
        matrix.preScale(unitScale, unitScale)
    }

    override fun save() { canvas.save(); stack.addLast(Matrix(matrix)) }
    override fun restore() { canvas.restore(); stack.removeLastOrNull()?.let { matrix.set(it) } }
    override fun translate(dx: Float, dy: Float) { canvas.translate(dx, dy); matrix.preTranslate(dx, dy) }
    override fun rotate(degrees: Float) { canvas.rotate(degrees); matrix.preRotate(degrees) }
    override fun scale(sx: Float, sy: Float) { canvas.scale(sx, sy); matrix.preScale(sx, sy) }

    override fun drawPath(path: VPath, paint: VPaint) {
        toAndroid(path, this.path)
        draw(this.path, paint)
    }

    override fun drawOval(cx: Float, cy: Float, rx: Float, ry: Float, paint: VPaint) {
        if (paint.blur > 0f) {
            path.rewind()
            path.addOval(cx - rx, cy - ry, cx + rx, cy + ry, Path.Direction.CW)
            draw(path, paint)
        } else {
            configure(paint, 1f)
            canvas.drawOval(cx - rx, cy - ry, cx + rx, cy + ry, this.paint)
        }
    }

    override fun drawLine(x0: Float, y0: Float, x1: Float, y1: Float, paint: VPaint) {
        val p = paint.copy(style = VStyle.Stroke)
        if (p.blur > 0f) {
            path.rewind()
            path.moveTo(x0, y0)
            path.lineTo(x1, y1)
            draw(path, p)
        } else {
            configure(p, 1f)
            canvas.drawLine(x0, y0, x1, y1, this.paint)
        }
    }

    private fun draw(shape: Path, p: VPaint) {
        if (p.blur <= 0f) {
            configure(p, 1f)
            canvas.drawPath(shape, paint)
            return
        }
        matrix.getValues(values)
        val scale = sqrt(abs(values[Matrix.MSCALE_X] * values[Matrix.MSCALE_Y] - values[Matrix.MSKEW_X] * values[Matrix.MSKEW_Y])).coerceAtLeast(1e-6f)
        shape.transform(matrix, devPath)
        configure(p, scale)
        paint.shader?.setLocalMatrix(matrix)
        if (!matrix.invert(inverse)) return
        canvas.save()
        canvas.concat(inverse)
        canvas.drawPath(devPath, paint)
        canvas.restore()
    }

    /** Restores the canvas to the state it had before this wrapper was created. */
    fun finish() = canvas.restoreToCount(baseCount)

    /** [scale] converts painter units to the units the shape is drawn in (1 = painter units). */
    private fun configure(p: VPaint, scale: Float) {
        paint.reset()
        paint.isAntiAlias = true
        paint.isDither = true
        paint.style = if (p.style == VStyle.Stroke) Paint.Style.STROKE else Paint.Style.FILL
        paint.strokeWidth = p.strokeWidth * scale
        paint.strokeJoin = Paint.Join.ROUND
        paint.strokeCap = when (p.cap) {
            VCap.Butt -> Paint.Cap.BUTT
            VCap.Round -> Paint.Cap.ROUND
            VCap.Square -> Paint.Cap.SQUARE
        }
        val a = p.alpha.coerceIn(0f, 1f)
        when (val f = p.fill) {
            is VFill.Solid -> {
                paint.color = f.argb
                paint.alpha = (((f.argb ushr 24) and 0xFF) * a).toInt()
            }
            is VFill.Linear -> {
                paint.shader = LinearGradient(f.x0, f.y0, f.x1, f.y1, colors(f.colors), stops(f.stops, f.colors.size), Shader.TileMode.CLAMP)
                paint.alpha = (255 * a).toInt()
            }
            is VFill.Radial -> {
                paint.shader = RadialGradient(f.cx, f.cy, f.radius.coerceAtLeast(1e-4f), colors(f.colors), stops(f.stops, f.colors.size), Shader.TileMode.CLAMP)
                paint.alpha = (255 * a).toInt()
            }
        }
        when (p.blend) {
            VBlend.Normal -> Unit
            VBlend.Add -> paint.blendMode = BlendMode.PLUS
            VBlend.Screen -> paint.blendMode = BlendMode.SCREEN
            VBlend.Multiply -> paint.blendMode = BlendMode.MULTIPLY
        }
        if (p.blur > 0f) {
            val radiusPx = p.blur * scale
            if (radiusPx >= 0.5f) paint.maskFilter = BlurMaskFilter(radiusPx, BlurMaskFilter.Blur.NORMAL)
        }
    }

    companion object {
        private fun colors(c: IntArray) = if (c.size >= 2) c else intArrayOf(c.firstOrNull() ?: 0, c.firstOrNull() ?: 0)
        private fun stops(s: FloatArray, n: Int): FloatArray? = when {
            n < 2 -> floatArrayOf(0f, 1f)
            s.size == n -> s
            else -> null
        }

        fun toAndroid(src: VPath, dst: Path) {
            dst.rewind()
            for (c in src.commands) when (c) {
                is VPath.MoveTo -> dst.moveTo(c.x, c.y)
                is VPath.LineTo -> dst.lineTo(c.x, c.y)
                is VPath.QuadTo -> dst.quadTo(c.x1, c.y1, c.x, c.y)
                is VPath.CubicTo -> dst.cubicTo(c.x1, c.y1, c.x2, c.y2, c.x, c.y)
                VPath.Close -> dst.close()
            }
        }
    }
}
