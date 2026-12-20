package com.aura.core.artwork

import com.aura.core.graphics.VColor
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VectorCanvas
import kotlin.math.floor

/**
 * Procedural artwork for Aura's themes. Painters draw resolution-independent vector art through
 * [VectorCanvas], so the same code renders on the device (cached into layer bitmaps), in theme
 * thumbnails and in exported previews. No bitmap assets are needed.
 *
 * Painter space: the layer frame is 1 unit wide and [ArtContext.height] units tall.
 */
enum class ArtQuality { Low, Medium, High }

/** Palette colours a painter may fall back to when the layer specifies none (ARGB). */
data class ArtPalette(
    val background: Int,
    val surface: Int,
    val onBackground: Int,
    /** Neon set in the order cyan, blue, violet, emerald, rose, warm. */
    val neon: List<Int>,
    val dark: Boolean,
) {
    init { require(neon.size == 6) { "neon set needs 6 colours" } }

    val cyan get() = neon[0]
    val blue get() = neon[1]
    val violet get() = neon[2]
    val emerald get() = neon[3]
    val rose get() = neon[4]
    val warm get() = neon[5]

    companion object {
        val DefaultDark = ArtPalette(0xFF05060A.toInt(), 0xFF101118.toInt(), 0xFFF5F5FA.toInt(),
            listOf(0xFF22E4F0, 0xFF4D7CFF, 0xFFA26BFF, 0xFF2EE6A6, 0xFFFF4FA3, 0xFFFFB347).map { it.toInt() }, dark = true)
    }
}

class ArtContext(
    /** Frame height divided by frame width. */
    val height: Float,
    /** Resolved layer colours (ARGB with the layer's alpha applied). */
    val colors: List<Int> = emptyList(),
    val params: Map<String, Float> = emptyMap(),
    val seed: Int = 0,
    val palette: ArtPalette = ArtPalette.DefaultDark,
    /** Local time of day as a fraction: 0 = midnight, 0.25 = 06:00, 0.5 = noon. */
    val dayPhase: Float = 0.5f,
    val quality: ArtQuality = ArtQuality.High,
) {
    init { require(height > 0f && height.isFinite()) { "invalid frame height" } }

    fun param(name: String, default: Float): Float = params[name]?.takeIf { it.isFinite() } ?: default
    fun color(i: Int, fallback: Int): Int = if (colors.isEmpty()) fallback else colors[Math.floorMod(i, colors.size)]
    fun rng(salt: Int = 0) = Rng(seed * 1_000_003L + salt * 7919L)

    /** Scales counts of small details (stars, grain) with the quality level. */
    val detail: Float get() = when (quality) {
        ArtQuality.Low -> 0.45f
        ArtQuality.Medium -> 0.75f
        ArtQuality.High -> 1f
    }

    /** Blur is the most expensive primitive; low quality draws softer art with less of it. */
    fun blur(r: Float): Float = if (quality == ArtQuality.Low) r * 0.6f else r
}

/** A number a painter reads from its layer's parameters, with the range that makes sense for it. */
data class ArtParam(val name: String, val default: Float, val min: Float, val max: Float, val whole: Boolean = false)

interface ArtPainter {
    val id: String
    /** The parameters this painter reads (editable in the Design Studio). */
    val params: List<ArtParam> get() = emptyList()
    /** Output depends on [ArtContext.dayPhase]; the renderer re-renders it as the time of day changes. */
    val followsTimeOfDay: Boolean get() = false
    fun paint(canvas: VectorCanvas, ctx: ArtContext)
}

object ArtPainters {
    val all: Map<String, ArtPainter> = listOf(
        PearlSilk, PearlOrbs, ObsidianLightLines, ObsidianHorizon, SkyStars, AuroraRibbons,
        OrganicBlobs, NoiseGrain, CrystalRays, CrystalPrisms, CrystalSlab,
        WorldSky, WorldStars, WorldCelestial, WorldClouds, WorldMountains, WorldLake, WorldForest,
    ).associateBy { it.id }

    operator fun get(id: String): ArtPainter? = all[id]
}

/** SplitMix64: small, fast and identical on every platform, so artwork is reproducible from its seed. */
class Rng(seed: Long) {
    private var state = seed xor 0x5DEECE66DL

    fun nextLong(): Long {
        state += -0x61c8864680b583ebL
        var z = state
        z = (z xor (z ushr 30)) * -0x40a7b892e31b1a47L
        z = (z xor (z ushr 27)) * -0x6b2fb644ecceee15L
        return z xor (z ushr 31)
    }

    /** Uniform in [0, 1). */
    fun next(): Float = (nextLong() ushr 40).toFloat() / 16_777_216f
    fun range(a: Float, b: Float): Float = a + (b - a) * next()
    fun int(bound: Int): Int = ((nextLong() ushr 1) % bound).toInt()
    fun chance(p: Float): Boolean = next() < p
}

object Noise {
    private fun hash(i: Int, seed: Int): Float {
        var h = i * 374_761_393 + seed * 668_265_263
        h = (h xor (h ushr 13)) * 1_274_126_177
        h = h xor (h ushr 16)
        return (h and 0xFFFFFF) / 16_777_215f
    }

    /** Smooth 1-D value noise in [0, 1]. */
    fun value(x: Float, seed: Int): Float {
        val i = floor(x).toInt()
        val f = x - i
        val u = f * f * (3f - 2f * f)
        return lerp(hash(i, seed), hash(i + 1, seed), u)
    }

    fun fbm(x: Float, seed: Int, octaves: Int = 4): Float {
        var amp = 0.5f
        var freq = 1f
        var sum = 0f
        var norm = 0f
        for (o in 0 until octaves) {
            sum += amp * value(x * freq, seed + o * 101)
            norm += amp
            amp *= 0.5f
            freq *= 2.03f
        }
        return sum / norm
    }

    /** Ridged noise (sharp peaks) in [0, 1]. */
    fun ridged(x: Float, seed: Int, octaves: Int = 4): Float {
        var amp = 0.5f
        var freq = 1f
        var sum = 0f
        var norm = 0f
        for (o in 0 until octaves) {
            val n = 1f - kotlin.math.abs(2f * value(x * freq, seed + o * 131) - 1f)
            sum += amp * n * n
            norm += amp
            amp *= 0.5f
            freq *= 2.1f
        }
        return sum / norm
    }
}

internal fun lerp(a: Float, b: Float, t: Float) = a + (b - a) * t

internal fun smoothstep(e0: Float, e1: Float, x: Float): Float {
    val t = ((x - e0) / (e1 - e0)).coerceIn(0f, 1f)
    return t * t * (3f - 2f * t)
}

internal const val WHITE = 0xFFFFFFFF.toInt()
internal const val BLACK = 0xFF000000.toInt()
internal const val TWO_PI = (2.0 * Math.PI).toFloat()
internal const val PI_F = Math.PI.toFloat()

/** Colour with its alpha multiplied by [a]. */
internal fun Int.a(a: Float): Int = VColor.withAlpha(this, a)

/** Same colour fully transparent (keeps RGB so gradients fade without darkening). */
internal val Int.clear: Int get() = this and 0x00FFFFFF

internal fun Int.mix(other: Int, t: Float): Int = VColor.lerp(this, other, t)

/** Lighter version of an opaque colour, keeping its alpha. */
internal fun Int.lighten(t: Float): Int = (this ushr 24 shl 24) or (VColor.lerp(this or (0xFF shl 24), WHITE, t) and 0xFFFFFF)

/** Adds a smooth open curve through the points (quadratic segments through midpoints). */
internal fun VPath.curveThrough(xs: FloatArray, ys: FloatArray, move: Boolean = true): VPath {
    val n = xs.size
    require(n >= 2 && ys.size == n)
    if (move) moveTo(xs[0], ys[0]) else lineTo(xs[0], ys[0])
    for (i in 1 until n - 1) quadTo(xs[i], ys[i], (xs[i] + xs[i + 1]) / 2f, (ys[i] + ys[i + 1]) / 2f)
    lineTo(xs[n - 1], ys[n - 1])
    return this
}

/** Closed band between two curves sampled at the same x positions. */
internal fun band(xs: FloatArray, top: FloatArray, bottom: FloatArray): VPath {
    val p = VPath().curveThrough(xs, top)
    p.curveThrough(xs.reversedArray(), bottom.reversedArray(), move = false)
    return p.close()
}

internal fun VPath.addRect(l: Float, t: Float, r: Float, b: Float): VPath = moveTo(l, t).lineTo(r, t).lineTo(r, b).lineTo(l, b).close()

internal fun VPath.addPolygon(xs: FloatArray, ys: FloatArray): VPath {
    moveTo(xs[0], ys[0])
    for (i in 1 until xs.size) lineTo(xs[i], ys[i])
    return close()
}
