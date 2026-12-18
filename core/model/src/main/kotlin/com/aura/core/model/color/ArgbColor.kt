package com.aura.core.model.color

import kotlinx.serialization.KSerializer
import kotlinx.serialization.Serializable
import kotlinx.serialization.descriptors.PrimitiveKind
import kotlinx.serialization.descriptors.PrimitiveSerialDescriptor
import kotlinx.serialization.descriptors.SerialDescriptor
import kotlinx.serialization.encoding.Decoder
import kotlinx.serialization.encoding.Encoder
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.cbrt
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.math.sqrt

/**
 * A packed 32-bit ARGB colour. Platform independent; converted to Compose/Android colours at the
 * edges. Serialized as `#AARRGGBB` so configuration files stay human readable.
 */
@Serializable(with = ArgbColorSerializer::class)
@JvmInline
value class ArgbColor(val argb: Int) {
    val alpha: Int get() = (argb ushr 24) and 0xFF
    val red: Int get() = (argb ushr 16) and 0xFF
    val green: Int get() = (argb ushr 8) and 0xFF
    val blue: Int get() = argb and 0xFF

    val alphaF: Float get() = alpha / 255f

    fun withAlpha(a: Float): ArgbColor = ArgbColor(((a.coerceIn(0f, 1f) * 255f).roundToInt() shl 24) or (argb and 0x00FFFFFF))

    /** Multiplies the existing alpha by [factor]. */
    fun fade(factor: Float): ArgbColor = withAlpha(alphaF * factor)

    fun toHex(): String = "#%08X".format(argb)

    /** WCAG relative luminance in 0..1. */
    fun luminance(): Float {
        fun ch(c: Int): Double {
            val s = c / 255.0
            return if (s <= 0.03928) s / 12.92 else ((s + 0.055) / 1.055).pow(2.4)
        }
        return (0.2126 * ch(red) + 0.7152 * ch(green) + 0.0722 * ch(blue)).toFloat()
    }

    fun isDark(): Boolean = luminance() < 0.25f

    fun toOklch(): Oklch = ColorMath.srgbToOklch(this)

    fun toHsl(): Hsl = ColorMath.rgbToHsl(this)

    override fun toString(): String = toHex()

    companion object {
        val Transparent = ArgbColor(0x00000000)
        val Black = ArgbColor(0xFF000000.toInt())
        val White = ArgbColor(0xFFFFFFFF.toInt())

        fun of(a: Int, r: Int, g: Int, b: Int) = ArgbColor(
            (a.coerceIn(0, 255) shl 24) or (r.coerceIn(0, 255) shl 16) or (g.coerceIn(0, 255) shl 8) or b.coerceIn(0, 255),
        )

        fun rgb(hex: Long): ArgbColor = ArgbColor((0xFF000000 or (hex and 0xFFFFFF)).toInt())

        fun argb(hex: Long): ArgbColor = ArgbColor(hex.toInt())

        /** Parses `#RGB`, `#RRGGBB` or `#AARRGGBB` (leading `#` optional). */
        fun parse(text: String): ArgbColor {
            val s = text.trim().removePrefix("#")
            val v = when (s.length) {
                3 -> {
                    val r = s[0].digitToInt(16); val g = s[1].digitToInt(16); val b = s[2].digitToInt(16)
                    (0xFF shl 24) or ((r * 17) shl 16) or ((g * 17) shl 8) or (b * 17)
                }
                6 -> (0xFF000000 or s.toLong(16)).toInt()
                8 -> s.toLong(16).toInt()
                else -> throw IllegalArgumentException("Invalid colour: $text")
            }
            return ArgbColor(v)
        }

        fun parseOrNull(text: String): ArgbColor? = runCatching { parse(text) }.getOrNull()
    }
}

object ArgbColorSerializer : KSerializer<ArgbColor> {
    override val descriptor: SerialDescriptor = PrimitiveSerialDescriptor("aura.ArgbColor", PrimitiveKind.STRING)
    override fun serialize(encoder: Encoder, value: ArgbColor) = encoder.encodeString(value.toHex())
    override fun deserialize(decoder: Decoder): ArgbColor = ArgbColor.parse(decoder.decodeString())
}

/** Perceptual colour in OKLCH: lightness 0..1, chroma ~0..0.4, hue in degrees. */
data class Oklch(val l: Float, val c: Float, val h: Float, val alpha: Float = 1f) {
    fun toArgb(): ArgbColor = ColorMath.oklchToSrgb(this)
}

data class Hsl(val h: Float, val s: Float, val l: Float, val alpha: Float = 1f) {
    fun toArgb(): ArgbColor = ColorMath.hslToRgb(this)
}

object ColorMath {
    private fun srgbToLinear(c: Double): Double = if (c <= 0.04045) c / 12.92 else ((c + 0.055) / 1.055).pow(2.4)
    private fun linearToSrgb(c: Double): Double = if (c <= 0.0031308) 12.92 * c else 1.055 * c.pow(1 / 2.4) - 0.055

    fun srgbToOklab(c: ArgbColor): DoubleArray {
        val r = srgbToLinear(c.red / 255.0)
        val g = srgbToLinear(c.green / 255.0)
        val b = srgbToLinear(c.blue / 255.0)
        val l = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
        val m = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
        val s = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        return doubleArrayOf(
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
        )
    }

    fun oklabToSrgb(lab: DoubleArray, alpha: Float = 1f): ArgbColor {
        val l = (lab[0] + 0.3963377774 * lab[1] + 0.2158037573 * lab[2]).let { it * it * it }
        val m = (lab[0] - 0.1055613458 * lab[1] - 0.0638541728 * lab[2]).let { it * it * it }
        val s = (lab[0] - 0.0894841775 * lab[1] - 1.2914855480 * lab[2]).let { it * it * it }
        val r = linearToSrgb(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s)
        val g = linearToSrgb(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s)
        val b = linearToSrgb(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s)
        return ArgbColor.of(
            (alpha * 255).roundToInt(),
            (r.coerceIn(0.0, 1.0) * 255).roundToInt(),
            (g.coerceIn(0.0, 1.0) * 255).roundToInt(),
            (b.coerceIn(0.0, 1.0) * 255).roundToInt(),
        )
    }

    fun srgbToOklch(c: ArgbColor): Oklch {
        val lab = srgbToOklab(c)
        val chroma = sqrt(lab[1] * lab[1] + lab[2] * lab[2])
        var hue = Math.toDegrees(atan2(lab[2], lab[1]))
        if (hue < 0) hue += 360.0
        return Oklch(lab[0].toFloat(), chroma.toFloat(), hue.toFloat(), c.alphaF)
    }

    /** Converts OKLCH to sRGB, reducing chroma until the colour fits the sRGB gamut. */
    fun oklchToSrgb(c: Oklch): ArgbColor {
        var chroma = c.c.toDouble()
        val hr = Math.toRadians(c.h.toDouble())
        repeat(24) {
            val lab = doubleArrayOf(c.l.toDouble(), chroma * cos(hr), chroma * sin(hr))
            if (inGamut(lab)) return oklabToSrgb(lab, c.alpha)
            chroma *= 0.92
        }
        return oklabToSrgb(doubleArrayOf(c.l.toDouble(), 0.0, 0.0), c.alpha)
    }

    private fun inGamut(lab: DoubleArray): Boolean {
        val l = (lab[0] + 0.3963377774 * lab[1] + 0.2158037573 * lab[2]).let { it * it * it }
        val m = (lab[0] - 0.1055613458 * lab[1] - 0.0638541728 * lab[2]).let { it * it * it }
        val s = (lab[0] - 0.0894841775 * lab[1] - 1.2914855480 * lab[2]).let { it * it * it }
        val r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s
        val g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s
        val b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s
        val e = 1e-4
        return r in -e..1 + e && g in -e..1 + e && b in -e..1 + e
    }

    fun rgbToHsl(c: ArgbColor): Hsl {
        val r = c.red / 255f; val g = c.green / 255f; val b = c.blue / 255f
        val mx = max(r, max(g, b)); val mn = min(r, min(g, b))
        val l = (mx + mn) / 2f
        if (mx == mn) return Hsl(0f, 0f, l, c.alphaF)
        val d = mx - mn
        val s = if (l > 0.5f) d / (2f - mx - mn) else d / (mx + mn)
        val h = when (mx) {
            r -> ((g - b) / d + (if (g < b) 6f else 0f))
            g -> ((b - r) / d + 2f)
            else -> ((r - g) / d + 4f)
        } * 60f
        return Hsl(h, s, l, c.alphaF)
    }

    fun hslToRgb(hsl: Hsl): ArgbColor {
        val c = (1f - abs(2f * hsl.l - 1f)) * hsl.s
        val hp = ((hsl.h % 360f) + 360f) % 360f / 60f
        val x = c * (1f - abs(hp % 2f - 1f))
        val (r1, g1, b1) = when {
            hp < 1 -> Triple(c, x, 0f)
            hp < 2 -> Triple(x, c, 0f)
            hp < 3 -> Triple(0f, c, x)
            hp < 4 -> Triple(0f, x, c)
            hp < 5 -> Triple(x, 0f, c)
            else -> Triple(c, 0f, x)
        }
        val m = hsl.l - c / 2f
        return ArgbColor.of(
            (hsl.alpha * 255).roundToInt(),
            ((r1 + m) * 255).roundToInt(), ((g1 + m) * 255).roundToInt(), ((b1 + m) * 255).roundToInt(),
        )
    }

    /** Perceptual mix in OKLab. */
    fun mix(a: ArgbColor, b: ArgbColor, t: Float): ArgbColor {
        val la = srgbToOklab(a); val lb = srgbToOklab(b)
        val tt = t.coerceIn(0f, 1f).toDouble()
        val out = DoubleArray(3) { la[it] + (lb[it] - la[it]) * tt }
        return oklabToSrgb(out, a.alphaF + (b.alphaF - a.alphaF) * t.coerceIn(0f, 1f))
    }

    fun contrastRatio(a: ArgbColor, b: ArgbColor): Float {
        val la = a.luminance() + 0.05f; val lb = b.luminance() + 0.05f
        return max(la, lb) / min(la, lb)
    }

    /**
     * Applies global saturation and brightness multipliers (the Lighting Studio controls) in OKLCH so
     * hue is preserved.
     */
    fun adjust(c: ArgbColor, saturation: Float, brightness: Float): ArgbColor {
        if (saturation == 1f && brightness == 1f) return c
        val o = c.toOklch()
        return Oklch((o.l * brightness).coerceIn(0f, 1f), (o.c * saturation).coerceIn(0f, 0.37f), o.h, o.alpha).toArgb()
    }

    /** Returns black or white text colour with the best contrast on [background]. */
    fun onColor(background: ArgbColor): ArgbColor =
        if (contrastRatio(background, ArgbColor.White) >= contrastRatio(background, ArgbColor.Black)) ArgbColor.White else ArgbColor.Black
}
