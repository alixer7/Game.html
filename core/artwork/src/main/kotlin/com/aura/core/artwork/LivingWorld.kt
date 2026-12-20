package com.aura.core.artwork

import com.aura.core.graphics.VBlend
import com.aura.core.graphics.VCap
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import com.aura.core.graphics.VectorCanvas
import kotlin.math.pow
import kotlin.math.sin

/**
 * Colours of the Living World landscape through the day. Keyframes are interpolated, so the scene
 * shifts continuously from night through dawn, day and dusk.
 */
object DayCycle {
    data class Look(
        val skyTop: Int, val skyMid: Int, val horizon: Int, val light: Int,
        val cloud: Int, val cloudShade: Int, val mountainFar: Int, val mountainNear: Int,
        val haze: Int, val forest: Int, val waterTop: Int, val waterDeep: Int,
        /** Visibility of stars, 0–1. */
        val stars: Float,
        /** Brightness of windows and other artificial light, 0–1. */
        val lamps: Float,
    )

    private fun rgb(v: Int) = v or (0xFF shl 24)

    private val keys: List<Pair<Float, Look>> = listOf(
        0.00f to Look(rgb(0x040817), rgb(0x0E1A40), rgb(0x2B3A70), rgb(0xD6E4FF), rgb(0x27315C), rgb(0x161D3C), rgb(0x131A38), rgb(0x0A0F24), rgb(0x2C3A6C), rgb(0x05080F), rgb(0x16224A), rgb(0x050A1A), 1f, 1f),
        0.20f to Look(rgb(0x0B1233), rgb(0x22295E), rgb(0x4A3F7E), rgb(0xD6E0FF), rgb(0x3A3F70), rgb(0x1F2347), rgb(0x1F2048), rgb(0x10122A), rgb(0x463F78), rgb(0x080A16), rgb(0x22265A), rgb(0x0A0C24), 0.85f, 0.95f),
        0.25f to Look(rgb(0x2B3A7A), rgb(0x8C6FA8), rgb(0xFFA07E), rgb(0xFFC89A), rgb(0xFFC2A6), rgb(0x9A7FA8), rgb(0x6D5C8F), rgb(0x3D3562), rgb(0xE8A3A0), rgb(0x1C1A31), rgb(0x8A73A8), rgb(0x3A3366), 0.25f, 0.6f),
        0.32f to Look(rgb(0x4E9BEB), rgb(0x8EC4F5), rgb(0xD6EDFF), rgb(0xFFF3D6), rgb(0xFFFFFF), rgb(0xC9D9EE), rgb(0x8EAED6), rgb(0x5B7DA6), rgb(0xD8E8F8), rgb(0x22414A), rgb(0x76B0E0), rgb(0x2F6497), 0f, 0f),
        0.50f to Look(rgb(0x3A8BE8), rgb(0x7DBAF2), rgb(0xC4E5FF), rgb(0xFFFBEA), rgb(0xFFFFFF), rgb(0xCCDDF0), rgb(0x92B4DA), rgb(0x5C83AE), rgb(0xD2E6FA), rgb(0x1F3E46), rgb(0x67A6DE), rgb(0x245A8E), 0f, 0f),
        0.68f to Look(rgb(0x4A7FD0), rgb(0x9DB7E0), rgb(0xFFD7B0), rgb(0xFFE1B8), rgb(0xFFF4EA), rgb(0xD7C4C8), rgb(0x8EA0C8), rgb(0x56709C), rgb(0xF2D9C8), rgb(0x22383F), rgb(0x7FA0CC), rgb(0x2B4F80), 0f, 0.1f),
        0.75f to Look(rgb(0x3A3B88), rgb(0xA0608E), rgb(0xFF8A5A), rgb(0xFFB070), rgb(0xFFB08C), rgb(0x8A5A7A), rgb(0x7A5A8A), rgb(0x45345C), rgb(0xE88F7A), rgb(0x1D1730), rgb(0x8A5C80), rgb(0x34284F), 0.2f, 0.7f),
        0.82f to Look(rgb(0x121842), rgb(0x2C2A64), rgb(0x5E4380), rgb(0xD8E2FF), rgb(0x46467E), rgb(0x24244C), rgb(0x24224A), rgb(0x12132C), rgb(0x52467F), rgb(0x090A18), rgb(0x2A2B5C), rgb(0x0E0F2A), 0.75f, 1f),
        1.00f to Look(rgb(0x040817), rgb(0x0E1A40), rgb(0x2B3A70), rgb(0xD6E4FF), rgb(0x27315C), rgb(0x161D3C), rgb(0x131A38), rgb(0x0A0F24), rgb(0x2C3A6C), rgb(0x05080F), rgb(0x16224A), rgb(0x050A1A), 1f, 1f),
    )

    fun at(phase: Float): Look {
        val p = phase - kotlin.math.floor(phase)
        val i = keys.indexOfLast { it.first <= p }.coerceIn(0, keys.size - 2)
        val (p0, a) = keys[i]
        val (p1, b) = keys[i + 1]
        val t = smoothstep(0f, 1f, ((p - p0) / (p1 - p0)).coerceIn(0f, 1f))
        fun c(x: Int, y: Int) = x.mix(y, t)
        return Look(
            c(a.skyTop, b.skyTop), c(a.skyMid, b.skyMid), c(a.horizon, b.horizon), c(a.light, b.light),
            c(a.cloud, b.cloud), c(a.cloudShade, b.cloudShade), c(a.mountainFar, b.mountainFar), c(a.mountainNear, b.mountainNear),
            c(a.haze, b.haze), c(a.forest, b.forest), c(a.waterTop, b.waterTop), c(a.waterDeep, b.waterDeep),
            lerp(a.stars, b.stars, t), lerp(a.lamps, b.lamps, t),
        )
    }

    /** True while the sun is up (it rises around 06:00 and sets around 18:00). */
    fun isDay(phase: Float): Boolean = (phase - kotlin.math.floor(phase)) in SUNRISE..SUNSET

    const val SUNRISE = 0.235f
    const val SUNSET = 0.765f

    /**
     * Position of the sun (day) or moon (night) in page units: x across the page, y from the top,
     * on an arc whose lowest points sit at [horizonY].
     */
    fun celestial(phase: Float, horizonY: Float, arc: Float): Pair<Float, Float> {
        val p = phase - kotlin.math.floor(phase)
        val t = if (isDay(p)) (p - SUNRISE) / (SUNSET - SUNRISE) else {
            val night = 1f - (SUNSET - SUNRISE)
            ((p - SUNSET + 1f) % 1f) / night
        }
        val x = 0.12f + 0.76f * t
        val y = horizonY - sin(PI_F * t) * arc
        return x to y
    }
}

/** Living World sky: a full-page gradient with light around the sun or moon. */
internal object WorldSky : ArtPainter {
    override val id = "world.sky"
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val k = DayCycle.at(ctx.dayPhase)
        val horizon = (h - 0.62f).coerceAtLeast(h * 0.45f)
        canvas.drawPath(VPath().addRect(0f, 0f, 1f, h), VPaint(VFill.Linear(0f, 0f, 0f, horizon, intArrayOf(k.skyTop, k.skyMid, k.horizon), floatArrayOf(0f, 0.55f, 1f))))
        val (sx, sy) = DayCycle.celestial(ctx.dayPhase, 0.82f, 0.62f)
        canvas.drawCircle(sx, sy, 0.6f, VPaint(VFill.Radial(sx, sy, 0.6f, intArrayOf(k.light.a(0.4f), k.light.a(0.12f), k.light.clear), floatArrayOf(0f, 0.4f, 1f)), blend = VBlend.Screen))
        // Haze where the sky meets the land.
        canvas.drawPath(VPath().addRect(0f, horizon - 0.25f, 1f, h), VPaint(VFill.Linear(0f, horizon - 0.25f, 0f, horizon + 0.1f, intArrayOf(k.haze.clear, k.haze.a(0.45f), k.haze.a(0.25f)), floatArrayOf(0f, 0.7f, 1f))))
    }
}

/** Living World stars, visible only at night. Params: density. */
internal object WorldStars : ArtPainter {
    override val id = "world.stars"
    override val params = listOf(ArtParam("density", 1f, 0.2f, 2.5f))
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val k = DayCycle.at(ctx.dayPhase)
        val extent = (ctx.height - 0.8f).coerceAtLeast(ctx.height * 0.4f)
        Stars.draw(canvas, ctx, ctx.color(0, WHITE), extent, ctx.param("density", 1f), alpha0 = k.stars, salt = 12)
    }
}

/** Living World sun or moon on its arc across the sky. */
internal object WorldCelestial : ArtPainter {
    override val id = "world.celestial"
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val k = DayCycle.at(ctx.dayPhase)
        val (x, y) = DayCycle.celestial(ctx.dayPhase, 0.82f, 0.62f)
        if (DayCycle.isDay(ctx.dayPhase)) {
            val low = smoothstep(0.35f, 0.82f, y)
            val r = 0.045f * (1f + 0.25f * low)
            canvas.drawCircle(x, y, 0.3f, VPaint(VFill.Radial(x, y, 0.3f, intArrayOf(k.light.a(0.5f), k.light.a(0.12f), k.light.clear), floatArrayOf(0f, 0.35f, 1f)), blend = VBlend.Screen))
            canvas.drawCircle(x, y, r * 1.8f, VPaint.glow(k.light, ctx.blur(r), 0.75f))
            canvas.drawCircle(x, y, r, VPaint(VFill.Radial(x, y, r, intArrayOf(WHITE, WHITE.mix(k.light, 0.5f), k.light), floatArrayOf(0f, 0.55f, 1f))))
        } else {
            val r = 0.034f
            canvas.drawCircle(x, y, 0.24f, VPaint(VFill.Radial(x, y, 0.24f, intArrayOf(k.light.a(0.28f), k.light.clear), floatArrayOf(0f, 1f)), blend = VBlend.Screen))
            canvas.drawCircle(x, y, r * 1.6f, VPaint.glow(k.light, ctx.blur(r * 0.8f), 0.5f))
            canvas.drawCircle(x, y, r, VPaint(VFill.Radial(x - r * 0.3f, y - r * 0.3f, r * 1.3f, intArrayOf(0xFFF7F9FF.toInt(), 0xFFC5CFE8.toInt()), floatArrayOf(0f, 1f))))
            val rnd = ctx.rng(13)
            repeat(5) {
                val a = rnd.range(0f, TWO_PI)
                val d = rnd.range(0f, r * 0.6f)
                canvas.drawCircle(x + kotlin.math.cos(a) * d, y + sin(a) * d, rnd.range(r * 0.08f, r * 0.2f), VPaint.solid(0xFF7A86A8.toInt(), 0.18f))
            }
        }
    }
}

/** Living World clouds tinted by the time of day. Params: count. */
internal object WorldClouds : ArtPainter {
    override val id = "world.clouds"
    override val params = listOf(ArtParam("count", 5f, 1f, 10f, whole = true))
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val k = DayCycle.at(ctx.dayPhase)
        val tint = ctx.color(0, WHITE)
        val day = 1f - k.stars
        val alpha = lerp(0.5f, 0.92f, day)
        val rnd = ctx.rng(14)
        val count = ctx.param("count", 5f).toInt().coerceIn(0, 14)
        for (i in 0 until count) {
            val cx = rnd.range(-0.1f, 1.1f)
            val cy = rnd.range(0.08f, 0.7f) * h
            val w = rnd.range(0.18f, 0.4f) * (1f - 0.3f * cy / h)
            val puffs = 5 + rnd.int(4)
            val light = k.cloud.mix(tint, 0.2f)
            val shade = k.cloudShade
            // Flat base, then shaded and lit puffs.
            canvas.drawOval(cx, cy + w * 0.05f, w * 0.48f, w * 0.09f, VPaint(VFill.Solid(shade), alpha = alpha, blur = ctx.blur(0.006f)))
            for (layer in 0..1) {
                for (p in 0 until puffs) {
                    val t = p / (puffs - 1f)
                    val px = cx + (t - 0.5f) * w * 0.9f
                    val py = cy - sin(PI_F * t) * w * 0.16f * (0.7f + 0.6f * Noise.value(p * 1.7f + i * 3f, ctx.seed))
                    val pr = w * (0.13f + 0.08f * sin(PI_F * t))
                    if (layer == 0) canvas.drawCircle(px, py + pr * 0.18f, pr, VPaint(VFill.Solid(shade), alpha = alpha, blur = ctx.blur(0.004f)))
                    else canvas.drawCircle(px - pr * 0.08f, py - pr * 0.05f, pr * 0.92f, VPaint(VFill.Radial(px - pr * 0.3f, py - pr * 0.4f, pr * 1.4f, intArrayOf(light.lighten(0.3f), light, shade.mix(light, 0.5f)), floatArrayOf(0f, 0.6f, 1f)), alpha = alpha, blur = ctx.blur(0.003f)))
                }
            }
            // Sun- or moonlit rim.
            canvas.drawOval(cx - w * 0.1f, cy - w * 0.2f, w * 0.35f, w * 0.1f, VPaint.glow(k.light, ctx.blur(0.02f), 0.18f * alpha, VBlend.Screen))
        }
    }
}

/** Living World mountain ridges. Params: layer (0 far, 1 near), ridge (height scale). */
internal object WorldMountains : ArtPainter {
    override val id = "world.mountains"
    override val params = listOf(ArtParam("layer", 0f, 0f, 2f, whole = true), ArtParam("ridge", 1f, 0.5f, 2f))
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val k = DayCycle.at(ctx.dayPhase)
        val far = ctx.param("layer", 0f) < 0.5f
        val ridge = ctx.param("ridge", 1f).coerceIn(0.2f, 1.5f)
        val n = 72
        val xs = FloatArray(n)
        val ys = FloatArray(n)
        val baseTop = if (far) 0.22f + (1f - ridge) * 0.3f else 0.34f + (1f - ridge) * 0.22f
        val amp = if (far) 0.36f * ridge else 0.24f * ridge
        for (i in 0 until n) {
            val x = -0.02f + 1.04f * i / (n - 1)
            val noise = if (far) Noise.ridged(x * 2.4f + 3f, ctx.seed + 31) else Noise.fbm(x * 1.8f + 7f, ctx.seed + 47)
            xs[i] = x
            ys[i] = h * (baseTop + amp * (1f - noise))
        }
        val minY = ys.min()
        val body = VPath().moveTo(-0.02f, h).lineTo(xs[0], ys[0])
        body.curveThrough(xs, ys, move = false)
        body.lineTo(1.02f, h).close()
        val color = if (far) k.mountainFar else k.mountainNear
        val fill = if (far) intArrayOf(color.mix(k.light, 0.12f), color, color.mix(k.haze, 0.55f))
        else intArrayOf(color.mix(k.light, 0.06f), color, color.mix(k.forest, 0.5f))
        canvas.drawPath(body, VPaint(VFill.Linear(0f, minY, 0f, h, fill, floatArrayOf(0f, 0.45f, 1f))))
        // Luminous rim along the ridge, strongest on the side facing the sun or moon.
        val (sx, _) = DayCycle.celestial(ctx.dayPhase, 0.82f, 0.62f)
        val rim = VFill.Linear(sx - 0.6f, 0f, sx + 0.6f, 0f, intArrayOf(k.light.clear, k.light.a(0.75f), k.light.clear), floatArrayOf(0f, 0.5f, 1f))
        val ridgeLine = VPath().curveThrough(xs, ys)
        canvas.drawPath(ridgeLine, VPaint(rim, VStyle.Stroke, 0.01f, alpha = if (far) 0.25f else 0.3f, blend = VBlend.Screen, blur = ctx.blur(0.008f)))
        canvas.drawPath(ridgeLine, VPaint(rim, VStyle.Stroke, 0.0022f, alpha = if (far) 0.45f else 0.55f, blend = VBlend.Screen))
        if (far) {
            // Mist settling in the valley.
            canvas.drawPath(VPath().addRect(-0.02f, h * 0.55f, 1.02f, h), VPaint(VFill.Linear(0f, h * 0.55f, 0f, h, intArrayOf(k.haze.clear, k.haze.a(0.5f)), floatArrayOf(0f, 1f))))
        }
    }
}

/** Living World lake reflecting the sky and the sun or moon. */
internal object WorldLake : ArtPainter {
    override val id = "world.lake"
    override val followsTimeOfDay = true

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val k = DayCycle.at(ctx.dayPhase)
        canvas.drawPath(VPath().addRect(0f, 0f, 1f, h), VPaint(VFill.Linear(0f, 0f, 0f, h, intArrayOf(k.waterTop.mix(k.horizon, 0.35f), k.waterTop, k.waterDeep), floatArrayOf(0f, 0.3f, 1f))))
        val (sx, _) = DayCycle.celestial(ctx.dayPhase, 0.82f, 0.62f)
        canvas.drawOval(sx, 0f, 0.35f, 0.08f, VPaint.glow(k.light, ctx.blur(0.05f), 0.35f, VBlend.Screen))
        val rnd = ctx.rng(15)
        // Glitter path below the sun or moon, widening toward the viewer.
        val rows = (34 * ctx.detail).toInt().coerceAtLeast(10)
        for (j in 0 until rows) {
            val t = (j + rnd.next()) / rows
            val y = h * (0.02f + 0.96f * t.pow(1.4f))
            val spread = 0.03f + 0.22f * t
            val x = sx + rnd.range(-spread, spread)
            val len = rnd.range(0.02f, 0.08f) * (0.5f + t)
            val a = (1f - t) * 0.7f
            canvas.drawLine(x - len / 2f, y, x + len / 2f, y, VPaint(VFill.Solid(k.light), VStyle.Stroke, 0.002f + 0.003f * t, VCap.Round, alpha = a, blend = VBlend.Add))
        }
        // Gentle ripples across the whole surface.
        for (j in 0 until (40 * ctx.detail).toInt()) {
            val y = rnd.range(0.05f, 1f) * h
            val x = rnd.next()
            val len = rnd.range(0.03f, 0.12f) * (0.4f + y / h)
            canvas.drawLine(x, y, x + len, y, VPaint.stroke(WHITE, 0.0015f, 0.08f + 0.06f * (1f - k.stars)))
        }
        canvas.drawLine(0f, 0.002f, 1f, 0.002f, VPaint.stroke(k.light, 0.003f, 0.3f))
    }
}

/** Living World foreground: pines and a cabin whose window lights up at night. */
internal object WorldForest : ArtPainter {
    override val id = "world.forest"
    override val followsTimeOfDay = true

    // Cabin area as fractions of the frame (matches the "cabin" interactive region of the theme).
    private const val CABIN_X0 = 0.62f
    private const val CABIN_X1 = 0.82f

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val k = DayCycle.at(ctx.dayPhase)
        val rnd = ctx.rng(16)
        val groundY = { x: Float -> h * 0.64f + 0.02f * sin(TWO_PI * (x * 0.8f + 0.2f)) }
        val back = k.forest.mix(k.mountainNear, 0.45f)
        // Back row of trees.
        for (i in 0 until 22) {
            val x = (i + rnd.range(0f, 1f)) / 22f
            pine(canvas, x, groundY(x) - 0.04f, rnd.range(0.035f, 0.05f), rnd.range(0.1f, 0.17f), back)
        }
        // Ground.
        val gx = FloatArray(24) { -0.02f + 1.04f * it / 23f }
        val ground = VPath().moveTo(-0.02f, h).lineTo(gx[0], groundY(gx[0]))
        ground.curveThrough(gx, FloatArray(24) { groundY(gx[it]) }, move = false)
        ground.lineTo(1.02f, h).close()
        canvas.drawPath(ground, VPaint(VFill.Linear(0f, h * 0.6f, 0f, h, intArrayOf(k.forest.mix(k.mountainNear, 0.2f), k.forest), floatArrayOf(0f, 1f))))
        cabin(canvas, ctx, k, groundY(0.72f))
        // Front row, leaving the cabin visible.
        for (i in 0 until 14) {
            val x = (i + rnd.range(0f, 1f)) / 14f
            if (x > CABIN_X0 - 0.03f && x < CABIN_X1 + 0.03f) continue
            pine(canvas, x, groundY(x) + 0.03f, rnd.range(0.05f, 0.075f), rnd.range(0.2f, 0.32f), k.forest)
        }
        // Moonlit or sunlit tips on the front row.
        canvas.drawPath(VPath().addRect(0f, h * 0.2f, 1f, h * 0.7f), VPaint(VFill.Linear(0f, h * 0.2f, 0f, h * 0.7f, intArrayOf(k.light.a(0.06f), k.light.clear), floatArrayOf(0f, 1f)), blend = VBlend.Screen))
    }

    private fun pine(canvas: VectorCanvas, x: Float, base: Float, halfWidth: Float, height: Float, color: Int) {
        val p = VPath()
        val tiers = 4
        for (t in 0 until tiers) {
            val f0 = t / tiers.toFloat()
            val w = halfWidth * (1f - f0 * 0.62f)
            val y0 = base - height * f0 * 0.85f
            val y1 = y0 - height * 0.42f
            p.moveTo(x - w, y0).lineTo(x, y1).lineTo(x + w, y0).close()
        }
        p.addRect(x - halfWidth * 0.12f, base - height * 0.05f, x + halfWidth * 0.12f, base + height * 0.06f)
        canvas.drawPath(p, VPaint.solid(color))
    }

    private fun cabin(canvas: VectorCanvas, ctx: ArtContext, k: DayCycle.Look, ground: Float) {
        val x0 = 0.655f
        val x1 = 0.785f
        val wallTop = ground - 0.07f
        val wall = k.forest.mix(0xFF5A3B2A.toInt(), 0.35f + 0.25f * (1f - k.stars))
        val roof = k.forest.mix(0xFF2A1C18.toInt(), 0.4f)
        canvas.drawPath(VPath().addRect(x0, wallTop, x1, ground + 0.01f), VPaint.solid(wall))
        canvas.drawPath(VPath().addRect(x1 - 0.03f, wallTop - 0.07f, x1 - 0.015f, wallTop - 0.02f), VPaint.solid(roof))
        canvas.drawPath(VPath().addPolygon(floatArrayOf(x0 - 0.018f, (x0 + x1) / 2f, x1 + 0.018f), floatArrayOf(wallTop + 0.004f, wallTop - 0.06f, wallTop + 0.004f)), VPaint.solid(roof))
        val lamp = ctx.palette.warm.mix(0xFFFFD27A.toInt(), 0.5f)
        val lit = 0.25f + 0.75f * k.lamps
        val wx0 = x0 + 0.022f
        val wy0 = wallTop + 0.018f
        canvas.drawPath(VPath().addRect(wx0, wy0, wx0 + 0.032f, wy0 + 0.026f), VPaint(VFill.Solid(lamp), alpha = lit))
        canvas.drawLine(wx0 + 0.016f, wy0, wx0 + 0.016f, wy0 + 0.026f, VPaint.stroke(wall, 0.0025f))
        canvas.drawOval(wx0 + 0.016f, wy0 + 0.013f, 0.06f, 0.045f, VPaint.glow(lamp, ctx.blur(0.035f), 0.8f * k.lamps))
        canvas.drawPath(VPath().addRect(x1 - 0.045f, wallTop + 0.025f, x1 - 0.022f, ground + 0.01f), VPaint.solid(roof.mix(wall, 0.4f)))
        if (k.lamps > 0.3f) {
            // Smoke curling from the chimney on cold nights.
            val sx = x1 - 0.0225f
            val smoke = VPath().moveTo(sx, wallTop - 0.07f).cubicTo(sx - 0.02f, wallTop - 0.1f, sx + 0.025f, wallTop - 0.13f, sx + 0.005f, wallTop - 0.17f)
            canvas.drawPath(smoke, VPaint(VFill.Solid(k.cloud), VStyle.Stroke, 0.008f, alpha = 0.25f * k.lamps, blur = ctx.blur(0.006f)))
        }
        // Light spilling onto the ground in front of the window.
        canvas.drawOval(wx0 + 0.016f, ground + 0.02f, 0.07f, 0.012f, VPaint.glow(lamp, ctx.blur(0.02f), 0.35f * k.lamps))
    }
}
