package com.aura.feature.settings

import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.QuickTilePrefs
import com.aura.core.widgets.toolIcon
import com.aura.core.widgets.toolLabel

/** Which choice the tool picker is making. */
private const val PICK_PANEL = -1

/**
 * Quick Settings tiles: what tapping "Aura Tools" does, which tool each shortcut tile runs, and
 * which tools the panel offers, in order. Where Android allows it, each tile can be added here.
 */
@Composable
internal fun QuickTilesPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val prefs = config.quickTiles
    fun edit(t: (QuickTilePrefs) -> QuickTilePrefs) = controller.update { it.copy(quickTiles = t(it.quickTiles)) }
    var picking by rememberSaveable { mutableStateOf<Int?>(null) }
    val canAdd = controller.tileRequestSupported

    SettingsPageScaffold(stringResource(R.string.set_tiles), onBack, bottomInset, subtitle = stringResource(R.string.set_tiles_sub)) {
        item {
            Text(
                stringResource(if (canAdd) R.string.set_tiles_how_request else R.string.set_tiles_how),
                style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted,
                modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp),
            )
        }
        item {
            SettingsGroup(stringResource(R.string.set_tiles_tiles)) {
                TileRow(
                    title = stringResource(R.string.set_tiles_main),
                    value = prefs.primaryAction?.let { stringResource(R.string.set_tiles_runs, toolLabel(it)) } ?: stringResource(R.string.set_tiles_opens_panel),
                    icon = prefs.primaryAction?.let { toolIcon(it) } ?: AuraIcons.Spark,
                    onClick = { picking = 0 },
                    onAdd = if (canAdd) ({ controller.addTile(0) }) else null,
                )
                for (slot in 1..3) {
                    val tool = prefs.slots.getOrNull(slot - 1)
                    TileRow(
                        title = stringResource(R.string.set_tiles_shortcut, slot),
                        value = tool?.let { stringResource(R.string.set_tiles_runs, toolLabel(it)) } ?: stringResource(R.string.set_tiles_unassigned),
                        icon = tool?.let { toolIcon(it) } ?: AuraIcons.Plus,
                        onClick = { picking = slot },
                        onAdd = if (canAdd) ({ controller.addTile(slot) }) else null,
                    )
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_tiles_panel, prefs.tools.size)) {
                if (prefs.tools.isEmpty()) {
                    Text(stringResource(R.string.set_tiles_panel_empty), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
                }
                prefs.tools.forEachIndexed { i, tool ->
                    AuraListRow(
                        title = toolLabel(tool),
                        subtitle = requirement(tool)?.let { stringResource(it) },
                        maxTitleLines = 2,
                        maxSubtitleLines = 2,
                        leading = { IconBadge(toolIcon(tool), Aura.colors.primary) },
                        trailing = {
                            Row {
                                IconButton(onClick = { edit { p -> p.copy(tools = p.tools.toMutableList().apply { add(i - 1, removeAt(i)) }) } }, enabled = i > 0) {
                                    Icon(AuraIcons.ChevronUp, stringResource(R.string.set_edge_move_up), tint = Aura.colors.onSurfaceMuted)
                                }
                                IconButton(onClick = { edit { p -> p.copy(tools = p.tools.toMutableList().apply { add(i + 1, removeAt(i)) }) } }, enabled = i < prefs.tools.lastIndex) {
                                    Icon(AuraIcons.ChevronDown, stringResource(R.string.set_edge_move_down), tint = Aura.colors.onSurfaceMuted)
                                }
                                IconButton(onClick = { edit { p -> p.copy(tools = p.tools - tool) } }) {
                                    Icon(AuraIcons.Close, stringResource(R.string.set_tiles_remove), tint = Aura.colors.rose)
                                }
                            }
                        },
                    )
                }
                if (prefs.tools.size < QuickToolId.entries.size) {
                    Row(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
                        AuraButton(stringResource(R.string.set_tiles_panel_add), { picking = PICK_PANEL }, icon = AuraIcons.Plus, style = AuraButtonStyle.Outline, compact = true)
                    }
                }
                Text(stringResource(R.string.set_tiles_panel_hint), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(start = 20.dp, end = 20.dp, bottom = 10.dp))
            }
        }
    }

    picking?.let { target ->
        ToolPicker(
            title = when (target) {
                PICK_PANEL -> stringResource(R.string.set_tiles_pick_panel)
                0 -> stringResource(R.string.set_tiles_pick_main)
                else -> stringResource(R.string.set_tiles_pick_slot, target)
            },
            noneLabel = when (target) {
                PICK_PANEL -> null
                0 -> stringResource(R.string.set_tiles_open_panel_option)
                else -> stringResource(R.string.set_tiles_none)
            },
            tools = if (target == PICK_PANEL) QuickToolId.entries - prefs.tools.toSet() else QuickToolId.entries,
            selected = when (target) {
                PICK_PANEL -> null
                0 -> prefs.primaryAction
                else -> prefs.slots.getOrNull(target - 1)
            },
            onPick = { tool ->
                when (target) {
                    PICK_PANEL -> if (tool != null) edit { it.copy(tools = (it.tools + tool).distinct()) }
                    0 -> edit { it.copy(primaryAction = tool) }
                    else -> edit { p ->
                        val slots = List(3) { i -> p.slots.getOrNull(i) }.toMutableList().apply { this[target - 1] = tool }
                        p.copy(slots = slots)
                    }
                }
            },
            onDismiss = { picking = null },
        )
    }
}

@Composable
private fun TileRow(title: String, value: String, icon: ImageVector, onClick: () -> Unit, onAdd: (() -> Unit)?) {
    AuraListRow(
        title = title,
        subtitle = value,
        maxSubtitleLines = 2,
        leading = { IconBadge(icon, Aura.colors.cyan) },
        trailing = {
            if (onAdd != null) AuraButton(stringResource(R.string.set_tiles_add), onAdd, style = AuraButtonStyle.Outline, compact = true)
            else Icon(AuraIcons.ChevronRight, null, tint = Aura.colors.onSurfaceMuted)
        },
        onClick = onClick,
    )
}

@Composable
private fun ToolPicker(
    title: String,
    noneLabel: String?,
    tools: List<QuickToolId>,
    selected: QuickToolId?,
    onPick: (QuickToolId?) -> Unit,
    onDismiss: () -> Unit,
) {
    AuraBottomSheet(onDismiss) {
        Text(title, style = Aura.typography.headline, color = Aura.colors.onSurface, modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 20.dp, bottom = 8.dp))
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 520.dp), contentPadding = PaddingValues(bottom = 24.dp)) {
            if (noneLabel != null) {
                item(key = "none") {
                    AuraListRow(
                        title = noneLabel,
                        leading = { IconBadge(AuraIcons.Spark, Aura.colors.violet) },
                        trailing = { if (selected == null) Icon(AuraIcons.Check, null, tint = Aura.colors.primary) },
                        selected = selected == null,
                        onClick = { onPick(null); onDismiss() },
                    )
                }
            }
            items(tools, key = { it.name }) { tool ->
                AuraListRow(
                    title = toolLabel(tool),
                    subtitle = requirement(tool)?.let { stringResource(it) },
                    leading = { IconBadge(toolIcon(tool), Aura.colors.primary) },
                    trailing = { if (tool == selected) Icon(AuraIcons.Check, null, tint = Aura.colors.primary) },
                    selected = tool == selected,
                    onClick = { onPick(tool); onDismiss() },
                )
            }
        }
    }
}

/** What a tool needs or how it behaves from Quick Settings, said up front. */
private fun requirement(tool: QuickToolId): Int? = when (tool) {
    QuickToolId.LockScreen, QuickToolId.Screenshot, QuickToolId.Recents, QuickToolId.SplitScreen,
    QuickToolId.NotificationShade, QuickToolId.QuickSettingsShade,
    -> R.string.set_tiles_req_accessibility
    QuickToolId.DoNotDisturb -> R.string.set_tiles_req_dnd
    QuickToolId.Flashlight -> R.string.set_tiles_req_toggle
    QuickToolId.AppInfo -> R.string.set_tiles_req_app_info
    QuickToolId.EdgePanel -> R.string.set_tiles_req_edge
    QuickToolId.Notes, QuickToolId.Brightness, QuickToolId.TaskManager, QuickToolId.Luma -> R.string.set_tiles_req_aura
    else -> null
}
