package com.aura.feature.studio

import android.content.ComponentName
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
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
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.artwork.ArtPainters
import com.aura.core.artwork.ArtParam
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraAction
import com.aura.core.model.scene.AppTileStyle
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.ImageScale
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.TextAlign
import com.aura.core.model.scene.TextRole
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.GradientKind
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.GradientStop
import com.aura.core.model.theme.Palette
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.system.apps.AppEntry
import com.aura.core.widgets.AppIcon
import com.aura.core.widgets.widgetTypeLabel
import kotlin.math.roundToInt

/** Changes a layer's content if it is a [C]; every change with the same [key] merges into one undo step. */
internal inline fun <reified C : LayerContent> StudioController.updateContent(layer: LayerSpec, label: String, key: String, crossinline change: (C) -> C) {
    updateLayer(layer.id, label, "$key:${layer.id}") { l -> (l.content as? C)?.let { l.copy(content = change(it)) } ?: l }
}

/** The palette the theme shows right now (its own mode preference, or the system's). */
@Composable
internal fun ThemeSpec.activePalette(): Palette = palette(resolveMode(isSystemInDarkTheme()))

/** Editors for what a layer shows. */
@Composable
internal fun ContentEditor(controller: StudioController, theme: ThemeSpec, layer: LayerSpec) {
    val palette = theme.activePalette()
    when (val c = layer.content) {
        is LayerContent.Text -> TextEditor(controller, palette, layer, c)
        is LayerContent.Light -> PanelSection(stringResource(R.string.studio_content)) {
            ColorRefRow(stringResource(R.string.studio_light_color), c.color, palette, { ref -> controller.updateContent<LayerContent.Light>(layer, "Light colour", "color") { it.copy(color = ref) } }, onDone = controller::seal)
            StudioSlider(controller, stringResource(R.string.studio_light_intensity), c.intensity, { v -> controller.updateContent<LayerContent.Light>(layer, "Light intensity", "intensity") { it.copy(intensity = v) } }, 0f..2f)
            StudioSlider(controller, stringResource(R.string.studio_light_falloff), c.falloff, { v -> controller.updateContent<LayerContent.Light>(layer, "Light softness", "falloff") { it.copy(falloff = v) } }, 0.2f..2f)
        }
        is LayerContent.Solid -> PanelSection(stringResource(R.string.studio_content)) {
            ColorRefRow(stringResource(R.string.studio_fill_color), c.color, palette, { ref -> controller.updateContent<LayerContent.Solid>(layer, "Fill colour", "color") { it.copy(color = ref) } }, onDone = controller::seal)
        }
        is LayerContent.Gradient -> GradientEditor(controller, palette, c.gradient) { label, key, g ->
            controller.updateContent<LayerContent.Gradient>(layer, label, key) { it.copy(gradient = g) }
        }
        is LayerContent.Image -> ImageEditor(controller, palette, layer, c)
        is LayerContent.Effect -> EffectEditor(controller, palette, layer, c)
        is LayerContent.Artwork -> ArtworkEditor(controller, palette, layer, c)
        is LayerContent.Widget -> PanelSection(stringResource(R.string.studio_content)) {
            NavRow(
                widgetTypeLabel(c.widget.type), { controller.showModule(StudioModule.Widgets) },
                subtitle = stringResource(R.string.studio_edit_in_widgets), icon = AuraIcons.Widgets,
            )
        }
        is LayerContent.AppWidget -> PanelSection(stringResource(R.string.studio_content)) {
            val app = remember(c.provider) { ComponentName.unflattenFromString(c.provider)?.packageName ?: c.provider }
            PanelNote(stringResource(R.string.studio_android_widget_note, c.label.ifBlank { app }))
        }
        is LayerContent.App -> AppEditor(controller, layer, c)
        LayerContent.Group -> GroupEditor(controller, layer)
    }
}

@Composable
private fun TextEditor(controller: StudioController, palette: Palette, layer: LayerSpec, c: LayerContent.Text) {
    var text by remember(layer.id) { mutableStateOf(c.text) }
    PanelSection(stringResource(R.string.studio_content)) {
        Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
            AuraTextField(
                text,
                { t ->
                    text = t.take(200)
                    controller.updateContent<LayerContent.Text>(layer, "Edit text", "text") { it.copy(text = text) }
                },
                placeholder = stringResource(R.string.studio_text_hint), singleLine = false, maxLines = 4,
            )
        }
        ChoiceChips(
            stringResource(R.string.studio_text_style), TextRole.entries, c.role, { textRoleLabel(it) },
            { r -> controller.updateContent<LayerContent.Text>(layer, "Text style", "role") { it.copy(role = r) } },
        )
        SegmentedChoice(
            stringResource(R.string.studio_text_align), TextAlign.entries, c.align,
            { stringResource(when (it) { TextAlign.Start -> R.string.studio_align_start_short; TextAlign.Center -> R.string.studio_align_center_short; TextAlign.End -> R.string.studio_align_end_short }) },
        ) { a -> controller.updateContent<LayerContent.Text>(layer, "Text alignment", "align") { it.copy(align = a) } }
        ColorRefRow(stringResource(R.string.studio_text_color), c.color, palette, { ref -> controller.updateContent<LayerContent.Text>(layer, "Text colour", "color") { it.copy(color = ref) } }, onDone = controller::seal)
    }
}

@Composable
private fun textRoleLabel(role: TextRole): String = stringResource(
    when (role) {
        TextRole.Display -> R.string.studio_text_display
        TextRole.Headline -> R.string.studio_text_headline
        TextRole.Title -> R.string.studio_text_title
        TextRole.Body -> R.string.studio_text_body
        TextRole.Label -> R.string.studio_text_label
    },
)

/**
 * Edits a gradient: its kind, direction or centre, and its colour stops. [onChange] receives a
 * history label, a merge key and the new gradient.
 */
@Composable
internal fun GradientEditor(controller: StudioController, palette: Palette, g: GradientSpec, onChange: (String, String, GradientSpec) -> Unit) {
    PanelSection(stringResource(R.string.studio_gradient_kind)) {
        SegmentedChoice(
            stringResource(R.string.studio_gradient_kind), GradientKind.entries, g.kind,
            { stringResource(when (it) { GradientKind.Linear -> R.string.studio_gradient_linear; GradientKind.Radial -> R.string.studio_gradient_radial; GradientKind.Sweep -> R.string.studio_gradient_sweep }) },
        ) { onChange("Gradient kind", "gradient.kind", g.copy(kind = it)) }
        if (g.kind == GradientKind.Linear) {
            StudioSlider(controller, stringResource(R.string.studio_gradient_angle), g.angle, { onChange("Gradient angle", "gradient.angle", g.copy(angle = it)) }, 0f..360f, { "${it.roundToInt()}°" })
        } else {
            StudioSlider(controller, stringResource(R.string.studio_gradient_center_x), g.centerX, { onChange("Gradient centre", "gradient.center", g.copy(centerX = it)) })
            StudioSlider(controller, stringResource(R.string.studio_gradient_center_y), g.centerY, { onChange("Gradient centre", "gradient.center", g.copy(centerY = it)) })
            if (g.kind == GradientKind.Radial) {
                StudioSlider(controller, stringResource(R.string.studio_gradient_radius), g.radius, { onChange("Gradient radius", "gradient.radius", g.copy(radius = it)) }, 0.1f..1.5f)
            }
        }
        g.stops.forEachIndexed { i, stop ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f)) {
                    ColorRefRow(
                        stringResource(R.string.studio_gradient_stop, i + 1), stop.color, palette,
                        { ref -> onChange("Gradient colour", "gradient.stop$i", g.copy(stops = g.stops.mapIndexed { j, s -> if (j == i) s.copy(color = ref) else s })) },
                        onDone = controller::seal,
                    )
                }
                if (g.stops.size > 2) {
                    AuraIconButton(AuraIcons.Close, stringResource(R.string.studio_remove), { onChange("Remove colour", "gradient.remove", g.copy(stops = g.stops.filterIndexed { j, _ -> j != i })); controller.seal() }, size = 40.dp, iconSize = 18.dp)
                }
            }
            StudioSlider(
                controller, stringResource(R.string.studio_gradient_position), stop.offset,
                { v -> onChange("Gradient position", "gradient.offset$i", g.copy(stops = g.stops.mapIndexed { j, s -> if (j == i) s.copy(offset = v) else s }.sortedBy { it.offset })) },
            )
        }
        if (g.stops.size < 6) {
            Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
                AuraButton(stringResource(R.string.studio_gradient_add), {
                    // A new stop goes into the widest gap, in the colour of the stop after it.
                    val sorted = g.stops.sortedBy { it.offset }
                    val gap = sorted.zipWithNext().maxByOrNull { (a, b) -> b.offset - a.offset }
                    val stop = if (gap == null) GradientStop(1f, ColorRef.Primary) else GradientStop((gap.first.offset + gap.second.offset) / 2f, gap.second.color)
                    onChange("Add colour", "gradient.add", g.copy(stops = (sorted + stop).sortedBy { it.offset }))
                    controller.seal()
                }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
    }
}

@Composable
private fun ImageEditor(controller: StudioController, palette: Palette, layer: LayerSpec, c: LayerContent.Image) {
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri -> uri?.let { controller.replaceImage(layer.id, it) } }
    PanelSection(stringResource(R.string.studio_content)) {
        Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
            AuraButton(
                stringResource(R.string.studio_image_replace), { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                icon = AuraIcons.Image, style = AuraButtonStyle.Tonal, compact = true,
            )
        }
        SegmentedChoice(
            stringResource(R.string.studio_image_scale), ImageScale.entries, c.scale,
            { stringResource(when (it) { ImageScale.Crop -> R.string.studio_image_crop; ImageScale.Fit -> R.string.studio_image_fit; ImageScale.Fill -> R.string.studio_image_fill }) },
        ) { s -> controller.updateContent<LayerContent.Image>(layer, "Picture fit", "scale") { it.copy(scale = s) } }
        StudioSlider(controller, stringResource(R.string.studio_image_blur), c.blur, { v -> controller.updateContent<LayerContent.Image>(layer, "Blur", "blur") { it.copy(blur = v) } }, 0f..32f, { "${it.roundToInt()} dp" })
        StudioSlider(controller, stringResource(R.string.studio_image_dim), c.dim, { v -> controller.updateContent<LayerContent.Image>(layer, "Dim", "dim") { it.copy(dim = v) } }, 0f..0.9f)
        ToggleRow(
            stringResource(R.string.studio_image_tint), c.tint != null,
            { on -> controller.updateContent<LayerContent.Image>(layer, "Tint", "tint.on") { it.copy(tint = if (on) ColorRef.of(ColorRole.Primary, 0.35f) else null) } },
        )
        c.tint?.let { tint ->
            ColorRefRow(stringResource(R.string.studio_image_tint_color), tint, palette, { ref -> controller.updateContent<LayerContent.Image>(layer, "Tint", "tint") { it.copy(tint = ref) } }, onDone = controller::seal)
        }
    }
}

@Composable
private fun EffectEditor(controller: StudioController, palette: Palette, layer: LayerSpec, c: LayerContent.Effect) {
    PanelSection(stringResource(R.string.studio_content)) {
        ChoiceChips(
            stringResource(R.string.studio_effect_kind), EffectKind.entries, c.effect, { effectLabel(it) },
            { e -> controller.updateContent<LayerContent.Effect>(layer, "Effect", "effect") { it.copy(effect = e) } },
        )
        StudioSlider(controller, stringResource(R.string.studio_effect_density), c.density, { v -> controller.updateContent<LayerContent.Effect>(layer, "Density", "density") { it.copy(density = v) } }, 0.2f..3f, { "×%.1f".format(it) })
        StudioSlider(controller, stringResource(R.string.studio_effect_speed), c.speed, { v -> controller.updateContent<LayerContent.Effect>(layer, "Speed", "speed") { it.copy(speed = v) } }, 0.2f..3f, { "×%.1f".format(it) })
        ColorRefRow(stringResource(R.string.studio_effect_color), c.color, palette, { ref -> controller.updateContent<LayerContent.Effect>(layer, "Effect colour", "color") { it.copy(color = ref) } }, onDone = controller::seal)
    }
}

@Composable
internal fun effectLabel(kind: EffectKind): String = stringResource(
    when (kind) {
        EffectKind.Particles -> R.string.studio_effect_particles
        EffectKind.Fireflies -> R.string.studio_effect_fireflies
        EffectKind.Rain -> R.string.studio_effect_rain
        EffectKind.Snow -> R.string.studio_effect_snow
        EffectKind.Sparkles -> R.string.studio_effect_sparkles
        EffectKind.Bubbles -> R.string.studio_effect_bubbles
        EffectKind.Stars -> R.string.studio_effect_stars
        EffectKind.Dust -> R.string.studio_effect_dust
    },
)

@Composable
private fun ArtworkEditor(controller: StudioController, palette: Palette, layer: LayerSpec, c: LayerContent.Artwork) {
    val painter = ArtPainters[c.painter]
    PanelSection(stringResource(R.string.studio_art_style)) {
        if (painter == null) PanelNote(stringResource(R.string.studio_art_missing, c.painter))
        ChoiceChips(
            null, ArtPainters.all.keys.toList(), c.painter, { painterLabel(it) },
            { id ->
                val names = ArtPainters[id]?.params?.map { it.name }?.toSet().orEmpty()
                controller.updateContent<LayerContent.Artwork>(layer, "Artwork", "painter") { it.copy(painter = id, params = it.params.filterKeys { k -> k in names }) }
            },
        )
        Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.studio_art_seed, c.seed), style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f))
            AuraButton(
                stringResource(R.string.studio_art_variation),
                { controller.updateContent<LayerContent.Artwork>(layer, "New variation", "seed.${c.seed}") { it.copy(seed = (it.seed * 7919 + 104_729) % 100_000) }; controller.seal() },
                icon = AuraIcons.Refresh, style = AuraButtonStyle.Tonal, compact = true,
            )
        }
    }
    val params = painter?.params.orEmpty()
    if (params.isNotEmpty()) {
        PanelSection(
            stringResource(R.string.studio_art_params),
            action = if (c.params.isNotEmpty()) ({
                AuraButton(stringResource(R.string.studio_art_reset), { controller.updateContent<LayerContent.Artwork>(layer, "Reset artwork", "params.reset") { it.copy(params = emptyMap()) }; controller.seal() }, style = AuraButtonStyle.Ghost, compact = true)
            }) else null,
        ) {
            params.forEach { p -> ParamSlider(controller, layer, c, p) }
        }
    }
    PanelSection(stringResource(R.string.studio_art_colors)) {
        if (c.colors.isEmpty()) PanelNote(stringResource(R.string.studio_art_theme_colors))
        c.colors.forEachIndexed { i, ref ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f)) {
                    ColorRefRow(
                        stringResource(R.string.studio_gradient_stop, i + 1), ref, palette,
                        { next -> controller.updateContent<LayerContent.Artwork>(layer, "Artwork colour", "color$i") { it.copy(colors = it.colors.mapIndexed { j, r -> if (j == i) next else r }) } },
                        onDone = controller::seal,
                    )
                }
                AuraIconButton(AuraIcons.Close, stringResource(R.string.studio_remove), {
                    controller.updateContent<LayerContent.Artwork>(layer, "Remove colour", "color.remove") { it.copy(colors = it.colors.filterIndexed { j, _ -> j != i }) }
                    controller.seal()
                }, size = 40.dp, iconSize = 18.dp)
            }
        }
        if (c.colors.size < 4) {
            Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
                AuraButton(stringResource(R.string.studio_art_add_color), {
                    val next = listOf(ColorRole.Primary, ColorRole.Secondary, ColorRole.Tertiary, ColorRole.Rose)[c.colors.size]
                    controller.updateContent<LayerContent.Artwork>(layer, "Add colour", "color.add") { it.copy(colors = it.colors + ColorRef.of(next, 0.6f)) }
                    controller.seal()
                }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
    }
    PanelSection(stringResource(R.string.studio_art_regions_title)) {
        NavRow(
            pluralStringResource(R.plurals.studio_art_regions, c.regions.size, c.regions.size), { controller.showModule(StudioModule.Interaction) },
            subtitle = stringResource(R.string.studio_edit_in_interaction), icon = AuraIcons.Hand,
        )
    }
}

@Composable
private fun ParamSlider(controller: StudioController, layer: LayerSpec, c: LayerContent.Artwork, p: ArtParam) {
    val value = (c.params[p.name] ?: p.default).coerceIn(p.min, p.max)
    StudioSlider(
        controller, paramLabel(p.name), value,
        { v ->
            val stored = if (p.whole) v.roundToInt().toFloat() else v
            controller.updateContent<LayerContent.Artwork>(layer, "Artwork", "param.${p.name}") { it.copy(params = it.params + (p.name to stored)) }
        },
        p.min..p.max,
        { if (p.whole) it.roundToInt().toString() else "%.2f".format(it) },
        steps = if (p.whole) ((p.max - p.min).roundToInt() - 1).coerceAtLeast(0) else 0,
    )
}

@Composable
internal fun painterLabel(id: String): String = when (id) {
    "pearl.silk" -> stringResource(R.string.studio_art_pearl_silk)
    "pearl.orbs" -> stringResource(R.string.studio_art_pearl_orbs)
    "obsidian.lightlines" -> stringResource(R.string.studio_art_light_lines)
    "obsidian.horizon" -> stringResource(R.string.studio_art_horizon)
    "sky.stars" -> stringResource(R.string.studio_art_starfield)
    "aurora.ribbons" -> stringResource(R.string.studio_art_aurora)
    "organic.blobs" -> stringResource(R.string.studio_art_blobs)
    "noise.grain" -> stringResource(R.string.studio_art_grain)
    "crystal.rays" -> stringResource(R.string.studio_art_rays)
    "crystal.prisms" -> stringResource(R.string.studio_art_prisms)
    "crystal.slab" -> stringResource(R.string.studio_art_slab)
    "world.sky" -> stringResource(R.string.studio_art_sky)
    "world.stars" -> stringResource(R.string.studio_art_night_stars)
    "world.celestial" -> stringResource(R.string.studio_art_celestial)
    "world.clouds" -> stringResource(R.string.studio_art_clouds)
    "world.mountains" -> stringResource(R.string.studio_art_mountains)
    "world.lake" -> stringResource(R.string.studio_art_lake)
    "world.forest" -> stringResource(R.string.studio_art_forest)
    else -> id
}

@Composable
private fun paramLabel(name: String): String = when (name) {
    "density" -> stringResource(R.string.studio_param_density)
    "count" -> stringResource(R.string.studio_param_count)
    "layer" -> stringResource(R.string.studio_param_layer)
    "ridge" -> stringResource(R.string.studio_param_ridge)
    "waves" -> stringResource(R.string.studio_param_waves)
    "sheen" -> stringResource(R.string.studio_param_sheen)
    "lines" -> stringResource(R.string.studio_param_lines)
    "intensity" -> stringResource(R.string.studio_param_intensity)
    "height" -> stringResource(R.string.studio_param_height)
    "constellations" -> stringResource(R.string.studio_param_constellations)
    "ribbons" -> stringResource(R.string.studio_param_ribbons)
    "softness" -> stringResource(R.string.studio_param_softness)
    "rays" -> stringResource(R.string.studio_param_rays)
    "dispersion" -> stringResource(R.string.studio_param_dispersion)
    else -> name
}

@Composable
private fun AppEditor(controller: StudioController, layer: LayerSpec, c: LayerContent.App) {
    val apps by controller.studioHost.apps.collectAsState()
    val entry = remember(apps, c.packageName, c.activity) { apps.firstOrNull { it.packageName == c.packageName && (c.activity == null || it.activity == c.activity) } }
    var picking by rememberSaveable { mutableStateOf(false) }
    var label by remember(layer.id) { mutableStateOf(c.label.orEmpty()) }
    PanelSection(stringResource(R.string.studio_content)) {
        AuraListRow(
            entry?.label ?: c.label ?: c.packageName,
            subtitle = stringResource(R.string.studio_app_change),
            leading = entry?.let { e -> { AppIcon(e, 40.dp) } },
            onClick = { picking = true },
        )
        Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
            AuraTextField(
                label,
                { t ->
                    label = t.take(40)
                    controller.updateContent<LayerContent.App>(layer, "App label", "label") { it.copy(label = label.ifBlank { null }) }
                },
                placeholder = entry?.label ?: stringResource(R.string.studio_app_label_hint),
            )
        }
        ChoiceChips(
            stringResource(R.string.studio_app_style), AppTileStyle.entries, c.style,
            { stringResource(when (it) { AppTileStyle.Orb -> R.string.studio_app_orb; AppTileStyle.Card -> R.string.studio_app_card; AppTileStyle.Pill -> R.string.studio_app_pill; AppTileStyle.Glyph -> R.string.studio_app_glyph }) },
            { s -> controller.updateContent<LayerContent.App>(layer, "App style", "style") { it.copy(style = s) } },
        )
    }
    if (picking) {
        AppPickerSheet(controller, { picking = false }) { app ->
            label = ""
            controller.updateLayer(layer.id, "Change app") { l ->
                val old = l.content as? LayerContent.App ?: return@updateLayer l
                val oldName = old.label ?: old.packageName
                l.copy(
                    name = if (l.name.isBlank() || l.name == oldName) app.label else l.name,
                    content = old.copy(packageName = app.packageName, activity = app.activity, label = null),
                    interaction = if (l.interaction.tap is AuraAction.OpenApp || l.interaction.tap == null)
                        l.interaction.copy(tap = AuraAction.OpenApp(app.packageName, app.activity, app.userSerial.takeIf { !app.mainProfile }))
                    else l.interaction,
                )
            }
            controller.seal()
        }
    }
}

@Composable
private fun GroupEditor(controller: StudioController, layer: LayerSpec) {
    val draft by controller.draft.collectAsState()
    val members = remember(draft, layer.id) { controller.currentPage().layers.count { it.groupId == layer.id } }
    PanelSection(stringResource(R.string.studio_content)) {
        PanelNote(pluralStringResource(R.plurals.studio_group_members, members, members))
        Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
            AuraButton(stringResource(R.string.studio_ungroup), { controller.ungroupSelection() }, icon = AuraIcons.Split, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}

/** Lists the launchable apps to pick one, with a search field. */
@Composable
internal fun AppPickerSheet(controller: StudioController, onDismiss: () -> Unit, onPick: (AppEntry) -> Unit) {
    val apps by controller.studioHost.apps.collectAsState()
    var query by rememberSaveable { mutableStateOf("") }
    val shown = remember(apps, query) {
        apps.filter { query.isBlank() || it.label.contains(query.trim(), ignoreCase = true) }.sortedBy { it.label.lowercase() }
    }
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Text(stringResource(R.string.studio_pick_app), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp))
        Box(Modifier.padding(horizontal = 20.dp, vertical = 10.dp)) {
            AuraTextField(query, { query = it }, placeholder = stringResource(R.string.studio_search_apps), leadingIcon = AuraIcons.Search)
        }
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 460.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            items(shown, key = { "${it.packageName}/${it.activity}/${it.userSerial}" }) { app ->
                AuraListRow(app.label, leading = { AppIcon(app, 40.dp) }, onClick = { onPick(app); onDismiss() })
            }
        }
    }
}
