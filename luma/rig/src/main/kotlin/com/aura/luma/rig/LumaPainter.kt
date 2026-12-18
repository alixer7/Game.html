package com.aura.luma.rig

import com.aura.core.graphics.VBlend
import com.aura.core.graphics.VColor
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import com.aura.core.graphics.VectorCanvas
import com.aura.core.graphics.withSave
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.sqrt

/** Colours of Luma's materials. The body stays luminous pearl in both light and dark environments. */
data class LumaPalette(
    val bodyTop: Int = 0xFFFFFFFF.toInt(),
    val bodyMid: Int = 0xFFF3EEFF.toInt(),
    val bodyBottom: Int = 0xFFCFC2F3.toInt(),
    val bodyShade: Int = 0xFF8E7FD0.toInt(),
    val rimCool: Int = 0xFF5FF2FF.toInt(),
    val rimWarm: Int = 0xFFB48CFF.toInt(),
    val eyeTop: Int = 0xFF140E2A.toInt(),
    val eyeBottom: Int = 0xFF2E2266.toInt(),
    val line: Int = 0xFF2A2150.toInt(),
    val brow: Int = 0xFF9384C9.toInt(),
    val mouth: Int = 0xFF4A1F45.toInt(),
    val tongue: Int = 0xFFFF7FA8.toInt(),
    val blush: Int = 0xFFFF8DB9.toInt(),
    val finTip: Int = 0xFF56E8FF.toInt(),
    val finTip2: Int = 0xFFA77BFF.toInt(),
    val halo: Int = 0xFF7CF4FF.toInt(),
    val halo2: Int = 0xFFC08CFF.toInt(),
    val sweat: Int = 0xFF8FD8FF.toInt(),
    val alert: Int = 0xFFFF8A3D.toInt(),
    val question: Int = 0xFFB18CFF.toInt(),
) {
    companion object {
        val Default = LumaPalette()
    }
}

data class LumaStyle(
    /** True when drawn over dark backgrounds: stronger glow and a softly luminous body. */
    val darkBackground: Boolean = true,
    val groundShadow: Boolean = false,
    /** Blurred light effects; disabled on the Economy profile. */
    val blur: Boolean = true,
    val glowScale: Float = 1f,
    val palette: LumaPalette = LumaPalette.Default,
)

/**
 * Draws Luma for a [LumaPose]. Origin = body centre; body height ≈ 1.05 units; the full figure with
 * halo, hands and effects fits in roughly x ∈ [-1, 1], y ∈ [-1.05, 1.05].
 */
object LumaPainter {

    const val EXTENT = 1.1f

    fun paint(canvas: VectorCanvas, pose: LumaPose, style: LumaStyle = LumaStyle()) {
        val alpha = pose[Channel.BODY_ALPHA].coerceIn(0f, 1f)
        if (alpha <= 0.002f || pose[Channel.BODY_SCALE] <= 0.002f) return
        val pal = style.palette
        val core = coreColor(pose)

        if (style.groundShadow) drawGroundShadow(canvas, pose, alpha)

        canvas.withSave {
            translate(pose[Channel.BODY_X], pose[Channel.BODY_Y])
            rotate(pose[Channel.BODY_ROT] + pose[Channel.BODY_LEAN])
            val s = pose[Channel.BODY_SCALE]
            scale(s, s)

            drawAura(this, pose, style, core, alpha)
            drawHalo(this, pose, style, front = false, alpha = alpha)

            // Squash & stretch pivots around the bottom of the body.
            withSave {
                val sq = pose[Channel.BODY_SQUASH]
                translate(0f, 0.46f)
                scale(1f - sq * 0.6f, 1f + sq)
                translate(0f, -0.46f)
                drawTail(this, pose, style, alpha)
                drawFins(this, pose, style, alpha)
                drawBody(this, pose, style, core, alpha)
                drawFace(this, pose, style, core, alpha)
                drawCore(this, pose, style, core, alpha)
            }
            drawHeldEffects(this, pose, style, core, alpha)
            drawHands(this, pose, style, alpha)
            drawHalo(this, pose, style, front = true, alpha = alpha)
            drawEffects(this, pose, style, alpha)
        }
    }

    // ------------------------------------------------------------------------------------------

    fun coreColor(pose: LumaPose): Int = VColor.argb(1f, pose[Channel.CORE_R], pose[Channel.CORE_G], pose[Channel.CORE_B])

    private fun a(c: Int, alpha: Float) = VColor.withAlpha(c, alpha)

    /**
     * Light glow. On dark backgrounds light is added; on light backgrounds additive light would
     * vanish (or clip to white), so the glow becomes a soft tinted haze instead.
     */
    private fun glow(style: LumaStyle, fill: VFill, blur: Float, alpha: Float, stroke: Float = 0f): VPaint {
        val st = if (stroke > 0f) VStyle.Stroke else VStyle.Fill
        return if (style.darkBackground) VPaint(fill, st, stroke, alpha = alpha * style.glowScale, blend = VBlend.Add, blur = blur)
        else VPaint(fill, st, stroke, alpha = alpha * 0.5f * style.glowScale, blend = VBlend.Normal, blur = blur)
    }

    private fun glow(style: LumaStyle, color: Int, blur: Float, alpha: Float, stroke: Float = 0f) = glow(style, VFill.Solid(color), blur, alpha, stroke)

    private fun radial(cx: Float, cy: Float, r: Float, vararg stops: Pair<Float, Int>) =
        VFill.Radial(cx, cy, max(r, 1e-4f), stops.map { it.second }.toIntArray(), stops.map { it.first }.toFloatArray())

    private fun linear(x0: Float, y0: Float, x1: Float, y1: Float, vararg stops: Pair<Float, Int>) =
        VFill.Linear(x0, y0, x1, y1, stops.map { it.second }.toIntArray(), stops.map { it.first }.toFloatArray())

    /** Body outline: a rounded gumdrop that narrows into the tail. */
    fun bodyPath(): VPath = VPath()
        .moveTo(0f, -0.56f)
        .cubicTo(0.29f, -0.56f, 0.48f, -0.40f, 0.48f, -0.13f)
        .cubicTo(0.48f, 0.10f, 0.34f, 0.32f, 0.13f, 0.445f)
        .cubicTo(0.06f, 0.485f, -0.06f, 0.485f, -0.13f, 0.445f)
        .cubicTo(-0.34f, 0.32f, -0.48f, 0.10f, -0.48f, -0.13f)
        .cubicTo(-0.48f, -0.40f, -0.29f, -0.56f, 0f, -0.56f)
        .close()

    private fun drawGroundShadow(c: VectorCanvas, pose: LumaPose, alpha: Float) {
        val lift = (-pose[Channel.BODY_Y]).coerceIn(-0.2f, 0.6f)
        val w = 0.34f * (1f - lift * 0.5f) * pose[Channel.BODY_SCALE]
        c.drawPath(
            VPath().addOval(pose[Channel.BODY_X], 1.0f, w, w * 0.2f),
            VPaint(radial(pose[Channel.BODY_X], 1.0f, w, 0f to 0x2E3A2470, 0.6f to 0x143A2470, 1f to 0x003A2470), alpha = alpha * (1f - lift * 0.6f), blur = 0.03f),
        )
    }

    private fun drawAura(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, alpha: Float) {
        val g = pose[Channel.GLOW] * style.glowScale * (if (style.darkBackground) 1f else 0.6f)
        if (g <= 0.01f) return
        c.drawPath(
            VPath().addOval(0f, 0f, 1.05f, 1.05f),
            VPaint(
                radial(0f, -0.02f, 1.05f, 0f to a(core, 0.42f * g), 0.45f to a(core, 0.16f * g), 1f to a(core, 0f)),
                alpha = alpha * (if (style.darkBackground) 1f else 0.45f),
                blend = if (style.darkBackground) VBlend.Screen else VBlend.Normal,
            ),
        )
    }

    private fun haloPoint(angleDeg: Float, rx: Float, ry: Float, tilt: Float): Pair<Float, Float> {
        val t = angleDeg * PI.toFloat() / 180f
        val x = rx * cos(t); val y = ry * sin(t)
        val tr = tilt * PI.toFloat() / 180f
        return (x * cos(tr) - y * sin(tr)) to (x * sin(tr) + y * cos(tr) - 0.04f)
    }

    private fun drawHalo(c: VectorCanvas, pose: LumaPose, style: LumaStyle, front: Boolean, alpha: Float) {
        val ha = pose[Channel.HALO_ALPHA] * alpha
        if (ha <= 0.01f) return
        val pal = style.palette
        val rx = 0.72f * pose[Channel.HALO_SCALE]
        val ry = 0.165f * pose[Channel.HALO_SCALE]
        val tilt = pose[Channel.HALO_TILT]
        val start = if (front) 0f else 180f
        val path = VPath()
        val n = 28
        for (i in 0..n) {
            val (x, y) = haloPoint(start + 180f * i / n, rx, ry, tilt)
            if (i == 0) path.moveTo(x, y) else path.lineTo(x, y)
        }
        val grad = linear(-rx, 0f, rx, 0f, 0f to pal.halo, 1f to pal.halo2)
        if (style.blur) {
            c.drawPath(path, glow(style, grad, 0.035f, ha * 0.55f, stroke = 0.05f))
        }
        // Back half reads further away: thinner and dimmer.
        c.drawPath(path, VPaint(grad, VStyle.Stroke, if (front) 0.016f else 0.011f, alpha = ha * if (front) 1f else 0.6f))

        // Orbiting spark
        val ang = ((pose.haloAngle % 360f) + 360f) % 360f
        val sparkFront = ang < 180f
        if (sparkFront == front) {
            val (sx, sy) = haloPoint(ang, rx, ry, tilt)
            val depth = if (front) 1f else 0.6f
            drawStar(c, sx, sy, 0.05f * depth, if (style.darkBackground) a(0xFFFFFFFF.toInt(), ha) else a(pal.halo, ha), glow = a(pal.halo, ha), style = style)
        }
    }

    private fun drawStar(c: VectorCanvas, x: Float, y: Float, r: Float, color: Int, glow: Int, style: LumaStyle) {
        if (style.blur) c.drawCircle(x, y, r * 1.6f, glow(style, glow, r * 1.2f, 0.7f))
        val p = VPath().moveTo(x, y - r)
            .quadTo(x + r * 0.16f, y - r * 0.16f, x + r, y)
            .quadTo(x + r * 0.16f, y + r * 0.16f, x, y + r)
            .quadTo(x - r * 0.16f, y + r * 0.16f, x - r, y)
            .quadTo(x - r * 0.16f, y - r * 0.16f, x, y - r)
            .close()
        c.drawPath(p, VPaint(VFill.Solid(color)))
    }

    private fun drawTail(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val pal = style.palette
        val sway = pose[Channel.TAIL_SWAY]
        val len = pose[Channel.TAIL_LEN]
        // Centre line (cubic) from the body bottom.
        val p0x = 0f; val p0y = 0.36f
        val p1x = 0.02f + sway * 0.10f; val p1y = 0.36f + 0.2f * len
        val p2x = 0.10f + sway * 0.22f; val p2y = 0.36f + 0.34f * len
        val p3x = 0.17f + sway * 0.30f; val p3y = 0.36f + 0.43f * len
        val n = 18
        val left = ArrayList<Pair<Float, Float>>(n + 1)
        val right = ArrayList<Pair<Float, Float>>(n + 1)
        for (i in 0..n) {
            val t = i / n.toFloat()
            val mt = 1 - t
            val x = mt * mt * mt * p0x + 3 * mt * mt * t * p1x + 3 * mt * t * t * p2x + t * t * t * p3x
            val y = mt * mt * mt * p0y + 3 * mt * mt * t * p1y + 3 * mt * t * t * p2y + t * t * t * p3y
            val dx = 3 * mt * mt * (p1x - p0x) + 6 * mt * t * (p2x - p1x) + 3 * t * t * (p3x - p2x)
            val dy = 3 * mt * mt * (p1y - p0y) + 6 * mt * t * (p2y - p1y) + 3 * t * t * (p3y - p2y)
            val l = sqrt(dx * dx + dy * dy).coerceAtLeast(1e-4f)
            val nx = -dy / l; val ny = dx / l
            val r = 0.13f * (1f - t).let { it * sqrt(it) } + 0.006f
            left += (x + nx * r) to (y + ny * r)
            right += (x - nx * r) to (y - ny * r)
        }
        val pts = left + right.asReversed()
        val path = VPath().smoothThrough(FloatArray(pts.size) { pts[it].first }, FloatArray(pts.size) { pts[it].second })
        val fill = linear(0f, 0.36f, p3x, p3y, 0f to pal.bodyBottom, 0.55f to a(pal.rimCool, 0.85f), 1f to a(pal.rimWarm, 0.0f))
        if (style.blur) c.drawPath(path, glow(style, pal.rimCool, 0.05f, alpha * 0.45f))
        c.drawPath(path, VPaint(fill, alpha = alpha))
    }

    /** A soft petal-shaped fin around a centre line that curls outward (+x = outward). */
    private fun finPath(len: Float, curl: Float): VPath {
        val n = 14
        val xs = FloatArray(2 * n + 3)
        val ys = FloatArray(2 * n + 3)
        val p1x = -0.02f; val p1y = -len * 0.42f
        val p2x = 0.0f + curl * 0.03f; val p2y = -len * 0.86f
        val p3x = 0.075f + curl * 0.05f; val p3y = -len * 1.0f
        var tx = 0f; var ty = -1f; var endW = 0f
        val sizeK = (len / 0.37f).coerceIn(0.6f, 1.3f)
        for (i in 0..n) {
            val t = i / n.toFloat()
            val mt = 1 - t
            val x = 3 * mt * mt * t * p1x + 3 * mt * t * t * p2x + t * t * t * p3x
            val y = 0.03f * mt * mt * mt + 3 * mt * mt * t * p1y + 3 * mt * t * t * p2y + t * t * t * p3y
            val dx = 3 * mt * mt * p1x + 6 * mt * t * (p2x - p1x) + 3 * t * t * (p3x - p2x)
            val dy = 3 * mt * mt * (p1y - 0.03f) + 6 * mt * t * (p2y - p1y) + 3 * t * t * (p3y - p2y)
            val l = sqrt(dx * dx + dy * dy).coerceAtLeast(1e-4f)
            // Wide, rounded petal: widest a little above the base, blunt rounded tip.
            val w = 0.088f * sizeK * Math.pow(sin(PI.toFloat() * (0.2f + 0.7f * t)).toDouble().coerceAtLeast(0.0), 0.75).toFloat()
            val nx = -dy / l; val ny = dx / l
            xs[i] = x + nx * w; ys[i] = y + ny * w
            xs[2 * n + 2 - i] = x - nx * w; ys[2 * n + 2 - i] = y - ny * w
            if (i == n) { tx = dx / l; ty = dy / l; endW = w }
        }
        xs[n + 1] = p3x + tx * endW * 1.4f
        ys[n + 1] = p3y + ty * endW * 1.4f
        return VPath().smoothThrough(xs, ys)
    }

    private fun drawFins(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val pal = style.palette
        for (side in intArrayOf(-1, 1)) {
            val rotCh = if (side < 0) Channel.FIN_L_ROT else Channel.FIN_R_ROT
            val lenCh = if (side < 0) Channel.FIN_L_LEN else Channel.FIN_R_LEN
            val len = 0.37f * pose[lenCh]
            val angle = side * (14f + pose[rotCh])
            c.withSave {
                translate(side * 0.2f + pose[Channel.HEAD_X] * 0.3f, -0.45f + pose[Channel.HEAD_Y] * 0.3f)
                rotate(angle)
                val curl = 0.6f + 0.4f * (pose[rotCh] / 30f).coerceIn(-1f, 1f)
                val local = finPath(len, curl)
                val path = if (side < 0) local.map { x, y -> -x to y } else local
                val tip = if (side < 0) pal.finTip else pal.finTip2
                val tipX = side * (0.075f + curl * 0.05f)
                val g = pose[Channel.FIN_GLOW]
                if (style.blur && g > 0.01f) {
                    drawPath(path, glow(style, tip, 0.05f, alpha * g * 0.55f))
                    drawCircle(tipX, -len * 1.02f, 0.05f, glow(style, tip, 0.04f, alpha * g * 0.8f))
                }
                drawPath(path, VPaint(linear(0f, 0.02f, tipX, -len, 0f to pal.bodyMid, 0.4f to VColor.lerp(pal.bodyMid, tip, 0.3f), 1f to tip), alpha = alpha))
                drawPath(path, VPaint(linear(0f, 0f, tipX, -len, 0f to a(0xFFFFFFFF.toInt(), 0.9f), 1f to a(tip, 0.9f)), VStyle.Stroke, 0.008f, alpha = alpha * 0.7f))
                // Inner vein highlight along the curl.
                val vein = VPath().moveTo(0f, -0.02f).quadTo(side * -0.012f, -len * 0.55f, side * (0.035f + curl * 0.035f), -len * 0.9f)
                drawPath(vein, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), VStyle.Stroke, 0.011f, alpha = alpha * 0.6f))
            }
        }
    }

    private fun drawBody(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, alpha: Float) {
        val pal = style.palette
        val body = bodyPath()
        // Neon rim light bleeding outside the silhouette.
        if (style.blur) {
            c.drawPath(body, glow(style, linear(-0.5f, -0.3f, 0.5f, 0.3f, 0f to pal.rimCool, 1f to pal.rimWarm), 0.045f, alpha * 0.5f, stroke = 0.06f))
        }
        // Base pearl gradient.
        c.drawPath(body, VPaint(linear(0f, -0.56f, 0f, 0.48f, 0f to pal.bodyTop, 0.5f to pal.bodyMid, 1f to pal.bodyBottom), alpha = alpha))
        // Form shading away from the key light (top-left).
        c.drawPath(body, VPaint(radial(0.34f, 0.3f, 0.75f, 0f to a(pal.bodyShade, 0.42f), 0.6f to a(pal.bodyShade, 0.12f), 1f to a(pal.bodyShade, 0f)), alpha = alpha, blend = VBlend.Multiply))
        // Sub-surface light from the heart core.
        val ci = pose[Channel.CORE_INTENSITY]
        c.drawPath(body, VPaint(radial(0f, 0.22f, 0.62f, 0f to a(core, 0.55f * ci), 0.5f to a(core, 0.18f * ci), 1f to a(core, 0f)), alpha = alpha, blend = VBlend.Screen))
        if (style.darkBackground) {
            c.drawPath(body, VPaint(radial(0f, -0.1f, 0.7f, 0f to 0x00FFFFFF, 0.8f to 0x00FFFFFF, 1f to 0x55FFFFFF), alpha = alpha, blend = VBlend.Screen))
        }
        // Rim colour inside the edge: cool on the left, warm on the right.
        c.drawPath(body, VPaint(radial(-0.55f, -0.05f, 0.42f, 0f to a(pal.rimCool, 0.55f), 1f to a(pal.rimCool, 0f)), alpha = alpha, blend = VBlend.Screen))
        c.drawPath(body, VPaint(radial(0.58f, 0.05f, 0.42f, 0f to a(pal.rimWarm, 0.55f), 1f to a(pal.rimWarm, 0f)), alpha = alpha, blend = VBlend.Screen))
        // Crisp luminous edge; on light backgrounds a soft violet contour keeps the silhouette readable.
        if (!style.darkBackground) {
            c.drawPath(body, VPaint(linear(-0.48f, -0.56f, 0.48f, 0.45f, 0f to a(pal.rimCool, 0.75f), 0.5f to a(pal.bodyShade, 0.55f), 1f to a(pal.rimWarm, 0.85f)), VStyle.Stroke, 0.016f, alpha = alpha))
        }
        c.drawPath(body, VPaint(linear(-0.48f, -0.56f, 0.48f, 0.45f, 0f to a(0xFFFFFFFF.toInt(), 0.95f), 0.5f to a(pal.rimCool, 0.55f), 1f to a(pal.rimWarm, 0.8f)), VStyle.Stroke, 0.012f, alpha = alpha * if (style.darkBackground) 1f else 0.6f))
        // Specular highlights.
        c.withSave {
            translate(-0.2f, -0.37f)
            rotate(-32f)
            drawPath(VPath().addOval(0f, 0f, 0.15f, 0.07f), VPaint(radial(0f, 0f, 0.15f, 0f to 0xE6FFFFFF.toInt(), 0.7f to 0x40FFFFFF, 1f to 0x00FFFFFF), alpha = alpha))
        }
        c.drawCircle(-0.3f, -0.27f, 0.018f, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), alpha = alpha * 0.85f))
    }

    private fun drawFace(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, alpha: Float) {
        val pal = style.palette
        c.withSave {
            translate(pose[Channel.HEAD_X], pose[Channel.HEAD_Y])
            translate(0f, -0.1f)
            rotate(pose[Channel.HEAD_TILT])
            translate(0f, 0.1f)

            // Blush
            val blush = pose[Channel.BLUSH]
            if (blush > 0.01f) {
                for (side in intArrayOf(-1, 1)) {
                    drawPath(VPath().addOval(side * 0.285f, -0.02f, 0.1f, 0.055f), VPaint(radial(side * 0.285f, -0.02f, 0.1f, 0f to a(pal.blush, 0.6f * blush), 1f to a(pal.blush, 0f)), alpha = alpha))
                }
            }
            drawEye(this, pose, style, core, -1, alpha)
            drawEye(this, pose, style, core, 1, alpha)
            drawBrows(this, pose, style, alpha)
            drawMouth(this, pose, style, alpha)
        }
    }

    private fun drawEye(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, side: Int, alpha: Float) {
        val pal = style.palette
        val scale = pose[Channel.EYE_SCALE]
        val rx = 0.092f * scale
        val ry = 0.122f * scale
        val smile = pose[Channel.EYE_SMILE].coerceIn(0f, 1f)
        val open = (if (side < 0) pose[Channel.EYE_OPEN_L] else pose[Channel.EYE_OPEN_R]).coerceIn(0f, 1.25f)
        val cx = side * 0.178f
        val cy = -0.15f - 0.02f * smile
        // The upper lid sweeps down over a round eye (half-lidded at open = 0.5); smiling lifts the
        // lower edge into a happy crescent.
        val top = ry * (2f * open - 1f) * (1f - 0.25f * smile)
        val bottom = ry * (1f - 1.35f * smile) * (0.55f + 0.45f * open.coerceAtMost(1f))
        val thickness = (top + bottom) * 0.75f

        if (thickness < 0.016f || open < 0.06f) {
            // Closed eye: a soft curved lash line ("^" when smiling, "‿" otherwise).
            val bulge = ry * (0.55f * smile - 0.28f * (1f - smile))
            val p = VPath().moveTo(cx - rx, cy).cubicTo(cx - rx * 0.5f, cy - bulge * 1.33f, cx + rx * 0.5f, cy - bulge * 1.33f, cx + rx, cy)
            c.drawPath(p, VPaint(VFill.Solid(pal.line), VStyle.Stroke, 0.024f, alpha = alpha))
            return
        }
        val k = 1.33f
        val eye = VPath()
            .moveTo(cx - rx, cy)
            .cubicTo(cx - rx, cy - top * k, cx + rx, cy - top * k, cx + rx, cy)
            .cubicTo(cx + rx, cy + bottom * k, cx - rx, cy + bottom * k, cx - rx, cy)
            .close()
        val px = cx + pose[Channel.PUPIL_X].coerceIn(-1f, 1f) * rx * 0.42f
        val py = cy + pose[Channel.PUPIL_Y].coerceIn(-1f, 1f) * ry * 0.38f + (1f - open.coerceAtMost(1f)) * ry * 0.25f
        // Base, iris glow (tinted by the heart core), pupil — all fills of the same path, so they
        // stay inside the eye without clipping.
        c.drawPath(eye, VPaint(linear(0f, cy - ry, 0f, cy + ry, 0f to pal.eyeTop, 1f to pal.eyeBottom), alpha = alpha))
        val iris = VColor.lerp(core, 0xFFFFFFFF.toInt(), 0.15f)
        c.drawPath(eye, VPaint(radial(px, py + ry * 0.42f, ry * 0.95f, 0f to a(iris, 0.95f), 0.45f to a(iris, 0.45f), 1f to a(iris, 0f)), alpha = alpha, blend = VBlend.Screen))
        val pr = ry * 0.5f * pose[Channel.PUPIL_SIZE]
        c.drawPath(eye, VPaint(radial(px, py, pr, 0f to 0xF2060310.toInt(), 0.7f to 0x99060310.toInt(), 1f to 0x00060310), alpha = alpha))
        // Highlights fade out as the eye closes or smiles.
        val hl = (alpha * ((open - 0.3f) / 0.5f).coerceIn(0f, 1f) * (1f - smile) * pose[Channel.EYE_SPARKLE].coerceIn(0f, 1.6f)).coerceIn(0f, 1f)
        if (hl > 0.01f) {
            val hx = cx - rx * 0.3f + (px - cx) * 0.25f
            val hy = cy - top.coerceAtLeast(ry * 0.3f) * 0.42f
            c.drawPath(VPath().addOval(hx, hy, 0.031f * scale, 0.04f * scale), VPaint(VFill.Solid(0xFFFFFFFF.toInt()), alpha = hl))
            c.drawCircle(cx + rx * 0.32f + (px - cx) * 0.2f, cy + bottom * 0.3f, 0.014f * scale, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), alpha = hl * 0.85f))
        }
        // Upper lid definition.
        val lid = VPath().moveTo(cx - rx * 1.02f, cy + 0.004f).cubicTo(cx - rx, cy - top * k, cx + rx, cy - top * k, cx + rx * 1.02f, cy + 0.004f)
        c.drawPath(lid, VPaint(VFill.Solid(pal.line), VStyle.Stroke, 0.011f, alpha = alpha * 0.8f))
    }

    private fun drawBrows(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val ba = pose[Channel.BROW_ALPHA] * alpha
        if (ba <= 0.01f) return
        for (side in intArrayOf(-1, 1)) {
            val y = -0.33f + (if (side < 0) pose[Channel.BROW_L_Y] else pose[Channel.BROW_R_Y])
            val rot = if (side < 0) pose[Channel.BROW_L_ROT] else pose[Channel.BROW_R_ROT]
            val cx = side * 0.18f
            val half = 0.05f
            val r = rot * PI.toFloat() / 180f
            // Positive rotation lifts the inner end (towards the centre line).
            val innerX = cx - side * half * cos(r); val innerY = y - half * sin(r)
            val outerX = cx + side * half * cos(r); val outerY = y + half * sin(r)
            c.drawPath(
                VPath().moveTo(outerX, outerY).quadTo(cx, y - 0.012f, innerX, innerY),
                VPaint(VFill.Solid(style.palette.brow), VStyle.Stroke, 0.022f, alpha = ba),
            )
        }
    }

    private fun drawMouth(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val pal = style.palette
        val open = pose[Channel.MOUTH_OPEN].coerceIn(0f, 1.2f)
        val round = pose[Channel.MOUTH_ROUND].coerceIn(0f, 1f)
        val curve = pose[Channel.MOUTH_CURVE].coerceIn(-1.2f, 1.2f)
        val w = 0.115f * pose[Channel.MOUTH_WIDTH].coerceIn(0.3f, 1.6f) * (1f - 0.3f * round)
        val cx = pose[Channel.MOUTH_X]
        val cy = 0.035f
        val cornerY = cy - curve * 0.022f
        if (open < 0.06f) {
            val p = VPath().moveTo(cx - w / 2, cornerY).quadTo(cx, cy + curve * 0.05f, cx + w / 2, cornerY)
            c.drawPath(p, VPaint(VFill.Solid(pal.mouth), VStyle.Stroke, 0.019f, alpha = alpha))
            return
        }
        // Mid-points of the upper and lower lips relative to the corners; rounder shapes use control
        // points further out so an "O" becomes an ellipse rather than a lens.
        val topRel = curve * 0.036f * (1f - round) - open * (0.01f + 0.035f * round)
        val botRel = curve * 0.062f * (1f - round) + open * (0.12f - 0.05f * round)
        val topY = cornerY + topRel
        val bottomY = cornerY + botRel
        val kx = w / 2f * (0.3f + 0.7f * round)
        val mouth = VPath()
            .moveTo(cx - w / 2, cornerY)
            .cubicTo(cx - kx, cornerY + topRel * 1.333f, cx + kx, cornerY + topRel * 1.333f, cx + w / 2, cornerY)
            .cubicTo(cx + kx, cornerY + botRel * 1.333f, cx - kx, cornerY + botRel * 1.333f, cx - w / 2, cornerY)
            .close()
        c.drawPath(mouth, VPaint(linear(0f, topY, 0f, bottomY, 0f to 0xFF2C0F2A.toInt(), 1f to pal.mouth), alpha = alpha))
        c.drawPath(mouth, VPaint(radial(cx, bottomY + 0.01f, w * 0.42f + open * 0.02f, 0f to pal.tongue, 0.6f to a(pal.tongue, 0.7f), 1f to a(pal.tongue, 0f)), alpha = alpha))
        c.drawPath(mouth, VPaint(VFill.Solid(pal.mouth), VStyle.Stroke, 0.01f, alpha = alpha * 0.9f))
    }

    private fun drawCore(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, alpha: Float) {
        val ci = pose[Channel.CORE_INTENSITY]
        val s = 0.062f * pose[Channel.CORE_SCALE]
        val cx = 0f; val cy = 0.235f
        c.drawPath(VPath().addOval(cx, cy, 0.24f, 0.24f), glow(style, radial(cx, cy, 0.24f, 0f to a(core, 0.7f * ci), 0.4f to a(core, 0.25f * ci), 1f to a(core, 0f)), 0f, alpha))
        val gem = VPath()
            .moveTo(cx, cy - s * 1.25f)
            .cubicTo(cx + s * 0.35f, cy - s * 0.75f, cx + s * 0.85f, cy - s * 0.3f, cx + s, cy)
            .cubicTo(cx + s * 0.85f, cy + s * 0.3f, cx + s * 0.35f, cy + s * 0.75f, cx, cy + s * 1.25f)
            .cubicTo(cx - s * 0.35f, cy + s * 0.75f, cx - s * 0.85f, cy + s * 0.3f, cx - s, cy)
            .cubicTo(cx - s * 0.85f, cy - s * 0.3f, cx - s * 0.35f, cy - s * 0.75f, cx, cy - s * 1.25f)
            .close()
        val deep = VColor.lerp(core, 0xFF1A1040.toInt(), 0.35f)
        c.drawPath(gem, VPaint(radial(cx - s * 0.25f, cy - s * 0.4f, s * 1.6f, 0f to 0xFFFFFFFF.toInt(), 0.35f to VColor.lerp(core, 0xFFFFFFFF.toInt(), 0.35f), 1f to deep), alpha = alpha))
        c.drawPath(gem, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), VStyle.Stroke, 0.008f, alpha = alpha * 0.7f))
        c.drawPath(VPath().moveTo(cx - s * 0.45f, cy - s * 0.15f).lineTo(cx - s * 0.12f, cy - s * 0.75f), VPaint(VFill.Solid(0xFFFFFFFF.toInt()), VStyle.Stroke, 0.012f, alpha = alpha * 0.9f))
    }

    private fun handPath(point: Float): VPath {
        val p = VPath().addOval(0f, 0f, 0.084f, 0.074f)
        p.addOval(-0.032f, -0.06f, 0.034f, 0.03f) // thumb
        if (point > 0.02f) {
            val len = 0.11f * point
            p.addRoundRect(0.03f, -0.025f, 0.07f + len, 0.013f, 0.019f)
        }
        return p
    }

    private fun drawHands(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val pal = style.palette
        for (side in intArrayOf(-1, 1)) {
            val x = pose[if (side < 0) Channel.HAND_L_X else Channel.HAND_R_X]
            val y = pose[if (side < 0) Channel.HAND_L_Y else Channel.HAND_R_Y]
            val rot = pose[if (side < 0) Channel.HAND_L_ROT else Channel.HAND_R_ROT]
            val point = pose[if (side < 0) Channel.HAND_L_POINT else Channel.HAND_R_POINT].coerceIn(0f, 1f)
            val sc = pose[if (side < 0) Channel.HAND_L_SCALE else Channel.HAND_R_SCALE]
            if (sc <= 0.01f) continue
            c.withSave {
                translate(x, y)
                // Mirror the left hand so the thumb and finger face outward symmetrically.
                scale(side * sc, sc)
                rotate(rot)
                val path = handPath(point)
                val rim = if (side < 0) pal.rimCool else pal.rimWarm
                if (style.blur) drawPath(path, glow(style, rim, 0.04f, alpha * 0.5f))
                drawPath(path, VPaint(radial(-0.035f, -0.045f, 0.15f, 0f to pal.bodyTop, 0.55f to pal.bodyMid, 1f to pal.bodyBottom), alpha = alpha))
                // Soft lower shading and a coloured rim for volume.
                drawPath(path, VPaint(radial(0.05f, 0.06f, 0.1f, 0f to a(pal.bodyShade, 0.35f), 1f to a(pal.bodyShade, 0f)), alpha = alpha, blend = VBlend.Multiply))
                drawPath(path, VPaint(linear(-0.08f, -0.07f, 0.08f, 0.07f, 0f to a(0xFFFFFFFF.toInt(), 0.9f), 1f to a(rim, 0.85f)), VStyle.Stroke, if (style.darkBackground) 0.008f else 0.011f, alpha = alpha * if (style.darkBackground) 0.7f else 0.9f))
                drawCircle(-0.03f, -0.028f, 0.012f, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), alpha = alpha * 0.8f))
            }
        }
    }

    /** Props held in front of the body (notification card, work panel). */
    private fun drawHeldEffects(c: VectorCanvas, pose: LumaPose, style: LumaStyle, core: Int, alpha: Float) {
        val pal = style.palette
        val card = pose[Channel.FX_CARD]
        if (card > 0.01f) c.withSave {
            translate(0f, 0.36f)
            rotate(-5f)
            scale(0.6f + 0.4f * card, 0.6f + 0.4f * card)
            val r = VPath().addRoundRect(-0.24f, -0.15f, 0.24f, 0.15f, 0.05f)
            if (style.blur) drawPath(r, glow(style, core, 0.06f, alpha * card * 0.5f))
            drawPath(r, VPaint(linear(0f, -0.15f, 0f, 0.15f, 0f to 0xF2FFFFFF.toInt(), 1f to 0xE6EDE7FF.toInt()), alpha = alpha * card))
            drawPath(r, VPaint(VFill.Solid(core), VStyle.Stroke, 0.012f, alpha = alpha * card))
            drawCircle(-0.16f, -0.06f, 0.035f, VPaint(VFill.Solid(core), alpha = alpha * card))
            drawPath(VPath().moveTo(-0.1f, -0.075f).lineTo(0.16f, -0.075f), VPaint(VFill.Solid(0xFF3A3060.toInt()), VStyle.Stroke, 0.02f, alpha = alpha * card * 0.8f))
            drawPath(VPath().moveTo(-0.1f, -0.03f).lineTo(0.08f, -0.03f), VPaint(VFill.Solid(0xFF8C82B0.toInt()), VStyle.Stroke, 0.016f, alpha = alpha * card * 0.8f))
            drawPath(VPath().moveTo(-0.18f, 0.05f).lineTo(0.16f, 0.05f), VPaint(VFill.Solid(0xFF8C82B0.toInt()), VStyle.Stroke, 0.016f, alpha = alpha * card * 0.6f))
        }
        val panel = pose[Channel.FX_PANEL]
        if (panel > 0.01f) c.withSave {
            translate(0f, 0.38f)
            scale(1f, 0.9f)
            val r = VPath().addRoundRect(-0.3f, -0.11f, 0.3f, 0.11f, 0.04f)
            drawPath(r, VPaint(linear(0f, -0.11f, 0f, 0.11f, 0f to a(core, 0.35f), 1f to a(core, 0.12f)), alpha = alpha * panel, blend = VBlend.Screen))
            drawPath(r, VPaint(VFill.Solid(core), VStyle.Stroke, 0.01f, alpha = alpha * panel))
            for (i in 0 until 3) {
                val t = ((pose.time * 0.9f + i * 0.33f) % 1f)
                val w = 0.1f + 0.3f * abs(sin((pose.time + i) * 2.1f))
                drawPath(VPath().moveTo(-0.24f, -0.06f + i * 0.055f).lineTo(-0.24f + w, -0.06f + i * 0.055f), VPaint(VFill.Solid(0xFFFFFFFF.toInt()), VStyle.Stroke, 0.014f, alpha = alpha * panel * (0.5f + 0.5f * t)))
            }
        }
    }

    private fun drawEffects(c: VectorCanvas, pose: LumaPose, style: LumaStyle, alpha: Float) {
        val pal = style.palette
        val t = pose.time

        val sparkle = pose[Channel.FX_SPARKLE]
        if (sparkle > 0.01f) {
            for (i in 0 until 7) {
                val ang = i * (2 * PI.toFloat() / 7) + t * 0.6f
                val rad = 0.78f + 0.12f * sin(t * 2.3f + i * 1.7f)
                val pulse = 0.5f + 0.5f * sin(t * 6f + i * 2.1f)
                val color = if (i % 2 == 0) pal.halo else 0xFFFFE08A.toInt()
                val starColor = if (style.darkBackground) 0xFFFFFFFF.toInt() else VColor.lerp(color, 0xFF6A4FD8.toInt(), 0.25f)
                drawStar(c, cos(ang) * rad, sin(ang) * rad * 0.9f - 0.05f, (0.025f + 0.035f * pulse) * sparkle, a(starColor, sparkle * alpha), a(color, sparkle * alpha), style)
            }
        }
        val heart = pose[Channel.FX_HEART]
        if (heart > 0.01f) c.withSave {
            translate(0.42f, -0.72f - 0.04f * sin(t * 3f))
            scale(0.9f + 0.15f * sin(t * 6f).coerceAtLeast(0f), 0.9f + 0.15f * sin(t * 6f).coerceAtLeast(0f))
            val h = VPath().moveTo(0f, 0.07f).cubicTo(-0.1f, 0.0f, -0.09f, -0.09f, 0f, -0.04f).cubicTo(0.09f, -0.09f, 0.1f, 0.0f, 0f, 0.07f).close()
            if (style.blur) drawPath(h, glow(style, pal.blush, 0.04f, heart * alpha * 0.6f))
            drawPath(h, VPaint(VFill.Solid(0xFFFF5C9A.toInt()), alpha = heart * alpha))
        }
        val q = pose[Channel.FX_QUESTION]
        if (q > 0.01f) c.withSave {
            translate(0.52f, -0.74f + 0.02f * sin(t * 2.5f))
            rotate(12f)
            val p = VPath().moveTo(-0.045f, -0.05f).cubicTo(-0.045f, -0.11f, 0.06f, -0.11f, 0.055f, -0.045f).cubicTo(0.05f, -0.005f, 0.0f, 0.0f, 0.0f, 0.04f)
            drawPath(p, VPaint(VFill.Solid(pal.question), VStyle.Stroke, 0.03f, alpha = q * alpha))
            drawCircle(0f, 0.09f, 0.02f, VPaint(VFill.Solid(pal.question), alpha = q * alpha))
        }
        val ex = pose[Channel.FX_EXCLAIM]
        if (ex > 0.01f) c.withSave {
            translate(0.5f, -0.76f)
            scale(0.8f + 0.2f * ex, 0.8f + 0.2f * ex)
            rotate(10f)
            if (style.blur) drawPath(VPath().addRoundRect(-0.03f, -0.12f, 0.03f, 0.04f, 0.03f), glow(style, pal.alert, 0.04f, ex * alpha * 0.6f))
            drawPath(VPath().addRoundRect(-0.022f, -0.12f, 0.022f, 0.035f, 0.022f), VPaint(VFill.Solid(pal.alert), alpha = ex * alpha))
            drawCircle(0f, 0.085f, 0.022f, VPaint(VFill.Solid(pal.alert), alpha = ex * alpha))
        }
        val sweat = pose[Channel.FX_SWEAT]
        if (sweat > 0.01f) c.withSave {
            val slide = (t * 0.35f) % 1f
            translate(0.39f, -0.36f + slide * 0.08f)
            val d = VPath().moveTo(0f, -0.06f).cubicTo(0.012f, -0.03f, 0.04f, 0.0f, 0.03f, 0.025f).cubicTo(0.02f, 0.05f, -0.02f, 0.05f, -0.03f, 0.025f).cubicTo(-0.04f, 0.0f, -0.012f, -0.03f, 0f, -0.06f).close()
            drawPath(d, VPaint(linear(0f, -0.06f, 0f, 0.05f, 0f to 0xFFE6F7FF.toInt(), 1f to pal.sweat), alpha = sweat * alpha * (1f - slide * 0.5f)))
            drawCircle(-0.008f, 0.012f, 0.008f, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), alpha = sweat * alpha))
        }
        val tear = pose[Channel.FX_TEAR]
        if (tear > 0.01f) {
            val fall = (t * 0.6f) % 1f
            val x = -0.2f + pose[Channel.HEAD_X]
            val y = -0.05f + fall * 0.18f + pose[Channel.HEAD_Y]
            c.drawPath(VPath().moveTo(x, y - 0.035f).quadTo(x + 0.03f, y + 0.01f, x, y + 0.025f).quadTo(x - 0.03f, y + 0.01f, x, y - 0.035f).close(), VPaint(VFill.Solid(pal.sweat), alpha = tear * alpha * (1f - fall)))
        }
        val z = pose[Channel.FX_ZZZ]
        if (z > 0.01f) {
            for (i in 0 until 3) {
                val ph = ((t * 0.32f + i / 3f) % 1f)
                val s = 0.035f + 0.04f * ph
                val x = 0.36f + ph * 0.3f + 0.03f * sin(t * 2f + i)
                val y = -0.58f - ph * 0.42f
                val p = VPath().moveTo(x - s, y - s).lineTo(x + s, y - s).lineTo(x - s, y + s).lineTo(x + s, y + s)
                c.drawPath(p, VPaint(VFill.Solid(pal.question), VStyle.Stroke, 0.018f, alpha = z * alpha * sin(ph * PI.toFloat())))
            }
        }
        val think = pose[Channel.FX_THINK]
        if (think > 0.01f) {
            for (i in 0 until 3) {
                val pulse = 0.75f + 0.25f * sin(t * 4f - i * 0.9f)
                val x = 0.36f + i * 0.11f
                val y = -0.56f - i * 0.11f
                c.drawCircle(x, y, (0.022f + i * 0.014f) * pulse, VPaint(VFill.Solid(if (style.darkBackground) 0xFFFFFFFF.toInt() else 0xFFF1ECFF.toInt()), alpha = think * alpha * 0.95f))
                c.drawCircle(x, y, (0.022f + i * 0.014f) * pulse, VPaint(VFill.Solid(pal.question), VStyle.Stroke, 0.008f, alpha = think * alpha))
            }
        }
        val waves = pose[Channel.FX_WAVES]
        if (waves > 0.01f) {
            for (side in intArrayOf(-1, 1)) for (i in 0 until 3) {
                val ph = ((t * 0.8f + i / 3f) % 1f)
                val r = 0.08f + ph * 0.14f
                val cx = side * 0.5f; val cy = -0.52f
                val p = VPath()
                val n = 10
                for (k in 0..n) {
                    val ang = (-40f + 80f * k / n) * PI.toFloat() / 180f
                    val x = cx + side * cos(ang) * r; val y = cy + sin(ang) * r
                    if (k == 0) p.moveTo(x, y) else p.lineTo(x, y)
                }
                c.drawPath(p, VPaint(VFill.Solid(pal.halo), VStyle.Stroke, 0.014f, alpha = waves * alpha * (1f - ph)))
            }
        }
    }

    /** Approximate bounds (character units) used by back-ends for hit-testing and layout. */
    fun bounds(): FloatArray = floatArrayOf(-EXTENT, -EXTENT, EXTENT, EXTENT)

    internal fun clamp01(v: Float) = min(1f, max(0f, v))
}
