package com.aura.core.model.theme

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

// ---------------------------------------------------------------------------------------------
// Lighting
// ---------------------------------------------------------------------------------------------

/** A soft coloured light placed on a page (coordinates in page-width units, y from top). */
@Serializable
data class AmbientLight(
    val color: ColorRef,
    val x: Float,
    val y: Float,
    val radius: Float = 0.6f,
    val intensity: Float = 0.5f,
    /** Drift amplitude (page units) for the ambient animation; 0 = static. */
    val drift: Float = 0.03f,
    val periodSec: Float = 14f,
)

@Serializable
data class LightingSpec(
    /** Global neon glow multiplier, 0..2. */
    val glow: Float = 1f,
    /** Ambient light layer intensity, 0..2. */
    val ambient: Float = 1f,
    /** Luminous edges on surfaces, 0..2. */
    val edgeLight: Float = 1f,
    /** Simulated specular reflections, 0..1. */
    val reflection: Float = 0.5f,
    /** Shadow strength, 0..1. */
    val shadow: Float = 0.5f,
    /** How much light bleeds onto surroundings, 0..1. */
    val bleed: Float = 0.5f,
    /** Key-light direction in degrees (0 = from the right, -90 = from the top). */
    val lightAngle: Float = -60f,
    /** Saturation multiplier applied to neon colours. */
    val saturation: Float = 1f,
    /** Brightness multiplier applied to neon colours. */
    val brightness: Float = 1f,
    /** Shift ambient colours and intensities with the local time of day. */
    val timeOfDay: Boolean = false,
    val ambientLights: List<AmbientLight> = emptyList(),
)

// ---------------------------------------------------------------------------------------------
// Materials
// ---------------------------------------------------------------------------------------------

enum class MaterialKind {
    FrostedGlass, LiquidGlass, Pearl, Ceramic, Matte, Metallic, Titanium,
    Holographic, Iridescent, Transparent, Illuminated,
}

@Serializable
data class BorderSpec(
    val width: Float = 1f,
    val color: ColorRef = ColorRef.Outline,
    /** Gradient that follows the key light instead of a flat stroke. */
    val lit: Boolean = true,
    val opacity: Float = 0.6f,
)

@Serializable
data class ShadowSpec(
    val elevation: Float = 10f,
    val color: ColorRef = ColorRef.parse("#59000000"),
    val offsetY: Float = 4f,
    val softness: Float = 1f,
)

@Serializable
data class GlowSpec(
    val enabled: Boolean = false,
    val color: ColorRef = ColorRef.Primary,
    val radius: Float = 18f,
    val intensity: Float = 0.5f,
    val spread: Float = 0f,
)

/**
 * Appearance of a surface. Every value is a cheap-to-render approximation: blur uses RenderEffect,
 * refraction uses an AGSL displacement on API 33+, the rest are gradients and strokes.
 */
@Serializable
data class MaterialSpec(
    val kind: MaterialKind = MaterialKind.FrostedGlass,
    val opacity: Float = 0.7f,
    /** Backdrop blur radius in dp (glass kinds only). */
    val blur: Float = 24f,
    val tint: ColorRef = ColorRef.Surface,
    val tintStrength: Float = 0.6f,
    val reflection: Float = 0.3f,
    val roughness: Float = 0.15f,
    val refraction: Float = 0f,
    val highlight: Float = 0.4f,
    val border: BorderSpec = BorderSpec(),
    val shadow: ShadowSpec = ShadowSpec(),
    val glow: GlowSpec = GlowSpec(),
)

/** Well-known material roles referenced by components; themes may add their own keys. */
object MaterialRoles {
    const val CARD = "card"
    const val WIDGET = "widget"
    const val PANEL = "panel"
    const val NAV = "nav"
    const val CHIP = "chip"
    const val SHEET = "sheet"
    const val DIALOG = "dialog"
    const val MENU = "menu"
    const val EDGE = "edge"
    const val INPUT = "input"
    const val BUBBLE = "bubble"
    const val ACCENT = "accent"

    val ALL = listOf(CARD, WIDGET, PANEL, NAV, CHIP, SHEET, DIALOG, MENU, EDGE, INPUT, BUBBLE, ACCENT)
}

// ---------------------------------------------------------------------------------------------
// Motion
// ---------------------------------------------------------------------------------------------

enum class TransitionStyle { Fade, Slide, Zoom, Depth, Morph, Liquid }

enum class AppLaunchStyle { System, Fade, SlideUp, Zoom, ScaleFromCard, ClipReveal, Depth }

enum class EasingKind { Standard, Emphasized, Decelerate, Accelerate, Linear, Custom }

enum class MotionCategory { Navigation, Cards, Ambient, Widgets, Menus, Assistant, Feedback, AppLaunch }

enum class ReduceMotionMode { FollowSystem, On, Off }

@Serializable
data class MotionSpec(
    /** Global speed multiplier (2 = twice as fast). */
    val speed: Float = 1f,
    /** Amplitude multiplier for overshoot, parallax, magnetic pull, ripples. */
    val intensity: Float = 1f,
    val stiffness: Float = 420f,
    /** Damping ratio; 1 = critically damped, lower = bouncier. */
    val damping: Float = 0.82f,
    val transition: TransitionStyle = TransitionStyle.Depth,
    val appLaunch: AppLaunchStyle = AppLaunchStyle.ScaleFromCard,
    val appLaunchSpeed: Float = 1f,
    val easing: EasingKind = EasingKind.Emphasized,
    /** Cubic bezier control points used when [easing] is Custom. */
    val customEasing: List<Float> = listOf(0.2f, 0f, 0f, 1f),
    val parallax: Boolean = true,
    val parallaxStrength: Float = 1f,
    val magnetic: Boolean = true,
    val ripples: Boolean = true,
    val stagger: Boolean = true,
    val staggerMs: Int = 28,
    val disabledCategories: Set<MotionCategory> = emptySet(),
    val categoryScale: Map<MotionCategory, Float> = emptyMap(),
    val reduceMotion: ReduceMotionMode = ReduceMotionMode.FollowSystem,
) {
    fun enabled(category: MotionCategory) = category !in disabledCategories
    fun scale(category: MotionCategory) = categoryScale[category] ?: 1f
}

// ---------------------------------------------------------------------------------------------
// Typography
// ---------------------------------------------------------------------------------------------

enum class FontChoice { System, Rounded, Serif, Mono, Condensed, Display }

@Serializable
data class TypographySpec(
    val family: FontChoice = FontChoice.System,
    val clockFamily: FontChoice = FontChoice.Display,
    val scale: Float = 1f,
    val headingWeight: Int = 600,
    val bodyWeight: Int = 400,
    val clockWeight: Int = 200,
    val letterSpacing: Float = 0f,
)

// ---------------------------------------------------------------------------------------------
// Shapes
// ---------------------------------------------------------------------------------------------

/** Element outline definitions. Sizes are in dp unless stated otherwise. */
@Serializable
sealed interface ShapeSpec {
    @Serializable @SerialName("rounded")
    data class Rounded(
        val radius: Float = 28f,
        val topStart: Float? = null,
        val topEnd: Float? = null,
        val bottomEnd: Float? = null,
        val bottomStart: Float? = null,
        /** 0 = circular corners, 1 = fully smoothed (squircle-like) corners. */
        val smoothing: Float = 0.6f,
    ) : ShapeSpec

    @Serializable @SerialName("circle")
    data object Circle : ShapeSpec

    @Serializable @SerialName("ellipse")
    data object Ellipse : ShapeSpec

    @Serializable @SerialName("capsule")
    data object Capsule : ShapeSpec

    @Serializable @SerialName("polygon")
    data class Polygon(val sides: Int = 6, val rounding: Float = 0.2f, val rotation: Float = 0f) : ShapeSpec

    @Serializable @SerialName("star")
    data class Star(val points: Int = 8, val innerRatio: Float = 0.7f, val rounding: Float = 0.3f, val rotation: Float = 0f) : ShapeSpec

    @Serializable @SerialName("blob")
    data class Blob(val seed: Int = 7, val lobes: Int = 6, val wobble: Float = 0.16f, val animate: Boolean = true) : ShapeSpec

    @Serializable @SerialName("cut")
    data class Cut(val cut: Float = 18f) : ShapeSpec

    @Serializable @SerialName("squircle")
    data class Squircle(val exponent: Float = 4f) : ShapeSpec

    /** SVG path data in a 0..1 unit square. */
    @Serializable @SerialName("path")
    data class Path(val svg: String) : ShapeSpec
}

@Serializable
data class ShapeDefaults(
    val card: ShapeSpec = ShapeSpec.Rounded(28f),
    val widget: ShapeSpec = ShapeSpec.Rounded(32f),
    val button: ShapeSpec = ShapeSpec.Capsule,
    val chip: ShapeSpec = ShapeSpec.Capsule,
    val sheet: ShapeSpec = ShapeSpec.Rounded(32f, bottomEnd = 0f, bottomStart = 0f),
    val dialog: ShapeSpec = ShapeSpec.Rounded(30f),
    val icon: ShapeSpec = ShapeSpec.Squircle(4.2f),
)
