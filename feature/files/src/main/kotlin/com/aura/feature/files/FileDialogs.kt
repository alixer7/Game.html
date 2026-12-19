package com.aura.feature.files

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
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
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.files.ConflictPolicy
import com.aura.core.files.EntryKind
import com.aura.core.files.FailureReason
import com.aura.core.files.FileEntry
import com.aura.core.files.FileNames
import kotlinx.coroutines.launch

internal fun reasonRes(reason: FailureReason): Int = when (reason) {
        FailureReason.NotFound -> R.string.files_err_not_found
        FailureReason.AlreadyExists -> R.string.files_err_exists
        FailureReason.PermissionDenied -> R.string.files_err_denied
        FailureReason.InvalidName -> R.string.files_err_name
        FailureReason.IntoItself -> R.string.files_err_into_itself
        FailureReason.NoSpace -> R.string.files_err_space
        FailureReason.Io -> R.string.files_err_io
        FailureReason.Unsupported -> R.string.files_err_unsupported
}

@Composable
internal fun reasonText(reason: FailureReason): String = stringResource(reasonRes(reason))

/** Strings for messages produced outside composition (operation results). */
internal class FilesTexts(private val res: android.content.res.Resources) {
    fun describe(m: FilesMessage): String = when (m) {
        is FilesMessage.Finished -> when {
            m.failed.isEmpty() && m.done == 0 && m.skipped > 0 -> res.getQuantityString(R.plurals.files_skipped, m.skipped, m.skipped)
            m.failed.isEmpty() -> res.getQuantityString(doneRes(m.kind), m.done, m.done)
            else -> res.getString(R.string.files_done_with_errors, m.done, m.failed.size, res.getString(reasonRes(m.failed.first().reason)))
        }
        is FilesMessage.Failed -> res.getString(reasonRes(m.reason))
        is FilesMessage.Restored -> res.getString(R.string.files_restored, m.path.substringAfterLast('/'))
        FilesMessage.Busy -> res.getString(R.string.files_busy)
    }

    private fun doneRes(kind: OpKind) = when (kind) {
        OpKind.Copy -> R.plurals.files_done_copy
        OpKind.Move -> R.plurals.files_done_move
        OpKind.Delete -> R.plurals.files_done_delete
        OpKind.Compress -> R.plurals.files_done_compress
        OpKind.Extract -> R.plurals.files_done_extract
    }

    companion object {
        @Composable
        fun remember(): FilesTexts {
            val ctx = androidx.compose.ui.platform.LocalContext.current
            return androidx.compose.runtime.remember(ctx) { FilesTexts(ctx.resources) }
        }
    }
}

/** A one-field name dialog (rename, new folder, archive name) that validates as the user types. */
@Composable
internal fun NameDialog(title: String, initial: String, confirm: String, onDismiss: () -> Unit, onSubmit: suspend (String) -> FailureReason?) {
    var name by remember { mutableStateOf(initial) }
    var error by remember { mutableStateOf<FailureReason?>(null) }
    val scope = rememberCoroutineScope()
    val invalid = name.isNotBlank() && FileNames.validate(name.trim()) != null
    AuraDialog(
        onDismissRequest = onDismiss, title = title, icon = AuraIcons.Edit,
        confirmText = confirm,
        onConfirm = { scope.launch { error = onSubmit(name); if (error == null) onDismiss() } },
    ) {
        AuraTextField(name, { name = it; error = null }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.files_name_hint))
        val shown = error ?: if (invalid) FailureReason.InvalidName else null
        if (shown != null) {
            Spacer(Modifier.height(6.dp))
            Text(reasonText(shown), style = Aura.typography.caption, color = Aura.colors.danger)
        }
    }
}

@Composable
internal fun DeleteDialog(count: Int, toTrash: Boolean, onDismiss: () -> Unit, onConfirm: (permanently: Boolean) -> Unit) {
    AuraDialog(
        onDismissRequest = onDismiss,
        title = pluralStringResource(if (toTrash) R.plurals.files_trash_title else R.plurals.files_delete_title, count, count),
        icon = AuraIcons.Trash,
        message = stringResource(if (toTrash) R.string.files_trash_message else R.string.files_delete_message),
        confirmText = stringResource(if (toTrash) R.string.files_move_to_trash else R.string.files_delete_forever),
        onConfirm = { onConfirm(!toTrash); onDismiss() },
        danger = !toTrash,
    ) {
        if (toTrash) {
            AuraButton(stringResource(R.string.files_delete_forever), { onConfirm(true); onDismiss() }, Modifier.fillMaxWidth(), icon = AuraIcons.Warning, style = AuraButtonStyle.Ghost, compact = true)
        }
    }
}

@Composable
internal fun ConflictDialog(pending: PendingPaste, onResolve: (ConflictPolicy?) -> Unit) {
    AuraDialog(
        onDismissRequest = { onResolve(null) },
        title = pluralStringResource(R.plurals.files_conflict_title, pending.conflicts.size, pending.conflicts.size),
        icon = AuraIcons.Copy,
        message = pending.conflicts.take(3).joinToString("\n") { it.substringAfterLast('/') } + if (pending.conflicts.size > 3) "\n…" else "",
        confirmText = null, onConfirm = null,
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            AuraButton(stringResource(R.string.files_keep_both), { onResolve(ConflictPolicy.KeepBoth) }, Modifier.fillMaxWidth(), icon = AuraIcons.Copy, style = AuraButtonStyle.Tonal)
            AuraButton(stringResource(R.string.files_replace), { onResolve(ConflictPolicy.Replace) }, Modifier.fillMaxWidth(), icon = AuraIcons.Refresh, style = AuraButtonStyle.Outline)
            AuraButton(stringResource(R.string.files_skip), { onResolve(ConflictPolicy.Skip) }, Modifier.fillMaxWidth(), icon = AuraIcons.ChevronRight, style = AuraButtonStyle.Ghost)
        }
    }
}

/**
 * Preview and details of one item: a large thumbnail, a text excerpt or an archive listing,
 * metadata, and the item's actions.
 */
@Composable
internal fun PreviewSheet(
    entry: FileEntry,
    controller: FilesController,
    onDismiss: () -> Unit,
    onRename: () -> Unit,
    onDelete: () -> Unit,
    onCompress: () -> Unit,
) {
    val host = LocalFilesHost.current
    val c = Aura.colors
    val favorite = controller.isFavorite(entry.path)
    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                EntryVisual(entry, 48.dp)
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f)) {
                    Text(entry.name, style = Aura.typography.title, color = c.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    Text(entrySubtitle(entry), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                }
                AuraIconButton(if (favorite) AuraIcons.StarFilled else AuraIcons.Star, stringResource(R.string.files_favorite), { controller.toggleFavorite(entry.path) }, tint = if (favorite) c.warning else c.onSurfaceMuted)
            }
            Spacer(Modifier.height(14.dp))
            when {
                entry.kind == EntryKind.Image || entry.kind == EntryKind.Video || entry.kind == EntryKind.Apk || entry.kind == EntryKind.Document || entry.kind == EntryKind.Audio -> {
                    val big = rememberThumbnail(entry, 320.dp)
                    if (big != null) {
                        Image(big, null, Modifier.fillMaxWidth().heightIn(max = 320.dp).clip(RoundedCornerShape(18.dp)), contentScale = ContentScale.Fit)
                        Spacer(Modifier.height(14.dp))
                    }
                }
                entry.kind == EntryKind.Text || entry.kind == EntryKind.Code -> {
                    val text by produceState<String?>(null, entry.path) { value = controller.textPreview(entry.path) }
                    text?.let {
                        Box(Modifier.fillMaxWidth().heightIn(max = 240.dp).auraSurface(Aura.theme.material(MaterialRoles.INPUT), RoundedCornerShape(14.dp)).padding(12.dp)) {
                            Text(it.take(4000), style = Aura.typography.mono, color = c.onSurface, maxLines = 14, overflow = TextOverflow.Ellipsis)
                        }
                        Spacer(Modifier.height(14.dp))
                    }
                }
                entry.kind == EntryKind.Archive -> {
                    val items by produceState<List<com.aura.core.files.ArchiveEntry>?>(null, entry.path) { value = controller.archiveEntries(entry.path) }
                    items?.let { list ->
                        Text(pluralStringResource(R.plurals.files_archive_entries, list.size, list.size), style = Aura.typography.label, color = c.onSurfaceMuted)
                        list.take(8).forEach { a ->
                            Row(Modifier.padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
                                Icon(if (a.isDirectory) AuraIcons.Folder else AuraIcons.Document, null, Modifier.size(16.dp), tint = c.onSurfaceMuted)
                                Spacer(Modifier.width(8.dp))
                                Text(a.name, style = Aura.typography.bodySmall, color = c.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                                if (!a.isDirectory) Text(formatSize(a.size), style = Aura.typography.caption, color = c.onSurfaceMuted)
                            }
                        }
                        if (list.size > 8) Text("…", color = c.onSurfaceMuted)
                        Spacer(Modifier.height(10.dp))
                    }
                }
            }
            DetailLine(stringResource(R.string.files_detail_location), controller.displayLocation(entry.path.substringBeforeLast('/')))
            if (entry.isDirectory) {
                val measured by produceState<Pair<Long, Int>?>(null, entry.path) { value = controller.measure(entry.path) }
                DetailLine(stringResource(R.string.files_detail_size), measured?.let { (b, n) -> formatSize(b) + " · " + pluralStringResource(R.plurals.files_files, n, n) } ?: stringResource(R.string.files_measuring))
            } else {
                DetailLine(stringResource(R.string.files_detail_size), formatSize(entry.size))
            }
            DetailLine(stringResource(R.string.files_detail_modified), formatDate(entry.modifiedMs))
            Spacer(Modifier.height(14.dp))
            Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (!entry.isDirectory) {
                    AuraButton(stringResource(R.string.files_open), { host?.open(entry); onDismiss() }, icon = AuraIcons.External, compact = true)
                    AuraButton(stringResource(R.string.files_open_with), { host?.openWith(entry); onDismiss() }, style = AuraButtonStyle.Tonal, compact = true)
                    AuraButton(stringResource(R.string.files_share), { host?.share(listOf(entry)) }, icon = AuraIcons.Share, style = AuraButtonStyle.Tonal, compact = true)
                } else {
                    AuraButton(stringResource(R.string.files_open), { controller.open(entry.path); onDismiss() }, icon = AuraIcons.Folder, compact = true)
                }
                if (entry.kind == EntryKind.Archive) AuraButton(stringResource(R.string.files_extract), { controller.extract(entry.path); onDismiss() }, icon = AuraIcons.Download, style = AuraButtonStyle.Tonal, compact = true)
            }
            Spacer(Modifier.height(6.dp))
            AuraListRow(stringResource(R.string.files_rename), leading = { Icon(AuraIcons.Edit, null) }, onClick = onRename)
            AuraListRow(stringResource(R.string.files_copy), leading = { Icon(AuraIcons.Copy, null) }, onClick = { controller.copy(listOf(entry.path)); onDismiss() })
            AuraListRow(stringResource(R.string.files_move), leading = { Icon(AuraIcons.Cut, null) }, onClick = { controller.cut(listOf(entry.path)); onDismiss() })
            AuraListRow(stringResource(R.string.files_compress), leading = { Icon(AuraIcons.Archive, null) }, onClick = onCompress)
            AuraListRow(stringResource(R.string.files_delete), leading = { Icon(AuraIcons.Trash, null, tint = c.danger) }, onClick = onDelete)
            Spacer(Modifier.height(12.dp))
        }
    }
}

@Composable
private fun DetailLine(label: String, value: String) {
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Text(label, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, modifier = Modifier.width(96.dp))
        Text(value, style = Aura.typography.bodySmall, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
    }
}

/** The bar above the navigation: selection actions, a pending paste, or a running operation. */
@Composable
internal fun FilesActionBar(
    controller: FilesController,
    selection: Set<String>,
    clip: Clip?,
    operation: Operation?,
    browsing: Boolean,
    bottomInset: Dp,
    onDelete: () -> Unit,
    onRename: () -> Unit,
    onCompress: () -> Unit,
    onDetails: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val host = LocalFilesHost.current
    val c = Aura.colors
    val visible = operation != null || selection.isNotEmpty() || (clip != null && browsing)
    AnimatedVisibility(visible, modifier, enter = slideInVertically { it } + fadeIn(), exit = slideOutVertically { it } + fadeOut()) {
        Column(
            Modifier.fillMaxWidth().padding(start = 12.dp, end = 12.dp, bottom = bottomInset + 8.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.PANEL), RoundedCornerShape(24.dp))
                .padding(horizontal = 12.dp, vertical = 10.dp),
        ) {
            when {
                operation != null -> {
                    val p = operation.progress
                    Row(Modifier.semantics { liveRegion = LiveRegionMode.Polite }, verticalAlignment = Alignment.CenterVertically) {
                        Text(opLabel(operation.kind), style = Aura.typography.label, color = c.onSurface, modifier = Modifier.weight(1f))
                        if (p != null && p.totalItems > 0) Text("${p.doneItems}/${p.totalItems}", style = Aura.typography.caption, color = c.onSurfaceMuted)
                        AuraIconButton(AuraIcons.Close, stringResource(R.string.files_cancel), controller::cancelOperation, size = 40.dp)
                    }
                    val fraction = p?.let { if (it.totalBytes > 0) it.doneBytes.toFloat() / it.totalBytes else if (it.totalItems > 0) it.doneItems.toFloat() / it.totalItems else null }
                    if (fraction != null) LinearProgressIndicator(progress = { fraction.coerceIn(0f, 1f) }, modifier = Modifier.fillMaxWidth(), color = c.primary, trackColor = c.outline.copy(alpha = 0.3f))
                    else LinearProgressIndicator(Modifier.fillMaxWidth(), color = c.primary, trackColor = c.outline.copy(alpha = 0.3f))
                    p?.current?.let { Text(it.substringAfterLast('/'), style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                }
                selection.isNotEmpty() -> {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        AuraIconButton(AuraIcons.Close, stringResource(R.string.files_clear_selection), controller::clearSelection, size = 40.dp)
                        Text(pluralStringResource(R.plurals.files_selected, selection.size, selection.size), style = Aura.typography.label, color = c.onSurface, modifier = Modifier.weight(1f))
                        AuraIconButton(AuraIcons.Check, stringResource(R.string.files_select_all), controller::selectAll, size = 40.dp)
                    }
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                        BarAction(AuraIcons.Copy, stringResource(R.string.files_copy)) { controller.copy() }
                        BarAction(AuraIcons.Cut, stringResource(R.string.files_move)) { controller.cut() }
                        BarAction(AuraIcons.Share, stringResource(R.string.files_share)) {
                            val entries = (controller.listing.value as? Listing.Ready)?.entries.orEmpty().filter { it.path in selection && !it.isDirectory }
                            if (entries.isNotEmpty()) host?.share(entries)
                        }
                        BarAction(AuraIcons.Archive, stringResource(R.string.files_compress), onCompress)
                        if (selection.size == 1) BarAction(AuraIcons.Edit, stringResource(R.string.files_rename), onRename)
                        if (selection.size == 1) BarAction(AuraIcons.Info, stringResource(R.string.files_details), onDetails)
                        BarAction(AuraIcons.Trash, stringResource(R.string.files_delete), onDelete)
                    }
                }
                clip != null -> Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(if (clip.cut) AuraIcons.Cut else AuraIcons.Copy, null, tint = c.primary)
                    Spacer(Modifier.width(10.dp))
                    Text(pluralStringResource(if (clip.cut) R.plurals.files_to_move else R.plurals.files_to_copy, clip.paths.size, clip.paths.size), style = Aura.typography.label, color = c.onSurface, modifier = Modifier.weight(1f))
                    AuraButton(stringResource(R.string.files_cancel), controller::clearClip, style = AuraButtonStyle.Ghost, compact = true)
                    Spacer(Modifier.width(6.dp))
                    AuraButton(stringResource(if (clip.cut) R.string.files_move_here else R.string.files_paste_here), controller::paste, icon = AuraIcons.Paste, compact = true)
                }
            }
        }
    }
}

@Composable
private fun BarAction(icon: androidx.compose.ui.graphics.vector.ImageVector, label: String, onClick: () -> Unit) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        AuraIconButton(icon, label, onClick, size = 44.dp)
        Text(label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1)
    }
}

@Composable
internal fun opLabel(kind: OpKind): String = stringResource(
    when (kind) {
        OpKind.Copy -> R.string.files_op_copy
        OpKind.Move -> R.string.files_op_move
        OpKind.Delete -> R.string.files_op_delete
        OpKind.Compress -> R.string.files_op_compress
        OpKind.Extract -> R.string.files_op_extract
    },
)

/** A short-lived banner for finished operations and errors. */
@Composable
internal fun FilesBanner(text: String?, modifier: Modifier = Modifier, onShown: () -> Unit) {
    LaunchedEffect(text) { if (text != null) { kotlinx.coroutines.delay(3200); onShown() } }
    AnimatedVisibility(text != null, modifier, enter = fadeIn() + slideInVertically { -it / 2 }, exit = fadeOut()) {
        Box(
            Modifier.padding(horizontal = 24.dp, vertical = 8.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.DIALOG), RoundedCornerShape(18.dp))
                .padding(horizontal = 16.dp, vertical = 10.dp)
                .semantics { liveRegion = LiveRegionMode.Polite },
        ) { Text(text.orEmpty(), style = Aura.typography.bodySmall, color = Aura.colors.onSurface) }
    }
}

