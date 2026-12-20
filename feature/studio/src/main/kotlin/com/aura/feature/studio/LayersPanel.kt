package com.aura.feature.studio

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.CustomAccessibilityAction
import androidx.compose.ui.semantics.customActions
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.Anchor
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.widgets.widgetTypeIcon
import com.aura.core.widgets.widgetTypeLabel
import kotlin.math.roundToInt

private enum class LayerTab { List, Inspect }

/**
 * Layer Studio: a toolbar of layer commands, the page's layers in draw order (visibility, lock and
 * drag-to-reorder on each row) and an inspector for what is selected.
 */
@Composable
internal fun LayersPanel(controller: StudioController, snap: Boolean, onSnap: (Boolean) -> Unit) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val clipboard by controller.clipboard.collectAsState()
    val config by controller.config.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    val selected = remember(page, selection) { page.drawOrder().asReversed().filter { it.id in selection } }
    var tab by rememberSaveable { mutableStateOf(LayerTab.List) }
    var adding by rememberSaveable { mutableStateOf(false) }
    var savingTemplate by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(selection) { tab = if (selection.isEmpty()) LayerTab.List else LayerTab.Inspect }

    Column(Modifier.fillMaxSize()) {
        LayerToolbar(
            controller = controller,
            draft = draft,
            page = page,
            selected = selected,
            canPaste = clipboard.isNotEmpty(),
            snap = snap,
            onSnap = onSnap,
            homeLocked = config.home.lockLayout,
            onAdd = { adding = true },
            onSaveTemplate = { savingTemplate = true },
        )
        Box(Modifier.padding(horizontal = 20.dp, vertical = 4.dp)) {
            AuraSegmented(
                listOf(stringResource(R.string.studio_layers_tab_list), stringResource(R.string.studio_layers_tab_inspect)),
                tab.ordinal, { tab = LayerTab.entries[it] },
            )
        }
        Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState())) {
            when (tab) {
                LayerTab.List -> LayerList(controller, page, selection)
                LayerTab.Inspect -> when {
                    selected.size == 1 -> LayerInspector(controller, draft, page, selected.first())
                    selected.size > 1 -> MultiInspector(controller, selected)
                    else -> PanelNote(stringResource(R.string.studio_nothing_selected), Modifier.padding(vertical = 16.dp))
                }
            }
            Spacer(Modifier.height(24.dp))
        }
    }
    if (adding) AddElementSheet(controller) { adding = false }
    if (savingTemplate) {
        NameDialog(stringResource(R.string.studio_save_template), selected.firstOrNull()?.let { layerTitle(it) }.orEmpty(), { savingTemplate = false }) {
            controller.saveSelectionAsTemplate(it)
        }
    }
}

@Composable
private fun LayerToolbar(
    controller: StudioController,
    draft: ThemeSpec,
    page: PageSpec,
    selected: List<LayerSpec>,
    canPaste: Boolean,
    snap: Boolean,
    onSnap: (Boolean) -> Unit,
    homeLocked: Boolean,
    onAdd: () -> Unit,
    onSaveTemplate: () -> Unit,
) {
    val any = selected.isNotEmpty()
    val copyable = selected.any { it.isCopyable }
    val allLocked = any && selected.all { it.locked }
    val allHidden = any && selected.all { !it.visible }
    val isGroup = selected.any { it.kind == LayerKind.Group }
    val groupable = selected.count { it.groupId == null && it.kind != LayerKind.Group && !it.frame.coversPage } >= 2
    var arrangeMenu by remember { mutableStateOf(false) }
    var alignMenu by remember { mutableStateOf(false) }
    var moreMenu by remember { mutableStateOf(false) }
    Row(
        Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 10.dp, vertical = 2.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        AuraIconButton(AuraIcons.Plus, stringResource(R.string.studio_add), onAdd, tint = Aura.colors.primary, background = Aura.colors.primary.copy(alpha = 0.14f), size = 44.dp, iconSize = 22.dp)
        Spacer(Modifier.width(4.dp))
        ToolButton(AuraIcons.Copy, stringResource(R.string.studio_duplicate), copyable) { controller.duplicateSelection() }
        ToolButton(AuraIcons.Trash, stringResource(R.string.studio_delete), any) { controller.deleteSelection() }
        if (isGroup) ToolButton(AuraIcons.Split, stringResource(R.string.studio_ungroup), true) { controller.ungroupSelection() }
        else ToolButton(AuraIcons.Group, stringResource(R.string.studio_group_selection), groupable) { controller.groupSelection() }
        Box {
            ToolButton(AuraIcons.Layers, stringResource(R.string.studio_arrange), any) { arrangeMenu = true }
            AuraDropdown(
                arrangeMenu, { arrangeMenu = false },
                listOf(
                    MenuEntry(stringResource(R.string.studio_arrange_front), AuraIcons.ChevronUp) { controller.arrange(StudioController.Arrange.Front) },
                    MenuEntry(stringResource(R.string.studio_arrange_forward), AuraIcons.ChevronUp) { controller.arrange(StudioController.Arrange.Forward) },
                    MenuEntry(stringResource(R.string.studio_arrange_backward), AuraIcons.ChevronDown) { controller.arrange(StudioController.Arrange.Backward) },
                    MenuEntry(stringResource(R.string.studio_arrange_back), AuraIcons.ChevronDown) { controller.arrange(StudioController.Arrange.Back) },
                ),
            )
        }
        Box {
            ToolButton(AuraIcons.Align, stringResource(R.string.studio_align), any) { alignMenu = true }
            AuraDropdown(
                alignMenu, { alignMenu = false },
                alignEntries(controller, selected.size),
            )
        }
        ToolButton(if (allLocked) AuraIcons.Unlock else AuraIcons.Lock, stringResource(if (allLocked) R.string.studio_unlock else R.string.studio_lock), any) {
            selected.forEach { controller.setLocked(it.id, !allLocked) }
        }
        ToolButton(if (allHidden) AuraIcons.Eye else AuraIcons.EyeOff, stringResource(if (allHidden) R.string.studio_show else R.string.studio_hide), any) {
            selected.forEach { controller.setVisible(it.id, allHidden) }
        }
        AuraIconButton(
            AuraIcons.ViewGrid, stringResource(if (snap) R.string.studio_snap_on else R.string.studio_snap_off), { onSnap(!snap) },
            tint = if (snap) Aura.colors.primary else Aura.colors.onSurfaceMuted,
            background = if (snap) Aura.colors.primary.copy(alpha = 0.12f) else null, size = 44.dp, iconSize = 22.dp,
        )
        Box {
            ToolButton(AuraIcons.More, stringResource(R.string.studio_more), true) { moreMenu = true }
            val otherPages = draft.scene.pages.filter { it.id != page.id }
            AuraDropdown(
                moreMenu, { moreMenu = false },
                buildList {
                    add(MenuEntry(stringResource(R.string.studio_cut), AuraIcons.Cut, enabled = copyable) { controller.copySelection(); controller.deleteSelection() })
                    add(MenuEntry(stringResource(R.string.studio_copy), AuraIcons.Copy, enabled = copyable) { controller.copySelection() })
                    add(MenuEntry(stringResource(R.string.studio_paste), AuraIcons.Paste, enabled = canPaste) { controller.paste() })
                    add(MenuEntry(stringResource(R.string.studio_select_all), AuraIcons.Check) { controller.selectAll() })
                    add(MenuEntry(stringResource(R.string.studio_save_template), AuraIcons.Library, enabled = copyable) { onSaveTemplate() })
                    otherPages.forEach { p ->
                        add(MenuEntry(stringResource(R.string.studio_move_to_page, p.name), AuraIcons.External, enabled = any) { controller.moveSelectionToPage(p.id) })
                    }
                    val pageLocked = page.layers.isNotEmpty() && page.layers.all { it.locked }
                    add(MenuEntry(stringResource(if (pageLocked) R.string.studio_unlock_page else R.string.studio_lock_page), if (pageLocked) AuraIcons.Unlock else AuraIcons.Lock) { controller.lockPage(!pageLocked) })
                    add(MenuEntry(stringResource(if (homeLocked) R.string.studio_home_unlock else R.string.studio_home_lock), AuraIcons.Home) { controller.setHomeLayoutLocked(!homeLocked) })
                },
            )
        }
    }
}

@Composable
private fun alignEntries(controller: StudioController, count: Int): List<MenuEntry> = listOf(
    MenuEntry(stringResource(R.string.studio_align_start)) { controller.align(SceneOps.Align.Start) },
    MenuEntry(stringResource(R.string.studio_align_center_h)) { controller.align(SceneOps.Align.CenterHorizontal) },
    MenuEntry(stringResource(R.string.studio_align_end)) { controller.align(SceneOps.Align.End) },
    MenuEntry(stringResource(R.string.studio_align_top)) { controller.align(SceneOps.Align.Top) },
    MenuEntry(stringResource(R.string.studio_align_center_v)) { controller.align(SceneOps.Align.CenterVertical) },
    MenuEntry(stringResource(R.string.studio_align_bottom)) { controller.align(SceneOps.Align.Bottom) },
    MenuEntry(stringResource(R.string.studio_distribute_h), enabled = count >= 3) { controller.distribute(true) },
    MenuEntry(stringResource(R.string.studio_distribute_v), enabled = count >= 3) { controller.distribute(false) },
)

@Composable
private fun ToolButton(icon: ImageVector, label: String, enabled: Boolean, onClick: () -> Unit) {
    AuraIconButton(icon, label, onClick, enabled = enabled, size = 44.dp, iconSize = 22.dp)
}

// -- Layer list -------------------------------------------------------------------------------

/** Every layer of the page, topmost first. Rows reorder by dragging their handle. */
@Composable
private fun LayerList(controller: StudioController, page: PageSpec, selection: Set<String>) {
    val order = remember(page) { page.drawOrder().asReversed() }
    if (order.isEmpty()) {
        PanelNote(stringResource(R.string.studio_layers_empty), Modifier.padding(vertical = 16.dp))
        return
    }
    var dragging by remember { mutableStateOf<String?>(null) }
    var dragOffset by remember { mutableFloatStateOf(0f) }
    var rowHeight by remember { mutableIntStateOf(1) }
    val groups = remember(page) { page.layers.filter { it.kind == LayerKind.Group }.associateBy { it.id } }
    val last = order.lastIndex
    // The list is topmost-first; the controller counts from the bottom of the draw order.
    fun moveTo(id: String, from: Int, to: Int) {
        val target = to.coerceIn(0, last)
        if (target != from) controller.reorder(id, last - target)
    }
    Column(Modifier.fillMaxWidth()) {
        order.forEachIndexed { index, layer ->
            key(layer.id) {
                val isDragging = dragging == layer.id
                val moveUp = stringResource(R.string.studio_move_up)
                val moveDown = stringResource(R.string.studio_move_down)
                LayerRow(
                    layer = layer,
                    groupName = layer.groupId?.let { groups[it] }?.let { layerTitle(it) },
                    selected = layer.id in selection,
                    dragging = isDragging,
                    modifier = Modifier
                        .onSizeChanged { rowHeight = it.height.coerceAtLeast(1) }
                        .zIndex(if (isDragging) 1f else 0f)
                        .graphicsLayer { translationY = if (isDragging) dragOffset else 0f }
                        .semantics {
                            customActions = listOfNotNull(
                                if (index > 0) CustomAccessibilityAction(moveUp) { moveTo(layer.id, index, index - 1); true } else null,
                                if (index < last) CustomAccessibilityAction(moveDown) { moveTo(layer.id, index, index + 1); true } else null,
                            )
                        },
                    handle = Modifier.pointerInput(layer.id, index, last) {
                        detectVerticalDragGestures(
                            onDragStart = { dragging = layer.id; dragOffset = 0f },
                            onDragEnd = {
                                moveTo(layer.id, index, index + (dragOffset / rowHeight).roundToInt())
                                dragging = null; dragOffset = 0f
                            },
                            onDragCancel = { dragging = null; dragOffset = 0f },
                        ) { change, dy -> change.consume(); dragOffset += dy }
                    },
                    onClick = { controller.select(layer.id) },
                    onLongClick = { controller.select(layer.id, additive = true) },
                    onToggleVisible = { controller.setVisible(layer.id, !layer.visible) },
                    onToggleLock = { controller.setLocked(layer.id, !layer.locked) },
                )
            }
        }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun LayerRow(
    layer: LayerSpec,
    groupName: String?,
    selected: Boolean,
    dragging: Boolean,
    modifier: Modifier,
    handle: Modifier,
    onClick: () -> Unit,
    onLongClick: () -> Unit,
    onToggleVisible: () -> Unit,
    onToggleLock: () -> Unit,
) {
    val c = Aura.colors
    val background = when {
        dragging -> c.surfaceElevated
        selected -> c.primary.copy(alpha = if (c.isDark) 0.16f else 0.1f)
        else -> Color.Transparent
    }
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 60.dp)
            .padding(horizontal = 8.dp, vertical = 2.dp)
            .clip(RoundedCornerShape(18.dp))
            .background(background)
            .combinedClickable(onClick = onClick, onLongClick = onLongClick)
            .semantics { this.selected = selected }
            .padding(start = if (layer.groupId != null) 26.dp else 10.dp, end = 2.dp, top = 6.dp, bottom = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconBadge(layerIcon(layer), kindColor(layer.kind), size = 36.dp)
        Column(Modifier.weight(1f).padding(start = 12.dp)) {
            Text(
                layerTitle(layer), style = Aura.typography.title,
                color = if (layer.visible) c.onSurface else c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            Text(
                groupName?.let { stringResource(R.string.studio_layer_in_group, it) } ?: kindLabel(layer.kind),
                style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
        }
        AuraIconButton(
            if (layer.visible) AuraIcons.Eye else AuraIcons.EyeOff,
            stringResource(if (layer.visible) R.string.studio_hide else R.string.studio_show), onToggleVisible,
            tint = if (layer.visible) c.onSurfaceMuted else c.warning, size = 40.dp, iconSize = 20.dp,
        )
        AuraIconButton(
            if (layer.locked) AuraIcons.Lock else AuraIcons.Unlock,
            stringResource(if (layer.locked) R.string.studio_unlock else R.string.studio_lock), onToggleLock,
            tint = if (layer.locked) c.primary else c.onSurfaceMuted, size = 40.dp, iconSize = 20.dp,
        )
        Box(handle.size(40.dp), contentAlignment = Alignment.Center) {
            Icon(AuraIcons.Drag, stringResource(R.string.studio_drag_reorder), Modifier.size(20.dp), tint = c.onSurfaceMuted)
        }
    }
}

/** A readable name for a layer: its own name, or one derived from what it shows. */
@Composable
internal fun layerTitle(layer: LayerSpec): String {
    if (layer.hasOwnName) return layer.name
    return when (val c = layer.content) {
        is LayerContent.Widget -> widgetTypeLabel(c.widget.type)
        is LayerContent.Text -> c.text.ifBlank { stringResource(R.string.studio_add_text) }
        is LayerContent.Artwork -> painterLabel(c.painter)
        is LayerContent.Effect -> effectLabel(c.effect)
        is LayerContent.Gradient -> stringResource(R.string.studio_layer_gradient)
        is LayerContent.Solid -> stringResource(if (layer.clip != null && !layer.frame.coversPage) R.string.studio_add_shape else R.string.studio_layer_solid)
        is LayerContent.Image -> stringResource(R.string.studio_add_picture)
        is LayerContent.Light -> stringResource(R.string.studio_add_light)
        is LayerContent.AppWidget -> c.label.ifBlank { stringResource(R.string.studio_add_android_widget) }
        is LayerContent.App -> c.label ?: c.packageName
        LayerContent.Group -> stringResource(R.string.studio_group)
    }
}

/**
 * False for blank names and for the internal keys built-in themes and older versions used as
 * names ("AppDock", "world.forest", "Fireflies", "Background"), so those layers are called by what
 * they show, in the user's language.
 */
internal val LayerSpec.hasOwnName: Boolean
    get() {
        val n = name.trim()
        if (n.isEmpty()) return false
        return when (val c = content) {
            is LayerContent.Widget -> n != c.widget.type.name
            is LayerContent.Artwork -> n != c.painter
            is LayerContent.Effect -> n != c.effect.name
            is LayerContent.Gradient, is LayerContent.Solid -> !(frame.coversPage && n == "Background")
            else -> true
        }
    }

internal fun layerIcon(layer: LayerSpec): ImageVector = when (val c = layer.content) {
    is LayerContent.Widget -> widgetTypeIcon(c.widget.type)
    is LayerContent.Text -> AuraIcons.Text
    is LayerContent.Artwork -> AuraIcons.Palette
    is LayerContent.Effect -> AuraIcons.Particles
    is LayerContent.Gradient, is LayerContent.Solid -> AuraIcons.Image
    is LayerContent.Image -> AuraIcons.Image
    is LayerContent.Light -> AuraIcons.Bulb
    is LayerContent.AppWidget -> AuraIcons.Widgets
    is LayerContent.App -> AuraIcons.Apps
    LayerContent.Group -> AuraIcons.Group
}

@Composable
private fun kindColor(kind: LayerKind): Color = when (kind) {
    LayerKind.Background -> Aura.colors.blue
    LayerKind.Artwork -> Aura.colors.violet
    LayerKind.Light -> Aura.colors.warm
    LayerKind.Widget -> Aura.colors.primary
    LayerKind.Interactive -> Aura.colors.emerald
    LayerKind.Effect -> Aura.colors.rose
    LayerKind.Group -> Aura.colors.secondary
}

@Composable
internal fun kindLabel(kind: LayerKind): String = stringResource(
    when (kind) {
        LayerKind.Background -> R.string.studio_kind_background
        LayerKind.Artwork -> R.string.studio_kind_artwork
        LayerKind.Light -> R.string.studio_kind_light
        LayerKind.Widget -> R.string.studio_kind_widget
        LayerKind.Interactive -> R.string.studio_kind_interactive
        LayerKind.Effect -> R.string.studio_kind_effect
        LayerKind.Group -> R.string.studio_kind_group
    },
)

// -- Inspector --------------------------------------------------------------------------------

@Composable
private fun LayerInspector(controller: StudioController, theme: ThemeSpec, page: PageSpec, layer: LayerSpec) {
    var renaming by rememberSaveable(layer.id) { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 8.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        IconBadge(layerIcon(layer), kindColor(layer.kind))
        Column(Modifier.weight(1f).padding(start = 12.dp)) {
            Text(layerTitle(layer), style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(kindLabel(layer.kind), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
        }
        AuraIconButton(AuraIcons.Edit, stringResource(R.string.studio_rename_layer), { renaming = true }, size = 44.dp, iconSize = 20.dp)
        AuraIconButton(
            if (layer.locked) AuraIcons.Lock else AuraIcons.Unlock, stringResource(if (layer.locked) R.string.studio_unlock else R.string.studio_lock),
            { controller.setLocked(layer.id, !layer.locked) }, tint = if (layer.locked) Aura.colors.primary else Aura.colors.onSurface, size = 44.dp, iconSize = 20.dp,
        )
        AuraIconButton(
            if (layer.visible) AuraIcons.Eye else AuraIcons.EyeOff, stringResource(if (layer.visible) R.string.studio_hide else R.string.studio_show),
            { controller.setVisible(layer.id, !layer.visible) }, size = 44.dp, iconSize = 20.dp,
        )
    }
    if (layer.locked) PanelNote(stringResource(R.string.studio_locked_note))
    ContentEditor(controller, theme, layer)
    if (layer.kind != LayerKind.Group || !layer.frame.coversPage) FrameEditor(controller, page, layer)
    AppearanceEditor(controller, layer)
    if (renaming) NameDialog(stringResource(R.string.studio_rename_layer), layerTitle(layer), { renaming = false }) { controller.renameLayer(layer.id, it) }
}

@Composable
private fun FrameEditor(controller: StudioController, page: PageSpec, layer: LayerSpec) {
    val frame = layer.frame
    val canCover = layer.isDecorative || layer.content is LayerContent.Image
    val pageHeight = remember(page, layer, controller.metrics) { controller.heights(page).of(layer) }
    var keepAspect by rememberSaveable { mutableStateOf(false) }
    val editable = !layer.locked
    PanelSection(stringResource(R.string.studio_position)) {
        if (canCover) {
            ToggleRow(
                stringResource(R.string.studio_fill_page), frame.coversPage, { controller.setFullPage(layer.id, it) },
                subtitle = stringResource(R.string.studio_fill_page_note), enabled = editable,
            )
        }
        if (frame.coversPage) return@PanelSection
        fun set(f: Frame) = controller.setFrame(layer.id, f)
        val percent: (Float) -> String = { "${(it * 100).roundToInt()}%" }
        StudioSlider(controller, stringResource(R.string.studio_x), frame.x, { set(frame.copy(x = it)) }, -0.5f..1.5f, percent, enabled = editable)
        val yRange = if (frame.anchor == Anchor.Center) -pageHeight / 2f..pageHeight / 2f else -0.2f..pageHeight
        StudioSlider(controller, stringResource(R.string.studio_y), frame.y, { set(frame.copy(y = it)) }, yRange, percent, enabled = editable)
        StudioSlider(
            controller, stringResource(R.string.studio_width), frame.width,
            { w -> set(if (keepAspect && frame.width > 0f) frame.copy(width = w, height = frame.height * w / frame.width) else frame.copy(width = w)) },
            0.03f..1.5f, percent, enabled = editable,
        )
        StudioSlider(
            controller, stringResource(R.string.studio_height), frame.height,
            { h -> set(if (keepAspect && frame.height > 0f) frame.copy(height = h, width = frame.width * h / frame.height) else frame.copy(height = h)) },
            0.03f..maxOf(0.5f, pageHeight), percent, enabled = editable,
        )
        ToggleRow(stringResource(R.string.studio_keep_aspect), keepAspect, { keepAspect = it }, enabled = editable)
        SegmentedChoice(
            stringResource(R.string.studio_anchor), Anchor.entries, frame.anchor,
            { stringResource(when (it) { Anchor.Top -> R.string.studio_anchor_top; Anchor.Center -> R.string.studio_anchor_center; Anchor.Bottom -> R.string.studio_anchor_bottom }) },
        ) { controller.setAnchor(layer.id, it) }
        NudgePad(controller, editable)
    }
}

/** Arrow buttons that move the selection one percent of the page width at a time. */
@Composable
private fun NudgePad(controller: StudioController, enabled: Boolean) {
    // Positions are stored left-to-right; in RTL "start" is on the right, so flip the arrows' meaning.
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val step = 0.01f
    Row(
        Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        Text(stringResource(R.string.studio_nudge), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
        AuraIconButton(AuraIcons.ChevronLeft, stringResource(R.string.studio_nudge_left), { controller.nudge(if (rtl) step else -step, 0f) }, enabled = enabled, size = 44.dp, background = Aura.colors.surface.copy(alpha = 0.6f))
        AuraIconButton(AuraIcons.ChevronUp, stringResource(R.string.studio_nudge_up), { controller.nudge(0f, -step) }, enabled = enabled, size = 44.dp, background = Aura.colors.surface.copy(alpha = 0.6f))
        AuraIconButton(AuraIcons.ChevronDown, stringResource(R.string.studio_nudge_down), { controller.nudge(0f, step) }, enabled = enabled, size = 44.dp, background = Aura.colors.surface.copy(alpha = 0.6f))
        AuraIconButton(AuraIcons.ChevronRight, stringResource(R.string.studio_nudge_right), { controller.nudge(if (rtl) -step else step, 0f) }, enabled = enabled, size = 44.dp, background = Aura.colors.surface.copy(alpha = 0.6f))
    }
}

@Composable
private fun AppearanceEditor(controller: StudioController, layer: LayerSpec) {
    val id = layer.id
    PanelSection(stringResource(R.string.studio_appearance)) {
        StudioSlider(controller, stringResource(R.string.studio_opacity), layer.opacity, { v -> controller.updateLayer(id, "Opacity", "opacity:$id") { it.copy(opacity = v) } })
        if (!layer.frame.coversPage && layer.kind != LayerKind.Group) {
            StudioSlider(
                controller, stringResource(R.string.studio_rotation), layer.rotation,
                { v -> controller.updateLayer(id, "Rotate", "rotation:$id") { it.copy(rotation = if (kotlin.math.abs(v) < 2f) 0f else v) } },
                -180f..180f, { "${it.roundToInt()}°" }, enabled = !layer.locked,
            )
        }
        StudioSlider(
            controller, stringResource(R.string.studio_parallax), layer.parallax,
            { v -> controller.updateLayer(id, "Depth movement", "parallax:$id") { it.copy(parallax = v) } },
        )
        if (layer.kind != LayerKind.Widget && layer.kind != LayerKind.Group && layer.content !is LayerContent.App) {
            ChoiceChips(
                stringResource(R.string.studio_blend), LayerBlend.entries, layer.blend, { blendLabel(it) },
                { b -> controller.updateLayer(id, "Blending") { it.copy(blend = b) } },
            )
            if (layer.blend == LayerBlend.Plus || layer.blend == LayerBlend.Screen) PanelNote(stringResource(R.string.studio_blend_light_note))
        }
        ToggleRow(
            stringResource(R.string.studio_mirror_rtl), layer.mirrorInRtl,
            { v -> controller.updateLayer(id, "Mirroring") { it.copy(mirrorInRtl = v) } },
        )
    }
}

@Composable
internal fun blendLabel(blend: LayerBlend): String = stringResource(
    when (blend) {
        LayerBlend.Normal -> R.string.studio_blend_normal
        LayerBlend.Plus -> R.string.studio_blend_plus
        LayerBlend.Screen -> R.string.studio_blend_screen
        LayerBlend.Multiply -> R.string.studio_blend_multiply
        LayerBlend.Overlay -> R.string.studio_blend_overlay
    },
)

/** Several layers at once: shared opacity, alignment and the commands that apply to all of them. */
@Composable
private fun MultiInspector(controller: StudioController, layers: List<LayerSpec>) {
    Text(
        pluralStringResource(R.plurals.studio_selected_count, layers.size, layers.size),
        Modifier.padding(horizontal = 20.dp, vertical = 10.dp), style = Aura.typography.title, color = Aura.colors.onSurface,
    )
    val opacity = layers.map { it.opacity }.average().toFloat()
    StudioSlider(controller, stringResource(R.string.studio_opacity), opacity, { v -> controller.updateSelection("Opacity", "opacity:selection") { it.copy(opacity = v) } })
    PanelSection(stringResource(R.string.studio_align)) {
        ChoiceChips(
            null, AlignChoices, null, { stringResource(it.first) },
            { choice -> choice.second?.let { controller.align(it) } ?: controller.distribute(choice == AlignChoices[6]) },
        )
        if (layers.size < 3) PanelNote(stringResource(R.string.studio_distribute_note))
    }
}

private val AlignChoices: List<Pair<Int, SceneOps.Align?>> = listOf(
    R.string.studio_align_start to SceneOps.Align.Start,
    R.string.studio_align_center_h to SceneOps.Align.CenterHorizontal,
    R.string.studio_align_end to SceneOps.Align.End,
    R.string.studio_align_top to SceneOps.Align.Top,
    R.string.studio_align_center_v to SceneOps.Align.CenterVertical,
    R.string.studio_align_bottom to SceneOps.Align.Bottom,
    R.string.studio_distribute_h to null,
    R.string.studio_distribute_v to null,
)
