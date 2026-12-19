package com.aura.feature.files

import android.text.format.DateUtils
import android.text.format.Formatter
import android.util.LruCache
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.files.EntryKind
import com.aura.core.files.FileEntry
import com.aura.core.model.config.FileViewMode

internal fun EntryKind.icon(): ImageVector = when (this) {
    EntryKind.Directory -> AuraIcons.Folder
    EntryKind.Image -> AuraIcons.Image
    EntryKind.Video -> AuraIcons.Video
    EntryKind.Audio -> AuraIcons.Music
    EntryKind.Document -> AuraIcons.Document
    EntryKind.Archive -> AuraIcons.Archive
    EntryKind.Apk -> AuraIcons.Package
    EntryKind.Code -> AuraIcons.Text
    EntryKind.Text -> AuraIcons.Note
    EntryKind.Other -> AuraIcons.Document
}

@Composable
internal fun EntryKind.color(): Color {
    val c = Aura.colors
    return when (this) {
        EntryKind.Directory -> c.primary
        EntryKind.Image -> c.rose
        EntryKind.Video -> c.violet
        EntryKind.Audio -> c.warm
        EntryKind.Document -> c.blue
        EntryKind.Archive -> c.warning
        EntryKind.Apk -> c.emerald
        EntryKind.Code -> c.cyan
        EntryKind.Text, EntryKind.Other -> c.onSurfaceMuted
    }
}

internal val EntryKind.thumbnailed: Boolean
    get() = this == EntryKind.Image || this == EntryKind.Video || this == EntryKind.Audio || this == EntryKind.Apk || this == EntryKind.Document

private object ThumbCache : LruCache<String, ImageBitmap>(160)

/** A thumbnail for [entry] from the host, cached by path, change time and size. */
@Composable
internal fun rememberThumbnail(entry: FileEntry, size: Dp): ImageBitmap? {
    val host = LocalFilesHost.current ?: return null
    if (!entry.kind.thumbnailed) return null
    val px = with(LocalDensity.current) { size.roundToPx() }
    val key = "${entry.path}@${entry.modifiedMs}@${entry.size}@$px"
    val bmp by produceState(ThumbCache.get(key), key) {
        if (value == null) value = host.thumbnail(entry, px)?.also { ThumbCache.put(key, it) }
    }
    return bmp
}

@Composable
internal fun formatSize(bytes: Long): String = Formatter.formatShortFileSize(LocalContext.current, bytes)

@Composable
internal fun formatDate(ms: Long): String {
    val ctx = LocalContext.current
    if (ms <= 0) return ""
    val flags = if (DateUtils.isToday(ms)) DateUtils.FORMAT_SHOW_TIME else DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_ABBREV_MONTH
    return DateUtils.formatDateTime(ctx, ms, flags)
}

@Composable
internal fun entrySubtitle(e: FileEntry): String {
    val what = if (e.isDirectory) e.childCount?.let { pluralStringResource(R.plurals.files_items, it, it) } else formatSize(e.size)
    return listOfNotNull(what, formatDate(e.modifiedMs).ifEmpty { null }).joinToString(" · ")
}

/** Thumbnail when there is one, otherwise the kind's icon on its tinted badge. */
@Composable
internal fun EntryVisual(entry: FileEntry, size: Dp, modifier: Modifier = Modifier, corner: Dp = 12.dp) {
    val thumb = rememberThumbnail(entry, size)
    if (thumb != null) {
        Image(thumb, null, modifier.size(size).clip(RoundedCornerShape(corner)), contentScale = ContentScale.Crop)
    } else {
        IconBadge(entry.kind.icon(), entry.kind.color(), modifier, size)
    }
}

@Composable
private fun SelectionMark(selected: Boolean, modifier: Modifier = Modifier) {
    val c = Aura.colors
    Box(
        modifier.size(24.dp).clip(CircleShape)
            .background(if (selected) c.primary else Color.Transparent)
            .border(1.5.dp, if (selected) c.primary else c.outline, CircleShape),
        contentAlignment = Alignment.Center,
    ) { if (selected) Icon(AuraIcons.Check, null, Modifier.size(16.dp), tint = if (c.isDark) Color.Black else Color.White) }
}

/** Shared click behaviour: in selection mode taps toggle; otherwise taps open and long presses select. */
internal class EntryActions(
    val selecting: Boolean,
    val isSelected: (String) -> Boolean,
    val isFavorite: (String) -> Boolean,
    val onOpen: (FileEntry) -> Unit,
    val onToggle: (FileEntry) -> Unit,
) {
    fun tap(e: FileEntry) = if (selecting) onToggle(e) else onOpen(e)
    fun longPress(e: FileEntry) = onToggle(e)
}

@Composable
internal fun FileRow(e: FileEntry, actions: EntryActions, modifier: Modifier = Modifier) {
    val selected = actions.isSelected(e.path)
    AuraListRow(
        title = e.name,
        modifier = modifier,
        subtitle = entrySubtitle(e),
        leading = { EntryVisual(e, 44.dp) },
        trailing = {
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (actions.isFavorite(e.path)) Icon(AuraIcons.StarFilled, null, Modifier.size(18.dp), tint = Aura.colors.warning)
                if (actions.selecting) { Spacer(Modifier.width(8.dp)); SelectionMark(selected) }
                else if (e.isDirectory) Icon(AuraIcons.ChevronRight, null, Modifier.size(20.dp), tint = Aura.colors.onSurfaceMuted)
            }
        },
        onClick = { actions.tap(e) },
        onLongClick = { actions.longPress(e) },
        selected = selected,
    )
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
internal fun FileTile(e: FileEntry, actions: EntryActions, gallery: Boolean, modifier: Modifier = Modifier) {
    val c = Aura.colors
    val selected = actions.isSelected(e.path)
    val shape = RoundedCornerShape(if (gallery) 18.dp else 16.dp)
    Box(
        modifier
            .semantics { this.selected = selected; contentDescription = e.name }
            .auraSurface(Aura.theme.material(MaterialRoles.CARD), shape)
            .then(if (selected) Modifier.border(2.dp, c.primary, shape) else Modifier)
            .clip(shape)
            .combinedClickable(role = Role.Button, onClick = { actions.tap(e) }, onLongClick = { actions.longPress(e) }),
    ) {
        if (gallery) {
            val thumb = rememberThumbnail(e, 220.dp)
            Box(Modifier.fillMaxWidth().aspectRatio(0.85f), contentAlignment = Alignment.Center) {
                if (thumb != null) Image(thumb, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
                else Icon(e.kind.icon(), null, Modifier.size(56.dp), tint = e.kind.color())
            }
            Box(
                Modifier.align(Alignment.BottomStart).fillMaxWidth()
                    .background(Brush.verticalGradient(listOf(Color.Transparent, Color.Black.copy(alpha = 0.62f))))
                    .padding(horizontal = 10.dp, vertical = 8.dp),
            ) { Text(e.name, style = Aura.typography.caption, color = Color.White, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        } else {
            Column(Modifier.fillMaxWidth().padding(10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                EntryVisual(e, 56.dp, corner = 14.dp)
                Spacer(Modifier.height(8.dp))
                Text(e.name, style = Aura.typography.caption, color = c.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, modifier = Modifier.height(32.dp))
                Text(entrySubtitle(e), style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        if (actions.selecting) SelectionMark(selected, Modifier.align(Alignment.TopEnd).padding(8.dp))
        else if (actions.isFavorite(e.path)) Icon(AuraIcons.StarFilled, null, Modifier.align(Alignment.TopEnd).padding(8.dp).size(16.dp), tint = c.warning)
    }
}

/** The folder's entries in the user's view mode; [header] scrolls with the content. */
@Composable
internal fun EntryCollection(
    entries: List<FileEntry>,
    mode: FileViewMode,
    actions: EntryActions,
    contentPadding: PaddingValues,
    modifier: Modifier = Modifier,
    header: (@Composable () -> Unit)? = null,
) {
    when (mode) {
        FileViewMode.List, FileViewMode.Columns -> LazyColumn(modifier.fillMaxSize(), contentPadding = contentPadding) {
            header?.let { h -> item("header") { h() } }
            items(entries, key = { it.path }) { e -> FileRow(e, actions, Modifier.animateItem()) }
        }
        FileViewMode.Grid, FileViewMode.Gallery -> {
            val gallery = mode == FileViewMode.Gallery
            LazyVerticalGrid(
                GridCells.Adaptive(if (gallery) 160.dp else 104.dp), modifier.fillMaxSize(),
                contentPadding = PaddingValues(start = 12.dp, end = 12.dp, top = contentPadding.calculateTopPadding(), bottom = contentPadding.calculateBottomPadding()),
                horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                header?.let { h -> item("header", span = { GridItemSpan(maxLineSpan) }) { h() } }
                items(entries, key = { it.path }) { e -> FileTile(e, actions, gallery, Modifier.animateItem()) }
            }
        }
    }
}

/**
 * Miller columns: every folder from the volume root to the current one side by side, scrolling
 * sideways; tapping a folder in any column opens it.
 */
@Composable
internal fun MillerColumns(
    controller: FilesController,
    crumbs: List<Pair<String, String>>,
    current: List<FileEntry>,
    actions: EntryActions,
    bottomPadding: Dp,
    modifier: Modifier = Modifier,
) {
    val scroll = rememberScrollState()
    LaunchedEffect(crumbs.size) { scroll.animateScrollTo(scroll.maxValue) }
    Row(modifier.fillMaxSize().horizontalScroll(scroll)) {
        crumbs.forEachIndexed { i, (_, path) ->
            val last = i == crumbs.lastIndex
            val next = crumbs.getOrNull(i + 1)?.second
            val entries by produceState(if (last) current else emptyList(), path, current) { value = if (last) current else controller.peek(path).orEmpty() }
            LazyColumn(
                Modifier.width(232.dp).fillMaxHeight().padding(vertical = 4.dp)
                    .then(if (last) Modifier.background(Aura.colors.primary.copy(alpha = 0.05f)) else Modifier),
                contentPadding = PaddingValues(bottom = bottomPadding),
            ) {
                items(entries, key = { it.path }) { e ->
                    val open = e.path == next
                    AuraListRow(
                        title = e.name,
                        leading = { EntryVisual(e, 32.dp, corner = 8.dp) },
                        trailing = if (e.isDirectory) ({ Icon(AuraIcons.ChevronRight, null, Modifier.size(16.dp), tint = Aura.colors.onSurfaceMuted) }) else null,
                        selected = open || actions.isSelected(e.path),
                        onClick = { if (e.isDirectory && !actions.selecting) controller.open(e.path) else actions.tap(e) },
                        onLongClick = { actions.longPress(e) },
                    )
                }
            }
            if (!last) Box(Modifier.width(1.dp).fillMaxHeight().background(Aura.colors.outline.copy(alpha = 0.4f)))
        }
    }
}
