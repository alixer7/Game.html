package com.aura.feature.studio

import com.aura.core.model.action.AuraAction
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.scene.AnimationKind
import com.aura.core.model.scene.Anchor
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.LayerAnimation
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerLighting
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.Rect
import com.aura.core.model.scene.TextAlign
import com.aura.core.model.scene.TextRole
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.ShapeSpec
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.decodeFromJsonElement
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive

enum class TemplateKind {
    /** A group of layers inserted into the current page. */
    Element,
    /** A whole page composition: added as a new page or used to replace a page's layout. */
    Page,
}

/**
 * A reusable piece of design. Element templates keep their layers' frames relative to the
 * template's top-left corner (anchored to the top); page templates keep the page as it was.
 */
@Serializable
data class StudioTemplate(
    val id: String,
    val name: String,
    val kind: TemplateKind,
    val layers: List<LayerSpec>,
    val designHeight: Float = PageSpec.REFERENCE_HEIGHT,
    val parallax: Boolean = true,
    val builtIn: Boolean = false,
    val createdMs: Long = 0,
    /** Where a built-in template comes from (a theme name), for grouping in the picker. */
    val source: String = "",
) {
    /** Size of an element template in page units. */
    val size: Pair<Float, Float>
        get() {
            val rects = layers.filter { !it.frame.coversPage }.map { it.frame.toRect(designHeight) }
            if (rects.isEmpty()) return 1f to designHeight
            val r = rects.reduce(Rect::union)
            return r.right to r.bottom
        }
}

@Serializable
private data class TemplateEnvelope(
    @SerialName("format") val format: String = TemplateCodec.FORMAT,
    val formatVersion: Int = TemplateCodec.FORMAT_VERSION,
    val template: StudioTemplate,
)

object TemplateCodec {
    const val FORMAT = "aura-template"
    const val FORMAT_VERSION = 1

    fun encode(template: StudioTemplate): String =
        ConfigCodec.json.encodeToString(TemplateEnvelope.serializer(), TemplateEnvelope(template = template))

    fun decode(text: String): Result<StudioTemplate> = runCatching {
        val root = ConfigCodec.json.parseToJsonElement(text).jsonObject
        require(root["format"]?.jsonPrimitive?.contentOrNull == FORMAT) { "Not an Aura template" }
        require((root["formatVersion"]?.jsonPrimitive?.int ?: 1) <= FORMAT_VERSION + 10) { "Template format is too new" }
        ConfigCodec.json.decodeFromJsonElement<StudioTemplate>(root.getValue("template"))
    }
}

/** Pure operations for making templates from a page and putting them back into one. */
object Templates {

    /** An element template from [ids] (groups bring their members), or null if nothing usable is selected. */
    fun fromSelection(page: PageSpec, ids: Set<String>, id: String, name: String, heights: PageHeights, nowMs: Long): StudioTemplate? {
        val expanded = com.aura.core.model.scene.SceneOps.expandGroups(page, ids)
        val chosen = page.drawOrder().filter { it.id in expanded && !it.frame.coversPage && it.isCopyable }
        if (chosen.isEmpty()) return null
        val rects = chosen.associate { it.id to it.frame.toRect(heights.of(it)) }
        val bounds = rects.values.reduce(Rect::union)
        val layers = chosen.mapIndexed { i, l ->
            val r = rects.getValue(l.id).offset(-bounds.left, -bounds.top)
            l.copy(frame = Frame(r.left, r.top, r.width, r.height, Anchor.Top), depth = i.toFloat(), locked = false)
        }
        return StudioTemplate(id, name.trim().ifBlank { "Template" }.take(60), TemplateKind.Element, layers, page.designHeight, page.parallax, false, nowMs)
    }

    /** A page template from a whole page. */
    fun fromPage(page: PageSpec, id: String, name: String, nowMs: Long): StudioTemplate =
        StudioTemplate(id, name.trim().ifBlank { page.name }.take(60), TemplateKind.Page, page.layers.filter { it.isCopyable }.map { it.copy(locked = false) }, page.designHeight, page.parallax, false, nowMs)

    /**
     * Inserts an element template with its top-left corner at ([x], [y]) in live page units. Layers
     * get fresh ids (groups keep their members) and go above everything already on the page.
     * Returns the new page and the ids of the inserted top-level layers.
     */
    fun insert(page: PageSpec, template: StudioTemplate, x: Float, y: Float, newId: () -> String): Pair<PageSpec, Set<String>> {
        val ids = template.layers.associate { it.id to "${prefix(it)}-${newId()}" }
        val top = (page.layers.maxOfOrNull { it.depth } ?: 0f).coerceAtLeast(0f) + 1f
        val added = template.layers.sortedBy { it.depth }.mapIndexed { i, l ->
            val frame = if (l.frame.coversPage) l.frame else Frame(l.frame.x + x, l.frame.y + y, l.frame.width, l.frame.height, Anchor.Top)
            l.copy(id = ids.getValue(l.id), frame = frame, depth = top + i * 0.01f, groupId = l.groupId?.let { ids[it] }, locked = false)
        }
        val selected = added.filter { it.groupId == null }.map { it.id }.toSet()
        return page.copy(layers = page.layers + added) to selected
    }

    /** A new page built from a page template. */
    fun page(template: StudioTemplate, id: String, name: String, newId: () -> String): PageSpec {
        val ids = template.layers.associate { it.id to "${prefix(it)}-${newId()}" }
        return PageSpec(
            id = id, name = name, parallax = template.parallax, designHeight = template.designHeight,
            layers = template.layers.map { l -> l.copy(id = ids.getValue(l.id), groupId = l.groupId?.let { ids[it] }) },
        )
    }

    private fun prefix(l: LayerSpec) = when (l.kind) {
        LayerKind.Background -> "bg"
        LayerKind.Artwork -> "art"
        LayerKind.Light -> "light"
        LayerKind.Widget -> "w"
        LayerKind.Interactive -> "i"
        LayerKind.Effect -> "fx"
        LayerKind.Group -> "g"
    }

    // -- Built-in templates -----------------------------------------------------------------------

    /** Element templates made for the Studio plus every page of the built-in themes. */
    val builtIn: List<StudioTemplate> by lazy { elements() + themePages() }

    private fun themePages(): List<StudioTemplate> = BuiltInThemes.all().flatMap { theme ->
        theme.scene.pages.map { p ->
            StudioTemplate(
                id = "builtin.page.${p.id}", name = p.name, kind = TemplateKind.Page, layers = p.layers,
                designHeight = p.designHeight, parallax = p.parallax, builtIn = true, source = theme.name,
            )
        }
    }

    private fun widget(id: String, type: WidgetType, x: Float, y: Float, w: Float, h: Float, depth: Float, variant: String = "default", options: Map<String, String> = emptyMap(), shape: ShapeSpec? = null, accent: ColorRef? = null) = LayerSpec(
        id = id, name = type.name, kind = LayerKind.Widget, frame = Frame(x, y, w, h), depth = depth,
        material = MaterialRoles.WIDGET, clip = shape,
        content = LayerContent.Widget(WidgetSpec(type, variant, options, shape, accent)),
        interaction = InteractionSpec(tap = AuraAction.Expand, longPress = AuraAction.ContextMenu, feedback = PressFeedback.Scale),
    )

    private fun light(id: String, x: Float, y: Float, w: Float, h: Float, color: ColorRef, depth: Float, intensity: Float = 0.8f) = LayerSpec(
        id = id, name = "Light", kind = LayerKind.Light, frame = Frame(x, y, w, h), depth = depth, blend = LayerBlend.Screen,
        content = LayerContent.Light(color, intensity, 1f),
        animation = LayerAnimation(AnimationKind.Breathe, 0.6f, 9f),
        interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
    )

    private fun element(id: String, name: String, vararg layers: LayerSpec) =
        StudioTemplate("builtin.element.$id", name, TemplateKind.Element, layers.toList(), builtIn = true, source = "Aura")

    private fun elements(): List<StudioTemplate> = listOf(
        element(
            "hero-clock", "Hero clock",
            light("glow", 0.1f, 0f, 0.68f, 0.4f, ColorRef.of(ColorRole.Primary, 0.55f), 0f),
            widget("clock", WidgetType.Clock, 0f, 0.02f, 0.88f, 0.36f, 1f, options = mapOf("style" to "stacked", "date" to "true"), shape = ShapeSpec.Rounded(36f)),
        ),
        element(
            "greeting-weather", "Greeting and weather",
            widget("greeting", WidgetType.Greeting, 0f, 0f, 0.88f, 0.18f, 0f),
            widget("weather", WidgetType.Weather, 0f, 0.2f, 0.42f, 0.42f, 1f),
            widget("calendar", WidgetType.Calendar, 0.46f, 0.2f, 0.42f, 0.42f, 2f),
        ),
        element(
            "media-battery", "Music and battery",
            widget("media", WidgetType.Media, 0f, 0f, 0.88f, 0.32f, 0f, shape = ShapeSpec.Rounded(34f)),
            widget("battery", WidgetType.Battery, 0f, 0.34f, 0.42f, 0.42f, 1f, shape = ShapeSpec.Circle),
            widget("perf", WidgetType.Performance, 0.46f, 0.34f, 0.42f, 0.42f, 2f),
        ),
        element(
            "glass-dock", "Glass dock",
            light("dock-glow", 0.14f, 0.06f, 0.6f, 0.14f, ColorRef.of(ColorRole.Secondary, 0.5f), 0f, 0.6f),
            widget("dock", WidgetType.AppDock, 0f, 0f, 0.88f, 0.18f, 1f, shape = ShapeSpec.Capsule),
        ),
        element(
            "search-capsule", "Search capsule",
            widget("search", WidgetType.Search, 0f, 0f, 0.88f, 0.13f, 0f, shape = ShapeSpec.Capsule),
        ),
        element(
            "people", "People and notifications",
            widget("contacts", WidgetType.Contacts, 0f, 0f, 0.88f, 0.26f, 0f),
            widget("notifications", WidgetType.Notifications, 0f, 0.28f, 0.88f, 0.46f, 1f),
        ),
        element(
            "focus", "Focus tools",
            widget("agenda", WidgetType.Agenda, 0f, 0f, 0.88f, 0.4f, 0f),
            widget("notes", WidgetType.Notes, 0f, 0.42f, 0.42f, 0.42f, 1f),
            widget("timer", WidgetType.Timer, 0.46f, 0.42f, 0.42f, 0.42f, 2f, shape = ShapeSpec.Squircle(4.5f)),
        ),
        element(
            "storage", "Files and storage",
            widget("recent", WidgetType.RecentFiles, 0f, 0f, 0.88f, 0.36f, 0f),
            widget("storage", WidgetType.Storage, 0f, 0.38f, 0.42f, 0.42f, 1f, shape = ShapeSpec.Polygon(6, 0.25f)),
            widget("toggles", WidgetType.Performance, 0.46f, 0.38f, 0.42f, 0.42f, 2f, options = mapOf("graph" to "memory")),
        ),
        element(
            "photo-blob", "Organic photo frame",
            widget("photos", WidgetType.Photos, 0f, 0f, 0.88f, 0.6f, 0f, shape = ShapeSpec.Blob(11, 6, 0.12f, true)),
        ),
        element(
            "assistant", "Luma card",
            light("luma-glow", 0.06f, 0f, 0.5f, 0.3f, ColorRef.of(ColorRole.Tertiary, 0.45f), 0f, 0.7f),
            widget("assistant", WidgetType.Assistant, 0f, 0.02f, 0.88f, 0.28f, 1f),
        ),
        element(
            "neon-title", "Neon title",
            LayerSpec(
                id = "title", name = "Title", kind = LayerKind.Interactive, frame = Frame(0f, 0f, 0.88f, 0.12f), depth = 0f,
                content = LayerContent.Text("Aura", TextRole.Display, ColorRef.OnBackground, TextAlign.Start),
                lighting = LayerLighting(glow = true, glowColor = ColorRef.Primary, glowIntensity = 1.2f),
                interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
            ),
        ),
        element(
            "light-pool", "Light pool",
            light("pool", 0f, 0f, 0.88f, 0.6f, ColorRef.of(ColorRole.Primary, 0.6f), 0f, 1f),
        ),
        element(
            "fireflies", "Fireflies",
            LayerSpec(
                id = "fireflies", name = "Fireflies", kind = LayerKind.Effect, frame = Frame.FullPage, depth = 0f, parallax = 0.12f,
                content = LayerContent.Effect(EffectKind.Fireflies, 0.8f, ColorRef.of(ColorRole.Emerald), 0.8f),
                interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
            ),
        ),
    )
}
