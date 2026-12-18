package com.aura.core.model.theme

import com.aura.core.model.color.ArgbColor
import com.aura.core.model.color.ColorMath
import kotlinx.serialization.KSerializer
import kotlinx.serialization.Serializable
import kotlinx.serialization.descriptors.PrimitiveKind
import kotlinx.serialization.descriptors.PrimitiveSerialDescriptor
import kotlinx.serialization.descriptors.SerialDescriptor
import kotlinx.serialization.encoding.Decoder
import kotlinx.serialization.encoding.Encoder

enum class ThemeMode { Light, Dark }

enum class ModePreference { System, Light, Dark }

/** Named slots of a palette. Theme-relative colours keep working when light/dark mode changes. */
enum class ColorRole(val key: String) {
    Background("background"), BackgroundAlt("backgroundAlt"), Surface("surface"), SurfaceElevated("surfaceElevated"),
    OnBackground("onBackground"), OnSurface("onSurface"), OnSurfaceMuted("onSurfaceMuted"), Outline("outline"),
    Primary("primary"), Secondary("secondary"), Tertiary("tertiary"),
    Cyan("cyan"), Blue("blue"), Violet("violet"), Emerald("emerald"), Rose("rose"), Warm("warm"),
    Success("success"), Warning("warning"), Danger("danger");

    val isNeon: Boolean get() = this in NEON

    companion object {
        private val NEON = setOf(Primary, Secondary, Tertiary, Cyan, Blue, Violet, Emerald, Rose, Warm)
        fun fromKey(key: String): ColorRole? = entries.firstOrNull { it.key.equals(key, ignoreCase = true) }
    }
}

/**
 * Reference to a colour: either a palette role (optionally with an alpha multiplier) or a fixed colour.
 * Serialized compactly as `"cyan"`, `"cyan@0.4"` or `"#AARRGGBB"`.
 */
@Serializable(with = ColorRefSerializer::class)
data class ColorRef(val role: ColorRole? = null, val fixed: ArgbColor? = null, val alpha: Float = 1f) {
    init {
        require((role == null) != (fixed == null)) { "ColorRef needs exactly one of role or fixed" }
    }

    fun withAlpha(a: Float) = copy(alpha = a)

    fun encode(): String = when {
        fixed != null -> fixed.toHex()
        alpha >= 0.999f -> role!!.key
        else -> "${role!!.key}@${"%.3f".format(java.util.Locale.ROOT, alpha).trimEnd('0').trimEnd('.')}"
    }

    override fun toString(): String = encode()

    companion object {
        fun of(role: ColorRole, alpha: Float = 1f) = ColorRef(role = role, alpha = alpha)
        fun of(color: ArgbColor) = ColorRef(fixed = color)
        fun parse(text: String): ColorRef {
            val s = text.trim()
            if (s.startsWith("#")) return ColorRef(fixed = ArgbColor.parse(s))
            val parts = s.split('@')
            val role = ColorRole.fromKey(parts[0]) ?: throw IllegalArgumentException("Unknown colour role '${parts[0]}'")
            val alpha = parts.getOrNull(1)?.toFloatOrNull() ?: 1f
            return ColorRef(role = role, alpha = alpha.coerceIn(0f, 1f))
        }

        val Primary = of(ColorRole.Primary)
        val Secondary = of(ColorRole.Secondary)
        val Tertiary = of(ColorRole.Tertiary)
        val Surface = of(ColorRole.Surface)
        val OnSurface = of(ColorRole.OnSurface)
        val OnBackground = of(ColorRole.OnBackground)
        val Outline = of(ColorRole.Outline)
    }
}

object ColorRefSerializer : KSerializer<ColorRef> {
    override val descriptor: SerialDescriptor = PrimitiveSerialDescriptor("aura.ColorRef", PrimitiveKind.STRING)
    override fun serialize(encoder: Encoder, value: ColorRef) = encoder.encodeString(value.encode())
    override fun deserialize(decoder: Decoder): ColorRef = ColorRef.parse(decoder.decodeString())
}

/** Shorthand for building references in theme definitions: `"cyan".c`, `"#FF000000".c`. */
val String.c: ColorRef get() = ColorRef.parse(this)

enum class NeonRole { Cyan, Blue, Violet, Emerald, Rose, Warm }

@Serializable
data class NeonSet(
    val cyan: ArgbColor = ArgbColor.rgb(0x22E4F0),
    val blue: ArgbColor = ArgbColor.rgb(0x3D7BFF),
    val violet: ArgbColor = ArgbColor.rgb(0x9B5CFF),
    val emerald: ArgbColor = ArgbColor.rgb(0x2EE6A6),
    val rose: ArgbColor = ArgbColor.rgb(0xFF4FA3),
    val warm: ArgbColor = ArgbColor.rgb(0xFFB347),
) {
    operator fun get(role: NeonRole): ArgbColor = when (role) {
        NeonRole.Cyan -> cyan
        NeonRole.Blue -> blue
        NeonRole.Violet -> violet
        NeonRole.Emerald -> emerald
        NeonRole.Rose -> rose
        NeonRole.Warm -> warm
    }

    fun all(): List<ArgbColor> = listOf(cyan, blue, violet, emerald, rose, warm)
}

enum class GradientKind { Linear, Radial, Sweep }

@Serializable
data class GradientStop(val offset: Float, val color: ColorRef)

@Serializable
data class GradientSpec(
    val kind: GradientKind = GradientKind.Linear,
    val stops: List<GradientStop>,
    /** Degrees for linear gradients; 90 = top to bottom. */
    val angle: Float = 90f,
    val centerX: Float = 0.5f,
    val centerY: Float = 0.5f,
    /** Radius as a fraction of the larger dimension (radial gradients). */
    val radius: Float = 0.75f,
) {
    companion object {
        fun linear(angle: Float, vararg colors: ColorRef): GradientSpec = GradientSpec(
            kind = GradientKind.Linear, angle = angle,
            stops = colors.mapIndexed { i, c -> GradientStop(if (colors.size == 1) 0f else i / (colors.size - 1f), c) },
        )

        fun radial(cx: Float, cy: Float, radius: Float, vararg colors: ColorRef): GradientSpec = GradientSpec(
            kind = GradientKind.Radial, centerX = cx, centerY = cy, radius = radius,
            stops = colors.mapIndexed { i, c -> GradientStop(if (colors.size == 1) 0f else i / (colors.size - 1f), c) },
        )
    }
}

@Serializable
data class Palette(
    val background: ArgbColor,
    val backgroundAlt: ArgbColor,
    val surface: ArgbColor,
    val surfaceElevated: ArgbColor,
    val onBackground: ArgbColor,
    val onSurface: ArgbColor,
    val onSurfaceMuted: ArgbColor,
    val outline: ArgbColor,
    val neon: NeonSet = NeonSet(),
    val primary: NeonRole = NeonRole.Cyan,
    val secondary: NeonRole = NeonRole.Violet,
    val tertiary: NeonRole = NeonRole.Rose,
    val success: ArgbColor = ArgbColor.rgb(0x2EE6A6),
    val warning: ArgbColor = ArgbColor.rgb(0xFFB347),
    val danger: ArgbColor = ArgbColor.rgb(0xFF5470),
) {
    val isDark: Boolean get() = background.isDark()

    fun raw(role: ColorRole): ArgbColor = when (role) {
        ColorRole.Background -> background
        ColorRole.BackgroundAlt -> backgroundAlt
        ColorRole.Surface -> surface
        ColorRole.SurfaceElevated -> surfaceElevated
        ColorRole.OnBackground -> onBackground
        ColorRole.OnSurface -> onSurface
        ColorRole.OnSurfaceMuted -> onSurfaceMuted
        ColorRole.Outline -> outline
        ColorRole.Primary -> neon[primary]
        ColorRole.Secondary -> neon[secondary]
        ColorRole.Tertiary -> neon[tertiary]
        ColorRole.Cyan -> neon.cyan
        ColorRole.Blue -> neon.blue
        ColorRole.Violet -> neon.violet
        ColorRole.Emerald -> neon.emerald
        ColorRole.Rose -> neon.rose
        ColorRole.Warm -> neon.warm
        ColorRole.Success -> success
        ColorRole.Warning -> warning
        ColorRole.Danger -> danger
    }

    /**
     * Resolves a reference. Neon roles receive the global saturation/brightness controls of the
     * Lighting Studio; structural colours never do, so readability is preserved.
     */
    fun resolve(ref: ColorRef, saturation: Float = 1f, brightness: Float = 1f): ArgbColor {
        val base = ref.fixed ?: raw(ref.role!!).let { c ->
            if (ref.role.isNeon) ColorMath.adjust(c, saturation, brightness) else c
        }
        return if (ref.alpha >= 0.999f) base else base.fade(ref.alpha)
    }

    fun resolve(ref: ColorRef, lighting: LightingSpec): ArgbColor = resolve(ref, lighting.saturation, lighting.brightness)
}
