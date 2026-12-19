package com.aura.core.design.components

import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.absoluteOffset
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.remember
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.onPlaced
import androidx.compose.ui.layout.positionInParent
import kotlin.math.roundToInt
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.R
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.AmbientLights
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MotionCategory

/** The theme's base: background gradient plus its drifting ambient lights. */
@Composable
fun AuraBackground(modifier: Modifier = Modifier, lights: Boolean = true, content: @Composable BoxScope.() -> Unit = {}) {
    val theme = Aura.theme
    val c = theme.colors
    Box(modifier.drawBehind { drawRect(Brush.verticalGradient(listOf(c.background, c.backgroundAlt))) }) {
        if (lights && theme.spec.lighting.ambientLights.isNotEmpty()) AmbientLights(theme.spec.lighting.ambientLights, Modifier.fillMaxSize())
        content()
    }
}

/** Title row with optional back button and actions; pads for the status bar. */
@Composable
fun AuraTopBar(
    title: String,
    modifier: Modifier = Modifier,
    subtitle: String? = null,
    onBack: (() -> Unit)? = null,
    insets: Boolean = true,
    actions: @Composable RowScope.() -> Unit = {},
) {
    val theme = Aura.theme
    Row(
        modifier.fillMaxWidth().then(if (insets) Modifier.windowInsetsPadding(WindowInsets.statusBars) else Modifier)
            .heightIn(min = 64.dp).padding(horizontal = if (onBack != null) 4.dp else 20.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (onBack != null) {
            AuraIconButton(AuraIcons.Back, stringResource(R.string.aura_back), onBack)
            Spacer(Modifier.width(4.dp))
        }
        Column(Modifier.weight(1f)) {
            Text(title, style = theme.typography.headline, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
            if (subtitle != null) Text(subtitle, style = theme.typography.bodySmall.copy(color = theme.colors.onSurfaceMuted), maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        Row(verticalAlignment = Alignment.CenterVertically, content = actions)
    }
}

/** Standard screen frame for Aura's integrated apps and settings pages. */
@Composable
fun AuraScreen(
    title: String,
    modifier: Modifier = Modifier,
    subtitle: String? = null,
    onBack: (() -> Unit)? = null,
    actions: @Composable RowScope.() -> Unit = {},
    background: Boolean = true,
    content: @Composable ColumnScope.() -> Unit,
) {
    val body: @Composable () -> Unit = {
        Column(Modifier.fillMaxSize()) {
            AuraTopBar(title, subtitle = subtitle, onBack = onBack, actions = actions)
            content()
        }
    }
    if (background) AuraBackground(modifier.fillMaxSize()) { body() } else Box(modifier.fillMaxSize()) { body() }
}

@Composable
fun SectionHeader(text: String, modifier: Modifier = Modifier, action: (@Composable () -> Unit)? = null) {
    val theme = Aura.theme
    Row(modifier.fillMaxWidth().padding(start = 20.dp, end = 12.dp, top = 18.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(text, style = theme.typography.label.copy(color = theme.colors.primary), modifier = Modifier.weight(1f).semantics { heading() })
        action?.invoke()
    }
}

/** List row used across Files, Phone, Messages, Settings and the Task Manager. */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun AuraListRow(
    title: String,
    modifier: Modifier = Modifier,
    subtitle: String? = null,
    overline: String? = null,
    leading: (@Composable () -> Unit)? = null,
    trailing: (@Composable () -> Unit)? = null,
    onClick: (() -> Unit)? = null,
    onLongClick: (() -> Unit)? = null,
    selected: Boolean = false,
    enabled: Boolean = true,
    maxSubtitleLines: Int = 1,
    maxTitleLines: Int = 1,
) {
    val theme = Aura.theme
    val c = theme.colors
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    var m = modifier.fillMaxWidth().heightIn(min = if (subtitle != null) 64.dp else 52.dp)
    if (onClick != null || onLongClick != null) {
        m = m.pressFeedback(source, PressFeedback.Ripple, enabled).auraClickable(source, { onClick?.invoke() }, onLongClick?.let { lc -> { haptics.perform(HapticKind.LongPress); lc() } }, enabled)
    }
    if (selected) m = m.background(c.primary.copy(alpha = if (c.isDark) 0.16f else 0.1f))
    Row(m.padding(horizontal = 20.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        if (leading != null) { Box(Modifier.size(44.dp), contentAlignment = Alignment.Center) { leading() }; Spacer(Modifier.width(14.dp)) }
        Column(Modifier.weight(1f)) {
            if (overline != null) Text(overline, style = theme.typography.caption.copy(color = c.primary), maxLines = 1)
            Text(title, style = theme.typography.title.copy(color = if (enabled) c.onSurface else c.onSurfaceMuted), maxLines = maxTitleLines, overflow = TextOverflow.Ellipsis)
            if (subtitle != null) Text(subtitle, style = theme.typography.bodySmall.copy(color = c.onSurfaceMuted), maxLines = maxSubtitleLines, overflow = TextOverflow.Ellipsis)
        }
        if (trailing != null) { Spacer(Modifier.width(10.dp)); trailing() }
    }
}

/** Round icon badge for list rows. */
@Composable
fun IconBadge(icon: ImageVector, color: Color, modifier: Modifier = Modifier, size: androidx.compose.ui.unit.Dp = 40.dp) {
    Box(modifier.size(size).clip(CircleShape).background(color.copy(alpha = 0.16f)), contentAlignment = Alignment.Center) {
        Icon(icon, null, Modifier.size(size * 0.52f), tint = color)
    }
}

@Composable
fun ToggleRow(title: String, checked: Boolean, onCheckedChange: (Boolean) -> Unit, modifier: Modifier = Modifier, subtitle: String? = null, icon: ImageVector? = null, enabled: Boolean = true) {
    AuraListRow(
        title = title, subtitle = subtitle, modifier = modifier, enabled = enabled, maxSubtitleLines = 3, maxTitleLines = 2,
        leading = icon?.let { { IconBadge(it, Aura.colors.primary) } },
        trailing = { AuraToggle(checked, onCheckedChange, enabled = enabled, contentDescription = title) },
        onClick = if (enabled) ({ onCheckedChange(!checked) }) else null,
    )
}

@Composable
fun SliderRow(
    title: String,
    value: Float,
    onValueChange: (Float) -> Unit,
    modifier: Modifier = Modifier,
    valueRange: ClosedFloatingPointRange<Float> = 0f..1f,
    steps: Int = 0,
    valueLabel: (Float) -> String = { "${(it * 100).toInt()}%" },
    onValueChangeFinished: (() -> Unit)? = null,
    enabled: Boolean = true,
) {
    val theme = Aura.theme
    Column(modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(title, style = theme.typography.title.copy(color = theme.colors.onSurface), modifier = Modifier.weight(1f))
            Text(valueLabel(value), style = theme.typography.mono.copy(color = theme.colors.onSurfaceMuted))
        }
        AuraSlider(value, onValueChange, Modifier.fillMaxWidth(), valueRange, steps, enabled, onValueChangeFinished)
    }
}

/** A row that opens a choice list. */
@Composable
fun <T> ChoiceRow(
    title: String,
    options: List<T>,
    selected: T,
    label: (T) -> String,
    onSelect: (T) -> Unit,
    modifier: Modifier = Modifier,
    subtitle: String? = null,
    icon: ImageVector? = null,
) {
    val open = remember { androidx.compose.runtime.mutableStateOf(false) }
    Box(modifier) {
        AuraListRow(
            title = title, subtitle = subtitle ?: label(selected),
            leading = icon?.let { { IconBadge(it, Aura.colors.primary) } },
            trailing = { Icon(AuraIcons.ChevronDown, null, tint = Aura.colors.onSurfaceMuted) },
            onClick = { open.value = true },
        )
        AuraDropdown(open.value, { open.value = false }, options.map { o -> MenuEntry(label(o), selected = o == selected) { onSelect(o); open.value = false } })
    }
}

/** A row that navigates somewhere. */
@Composable
fun NavRow(title: String, onClick: () -> Unit, modifier: Modifier = Modifier, subtitle: String? = null, icon: ImageVector? = null, accent: Color = Aura.colors.primary, trailing: (@Composable () -> Unit)? = null) {
    AuraListRow(
        title = title, subtitle = subtitle, modifier = modifier, onClick = onClick, maxSubtitleLines = 2, maxTitleLines = 2,
        leading = icon?.let { { IconBadge(it, accent) } },
        trailing = {
            Row(verticalAlignment = Alignment.CenterVertically) {
                trailing?.invoke()
                Icon(AuraIcons.ChevronRight, null, tint = Aura.colors.onSurfaceMuted)
            }
        },
    )
}

/**
 * Tabs with a sliding lit indicator. They scroll when there are many; with [fill] they spread
 * across the row (still scrolling if a large font makes them overflow). [badges] adds counts.
 */
@Composable
fun AuraTabs(
    titles: List<String>,
    selected: Int,
    onSelect: (Int) -> Unit,
    modifier: Modifier = Modifier,
    fill: Boolean = false,
    badges: List<Int> = emptyList(),
) {
    val theme = Aura.theme
    val c = theme.colors
    val density = LocalDensity.current
    val haptics = rememberHaptics()
    val widths = remember { mutableStateMapOf<Int, Int>() }
    val offsets = remember { mutableStateMapOf<Int, Int>() }
    val x by animateDpAsState(with(density) { (offsets[selected] ?: 0).toDp() }, theme.motion.spring(MotionCategory.Navigation), label = "tabX")
    val w by animateDpAsState(with(density) { (widths[selected] ?: 0).toDp() }, theme.motion.spring(MotionCategory.Navigation), label = "tabW")
    val pad = if (fill) 12.dp else 16.dp
    BoxWithConstraints(modifier.fillMaxWidth()) {
        val minRow = maxWidth - pad * 2
        Box(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = pad)) {
            // Positions are measured from the left edge, so the indicator uses an absolute offset (RTL-safe).
            Box(Modifier.align(AbsoluteAlignment.TopLeft).absoluteOffset(x = x).width(w).height(40.dp).clip(RoundedCornerShape(50)).background(c.primary.copy(alpha = if (c.isDark) 0.22f else 0.14f)))
            Row(
                if (fill) Modifier.widthIn(min = minRow) else Modifier,
                horizontalArrangement = if (fill) Arrangement.SpaceBetween else Arrangement.spacedBy(4.dp),
            ) {
                titles.forEachIndexed { i, t ->
                    Box(
                        Modifier.height(40.dp).clip(RoundedCornerShape(50))
                            .onPlaced { offsets[i] = it.positionInParent().x.roundToInt(); widths[i] = it.size.width }
                            .selectable(i == selected, role = Role.Tab) { if (i != selected) { haptics.perform(HapticKind.Tick); onSelect(i) } }
                            .padding(horizontal = if (fill) 12.dp else 16.dp),
                        contentAlignment = Alignment.Center,
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(t, style = theme.typography.label.copy(color = if (i == selected) c.primary else c.onSurfaceMuted), maxLines = 1)
                            val badge = badges.getOrNull(i) ?: 0
                            if (badge > 0) {
                                Spacer(Modifier.width(5.dp))
                                AuraBadge(badge, color = c.primary)
                            }
                        }
                    }
                }
            }
        }
    }
}

/** Shown when a list has nothing to display, or a feature is unavailable. */
@Composable
fun EmptyState(icon: ImageVector, title: String, modifier: Modifier = Modifier, message: String? = null, action: (@Composable () -> Unit)? = null) {
    val theme = Aura.theme
    val c = theme.colors
    Column(modifier.fillMaxWidth().padding(32.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier.size(84.dp).clip(CircleShape).background(Brush.radialGradient(listOf(c.primary.copy(alpha = 0.3f), c.primary.copy(alpha = 0.04f)))),
            contentAlignment = Alignment.Center,
        ) { Icon(icon, null, Modifier.size(38.dp), tint = c.primary) }
        Spacer(Modifier.height(16.dp))
        Text(title, style = theme.typography.title.copy(color = c.onSurface, textAlign = androidx.compose.ui.text.style.TextAlign.Center))
        if (message != null) {
            Spacer(Modifier.height(6.dp))
            Text(message, style = theme.typography.bodySmall.copy(color = c.onSurfaceMuted, textAlign = androidx.compose.ui.text.style.TextAlign.Center))
        }
        if (action != null) { Spacer(Modifier.height(16.dp)); action() }
    }
}

@Composable
fun AuraDivider(modifier: Modifier = Modifier, inset: androidx.compose.ui.unit.Dp = 20.dp) {
    Box(modifier.padding(horizontal = inset).fillMaxWidth().height(1.dp).background(Aura.colors.outline.copy(alpha = 0.18f)))
}
