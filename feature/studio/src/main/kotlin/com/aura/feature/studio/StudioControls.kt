package com.aura.feature.studio

import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.components.SliderRow
import com.aura.core.design.theme.Aura
import com.aura.core.model.color.ArgbColor
import com.aura.core.model.color.ColorMath
import com.aura.core.model.color.Hsl
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.Palette
import kotlin.math.roundToInt

/** A titled group of controls inside a Studio panel. */
@Composable
internal fun PanelSection(title: String, modifier: Modifier = Modifier, action: (@Composable () -> Unit)? = null, content: @Composable () -> Unit) {
    Column(modifier.fillMaxWidth()) {
        SectionHeader(title, action = action)
        content()
    }
}

/** A short explanation under a section. */
@Composable
internal fun PanelNote(text: String, modifier: Modifier = Modifier) {
    Text(
        text, modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 4.dp),
        style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted,
    )
}

/**
 * A slider whose whole drag becomes one undo step: every value goes through [onChange] with the
 * same merge key, and the gesture end seals the step.
 */
@Composable
internal fun StudioSlider(
    controller: StudioController,
    title: String,
    value: Float,
    onChange: (Float) -> Unit,
    range: ClosedFloatingPointRange<Float> = 0f..1f,
    label: (Float) -> String = { "${(it * 100).roundToInt()}%" },
    steps: Int = 0,
    enabled: Boolean = true,
) {
    SliderRow(
        title, value.coerceIn(range), onChange, valueRange = range, steps = steps, valueLabel = label,
        onValueChangeFinished = { controller.seal() }, enabled = enabled,
    )
}

/** Chips for picking one of a few options. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun <T> ChoiceChips(title: String?, options: List<T>, selected: T?, label: @Composable (T) -> String, onSelect: (T) -> Unit, modifier: Modifier = Modifier) {
    Column(modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp)) {
        if (title != null) Text(title, style = Aura.typography.label, color = Aura.colors.onSurface, modifier = Modifier.padding(bottom = 6.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            options.forEach { o -> AuraChip(label(o), selected = o == selected, onClick = { onSelect(o) }) }
        }
    }
}

/** Two to four options side by side. */
@Composable
internal fun <T> SegmentedChoice(title: String, options: List<T>, selected: T, label: @Composable (T) -> String, onSelect: (T) -> Unit) {
    Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp)) {
        Text(title, style = Aura.typography.label, color = Aura.colors.onSurface, modifier = Modifier.padding(bottom = 6.dp))
        AuraSegmented(options.map { label(it) }, options.indexOf(selected).coerceAtLeast(0), { onSelect(options[it]) })
    }
}

@Composable
internal fun Swatch(color: Color, modifier: Modifier = Modifier, selected: Boolean = false, size: Int = 32, onClick: (() -> Unit)? = null, description: String? = null) {
    val ring = if (selected) Aura.colors.primary else Aura.colors.outline
    Box(
        modifier
            .size(size.dp)
            .clip(CircleShape)
            .background(Brush.linearGradient(listOf(Color(0xFFCCCCCC), Color(0xFFFFFFFF))))
            .background(color)
            .border(if (selected) 3.dp else 1.dp, ring, CircleShape)
            .then(if (onClick != null) Modifier.clickable(onClick = onClick).semantics { role = Role.Button } else Modifier)
            .then(if (description != null) Modifier.semantics { contentDescription = description } else Modifier),
    )
}

/** A row showing a colour that opens [ColorRefSheet] to change it. */
@Composable
internal fun ColorRefRow(title: String, value: ColorRef, palette: Palette, onChange: (ColorRef) -> Unit, onDone: () -> Unit = {}, allowAlpha: Boolean = true) {
    var open by rememberSaveable { mutableStateOf(false) }
    val resolved = Color(palette.resolve(value).argb)
    Row(
        Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable { open = true }.padding(horizontal = 20.dp, vertical = 6.dp)
            .semantics { stateDescription = colorRefLabelPlain(value) },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Aura.typography.body, color = Aura.colors.onSurface)
            Text(colorRefLabel(value), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        Swatch(resolved)
    }
    if (open) ColorRefSheet(value, palette, allowAlpha, onChange, onDismiss = { open = false; onDone() })
}

/** A row showing a fixed colour (palette editing) that opens [ArgbSheet]. */
@Composable
internal fun ArgbRow(title: String, value: ArgbColor, onChange: (ArgbColor) -> Unit, onDone: () -> Unit = {}, subtitle: String? = null) {
    var open by rememberSaveable { mutableStateOf(false) }
    Row(
        Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable { open = true }.padding(horizontal = 20.dp, vertical = 6.dp)
            .semantics { stateDescription = value.toHex() },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Aura.typography.body, color = Aura.colors.onSurface)
            Text(subtitle ?: value.toHex(), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
        }
        Swatch(Color(value.argb))
    }
    if (open) ArgbSheet(title, value, onChange, onDismiss = { open = false; onDone() })
}

private val ThemeRoles = listOf(
    ColorRole.Primary, ColorRole.Secondary, ColorRole.Tertiary,
    ColorRole.Cyan, ColorRole.Blue, ColorRole.Violet, ColorRole.Emerald, ColorRole.Rose, ColorRole.Warm,
    ColorRole.Background, ColorRole.BackgroundAlt, ColorRole.Surface, ColorRole.SurfaceElevated,
    ColorRole.OnBackground, ColorRole.OnSurface, ColorRole.OnSurfaceMuted, ColorRole.Outline,
    ColorRole.Success, ColorRole.Warning, ColorRole.Danger,
)

@Composable
internal fun colorRoleLabel(role: ColorRole): String = stringResource(
    when (role) {
        ColorRole.Background -> R.string.studio_role_background
        ColorRole.BackgroundAlt -> R.string.studio_role_background_alt
        ColorRole.Surface -> R.string.studio_role_surface
        ColorRole.SurfaceElevated -> R.string.studio_role_surface_elevated
        ColorRole.OnBackground -> R.string.studio_role_on_background
        ColorRole.OnSurface -> R.string.studio_role_on_surface
        ColorRole.OnSurfaceMuted -> R.string.studio_role_on_surface_muted
        ColorRole.Outline -> R.string.studio_role_outline
        ColorRole.Primary -> R.string.studio_role_primary
        ColorRole.Secondary -> R.string.studio_role_secondary
        ColorRole.Tertiary -> R.string.studio_role_tertiary
        ColorRole.Cyan -> R.string.studio_role_cyan
        ColorRole.Blue -> R.string.studio_role_blue
        ColorRole.Violet -> R.string.studio_role_violet
        ColorRole.Emerald -> R.string.studio_role_emerald
        ColorRole.Rose -> R.string.studio_role_rose
        ColorRole.Warm -> R.string.studio_role_warm
        ColorRole.Success -> R.string.studio_role_success
        ColorRole.Warning -> R.string.studio_role_warning
        ColorRole.Danger -> R.string.studio_role_danger
    },
)

@Composable
internal fun colorRefLabel(ref: ColorRef): String {
    val base = ref.role?.let { colorRoleLabel(it) } ?: (ref.fixed?.toHex() ?: "")
    return if (ref.alpha < 0.999f) "$base · ${(ref.alpha * 100).roundToInt()}%" else base
}

private fun colorRefLabelPlain(ref: ColorRef): String = ref.encode()

/** Picks a theme colour (which follows the palette, light and dark) or a fixed colour, plus opacity. */
@Composable
internal fun ColorRefSheet(value: ColorRef, palette: Palette, allowAlpha: Boolean, onChange: (ColorRef) -> Unit, onDismiss: () -> Unit) {
    var current by remember { mutableStateOf(value) }
    var custom by rememberSaveable { mutableStateOf(value.role == null) }
    fun set(next: ColorRef) { current = next; onChange(next) }
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Text(stringResource(R.string.studio_color), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp))
        Box(Modifier.padding(horizontal = 20.dp, vertical = 10.dp)) {
            AuraSegmented(listOf(stringResource(R.string.studio_color_theme), stringResource(R.string.studio_color_custom)), if (custom) 1 else 0, { custom = it == 1 })
        }
        if (!custom) {
            PanelNote(stringResource(R.string.studio_color_theme_note))
            @OptIn(ExperimentalLayoutApi::class)
            FlowRow(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                ThemeRoles.forEach { role ->
                    val label = colorRoleLabel(role)
                    Column(Modifier.width(64.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                        Swatch(Color(palette.resolve(ColorRef.of(role)).argb), selected = current.role == role, size = 40, description = label,
                            onClick = { set(ColorRef.of(role, current.alpha)) })
                        Text(label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
        } else {
            val base = current.fixed ?: ArgbColor(palette.resolve(current).argb).withAlpha(1f)
            HslEditor(base) { set(ColorRef(fixed = it.withAlpha(1f), alpha = current.alpha)) }
        }
        if (allowAlpha) {
            SliderRow(stringResource(R.string.studio_opacity), current.alpha, { set(current.copy(alpha = it)) })
        }
        Box(Modifier.fillMaxWidth().padding(20.dp), contentAlignment = Alignment.CenterEnd) {
            AuraButton(stringResource(R.string.studio_done), onDismiss, style = AuraButtonStyle.Tonal)
        }
    }
}

/** Edits a fixed colour: hue, saturation, lightness and a hex code. */
@Composable
internal fun ArgbSheet(title: String, value: ArgbColor, onChange: (ArgbColor) -> Unit, onDismiss: () -> Unit) {
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Text(title, style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp))
        HslEditor(value, onChange)
        Box(Modifier.fillMaxWidth().padding(20.dp), contentAlignment = Alignment.CenterEnd) {
            AuraButton(stringResource(R.string.studio_done), onDismiss, style = AuraButtonStyle.Tonal)
        }
    }
}

@Composable
private fun HslEditor(value: ArgbColor, onChange: (ArgbColor) -> Unit) {
    var hsl by remember { mutableStateOf(value.toHsl()) }
    var hex by remember { mutableStateOf(value.toHex().removePrefix("#FF")) }
    fun push(next: Hsl) {
        hsl = next
        val c = next.toArgb()
        hex = c.toHex().removePrefix("#FF")
        onChange(c)
    }
    val preview = Color(hsl.toArgb().argb)
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(56.dp).clip(RoundedCornerShape(18.dp)).background(preview).border(1.dp, Aura.colors.outline, RoundedCornerShape(18.dp)))
        Box(Modifier.weight(1f).padding(start = 14.dp)) {
            AuraTextField(hex, { t ->
                hex = t.take(8)
                ArgbColor.parseOrNull("#" + t.trim().removePrefix("#"))?.let { c -> hsl = c.toHsl(); onChange(c.withAlpha(1f)) }
            }, placeholder = "RRGGBB")
        }
    }
    SliderRow(stringResource(R.string.studio_hue), hsl.h, { push(hsl.copy(h = it)) }, valueRange = 0f..360f, valueLabel = { "${it.roundToInt()}°" })
    SliderRow(stringResource(R.string.studio_saturation), hsl.s, { push(hsl.copy(s = it)) })
    SliderRow(stringResource(R.string.studio_lightness), hsl.l, { push(hsl.copy(l = it)) })
    @OptIn(ExperimentalLayoutApi::class)
    FlowRow(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        listOf(0xFF22E4F0, 0xFF3A6BFF, 0xFF9B5CFF, 0xFF2FE0A2, 0xFFFF4FA3, 0xFFFFB347, 0xFFFFFFFF, 0xFFF4F1FA, 0xFF101018, 0xFF000000).forEach { hexValue ->
            val c = ArgbColor(hexValue.toInt())
            Swatch(Color(c.argb), size = 30, description = c.toHex(), onClick = { push(c.toHsl()) })
        }
    }
}

/** Contrast between two colours as WCAG describes it, with a short verdict. */
@Composable
internal fun ContrastLine(label: String, fg: ArgbColor, bg: ArgbColor) {
    val ratio = ColorMath.contrastRatio(fg, bg)
    val verdict = when {
        ratio >= 7f -> stringResource(R.string.studio_contrast_great)
        ratio >= 4.5f -> stringResource(R.string.studio_contrast_good)
        ratio >= 3f -> stringResource(R.string.studio_contrast_large)
        else -> stringResource(R.string.studio_contrast_poor)
    }
    val color = if (ratio < 3f) Aura.colors.danger else if (ratio < 4.5f) Aura.colors.warning else Aura.colors.onSurfaceMuted
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(28.dp).clip(RoundedCornerShape(8.dp)).background(Color(bg.argb)).border(1.dp, Aura.colors.outline, RoundedCornerShape(8.dp)), contentAlignment = Alignment.Center) {
            Text("Aa", style = Aura.typography.caption, color = Color(fg.argb))
        }
        Text(label, Modifier.weight(1f).padding(start = 12.dp), style = Aura.typography.body, color = Aura.colors.onSurface)
        Text("%.1f:1 · %s".format(ratio, verdict), style = Aura.typography.caption, color = color)
    }
}
