package com.aura.app.shell

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import com.aura.launcher.R
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.NavigationPrefs
import com.aura.core.model.theme.MotionCategory
import com.aura.core.model.theme.NavBarStyle
import com.aura.core.model.theme.NavIndicator
import com.aura.core.model.theme.NavStyleSpec

private data class NavItem(val destination: AuraDestination, val icon: ImageVector, val label: Int)

private val items = listOf(
    NavItem(AuraDestination.Library, AuraIcons.Library, R.string.nav_library),
    NavItem(AuraDestination.Files, AuraIcons.Folder, R.string.nav_files),
    NavItem(AuraDestination.Home, AuraIcons.Home, R.string.nav_home),
    NavItem(AuraDestination.Comms, AuraIcons.Phone, R.string.nav_comms),
    NavItem(AuraDestination.Settings, AuraIcons.Settings, R.string.nav_settings),
)

/** Height the bar occupies above the bottom edge (including the system navigation inset). */
@Composable
fun navBarHeight(spec: NavStyleSpec): Dp {
    val system = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    return when (spec.style) {
        NavBarStyle.FloatingPill, NavBarStyle.Orbital -> spec.height.dp + 14.dp + system
        NavBarStyle.Docked -> spec.height.dp + system
        NavBarStyle.Minimal -> spec.height.dp + system
    }
}

/**
 * Aura's five-destination bar (Library · Files · Home · Phone · Settings) in the theme's style:
 * a floating pill, a docked bar, a minimal row or an orbital bar with a raised Home orb, with a
 * glow, pill, dot or underline indicator that springs between items.
 */
@Composable
fun AuraNavBar(selected: AuraDestination, onSelect: (AuraDestination) -> Unit, spec: NavStyleSpec, prefs: NavigationPrefs, modifier: Modifier = Modifier) {
    val theme = Aura.theme
    val haptics = rememberHaptics()
    val index = items.indexOfFirst { it.destination == selected }.coerceAtLeast(0)
    val position by animateFloatAsState(index.toFloat(), theme.motion.spring(MotionCategory.Navigation), label = "nav-indicator")
    val systemBottom = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    val corner = spec.cornerRadius.dp
    val material = theme.material(spec.material)
    val select: (AuraDestination) -> Unit = { d ->
        if (prefs.haptics) haptics.perform(if (d == selected) HapticKind.Tick else HapticKind.Tap)
        onSelect(d)
    }

    val barModifier = when (spec.style) {
        NavBarStyle.FloatingPill, NavBarStyle.Orbital -> Modifier.padding(start = 16.dp, end = 16.dp, bottom = 10.dp + systemBottom).fillMaxWidth().height(spec.height.dp)
            .auraSurface(material, RoundedCornerShape(corner))
        NavBarStyle.Docked -> Modifier.fillMaxWidth().auraSurface(material, RoundedCornerShape(topStart = corner, topEnd = corner)).padding(bottom = systemBottom).height(spec.height.dp)
        NavBarStyle.Minimal -> Modifier.fillMaxWidth()
            .drawBehind { drawRect(Brush.verticalGradient(listOf(Color.Transparent, theme.colors.background.copy(alpha = 0.85f)))) }
            .padding(bottom = systemBottom).height(spec.height.dp)
    }

    Box(modifier.fillMaxWidth(), contentAlignment = Alignment.BottomCenter) {
        BoxWithConstraints(barModifier) {
            val itemWidth = maxWidth / items.size
            Indicator(spec.indicator, position, itemWidth, maxHeight, showLabels = prefs.showLabels)
            Row(Modifier.fillMaxSize().selectableGroup(), verticalAlignment = Alignment.CenterVertically) {
                items.forEachIndexed { i, item ->
                    val raised = spec.style == NavBarStyle.Orbital && item.destination == AuraDestination.Home
                    NavButton(
                        item, selected = i == index, raised = raised,
                        emphasize = prefs.emphasizeHome && item.destination == AuraDestination.Home && spec.style != NavBarStyle.Orbital,
                        showLabel = prefs.showLabels && !raised, iconScale = spec.iconScale,
                        indicator = spec.indicator, modifier = Modifier.width(itemWidth).fillMaxHeight(), onClick = { select(item.destination) },
                    )
                }
            }
        }
    }
}

@Composable
private fun Indicator(kind: NavIndicator, position: Float, itemWidth: Dp, height: Dp, showLabels: Boolean) {
    val c = Aura.colors
    when (kind) {
        NavIndicator.Pill -> Box(
            Modifier.offset { IntOffset(((itemWidth * position) + 6.dp).roundToPx(), 0) }
                .padding(vertical = 8.dp).width(itemWidth - 12.dp).fillMaxHeight()
                .background(c.primary.copy(alpha = if (c.isDark) 0.18f else 0.14f), RoundedCornerShape(50)),
        )
        NavIndicator.Glow -> Box(
            Modifier.offset { IntOffset((itemWidth * position).roundToPx(), 0) }.width(itemWidth).fillMaxHeight()
                .drawBehind {
                    drawCircle(
                        Brush.radialGradient(listOf(c.primary.copy(alpha = if (c.isDark) 0.38f else 0.24f), Color.Transparent), center = Offset(size.width / 2, size.height * if (showLabels) 0.4f else 0.5f), radius = size.minDimension * 0.62f),
                        radius = size.minDimension * 0.62f, center = Offset(size.width / 2, size.height * if (showLabels) 0.4f else 0.5f),
                    )
                },
        )
        NavIndicator.Dot -> Box(
            // With labels the marks sit on the bar's top edge, clear of the label text.
            Modifier.offset { IntOffset(((itemWidth * position) + itemWidth / 2 - 3.dp).roundToPx(), (if (showLabels) 4.dp else height - 9.dp).roundToPx()) }
                .size(6.dp).background(c.primary, CircleShape),
        )
        NavIndicator.Underline -> Box(
            Modifier.offset { IntOffset(((itemWidth * position) + itemWidth / 2 - 12.dp).roundToPx(), (if (showLabels) 0.dp else height - 6.dp).roundToPx()) }
                .width(24.dp).height(3.dp).background(c.primary, RoundedCornerShape(50)),
        )
    }
}

@Composable
private fun NavButton(
    item: NavItem,
    selected: Boolean,
    raised: Boolean,
    emphasize: Boolean,
    showLabel: Boolean,
    iconScale: Float,
    indicator: NavIndicator,
    modifier: Modifier,
    onClick: () -> Unit,
) {
    val theme = Aura.theme
    val c = theme.colors
    val label = stringResource(item.label)
    val tint = if (selected) c.primary else c.onSurfaceMuted
    val lift by animateFloatAsState(if (selected) 1f else 0f, theme.motion.spring(MotionCategory.Navigation), label = "nav-lift")
    Box(
        modifier.selectable(selected = selected, onClick = onClick, role = Role.Tab, interactionSource = remember { MutableInteractionSource() }, indication = null),
        contentAlignment = Alignment.Center,
    ) {
        if (raised) {
            // Orbital: Home is a luminous orb that rises out of the bar.
            Box(
                Modifier.offset(y = (-20).dp).size(58.dp)
                    .graphicsLayer { scaleX = 1f + 0.06f * lift; scaleY = scaleX }
                    .drawBehind {
                        drawCircle(Brush.radialGradient(listOf(c.primary.copy(alpha = 0.45f), Color.Transparent)), radius = size.minDimension * 0.85f)
                        drawCircle(Brush.linearGradient(listOf(c.primary, c.secondary), Offset.Zero, Offset(size.width, size.height)))
                    },
                contentAlignment = Alignment.Center,
            ) { Icon(item.icon, label, Modifier.size(26.dp * iconScale), tint = Color.White) }
            return@Box
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            val size = (if (emphasize) 28.dp else 24.dp) * iconScale
            Box(
                Modifier.graphicsLayer { translationY = -2.dp.toPx() * lift; scaleX = 1f + 0.08f * lift; scaleY = scaleX }
                    .then(if (emphasize) Modifier.size(if (showLabel) 36.dp else 40.dp).background(if (selected) c.primary.copy(alpha = 0.16f) else c.onSurface.copy(alpha = 0.06f), CircleShape) else Modifier),
                contentAlignment = Alignment.Center,
            ) { Icon(item.icon, if (showLabel) null else label, Modifier.size(size), tint = tint) }
            if (showLabel) {
                Spacer(Modifier.height(if (indicator == NavIndicator.Underline) 2.dp else 3.dp))
                Text(label, style = theme.typography.caption, color = tint, maxLines = 1)
            }
        }
    }
}

