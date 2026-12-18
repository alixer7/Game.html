package com.aura.tools.lumaexport

import com.aura.luma.rig.canvas.LBlend
import com.aura.luma.rig.canvas.LCap
import com.aura.luma.rig.canvas.LFill
import com.aura.luma.rig.canvas.LPaint
import com.aura.luma.rig.canvas.LPath
import com.aura.luma.rig.canvas.LStyle
import com.aura.luma.rig.canvas.LumaCanvas
import java.awt.AlphaComposite
import java.awt.BasicStroke
import java.awt.Color
import java.awt.Graphics2D
import java.awt.LinearGradientPaint
import java.awt.MultipleGradientPaint
import java.awt.Paint
import java.awt.RadialGradientPaint
import java.awt.Rectangle
import java.awt.RenderingHints
import java.awt.Shape
import java.awt.geom.AffineTransform
import java.awt.geom.Path2D
import java.awt.geom.Point2D
import java.awt.image.BufferedImage
import java.awt.image.DataBufferInt
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sqrt

/**
 * Java2D implementation of [LumaCanvas] used to export artwork. Blurred or blended primitives are
 * rendered into a scratch layer, blurred (3-pass box blur ≈ Gaussian) and composited with the
 * requested blend mode onto a premultiplied ARGB target.
 */
class Java2DCanvas(
    val image: BufferedImage,
    unitScale: Float,
    originX: Float,
    originY: Float,
) : LumaCanvas {
    init {
        require(image.type == BufferedImage.TYPE_INT_ARGB_PRE) { "Target must be TYPE_INT_ARGB_PRE" }
    }

    private val w = image.width
    private val h = image.height
    private val g: Graphics2D = image.createGraphics().apply { hints() }
    private val scratch = BufferedImage(w, h, BufferedImage.TYPE_INT_ARGB_PRE)
    private val dst = (image.raster.dataBuffer as DataBufferInt).data
    private val src = (scratch.raster.dataBuffer as DataBufferInt).data
    private val stack = ArrayDeque<AffineTransform>()
    private var tx = AffineTransform().apply { translate(originX.toDouble(), originY.toDouble()); scale(unitScale.toDouble(), unitScale.toDouble()) }

    private fun Graphics2D.hints() {
        setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        setRenderingHint(RenderingHints.KEY_STROKE_CONTROL, RenderingHints.VALUE_STROKE_PURE)
        setRenderingHint(RenderingHints.KEY_RENDERING, RenderingHints.VALUE_RENDER_QUALITY)
        setRenderingHint(RenderingHints.KEY_COLOR_RENDERING, RenderingHints.VALUE_COLOR_RENDER_QUALITY)
    }

    override fun save() { stack.addLast(AffineTransform(tx)) }
    override fun restore() { tx = stack.removeLast() }
    override fun translate(dx: Float, dy: Float) = tx.translate(dx.toDouble(), dy.toDouble())
    override fun rotate(degrees: Float) = tx.rotate(Math.toRadians(degrees.toDouble()))
    override fun scale(sx: Float, sy: Float) = tx.scale(sx.toDouble(), sy.toDouble())

    private fun toShape(p: LPath): Path2D.Float {
        val s = Path2D.Float()
        for (c in p.commands) when (c) {
            is LPath.MoveTo -> s.moveTo(c.x, c.y)
            is LPath.LineTo -> s.lineTo(c.x, c.y)
            is LPath.QuadTo -> s.quadTo(c.x1, c.y1, c.x, c.y)
            is LPath.CubicTo -> s.curveTo(c.x1, c.y1, c.x2, c.y2, c.x, c.y)
            LPath.Close -> s.closePath()
        }
        return s
    }

    private fun color(argb: Int, alpha: Float): Color {
        val a = (((argb ushr 24) and 0xFF) * alpha).roundToInt().coerceIn(0, 255)
        return Color((argb shr 16) and 0xFF, (argb shr 8) and 0xFF, argb and 0xFF, a)
    }

    private fun fractions(stops: FloatArray): FloatArray {
        val f = stops.copyOf()
        for (i in f.indices) {
            f[i] = f[i].coerceIn(0f, 1f)
            if (i > 0 && f[i] <= f[i - 1]) f[i] = min(1f, f[i - 1] + 1e-4f)
        }
        // Java2D requires strictly increasing values; nudge a trailing duplicate downwards.
        for (i in f.lastIndex downTo 1) if (f[i] <= f[i - 1]) f[i - 1] = f[i] - 1e-4f
        return f
    }

    private fun paintOf(fill: LFill, alpha: Float): Paint = when (fill) {
        is LFill.Solid -> color(fill.argb, alpha)
        is LFill.Linear -> {
            if (abs(fill.x1 - fill.x0) + abs(fill.y1 - fill.y0) < 1e-6f || fill.colors.size < 2) color(fill.colors.last(), alpha)
            else LinearGradientPaint(
                Point2D.Float(fill.x0, fill.y0), Point2D.Float(fill.x1, fill.y1), fractions(fill.stops),
                fill.colors.map { color(it, alpha) }.toTypedArray(), MultipleGradientPaint.CycleMethod.NO_CYCLE,
            )
        }
        is LFill.Radial -> if (fill.colors.size < 2) color(fill.colors.last(), alpha) else RadialGradientPaint(
            Point2D.Float(fill.cx, fill.cy), fill.radius, fractions(fill.stops),
            fill.colors.map { color(it, alpha) }.toTypedArray(), MultipleGradientPaint.CycleMethod.NO_CYCLE,
        )
    }

    override fun drawPath(path: LPath, paint: LPaint) {
        if (paint.alpha <= 0.001f) return
        val shape: Shape = toShape(path)
        val strokeShape = if (paint.style == LStyle.Stroke) {
            val cap = when (paint.cap) { LCap.Butt -> BasicStroke.CAP_BUTT; LCap.Round -> BasicStroke.CAP_ROUND; LCap.Square -> BasicStroke.CAP_SQUARE }
            BasicStroke(paint.strokeWidth, cap, BasicStroke.JOIN_ROUND).createStrokedShape(shape)
        } else shape
        val direct = paint.blur <= 0f && paint.blend == LBlend.Normal
        if (direct) {
            g.transform = tx
            g.composite = AlphaComposite.SrcOver
            g.paint = paintOf(paint.fill, paint.alpha)
            g.fill(strokeShape)
            return
        }
        // Layered path: render into scratch, blur, then blend.
        val scale = sqrt(abs(tx.determinant)).toFloat()
        val blurPx = paint.blur * scale
        val margin = ceil(blurPx * 2.2f).toInt() + 2
        val b: Rectangle = tx.createTransformedShape(strokeShape).bounds
        val x0 = max(0, b.x - margin); val y0 = max(0, b.y - margin)
        val x1 = min(w, b.x + b.width + margin); val y1 = min(h, b.y + b.height + margin)
        if (x1 <= x0 || y1 <= y0) return
        clear(x0, y0, x1, y1)
        val sg = scratch.createGraphics().apply { hints() }
        sg.transform = tx
        sg.paint = paintOf(paint.fill, paint.alpha)
        sg.fill(strokeShape)
        sg.dispose()
        if (blurPx >= 0.5f) {
            val r = max(1, (blurPx / 1.7f).roundToInt())
            repeat(3) { boxBlur(x0, y0, x1, y1, r) }
        }
        composite(x0, y0, x1, y1, paint.blend)
    }

    private fun clear(x0: Int, y0: Int, x1: Int, y1: Int) {
        for (y in y0 until y1) java.util.Arrays.fill(src, y * w + x0, y * w + x1, 0)
    }

    private val tmp = IntArray(max(w, h))

    private fun boxBlur(x0: Int, y0: Int, x1: Int, y1: Int, r: Int) {
        val div = 2 * r + 1
        // Horizontal
        for (y in y0 until y1) {
            val row = y * w
            var sa = 0; var sr = 0; var sg = 0; var sb = 0
            for (i in -r..r) { val p = src[row + (x0 + i).coerceIn(x0, x1 - 1)]; sa += p ushr 24; sr += (p shr 16) and 0xFF; sg += (p shr 8) and 0xFF; sb += p and 0xFF }
            for (x in x0 until x1) {
                tmp[x] = ((sa / div) shl 24) or ((sr / div) shl 16) or ((sg / div) shl 8) or (sb / div)
                val pOut = src[row + (x - r).coerceIn(x0, x1 - 1)]; val pIn = src[row + (x + r + 1).coerceIn(x0, x1 - 1)]
                sa += (pIn ushr 24) - (pOut ushr 24); sr += ((pIn shr 16) and 0xFF) - ((pOut shr 16) and 0xFF)
                sg += ((pIn shr 8) and 0xFF) - ((pOut shr 8) and 0xFF); sb += (pIn and 0xFF) - (pOut and 0xFF)
            }
            System.arraycopy(tmp, x0, src, row + x0, x1 - x0)
        }
        // Vertical
        for (x in x0 until x1) {
            var sa = 0; var sr = 0; var sg = 0; var sb = 0
            for (i in -r..r) { val p = src[(y0 + i).coerceIn(y0, y1 - 1) * w + x]; sa += p ushr 24; sr += (p shr 16) and 0xFF; sg += (p shr 8) and 0xFF; sb += p and 0xFF }
            for (y in y0 until y1) {
                tmp[y] = ((sa / div) shl 24) or ((sr / div) shl 16) or ((sg / div) shl 8) or (sb / div)
                val pOut = src[(y - r).coerceIn(y0, y1 - 1) * w + x]; val pIn = src[(y + r + 1).coerceIn(y0, y1 - 1) * w + x]
                sa += (pIn ushr 24) - (pOut ushr 24); sr += ((pIn shr 16) and 0xFF) - ((pOut shr 16) and 0xFF)
                sg += ((pIn shr 8) and 0xFF) - ((pOut shr 8) and 0xFF); sb += (pIn and 0xFF) - (pOut and 0xFF)
            }
            for (y in y0 until y1) src[y * w + x] = tmp[y]
        }
    }

    /** Blends the premultiplied scratch region onto the target. */
    private fun composite(x0: Int, y0: Int, x1: Int, y1: Int, blend: LBlend) {
        for (y in y0 until y1) {
            val row = y * w
            for (x in x0 until x1) {
                val s = src[row + x]
                val sa = s ushr 24
                if (sa == 0) continue
                val d = dst[row + x]
                val da = d ushr 24
                val sr = (s shr 16) and 0xFF; val sgc = (s shr 8) and 0xFF; val sb = s and 0xFF
                val dr = (d shr 16) and 0xFF; val dg = (d shr 8) and 0xFF; val db = d and 0xFF
                val out: Int = when (blend) {
                    LBlend.Normal -> {
                        val inv = 255 - sa
                        ((sa + da * inv / 255) shl 24) or ((sr + dr * inv / 255) shl 16) or ((sgc + dg * inv / 255) shl 8) or (sb + db * inv / 255)
                    }
                    LBlend.Add -> (min(255, sa + da) shl 24) or (min(255, sr + dr) shl 16) or (min(255, sgc + dg) shl 8) or min(255, sb + db)
                    LBlend.Screen -> ((sa + da - sa * da / 255) shl 24) or ((sr + dr - sr * dr / 255) shl 16) or ((sgc + dg - sgc * dg / 255) shl 8) or (sb + db - sb * db / 255)
                    LBlend.Multiply -> {
                        val ia = 255 - sa; val ida = 255 - da
                        fun ch(sc: Int, dc: Int) = min(255, (sc * dc + sc * ida + dc * ia) / 255)
                        (min(255, sa + da - sa * da / 255) shl 24) or (ch(sr, dr) shl 16) or (ch(sgc, dg) shl 8) or ch(sb, db)
                    }
                }
                dst[row + x] = out
            }
        }
    }

    fun dispose() = g.dispose()
}
