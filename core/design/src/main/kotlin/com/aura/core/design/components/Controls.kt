package com.aura.core.design.components

import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MotionCategory

enum class AuraButtonStyle { Primary, Tonal, Outline, Ghost, Danger }

/** Text button with Aura's lit fill; 48 dp minimum touch height. */
@Composable
fun AuraButton(
    text: String,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    icon: ImageVector? = null,
    style: AuraButtonStyle = AuraButtonStyle.Primary,
    enabled: Boolean = true,
    compact: Boolean = false,
) {
    val theme = Aura.theme
    val c = theme.colors
    val shape = theme.buttonShape
    val source = remember { MutableInteractionSource() }
    val accent = if (style == AuraButtonStyle.Danger) c.danger else c.primary
    val content = when (style) {
        AuraButtonStyle.Primary -> c.contentOn(c.primary)
        AuraButtonStyle.Danger -> c.contentOn(c.danger)
        AuraButtonStyle.Tonal, AuraButtonStyle.Outline, AuraButtonStyle.Ghost -> accent
    }
    val fill: Brush? = when (style) {
        AuraButtonStyle.Primary -> Brush.linearGradient(listOf(c.primary, androidx.compose.ui.graphics.lerp(c.primary, c.secondary, 0.55f)))
        AuraButtonStyle.Danger -> Brush.linearGradient(listOf(c.danger, androidx.compose.ui.graphics.lerp(c.danger, c.rose, 0.4f)))
        AuraButtonStyle.Tonal -> androidx.compose.ui.graphics.SolidColor(accent.copy(alpha = if (c.isDark) 0.18f else 0.12f))
        else -> null
    }
    var m = modifier
        .graphicsLayer { alpha = if (enabled) 1f else 0.45f }
        .heightIn(min = if (compact) 40.dp else 48.dp)
        .pressFeedback(source, PressFeedback.Scale, enabled)
    if (style == AuraButtonStyle.Primary || style == AuraButtonStyle.Danger) m = m.neonGlow(accent, shape, 14.dp, 0.45f * theme.lighting.glow, enabled)
    m = m.clip(shape)
    if (fill != null) m = m.background(fill)
    if (style == AuraButtonStyle.Outline) m = m.border(1.dp, accent.copy(alpha = 0.6f), shape)
    Row(
        m.clickable(source, null, enabled = enabled, role = Role.Button, onClick = onClick)
            .padding(horizontal = if (compact) 14.dp else 20.dp, vertical = if (compact) 8.dp else 12.dp),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) {
            Icon(icon, null, Modifier.size(20.dp), tint = content)
            Spacer(Modifier.width(8.dp))
        }
        Text(text, style = theme.typography.label.copy(color = content), maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** Icon-only button; always has an accessibility label. */
@Composable
fun AuraIconButton(
    icon: ImageVector,
    contentDescription: String?,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    tint: Color = Aura.colors.onSurface,
    background: Color? = null,
    size: Dp = 48.dp,
    iconSize: Dp = 24.dp,
    enabled: Boolean = true,
    glow: Boolean = false,
) {
    val source = remember { MutableInteractionSource() }
    var m = modifier.size(size).pressFeedback(source, PressFeedback.Scale, enabled)
    if (glow) m = m.neonGlow(tint, CircleShape, 12.dp, 0.5f)
    m = m.clip(CircleShape)
    if (background != null) m = m.background(background)
    Box(
        m.clickable(source, null, enabled = enabled, role = Role.Button, onClick = onClick)
            .semantics { if (contentDescription != null) this.contentDescription = contentDescription },
        contentAlignment = Alignment.Center,
    ) {
        Icon(icon, null, Modifier.size(iconSize).graphicsLayer { alpha = if (enabled) 1f else 0.4f }, tint = tint)
    }
}

/** Selectable pill. */
@Composable
fun AuraChip(
    label: String,
    selected: Boolean,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    icon: ImageVector? = null,
    accent: Color = Aura.colors.primary,
) {
    val theme = Aura.theme
    val c = theme.colors
    val bg by animateColorAsState(if (selected) accent.copy(alpha = if (c.isDark) 0.24f else 0.16f) else c.surface.copy(alpha = 0.55f), theme.motion.fade(), label = "chip")
    val fg = if (selected) accent else c.onSurface
    val source = remember { MutableInteractionSource() }
    Row(
        modifier
            .heightIn(min = 36.dp)
            .pressFeedback(source, PressFeedback.Scale)
            .clip(theme.chipShape)
            .background(bg)
            .border(1.dp, if (selected) accent.copy(alpha = 0.55f) else c.outline.copy(alpha = 0.35f), theme.chipShape)
            .selectable(selected, interactionSource = source, indication = null, role = Role.Tab, onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 7.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) { Icon(icon, null, Modifier.size(18.dp), tint = fg); Spacer(Modifier.width(6.dp)) }
        Text(label, style = theme.typography.label.copy(color = fg), maxLines = 1)
    }
}

/** Switch with a lit track. */
@Composable
fun AuraToggle(checked: Boolean, onCheckedChange: (Boolean) -> Unit, modifier: Modifier = Modifier, enabled: Boolean = true, contentDescription: String? = null) {
    val theme = Aura.theme
    val c = theme.colors
    val haptics = rememberHaptics()
    val pos by animateFloatAsState(if (checked) 1f else 0f, theme.motion.spring(MotionCategory.Feedback), label = "toggle")
    val track by animateColorAsState(if (checked) c.primary else c.outline.copy(alpha = 0.45f), theme.motion.fade(), label = "track")
    Box(
        modifier
            .size(52.dp, 32.dp)
            .graphicsLayer { alpha = if (enabled) 1f else 0.45f }
            .neonGlow(c.primary, CircleShape, 10.dp, 0.45f * pos, enabled = checked)
            .clip(CircleShape)
            .background(track)
            .toggleable(checked, enabled = enabled, role = Role.Switch) { haptics.perform(if (it) HapticKind.ToggleOn else HapticKind.ToggleOff); onCheckedChange(it) }
            .semantics { if (contentDescription != null) this.contentDescription = contentDescription },
    ) {
        Box(
            Modifier
                .padding(4.dp)
                .offset(x = 20.dp * pos)
                .size(24.dp)
                .clip(CircleShape)
                .background(if (checked) c.contentOn(c.primary) else Color.White),
        )
    }
}

/** Slider with a gradient-lit track; built on the platform slider for accessibility, keys and RTL. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AuraSlider(
    value: Float,
    onValueChange: (Float) -> Unit,
    modifier: Modifier = Modifier,
    valueRange: ClosedFloatingPointRange<Float> = 0f..1f,
    steps: Int = 0,
    enabled: Boolean = true,
    onValueChangeFinished: (() -> Unit)? = null,
) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    val state = remember(steps, valueRange) { SliderState(value.coerceIn(valueRange), steps, valueRange) }
    SideEffect { if (!state.isDragging && state.value != value) state.value = value.coerceIn(valueRange) }
    Slider(
        state = state, modifier = modifier, enabled = enabled,
        onValueChange = { state.value = it; onValueChange(it) }, onValueChangeFinished = onValueChangeFinished,
        interactionSource = source,
        thumb = {
            Box(
                Modifier.size(22.dp).neonGlow(c.primary, CircleShape, 10.dp, 0.55f).clip(CircleShape)
                    .background(Color.White).border(3.dp, c.primary, CircleShape),
            )
        },
        track = { st ->
            val fraction = st.coercedValueAsFraction
            Box(
                Modifier.fillMaxWidth().height(6.dp).drawBehind {
                    val r = CornerRadius(size.height / 2f)
                    drawRoundRect(c.outline.copy(alpha = 0.3f), cornerRadius = r)
                    val rtl = layoutDirection == androidx.compose.ui.unit.LayoutDirection.Rtl
                    val w = size.width * fraction
                    drawRoundRect(
                        Brush.horizontalGradient(listOf(c.cyan, c.primary, c.violet)),
                        topLeft = Offset(if (rtl) size.width - w else 0f, 0f),
                        size = androidx.compose.ui.geometry.Size(w, size.height), cornerRadius = r,
                    )
                },
            )
        },
    )
}

/** Segmented single choice with a sliding lit indicator. */
@Composable
fun AuraSegmented(options: List<String>, selected: Int, onSelect: (Int) -> Unit, modifier: Modifier = Modifier) {
    val theme = Aura.theme
    val c = theme.colors
    val haptics = rememberHaptics()
    BoxWithConstraints(
        modifier
            .height(48.dp)
            .clip(RoundedCornerShape(50))
            .background(c.surface.copy(alpha = if (c.isDark) 0.6f else 0.8f))
            .border(1.dp, c.outline.copy(alpha = 0.3f), RoundedCornerShape(50))
            .padding(4.dp),
    ) {
        val n = options.size.coerceAtLeast(1)
        val segW = maxWidth / n
        val x by animateDpAsState(segW * selected.coerceIn(0, n - 1), theme.motion.spring(MotionCategory.Feedback), label = "segment")
        Box(Modifier.offset(x = x).width(segW).fillMaxHeight().clip(RoundedCornerShape(50)).background(Brush.horizontalGradient(listOf(c.primary.copy(alpha = 0.9f), androidx.compose.ui.graphics.lerp(c.primary, c.secondary, 0.5f)))))
        Row(Modifier.fillMaxWidth().fillMaxHeight()) {
            options.forEachIndexed { i, label ->
                val on = i == selected
                Box(
                    Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(50))
                        .selectable(on, role = Role.Tab) { if (!on) { haptics.perform(HapticKind.Tick); onSelect(i) } },
                    contentAlignment = Alignment.Center,
                ) {
                    Text(label, style = theme.typography.label.copy(color = if (on) c.contentOn(c.primary) else c.onSurface), maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = 6.dp))
                }
            }
        }
    }
}

/** Small count badge. */
@Composable
fun AuraBadge(count: Int, modifier: Modifier = Modifier, color: Color = Aura.colors.rose) {
    if (count <= 0) return
    val c = Aura.colors
    Box(
        modifier.heightIn(min = 18.dp).widthIn(min = 18.dp).clip(CircleShape).background(color).padding(horizontal = 5.dp),
        contentAlignment = Alignment.Center,
    ) { Text(if (count > 99) "99+" else count.toString(), style = Aura.typography.caption.copy(color = c.contentOn(color))) }
}

/** Status label such as "Granted", "Needs Shizuku", "Unavailable". */
@Composable
fun StatusPill(text: String, color: Color, modifier: Modifier = Modifier, icon: ImageVector? = null) {
    Row(
        modifier.clip(CircleShape).background(color.copy(alpha = 0.16f)).border(1.dp, color.copy(alpha = 0.4f), CircleShape).padding(horizontal = 10.dp, vertical = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) { Icon(icon, null, Modifier.size(14.dp), tint = color); Spacer(Modifier.width(4.dp)) }
        Text(text, style = Aura.typography.caption.copy(color = color), maxLines = 1)
    }
}

/** Long-press aware clickable for rows and tiles. */
@OptIn(ExperimentalFoundationApi::class)
fun Modifier.auraClickable(source: MutableInteractionSource, onClick: () -> Unit, onLongClick: (() -> Unit)? = null, enabled: Boolean = true, role: Role = Role.Button): Modifier =
    combinedClickable(interactionSource = source, indication = null, enabled = enabled, role = role, onClick = onClick, onLongClick = onLongClick)
