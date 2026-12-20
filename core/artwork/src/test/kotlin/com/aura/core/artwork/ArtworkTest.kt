package com.aura.core.artwork

import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VectorCanvas
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.theme.BuiltInThemes
import kotlin.math.abs
import kotlin.test.assertEquals
import kotlin.test.assertNotEquals
import kotlin.test.assertTrue
import kotlin.test.fail
import org.junit.Test

/** Records every primitive and fails on non-finite geometry or paint values. */
private class RecordingCanvas : VectorCanvas {
    val log = StringBuilder()
    var primitives = 0
    var commands = 0
    var blurred = 0
    private var depth = 0

    private fun check(v: Float, what: String) { if (!v.isFinite()) fail("non-finite $what") }

    override fun save() { depth++; log.append("S") }
    override fun restore() { depth--; check(if (depth < 0) Float.NaN else 0f, "restore without save"); log.append("R") }
    override fun translate(dx: Float, dy: Float) { check(dx, "translate"); check(dy, "translate"); log.append("T$dx,$dy") }
    override fun rotate(degrees: Float) { check(degrees, "rotate"); log.append("O$degrees") }
    override fun scale(sx: Float, sy: Float) { check(sx, "scale"); check(sy, "scale"); log.append("C$sx,$sy") }

    override fun drawPath(path: VPath, paint: VPaint) {
        primitives++
        commands += path.commands.size
        if (paint.blur > 0f) blurred++
        check(paint.alpha, "alpha"); check(paint.blur, "blur"); check(paint.strokeWidth, "stroke")
        if (paint.blur < 0f || paint.alpha < 0f) fail("negative paint value")
        when (val f = paint.fill) {
            is VFill.Solid -> Unit
            is VFill.Linear -> {
                listOf(f.x0, f.y0, f.x1, f.y1).forEach { check(it, "gradient") }
                checkStops(f.colors, f.stops)
            }
            is VFill.Radial -> {
                listOf(f.cx, f.cy, f.radius).forEach { check(it, "gradient") }
                if (f.radius <= 0f) fail("radial gradient needs a positive radius")
                checkStops(f.colors, f.stops)
            }
        }
        for (c in path.commands) when (c) {
            is VPath.MoveTo -> { check(c.x, "x"); check(c.y, "y"); log.append("m${c.x},${c.y}") }
            is VPath.LineTo -> { check(c.x, "x"); check(c.y, "y"); log.append("l${c.x},${c.y}") }
            is VPath.QuadTo -> listOf(c.x1, c.y1, c.x, c.y).forEach { check(it, "quad") }
            is VPath.CubicTo -> listOf(c.x1, c.y1, c.x2, c.y2, c.x, c.y).forEach { check(it, "cubic") }
            VPath.Close -> Unit
        }
        log.append("|").append(paint.alpha).append(paint.blend).append(
            when (val f = paint.fill) {
                is VFill.Solid -> f.argb.toString(16)
                is VFill.Linear -> f.colors.joinToString(",") { it.toString(16) }
                is VFill.Radial -> f.colors.joinToString(",") { it.toString(16) }
            },
        )
    }

    private fun checkStops(colors: IntArray, stops: FloatArray) {
        if (colors.size != stops.size) fail("colours and stops differ in length")
        for (i in stops.indices) {
            if (stops[i] !in 0f..1f) fail("stop outside 0..1: ${stops[i]}")
            if (i > 0 && stops[i] < stops[i - 1]) fail("stops not ascending: ${stops.toList()}")
        }
    }
}

class ArtworkTest {
    private fun render(id: String, ctx: ArtContext): RecordingCanvas =
        RecordingCanvas().also { ArtPainters[id]!!.paint(it, ctx) }

    @Test
    fun everyPainterUsedByBuiltInThemesExists() {
        val used = BuiltInThemes.all().flatMap { t -> t.scene.pages.flatMap { p -> p.layers.mapNotNull { (it.content as? LayerContent.Artwork)?.painter } } }.toSet()
        assertEquals(18, used.size)
        val missing = used - ArtPainters.all.keys
        assertTrue(missing.isEmpty(), "missing painters: $missing")
        assertEquals(ArtPainters.all.keys, used, "every painter is used by a built-in theme")
    }

    @Test
    fun declaredParametersAreSaneAndActuallyReadByTheirPainter() {
        val declared = ArtPainters.all.values.filter { it.params.isNotEmpty() }
        assertEquals(12, declared.size)
        for (painter in declared) {
            assertEquals(painter.params.size, painter.params.map { it.name }.toSet().size, "${painter.id} repeats a parameter")
            for (param in painter.params) {
                assertTrue(param.min < param.max && param.default in param.min..param.max, "${painter.id}.${param.name} range")
                fun drawn(v: Float) = render(painter.id, ArtContext(2.17f, emptyList(), mapOf(param.name to v), seed = 5, dayPhase = 0.3f, quality = ArtQuality.High)).log.toString()
                assertNotEquals(drawn(param.min), drawn(param.max), "${painter.id} ignores ${param.name}")
            }
        }
    }

    @Test
    fun paintersDrawFiniteGeometryInEveryConfiguration() {
        val colorsSets = listOf(emptyList(), listOf(0x5922E4F0, 0x4DA26BFF), listOf(0xFFFF4FA3.toInt()))
        val params = listOf(emptyMap(), mapOf("count" to 500f, "lines" to 99f, "waves" to 50f, "ribbons" to 40f, "rays" to 60f, "density" to 10f, "height" to 5f, "layer" to 1f, "ridge" to 9f), mapOf("count" to 0f, "density" to 0f, "height" to -1f, "sheen" to Float.NaN))
        for ((id, _) in ArtPainters.all) for (h in listOf(0.3f, 1f, 2.17f)) for (q in ArtQuality.entries) for (phase in listOf(0f, 0.24f, 0.5f, 0.76f, 0.99f)) {
            for (colors in colorsSets) for (p in params) {
                val canvas = try {
                    render(id, ArtContext(h, colors, p, seed = 3, dayPhase = phase, quality = q))
                } catch (e: Throwable) {
                    throw AssertionError("$id h=$h q=$q phase=$phase params=$p: ${e.message}", e)
                }
                assertTrue(canvas.primitives < 60_000, "$id draws too many primitives")
                assertTrue(canvas.commands < 400_000, "$id builds oversized paths")
            }
        }
    }

    @Test
    fun outputIsDeterministicPerSeed() {
        for (id in ArtPainters.all.keys) {
            val a = render(id, ArtContext(2f, seed = 7, dayPhase = 0.9f)).log.toString()
            val b = render(id, ArtContext(2f, seed = 7, dayPhase = 0.9f)).log.toString()
            assertEquals(a, b, "$id must be reproducible")
        }
        val seeded = listOf("pearl.orbs", "sky.stars", "organic.blobs", "crystal.prisms", "world.mountains", "world.clouds", "noise.grain")
        for (id in seeded) assertNotEquals(render(id, ArtContext(2f, seed = 1)).log.toString(), render(id, ArtContext(2f, seed = 2)).log.toString(), "$id varies with the seed")
    }

    @Test
    fun lowQualityDrawsLessDetail() {
        for (id in listOf("sky.stars", "noise.grain", "world.lake")) {
            val high = render(id, ArtContext(2f, quality = ArtQuality.High, dayPhase = 0f))
            val low = render(id, ArtContext(2f, quality = ArtQuality.Low, dayPhase = 0f))
            assertTrue(low.commands < high.commands * 0.7, "$id: ${low.commands} vs ${high.commands}")
        }
    }

    @Test
    fun dayCycleIsContinuousAndWraps() {
        fun channels(c: Int) = intArrayOf((c ushr 16) and 0xFF, (c ushr 8) and 0xFF, c and 0xFF)
        fun maxDelta(a: DayCycle.Look, b: DayCycle.Look): Int = listOf(
            a.skyTop to b.skyTop, a.horizon to b.horizon, a.light to b.light, a.mountainFar to b.mountainFar, a.waterTop to b.waterTop, a.forest to b.forest,
        ).maxOf { (x, y) -> channels(x).zip(channels(y)).maxOf { (p, q) -> abs(p - q) } }
        var phase = 0f
        while (phase < 1f) {
            val d = maxDelta(DayCycle.at(phase), DayCycle.at(phase + 0.002f))
            assertTrue(d <= 12, "colour jump of $d at phase $phase")
            phase += 0.002f
        }
        assertTrue(maxDelta(DayCycle.at(0.9995f), DayCycle.at(0.0005f)) <= 2, "midnight wraps smoothly")
        val a = DayCycle.at(0.3f)
        val b = DayCycle.at(1.3f)
        assertTrue(maxDelta(a, b) <= 1 && abs(a.stars - b.stars) < 1e-3f, "phases repeat every day")
        assertEquals(1f, DayCycle.at(0f).stars)
        assertEquals(0f, DayCycle.at(0.5f).stars)
        assertTrue(DayCycle.at(0.95f).lamps > 0.9f && DayCycle.at(0.5f).lamps == 0f)
        assertTrue(DayCycle.isDay(0.5f) && !DayCycle.isDay(0.1f) && !DayCycle.isDay(0.9f))
    }

    @Test
    fun sunAndMoonFollowArcsInsideTheSky() {
        var phase = 0f
        while (phase < 1f) {
            val (x, y) = DayCycle.celestial(phase, 0.82f, 0.62f)
            assertTrue(x in 0.12f..0.88f && y in 0.19f..0.821f, "phase $phase → ($x, $y)")
            phase += 0.01f
        }
        val (_, noon) = DayCycle.celestial(0.5f, 0.82f, 0.62f)
        val (_, midnight) = DayCycle.celestial(0f, 0.82f, 0.62f)
        assertEquals(0.2f, noon, 0.01f)
        assertEquals(0.2f, midnight, 0.01f)
        val (morningX, _) = DayCycle.celestial(0.3f, 0.82f, 0.62f)
        val (eveningX, _) = DayCycle.celestial(0.7f, 0.82f, 0.62f)
        assertTrue(morningX < 0.5f && eveningX > 0.5f, "the sun moves left to right")
    }

    @Test
    fun timeOfDayChangesTheLivingWorld() {
        assertEquals(0, render("world.stars", ArtContext(2.17f, dayPhase = 0.5f)).primitives, "no stars at noon")
        assertTrue(render("world.stars", ArtContext(2.17f, dayPhase = 0f)).primitives > 3)
        for (id in ArtPainters.all.filterValues { it.followsTimeOfDay }.keys) {
            assertNotEquals(render(id, ArtContext(1f, dayPhase = 0.5f)).log.toString(), render(id, ArtContext(1f, dayPhase = 0.95f)).log.toString(), "$id should change between noon and night")
        }
        assertEquals(setOf("world.sky", "world.stars", "world.celestial", "world.clouds", "world.mountains", "world.lake", "world.forest"), ArtPainters.all.filterValues { it.followsTimeOfDay }.keys)
    }
}
