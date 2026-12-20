package com.aura.core.artwork

import com.aura.core.graphics.VBlend
import com.aura.core.graphics.VCap
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import com.aura.core.graphics.VectorCanvas
import com.aura.core.graphics.withSave
import kotlin.math.cos
import kotlin.math.pow
import kotlin.math.sin
import kotlin.math.sqrt

/** Aura Pearl: translucent silk ribbons with a pearly sheen. Params: waves, sheen. */
internal object PearlSilk : ArtPainter {
    override val id = "pearl.silk"
    override val params = listOf(ArtParam("waves", 4f, 1f, 8f, whole = true), ArtParam("sheen", 0.8f, 0f, 1f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val waves = ctx.param("waves", 4f).toInt().coerceIn(1, 8)
        val sheen = ctx.param("sheen", 0.8f).coerceIn(0f, 1f)
        val rnd = ctx.rng(1)
        val n = 44
        for (w in 0 until waves) {
            val t = (w + 0.5f) / waves
            val baseY = h * (0.06f + 0.86f * t) + rnd.range(-0.04f, 0.04f) * h
            val amp = rnd.range(0.05f, 0.11f)
            val freq = rnd.range(0.55f, 1.0f)
            val phase = rnd.next()
            val thick = rnd.range(0.12f, 0.24f)
            val tilt = rnd.range(-0.3f, 0.3f)
            val xs = FloatArray(n)
            val top = FloatArray(n)
            val bottom = FloatArray(n)
            val mid = FloatArray(n)
            for (i in 0 until n) {
                val x = -0.15f + 1.3f * i / (n - 1)
                val wave = sin(TWO_PI * (freq * x + phase)) * amp + sin(TWO_PI * (2.3f * freq * x + phase * 1.7f)) * amp * 0.22f
                // Ribbons swell and taper like folded fabric.
                val th = thick * (0.35f + 0.65f * (0.5f + 0.5f * sin(TWO_PI * (0.7f * x + phase * 1.3f))))
                xs[i] = x
                top[i] = baseY + wave + tilt * (x - 0.5f)
                bottom[i] = top[i] + th
                mid[i] = top[i] + th * 0.22f
            }
            val c0 = ctx.color(w, ctx.palette.cyan)
            val c1 = ctx.color(w + 1, ctx.palette.violet)
            val body = VFill.Linear(0f, 0f, 1f, 0f, intArrayOf(c0.clear, c0, c1, c0.a(0.7f), c1.clear), floatArrayOf(0f, 0.22f, 0.52f, 0.8f, 1f))
            canvas.drawPath(band(xs, top, bottom), VPaint(body, blur = ctx.blur(0.02f)))
            // Fold shadow on the lower half gives the ribbon thickness.
            val fold = VFill.Linear(0f, baseY, 0f, baseY + thick, intArrayOf(c1.clear, c1.a(0.45f)), floatArrayOf(0.3f, 1f))
            canvas.drawPath(band(xs, mid, bottom), VPaint(fold, alpha = 0.6f, blur = ctx.blur(0.03f)))
            if (sheen > 0f) {
                val highlight = VFill.Linear(0f, 0f, 1f, 0f, intArrayOf(WHITE.clear, WHITE.a(0.85f), WHITE.a(0.4f), WHITE.clear), floatArrayOf(0.08f, 0.42f, 0.7f, 0.95f))
                canvas.drawPath(VPath().curveThrough(xs, mid), VPaint(highlight, VStyle.Stroke, 0.012f, alpha = 0.45f * sheen, blur = ctx.blur(0.01f)))
                canvas.drawPath(VPath().curveThrough(xs, mid), VPaint(highlight, VStyle.Stroke, 0.0025f, alpha = 0.7f * sheen))
            }
        }
    }
}

/** Aura Pearl: floating pearlescent orbs. Params: count. */
internal object PearlOrbs : ArtPainter {
    override val id = "pearl.orbs"
    override val params = listOf(ArtParam("count", 7f, 1f, 14f, whole = true))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val count = ctx.param("count", 7f).toInt().coerceIn(1, 24)
        val rnd = ctx.rng(2)
        val placed = ArrayList<Triple<Float, Float, Float>>()
        for (i in 0 until count) {
            var x = 0f; var y = 0f; var r = 0f
            for (attempt in 0 until 24) {
                r = rnd.range(0.05f, 0.17f) * (if (i == 0) 1.4f else 1f)
                x = rnd.range(0.04f, 0.96f)
                y = rnd.range(0.04f, 0.96f) * h
                if (placed.none { (px, py, pr) -> sqrt((px - x) * (px - x) + (py - y) * (py - y)) < (pr + r) * 0.9f }) break
            }
            placed += Triple(x, y, r)
            val c = ctx.color(i, ctx.palette.neon[i % 6])
            // Ambient light the orb casts around itself.
            canvas.drawCircle(x, y, r * 2.2f, VPaint(VFill.Radial(x, y, r * 2.2f, intArrayOf(c.a(0.35f), c.clear), floatArrayOf(0f, 1f))))
            // Body: lit from the upper left like the rest of the interface.
            canvas.drawCircle(x, y, r, VPaint(VFill.Radial(x - r * 0.35f, y - r * 0.4f, r * 1.45f, intArrayOf(c.lighten(0.75f), c.lighten(0.2f), c, c.a(0.55f)), floatArrayOf(0f, 0.35f, 0.75f, 1f))))
            // Iridescent rim and pearl highlight.
            canvas.drawCircle(x, y, r * 0.985f, VPaint(VFill.Linear(x - r, y - r, x + r, y + r, intArrayOf(WHITE.a(0.8f), c.lighten(0.5f).a(0.2f), WHITE.a(0.5f)), floatArrayOf(0f, 0.55f, 1f)), VStyle.Stroke, r * 0.03f))
            canvas.drawOval(x - r * 0.33f, y - r * 0.42f, r * 0.32f, r * 0.2f, VPaint(VFill.Radial(x - r * 0.33f, y - r * 0.42f, r * 0.32f, intArrayOf(WHITE.a(0.9f), WHITE.clear), floatArrayOf(0f, 1f)), blur = ctx.blur(r * 0.04f)))
        }
    }
}

/** Aura Obsidian: thin luminous light lines on deep black. Params: lines, angle, intensity. */
internal object ObsidianLightLines : ArtPainter {
    override val id = "obsidian.lightlines"
    override val params = listOf(ArtParam("lines", 7f, 1f, 14f, whole = true), ArtParam("intensity", 0.55f, 0f, 1f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val lines = ctx.param("lines", 7f).toInt().coerceIn(1, 20)
        val intensity = ctx.param("intensity", 0.55f).coerceIn(0f, 1.5f)
        val rnd = ctx.rng(3)
        val span = sqrt(1f + h * h)
        canvas.withSave {
            translate(0.5f, h / 2f)
            rotate(ctx.param("angle", -24f))
            for (i in 0 until lines) {
                val y = (i + 0.5f) / lines * span - span / 2f + rnd.range(-0.06f, 0.06f)
                val len = rnd.range(0.45f, 1.3f) * span
                val cx = rnd.range(-0.35f, 0.35f) * span
                val x0 = cx - len / 2f
                val x1 = cx + len / 2f
                val c = ctx.color(i, ctx.palette.cyan)
                val bright = rnd.range(0.45f, 1f) * intensity
                val hot = rnd.range(0.35f, 0.65f)
                // Diffuse light the line throws on the surface around it.
                drawLine(x0, y, x1, y, VPaint(VFill.Linear(x0, y, x1, y, intArrayOf(c.clear, c.a(bright * 0.55f), c.clear), floatArrayOf(0f, hot, 1f)), VStyle.Stroke, 0.05f, VCap.Butt, blend = VBlend.Add, blur = ctx.blur(0.04f)))
                drawLine(x0, y, x1, y, VPaint(VFill.Linear(x0, y, x1, y, intArrayOf(c.clear, c.a(bright * 0.8f), c.clear), floatArrayOf(0f, hot, 1f)), VStyle.Stroke, 0.012f, VCap.Butt, blend = VBlend.Add, blur = ctx.blur(0.008f)))
                // Filament with a white-hot centre.
                drawLine(x0, y, x1, y, VPaint(
                    VFill.Linear(x0, y, x1, y, intArrayOf(c.clear, c.a(bright), WHITE.a(minOf(1f, bright * 1.3f)), c.a(bright), c.clear), floatArrayOf(0f, hot - 0.25f, hot, hot + 0.25f, 1f).map { it.coerceIn(0f, 1f) }.toFloatArray().let(::monotonic)),
                    VStyle.Stroke, 0.0028f, VCap.Round, blend = VBlend.Add,
                ))
            }
            // A few short streaks add depth without clutter.
            for (i in 0 until (lines / 2)) {
                val y = rnd.range(-0.5f, 0.5f) * span
                val x = rnd.range(-0.4f, 0.4f) * span
                val len = rnd.range(0.06f, 0.16f)
                val c = ctx.color(i + 1, ctx.palette.violet)
                drawLine(x, y, x + len, y, VPaint(VFill.Linear(x, y, x + len, y, intArrayOf(c.clear, c.a(0.8f * intensity), c.clear), floatArrayOf(0f, 0.5f, 1f)), VStyle.Stroke, 0.002f, blend = VBlend.Add))
            }
        }
    }

    private fun monotonic(stops: FloatArray): FloatArray {
        for (i in 1 until stops.size) if (stops[i] <= stops[i - 1]) stops[i] = minOf(1f, stops[i - 1] + 0.001f)
        return stops
    }
}

/** Aura Obsidian: planet-rim horizon glowing at the bottom of the page. Params: height. */
internal object ObsidianHorizon : ArtPainter {
    override val id = "obsidian.horizon"
    override val params = listOf(ArtParam("height", 0.22f, 0.05f, 0.5f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val c0 = ctx.color(0, ctx.palette.violet)
        val c1 = ctx.color(1, ctx.palette.cyan)
        val top = h * (1f - ctx.param("height", 0.22f).coerceIn(0.05f, 0.8f))
        val r = 1.45f
        val cx = 0.5f
        val cy = top + r
        val outer = r + 0.26f
        // Atmosphere: light scattering just above the rim.
        canvas.drawCircle(cx, cy, outer, VPaint(VFill.Radial(cx, cy, outer,
            intArrayOf(c0.clear, c0.clear, c0.a(0.6f), c1.a(0.2f), c1.clear),
            floatArrayOf(0f, (r - 0.015f) / outer, r / outer, (r + 0.07f) / outer, 1f)), blend = VBlend.Add))
        // Planet body.
        canvas.drawCircle(cx, cy, r, VPaint(VFill.Linear(0f, top, 0f, top + 0.35f, intArrayOf(0xFF0B0A14.toInt(), BLACK), floatArrayOf(0f, 1f))))
        // Rim light: brightest at the centre, colour shifting from cyan to violet.
        val rim = VFill.Linear(0f, 0f, 1f, 0f, intArrayOf(c1.clear, c1.a(0.9f), WHITE, c0.a(0.9f), c0.clear), floatArrayOf(0.02f, 0.3f, 0.5f, 0.7f, 0.98f))
        canvas.drawCircle(cx, cy, r, VPaint(rim, VStyle.Stroke, 0.025f, alpha = 0.45f, blend = VBlend.Add, blur = ctx.blur(0.02f)))
        canvas.drawCircle(cx, cy, r, VPaint(rim, VStyle.Stroke, 0.0035f, blend = VBlend.Add))
        // Light bleeding upward from the brightest point.
        canvas.drawOval(0.5f, top, 0.5f, 0.1f, VPaint.glow(c0, ctx.blur(0.09f), 0.35f))
        canvas.drawOval(0.5f, top, 0.18f, 0.025f, VPaint.glow(WHITE, ctx.blur(0.03f), 0.25f))
    }
}

/** Starfield (Aurora theme). Params: density, constellations. */
internal object SkyStars : ArtPainter {
    override val id = "sky.stars"
    override val params = listOf(ArtParam("density", 1f, 0.2f, 2.5f), ArtParam("constellations", 0f, 0f, 1f, whole = true))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val color = ctx.color(0, ctx.palette.onBackground)
        Stars.draw(canvas, ctx, color, ctx.height, ctx.param("density", 1f), alpha0 = 1f, salt = 4)
        if (ctx.param("constellations", 0f) > 0f) Stars.constellations(canvas, ctx, color, ctx.height)
    }
}

internal object Stars {
    fun draw(canvas: VectorCanvas, ctx: ArtContext, color: Int, extent: Float, density: Float, alpha0: Float, salt: Int) {
        // Dark "stars" on a light page read as dust: keep them faint there.
        val alpha = if (luminance(color) < 0.4f) alpha0 * 0.35f else alpha0
        if (alpha <= 0.01f) return
        val rnd = ctx.rng(salt)
        val count = (240f * density * extent * ctx.detail).toInt().coerceIn(0, 6000)
        // Tiny stars batched into three paths (by height, fading toward the horizon).
        val bands = Array(3) { VPath() }
        for (i in 0 until count) {
            val x = rnd.next()
            val y = rnd.next().pow(1.35f) * extent
            val p = rnd.next()
            when {
                p < 0.86f -> {
                    val r = rnd.range(0.0008f, 0.0017f)
                    bands[(y / extent * 3f).toInt().coerceIn(0, 2)].addOval(x, y, r, r)
                }
                p < 0.985f -> {
                    val r = rnd.range(0.0018f, 0.003f)
                    val a = alpha * (1f - 0.5f * y / extent)
                    canvas.drawCircle(x, y, r * 4f, VPaint.glow(color, ctx.blur(r * 3f), 0.3f * a))
                    canvas.drawCircle(x, y, r, VPaint.solid(color, 0.95f * a))
                }
                else -> sparkle(canvas, ctx, x, y, rnd.range(0.012f, 0.028f), color, alpha)
            }
        }
        val fades = floatArrayOf(0.85f, 0.6f, 0.35f)
        for (b in 0 until 3) canvas.drawPath(bands[b], VPaint.solid(color, fades[b] * alpha))
    }

    private fun luminance(c: Int): Float = (0.2126f * ((c ushr 16) and 0xFF) + 0.7152f * ((c ushr 8) and 0xFF) + 0.0722f * (c and 0xFF)) / 255f

    fun sparkle(canvas: VectorCanvas, ctx: ArtContext, x: Float, y: Float, size: Float, color: Int, alpha: Float) {
        canvas.drawCircle(x, y, size * 0.6f, VPaint.glow(color, ctx.blur(size * 0.5f), 0.4f * alpha))
        val arm = VFill.Linear(x - size, y, x + size, y, intArrayOf(color.clear, color, color.clear), floatArrayOf(0f, 0.5f, 1f))
        canvas.drawLine(x - size, y, x + size, y, VPaint(arm, VStyle.Stroke, size * 0.07f, alpha = alpha, blend = VBlend.Add))
        val armV = VFill.Linear(x, y - size, x, y + size, intArrayOf(color.clear, color, color.clear), floatArrayOf(0f, 0.5f, 1f))
        canvas.drawLine(x, y - size, x, y + size, VPaint(armV, VStyle.Stroke, size * 0.07f, alpha = alpha, blend = VBlend.Add))
        canvas.drawCircle(x, y, size * 0.09f, VPaint.solid(WHITE, alpha))
    }

    fun constellations(canvas: VectorCanvas, ctx: ArtContext, color: Int, extent: Float) {
        val rnd = ctx.rng(41)
        repeat(3) { k ->
            var x = rnd.range(0.15f, 0.85f)
            var y = rnd.range(0.08f, 0.5f) * extent
            val xs = FloatArray(5)
            val ys = FloatArray(5)
            for (i in 0 until 5) {
                xs[i] = x; ys[i] = y
                val ang = rnd.range(0f, TWO_PI)
                val step = rnd.range(0.05f, 0.11f)
                x = (x + cos(ang) * step).coerceIn(0.05f, 0.95f)
                y = (y + sin(ang) * step).coerceIn(0.03f, extent * 0.6f)
            }
            val line = VPath().moveTo(xs[0], ys[0])
            for (i in 1 until 5) line.lineTo(xs[i], ys[i])
            canvas.drawPath(line, VPaint.stroke(color, 0.0012f, 0.22f))
            for (i in 0 until 5) {
                canvas.drawCircle(xs[i], ys[i], 0.009f, VPaint.glow(color, ctx.blur(0.007f), 0.35f))
                canvas.drawCircle(xs[i], ys[i], 0.0028f + 0.0006f * ((i + k) % 3), VPaint.solid(color))
            }
        }
    }
}

/** Aura Aurora: curtains of light with vertical rays. Params: ribbons, height. */
internal object AuroraRibbons : ArtPainter {
    override val id = "aurora.ribbons"
    override val params = listOf(ArtParam("ribbons", 3f, 1f, 6f, whole = true), ArtParam("height", 0.5f, 0.2f, 0.9f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val ribbons = ctx.param("ribbons", 3f).toInt().coerceIn(1, 6)
        val heightFrac = ctx.param("height", 0.5f).coerceIn(0.1f, 1f)
        val rnd = ctx.rng(5)
        val n = 40
        for (r in 0 until ribbons) {
            val baseY = h * rnd.range(0.28f, 0.6f)
            val amp = rnd.range(0.04f, 0.1f)
            val freq = rnd.range(0.45f, 1.1f)
            val phase = rnd.next()
            val curtain = h * heightFrac * rnd.range(0.55f, 0.95f)
            val xs = FloatArray(n)
            val base = FloatArray(n)
            val top = FloatArray(n)
            for (i in 0 until n) {
                val x = -0.2f + 1.4f * i / (n - 1)
                xs[i] = x
                base[i] = baseY + amp * sin(TWO_PI * (freq * x + phase)) + amp * 0.35f * sin(TWO_PI * (2.7f * freq * x + phase * 2f))
                top[i] = base[i] - curtain * (0.55f + 0.45f * Noise.fbm(x * 3f + r * 10f, ctx.seed + r))
            }
            val c0 = ctx.color(r, ctx.palette.emerald)
            val c1 = ctx.color(r + 1, ctx.palette.violet)
            // The fade starts just below the lowest point of the hem, so the wavy hem itself (not a
            // straight gradient line) is the curtain's lower boundary.
            val hemLow = base.max() + 0.01f
            val crest = top.min()
            val fill = VFill.Linear(0f, hemLow, 0f, crest, intArrayOf(c0.clear, c0.a(0.85f), c0.mix(c1, 0.5f).a(0.45f), c1.a(0.18f), c1.clear), floatArrayOf(0f, 0.05f, 0.35f, 0.7f, 1f))
            canvas.drawPath(band(xs, top, base), VPaint(fill, blur = ctx.blur(0.03f), blend = VBlend.Add))
            // Rays: thin vertical streaks rising from the hem.
            val rays = (30 * ctx.detail).toInt()
            for (k in 0 until rays) {
                val x = rnd.range(0f, 1f)
                val idx = ((x + 0.2f) / 1.4f * (n - 1)).toInt().coerceIn(0, n - 1)
                val y0 = base[idx]
                val len = (base[idx] - top[idx]) * rnd.range(0.35f, 1f)
                val ray = VFill.Linear(x, y0, x, y0 - len, intArrayOf(c0.lighten(0.3f).a(0.55f), c1.a(0.15f), c1.clear), floatArrayOf(0f, 0.6f, 1f))
                canvas.drawLine(x, y0, x, y0 - len, VPaint(ray, VStyle.Stroke, rnd.range(0.002f, 0.007f), VCap.Butt, blend = VBlend.Add, blur = ctx.blur(0.004f)))
            }
            // Bright hem along the lower edge.
            canvas.drawPath(VPath().curveThrough(xs, base), VPaint(VFill.Solid(c0.lighten(0.45f)), VStyle.Stroke, 0.008f, alpha = 0.55f, blend = VBlend.Add, blur = ctx.blur(0.008f)))
        }
    }
}

/** Aura Organic: soft fluid shapes. Params: count, softness. */
internal object OrganicBlobs : ArtPainter {
    override val id = "organic.blobs"
    override val params = listOf(ArtParam("count", 5f, 1f, 10f, whole = true), ArtParam("softness", 0.85f, 0.3f, 1f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val count = ctx.param("count", 5f).toInt().coerceIn(1, 12)
        val softness = ctx.param("softness", 0.85f).coerceIn(0f, 1f)
        val rnd = ctx.rng(6)
        for (i in 0 until count) {
            // Alternate sides down the page so colour flows behind the whole layout.
            val cx = if (i % 2 == 0) rnd.range(0.02f, 0.42f) else rnd.range(0.58f, 0.98f)
            val cy = ((i + rnd.range(0.2f, 0.8f)) / count) * h
            val r = rnd.range(0.26f, 0.42f)
            val pts = 9
            val xs = FloatArray(pts)
            val ys = FloatArray(pts)
            for (k in 0 until pts) {
                val ang = TWO_PI * k / pts + rnd.range(-0.15f, 0.15f)
                val rr = r * (0.72f + 0.5f * Noise.value(k * 0.9f + i * 7.3f, ctx.seed + 17))
                xs[k] = cx + cos(ang) * rr
                ys[k] = cy + sin(ang) * rr * 0.9f
            }
            val c = ctx.color(i, ctx.palette.neon[(i + 3) % 6])
            // Colour bleeding onto the surroundings, then the body itself.
            canvas.drawCircle(cx, cy, r * 1.5f, VPaint(VFill.Radial(cx, cy, r * 1.5f, intArrayOf(c.a(0.45f), c.clear), floatArrayOf(0f, 1f))))
            val fill = VFill.Radial(cx - r * 0.25f, cy - r * 0.3f, r * 1.35f, intArrayOf(c.lighten(0.3f), c, c.a(0.75f)), floatArrayOf(0f, 0.6f, 1f))
            canvas.drawPath(VPath().smoothThrough(xs, ys), VPaint(fill, blur = ctx.blur(0.01f + softness * 0.035f)))
            // Soft-UI highlight: a gentle lit crest on the upper left.
            canvas.drawOval(cx - r * 0.25f, cy - r * 0.32f, r * 0.42f, r * 0.26f, VPaint.glow(WHITE, ctx.blur(r * 0.3f), 0.2f * softness, VBlend.Normal))
        }
    }
}

/** Film grain overlay (drawn once into a cached layer). */
internal object NoiseGrain : ArtPainter {
    override val id = "noise.grain"

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val rnd = ctx.rng(7)
        val count = (9000f * ctx.height * ctx.detail).toInt().coerceIn(0, 40_000)
        val darkDots = VPath()
        val lightDots = VPath()
        for (i in 0 until count) {
            val x = rnd.next()
            val y = rnd.next() * ctx.height
            val s = rnd.range(0.0009f, 0.0016f)
            (if (rnd.chance(0.55f)) darkDots else lightDots).addRect(x, y, x + s, y + s)
        }
        canvas.drawPath(darkDots, VPaint.solid(BLACK, 0.9f))
        canvas.drawPath(lightDots, VPaint.solid(WHITE, 0.55f))
    }
}

/** Aura Crystal: light rays falling from the upper left. Params: rays. */
internal object CrystalRays : ArtPainter {
    override val id = "crystal.rays"
    override val params = listOf(ArtParam("rays", 5f, 1f, 10f, whole = true))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val rays = ctx.param("rays", 5f).toInt().coerceIn(1, 12)
        val rnd = ctx.rng(8)
        val sx = 0.12f
        val sy = -0.08f
        val len = h * 1.5f
        for (i in 0 until rays) {
            val a = Math.toRadians((22.0 + 55.0 * (i + rnd.range(0.2f, 0.8f)) / rays)).toFloat()
            val s = Math.toRadians(rnd.range(1.5f, 5f).toDouble()).toFloat()
            val x1 = sx + cos(a - s) * len
            val y1 = sy + sin(a - s) * len
            val x2 = sx + cos(a + s) * len
            val y2 = sy + sin(a + s) * len
            val c = ctx.color(i, ctx.palette.cyan)
            val fill = VFill.Linear(sx, sy, (x1 + x2) / 2f, (y1 + y2) / 2f, intArrayOf(c.a(0.6f), c.a(0.2f), c.clear), floatArrayOf(0f, 0.4f, 1f))
            canvas.drawPath(VPath().addPolygon(floatArrayOf(sx, x1, x2), floatArrayOf(sy, y1, y2)), VPaint(fill, blur = ctx.blur(0.02f)))
        }
        canvas.drawCircle(sx, sy + 0.03f, 0.22f, VPaint.glow(WHITE, ctx.blur(0.12f), 0.35f))
    }
}

/** Aura Crystal: floating faceted prisms with chromatic dispersion. Params: count, dispersion. */
internal object CrystalPrisms : ArtPainter {
    override val id = "crystal.prisms"
    override val params = listOf(ArtParam("count", 6f, 1f, 12f, whole = true), ArtParam("dispersion", 0.8f, 0f, 1f))

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val count = ctx.param("count", 6f).toInt().coerceIn(1, 16)
        val dispersion = ctx.param("dispersion", 0.8f).coerceIn(0f, 1.5f)
        val rnd = ctx.rng(9)
        for (i in 0 until count) {
            val cx = rnd.range(0.08f, 0.92f)
            val cy = ((i + rnd.range(0.15f, 0.85f)) / count) * h
            val size = rnd.range(0.05f, 0.13f)
            val sides = intArrayOf(3, 4, 6)[rnd.int(3)]
            val rot = rnd.range(0f, TWO_PI)
            val stretch = if (sides == 4) 1.7f else 1f
            val xs = FloatArray(sides)
            val ys = FloatArray(sides)
            for (k in 0 until sides) {
                val ang = rot + TWO_PI * k / sides
                xs[k] = cx + cos(ang) * size
                ys[k] = cy + sin(ang) * size * stretch
            }
            val apexX = cx + size * 0.18f
            val apexY = cy - size * 0.12f
            for (k in 0 until sides) {
                val j = (k + 1) % sides
                val ca = ctx.color(i + k, ctx.palette.neon[(i + k) % 6])
                val cb = ctx.color(i + k + 1, ctx.palette.neon[(i + k + 1) % 6])
                val facet = VFill.Linear(xs[k], ys[k], xs[j], ys[j], intArrayOf(ca.a(0.42f), WHITE.a(0.22f), cb.a(0.32f)), floatArrayOf(0f, 0.5f, 1f))
                canvas.drawPath(VPath().addPolygon(floatArrayOf(apexX, xs[k], xs[j]), floatArrayOf(apexY, ys[k], ys[j])), VPaint(facet))
                canvas.drawLine(apexX, apexY, xs[k], ys[k], VPaint.stroke(WHITE, 0.0012f, 0.3f))
            }
            val outline = VPath().addPolygon(xs, ys)
            if (dispersion > 0f) {
                val off = 0.0035f * dispersion
                canvas.withSave { translate(off, 0f); drawPath(outline, VPaint(VFill.Solid(ctx.palette.cyan), VStyle.Stroke, 0.002f, alpha = 0.55f, blend = VBlend.Add)) }
                canvas.withSave { translate(-off, 0f); drawPath(outline, VPaint(VFill.Solid(ctx.palette.rose), VStyle.Stroke, 0.002f, alpha = 0.55f, blend = VBlend.Add)) }
            }
            canvas.drawPath(outline, VPaint.stroke(WHITE, 0.0022f, 0.65f))
            val top = ys.indices.minByOrNull { ys[it] }!!
            Stars.sparkle(canvas, ctx, xs[top], ys[top], size * 0.35f, WHITE, 0.7f)
        }
    }
}

/** Aura Crystal: a tilted slab of glass catching the light (drawn inside its own frame). */
internal object CrystalSlab : ArtPainter {
    override val id = "crystal.slab"

    override fun paint(canvas: VectorCanvas, ctx: ArtContext) {
        val h = ctx.height
        val c0 = ctx.color(0, ctx.palette.cyan)
        val c1 = ctx.color(1, ctx.palette.violet)
        val r = 0.07f
        val body = VPath().addRoundRect(0f, 0f, 1f, h, r)
        canvas.drawPath(body, VPaint(VFill.Linear(0f, 0f, 1f, h, intArrayOf(WHITE.a(0.32f), c0.a(0.6f), c1.a(0.5f), WHITE.a(0.08f)), floatArrayOf(0f, 0.35f, 0.72f, 1f))))
        // Light refracted through the glass pools in soft coloured caustics.
        canvas.drawOval(0.3f, h * 0.62f, 0.26f, h * 0.22f, VPaint.glow(c0, ctx.blur(0.07f), 0.5f, VBlend.Screen))
        canvas.drawOval(0.76f, h * 0.32f, 0.2f, h * 0.18f, VPaint.glow(c1, ctx.blur(0.06f), 0.45f, VBlend.Screen))
        // Diagonal reflection band.
        val band = VPath().addPolygon(floatArrayOf(0.14f, 0.34f, 0.1f, -0.1f), floatArrayOf(0f, 0f, h, h))
        canvas.drawPath(band, VPaint(VFill.Linear(0.1f, 0f, 0.3f, 0f, intArrayOf(WHITE.clear, WHITE.a(0.22f), WHITE.clear), floatArrayOf(0f, 0.5f, 1f)), blur = ctx.blur(0.01f)))
        // Lit edges: bright top-left, faint bottom-right, plus an inner bevel.
        canvas.drawPath(body, VPaint(VFill.Linear(0f, 0f, 1f, h, intArrayOf(WHITE.a(0.9f), WHITE.a(0.18f), WHITE.a(0.06f), WHITE.a(0.45f)), floatArrayOf(0f, 0.4f, 0.75f, 1f)), VStyle.Stroke, 0.006f))
        canvas.drawPath(VPath().addRoundRect(0.014f, 0.014f, 0.986f, h - 0.014f, r * 0.8f), VPaint.stroke(WHITE, 0.002f, 0.22f))
    }
}
