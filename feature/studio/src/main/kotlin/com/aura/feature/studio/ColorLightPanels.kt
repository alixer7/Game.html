package com.aura.feature.studio

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.color.ArgbColor
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerLighting
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.theme.AmbientLight
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.LightingSpec
import com.aura.core.model.theme.ModePreference
import com.aura.core.model.theme.NeonRole
import com.aura.core.model.theme.NeonSet
import com.aura.core.model.theme.Palette
import com.aura.core.model.theme.ThemeMode
import kotlin.math.roundToInt

private fun NeonRole.colorRole(): ColorRole = when (this) {
    NeonRole.Cyan -> ColorRole.Cyan
    NeonRole.Blue -> ColorRole.Blue
    NeonRole.Violet -> ColorRole.Violet
    NeonRole.Emerald -> ColorRole.Emerald
    NeonRole.Rose -> ColorRole.Rose
    NeonRole.Warm -> ColorRole.Warm
}

private fun NeonSet.with(role: NeonRole, c: ArgbColor): NeonSet = when (role) {
    NeonRole.Cyan -> copy(cyan = c)
    NeonRole.Blue -> copy(blue = c)
    NeonRole.Violet -> copy(violet = c)
    NeonRole.Emerald -> copy(emerald = c)
    NeonRole.Rose -> copy(rose = c)
    NeonRole.Warm -> copy(warm = c)
}

/**
 * Colour Studio: light and dark palettes (structural colours, the neon set and which neon is the
 * accent), the appearance mode, readability checks, palettes from the built-in themes and the
 * page's background gradient.
 */
@Composable
internal fun ColorPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val systemDark = isSystemInDarkTheme()
    var editDark by rememberSaveable { mutableStateOf(draft.resolveMode(systemDark) == ThemeMode.Dark) }
    val palette = if (editDark) draft.dark else draft.light
    val which = if (editDark) "dark" else "light"
    fun setPalette(label: String, key: String, change: (Palette) -> Palette) {
        controller.editTheme(label, "palette.$which.$key") { t -> if (editDark) t.copy(dark = change(t.dark)) else t.copy(light = change(t.light)) }
    }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        SegmentedChoice(
            stringResource(R.string.studio_mode), ModePreference.entries, draft.mode,
            { stringResource(when (it) { ModePreference.System -> R.string.studio_mode_system; ModePreference.Light -> R.string.studio_mode_light; ModePreference.Dark -> R.string.studio_mode_dark }) },
        ) { m -> controller.editTheme("Appearance mode") { it.copy(mode = m) } }
        SegmentedChoice(
            stringResource(R.string.studio_editing_palette), listOf(false, true), editDark,
            { stringResource(if (it) R.string.studio_palette_dark else R.string.studio_palette_light) },
        ) { editDark = it }
        PanelSection(stringResource(R.string.studio_accents)) {
            NeonRoleRow(stringResource(R.string.studio_role_primary), palette.primary, palette) { r -> setPalette("Accent", "primary") { it.copy(primary = r) } }
            NeonRoleRow(stringResource(R.string.studio_role_secondary), palette.secondary, palette) { r -> setPalette("Accent", "secondary") { it.copy(secondary = r) } }
            NeonRoleRow(stringResource(R.string.studio_role_tertiary), palette.tertiary, palette) { r -> setPalette("Accent", "tertiary") { it.copy(tertiary = r) } }
        }
        PanelSection(stringResource(R.string.studio_neon_colors)) {
            PanelNote(stringResource(R.string.studio_neon_note))
            NeonRole.entries.forEach { role ->
                ArgbRow(colorRoleLabel(role.colorRole()), palette.neon[role], { c -> setPalette("Neon colour", "neon.$role") { it.copy(neon = it.neon.with(role, c)) } }, onDone = controller::seal)
            }
        }
        PanelSection(stringResource(R.string.studio_base_colors)) {
            ArgbRow(colorRoleLabel(ColorRole.Background), palette.background, { c -> setPalette("Background colour", "background") { it.copy(background = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.BackgroundAlt), palette.backgroundAlt, { c -> setPalette("Background colour", "backgroundAlt") { it.copy(backgroundAlt = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.Surface), palette.surface, { c -> setPalette("Surface colour", "surface") { it.copy(surface = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.SurfaceElevated), palette.surfaceElevated, { c -> setPalette("Surface colour", "surfaceElevated") { it.copy(surfaceElevated = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.OnBackground), palette.onBackground, { c -> setPalette("Text colour", "onBackground") { it.copy(onBackground = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.OnSurface), palette.onSurface, { c -> setPalette("Text colour", "onSurface") { it.copy(onSurface = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.OnSurfaceMuted), palette.onSurfaceMuted, { c -> setPalette("Text colour", "onSurfaceMuted") { it.copy(onSurfaceMuted = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.Outline), palette.outline, { c -> setPalette("Outline colour", "outline") { it.copy(outline = c) } }, onDone = controller::seal)
        }
        PanelSection(stringResource(R.string.studio_status_colors)) {
            ArgbRow(colorRoleLabel(ColorRole.Success), palette.success, { c -> setPalette("Status colour", "success") { it.copy(success = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.Warning), palette.warning, { c -> setPalette("Status colour", "warning") { it.copy(warning = c) } }, onDone = controller::seal)
            ArgbRow(colorRoleLabel(ColorRole.Danger), palette.danger, { c -> setPalette("Status colour", "danger") { it.copy(danger = c) } }, onDone = controller::seal)
        }
        PanelSection(stringResource(R.string.studio_readability)) {
            ContrastLine(stringResource(R.string.studio_contrast_text_background), palette.onBackground, palette.background)
            ContrastLine(stringResource(R.string.studio_contrast_text_surface), palette.onSurface, palette.surface)
            ContrastLine(stringResource(R.string.studio_contrast_muted_surface), palette.onSurfaceMuted, palette.surface)
            ContrastLine(stringResource(R.string.studio_contrast_accent_background), palette.raw(ColorRole.Primary), palette.background)
        }
        PanelSection(stringResource(R.string.studio_palette_from)) {
            PanelNote(stringResource(R.string.studio_palette_from_note))
            ChoiceChips(null, BuiltInThemes.all(), null, { it.name }, { src -> controller.editTheme("Colours from ${src.name}") { it.copy(light = src.light, dark = src.dark) } })
        }
        val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
        val gradientLayer = page.drawOrder().firstOrNull { it.frame.coversPage && it.content is LayerContent.Gradient }
        if (gradientLayer != null) {
            val g = (gradientLayer.content as LayerContent.Gradient).gradient
            Text(
                stringResource(R.string.studio_background_gradient), Modifier.padding(start = 20.dp, top = 12.dp),
                style = Aura.typography.label, color = Aura.colors.primary,
            )
            GradientEditor(controller, draft.activePalette(), g) { label, key, next ->
                controller.updateContent<LayerContent.Gradient>(gradientLayer, label, key) { it.copy(gradient = next) }
            }
        }
        Spacer(Modifier.height(24.dp))
    }
}

/** Picks which neon colour fills an accent slot. */
@Composable
private fun NeonRoleRow(title: String, selected: NeonRole, palette: Palette, onSelect: (NeonRole) -> Unit) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(title, style = Aura.typography.body, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            NeonRole.entries.forEach { role ->
                Swatch(Color(palette.neon[role].argb), selected = role == selected, size = 30, description = colorRoleLabel(role.colorRole()), onClick = { onSelect(role) })
            }
        }
    }
}

/**
 * Lighting Studio: neon glow, colour intensity, edge light, reflections, shadows, light bleed,
 * the key-light direction, ambient lights, time-of-day lighting (with a preview of any hour) and
 * the selected layer's own lighting.
 */
@Composable
internal fun LightingPanel(controller: StudioController, dayPhase: Float?, onDayPhase: (Float?) -> Unit) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val l = draft.lighting
    val palette = draft.activePalette()
    fun set(label: String, key: String, change: (LightingSpec) -> LightingSpec) = controller.editTheme(label, "lighting.$key") { it.copy(lighting = change(it.lighting)) }
    val layer = remember(draft, pageId, selection) { selection.singleOrNull()?.let { StudioController.pageOf(draft, pageId).layer(it) } }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        if (layer != null) LayerLightingEditor(controller, palette, layer)
        PanelSection(stringResource(R.string.studio_neon_light)) {
            StudioSlider(controller, stringResource(R.string.studio_glow), l.glow, { v -> set("Glow", "glow") { it.copy(glow = v) } }, 0f..2f)
            StudioSlider(controller, stringResource(R.string.studio_saturation_neon), l.saturation, { v -> set("Saturation", "saturation") { it.copy(saturation = v) } }, 0f..2f)
            StudioSlider(controller, stringResource(R.string.studio_brightness_neon), l.brightness, { v -> set("Brightness", "brightness") { it.copy(brightness = v) } }, 0.5f..1.5f)
        }
        PanelSection(stringResource(R.string.studio_surface_light)) {
            StudioSlider(controller, stringResource(R.string.studio_edge_light), l.edgeLight, { v -> set("Edge light", "edge") { it.copy(edgeLight = v) } }, 0f..2f)
            StudioSlider(controller, stringResource(R.string.studio_reflection), l.reflection, { v -> set("Reflections", "reflection") { it.copy(reflection = v) } })
            StudioSlider(controller, stringResource(R.string.studio_shadow), l.shadow, { v -> set("Shadows", "shadow") { it.copy(shadow = v) } })
            StudioSlider(controller, stringResource(R.string.studio_bleed), l.bleed, { v -> set("Light bleed", "bleed") { it.copy(bleed = v) } })
            StudioSlider(controller, stringResource(R.string.studio_light_angle), l.lightAngle, { v -> set("Light direction", "angle") { it.copy(lightAngle = v) } }, -180f..180f, { "${it.roundToInt()}°" })
        }
        PanelSection(stringResource(R.string.studio_ambient)) {
            StudioSlider(controller, stringResource(R.string.studio_ambient_strength), l.ambient, { v -> set("Ambient light", "ambient") { it.copy(ambient = v) } }, 0f..2f)
            l.ambientLights.forEachIndexed { i, a ->
                AmbientLightEditor(controller, palette, i, a,
                    onChange = { next -> set("Ambient light", "ambient$i") { it.copy(ambientLights = it.ambientLights.mapIndexed { j, x -> if (j == i) next else x }) } },
                    onRemove = { set("Remove light", "ambient.remove") { it.copy(ambientLights = it.ambientLights.filterIndexed { j, _ -> j != i }) }; controller.seal() },
                )
            }
            if (l.ambientLights.size < 6) {
                Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
                    AuraButton(stringResource(R.string.studio_ambient_add), {
                        val roles = listOf(ColorRole.Primary, ColorRole.Secondary, ColorRole.Tertiary, ColorRole.Emerald, ColorRole.Blue, ColorRole.Warm)
                        val n = l.ambientLights.size
                        set("Add light", "ambient.add") { it.copy(ambientLights = it.ambientLights + AmbientLight(ColorRef.of(roles[n % roles.size], 0.5f), x = if (n % 2 == 0) 0.2f else 0.8f, y = 0.3f + 0.4f * (n % 3))) }
                        controller.seal()
                    }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
                }
            }
        }
        PanelSection(stringResource(R.string.studio_time_of_day)) {
            ToggleRow(stringResource(R.string.studio_time_of_day_follow), l.timeOfDay, { v -> set("Time of day", "timeOfDay") { it.copy(timeOfDay = v) } }, subtitle = stringResource(R.string.studio_time_of_day_note))
            DayPhaseScrubber(controller, dayPhase, onDayPhase)
        }
        Spacer(Modifier.height(24.dp))
    }
}

/** Previews the canvas at any hour (it does not change the theme); "Now" follows the clock again. */
@Composable
internal fun DayPhaseScrubber(controller: StudioController, dayPhase: Float?, onDayPhase: (Float?) -> Unit) {
    val shown = dayPhase ?: currentDayPhase()
    StudioSlider(
        controller, stringResource(R.string.studio_preview_hour), shown, { onDayPhase(it) }, 0f..0.999f,
        { val minutes = (it * 24 * 60).roundToInt(); "%02d:%02d".format(minutes / 60 % 24, minutes % 60) },
    )
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(
            stringResource(if (dayPhase == null) R.string.studio_preview_hour_live else R.string.studio_preview_hour_fixed),
            Modifier.weight(1f), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted,
        )
        if (dayPhase != null) AuraButton(stringResource(R.string.studio_now), { onDayPhase(null) }, style = AuraButtonStyle.Ghost, compact = true)
    }
}

private fun currentDayPhase(): Float {
    val c = java.util.Calendar.getInstance()
    return (c.get(java.util.Calendar.HOUR_OF_DAY) * 60 + c.get(java.util.Calendar.MINUTE)) / (24f * 60f)
}

@Composable
private fun AmbientLightEditor(controller: StudioController, palette: Palette, index: Int, a: AmbientLight, onChange: (AmbientLight) -> Unit, onRemove: () -> Unit) {
    val context = LocalContext.current
    Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(stringResource(R.string.studio_ambient_light, index + 1), Modifier.weight(1f), style = Aura.typography.label, color = Aura.colors.primary)
        AuraIconButton(AuraIcons.Trash, stringResource(R.string.studio_remove), onRemove, size = 40.dp, iconSize = 18.dp)
    }
    ColorRefRow(stringResource(R.string.studio_color), a.color, palette, { onChange(a.copy(color = it)) }, onDone = controller::seal)
    StudioSlider(controller, stringResource(R.string.studio_x), a.x, { onChange(a.copy(x = it)) }, -0.2f..1.2f)
    StudioSlider(controller, stringResource(R.string.studio_y), a.y, { onChange(a.copy(y = it)) }, -0.2f..2.4f)
    StudioSlider(controller, stringResource(R.string.studio_gradient_radius), a.radius, { onChange(a.copy(radius = it)) }, 0.1f..1.5f)
    StudioSlider(controller, stringResource(R.string.studio_light_intensity), a.intensity, { onChange(a.copy(intensity = it)) })
    StudioSlider(controller, stringResource(R.string.studio_drift), a.drift, { onChange(a.copy(drift = it)) }, 0f..0.15f)
    StudioSlider(controller, stringResource(R.string.studio_period), a.periodSec, { onChange(a.copy(periodSec = it)) }, 4f..40f, { context.getString(R.string.studio_seconds, it.roundToInt()) })
}

/** A layer's own lighting: glow and edge light can follow the theme or be forced on or off. */
@Composable
private fun LayerLightingEditor(controller: StudioController, palette: Palette, layer: LayerSpec) {
    val ll = layer.lighting
    fun set(label: String, key: String, change: (LayerLighting) -> LayerLighting) =
        controller.updateLayer(layer.id, label, "lighting.$key:${layer.id}") { it.copy(lighting = change(it.lighting)) }
    PanelSection(stringResource(R.string.studio_layer_lighting, layerTitle(layer))) {
        TriStateChoice(stringResource(R.string.studio_glow), ll.glow) { v -> set("Layer glow", "glow") { it.copy(glow = v) } }
        if (ll.glow != false) {
            ToggleRow(
                stringResource(R.string.studio_own_glow_color), ll.glowColor != null,
                { on -> set("Glow colour", "glowColor.on") { it.copy(glowColor = if (on) ColorRef.Secondary else null) } },
            )
            ll.glowColor?.let { c -> ColorRefRow(stringResource(R.string.studio_glow_color), c, palette, { ref -> set("Glow colour", "glowColor") { it.copy(glowColor = ref) } }, onDone = controller::seal) }
            StudioSlider(controller, stringResource(R.string.studio_glow_intensity), ll.glowIntensity, { v -> set("Glow intensity", "glowIntensity") { it.copy(glowIntensity = v) } }, 0f..2f)
        }
        TriStateChoice(stringResource(R.string.studio_edge_light), ll.edgeLight) { v -> set("Layer edge light", "edge") { it.copy(edgeLight = v) } }
        ToggleRow(stringResource(R.string.studio_cast_shadow), ll.castShadow, { v -> set("Shadow", "shadow") { it.copy(castShadow = v) } })
    }
}

/** Follow the theme (null), on or off. */
@Composable
internal fun TriStateChoice(title: String, value: Boolean?, onChange: (Boolean?) -> Unit) {
    SegmentedChoice(
        title, listOf<Boolean?>(null, true, false), value,
        { stringResource(when (it) { null -> R.string.studio_follow_theme; true -> R.string.studio_on; false -> R.string.studio_off }) },
        onChange,
    )
}
