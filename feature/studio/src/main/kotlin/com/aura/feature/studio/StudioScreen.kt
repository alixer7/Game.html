package com.aura.feature.studio

import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.exclude
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.scene.rememberDayPhase
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.theme.MaterialRoles
import kotlinx.coroutines.delay

/** Dialogs the top bar opens. */
private enum class StudioDialog { SaveAs, Rename }

/**
 * Aura Design Studio: the page being designed on a canvas above a panel of modules (layers,
 * widgets, wallpaper, colour, lighting, materials, shapes, motion, interaction and the theme
 * library). The Studio's own controls keep the look the theme had when the session began, so they
 * stay readable whatever is being tried on the canvas.
 */
@Composable
fun StudioScreen(
    controller: StudioController,
    modifier: Modifier = Modifier,
    argument: String? = null,
    argumentKey: Long = 0L,
    onBack: () -> Unit,
) {
    DisposableEffect(controller) {
        controller.open(argument)
        onDispose { controller.close() }
    }
    var lastKey by remember { mutableStateOf(argumentKey) }
    LaunchedEffect(argumentKey) {
        if (argumentKey != lastKey) { lastKey = argumentKey; controller.handleArgument(argument) }
    }
    val chrome by controller.sessionStart.collectAsState()
    val quality = Aura.theme.quality
    AuraTheme(chrome, quality = quality) {
        AuraBackground(modifier.fillMaxSize()) {
            StudioContent(controller, onBack)
        }
    }
}

@Composable
private fun StudioContent(controller: StudioController, onBack: () -> Unit) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val guides by controller.guides.collectAsState()
    val module by controller.module.collectAsState()
    val history by controller.historyState.collectAsState()
    val preview by controller.preview.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    val now by rememberDayPhase()
    var dayPhase by rememberSaveable { mutableStateOf<Float?>(null) }
    var canvasMode by rememberSaveable { mutableStateOf(CanvasMode.Theme) }
    var showInterface by rememberSaveable { mutableStateOf(true) }
    var snap by rememberSaveable { mutableStateOf(true) }
    var expanded by rememberSaveable { mutableStateOf(false) }
    var dialog by rememberSaveable { mutableStateOf<StudioDialog?>(null) }
    var menu by remember { mutableStateOf(false) }
    var message by remember { mutableStateOf<String?>(null) }
    val context = LocalContext.current

    val exportLauncher = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri: Uri? ->
        uri?.let { controller.exportTheme(it) }
    }
    val importLauncher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri: Uri? ->
        uri?.let { controller.importTheme(it, apply = true) }
    }

    LaunchedEffect(controller) {
        controller.messages.collect { m ->
            message = messageText(context, m)
            delay(2600)
            message = null
        }
    }

    BackHandler(enabled = selection.isNotEmpty() || preview != null) {
        if (preview != null) controller.previewTheme(null) else controller.select(null)
    }

    // The keyboard lifts the panel (whose own padding already covers the navigation bar).
    Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.ime.exclude(WindowInsets.navigationBars))) {
        AuraTopBar(
            title = stringResource(R.string.studio_title),
            subtitle = draft.name + if (controller.isModified(draft)) " · " + stringResource(R.string.studio_unsaved) else "",
            onBack = onBack,
        ) {
            AuraIconButton(AuraIcons.Undo, history.undoLabel?.let { stringResource(R.string.studio_undo_label, it) } ?: stringResource(R.string.studio_undo), controller::undo, enabled = history.canUndo)
            AuraIconButton(AuraIcons.Redo, history.redoLabel?.let { stringResource(R.string.studio_redo_label, it) } ?: stringResource(R.string.studio_redo), controller::redo, enabled = history.canRedo)
            Box {
                AuraIconButton(AuraIcons.More, stringResource(R.string.studio_more), { menu = true })
                AuraDropdown(
                    menu, { menu = false },
                    listOf(
                        MenuEntry(stringResource(R.string.studio_save), AuraIcons.Download) { controller.saveToLibrary() },
                        MenuEntry(stringResource(R.string.studio_save_as), AuraIcons.Copy) { dialog = StudioDialog.SaveAs },
                        MenuEntry(stringResource(R.string.studio_rename_theme), AuraIcons.Edit) { dialog = StudioDialog.Rename },
                        MenuEntry(stringResource(R.string.studio_checkpoint_now), AuraIcons.History) { controller.saveCheckpoint() },
                        MenuEntry(stringResource(R.string.studio_export), AuraIcons.Upload) { exportLauncher.launch(fileName(draft.name)) },
                        MenuEntry(stringResource(R.string.studio_import), AuraIcons.Download) { importLauncher.launch(arrayOf("application/json", "text/plain", "application/octet-stream")) },
                        MenuEntry(stringResource(R.string.studio_revert_session), AuraIcons.Refresh) { controller.revertToSessionStart() },
                        MenuEntry(stringResource(if (showInterface) R.string.studio_hide_interface else R.string.studio_show_interface), if (showInterface) AuraIcons.EyeOff else AuraIcons.Eye) { showInterface = !showInterface },
                    ),
                )
            }
        }
        PageStrip(controller, draft.scene.pages.map { it.id to it.name }, pageId, draft.scene.pages.getOrNull(draft.scene.homePage)?.id)

        BoxWithConstraints(Modifier.fillMaxWidth().weight(1f)) {
            val shownTheme = preview ?: draft
            val shownPage = preview?.let { StudioController.pageOf(it, StudioController.homePageId(it)) } ?: page
            StudioCanvas(
                controller, shownTheme, shownPage, if (preview == null) selection else emptySet(), guides,
                Modifier.fillMaxSize().padding(vertical = 6.dp),
                interactive = preview == null,
                mode = canvasMode,
                dayPhase = dayPhase ?: now,
                showInterface = showInterface,
                snap = snap,
            )
            // Light / dark preview of the canvas, beside the page rather than in the crowded top bar.
            AuraIconButton(
                when (canvasMode) { CanvasMode.Theme -> AuraIcons.Palette; CanvasMode.Light -> AuraIcons.Sun; CanvasMode.Dark -> AuraIcons.Moon },
                stringResource(
                    when (canvasMode) {
                        CanvasMode.Theme -> R.string.studio_canvas_theme
                        CanvasMode.Light -> R.string.studio_canvas_light
                        CanvasMode.Dark -> R.string.studio_canvas_dark
                    },
                ),
                { canvasMode = CanvasMode.entries[(canvasMode.ordinal + 1) % CanvasMode.entries.size] },
                modifier = Modifier.align(Alignment.TopEnd).padding(8.dp),
                background = Aura.colors.surfaceElevated.copy(alpha = 0.72f),
            )
            StudioToast(message, Modifier.align(Alignment.BottomCenter).padding(bottom = 12.dp))
            if (preview != null) PreviewBanner(controller, preview!!.name, Modifier.align(Alignment.TopCenter))
        }

        StudioPanel(
            controller = controller,
            module = module,
            expanded = expanded,
            onToggleExpanded = { expanded = !expanded },
            snap = snap,
            onSnap = { snap = it },
            dayPhase = dayPhase,
            onDayPhase = { dayPhase = it },
        )
    }

    when (dialog) {
        StudioDialog.SaveAs -> NameDialog(stringResource(R.string.studio_save_as), draft.name, { dialog = null }) { controller.saveToLibrary(it) }
        StudioDialog.Rename -> NameDialog(stringResource(R.string.studio_rename_theme), draft.name, { dialog = null }) { controller.renameDesign(it) }
        null -> Unit
    }
}

private fun fileName(name: String): String =
    name.trim().replace(Regex("[^\\p{L}\\p{N} _-]"), "").replace(' ', '-').ifBlank { "aura-theme" } + ".aura-theme.json"

/** A short confirmation that fades in over the canvas and announces itself to TalkBack. */
@Composable
private fun StudioToast(message: String?, modifier: Modifier) {
    var shown by remember { mutableStateOf("") }
    if (message != null) shown = message
    AnimatedVisibility(message != null, modifier, enter = fadeIn(), exit = fadeOut()) {
        Text(
            shown,
            Modifier
                .clip(RoundedCornerShape(50))
                .background(Aura.colors.surfaceElevated)
                .padding(horizontal = 16.dp, vertical = 10.dp)
                .semantics { liveRegion = LiveRegionMode.Polite },
            style = Aura.typography.label, color = Aura.colors.onSurface,
        )
    }
}

@Composable
private fun PreviewBanner(controller: StudioController, name: String, modifier: Modifier) {
    Row(
        modifier.padding(top = 10.dp).clip(RoundedCornerShape(50)).background(Aura.colors.surfaceElevated).padding(start = 16.dp, end = 4.dp, top = 4.dp, bottom = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(stringResource(R.string.studio_previewing, name), style = Aura.typography.label, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.width(180.dp))
        AuraIconButton(AuraIcons.Close, stringResource(R.string.studio_close_preview), { controller.previewTheme(null) }, size = 40.dp, iconSize = 20.dp)
    }
}

@Composable
internal fun NameDialog(title: String, initial: String, onDismiss: () -> Unit, onConfirm: (String) -> Unit) {
    var text by rememberSaveable { mutableStateOf(initial) }
    AuraDialog(
        onDismissRequest = onDismiss, title = title, confirmText = stringResource(R.string.studio_ok),
        onConfirm = { if (text.isNotBlank()) { onConfirm(text.trim()); onDismiss() } },
    ) {
        AuraTextField(text, { text = it.take(80) }, placeholder = stringResource(R.string.studio_name_hint))
    }
}

/** The pages of the theme: tap to edit one, long-press for its actions, + to add a page. */
@Composable
private fun PageStrip(controller: StudioController, pages: List<Pair<String, String>>, current: String, home: String?) {
    var menuFor by remember { mutableStateOf<String?>(null) }
    var renaming by rememberSaveable { mutableStateOf<String?>(null) }
    var saving by rememberSaveable { mutableStateOf<String?>(null) }
    var adding by rememberSaveable { mutableStateOf(false) }
    Row(
        Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 2.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically,
    ) {
        pages.forEachIndexed { index, (id, name) ->
            val selected = id == current
            Box {
                @OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
                Row(
                    Modifier
                        .clip(RoundedCornerShape(50))
                        .background(if (selected) Aura.colors.primary.copy(alpha = 0.18f) else Aura.colors.surface.copy(alpha = 0.6f))
                        .combinedClickable(onClick = { controller.selectPage(id) }, onLongClick = { controller.selectPage(id); menuFor = id })
                        .semantics { role = Role.Tab; this.selected = selected }
                        .padding(horizontal = 14.dp, vertical = 9.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    if (id == home) {
                        Icon(AuraIcons.Home, stringResource(R.string.studio_home_page), Modifier.size(16.dp), tint = Aura.colors.primary)
                        Spacer(Modifier.width(6.dp))
                    }
                    Text(name, style = Aura.typography.label, color = if (selected) Aura.colors.primary else Aura.colors.onSurface, maxLines = 1)
                }
                AuraDropdown(
                    menuFor == id, { menuFor = null },
                    listOfNotNull(
                        MenuEntry(stringResource(R.string.studio_page_rename), AuraIcons.Edit) { renaming = id },
                        MenuEntry(stringResource(R.string.studio_page_duplicate), AuraIcons.Copy) { controller.duplicatePage(id) },
                        if (id != home) MenuEntry(stringResource(R.string.studio_page_set_home), AuraIcons.Home) { controller.setHomePage(id) } else null,
                        if (index > 0) MenuEntry(stringResource(R.string.studio_page_move_before), AuraIcons.ChevronLeft) { controller.movePage(id, index - 1) } else null,
                        if (index < pages.lastIndex) MenuEntry(stringResource(R.string.studio_page_move_after), AuraIcons.ChevronRight) { controller.movePage(id, index + 1) } else null,
                        MenuEntry(stringResource(R.string.studio_page_save_template), AuraIcons.Library) { saving = id },
                        MenuEntry(stringResource(R.string.studio_page_delete), AuraIcons.Trash, danger = true, enabled = pages.size > 1) { controller.deletePage(id) },
                    ),
                )
            }
        }
        Box(
            Modifier.size(40.dp).clip(CircleShape).background(Aura.colors.surface.copy(alpha = 0.6f)).clickable { adding = true }
                .semantics { role = Role.Button },
            contentAlignment = Alignment.Center,
        ) { Icon(AuraIcons.Plus, stringResource(R.string.studio_page_add), Modifier.size(20.dp), tint = Aura.colors.onSurface) }
    }
    renaming?.let { id ->
        NameDialog(stringResource(R.string.studio_page_rename), pages.firstOrNull { it.first == id }?.second.orEmpty(), { renaming = null }) { controller.renamePage(id, it) }
    }
    saving?.let { id ->
        NameDialog(stringResource(R.string.studio_page_save_template), pages.firstOrNull { it.first == id }?.second.orEmpty(), { saving = null }) { name ->
            controller.selectPage(id); controller.savePageAsTemplate(name)
        }
    }
    if (adding) AddPageSheet(controller) { adding = false }
}

private val ModuleOrder = StudioModule.entries

@Composable
internal fun moduleLabel(m: StudioModule): String = stringResource(
    when (m) {
        StudioModule.Layers -> R.string.studio_module_layers
        StudioModule.Widgets -> R.string.studio_module_widgets
        StudioModule.Wallpaper -> R.string.studio_module_wallpaper
        StudioModule.Color -> R.string.studio_module_color
        StudioModule.Lighting -> R.string.studio_module_lighting
        StudioModule.Material -> R.string.studio_module_material
        StudioModule.Shapes -> R.string.studio_module_shapes
        StudioModule.Motion -> R.string.studio_module_motion
        StudioModule.Interaction -> R.string.studio_module_interaction
        StudioModule.Themes -> R.string.studio_module_themes
    },
)

private fun moduleIcon(m: StudioModule) = when (m) {
    StudioModule.Layers -> AuraIcons.Layers
    StudioModule.Widgets -> AuraIcons.Widgets
    StudioModule.Wallpaper -> AuraIcons.Image
    StudioModule.Color -> AuraIcons.Palette
    StudioModule.Lighting -> AuraIcons.Bulb
    StudioModule.Material -> AuraIcons.Spark
    StudioModule.Shapes -> AuraIcons.Shapes
    StudioModule.Motion -> AuraIcons.Motion
    StudioModule.Interaction -> AuraIcons.Hand
    StudioModule.Themes -> AuraIcons.Library
}

@Composable
private fun StudioPanel(
    controller: StudioController,
    module: StudioModule,
    expanded: Boolean,
    onToggleExpanded: () -> Unit,
    snap: Boolean,
    onSnap: (Boolean) -> Unit,
    dayPhase: Float?,
    onDayPhase: (Float?) -> Unit,
) {
    val bottom = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    Box(Modifier.fillMaxWidth()) {
        val target: Dp = if (expanded) 560.dp else 360.dp
        val height by animateDpAsState(target + bottom, Aura.motion.spring(com.aura.core.model.theme.MotionCategory.Cards), label = "panel")
        Column(
            Modifier
                .fillMaxWidth()
                .height(height)
                .auraSurface(Aura.theme.material(MaterialRoles.SHEET), RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp)),
        ) {
            Box(
                Modifier.fillMaxWidth().clickable(onClickLabel = stringResource(if (expanded) R.string.studio_panel_collapse else R.string.studio_panel_expand), onClick = onToggleExpanded).padding(vertical = 8.dp),
                contentAlignment = Alignment.Center,
            ) { Box(Modifier.size(width = 40.dp, height = 4.dp).clip(RoundedCornerShape(2.dp)).background(Aura.colors.onSurfaceMuted.copy(alpha = 0.5f))) }
            // The selected module's tab is brought into view when it is off screen (opened from a link,
            // a layer, or Luma), without shifting a row the user is looking at.
            val tabs = rememberLazyListState()
            LaunchedEffect(module) {
                val index = ModuleOrder.indexOf(module).coerceAtLeast(0)
                val info = tabs.layoutInfo
                val item = info.visibleItemsInfo.firstOrNull { it.index == index }
                when {
                    info.visibleItemsInfo.isEmpty() -> tabs.scrollToItem((index - 1).coerceAtLeast(0))
                    item == null || item.offset < info.viewportStartOffset || item.offset + item.size > info.viewportEndOffset ->
                        tabs.animateScrollToItem((index - 1).coerceAtLeast(0))
                }
            }
            LazyRow(
                Modifier.fillMaxWidth(),
                state = tabs,
                contentPadding = PaddingValues(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                items(ModuleOrder, key = { it.name }) { m ->
                    val selected = m == module
                    Row(
                        Modifier
                            .clip(RoundedCornerShape(50))
                            .background(if (selected) Aura.colors.primary.copy(alpha = 0.2f) else androidx.compose.ui.graphics.Color.Transparent)
                            .clickable { controller.showModule(m) }
                            .semantics { role = Role.Tab; this.selected = selected }
                            .padding(horizontal = 12.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Icon(moduleIcon(m), null, Modifier.size(18.dp), tint = if (selected) Aura.colors.primary else Aura.colors.onSurfaceMuted)
                        Spacer(Modifier.width(6.dp))
                        Text(moduleLabel(m), style = Aura.typography.label, color = if (selected) Aura.colors.primary else Aura.colors.onSurface)
                    }
                }
            }
            Box(Modifier.fillMaxWidth().weight(1f).padding(bottom = bottom)) {
                when (module) {
                    StudioModule.Layers -> LayersPanel(controller, snap, onSnap)
                    StudioModule.Widgets -> WidgetsPanel(controller)
                    StudioModule.Wallpaper -> WallpaperPanel(controller, dayPhase, onDayPhase)
                    StudioModule.Color -> ColorPanel(controller)
                    StudioModule.Lighting -> LightingPanel(controller, dayPhase, onDayPhase)
                    StudioModule.Material -> MaterialPanel(controller)
                    StudioModule.Shapes -> ShapesPanel(controller)
                    StudioModule.Motion -> MotionPanel(controller)
                    StudioModule.Interaction -> InteractionPanel(controller)
                    StudioModule.Themes -> ThemesPanel(controller)
                }
            }
        }
    }
}

/** The text for a Studio status message. */
internal fun messageText(context: android.content.Context, m: StudioMessage): String = when (m) {
    is StudioMessage.Saved -> context.getString(R.string.studio_msg_saved, m.name)
    StudioMessage.SaveFailed -> context.getString(R.string.studio_msg_save_failed)
    is StudioMessage.Applied -> context.getString(R.string.studio_msg_applied, m.name)
    is StudioMessage.Exported -> context.getString(R.string.studio_msg_exported, m.name)
    StudioMessage.ExportFailed -> context.getString(R.string.studio_msg_export_failed)
    is StudioMessage.Imported -> if (m.adjusted > 0) context.resources.getQuantityString(R.plurals.studio_msg_imported_adjusted, m.adjusted, m.name, m.adjusted)
        else context.getString(R.string.studio_msg_imported, m.name)
    StudioMessage.ImportFailed -> context.getString(R.string.studio_msg_import_failed)
    StudioMessage.Restored -> context.getString(R.string.studio_msg_restored)
    StudioMessage.RestoreFailed -> context.getString(R.string.studio_msg_restore_failed)
    is StudioMessage.TemplateSaved -> context.getString(R.string.studio_msg_template_saved, m.name)
    StudioMessage.TemplateFailed -> context.getString(R.string.studio_msg_template_failed)
    is StudioMessage.ThemeDeleted -> context.getString(R.string.studio_msg_theme_deleted, m.name)
    StudioMessage.Locked -> context.getString(R.string.studio_msg_locked)
    StudioMessage.LastPage -> context.getString(R.string.studio_msg_last_page)
    StudioMessage.ImageFailed -> context.getString(R.string.studio_msg_image_failed)
    StudioMessage.CheckpointSaved -> context.getString(R.string.studio_msg_checkpoint)
}
