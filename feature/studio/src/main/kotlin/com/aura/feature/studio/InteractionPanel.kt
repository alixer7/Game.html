package com.aura.feature.studio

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
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.ChoiceRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.scene.DragBehavior
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.InteractiveRegion
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.widgets.toolLabel

/** The kinds of action an element can trigger. Sensitive actions (calls, messages, deletions) are not among them. */
private enum class ActionType { None, OpenApp, Navigate, Tool, AskLuma, OpenUrl, Dial, ContextMenu, Expand, Shortcut }

private fun AuraAction?.type(): ActionType = when (this) {
    null, AuraAction.None -> ActionType.None
    is AuraAction.OpenApp -> ActionType.OpenApp
    is AuraAction.Navigate -> ActionType.Navigate
    is AuraAction.Tool -> ActionType.Tool
    is AuraAction.AskLuma -> ActionType.AskLuma
    is AuraAction.OpenUrl -> ActionType.OpenUrl
    is AuraAction.Dial -> ActionType.Dial
    AuraAction.ContextMenu -> ActionType.ContextMenu
    AuraAction.Expand -> ActionType.Expand
    is AuraAction.Shortcut -> ActionType.Shortcut
}

/**
 * Interaction Studio: what tapping and long-pressing an element does, whether it can be dragged,
 * how it answers a press, haptics, and tappable areas inside artwork. These are ordinary touch
 * interactions on Aura's own elements; there is no system-wide gesture system in this version.
 */
@Composable
internal fun InteractionPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    val layer = selection.singleOrNull()?.let { page.layer(it) }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        PanelNote(stringResource(R.string.studio_interaction_note), Modifier.padding(top = 8.dp))
        if (layer == null) {
            PanelSection(stringResource(R.string.studio_interactive_elements)) {
                val candidates = page.drawOrder().asReversed().filter { (!it.frame.coversPage && it.kind != LayerKind.Group) || it.content is LayerContent.Artwork }
                if (candidates.isEmpty()) PanelNote(stringResource(R.string.studio_layers_empty))
                candidates.forEach { l ->
                    AuraListRow(
                        layerTitle(l), subtitle = actionSummary(controller, l.interaction.tap),
                        leading = { IconBadge(layerIcon(l), Aura.colors.emerald) },
                        onClick = { controller.select(l.id) },
                    )
                }
            }
        } else {
            InteractionEditor(controller, layer)
            (layer.content as? LayerContent.Artwork)?.let { RegionsEditor(controller, layer, it) }
        }
        Spacer(Modifier.height(24.dp))
    }
}

@Composable
private fun InteractionEditor(controller: StudioController, layer: LayerSpec) {
    val i = layer.interaction
    val isWidget = layer.content is LayerContent.Widget || layer.content is LayerContent.AppWidget
    fun set(label: String, key: String, change: (InteractionSpec) -> InteractionSpec) =
        controller.updateLayer(layer.id, label, "interaction.$key:${layer.id}") { it.copy(interaction = change(it.interaction)) }
    Text(layerTitle(layer), Modifier.padding(horizontal = 20.dp, vertical = 8.dp), style = Aura.typography.title, color = Aura.colors.onSurface)
    if (isWidget) PanelNote(stringResource(R.string.studio_widget_taps_note))
    PanelSection(stringResource(R.string.studio_on_tap)) {
        ActionPicker(controller, i.tap, allowExpand = isWidget) { a -> set("Tap action", "tap", { it.copy(tap = a) }) }
    }
    PanelSection(stringResource(R.string.studio_on_long_press)) {
        ActionPicker(controller, i.longPress, allowExpand = isWidget) { a -> set("Long-press action", "longPress", { it.copy(longPress = a) }) }
    }
    PanelSection(stringResource(R.string.studio_touch_response)) {
        ChoiceChips(
            stringResource(R.string.studio_drag), DragBehavior.entries, i.drag,
            { stringResource(when (it) { DragBehavior.None -> R.string.studio_drag_none; DragBehavior.Move -> R.string.studio_drag_move; DragBehavior.Elastic -> R.string.studio_drag_elastic }) },
            { v -> set("Dragging", "drag", { it.copy(drag = v) }) },
        )
        if (i.drag == DragBehavior.Move) PanelNote(stringResource(R.string.studio_drag_move_note))
        ChoiceChips(
            stringResource(R.string.studio_press_feedback), PressFeedback.entries, i.feedback,
            { stringResource(when (it) { PressFeedback.None -> R.string.studio_feedback_none; PressFeedback.Scale -> R.string.studio_feedback_scale; PressFeedback.Glow -> R.string.studio_feedback_glow; PressFeedback.Ripple -> R.string.studio_feedback_ripple; PressFeedback.Tilt -> R.string.studio_feedback_tilt }) },
            { v -> set("Press feedback", "feedback", { it.copy(feedback = v) }) },
        )
        ToggleRow(stringResource(R.string.studio_haptics), i.haptic, { v -> set("Haptics", "haptic", { it.copy(haptic = v) }) })
    }
}

/**
 * Chooses an action and its details. Opening a number only fills in the dialer: calling still
 * takes the user's own tap there.
 */
@Composable
private fun ActionPicker(controller: StudioController, action: AuraAction?, allowExpand: Boolean, onChange: (AuraAction?) -> Unit) {
    val type = action.type()
    var pickingApp by rememberSaveable { mutableStateOf(false) }
    val types = ActionType.entries.filter { (it != ActionType.Expand || allowExpand || type == it) && (it != ActionType.Shortcut || type == it) }
    ChoiceChips(null, types, type, { actionTypeLabel(it) }, { t ->
        onChange(
            when (t) {
                ActionType.None -> null
                ActionType.OpenApp -> action as? AuraAction.OpenApp ?: run { pickingApp = true; return@ChoiceChips }
                ActionType.Navigate -> AuraAction.Navigate(AuraDestination.TaskManager)
                ActionType.Tool -> AuraAction.Tool(QuickToolId.Flashlight)
                ActionType.AskLuma -> AuraAction.AskLuma("")
                ActionType.OpenUrl -> AuraAction.OpenUrl("https://")
                ActionType.Dial -> AuraAction.Dial("")
                ActionType.ContextMenu -> AuraAction.ContextMenu
                ActionType.Expand -> AuraAction.Expand
                ActionType.Shortcut -> action
            },
        )
        controller.seal()
    })
    when (action) {
        is AuraAction.OpenApp -> AuraListRow(actionSummary(controller, action), subtitle = stringResource(R.string.studio_app_change), onClick = { pickingApp = true })
        is AuraAction.Navigate -> {
            val labels = AuraDestination.entries.associateWith { destinationLabel(it) }
            ChoiceRow(stringResource(R.string.studio_action_destination), AuraDestination.entries, action.destination, { labels.getValue(it) }, { d -> onChange(AuraAction.Navigate(d)); controller.seal() })
        }
        is AuraAction.Tool -> {
            val labels = QuickToolId.entries.associateWith { toolLabel(it) }
            ChoiceRow(stringResource(R.string.studio_action_tool), QuickToolId.entries, action.tool, { labels.getValue(it) }, { t -> onChange(AuraAction.Tool(t)); controller.seal() })
        }
        is AuraAction.AskLuma -> ActionText(action.prompt, stringResource(R.string.studio_action_luma_hint)) { onChange(AuraAction.AskLuma(it.take(300))) }
        is AuraAction.OpenUrl -> {
            ActionText(action.url, "https://", KeyboardType.Uri) { onChange(AuraAction.OpenUrl(it.trim().take(500))) }
            val valid = action.url.startsWith("https://") || action.url.startsWith("http://")
            PanelNote(stringResource(if (valid && action.url.length > 8) R.string.studio_action_url_note else R.string.studio_action_url_invalid))
        }
        is AuraAction.Dial -> {
            ActionText(action.number, stringResource(R.string.studio_action_dial_hint), KeyboardType.Phone) { t -> onChange(AuraAction.Dial(t.filter { it.isDigit() || it in "+*#() -" }.take(32))) }
            PanelNote(stringResource(R.string.studio_action_dial_note))
        }
        is AuraAction.Shortcut -> PanelNote(stringResource(R.string.studio_action_shortcut_note, action.packageName))
        else -> Unit
    }
    if (pickingApp) {
        AppPickerSheet(controller, { pickingApp = false }) { app ->
            onChange(AuraAction.OpenApp(app.packageName, app.activity, app.userSerial.takeIf { !app.mainProfile }))
            controller.seal()
        }
    }
}

@Composable
private fun ActionText(value: String, hint: String, keyboard: KeyboardType = KeyboardType.Text, onChange: (String) -> Unit) {
    var text by remember(value.isEmpty()) { mutableStateOf(value) }
    Box(Modifier.padding(horizontal = 20.dp, vertical = 6.dp)) {
        AuraTextField(text, { t -> text = t; onChange(t) }, placeholder = hint, keyboardType = keyboard)
    }
}

@Composable
private fun actionTypeLabel(t: ActionType): String = stringResource(
    when (t) {
        ActionType.None -> R.string.studio_action_none
        ActionType.OpenApp -> R.string.studio_action_open_app
        ActionType.Navigate -> R.string.studio_action_navigate
        ActionType.Tool -> R.string.studio_action_tool
        ActionType.AskLuma -> R.string.studio_action_luma
        ActionType.OpenUrl -> R.string.studio_action_url
        ActionType.Dial -> R.string.studio_action_dial
        ActionType.ContextMenu -> R.string.studio_action_menu
        ActionType.Expand -> R.string.studio_action_expand
        ActionType.Shortcut -> R.string.studio_action_shortcut
    },
)

/** A short description of what an action does. */
@Composable
private fun actionSummary(controller: StudioController, action: AuraAction?): String = when (action) {
    null, AuraAction.None -> stringResource(R.string.studio_action_none)
    is AuraAction.OpenApp -> {
        val apps by controller.studioHost.apps.collectAsState()
        val label = apps.firstOrNull { it.packageName == action.packageName && (action.activity == null || it.activity == action.activity) }?.label ?: action.packageName
        stringResource(R.string.studio_action_opens, label)
    }
    is AuraAction.Navigate -> stringResource(R.string.studio_action_opens, destinationLabel(action.destination))
    is AuraAction.Tool -> toolLabel(action.tool)
    is AuraAction.AskLuma -> stringResource(R.string.studio_action_luma)
    is AuraAction.OpenUrl -> action.url
    is AuraAction.Dial -> stringResource(R.string.studio_action_dial) + " " + action.number
    AuraAction.ContextMenu -> stringResource(R.string.studio_action_menu)
    AuraAction.Expand -> stringResource(R.string.studio_action_expand)
    is AuraAction.Shortcut -> stringResource(R.string.studio_action_shortcut)
}

@Composable
internal fun destinationLabel(d: AuraDestination): String = stringResource(
    when (d) {
        AuraDestination.Home -> R.string.studio_dest_home
        AuraDestination.Library -> R.string.studio_dest_library
        AuraDestination.Files -> R.string.studio_dest_files
        AuraDestination.Comms -> R.string.studio_dest_comms
        AuraDestination.Settings -> R.string.studio_dest_settings
        AuraDestination.TaskManager -> R.string.studio_dest_task_manager
        AuraDestination.DesignStudio -> R.string.studio_dest_design_studio
        AuraDestination.Widgets -> R.string.studio_dest_widgets
        AuraDestination.Wallpaper -> R.string.studio_dest_wallpaper
        AuraDestination.QuickTools -> R.string.studio_dest_quick_tools
        AuraDestination.Luma -> R.string.studio_dest_luma
        AuraDestination.Search -> R.string.studio_dest_search
        AuraDestination.Notifications -> R.string.studio_dest_notifications
        AuraDestination.Permissions -> R.string.studio_dest_permissions
        AuraDestination.EdgePanelSettings -> R.string.studio_dest_edge_panel
        AuraDestination.ThemeLibrary -> R.string.studio_dest_theme_library
        AuraDestination.Performance -> R.string.studio_dest_performance
        AuraDestination.Startup -> R.string.studio_dest_startup
        AuraDestination.Dialer -> R.string.studio_dest_dialer
        AuraDestination.Contacts -> R.string.studio_dest_contacts
        AuraDestination.Messages -> R.string.studio_dest_messages
        AuraDestination.AppManager -> R.string.studio_dest_app_manager
        AuraDestination.About -> R.string.studio_dest_about
        AuraDestination.Weather -> R.string.studio_dest_weather
        AuraDestination.Calendar -> R.string.studio_dest_calendar
    },
)

/** Tappable areas painted into artwork: a window, a moon, a plant... each with its own action. */
@Composable
private fun RegionsEditor(controller: StudioController, layer: LayerSpec, art: LayerContent.Artwork) {
    fun set(label: String, key: String, change: (List<InteractiveRegion>) -> List<InteractiveRegion>) =
        controller.updateContent<LayerContent.Artwork>(layer, label, "regions.$key") { it.copy(regions = change(it.regions)) }
    PanelSection(pluralStringResource(R.plurals.studio_art_regions, art.regions.size, art.regions.size)) {
        PanelNote(stringResource(R.string.studio_regions_note))
        art.regions.forEachIndexed { index, r ->
            fun update(label: String, key: String, change: (InteractiveRegion) -> InteractiveRegion) =
                set(label, "$key$index") { list -> list.map { if (it.id == r.id) change(it) else it } }
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                Text(r.label.ifBlank { stringResource(R.string.studio_region_n, index + 1) }, Modifier.weight(1f), style = Aura.typography.label, color = Aura.colors.primary)
                AuraIconButton(AuraIcons.Trash, stringResource(R.string.studio_remove), { set("Remove area", "remove") { list -> list.filterNot { it.id == r.id } }; controller.seal() }, size = 40.dp, iconSize = 18.dp)
            }
            ActionText(r.label, stringResource(R.string.studio_region_label_hint)) { t -> update("Area name", "label") { it.copy(label = t.take(40)) } }
            StudioSlider(controller, stringResource(R.string.studio_x), r.x, { v -> update("Area position", "x") { it.copy(x = v.coerceIn(0f, 1f - it.width)) } })
            StudioSlider(controller, stringResource(R.string.studio_y), r.y, { v -> update("Area position", "y") { it.copy(y = v.coerceIn(0f, 1f - it.height)) } })
            StudioSlider(controller, stringResource(R.string.studio_width), r.width, { v -> update("Area size", "w") { it.copy(width = v.coerceIn(0.04f, 1f - it.x)) } }, 0.04f..1f)
            StudioSlider(controller, stringResource(R.string.studio_height), r.height, { v -> update("Area size", "h") { it.copy(height = v.coerceIn(0.04f, 1f - it.y)) } }, 0.04f..1f)
            ActionPicker(controller, r.action, allowExpand = false) { a -> update("Area action", "action") { it.copy(action = a ?: AuraAction.None) } }
        }
        Box(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
            AuraButton(stringResource(R.string.studio_region_add), {
                val next = (art.regions.mapNotNull { it.id.removePrefix("r").toIntOrNull() }.maxOrNull() ?: 0) + 1
                set("Add area", "add") { it + InteractiveRegion("r$next", 0.35f, 0.35f, 0.3f, 0.3f, AuraAction.AskLuma("")) }
                controller.seal()
            }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}
