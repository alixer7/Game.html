package com.aura.feature.settings

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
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
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.SliderRow
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.EdgeBackdrop
import com.aura.core.model.config.EdgePanelPrefs
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.PanelAnimation
import com.aura.core.model.theme.AppLaunchStyle
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.apps.LaunchAnimations
import com.aura.core.system.capability.Capability
import com.aura.core.system.edge.EdgePanelHosting
import kotlin.math.roundToInt

private const val MAX_PINNED = 12

/**
 * The edge panel: where it runs and what it needs, what each window control really does on this
 * phone, its look, the pinned apps and its motion. Changes apply to the running panel at once.
 */
@Composable
internal fun EdgePanelPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val hosting by controller.edgePanel.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val prefs = config.edgePanel
    fun edit(t: (EdgePanelPrefs) -> EdgePanelPrefs) = controller.update { it.copy(edgePanel = t(it.edgePanel)) }
    val accessibility = caps[Capability.Accessibility]?.granted == true
    val overlay = caps[Capability.Overlay]?.granted == true
    val shell = caps[Capability.Shizuku]?.granted == true || caps[Capability.Root]?.granted == true
    var picking by rememberSaveable { mutableStateOf(false) }

    SettingsPageScaffold(stringResource(R.string.set_edge), onBack, bottomInset, subtitle = stringResource(R.string.set_edge_sub)) {
        item {
            StatusCard(
                hosting, prefs.enabled, accessibility, overlay,
                onToggle = { on -> edit { it.copy(enabled = on) } },
                onAccessibility = { controller.request(Capability.Accessibility) },
                onOverlay = { controller.request(Capability.Overlay) },
                onShow = { controller.showEdgePanel() },
            )
        }
        item { ControlsCard(shell, accessibility, controller.floatingWindows) }
        item {
            SettingsGroup(stringResource(R.string.set_edge_handle)) {
                SegmentedSetting(
                    stringResource(R.string.set_edge_side), listOf(EdgeSide.Left, EdgeSide.Right), prefs.side,
                    { stringResource(if (it == EdgeSide.Left) R.string.set_edge_left else R.string.set_edge_right) },
                    { side -> edit { it.copy(side = side) } },
                )
                SliderRow(
                    stringResource(R.string.set_edge_position), prefs.handleY, { v -> edit { it.copy(handleY = v) } },
                    valueRange = 0.08f..0.92f, valueLabel = { "${(it * 100).roundToInt()}%" },
                )
                SliderRow(
                    stringResource(R.string.set_edge_handle_height), prefs.handleHeight, { v -> edit { it.copy(handleHeight = v) } },
                    valueRange = 60f..220f, valueLabel = { "${it.roundToInt()} dp" },
                )
                SliderRow(
                    stringResource(R.string.set_edge_handle_width), prefs.handleWidth, { v -> edit { it.copy(handleWidth = v) } },
                    valueRange = 4f..20f, steps = 15, valueLabel = { "${it.roundToInt()} dp" },
                )
                SliderRow(stringResource(R.string.set_edge_handle_opacity), prefs.handleOpacity, { v -> edit { it.copy(handleOpacity = v) } }, valueRange = 0.15f..1f)
                ToggleRow(
                    stringResource(R.string.set_edge_fullscreen), prefs.hideInFullscreen, { on -> edit { it.copy(hideInFullscreen = on) } },
                    subtitle = stringResource(R.string.set_edge_fullscreen_sub), icon = AuraIcons.Expand,
                )
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_edge_panel)) {
                SliderRow(
                    stringResource(R.string.set_edge_width), prefs.panelWidth, { v -> edit { it.copy(panelWidth = v) } },
                    valueRange = 72f..160f, valueLabel = { "${it.roundToInt()} dp" },
                )
                SliderRow(stringResource(R.string.set_edge_opacity), prefs.panelOpacity, { v -> edit { it.copy(panelOpacity = v) } }, valueRange = 0.4f..1f)
                ChipSetting(
                    stringResource(R.string.set_edge_material), materials, prefs.material.ifBlank { MaterialRoles.EDGE },
                    { stringResource(materialLabel(it)) }, { m -> edit { it.copy(material = m) } },
                    subtitle = stringResource(R.string.set_edge_material_sub),
                )
                SegmentedSetting(
                    stringResource(R.string.set_edge_backdrop), EdgeBackdrop.entries, prefs.backdrop,
                    { stringResource(backdropLabel(it)) }, { b -> edit { it.copy(backdrop = b) } },
                    subtitle = stringResource(R.string.set_edge_backdrop_sub),
                )
                ToggleRow(
                    stringResource(R.string.set_edge_controls), prefs.showControls, { on -> edit { it.copy(showControls = on) } },
                    subtitle = stringResource(R.string.set_edge_controls_sub), icon = AuraIcons.Window,
                )
                ToggleRow(
                    stringResource(R.string.set_edge_recents), prefs.showRecents, { on -> edit { it.copy(showRecents = on) } },
                    subtitle = stringResource(if (caps[Capability.UsageAccess]?.granted == true || shell) R.string.set_edge_recents_sub else R.string.set_edge_recents_locked), icon = AuraIcons.Recents,
                )
                if (prefs.showRecents) {
                    SliderRow(
                        stringResource(R.string.set_edge_recents_count), prefs.recentsCount.toFloat(), { v -> edit { it.copy(recentsCount = v.roundToInt()) } },
                        valueRange = 1f..12f, steps = 10, valueLabel = { it.roundToInt().toString() },
                    )
                }
                ChipSetting(
                    stringResource(R.string.set_edge_collapse), collapseOptions, prefs.autoCollapseMs.let { ms -> collapseOptions.minBy { kotlin.math.abs(it - ms) } },
                    { stringResource(collapseLabel(it), it / 1000) }, { ms -> edit { it.copy(autoCollapseMs = ms) } },
                )
            }
        }
        item { PinnedGroup(controller, prefs.pinned, onEdit = { list -> edit { it.copy(pinned = list) } }, onAdd = { picking = true }) }
        item {
            SettingsGroup(stringResource(R.string.set_edge_motion)) {
                ChipSetting(
                    stringResource(R.string.set_edge_animation), PanelAnimation.entries, prefs.animation,
                    { stringResource(animationLabel(it)) }, { a -> edit { it.copy(animation = a) } },
                )
                SliderRow(
                    stringResource(R.string.set_edge_animation_speed), prefs.animationSpeed, { v -> edit { it.copy(animationSpeed = v) } },
                    valueRange = 0.25f..3f, valueLabel = { "%.2f×".format(it) },
                )
                ChipSetting(
                    stringResource(R.string.set_edge_launch), AppLaunchStyle.entries, prefs.launchStyle,
                    { stringResource(launchLabel(it)) }, { s -> edit { it.copy(launchStyle = s) } },
                    subtitle = stringResource(R.string.set_edge_launch_sub),
                )
                val follows = LaunchAnimations.followsSpeed(prefs.launchStyle)
                // The system plays one of three prepared lengths, so the label names the one this value picks.
                val speedNames = LaunchAnimations.Speed.entries.associateWith { stringResource(speedLabel(it)) }
                SliderRow(
                    stringResource(R.string.set_edge_launch_speed), prefs.launchSpeed, { v -> edit { it.copy(launchSpeed = v) } },
                    valueRange = 0.5f..2f, enabled = follows,
                    valueLabel = { speedNames.getValue(LaunchAnimations.speed(it)) },
                )
                if (!follows) {
                    Text(
                        stringResource(if (prefs.launchStyle == AppLaunchStyle.System) R.string.set_edge_launch_system else R.string.set_edge_launch_android_timing),
                        style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted,
                        modifier = Modifier.padding(start = 20.dp, end = 20.dp, bottom = 10.dp),
                    )
                }
            }
        }
    }
    if (picking) PinPicker(controller, prefs.pinned, onPick = { pkg -> edit { it.copy(pinned = (it.pinned + pkg).distinct().takeLast(MAX_PINNED)) } }, onDismiss = { picking = false })
}

@Composable
private fun StatusCard(
    hosting: EdgePanelHosting,
    enabled: Boolean,
    accessibility: Boolean,
    overlay: Boolean,
    onToggle: (Boolean) -> Unit,
    onAccessibility: () -> Unit,
    onOverlay: () -> Unit,
    onShow: () -> Unit,
) {
    val c = Aura.colors
    AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(vertical = 8.dp)) {
        Column {
            ToggleRow(stringResource(R.string.set_edge_enable), enabled, onToggle, subtitle = stringResource(R.string.set_edge_enable_sub), icon = AuraIcons.Layers)
            val (text, color) = when (hosting) {
                EdgePanelHosting.Off -> stringResource(R.string.set_edge_status_off) to c.onSurfaceMuted
                EdgePanelHosting.Accessibility -> stringResource(R.string.set_edge_status_accessibility) to c.success
                EdgePanelHosting.Overlay -> stringResource(R.string.set_edge_status_overlay) to c.success
                EdgePanelHosting.NeedsPermission -> stringResource(R.string.set_edge_status_needs) to c.warning
            }
            Row(Modifier.padding(horizontal = 20.dp, vertical = 4.dp)) { StatusPill(text, color) }
            Text(
                stringResource(
                    when (hosting) {
                        EdgePanelHosting.Accessibility -> R.string.set_edge_how_accessibility
                        EdgePanelHosting.Overlay -> R.string.set_edge_how_overlay
                        else -> R.string.set_edge_how
                    },
                ),
                style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 6.dp),
            )
            // Accessibility is offered first: no notification, and the panel then knows which app is in front.
            if (!accessibility) {
                NavRow(stringResource(R.string.set_edge_use_accessibility), onAccessibility, subtitle = stringResource(R.string.set_edge_use_accessibility_sub), icon = AuraIcons.Hand, accent = c.emerald)
            }
            if (!accessibility && !overlay) {
                NavRow(stringResource(R.string.set_edge_use_overlay), onOverlay, subtitle = stringResource(R.string.set_edge_use_overlay_sub), icon = AuraIcons.Layers, accent = c.cyan)
            }
            if (hosting == EdgePanelHosting.Accessibility || hosting == EdgePanelHosting.Overlay) {
                Row(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
                    AuraButton(stringResource(R.string.set_edge_show), onShow, icon = AuraIcons.Eye, style = AuraButtonStyle.Tonal, compact = true)
                }
            }
        }
    }
}

/** X, □ and _: what each does here and now, with the access it depends on. */
@Composable
private fun ControlsCard(shell: Boolean, accessibility: Boolean, floating: Boolean) {
    val c = Aura.colors
    SettingsGroup(stringResource(R.string.set_edge_controls_title)) {
        ControlLine(
            AuraIcons.Close, c.rose, stringResource(R.string.set_edge_x),
            stringResource(
                when {
                    shell -> R.string.set_edge_x_shell
                    accessibility -> R.string.set_edge_x_recents
                    else -> R.string.set_edge_x_needs
                },
            ),
            ok = shell || accessibility,
        )
        ControlLine(
            AuraIcons.Window, c.cyan, stringResource(R.string.set_edge_box),
            stringResource(if (floating) R.string.set_edge_box_yes else R.string.set_edge_box_no),
            ok = floating,
        )
        ControlLine(AuraIcons.Minimize, c.violet, stringResource(R.string.set_edge_min), stringResource(R.string.set_edge_min_how), ok = true)
        ControlLine(
            AuraIcons.Power, c.warning, stringResource(R.string.set_edge_stops),
            stringResource(if (shell) R.string.set_edge_stops_shell else R.string.set_edge_stops_info),
            ok = shell,
        )
    }
}

@Composable
private fun ControlLine(icon: ImageVector, accent: Color, title: String, body: String, ok: Boolean) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), verticalAlignment = Alignment.Top) {
        IconBadge(icon, accent)
        Spacer(Modifier.size(14.dp))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(title, style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.weight(1f, fill = false))
                StatusPill(stringResource(if (ok) R.string.set_edge_works else R.string.set_edge_limited), if (ok) Aura.colors.success else Aura.colors.warning)
            }
            Text(body, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        }
    }
}

@Composable
private fun PinnedGroup(controller: SettingsController, pinned: List<String>, onEdit: (List<String>) -> Unit, onAdd: () -> Unit) {
    SettingsGroup(stringResource(R.string.set_edge_pinned, pinned.size, MAX_PINNED)) {
        if (pinned.isEmpty()) {
            Text(stringResource(R.string.set_edge_pinned_none), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
        }
        pinned.forEachIndexed { i, pkg ->
            val entry = controller.appForPackage(pkg)
            AuraListRow(
                title = entry?.let { controller.labelOf(it) } ?: pkg,
                subtitle = if (entry == null) stringResource(R.string.set_edge_pinned_missing) else null,
                maxTitleLines = 2,
                leading = { if (entry != null) AppIcon(controller, entry, 36.dp) else IconBadge(AuraIcons.Apps, Aura.colors.onSurfaceMuted) },
                trailing = {
                    Row {
                        IconButton(onClick = { onEdit(pinned.toMutableList().apply { add(i - 1, removeAt(i)) }) }, enabled = i > 0) {
                            Icon(AuraIcons.ChevronUp, stringResource(R.string.set_edge_move_up), tint = Aura.colors.onSurfaceMuted)
                        }
                        IconButton(onClick = { onEdit(pinned.toMutableList().apply { add(i + 1, removeAt(i)) }) }, enabled = i < pinned.lastIndex) {
                            Icon(AuraIcons.ChevronDown, stringResource(R.string.set_edge_move_down), tint = Aura.colors.onSurfaceMuted)
                        }
                        IconButton(onClick = { onEdit(pinned - pkg) }) {
                            Icon(AuraIcons.Close, stringResource(R.string.set_edge_unpin), tint = Aura.colors.rose)
                        }
                    }
                },
            )
        }
        if (pinned.size < MAX_PINNED) {
            Row(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
                AuraButton(stringResource(R.string.set_edge_pin_add), onAdd, icon = AuraIcons.Plus, style = AuraButtonStyle.Outline, compact = true)
            }
        }
        Text(stringResource(R.string.set_edge_pinned_hint), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(start = 20.dp, end = 20.dp, bottom = 10.dp))
    }
}

@Composable
private fun PinPicker(controller: SettingsController, pinned: List<String>, onPick: (String) -> Unit, onDismiss: () -> Unit) {
    var query by remember { mutableStateOf("") }
    val all = controller.allApps.collectAsState().value
    val apps = remember(all, query, pinned) {
        all.asSequence().filter { it.mainProfile && it.packageName !in pinned }
            .map { it to controller.labelOf(it) }
            .filter { (_, label) -> query.isBlank() || label.contains(query.trim(), ignoreCase = true) }
            .distinctBy { it.first.packageName }
            .sortedBy { it.second.lowercase() }
            .toList()
    }
    AuraBottomSheet(onDismiss) {
        Text(stringResource(R.string.set_edge_pin_add), style = Aura.typography.headline, color = Aura.colors.onSurface, modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 20.dp))
        AuraSearchBar(query, { query = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), placeholder = stringResource(R.string.set_apps_search))
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 460.dp), contentPadding = PaddingValues(bottom = 24.dp)) {
            items(apps, key = { it.first.key }) { (entry, label) ->
                AuraListRow(
                    title = label,
                    leading = { AppIcon(controller, entry, 36.dp) },
                    trailing = { Icon(AuraIcons.Pin, null, tint = Aura.colors.primary) },
                    onClick = { onPick(entry.packageName); onDismiss() },
                )
            }
        }
    }
}

private val materials = listOf(MaterialRoles.EDGE, MaterialRoles.PANEL, MaterialRoles.CARD, MaterialRoles.MENU, MaterialRoles.SHEET)
private val collapseOptions = listOf(0L, 3_000L, 5_000L, 10_000L)

private fun materialLabel(role: String): Int = when (role) {
    MaterialRoles.PANEL -> R.string.set_edge_mat_panel
    MaterialRoles.CARD -> R.string.set_edge_mat_card
    MaterialRoles.MENU -> R.string.set_edge_mat_menu
    MaterialRoles.SHEET -> R.string.set_edge_mat_sheet
    else -> R.string.set_edge_mat_edge
}

private fun backdropLabel(b: EdgeBackdrop): Int = when (b) {
    EdgeBackdrop.None -> R.string.set_edge_backdrop_none
    EdgeBackdrop.Dim -> R.string.set_edge_backdrop_dim
    EdgeBackdrop.Blur -> R.string.set_edge_backdrop_blur
}

private fun collapseLabel(ms: Long): Int = if (ms <= 0) R.string.set_edge_collapse_never else R.string.set_edge_collapse_after

private fun animationLabel(a: PanelAnimation): Int = when (a) {
    PanelAnimation.Slide -> R.string.set_edge_anim_slide
    PanelAnimation.Fade -> R.string.set_edge_anim_fade
    PanelAnimation.Elastic -> R.string.set_edge_anim_elastic
    PanelAnimation.Scale -> R.string.set_edge_anim_scale
}

internal fun launchLabel(s: AppLaunchStyle): Int = when (s) {
    AppLaunchStyle.System -> R.string.set_launch_system
    AppLaunchStyle.Fade -> R.string.set_launch_fade
    AppLaunchStyle.SlideUp -> R.string.set_launch_slide
    AppLaunchStyle.Zoom -> R.string.set_launch_zoom
    AppLaunchStyle.ScaleFromCard -> R.string.set_launch_card
    AppLaunchStyle.ClipReveal -> R.string.set_launch_clip
    AppLaunchStyle.Depth -> R.string.set_launch_depth
}

private fun speedLabel(s: LaunchAnimations.Speed): Int = when (s) {
    LaunchAnimations.Speed.Fast -> R.string.set_speed_fast
    LaunchAnimations.Speed.Normal -> R.string.set_speed_normal
    LaunchAnimations.Speed.Slow -> R.string.set_speed_slow
}
