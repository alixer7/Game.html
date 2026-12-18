package com.aura.luma.rig.canvas

/**
 * Minimal vector drawing API that Luma's painter targets. Implemented by the Compose renderer in the
 * app and by Java2D / SVG back-ends in the artwork exporter, so all artwork comes from one source.
 *
 * Coordinates are character units; the back-end maps them to pixels. Blur radii are character units.
 */
interface LumaCanvas {
    fun save()
    fun restore()
    fun translate(dx: Float, dy: Float)
    /** Rotates around the current origin. */
    fun rotate(degrees: Float)
    fun scale(sx: Float, sy: Float)
    fun drawPath(path: LPath, paint: LPaint)

    fun drawOval(cx: Float, cy: Float, rx: Float, ry: Float, paint: LPaint) =
        drawPath(LPath().addOval(cx, cy, rx, ry), paint)

    fun drawCircle(cx: Float, cy: Float, r: Float, paint: LPaint) = drawOval(cx, cy, r, r, paint)

    fun drawLine(x0: Float, y0: Float, x1: Float, y1: Float, paint: LPaint) =
        drawPath(LPath().moveTo(x0, y0).lineTo(x1, y1), paint)
}

inline fun LumaCanvas.withSave(block: LumaCanvas.() -> Unit) {
    save()
    try { block() } finally { restore() }
}

/** Path made of absolute commands. */
class LPath {
    sealed interface Cmd
    data class MoveTo(val x: Float, val y: Float) : Cmd
    data class LineTo(val x: Float, val y: Float) : Cmd
    data class QuadTo(val x1: Float, val y1: Float, val x: Float, val y: Float) : Cmd
    data class CubicTo(val x1: Float, val y1: Float, val x2: Float, val y2: Float, val x: Float, val y: Float) : Cmd
    data object Close : Cmd

    val commands = ArrayList<Cmd>(16)

    fun moveTo(x: Float, y: Float) = apply { commands += MoveTo(x, y) }
    fun lineTo(x: Float, y: Float) = apply { commands += LineTo(x, y) }
    fun quadTo(x1: Float, y1: Float, x: Float, y: Float) = apply { commands += QuadTo(x1, y1, x, y) }
    fun cubicTo(x1: Float, y1: Float, x2: Float, y2: Float, x: Float, y: Float) = apply { commands += CubicTo(x1, y1, x2, y2, x, y) }
    fun close() = apply { commands += Close }

    /** Ellipse as four cubic arcs (kappa approximation). */
    fun addOval(cx: Float, cy: Float, rx: Float, ry: Float) = apply {
        val k = 0.5522848f
        moveTo(cx + rx, cy)
        cubicTo(cx + rx, cy + ry * k, cx + rx * k, cy + ry, cx, cy + ry)
        cubicTo(cx - rx * k, cy + ry, cx - rx, cy + ry * k, cx - rx, cy)
        cubicTo(cx - rx, cy - ry * k, cx - rx * k, cy - ry, cx, cy - ry)
        cubicTo(cx + rx * k, cy - ry, cx + rx, cy - ry * k, cx + rx, cy)
        close()
    }

    fun addRoundRect(left: Float, top: Float, right: Float, bottom: Float, r: Float) = apply {
        val rr = minOf(r, (right - left) / 2f, (bottom - top) / 2f)
        val k = 0.5522848f * rr
        moveTo(left + rr, top)
        lineTo(right - rr, top)
        cubicTo(right - rr + k, top, right, top + rr - k, right, top + rr)
        lineTo(right, bottom - rr)
        cubicTo(right, bottom - rr + k, right - rr + k, bottom, right - rr, bottom)
        lineTo(left + rr, bottom)
        cubicTo(left + rr - k, bottom, left, bottom - rr + k, left, bottom - rr)
        lineTo(left, top + rr)
        cubicTo(left, top + rr - k, left + rr - k, top, left + rr, top)
        close()
    }

    /**
     * Smooth outline through sample points using midpoint quadratic segments (C1-continuous), used
     * for organic shapes built from sampled centre lines (tail, fins).
     */
    fun smoothThrough(xs: FloatArray, ys: FloatArray, closed: Boolean = true) = apply {
        val n = xs.size
        if (n < 3) return@apply
        if (closed) {
            moveTo((xs[n - 1] + xs[0]) / 2f, (ys[n - 1] + ys[0]) / 2f)
            for (i in 0 until n) {
                val j = (i + 1) % n
                quadTo(xs[i], ys[i], (xs[i] + xs[j]) / 2f, (ys[i] + ys[j]) / 2f)
            }
            close()
        } else {
            moveTo(xs[0], ys[0])
            for (i in 1 until n - 1) quadTo(xs[i], ys[i], (xs[i] + xs[i + 1]) / 2f, (ys[i] + ys[i + 1]) / 2f)
            lineTo(xs[n - 1], ys[n - 1])
        }
    }

    /** Returns a copy with every point transformed (used for mirrored, symmetric parts). */
    fun map(fx: (Float, Float) -> Pair<Float, Float>): LPath {
        val out = LPath()
        for (c in commands) {
            out.commands += when (c) {
                is MoveTo -> fx(c.x, c.y).let { MoveTo(it.first, it.second) }
                is LineTo -> fx(c.x, c.y).let { LineTo(it.first, it.second) }
                is QuadTo -> { val a = fx(c.x1, c.y1); val b = fx(c.x, c.y); QuadTo(a.first, a.second, b.first, b.second) }
                is CubicTo -> { val a = fx(c.x1, c.y1); val b = fx(c.x2, c.y2); val d = fx(c.x, c.y); CubicTo(a.first, a.second, b.first, b.second, d.first, d.second) }
                Close -> Close
            }
        }
        return out
    }
}

enum class LStyle { Fill, Stroke }
enum class LCap { Butt, Round, Square }
enum class LBlend { Normal, Add, Screen, Multiply }

sealed interface LFill {
    data class Solid(val argb: Int) : LFill
    data class Linear(val x0: Float, val y0: Float, val x1: Float, val y1: Float, val colors: IntArray, val stops: FloatArray) : LFill
    data class Radial(val cx: Float, val cy: Float, val radius: Float, val colors: IntArray, val stops: FloatArray) : LFill
}

data class LPaint(
    val fill: LFill,
    val style: LStyle = LStyle.Fill,
    val strokeWidth: Float = 0.01f,
    val cap: LCap = LCap.Round,
    val alpha: Float = 1f,
    val blend: LBlend = LBlend.Normal,
    /** Gaussian blur radius in character units (0 = sharp). */
    val blur: Float = 0f,
) {
    companion object {
        fun solid(argb: Int, alpha: Float = 1f) = LPaint(LFill.Solid(argb), alpha = alpha)
        fun stroke(argb: Int, width: Float, alpha: Float = 1f, cap: LCap = LCap.Round) =
            LPaint(LFill.Solid(argb), LStyle.Stroke, width, cap, alpha)
        fun glow(argb: Int, blur: Float, alpha: Float = 1f, blend: LBlend = LBlend.Add) =
            LPaint(LFill.Solid(argb), alpha = alpha, blend = blend, blur = blur)
    }
}

/** Colour helpers for packed ARGB ints. */
object LColor {
    fun argb(a: Float, r: Float, g: Float, b: Float): Int =
        ((a.coerceIn(0f, 1f) * 255f + 0.5f).toInt() shl 24) or
            ((r.coerceIn(0f, 1f) * 255f + 0.5f).toInt() shl 16) or
            ((g.coerceIn(0f, 1f) * 255f + 0.5f).toInt() shl 8) or
            (b.coerceIn(0f, 1f) * 255f + 0.5f).toInt()

    fun withAlpha(c: Int, a: Float): Int = ((a.coerceIn(0f, 1f) * ((c ushr 24) and 0xFF)).toInt() shl 24) or (c and 0xFFFFFF)

    fun lerp(a: Int, b: Int, t: Float): Int {
        val tt = t.coerceIn(0f, 1f)
        fun ch(shift: Int) = (((a ushr shift) and 0xFF) + (((b ushr shift) and 0xFF) - ((a ushr shift) and 0xFF)) * tt + 0.5f).toInt()
        return (ch(24) shl 24) or (ch(16) shl 16) or (ch(8) shl 8) or ch(0)
    }

    fun r(c: Int) = ((c ushr 16) and 0xFF) / 255f
    fun g(c: Int) = ((c ushr 8) and 0xFF) / 255f
    fun b(c: Int) = (c and 0xFF) / 255f
}
