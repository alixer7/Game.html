package com.aura.feature.studio

import com.aura.core.model.action.AuraAction
import com.aura.core.model.scene.AnimationKind
import com.aura.core.model.scene.AppTileStyle
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.ImageScale
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.LayerAnimation
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.TextAlign
import com.aura.core.model.scene.TextRole
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.ShapeSpec

/** The kinds of element the Studio can add, with their starting size in page units. */
enum class NewElement(val width: Float, val height: Float) {
    Text(0.88f, 0.12f),
    Shape(0.42f, 0.42f),
    Light(0.7f, 0.5f),
    Gradient(1f, -1f),
    Effect(1f, -1f),
    Artwork(1f, -1f),
    Image(0.88f, 0.6f),
}

/** New layers with sensible defaults; placement is decided by the caller. */
object LayerFactory {
    private val quiet = InteractionSpec(feedback = PressFeedback.None, haptic = false)

    fun widget(id: String, type: WidgetType, frame: Frame, depth: Float, variant: String = "default", options: Map<String, String> = emptyMap()) = LayerSpec(
        id = id, kind = LayerKind.Widget, frame = frame, depth = depth,
        material = MaterialRoles.WIDGET, content = LayerContent.Widget(WidgetSpec(type, variant, options)),
        interaction = InteractionSpec(tap = AuraAction.Expand, longPress = AuraAction.ContextMenu, feedback = PressFeedback.Scale),
    )

    fun text(id: String, frame: Frame, depth: Float, text: String) = LayerSpec(
        id = id, kind = LayerKind.Interactive, frame = frame, depth = depth,
        content = LayerContent.Text(text, TextRole.Headline, ColorRef.OnBackground, TextAlign.Start),
        interaction = quiet,
    )

    /** A filled shape that takes the card material, for framing and decoration among widgets. */
    fun shape(id: String, frame: Frame, depth: Float, shape: ShapeSpec = ShapeSpec.Blob(seed = (id.hashCode() and 0xFFFF))) = LayerSpec(
        id = id, kind = LayerKind.Interactive, frame = frame, depth = depth, clip = shape,
        material = MaterialRoles.CARD, content = LayerContent.Solid(ColorRef.of(ColorRole.Primary, 0.18f)),
        animation = LayerAnimation(AnimationKind.Float, 0.5f, 12f),
        interaction = quiet,
    )

    fun light(id: String, frame: Frame, depth: Float, color: ColorRef = ColorRef.of(ColorRole.Primary, 0.6f)) = LayerSpec(
        id = id, kind = LayerKind.Light, frame = frame, depth = depth, blend = LayerBlend.Screen,
        content = LayerContent.Light(color, 0.9f, 1f), animation = LayerAnimation(AnimationKind.Breathe, 0.6f, 9f),
        interaction = quiet,
    )

    fun gradient(id: String, depth: Float) = LayerSpec(
        id = id, kind = LayerKind.Background, frame = Frame.FullPage, depth = depth,
        content = LayerContent.Gradient(GradientSpec.linear(160f, ColorRef.of(ColorRole.Background), ColorRef.of(ColorRole.BackgroundAlt))),
        interaction = quiet,
    )

    fun effect(id: String, effect: EffectKind, depth: Float) = LayerSpec(
        id = id, kind = LayerKind.Effect, frame = Frame.FullPage, depth = depth, parallax = 0.12f,
        content = LayerContent.Effect(effect, 1f, ColorRef.Primary, 1f), interaction = quiet,
    )

    fun artwork(id: String, painter: String, depth: Float, seed: Int = 0) = LayerSpec(
        id = id, kind = if (depth <= -95f) LayerKind.Background else LayerKind.Artwork,
        frame = Frame.FullPage, depth = depth, parallax = 0.06f,
        content = LayerContent.Artwork(painter, seed = seed), interaction = quiet,
    )

    fun image(id: String, uri: String, frame: Frame, depth: Float) = LayerSpec(
        id = id, kind = if (frame.coversPage) LayerKind.Background else LayerKind.Artwork,
        frame = frame, depth = depth, parallax = if (frame.coversPage) 0.05f else 0f,
        clip = if (frame.coversPage) null else ShapeSpec.Rounded(32f),
        content = LayerContent.Image(uri, ImageScale.Crop), interaction = quiet,
    )

    fun app(id: String, packageName: String, activity: String?, label: String, frame: Frame, depth: Float, style: AppTileStyle = AppTileStyle.Orb) = LayerSpec(
        id = id, name = label, kind = LayerKind.Interactive, frame = frame, depth = depth,
        content = LayerContent.App(packageName, activity, label, style),
        interaction = InteractionSpec(tap = AuraAction.OpenApp(packageName, activity), longPress = AuraAction.ContextMenu, feedback = PressFeedback.Scale),
    )
}
