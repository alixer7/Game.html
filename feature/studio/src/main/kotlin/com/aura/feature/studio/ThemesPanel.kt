package com.aura.feature.studio

import android.net.Uri
import android.text.format.DateUtils
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.data.ThemeEntry
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.ThemeSpec

/**
 * Theme Library: saving the design, applying, previewing, duplicating, renaming, importing and
 * exporting complete themes; the recovery checkpoints; and the user's saved templates.
 */
@Composable
internal fun ThemesPanel(controller: StudioController) {
    var tab by rememberSaveable { mutableStateOf(0) }
    Column(Modifier.fillMaxSize()) {
        AuraSegmented(
            listOf(stringResource(R.string.studio_library), stringResource(R.string.studio_recovery), stringResource(R.string.studio_templates)),
            tab, { tab = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp),
        )
        Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState())) {
            when (tab) {
                0 -> LibraryTab(controller)
                1 -> RecoveryTab(controller)
                else -> TemplatesTab(controller)
            }
            Spacer(Modifier.height(24.dp))
        }
    }
}

private fun fileNameFor(name: String): String =
    name.trim().replace(Regex("[^\\p{L}\\p{N} _-]"), "").replace(' ', '-').ifBlank { "aura-theme" } + ".aura-theme.json"

private fun homeOf(theme: ThemeSpec) = StudioController.pageOf(theme, StudioController.homePageId(theme))

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun LibraryTab(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val entries by controller.themeEntries.collectAsState()
    val context = LocalContext.current
    var saveAs by rememberSaveable { mutableStateOf(false) }
    var restoring by rememberSaveable { mutableStateOf(false) }
    var renaming by rememberSaveable { mutableStateOf<String?>(null) }
    var deleting by rememberSaveable { mutableStateOf<String?>(null) }
    var exporting by rememberSaveable { mutableStateOf<String?>(null) }
    val exportLauncher = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri: Uri? ->
        if (uri != null) controller.exportTheme(uri, exporting)
        exporting = null
    }
    val importLauncher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri: Uri? ->
        uri?.let { controller.importTheme(it, apply = false) }
    }
    val modified = remember(draft, entries) { controller.isModified(draft) }
    val original = remember(draft.id, draft.baseId) { controller.original() }
    val differsFromOriginal = remember(draft, original) {
        original != null && original.copy(id = draft.id, name = draft.name, baseId = draft.baseId, builtIn = draft.builtIn, revision = draft.revision) != draft
    }

    PanelSection(stringResource(R.string.studio_current_design)) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            ScenePreview(draft, homeOf(draft), Modifier.size(52.dp, 112.dp))
            Column(Modifier.weight(1f).padding(start = 14.dp)) {
                Text(draft.name, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Text(
                    stringResource(if (modified) R.string.studio_design_unsaved else R.string.studio_design_saved),
                    style = Aura.typography.caption, color = if (modified) Aura.colors.warning else Aura.colors.onSurfaceMuted,
                )
            }
        }
        FlowRow(Modifier.padding(horizontal = 16.dp, vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            AuraButton(stringResource(R.string.studio_save), { controller.saveToLibrary() }, icon = AuraIcons.Check, compact = true, enabled = modified)
            AuraButton(stringResource(R.string.studio_save_as), { saveAs = true }, icon = AuraIcons.Copy, style = AuraButtonStyle.Tonal, compact = true)
            AuraButton(stringResource(R.string.studio_export), { exporting = null; exportLauncher.launch(fileNameFor(draft.name)) }, icon = AuraIcons.Upload, style = AuraButtonStyle.Tonal, compact = true)
            if (differsFromOriginal) {
                AuraButton(stringResource(R.string.studio_restore_original, original!!.name), { restoring = true }, icon = AuraIcons.Refresh, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
    }

    PanelSection(
        stringResource(R.string.studio_themes),
        action = {
            AuraButton(stringResource(R.string.studio_import), { importLauncher.launch(arrayOf("application/json", "text/plain", "application/octet-stream")) }, icon = AuraIcons.Download, style = AuraButtonStyle.Tonal, compact = true)
        },
    ) {
        PanelNote(stringResource(R.string.studio_themes_note))
        entries.forEach { entry ->
            ThemeRow(
                controller, entry, inUse = entry.theme.id == draft.id,
                subtitle = if (entry.builtIn) stringResource(R.string.studio_theme_builtin)
                else stringResource(R.string.studio_theme_saved_on, DateUtils.formatDateTime(context, entry.modifiedMs, DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_ABBREV_MONTH)),
                onRename = { renaming = entry.theme.id },
                onDelete = { deleting = entry.theme.id },
                onExport = { exporting = entry.theme.id; exportLauncher.launch(fileNameFor(entry.theme.name)) },
            )
        }
        PanelNote(stringResource(R.string.studio_export_note))
    }

    if (saveAs) NameDialog(stringResource(R.string.studio_save_as), draft.name, { saveAs = false }) { controller.saveToLibrary(it) }
    renaming?.let { id ->
        NameDialog(stringResource(R.string.studio_rename_theme), entries.firstOrNull { it.theme.id == id }?.theme?.name.orEmpty(), { renaming = null }) { controller.renameTheme(id, it) }
    }
    deleting?.let { id ->
        val name = entries.firstOrNull { it.theme.id == id }?.theme?.name.orEmpty()
        AuraDialog(
            onDismissRequest = { deleting = null }, title = stringResource(R.string.studio_delete_theme_title, name),
            message = stringResource(R.string.studio_delete_theme_message), icon = AuraIcons.Trash,
            confirmText = stringResource(R.string.studio_delete), onConfirm = { controller.deleteTheme(id); deleting = null }, danger = true,
        )
    }
    if (restoring && original != null) {
        AuraDialog(
            onDismissRequest = { restoring = false }, title = stringResource(R.string.studio_restore_original, original.name),
            message = stringResource(R.string.studio_restore_original_message), icon = AuraIcons.Refresh,
            confirmText = stringResource(R.string.studio_restore), onConfirm = { controller.restoreOriginal(); restoring = false },
        )
    }
}

/** One library theme: its home page in miniature, and preview, apply and the other actions. */
@Composable
private fun ThemeRow(
    controller: StudioController,
    entry: ThemeEntry,
    inUse: Boolean,
    subtitle: String,
    onRename: () -> Unit,
    onDelete: () -> Unit,
    onExport: () -> Unit,
) {
    val theme = entry.theme
    var applyMenu by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        ScenePreview(theme, homeOf(theme), Modifier.size(52.dp, 112.dp))
        Column(Modifier.weight(1f).padding(start = 14.dp)) {
            Text(theme.name, style = Aura.typography.label, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Text(if (inUse) stringResource(R.string.studio_theme_editing) else subtitle, style = Aura.typography.caption, color = if (inUse) Aura.colors.primary else Aura.colors.onSurfaceMuted, maxLines = 1)
            Row(Modifier.padding(top = 6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AuraButton(stringResource(R.string.studio_preview), { controller.previewTheme(theme.id) }, icon = AuraIcons.Eye, style = AuraButtonStyle.Tonal, compact = true)
                Box {
                    AuraButton(stringResource(R.string.studio_apply), { applyMenu = true }, icon = AuraIcons.Palette, compact = true, enabled = !inUse)
                    AuraDropdown(
                        applyMenu, { applyMenu = false },
                        listOf(
                            MenuEntry(stringResource(R.string.studio_apply_keep_layout), AuraIcons.Layers) { controller.applyTheme(theme.id, keepLayout = true) },
                            MenuEntry(stringResource(R.string.studio_apply_with_layout), AuraIcons.ViewCards) { controller.applyTheme(theme.id, keepLayout = false) },
                        ),
                    )
                }
            }
        }
        OverflowMenu(
            buildList {
                add(MenuEntry(stringResource(R.string.studio_duplicate), AuraIcons.Copy) { controller.duplicateTheme(theme.id) })
                add(MenuEntry(stringResource(R.string.studio_export), AuraIcons.Upload, onClick = onExport))
                if (!entry.builtIn) {
                    add(MenuEntry(stringResource(R.string.studio_rename), AuraIcons.Edit, onClick = onRename))
                    add(MenuEntry(stringResource(R.string.studio_delete), AuraIcons.Trash, danger = true, enabled = !inUse, onClick = onDelete))
                }
            },
        )
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RecoveryTab(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val start by controller.sessionStart.collectAsState()
    val checkpoints by controller.checkpoints.collectAsState()
    var restoring by remember { mutableStateOf<Checkpoint?>(null) }
    val context = LocalContext.current
    val now = remember(checkpoints) { System.currentTimeMillis() }

    PanelNote(stringResource(R.string.studio_recovery_note), Modifier.padding(top = 4.dp))
    FlowRow(Modifier.padding(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        AuraButton(stringResource(R.string.studio_checkpoint_now), { controller.saveCheckpoint() }, icon = AuraIcons.History, style = AuraButtonStyle.Tonal, compact = true)
        AuraButton(stringResource(R.string.studio_revert_session), { controller.revertToSessionStart() }, icon = AuraIcons.Undo, style = AuraButtonStyle.Tonal, compact = true, enabled = draft != start)
    }
    PanelSection(stringResource(R.string.studio_checkpoints)) {
        if (checkpoints.isEmpty()) PanelNote(stringResource(R.string.studio_checkpoints_none))
        checkpoints.forEach { c ->
            val time = if (now - c.createdMs < DateUtils.MINUTE_IN_MILLIS) stringResource(R.string.studio_just_now)
            else DateUtils.getRelativeTimeSpanString(minOf(c.createdMs, now), now, DateUtils.MINUTE_IN_MILLIS, DateUtils.FORMAT_ABBREV_RELATIVE).toString()
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(checkpointReasonLabel(c.reason), style = Aura.typography.label, color = Aura.colors.onSurface, maxLines = 1)
                    Text(
                        "$time · ${c.themeName}", style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
                    )
                    Text(
                        DateUtils.formatDateTime(context, c.createdMs, DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_SHOW_TIME or DateUtils.FORMAT_ABBREV_MONTH),
                        style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1,
                    )
                }
                AuraButton(stringResource(R.string.studio_restore), { restoring = c }, style = AuraButtonStyle.Tonal, compact = true)
                OverflowMenu(listOf(MenuEntry(stringResource(R.string.studio_delete), AuraIcons.Trash, danger = true) { controller.deleteCheckpoint(c) }))
            }
        }
    }
    restoring?.let { c ->
        AuraDialog(
            onDismissRequest = { restoring = null }, title = stringResource(R.string.studio_restore_checkpoint_title),
            message = stringResource(R.string.studio_restore_checkpoint_message), icon = AuraIcons.History,
            confirmText = stringResource(R.string.studio_restore), onConfirm = { controller.restoreCheckpoint(c); restoring = null },
        )
    }
}

@Composable
private fun checkpointReasonLabel(reason: CheckpointReason): String = stringResource(
    when (reason) {
        CheckpointReason.SessionStart -> R.string.studio_cp_session_start
        CheckpointReason.Autosave -> R.string.studio_cp_autosave
        CheckpointReason.BeforeApply -> R.string.studio_cp_before_apply
        CheckpointReason.BeforeImport -> R.string.studio_cp_before_import
        CheckpointReason.BeforeRestore -> R.string.studio_cp_before_restore
        CheckpointReason.BeforeReset -> R.string.studio_cp_before_reset
        CheckpointReason.Manual -> R.string.studio_cp_manual
    },
)

@Composable
private fun TemplatesTab(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val templates by controller.userTemplates.collectAsState()
    val page = remember(draft, pageId) { StudioController.pageOf(draft, pageId) }
    var savingPage by rememberSaveable { mutableStateOf(false) }
    var savingSelection by rememberSaveable { mutableStateOf(false) }
    var replacing by remember { mutableStateOf<StudioTemplate?>(null) }
    var deleting by remember { mutableStateOf<StudioTemplate?>(null) }
    val canSaveSelection = selection.any { id -> page.layer(id)?.isCopyable == true }

    PanelNote(stringResource(R.string.studio_templates_note), Modifier.padding(top = 4.dp))
    Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        AuraButton(stringResource(R.string.studio_template_save_page), { savingPage = true }, icon = AuraIcons.ViewCards, style = AuraButtonStyle.Tonal, compact = true)
        if (canSaveSelection) AuraButton(stringResource(R.string.studio_template_save_selection), { savingSelection = true }, icon = AuraIcons.Layers, style = AuraButtonStyle.Tonal, compact = true)
    }
    PanelSection(stringResource(R.string.studio_my_templates)) {
        if (templates.isEmpty()) PanelNote(stringResource(R.string.studio_templates_none))
        templates.forEach { t ->
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                SmallTemplatePreview(draft, t)
                Column(Modifier.weight(1f).padding(horizontal = 14.dp)) {
                    Text(t.name, style = Aura.typography.label, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    Text(
                        stringResource(if (t.kind == TemplateKind.Page) R.string.studio_template_kind_page else R.string.studio_template_kind_element),
                        style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted,
                    )
                    Box(Modifier.padding(top = 6.dp)) {
                        AuraButton(
                            stringResource(if (t.kind == TemplateKind.Page) R.string.studio_template_add_page else R.string.studio_template_insert),
                            { controller.insertTemplate(t) }, icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true,
                        )
                    }
                }
                OverflowMenu(
                    buildList {
                        if (t.kind == TemplateKind.Page) add(MenuEntry(stringResource(R.string.studio_template_use_here), AuraIcons.Swap) { replacing = t })
                        add(MenuEntry(stringResource(R.string.studio_template_delete), AuraIcons.Trash, danger = true) { deleting = t })
                    },
                )
            }
        }
    }

    if (savingPage) NameDialog(stringResource(R.string.studio_page_save_template), page.name, { savingPage = false }) { controller.savePageAsTemplate(it) }
    if (savingSelection) NameDialog(stringResource(R.string.studio_template_save_selection), "", { savingSelection = false }) { controller.saveSelectionAsTemplate(it) }
    replacing?.let { t ->
        AuraDialog(
            onDismissRequest = { replacing = null }, title = stringResource(R.string.studio_template_use_here),
            message = stringResource(R.string.studio_template_use_here_message, t.name, page.name), icon = AuraIcons.Swap,
            confirmText = stringResource(R.string.studio_template_use), onConfirm = { controller.applyPageTemplate(t); replacing = null },
        )
    }
    deleting?.let { t ->
        AuraDialog(
            onDismissRequest = { deleting = null }, title = stringResource(R.string.studio_template_delete_title, t.name), icon = AuraIcons.Trash,
            confirmText = stringResource(R.string.studio_delete), onConfirm = { controller.deleteTemplate(t.id); deleting = null }, danger = true,
        )
    }
}

@Composable
private fun SmallTemplatePreview(theme: ThemeSpec, template: StudioTemplate) {
    val page = remember(template) { previewPage(template) }
    if (template.kind == TemplateKind.Page) {
        ScenePreview(theme, page, Modifier.size(52.dp, 112.dp))
    } else {
        val ratio = page.designHeight.coerceIn(0.25f, 1.4f)
        ScenePreview(theme, page, Modifier.size(84.dp, (84.dp * ratio).coerceAtMost(112.dp)), referenceHeightRatio = page.designHeight, safeArea = PaddingValues(0.dp))
    }
}
