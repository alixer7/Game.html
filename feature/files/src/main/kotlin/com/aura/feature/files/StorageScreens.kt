package com.aura.feature.files

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.files.CleanupCategory
import com.aura.core.files.CleanupItem
import com.aura.core.files.StorageAnalyzer

/** Storage analysis of one volume: what kinds take the space, the largest items and safe cleanups. */
@Composable
internal fun AnalysisPage(controller: FilesController, bottomInset: Dp, onBack: () -> Unit) {
    val analysis by controller.analysis.collectAsState()
    val c = Aura.colors
    LaunchedEffect(Unit) { if (controller.analysis.value == null) controller.volumes().firstOrNull { it.primary }?.let(controller::analyze) }
    var confirm by remember { mutableStateOf<CleanupItem?>(null) }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(stringResource(R.string.files_analysis), subtitle = analysis?.volume?.label, onBack = onBack) {
            analysis?.volume?.let { v -> AuraIconButton(AuraIcons.Refresh, stringResource(R.string.files_refresh), { controller.analyze(v) }) }
        }
        val a = analysis
        val report = a?.report
        if (a == null || report == null) {
            Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                CircularProgressIndicator(color = c.primary)
                Spacer(Modifier.height(16.dp))
                Text(stringResource(R.string.files_analyzing), style = Aura.typography.body, color = c.onSurface)
                a?.progress?.let { p -> Text(pluralStringResource(R.plurals.files_scanned, p.doneItems, p.doneItems), style = Aura.typography.caption, color = c.onSurfaceMuted) }
            }
            return@Column
        }
        val cleanup = remember(report) { StorageAnalyzer().cleanup(report) }
        val total = report.byKind.sumOf { it.bytes }.coerceAtLeast(1)
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = bottomInset + 16.dp)) {
            item("summary") {
                AuraCard(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp)) {
                    Column {
                        Text(formatSize(report.totalBytes), style = Aura.typography.headline, color = c.onSurface)
                        Text(pluralStringResource(R.plurals.files_files, report.fileCount, report.fileCount) + " · " + pluralStringResource(R.plurals.files_folders, report.dirCount, report.dirCount), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                        Spacer(Modifier.height(12.dp))
                        val kinds = report.byKind.sortedByDescending { it.bytes }
                        val colors = kinds.map { it.kind.color() }
                        val labels = kinds.map { kindLabel(it.kind) + " " + formatSize(it.bytes) }
                        val description = labels.joinToString()
                        Canvas(Modifier.fillMaxWidth().height(14.dp).semantics { contentDescription = description }) {
                            var x = 0f
                            kinds.forEachIndexed { i, k ->
                                val w = size.width * k.bytes / total
                                if (w > 0.5f) drawRoundRect(colors[i], Offset(x, 0f), Size((w - 2f).coerceAtLeast(1f), size.height), CornerRadius(size.height / 2))
                                x += w
                            }
                        }
                        Spacer(Modifier.height(10.dp))
                        kinds.take(6).forEach { k ->
                            Row(Modifier.padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
                                Box(Modifier.size(10.dp).padding(1.dp)) { Canvas(Modifier.fillMaxSize()) { drawCircle(colors[kinds.indexOf(k)]) } }
                                Spacer(Modifier.width(8.dp))
                                Text(kindLabel(k.kind), style = Aura.typography.bodySmall, color = c.onSurface, modifier = Modifier.weight(1f))
                                Text(formatSize(k.bytes), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                            }
                        }
                    }
                }
            }
            if (cleanup.isNotEmpty()) {
                item("cleanup-h") { SectionHeader(stringResource(R.string.files_cleanup)) }
                items(cleanup, key = { "c:" + it.category }) { item ->
                    AuraListRow(
                        title = cleanupLabel(item.category),
                        subtitle = formatSize(item.bytes) + " · " + pluralStringResource(R.plurals.files_items, item.paths.size, item.paths.size),
                        leading = { IconBadge(cleanupIcon(item.category), c.warning) },
                        trailing = { AuraButton(stringResource(R.string.files_free_up), { confirm = item }, style = AuraButtonStyle.Tonal, compact = true) },
                    )
                }
                if (report.duplicatesPartial) item("dup-partial") { Text(stringResource(R.string.files_duplicates_partial), style = Aura.typography.caption, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp)) }
            }
            item("largest-h") { SectionHeader(stringResource(R.string.files_largest_files)) }
            items(report.largestFiles.take(12), key = { "l:" + it.path }) { e ->
                AuraListRow(e.name, subtitle = controller.displayLocation(e.path.substringBeforeLast('/')), leading = { EntryVisual(e, 40.dp) }, trailing = { Text(formatSize(e.size), style = Aura.typography.label, color = c.onSurface) }, onClick = { e.path.substringBeforeLast('/').let { controller.open(it) }; onBack() })
            }
            item("dirs-h") { SectionHeader(stringResource(R.string.files_largest_folders)) }
            items(report.largestDirs.take(10), key = { "d:" + it.first }) { (path, bytes) ->
                AuraListRow(path.substringAfterLast('/').ifEmpty { path }, subtitle = controller.displayLocation(path), leading = { IconBadge(AuraIcons.Folder, c.primary) }, trailing = { Text(formatSize(bytes), style = Aura.typography.label, color = c.onSurface) }, onClick = { controller.open(path); onBack() })
            }
            if (report.duplicates.isNotEmpty()) {
                item("dups-h") { SectionHeader(stringResource(R.string.files_duplicates)) }
                items(report.duplicates.take(10), key = { "g:" + it.paths.first() }) { g ->
                    AuraListRow(
                        g.paths.first().substringAfterLast('/'),
                        subtitle = pluralStringResource(R.plurals.files_copies, g.paths.size, g.paths.size) + " · " + formatSize(g.size),
                        leading = { IconBadge(AuraIcons.Copy, c.violet) }, maxSubtitleLines = 2,
                    )
                }
            }
        }
    }
    confirm?.let { item ->
        AuraDialog(
            onDismissRequest = { confirm = null }, title = cleanupLabel(item.category), icon = AuraIcons.Trash,
            message = stringResource(R.string.files_cleanup_confirm, item.paths.size, formatSize(item.bytes)),
            confirmText = stringResource(R.string.files_delete_forever), danger = true,
            onConfirm = { controller.cleanup(item); confirm = null },
        ) {
            item.paths.take(5).forEach { Text(it.substringAfterLast('/'), style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis) }
            if (item.paths.size > 5) Text("…", color = c.onSurfaceMuted)
        }
    }
}

@Composable
private fun cleanupLabel(c: CleanupCategory) = stringResource(
    when (c) {
        CleanupCategory.Duplicates -> R.string.files_cleanup_duplicates
        CleanupCategory.Installers -> R.string.files_cleanup_installers
        CleanupCategory.OldDownloads -> R.string.files_cleanup_downloads
        CleanupCategory.ThumbnailCaches -> R.string.files_cleanup_thumbnails
        CleanupCategory.EmptyFolders -> R.string.files_cleanup_empty
    },
)

private fun cleanupIcon(c: CleanupCategory) = when (c) {
    CleanupCategory.Duplicates -> AuraIcons.Copy
    CleanupCategory.Installers -> AuraIcons.Package
    CleanupCategory.OldDownloads -> AuraIcons.Download
    CleanupCategory.ThumbnailCaches -> AuraIcons.Image
    CleanupCategory.EmptyFolders -> AuraIcons.Folder
}

/** Items deleted to the per-volume trash: restore, delete forever, empty. Kept for 30 days. */
@Composable
internal fun TrashPage(controller: FilesController, bottomInset: Dp, onBack: () -> Unit) {
    val trash by controller.trash.collectAsState()
    val c = Aura.colors
    var confirmEmpty by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) { controller.loadTrash() }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(stringResource(R.string.files_trash), subtitle = pluralStringResource(R.plurals.files_items, trash.size, trash.size), onBack = onBack) {
            if (trash.isNotEmpty()) AuraButton(stringResource(R.string.files_empty_trash), { confirmEmpty = true }, style = AuraButtonStyle.Ghost, compact = true)
        }
        if (trash.isEmpty()) {
            EmptyState(AuraIcons.Trash, stringResource(R.string.files_trash_empty), Modifier.fillMaxSize(), message = stringResource(R.string.files_trash_hint))
            return@Column
        }
        Text(stringResource(R.string.files_trash_hint), style = Aura.typography.caption, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 4.dp))
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = bottomInset + 16.dp)) {
            items(trash, key = { it.volume.path + it.item.id }) { t ->
                AuraListRow(
                    title = t.item.name,
                    subtitle = controller.displayLocation(t.item.originalPath.substringBeforeLast('/')) + " · " + formatDate(t.item.deletedAtMs),
                    leading = { IconBadge(if (t.item.isDirectory) AuraIcons.Folder else com.aura.core.files.FileKinds.classify(t.item.name).icon(), c.onSurfaceMuted) },
                    trailing = {
                        Row {
                            AuraIconButton(AuraIcons.Undo, stringResource(R.string.files_restore), { controller.restore(t) }, size = 40.dp)
                            AuraIconButton(AuraIcons.Close, stringResource(R.string.files_delete_forever), { controller.purge(t) }, size = 40.dp, tint = c.danger)
                        }
                    },
                )
            }
        }
    }
    if (confirmEmpty) AuraDialog(
        onDismissRequest = { confirmEmpty = false }, title = stringResource(R.string.files_empty_trash), icon = AuraIcons.Trash,
        message = pluralStringResource(R.plurals.files_empty_trash_confirm, trash.size, trash.size),
        confirmText = stringResource(R.string.files_delete_forever), danger = true,
        onConfirm = { controller.emptyTrash(); confirmEmpty = false },
    )
}

