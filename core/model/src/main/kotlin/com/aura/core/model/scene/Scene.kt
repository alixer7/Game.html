package com.aura.core.model.scene

import com.aura.core.model.action.AuraAction
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.ShapeSpec
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

/**
 * Vertical anchor of a frame. Layouts are authored in page-width units; anchoring lets the same
 * composition adapt to screens with different aspect ratios.
 */
enum class Anchor { Top, Center, Bottom }

/**
 * Position and size in *page-width units* (1.0 = the full page width). `y` is measured from the
 * anchor line: down from the top edge, from the vertical centre, or up from the bottom edge (for
 * Bottom, `y` is the distance from the bottom edge to the frame's bottom).
 */
@Serializable
data class Frame(
    val x: Float,
    val y: Float,
    val width: Float,
    val height: Float,
    val anchor: Anchor = Anchor.Top,
) {
    /** Absolute top in page units for a page of [pageHeight] page-width units. */
    fun top(pageHeight: Float): Float = when (anchor) {
        Anchor.Top -> y
        Anchor.Center -> pageHeight / 2f + y - height / 2f
        Anchor.Bottom -> pageHeight - y - height
    }

    fun toRect(pageHeight: Float) = Rect(x, top(pageHeight), x + width, top(pageHeight) + height)

    companion object {
        /** Covers the whole page whatever its height. */
        val FullPage = Frame(0f, 0f, 1f, -1f)

        fun fromRect(r: Rect, anchor: Anchor, pageHeight: Float): Frame {
            val y = when (anchor) {
                Anchor.Top -> r.top
                Anchor.Center -> r.top + r.height / 2f - pageHeight / 2f
                Anchor.Bottom -> pageHeight - r.bottom
            }
            return Frame(r.left, y, r.width, r.height, anchor)
        }
    }

    val coversPage: Boolean get() = height < 0f
}

@Serializable
data class Rect(val left: Float, val top: Float, val right: Float, val bottom: Float) {
    val width get() = right - left
    val height get() = bottom - top
    val centerX get() = (left + right) / 2f
    val centerY get() = (top + bottom) / 2f
    fun union(o: Rect) = Rect(minOf(left, o.left), minOf(top, o.top), maxOf(right, o.right), maxOf(bottom, o.bottom))
    fun offset(dx: Float, dy: Float) = Rect(left + dx, top + dy, right + dx, bottom + dy)
    fun contains(x: Float, y: Float) = x in left..right && y in top..bottom
    fun intersects(o: Rect) = left < o.right && o.left < right && top < o.bottom && o.top < bottom
}

enum class LayerKind { Background, Artwork, Light, Widget, Interactive, Effect, Group }

enum class LayerBlend {
    Normal, Plus, Screen, Multiply, Overlay;

    /**
     * Additive light disappears on white, so on light palettes Plus and Screen layers are
     * composited as translucent tinted light instead (the layer's own colours stay the same).
     */
    fun adaptedTo(darkBackground: Boolean): LayerBlend =
        if (!darkBackground && (this == Plus || this == Screen)) Normal else this
}

enum class AnimationKind { None, Float, Pulse, Rotate, Drift, Shimmer, Breathe, Sway, Orbit }

@Serializable
data class LayerAnimation(
    val kind: AnimationKind = AnimationKind.None,
    val amplitude: Float = 1f,
    val periodSec: Float = 8f,
    val phase: Float = 0f,
)

@Serializable
data class LayerLighting(
    /** null = inherit from material/theme. */
    val glow: Boolean? = null,
    val glowColor: ColorRef? = null,
    val glowIntensity: Float = 1f,
    val edgeLight: Boolean? = null,
    val castShadow: Boolean = true,
)

enum class DragBehavior { None, Move, Elastic }

enum class PressFeedback { None, Scale, Glow, Ripple, Tilt }

@Serializable
data class InteractionSpec(
    val tap: AuraAction? = null,
    val longPress: AuraAction? = null,
    val drag: DragBehavior = DragBehavior.None,
    val feedback: PressFeedback = PressFeedback.Scale,
    val haptic: Boolean = true,
)

/** A tappable area inside an artwork layer (coordinates are fractions of the layer frame). */
@Serializable
data class InteractiveRegion(
    val id: String,
    val x: Float,
    val y: Float,
    val width: Float,
    val height: Float,
    val action: AuraAction,
    val label: String = "",
)

enum class ImageScale { Crop, Fit, Fill }

enum class TextRole { Display, Headline, Title, Body, Label }

enum class TextAlign { Start, Center, End }

enum class EffectKind { Particles, Fireflies, Rain, Snow, Sparkles, Bubbles, Stars, Dust }

enum class AppTileStyle { Orb, Card, Pill, Glyph }

@Serializable
sealed interface LayerContent {
    /** Procedural artwork drawn by a named painter in the design system (no bitmap assets). */
    @Serializable @SerialName("artwork")
    data class Artwork(
        val painter: String,
        val params: Map<String, Float> = emptyMap(),
        val colors: List<ColorRef> = emptyList(),
        val seed: Int = 0,
        val regions: List<InteractiveRegion> = emptyList(),
    ) : LayerContent

    @Serializable @SerialName("gradient")
    data class Gradient(val gradient: GradientSpec) : LayerContent

    @Serializable @SerialName("solid")
    data class Solid(val color: ColorRef) : LayerContent

    /** User image (content:// or file:// URI). */
    @Serializable @SerialName("image")
    data class Image(
        val uri: String,
        val scale: ImageScale = ImageScale.Crop,
        val blur: Float = 0f,
        val dim: Float = 0f,
        val tint: ColorRef? = null,
    ) : LayerContent

    @Serializable @SerialName("light")
    data class Light(val color: ColorRef, val intensity: Float = 1f, val falloff: Float = 1f) : LayerContent

    @Serializable @SerialName("widget")
    data class Widget(val widget: WidgetSpec) : LayerContent

    /** A hosted Android AppWidget. `provider` is a flattened ComponentName. */
    @Serializable @SerialName("app_widget")
    data class AppWidget(val appWidgetId: Int, val provider: String, val label: String = "") : LayerContent

    @Serializable @SerialName("app")
    data class App(val packageName: String, val activity: String? = null, val label: String? = null, val style: AppTileStyle = AppTileStyle.Orb) : LayerContent

    @Serializable @SerialName("text")
    data class Text(
        val text: String,
        val role: TextRole = TextRole.Title,
        val color: ColorRef = ColorRef.OnBackground,
        val align: TextAlign = TextAlign.Start,
    ) : LayerContent

    @Serializable @SerialName("effect")
    data class Effect(
        val effect: EffectKind,
        val density: Float = 1f,
        val color: ColorRef = ColorRef.Primary,
        val speed: Float = 1f,
    ) : LayerContent

    /** Container used for grouping; children reference it through [LayerSpec.groupId]. */
    @Serializable @SerialName("group")
    data object Group : LayerContent
}

@Serializable
data class LayerSpec(
    val id: String,
    val name: String = "",
    val kind: LayerKind,
    val frame: Frame = Frame.FullPage,
    val rotation: Float = 0f,
    /** Higher depth draws on top. Also scales parallax unless [parallax] is set explicitly. */
    val depth: Float = 0f,
    val opacity: Float = 1f,
    val visible: Boolean = true,
    val locked: Boolean = false,
    val clip: ShapeSpec? = null,
    /** Material role key from the theme's material library. */
    val material: String? = null,
    val materialOverride: MaterialSpec? = null,
    val lighting: LayerLighting = LayerLighting(),
    val animation: LayerAnimation = LayerAnimation(),
    /** Parallax factor; 0 = fixed, positive = moves with tilt (background layers use small values). */
    val parallax: Float = 0f,
    val blend: LayerBlend = LayerBlend.Normal,
    val content: LayerContent,
    val interaction: InteractionSpec = InteractionSpec(),
    val groupId: String? = null,
    /** Mirror horizontal position in right-to-left layouts. */
    val mirrorInRtl: Boolean = true,
)

@Serializable
data class PageSpec(
    val id: String,
    val name: String,
    val layers: List<LayerSpec>,
    val parallax: Boolean = true,
    /**
     * Height in page-width units the composition is authored for: the launcher's safe area on the
     * reference device (Galaxy S24 Ultra in the shell, below the search bar and above the navigation
     * bar). Taller screens spread out through frame anchors; shorter ones scale the page down.
     */
    val designHeight: Float = REFERENCE_HEIGHT,
) {
    /** Layers in draw order (by depth, stable for equal depths). */
    fun drawOrder(): List<LayerSpec> = layers.withIndex().sortedWith(compareBy({ it.value.depth }, { it.index })).map { it.value }

    fun layer(id: String): LayerSpec? = layers.firstOrNull { it.id == id }

    companion object {
        /** Safe-area height of the reference device in page-width units. */
        const val REFERENCE_HEIGHT = 1.56f
    }
}

@Serializable
data class SceneSpec(
    val pages: List<PageSpec>,
    val homePage: Int = 0,
) {
    init {
        require(pages.isNotEmpty()) { "A scene needs at least one page" }
    }
}
