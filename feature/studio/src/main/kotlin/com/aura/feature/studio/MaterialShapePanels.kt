package com.aura.feature.studio

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.shape.toShape
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.FontChoice
import com.aura.core.model.theme.MaterialKind
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.NavBarStyle
import com.aura.core.model.theme.NavIndicator
import com.aura.core.model.theme.Palette
import com.aura.core.model.theme.ShapeDefaults
import com.aura.core.model.theme.ShapeSpec
import com.aura.core.model.theme.ThemeSpec
import kotlin.math.roundToInt

/**
 * Material Studio: the surface of each material role (cards, widgets, panels, the navigation bar,
 * menus...) with a live sample, and which material the selected layer uses.
 */
@Composable
internal fun MaterialPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    var role by rememberSaveable { mutableStateOf(MaterialRoles.CARD) }
    val palette = draft.activePalette()
    val layer = remember(draft, pageId, selection) { selection.singleOrNull()?.let { StudioController.pageOf(draft, pageId).layer(it) } }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        if (layer != null) LayerMaterialEditor(controller, draft, palette, layer)
        PanelSection(stringResource(R.string.studio_material_roles)) {
            ChoiceChips(null, MaterialRoles.ALL, role, { materialRoleLabel(it) }, { role = it })
        }
        val spec = draft.material(role)
        MaterialPreview(draft, spec)
        MaterialEditor(controller, palette, spec) { label, key, next ->
            controller.editTheme(label, "material.$role.$key") { it.copy(materials = it.materials + (role to next)) }
        }
        Spacer(Modifier.height(24.dp))
    }
}

@Composable
private fun LayerMaterialEditor(controller: StudioController, theme: ThemeSpec, palette: Palette, layer: LayerSpec) {
    val custom = layer.materialOverride
    PanelSection(stringResource(R.string.studio_layer_material, layerTitle(layer))) {
        ChoiceChips(
            null, listOf<String?>(null) + MaterialRoles.ALL + CUSTOM, if (custom != null) CUSTOM else layer.material,
            { when (it) { null -> stringResource(R.string.studio_material_default); CUSTOM -> stringResource(R.string.studio_material_custom); else -> materialRoleLabel(it) } },
            { choice ->
                controller.updateLayer(layer.id, "Layer surface") { l ->
                    when (choice) {
                        CUSTOM -> l.copy(materialOverride = l.materialOverride ?: theme.material(l.material))
                        else -> l.copy(material = choice, materialOverride = null)
                    }
                }
            },
        )
        if (custom != null) {
            MaterialPreview(theme, custom)
            MaterialEditor(controller, palette, custom) { label, key, next ->
                controller.updateLayer(layer.id, label, "override.$key:${layer.id}") { it.copy(materialOverride = next) }
            }
        }
    }
}

private const val CUSTOM = "\u0000custom"

/** A sample surface over a lit background, drawn in the theme being designed. */
@Composable
private fun MaterialPreview(theme: ThemeSpec, spec: MaterialSpec) {
    Box(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp).height(120.dp).clip(RoundedCornerShape(24.dp))) {
        AuraTheme(theme) {
            val c = Aura.colors
            Box(
                Modifier.fillMaxSize().background(Brush.linearGradient(listOf(c.background, c.primary.copy(alpha = 0.55f), c.secondary.copy(alpha = 0.5f), c.background))),
                contentAlignment = Alignment.Center,
            ) {
                Column(
                    Modifier.size(220.dp, 84.dp).auraSurface(spec, RoundedCornerShape(26.dp)).padding(14.dp),
                    verticalArrangement = Arrangement.Center,
                ) {
                    Text(stringResource(R.string.studio_material_sample), style = Aura.typography.title, color = c.onSurface)
                    Text(stringResource(R.string.studio_material_sample_note), style = Aura.typography.caption, color = c.onSurfaceMuted)
                }
            }
        }
    }
}

/** Every property of a material. [onChange] receives a history label, a merge key and the new material. */
@Composable
internal fun MaterialEditor(controller: StudioController, palette: Palette, m: MaterialSpec, onChange: (String, String, MaterialSpec) -> Unit) {
    ChoiceChips(stringResource(R.string.studio_material_kind), MaterialKind.entries, m.kind, { materialKindLabel(it) }, { onChange("Material kind", "kind", m.copy(kind = it)) })
    StudioSlider(controller, stringResource(R.string.studio_opacity), m.opacity, { onChange("Opacity", "opacity", m.copy(opacity = it)) })
    StudioSlider(controller, stringResource(R.string.studio_blur), m.blur, { onChange("Blur", "blur", m.copy(blur = it)) }, 0f..60f, { "${it.roundToInt()} dp" })
    ColorRefRow(stringResource(R.string.studio_tint), m.tint, palette, { onChange("Tint", "tint", m.copy(tint = it)) }, onDone = controller::seal)
    StudioSlider(controller, stringResource(R.string.studio_tint_strength), m.tintStrength, { onChange("Tint strength", "tintStrength", m.copy(tintStrength = it)) })
    StudioSlider(controller, stringResource(R.string.studio_reflection), m.reflection, { onChange("Reflection", "reflection", m.copy(reflection = it)) })
    StudioSlider(controller, stringResource(R.string.studio_roughness), m.roughness, { onChange("Roughness", "roughness", m.copy(roughness = it)) })
    StudioSlider(controller, stringResource(R.string.studio_refraction), m.refraction, { onChange("Refraction", "refraction", m.copy(refraction = it)) })
    StudioSlider(controller, stringResource(R.string.studio_highlight), m.highlight, { onChange("Highlight", "highlight", m.copy(highlight = it)) })
    Text(stringResource(R.string.studio_border), Modifier.padding(start = 20.dp, top = 10.dp), style = Aura.typography.label, color = Aura.colors.primary)
    StudioSlider(controller, stringResource(R.string.studio_border_width), m.border.width, { onChange("Border", "border.width", m.copy(border = m.border.copy(width = it))) }, 0f..4f, { "%.1f dp".format(it) })
    ColorRefRow(stringResource(R.string.studio_border_color), m.border.color, palette, { onChange("Border colour", "border.color", m.copy(border = m.border.copy(color = it))) }, onDone = controller::seal)
    ToggleRow(stringResource(R.string.studio_border_lit), m.border.lit, { onChange("Lit border", "border.lit", m.copy(border = m.border.copy(lit = it))) }, subtitle = stringResource(R.string.studio_border_lit_note))
    StudioSlider(controller, stringResource(R.string.studio_border_opacity), m.border.opacity, { onChange("Border", "border.opacity", m.copy(border = m.border.copy(opacity = it))) })
    Text(stringResource(R.string.studio_shadow), Modifier.padding(start = 20.dp, top = 10.dp), style = Aura.typography.label, color = Aura.colors.primary)
    StudioSlider(controller, stringResource(R.string.studio_elevation), m.shadow.elevation, { onChange("Shadow", "shadow.elevation", m.copy(shadow = m.shadow.copy(elevation = it))) }, 0f..40f, { "${it.roundToInt()} dp" })
    StudioSlider(controller, stringResource(R.string.studio_shadow_offset), m.shadow.offsetY, { onChange("Shadow", "shadow.offset", m.copy(shadow = m.shadow.copy(offsetY = it))) }, 0f..24f, { "${it.roundToInt()} dp" })
    StudioSlider(controller, stringResource(R.string.studio_softness), m.shadow.softness, { onChange("Shadow", "shadow.softness", m.copy(shadow = m.shadow.copy(softness = it))) }, 0f..2f)
    ColorRefRow(stringResource(R.string.studio_shadow_color), m.shadow.color, palette, { onChange("Shadow colour", "shadow.color", m.copy(shadow = m.shadow.copy(color = it))) }, onDone = controller::seal)
    Text(stringResource(R.string.studio_glow), Modifier.padding(start = 20.dp, top = 10.dp), style = Aura.typography.label, color = Aura.colors.primary)
    ToggleRow(stringResource(R.string.studio_glow_on), m.glow.enabled, { onChange("Glow", "glow.enabled", m.copy(glow = m.glow.copy(enabled = it))) })
    if (m.glow.enabled) {
        ColorRefRow(stringResource(R.string.studio_glow_color), m.glow.color, palette, { onChange("Glow colour", "glow.color", m.copy(glow = m.glow.copy(color = it))) }, onDone = controller::seal)
        StudioSlider(controller, stringResource(R.string.studio_gradient_radius), m.glow.radius, { onChange("Glow", "glow.radius", m.copy(glow = m.glow.copy(radius = it))) }, 0f..60f, { "${it.roundToInt()} dp" })
        StudioSlider(controller, stringResource(R.string.studio_glow_intensity), m.glow.intensity, { onChange("Glow", "glow.intensity", m.copy(glow = m.glow.copy(intensity = it))) })
        StudioSlider(controller, stringResource(R.string.studio_glow_spread), m.glow.spread, { onChange("Glow", "glow.spread", m.copy(glow = m.glow.copy(spread = it))) }, 0f..24f, { "${it.roundToInt()} dp" })
    }
}

@Composable
private fun materialKindLabel(k: MaterialKind): String = stringResource(
    when (k) {
        MaterialKind.FrostedGlass -> R.string.studio_mat_frosted
        MaterialKind.LiquidGlass -> R.string.studio_mat_liquid
        MaterialKind.Pearl -> R.string.studio_mat_pearl
        MaterialKind.Ceramic -> R.string.studio_mat_ceramic
        MaterialKind.Matte -> R.string.studio_mat_matte
        MaterialKind.Metallic -> R.string.studio_mat_metallic
        MaterialKind.Titanium -> R.string.studio_mat_titanium
        MaterialKind.Holographic -> R.string.studio_mat_holographic
        MaterialKind.Iridescent -> R.string.studio_mat_iridescent
        MaterialKind.Transparent -> R.string.studio_mat_transparent
        MaterialKind.Illuminated -> R.string.studio_mat_illuminated
    },
)

private enum class ShapeSlot { Card, Widget, Button, Chip, Sheet, Dialog, Icon }

private fun ShapeDefaults.get(slot: ShapeSlot): ShapeSpec = when (slot) {
    ShapeSlot.Card -> card
    ShapeSlot.Widget -> widget
    ShapeSlot.Button -> button
    ShapeSlot.Chip -> chip
    ShapeSlot.Sheet -> sheet
    ShapeSlot.Dialog -> dialog
    ShapeSlot.Icon -> icon
}

private fun ShapeDefaults.with(slot: ShapeSlot, s: ShapeSpec): ShapeDefaults = when (slot) {
    ShapeSlot.Card -> copy(card = s)
    ShapeSlot.Widget -> copy(widget = s)
    ShapeSlot.Button -> copy(button = s)
    ShapeSlot.Chip -> copy(chip = s)
    ShapeSlot.Sheet -> copy(sheet = s)
    ShapeSlot.Dialog -> copy(dialog = s)
    ShapeSlot.Icon -> copy(icon = s)
}

/**
 * Shape Studio: the outline of the selected layer, the theme's default shapes, the navigation
 * bar, the home menu, library cards and typography.
 */
@Composable
internal fun ShapesPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    var slot by rememberSaveable { mutableStateOf(ShapeSlot.Card) }
    val layer = remember(draft, pageId, selection) { selection.singleOrNull()?.let { StudioController.pageOf(draft, pageId).layer(it) } }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        if (layer != null) {
            PanelSection(stringResource(R.string.studio_layer_shape, layerTitle(layer))) {
                ShapeEditor(controller, layer.clip, allowNone = true, noneLabel = stringResource(R.string.studio_shape_none)) { s ->
                    controller.updateLayer(layer.id, "Layer shape", "clip:${layer.id}") { it.copy(clip = s) }
                }
            }
        }
        PanelSection(stringResource(R.string.studio_theme_shapes)) {
            ChoiceChips(null, ShapeSlot.entries, slot, { shapeSlotLabel(it) }, { slot = it })
            ShapeEditor(controller, draft.shapes.get(slot), allowNone = false) { s ->
                if (s != null) controller.editTheme("Shape", "shapes.$slot") { it.copy(shapes = it.shapes.with(slot, s)) }
            }
        }
        val nav = draft.nav
        PanelSection(stringResource(R.string.studio_nav_bar)) {
            ChoiceChips(
                stringResource(R.string.studio_nav_style), NavBarStyle.entries, nav.style,
                { stringResource(when (it) { NavBarStyle.FloatingPill -> R.string.studio_nav_floating; NavBarStyle.Docked -> R.string.studio_nav_docked; NavBarStyle.Minimal -> R.string.studio_nav_minimal; NavBarStyle.Orbital -> R.string.studio_nav_orbital }) },
                { v -> controller.editTheme("Navigation bar") { it.copy(nav = it.nav.copy(style = v)) } },
            )
            ChoiceChips(
                stringResource(R.string.studio_nav_indicator), NavIndicator.entries, nav.indicator,
                { stringResource(when (it) { NavIndicator.Glow -> R.string.studio_nav_ind_glow; NavIndicator.Pill -> R.string.studio_nav_ind_pill; NavIndicator.Dot -> R.string.studio_nav_ind_dot; NavIndicator.Underline -> R.string.studio_nav_ind_underline }) },
                { v -> controller.editTheme("Navigation indicator") { it.copy(nav = it.nav.copy(indicator = v)) } },
            )
            StudioSlider(controller, stringResource(R.string.studio_height), nav.height, { v -> controller.editTheme("Navigation bar", "nav.height") { it.copy(nav = it.nav.copy(height = v)) } }, 52f..88f, { "${it.roundToInt()} dp" })
            StudioSlider(controller, stringResource(R.string.studio_corner_radius), nav.cornerRadius, { v -> controller.editTheme("Navigation bar", "nav.radius") { it.copy(nav = it.nav.copy(cornerRadius = v)) } }, 0f..44f, { "${it.roundToInt()} dp" })
            StudioSlider(controller, stringResource(R.string.studio_icon_size), nav.iconScale, { v -> controller.editTheme("Navigation bar", "nav.icons") { it.copy(nav = it.nav.copy(iconScale = v)) } }, 0.8f..1.3f, { "×%.2f".format(it) })
            ChoiceChips(stringResource(R.string.studio_surface), MaterialRoles.ALL, nav.material, { materialRoleLabel(it) }, { v -> controller.editTheme("Navigation surface") { it.copy(nav = it.nav.copy(material = v)) } })
        }
        val menu = draft.menu
        PanelSection(stringResource(R.string.studio_home_menu)) {
            ChoiceChips(
                stringResource(R.string.studio_menu_style), MenuStyle.entries, menu.style,
                { stringResource(when (it) { MenuStyle.Orbit -> R.string.studio_menu_orbit; MenuStyle.Bloom -> R.string.studio_menu_bloom; MenuStyle.Stack -> R.string.studio_menu_stack; MenuStyle.Arc -> R.string.studio_menu_arc; MenuStyle.Bubbles -> R.string.studio_menu_bubbles; MenuStyle.List -> R.string.studio_menu_list }) },
                { v -> controller.editTheme("Menu style") { it.copy(menu = it.menu.copy(style = v)) } },
            )
            StudioSlider(controller, stringResource(R.string.studio_menu_speed), menu.animationSpeed, { v -> controller.editTheme("Menu", "menu.speed") { it.copy(menu = it.menu.copy(animationSpeed = v)) } }, 0.5f..2f, { "×%.1f".format(it) })
            StudioSlider(controller, stringResource(R.string.studio_menu_scale), menu.scale, { v -> controller.editTheme("Menu", "menu.scale") { it.copy(menu = it.menu.copy(scale = v)) } }, 0.8f..1.3f, { "×%.2f".format(it) })
            StudioSlider(controller, stringResource(R.string.studio_menu_dim), menu.dimBackdrop, { v -> controller.editTheme("Menu", "menu.dim") { it.copy(menu = it.menu.copy(dimBackdrop = v)) } }, 0f..0.6f)
            ToggleRow(stringResource(R.string.studio_menu_labels), menu.showLabels, { v -> controller.editTheme("Menu labels") { it.copy(menu = it.menu.copy(showLabels = v)) } })
            ChoiceChips(stringResource(R.string.studio_surface), MaterialRoles.ALL, menu.material, { materialRoleLabel(it) }, { v -> controller.editTheme("Menu surface") { it.copy(menu = it.menu.copy(material = v)) } })
        }
        PanelSection(stringResource(R.string.studio_card_art)) {
            ChoiceChips(
                null, CardArtStyle.entries, draft.cardArt,
                { stringResource(when (it) { CardArtStyle.Artwork -> R.string.studio_card_artwork; CardArtStyle.Glass -> R.string.studio_card_glass; CardArtStyle.Minimal -> R.string.studio_card_minimal; CardArtStyle.Poster -> R.string.studio_card_poster }) },
                { v -> controller.editTheme("Library cards") { it.copy(cardArt = v) } },
            )
            PanelNote(stringResource(R.string.studio_card_art_note))
        }
        TypographyEditor(controller, draft)
        Spacer(Modifier.height(24.dp))
    }
}

@Composable
private fun shapeSlotLabel(s: ShapeSlot): String = stringResource(
    when (s) {
        ShapeSlot.Card -> R.string.studio_shape_slot_card
        ShapeSlot.Widget -> R.string.studio_shape_slot_widget
        ShapeSlot.Button -> R.string.studio_shape_slot_button
        ShapeSlot.Chip -> R.string.studio_shape_slot_chip
        ShapeSlot.Sheet -> R.string.studio_shape_slot_sheet
        ShapeSlot.Dialog -> R.string.studio_shape_slot_dialog
        ShapeSlot.Icon -> R.string.studio_shape_slot_icon
    },
)

@Composable
private fun TypographyEditor(controller: StudioController, theme: ThemeSpec) {
    val t = theme.typography
    PanelSection(stringResource(R.string.studio_typography)) {
        ChoiceChips(stringResource(R.string.studio_font), FontChoice.entries, t.family, { fontLabel(it) }, { v -> controller.editTheme("Font") { it.copy(typography = it.typography.copy(family = v)) } })
        ChoiceChips(stringResource(R.string.studio_clock_font), FontChoice.entries, t.clockFamily, { fontLabel(it) }, { v -> controller.editTheme("Clock font") { it.copy(typography = it.typography.copy(clockFamily = v)) } })
        StudioSlider(controller, stringResource(R.string.studio_text_size), t.scale, { v -> controller.editTheme("Text size", "type.scale") { it.copy(typography = it.typography.copy(scale = v)) } }, 0.85f..1.3f, { "×%.2f".format(it) })
        StudioSlider(controller, stringResource(R.string.studio_heading_weight), t.headingWeight.toFloat(), { v -> controller.editTheme("Heading weight", "type.heading") { it.copy(typography = it.typography.copy(headingWeight = (v / 100f).roundToInt() * 100)) } }, 300f..900f, { it.roundToInt().toString() }, steps = 5)
        StudioSlider(controller, stringResource(R.string.studio_body_weight), t.bodyWeight.toFloat(), { v -> controller.editTheme("Body weight", "type.body") { it.copy(typography = it.typography.copy(bodyWeight = (v / 100f).roundToInt() * 100)) } }, 300f..600f, { it.roundToInt().toString() }, steps = 2)
        StudioSlider(controller, stringResource(R.string.studio_clock_weight), t.clockWeight.toFloat(), { v -> controller.editTheme("Clock weight", "type.clock") { it.copy(typography = it.typography.copy(clockWeight = (v / 100f).roundToInt() * 100)) } }, 100f..900f, { it.roundToInt().toString() }, steps = 7)
        StudioSlider(controller, stringResource(R.string.studio_letter_spacing), t.letterSpacing, { v -> controller.editTheme("Letter spacing", "type.spacing") { it.copy(typography = it.typography.copy(letterSpacing = v)) } }, -0.05f..0.2f, { "%.2f em".format(it) })
    }
}

@Composable
private fun fontLabel(f: FontChoice): String = stringResource(
    when (f) {
        FontChoice.System -> R.string.studio_font_system
        FontChoice.Rounded -> R.string.studio_font_rounded
        FontChoice.Serif -> R.string.studio_font_serif
        FontChoice.Mono -> R.string.studio_font_mono
        FontChoice.Condensed -> R.string.studio_font_condensed
        FontChoice.Display -> R.string.studio_font_display
    },
)

private enum class ShapeKind { Rounded, Squircle, Circle, Ellipse, Capsule, Polygon, Star, Blob, Cut }

private fun ShapeSpec.kind(): ShapeKind? = when (this) {
    is ShapeSpec.Rounded -> ShapeKind.Rounded
    is ShapeSpec.Squircle -> ShapeKind.Squircle
    ShapeSpec.Circle -> ShapeKind.Circle
    ShapeSpec.Ellipse -> ShapeKind.Ellipse
    ShapeSpec.Capsule -> ShapeKind.Capsule
    is ShapeSpec.Polygon -> ShapeKind.Polygon
    is ShapeSpec.Star -> ShapeKind.Star
    is ShapeSpec.Blob -> ShapeKind.Blob
    is ShapeSpec.Cut -> ShapeKind.Cut
    is ShapeSpec.Path -> null
}

private fun ShapeKind.default(): ShapeSpec = when (this) {
    ShapeKind.Rounded -> ShapeSpec.Rounded(28f)
    ShapeKind.Squircle -> ShapeSpec.Squircle(4f)
    ShapeKind.Circle -> ShapeSpec.Circle
    ShapeKind.Ellipse -> ShapeSpec.Ellipse
    ShapeKind.Capsule -> ShapeSpec.Capsule
    ShapeKind.Polygon -> ShapeSpec.Polygon()
    ShapeKind.Star -> ShapeSpec.Star()
    ShapeKind.Blob -> ShapeSpec.Blob()
    ShapeKind.Cut -> ShapeSpec.Cut()
}

/**
 * Picks and tunes an outline, with a preview. With [allowNone], null is offered as [noneLabel]
 * (no clipping, or the theme's default shape).
 */
@Composable
internal fun ShapeEditor(controller: StudioController, shape: ShapeSpec?, allowNone: Boolean, noneLabel: String = "", onChange: (ShapeSpec?) -> Unit) {
    val kinds: List<ShapeKind?> = (if (allowNone) listOf(null) else emptyList<ShapeKind?>()) + ShapeKind.entries
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        val preview = shape ?: ShapeSpec.Rounded(0f)
        Box(
            Modifier.size(width = 92.dp, height = 64.dp).clip(remember(preview) { preview.toShape() })
                .background(Brush.linearGradient(listOf(Aura.colors.primary, Aura.colors.secondary))),
        )
        Text(
            if (shape is ShapeSpec.Path) stringResource(R.string.studio_shape_path_note) else (shape?.kind()?.let { shapeKindLabel(it) } ?: noneLabel),
            Modifier.weight(1f).padding(start = 14.dp), style = Aura.typography.body, color = Aura.colors.onSurfaceMuted,
        )
    }
    ChoiceChips(null, kinds, shape?.kind(), { it?.let { k -> shapeKindLabel(k) } ?: noneLabel }, { k -> onChange(k?.default()); controller.seal() })
    when (shape) {
        is ShapeSpec.Rounded -> {
            StudioSlider(controller, stringResource(R.string.studio_corner_radius), shape.radius, { onChange(shape.copy(radius = it)) }, 0f..64f, { "${it.roundToInt()} dp" })
            StudioSlider(controller, stringResource(R.string.studio_smoothing), shape.smoothing, { onChange(shape.copy(smoothing = it)) })
        }
        is ShapeSpec.Squircle -> StudioSlider(controller, stringResource(R.string.studio_squareness), shape.exponent, { onChange(shape.copy(exponent = it)) }, 2f..8f, { "%.1f".format(it) })
        is ShapeSpec.Polygon -> {
            StudioSlider(controller, stringResource(R.string.studio_sides), shape.sides.toFloat(), { onChange(shape.copy(sides = it.roundToInt())) }, 3f..12f, { it.roundToInt().toString() }, steps = 8)
            StudioSlider(controller, stringResource(R.string.studio_rounding), shape.rounding, { onChange(shape.copy(rounding = it)) })
            StudioSlider(controller, stringResource(R.string.studio_rotation), shape.rotation, { onChange(shape.copy(rotation = it)) }, 0f..360f, { "${it.roundToInt()}°" })
        }
        is ShapeSpec.Star -> {
            StudioSlider(controller, stringResource(R.string.studio_points), shape.points.toFloat(), { onChange(shape.copy(points = it.roundToInt())) }, 3f..16f, { it.roundToInt().toString() }, steps = 12)
            StudioSlider(controller, stringResource(R.string.studio_inner_ratio), shape.innerRatio, { onChange(shape.copy(innerRatio = it)) }, 0.3f..0.95f)
            StudioSlider(controller, stringResource(R.string.studio_rounding), shape.rounding, { onChange(shape.copy(rounding = it)) })
            StudioSlider(controller, stringResource(R.string.studio_rotation), shape.rotation, { onChange(shape.copy(rotation = it)) }, 0f..360f, { "${it.roundToInt()}°" })
        }
        is ShapeSpec.Blob -> {
            StudioSlider(controller, stringResource(R.string.studio_lobes), shape.lobes.toFloat(), { onChange(shape.copy(lobes = it.roundToInt())) }, 3f..10f, { it.roundToInt().toString() }, steps = 6)
            StudioSlider(controller, stringResource(R.string.studio_wobble), shape.wobble, { onChange(shape.copy(wobble = it)) }, 0f..0.35f)
            ToggleRow(stringResource(R.string.studio_blob_animate), shape.animate, { onChange(shape.copy(animate = it)); controller.seal() })
            Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
                AuraButton(stringResource(R.string.studio_art_variation), { onChange(shape.copy(seed = (shape.seed * 31 + 17) % 9973)); controller.seal() }, icon = AuraIcons.Refresh, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
        is ShapeSpec.Cut -> StudioSlider(controller, stringResource(R.string.studio_cut_size), shape.cut, { onChange(shape.copy(cut = it)) }, 0f..48f, { "${it.roundToInt()} dp" })
        else -> Unit
    }
}

@Composable
private fun shapeKindLabel(k: ShapeKind): String = stringResource(
    when (k) {
        ShapeKind.Rounded -> R.string.studio_shape_rounded
        ShapeKind.Squircle -> R.string.studio_shape_squircle
        ShapeKind.Circle -> R.string.studio_shape_circle
        ShapeKind.Ellipse -> R.string.studio_shape_ellipse
        ShapeKind.Capsule -> R.string.studio_shape_capsule
        ShapeKind.Polygon -> R.string.studio_shape_polygon
        ShapeKind.Star -> R.string.studio_shape_star
        ShapeKind.Blob -> R.string.studio_shape_blob
        ShapeKind.Cut -> R.string.studio_shape_cut
    },
)
