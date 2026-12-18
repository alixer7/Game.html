package com.aura.tools.lumaexport

import com.aura.luma.rig.canvas.LBlend
import com.aura.luma.rig.canvas.LCap
import com.aura.luma.rig.canvas.LFill
import com.aura.luma.rig.canvas.LPaint
import com.aura.luma.rig.canvas.LPath
import com.aura.luma.rig.canvas.LStyle
import com.aura.luma.rig.canvas.LumaCanvas
import java.util.Locale
import kotlin.math.cos
import kotlin.math.sin

/**
 * Vector back-end: records Luma's drawing as SVG 1.1 with gradients, Gaussian-blur filters and CSS
 * blend modes, producing resolution-independent master artwork from the same painter as the app.
 */
class SvgCanvas(private val extent: Float, private val idPrefix: String = "luma") : LumaCanvas {
    private val defs = StringBuilder()
    private val body = StringBuilder()
    private var ids = 0
    private val blurIds = HashMap<Float, String>()

    // Affine matrix [a c e; b d f]
    private var m = doubleArrayOf(1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    private val stack = ArrayDeque<DoubleArray>()

    private fun f(v: Number) = String.format(Locale.ROOT, "%.4f", v.toDouble()).trimEnd('0').trimEnd('.').let { if (it == "-0") "0" else it }

    private fun mul(n: DoubleArray) {
        val (a, b, c, d, e, ff) = Six(m)
        m = doubleArrayOf(
            a * n[0] + c * n[1], b * n[0] + d * n[1],
            a * n[2] + c * n[3], b * n[2] + d * n[3],
            a * n[4] + c * n[5] + e, b * n[4] + d * n[5] + ff,
        )
    }

    private data class Six(val a: Double, val b: Double, val c: Double, val d: Double, val e: Double, val f: Double) {
        constructor(m: DoubleArray) : this(m[0], m[1], m[2], m[3], m[4], m[5])
    }

    override fun save() { stack.addLast(m.copyOf()) }
    override fun restore() { m = stack.removeLast() }
    override fun translate(dx: Float, dy: Float) = mul(doubleArrayOf(1.0, 0.0, 0.0, 1.0, dx.toDouble(), dy.toDouble()))
    override fun rotate(degrees: Float) {
        val r = Math.toRadians(degrees.toDouble())
        mul(doubleArrayOf(cos(r), sin(r), -sin(r), cos(r), 0.0, 0.0))
    }
    override fun scale(sx: Float, sy: Float) = mul(doubleArrayOf(sx.toDouble(), 0.0, 0.0, sy.toDouble(), 0.0, 0.0))

    private fun color(argb: Int) = String.format(Locale.ROOT, "#%06X", argb and 0xFFFFFF)
    private fun opacity(argb: Int) = ((argb ushr 24) and 0xFF) / 255f

    private fun stops(colors: IntArray, offsets: FloatArray) = buildString {
        for (i in colors.indices) append("<stop offset=\"${f(offsets[i])}\" stop-color=\"${color(colors[i])}\" stop-opacity=\"${f(opacity(colors[i]))}\"/>")
    }

    private fun paintRef(fill: LFill): String = when (fill) {
        is LFill.Solid -> color(fill.argb)
        is LFill.Linear -> {
            val id = "$idPrefix-g${ids++}"
            defs.append("<linearGradient id=\"$id\" gradientUnits=\"userSpaceOnUse\" x1=\"${f(fill.x0)}\" y1=\"${f(fill.y0)}\" x2=\"${f(fill.x1)}\" y2=\"${f(fill.y1)}\">${stops(fill.colors, fill.stops)}</linearGradient>\n")
            "url(#$id)"
        }
        is LFill.Radial -> {
            val id = "$idPrefix-g${ids++}"
            defs.append("<radialGradient id=\"$id\" gradientUnits=\"userSpaceOnUse\" cx=\"${f(fill.cx)}\" cy=\"${f(fill.cy)}\" r=\"${f(fill.radius)}\">${stops(fill.colors, fill.stops)}</radialGradient>\n")
            "url(#$id)"
        }
    }

    private fun blurFilter(blur: Float): String = blurIds.getOrPut(blur) {
        val id = "$idPrefix-b${ids++}"
        // stdDeviation is in the element's user space, so it scales with the transform like the app.
        defs.append("<filter id=\"$id\" x=\"-60%\" y=\"-60%\" width=\"220%\" height=\"220%\"><feGaussianBlur stdDeviation=\"${f(blur * 0.5f)}\"/></filter>\n")
        id
    }

    private fun pathData(p: LPath) = buildString {
        for (c in p.commands) when (c) {
            is LPath.MoveTo -> append("M${f(c.x)} ${f(c.y)}")
            is LPath.LineTo -> append("L${f(c.x)} ${f(c.y)}")
            is LPath.QuadTo -> append("Q${f(c.x1)} ${f(c.y1)} ${f(c.x)} ${f(c.y)}")
            is LPath.CubicTo -> append("C${f(c.x1)} ${f(c.y1)} ${f(c.x2)} ${f(c.y2)} ${f(c.x)} ${f(c.y)}")
            LPath.Close -> append("Z")
        }
    }

    override fun drawPath(path: LPath, paint: LPaint) {
        if (paint.alpha <= 0.001f || path.commands.isEmpty()) return
        val ref = paintRef(paint.fill)
        val solidOpacity = (paint.fill as? LFill.Solid)?.let { opacity(it.argb) } ?: 1f
        body.append("<path d=\"").append(pathData(path)).append('"')
        body.append(" transform=\"matrix(${m.joinToString(" ") { f(it) }})\"")
        if (paint.style == LStyle.Stroke) {
            val cap = when (paint.cap) { LCap.Butt -> "butt"; LCap.Round -> "round"; LCap.Square -> "square" }
            body.append(" fill=\"none\" stroke=\"$ref\" stroke-width=\"${f(paint.strokeWidth)}\" stroke-linecap=\"$cap\" stroke-linejoin=\"round\"")
            if (solidOpacity < 1f) body.append(" stroke-opacity=\"${f(solidOpacity)}\"")
        } else {
            body.append(" fill=\"$ref\"")
            if (solidOpacity < 1f) body.append(" fill-opacity=\"${f(solidOpacity)}\"")
        }
        if (paint.alpha < 0.999f) body.append(" opacity=\"${f(paint.alpha)}\"")
        if (paint.blur > 0f) body.append(" filter=\"url(#${blurFilter(paint.blur)})\"")
        when (paint.blend) {
            LBlend.Normal -> Unit
            LBlend.Add -> body.append(" style=\"mix-blend-mode:plus-lighter\"")
            LBlend.Screen -> body.append(" style=\"mix-blend-mode:screen\"")
            LBlend.Multiply -> body.append(" style=\"mix-blend-mode:multiply\"")
        }
        body.append("/>\n")
    }

    fun toSvg(sizePx: Int, background: Pair<Int, Int>? = null, title: String = "Luma"): String = buildString {
        append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
        append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"$sizePx\" height=\"$sizePx\" viewBox=\"${f(-extent)} ${f(-extent)} ${f(2 * extent)} ${f(2 * extent)}\">\n")
        append("<title>$title</title>\n")
        append("<desc>Luma, the Aura assistant. Original artwork generated from the procedural rig (luma/rig).</desc>\n")
        append("<defs>\n")
        if (background != null) {
            append("<linearGradient id=\"$idPrefix-bg\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"${color(background.first)}\"/><stop offset=\"1\" stop-color=\"${color(background.second)}\"/></linearGradient>\n")
        }
        append(defs)
        append("</defs>\n")
        append("<g style=\"isolation:isolate\">\n")
        if (background != null) append("<rect x=\"${f(-extent)}\" y=\"${f(-extent)}\" width=\"${f(2 * extent)}\" height=\"${f(2 * extent)}\" fill=\"url(#$idPrefix-bg)\"/>\n")
        append(body)
        append("</g>\n</svg>\n")
    }
}
