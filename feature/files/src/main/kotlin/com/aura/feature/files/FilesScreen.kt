package com.aura.feature.files

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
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
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.files.EntryKind
import com.aura.core.files.FileEntry
import com.aura.core.files.FileKinds
import com.aura.core.model.config.FileSort
import com.aura.core.model.config.FileViewMode
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaFilter
import com.aura.core.system.content.MediaItem
import kotlinx.coroutines.launch
import java.io.File

private enum class FilesPage { Browse, Analysis, Trash }

private sealed interface FileDialog {
    data class Rename(val entry: FileEntry) : FileDialog
    data object NewFolder : FileDialog
    data class Compress(val paths: List<String>) : FileDialog
    data class Delete(val paths: List<String>) : FileDialog
}

/**
 * Aura's file manager. [argument] comes from navigation: `path:<folder>`, `search:<text>`,
 * `category:<MediaCategory>`, `analysis` or `trash`.
 */
@Composable
fun FilesScreen(controller: FilesController, modifier: Modifier = Modifier, bottomInset: Dp = 0.dp, argument: String? = null) {
    val host = LocalFilesHost.current ?: return
    val allFiles by host.allFilesAccess.collectAsState()
    val prefs by controller.prefs.collectAsState()
    val dir by controller.dir.collectAsState()
    val listing by controller.listing.collectAsState()
    val selection by controller.selection.collectAsState()
    val clip by controller.clip.collectAsState()
    val operation by controller.operation.collectAsState()
    val pending by controller.pendingPaste.collectAsState()
    val search by controller.search.collectAsState()
    var page by rememberSaveable { mutableStateOf(FilesPage.Browse) }
    var shelf by rememberSaveable { mutableStateOf<MediaCategory?>(null) }
    /** Encoded [MediaFilter] of a results view opened by a link (Luma's "show photos from yesterday"). */
    var found by rememberSaveable { mutableStateOf<String?>(null) }
    var dialog by remember { mutableStateOf<FileDialog?>(null) }
    var preview by remember { mutableStateOf<FileEntry?>(null) }
    var banner by remember { mutableStateOf<String?>(null) }
    val texts = FilesTexts.remember()

    LaunchedEffect(argument) {
        val arg = argument ?: return@LaunchedEffect
        when {
            arg.startsWith("path:") -> { page = FilesPage.Browse; shelf = null; controller.open(arg.removePrefix("path:")) }
            arg.startsWith("search:") -> { controller.openSearch(); controller.search(arg.removePrefix("search:")) }
            arg.startsWith("category:") -> shelf = MediaCategory.entries.firstOrNull { it.name.equals(arg.removePrefix("category:"), true) }
            arg.startsWith("find:") -> { page = FilesPage.Browse; found = arg.removePrefix("find:") }
            arg == "analysis" -> page = FilesPage.Analysis
            arg == "trash" -> page = FilesPage.Trash
        }
    }
    LaunchedEffect(controller) {
        controller.messages.collect { m -> banner = texts.describe(m) }
    }
    LaunchedEffect(allFiles) { if (allFiles) controller.reload() }

    BackHandler(enabled = search != null || selection.isNotEmpty() || page != FilesPage.Browse || shelf != null || found != null || dir != null) {
        when {
            found != null -> found = null
            search != null -> controller.closeSearch()
            selection.isNotEmpty() -> controller.clearSelection()
            page != FilesPage.Browse -> { if (page == FilesPage.Analysis) controller.closeAnalysis(); page = FilesPage.Browse }
            shelf != null -> shelf = null
            else -> controller.up()
        }
    }

    val actions = EntryActions(
        selecting = selection.isNotEmpty(),
        isSelected = { it in selection },
        isFavorite = { it in prefs.favorites },
        onOpen = { e -> if (e.isDirectory) controller.open(e.path) else preview = e },
        onToggle = { e -> controller.toggle(e.path) },
    )
    val barPadding = bottomInset + if (selection.isNotEmpty() || operation != null || clip != null) 128.dp else 16.dp

    Box(modifier.fillMaxSize()) {
        AnimatedContent(FilesView(page, shelf, found, search != null), transitionSpec = { fadeIn() togetherWith fadeOut() }, label = "files-page") { v ->
            val p = v.page
            val s = v.shelf
            when {
                v.searching -> SearchPane(controller, actions, barPadding)
                p == FilesPage.Analysis -> AnalysisPage(controller, bottomInset) { controller.closeAnalysis(); page = FilesPage.Browse }
                p == FilesPage.Trash -> TrashPage(controller, bottomInset) { page = FilesPage.Browse }
                v.found != null -> {
                    val filter = remember(v.found) { MediaFilter.decode(v.found) }
                    MediaShelf(
                        filter.category?.let { shelfLabel(it) } ?: stringResource(R.string.files_results), filter, bottomInset,
                        onBack = { found = null }, onShowInFolder = if (allFiles) ({ path -> found = null; controller.open(path) }) else null,
                    )
                }
                s != null -> MediaShelf(shelfLabel(s), MediaFilter(s), bottomInset, onBack = { shelf = null }, onShowInFolder = if (allFiles) ({ path -> shelf = null; controller.open(path) }) else null)
                else -> Column(Modifier.fillMaxSize()) {
                    val crumbs = remember(dir) { controller.crumbs() }
                    AuraTopBar(
                        title = crumbs.lastOrNull()?.first ?: stringResource(R.string.files_title),
                        subtitle = if (dir == null) null else (listing as? Listing.Ready)?.entries?.size?.let { pluralStringResource(R.plurals.files_items, it, it) },
                        onBack = if (dir != null) ({ controller.up() }) else null,
                    ) {
                        AuraIconButton(AuraIcons.Search, stringResource(R.string.files_search), { controller.openSearch() })
                        if (dir != null) ViewMenu(prefs.view, controller::setView)
                        if (dir != null) SortMenu(prefs.sort, prefs.ascending, controller::setSort)
                        OverflowMenu(
                            listOfNotNull(
                                if (dir != null && allFiles) MenuEntry(stringResource(R.string.files_new_folder), AuraIcons.Plus) { dialog = FileDialog.NewFolder } else null,
                                if (dir != null) MenuEntry(stringResource(R.string.files_select_all), AuraIcons.Check) { controller.selectAll() } else null,
                                MenuEntry(stringResource(R.string.files_show_hidden), AuraIcons.Eye, selected = prefs.showHidden) { controller.setShowHidden(!prefs.showHidden) },
                                MenuEntry(stringResource(R.string.files_folders_first), AuraIcons.Folder, selected = prefs.foldersFirst) { controller.setFoldersFirst(!prefs.foldersFirst) },
                                MenuEntry(stringResource(R.string.files_use_trash), AuraIcons.Trash, selected = prefs.useTrash) { controller.setUseTrash(!prefs.useTrash) },
                                MenuEntry(stringResource(R.string.files_confirm_delete), AuraIcons.Shield, selected = prefs.confirmDelete) { controller.setConfirmDelete(!prefs.confirmDelete) },
                                if (allFiles) MenuEntry(stringResource(R.string.files_analysis), AuraIcons.Storage) { page = FilesPage.Analysis } else null,
                                if (allFiles) MenuEntry(stringResource(R.string.files_trash), AuraIcons.Trash) { page = FilesPage.Trash } else null,
                            ),
                        )
                    }
                    if (dir == null) {
                        FilesOverview(controller, allFiles, barPadding, onShelf = { shelf = it }, onAnalyze = { v -> controller.analyze(v); page = FilesPage.Analysis }, onPreview = { preview = it })
                    } else {
                        Breadcrumbs(crumbs, controller::open)
                        when (val l = listing) {
                            Listing.Loading -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { CircularProgressIndicator(color = Aura.colors.primary) }
                            is Listing.Failed -> EmptyState(AuraIcons.Warning, reasonText(l.reason), Modifier.fillMaxSize(), action = { AuraButton(stringResource(R.string.files_retry), controller::reload, style = AuraButtonStyle.Tonal) })
                            is Listing.Ready -> if (l.entries.isEmpty()) {
                                EmptyState(AuraIcons.Folder, stringResource(R.string.files_empty_folder), Modifier.fillMaxSize(), message = stringResource(R.string.files_empty_folder_hint))
                            } else if (prefs.view == FileViewMode.Columns) {
                                MillerColumns(controller, crumbs, l.entries, actions, barPadding)
                            } else {
                                EntryCollection(l.entries, prefs.view, actions, PaddingValues(top = 4.dp, bottom = barPadding))
                            }
                        }
                    }
                }
            }
        }

        FilesActionBar(
            controller, selection, clip, operation, browsing = dir != null && page == FilesPage.Browse && search == null, bottomInset = bottomInset,
            onDelete = { val p = selection.toList(); if (prefs.confirmDelete || !controller.canTrash(p)) dialog = FileDialog.Delete(p) else controller.delete(p, permanently = false) },
            onRename = { (listing as? Listing.Ready)?.entries?.firstOrNull { it.path in selection }?.let { dialog = FileDialog.Rename(it) } },
            onCompress = { dialog = FileDialog.Compress(selection.toList()) },
            onDetails = { (listing as? Listing.Ready)?.entries?.firstOrNull { it.path in selection }?.let { preview = it; controller.clearSelection() } },
            modifier = Modifier.align(Alignment.BottomCenter),
        )
        FilesBanner(banner, Modifier.align(Alignment.TopCenter).padding(top = 64.dp)) { banner = null }
    }

    preview?.let { e ->
        PreviewSheet(
            e, controller, onDismiss = { preview = null },
            onRename = { preview = null; dialog = FileDialog.Rename(e) },
            onDelete = { preview = null; dialog = FileDialog.Delete(listOf(e.path)) },
            onCompress = { preview = null; dialog = FileDialog.Compress(listOf(e.path)) },
        )
    }
    pending?.let { ConflictDialog(it, controller::resolvePaste) }
    when (val d = dialog) {
        is FileDialog.Rename -> NameDialog(stringResource(R.string.files_rename), d.entry.name, stringResource(R.string.files_rename), { dialog = null }) { controller.rename(d.entry.path, it) }
        FileDialog.NewFolder -> NameDialog(stringResource(R.string.files_new_folder), "", stringResource(R.string.files_create), { dialog = null }) { controller.createFolder(it) }
        is FileDialog.Compress -> NameDialog(stringResource(R.string.files_compress), File(d.paths.first()).nameWithoutExtension.let { if (d.paths.size > 1) "archive" else it }, stringResource(R.string.files_compress), { dialog = null }) { controller.compress(d.paths, it); null }
        is FileDialog.Delete -> DeleteDialog(d.paths.size, controller.canTrash(d.paths), { dialog = null }) { permanently -> controller.delete(d.paths, permanently) }
        null -> Unit
    }
}

@Composable
private fun Breadcrumbs(crumbs: List<Pair<String, String>>, onOpen: (String) -> Unit) {
    val scroll = rememberScrollState()
    LaunchedEffect(crumbs) { scroll.scrollTo(scroll.maxValue) }
    Row(Modifier.fillMaxWidth().horizontalScroll(scroll).padding(horizontal = 16.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        crumbs.forEachIndexed { i, (label, path) ->
            val last = i == crumbs.lastIndex
            Text(
                label, style = Aura.typography.label, color = if (last) Aura.colors.primary else Aura.colors.onSurfaceMuted, maxLines = 1,
                modifier = Modifier.clip(RoundedCornerShape(8.dp)).clickable(enabled = !last) { onOpen(path) }.padding(horizontal = 6.dp, vertical = 6.dp),
            )
            if (!last) Icon(AuraIcons.ChevronRight, null, Modifier.size(14.dp), tint = Aura.colors.onSurfaceMuted)
        }
    }
}

@Composable
private fun ViewMenu(mode: FileViewMode, onSelect: (FileViewMode) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        AuraIconButton(viewIcon(mode), stringResource(R.string.files_view), { open = true })
        AuraDropdown(open, { open = false }, FileViewMode.entries.map { m -> MenuEntry(viewLabel(m), viewIcon(m), selected = m == mode) { onSelect(m); open = false } })
    }
}

private fun viewIcon(m: FileViewMode) = when (m) {
    FileViewMode.List -> AuraIcons.ViewList; FileViewMode.Grid -> AuraIcons.ViewGrid
    FileViewMode.Gallery -> AuraIcons.Image; FileViewMode.Columns -> AuraIcons.ViewCards
}

@Composable
private fun viewLabel(m: FileViewMode) = stringResource(
    when (m) { FileViewMode.List -> R.string.files_view_list; FileViewMode.Grid -> R.string.files_view_grid; FileViewMode.Gallery -> R.string.files_view_gallery; FileViewMode.Columns -> R.string.files_view_columns },
)

@Composable
private fun SortMenu(sort: FileSort, ascending: Boolean, onSelect: (FileSort) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        AuraIconButton(AuraIcons.Sort, stringResource(R.string.files_sort), { open = true })
        AuraDropdown(
            open, { open = false },
            FileSort.entries.map { s ->
                val label = stringResource(when (s) { FileSort.Name -> R.string.files_sort_name; FileSort.Size -> R.string.files_sort_size; FileSort.Modified -> R.string.files_sort_modified; FileSort.Type -> R.string.files_sort_type })
                MenuEntry(if (s == sort) "$label ${if (ascending) "↑" else "↓"}" else label, AuraIcons.Sort, selected = s == sort) { onSelect(s) }
            },
        )
    }
}

private val shelves = listOf(
    MediaCategory.Images to EntryKind.Image, MediaCategory.Videos to EntryKind.Video, MediaCategory.Audio to EntryKind.Audio,
    MediaCategory.Documents to EntryKind.Document, MediaCategory.Downloads to EntryKind.Other, MediaCategory.Archives to EntryKind.Archive,
    MediaCategory.Apks to EntryKind.Apk,
)

@Composable
internal fun shelfLabel(c: MediaCategory) = stringResource(
    when (c) {
        MediaCategory.Images -> R.string.files_shelf_images; MediaCategory.Videos -> R.string.files_shelf_videos
        MediaCategory.Audio -> R.string.files_shelf_audio; MediaCategory.Documents -> R.string.files_shelf_documents
        MediaCategory.Archives -> R.string.files_shelf_archives; MediaCategory.Apks -> R.string.files_shelf_apks
        MediaCategory.Downloads -> R.string.files_shelf_downloads
    },
)

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FilesOverview(
    controller: FilesController,
    allFiles: Boolean,
    bottomPadding: Dp,
    onShelf: (MediaCategory) -> Unit,
    onAnalyze: (FileVolume) -> Unit,
    onPreview: (FileEntry) -> Unit,
) {
    val host = LocalFilesHost.current ?: return
    val prefs by controller.prefs.collectAsState()
    val volumes = remember(allFiles) { controller.volumes() }
    val recent by produceState<List<MediaItem>?>(null, allFiles) { value = host.recent(16) }
    val c = Aura.colors
    LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = bottomPadding)) {
        if (!allFiles) item("access") {
            AuraCard(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp)) {
                Column {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        IconBadge(AuraIcons.Folder, c.primary)
                        Spacer(Modifier.width(12.dp))
                        Text(stringResource(R.string.files_access_title), style = Aura.typography.title, color = c.onSurface)
                    }
                    Spacer(Modifier.height(8.dp))
                    Text(stringResource(R.string.files_access_body), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                    Spacer(Modifier.height(12.dp))
                    AuraButton(stringResource(R.string.files_access_allow), host::requestAllFiles, icon = AuraIcons.Key)
                }
            }
        }
        if (allFiles) {
            item("volumes-header") { SectionHeader(stringResource(R.string.files_storage)) }
            items(volumes, key = { "v:" + it.path }) { v -> VolumeCard(v, onOpen = { controller.open(v.path) }, onAnalyze = { onAnalyze(v) }) }
        }
        item("shelves-header") { SectionHeader(stringResource(R.string.files_categories)) }
        item("shelves") {
            FlowRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp), maxItemsInEachRow = 4) {
                shelves.forEach { (cat, kind) ->
                    Column(
                        Modifier.weight(1f).clip(RoundedCornerShape(16.dp)).clickable { onShelf(cat) }.padding(vertical = 8.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                    ) {
                        IconBadge(if (cat == MediaCategory.Downloads) AuraIcons.Download else kind.icon(), if (cat == MediaCategory.Downloads) c.cyan else kind.color(), size = 48.dp)
                        Spacer(Modifier.height(6.dp))
                        Text(shelfLabel(cat), style = Aura.typography.caption, color = c.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
        }
        if (allFiles && prefs.favorites.isNotEmpty()) {
            item("fav-header") { SectionHeader(stringResource(R.string.files_favorites)) }
            items(prefs.favorites, key = { "f:$it" }) { path ->
                val f = File(path)
                val isDir = remember(path) { f.isDirectory }
                AuraListRow(
                    title = f.name.ifEmpty { path }, subtitle = controller.displayLocation(f.parent.orEmpty()),
                    leading = { IconBadge(if (isDir) AuraIcons.Folder else FileKinds.classify(f.name).icon(), if (isDir) c.primary else FileKinds.classify(f.name).color()) },
                    trailing = { Icon(AuraIcons.StarFilled, null, Modifier.size(18.dp), tint = c.warning) },
                    onClick = {
                        if (isDir) controller.open(path)
                        else if (f.exists()) onPreview(FileEntry(path, f.name, false, f.length(), f.lastModified(), f.isHidden, FileKinds.classify(f.name)))
                    },
                    onLongClick = { controller.toggleFavorite(path) },
                )
            }
        }
        item("recent-header") { SectionHeader(stringResource(R.string.files_recent)) }
        item("recent") {
            val list = recent
            when {
                list == null -> AuraListRow(
                    stringResource(R.string.files_media_needed), leading = { IconBadge(AuraIcons.Image, c.rose) },
                    trailing = { AuraButton(stringResource(R.string.files_allow), host::requestMedia, style = AuraButtonStyle.Tonal, compact = true) },
                )
                list.isEmpty() -> Text(stringResource(R.string.files_no_recent), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp))
                else -> LazyRow(contentPadding = PaddingValues(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    items(list, key = { it.uri.toString() }) { m -> MediaTile(m, Modifier.width(112.dp), selected = false, onClick = { host.openMedia(m) }) }
                }
            }
        }
    }
}

@Composable
private fun VolumeCard(v: FileVolume, onOpen: () -> Unit, onAnalyze: () -> Unit) {
    val c = Aura.colors
    val fraction = if (v.totalBytes > 0) v.usedBytes.toFloat() / v.totalBytes else 0f
    AuraCard(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 6.dp), onClick = onOpen) {
        Column {
            Row(verticalAlignment = Alignment.CenterVertically) {
                IconBadge(if (v.removable) AuraIcons.SdCard else AuraIcons.Storage, if (v.removable) c.warm else c.cyan)
                Spacer(Modifier.width(12.dp))
                Column(Modifier.weight(1f)) {
                    Text(v.label, style = Aura.typography.title, color = c.onSurface)
                    Text(stringResource(R.string.files_volume_usage, formatSize(v.usedBytes), formatSize(v.totalBytes)), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                }
                AuraButton(stringResource(R.string.files_analyze), onAnalyze, style = AuraButtonStyle.Ghost, compact = true)
            }
            Spacer(Modifier.height(10.dp))
            Box(Modifier.fillMaxWidth().height(8.dp).clip(RoundedCornerShape(4.dp)).background(c.outline.copy(alpha = 0.3f))) {
                Box(Modifier.fillMaxWidth(fraction.coerceIn(0f, 1f)).height(8.dp).clip(RoundedCornerShape(4.dp)).background(androidx.compose.ui.graphics.Brush.horizontalGradient(listOf(c.cyan, if (fraction > 0.9f) c.danger else c.primary))))
            }
        }
    }
}

private object MediaThumbs : android.util.LruCache<String, ImageBitmap>(120)

@Composable
internal fun MediaTile(m: MediaItem, modifier: Modifier = Modifier, selected: Boolean, onClick: () -> Unit, onLongClick: (() -> Unit)? = null) {
    val host = LocalFilesHost.current
    val c = Aura.colors
    val px = with(LocalDensity.current) { 112.dp.roundToPx() }
    val key = "${m.uri}@${m.modifiedMs}"
    val thumb by produceState(MediaThumbs.get(key), key) { if (value == null) value = host?.mediaThumbnail(m, px)?.also { MediaThumbs.put(key, it) } }
    val kind = FileKinds.classify(m.name)
    AuraCard(modifier, shape = RoundedCornerShape(18.dp), onClick = onClick, onLongClick = onLongClick, contentPadding = PaddingValues(0.dp)) {
        Column {
            Box(Modifier.fillMaxWidth().height(96.dp), contentAlignment = Alignment.Center) {
                val t = thumb
                if (t != null) Image(t, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
                else Icon(kind.icon(), null, Modifier.size(36.dp), tint = kind.color())
                if (selected) Box(Modifier.fillMaxSize().background(c.primary.copy(alpha = 0.35f)), contentAlignment = Alignment.Center) { Icon(AuraIcons.Check, null, tint = androidx.compose.ui.graphics.Color.White) }
            }
            Text(m.name, style = Aura.typography.caption, color = c.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp))
        }
    }
}

private data class FilesView(val page: FilesPage, val shelf: MediaCategory?, val found: String?, val searching: Boolean)

/** One shelf (or filtered view) of the media index; works with media access alone (no All files access needed). */
@Composable
private fun MediaShelf(title: String, filter: MediaFilter, bottomInset: Dp, onBack: () -> Unit, onShowInFolder: ((String) -> Unit)?) {
    val host = LocalFilesHost.current ?: return
    var refresh by remember { mutableStateOf(0) }
    val items by produceState<List<MediaItem>?>(emptyList(), filter, refresh) { value = host.find(filter, 300) }
    var selected by remember { mutableStateOf(setOf<String>()) }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(title, subtitle = items?.size?.let { pluralStringResource(R.plurals.files_items, it, it) }, onBack = onBack) {
            val single = items.orEmpty().singleOrNull { it.uri.toString() in selected }
            if (onShowInFolder != null && single?.path != null) {
                AuraIconButton(AuraIcons.Folder, stringResource(R.string.files_show_in_folder), { File(single.path!!).parent?.let(onShowInFolder) })
            }
            if (selected.isNotEmpty()) {
                AuraIconButton(AuraIcons.Share, stringResource(R.string.files_share), { host.shareMedia(items.orEmpty().filter { it.uri.toString() in selected }) })
                AuraIconButton(AuraIcons.Trash, stringResource(R.string.files_delete), { host.deleteMedia(items.orEmpty().filter { it.uri.toString() in selected }); selected = emptySet(); refresh++ })
            }
            AuraIconButton(AuraIcons.Refresh, stringResource(R.string.files_refresh), { refresh++ })
        }
        val list = items
        when {
            list == null -> EmptyState(
                AuraIcons.Image, stringResource(R.string.files_media_needed), Modifier.fillMaxSize(),
                action = { AuraButton(stringResource(R.string.files_allow), host::requestMedia) },
            )
            list.isEmpty() -> EmptyState(AuraIcons.Folder, stringResource(R.string.files_shelf_empty), Modifier.fillMaxSize())
            else -> androidx.compose.foundation.lazy.grid.LazyVerticalGrid(
                androidx.compose.foundation.lazy.grid.GridCells.Adaptive(112.dp), Modifier.fillMaxSize(),
                contentPadding = PaddingValues(start = 12.dp, end = 12.dp, top = 4.dp, bottom = bottomInset + 16.dp),
                horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                items(list.size, key = { list[it].uri.toString() }) { i ->
                    val m = list[i]
                    val id = m.uri.toString()
                    MediaTile(
                        m, selected = id in selected,
                        onClick = { if (selected.isNotEmpty()) selected = if (id in selected) selected - id else selected + id else host.openMedia(m) },
                        onLongClick = { selected = if (id in selected) selected - id else selected + id },
                    )
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SearchPane(controller: FilesController, actions: EntryActions, bottomPadding: Dp) {
    val state by controller.search.collectAsState()
    val s = state ?: return
    var text by rememberSaveable { mutableStateOf(s.text) }
    val c = Aura.colors
    val kinds = listOf(EntryKind.Image, EntryKind.Video, EntryKind.Audio, EntryKind.Document, EntryKind.Archive, EntryKind.Apk, EntryKind.Directory)
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(stringResource(R.string.files_search), subtitle = s.root.substringAfterLast('/').ifEmpty { null }, onBack = controller::closeSearch)
        AuraSearchBar(
            text, { text = it; controller.search(it, s.kinds) }, Modifier.fillMaxWidth().padding(horizontal = 16.dp),
            placeholder = stringResource(R.string.files_search_hint), onSearch = { controller.search(text, s.kinds) },
        )
        FlowRow(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            kinds.forEach { k ->
                val on = s.kinds?.contains(k) == true
                AuraChip(kindLabel(k), on, { controller.search(text, (s.kinds.orEmpty()).let { if (on) it - k else it + k }) }, icon = k.icon(), accent = k.color())
            }
        }
        if (s.running) Row(Modifier.padding(horizontal = 20.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            CircularProgressIndicator(Modifier.size(14.dp), strokeWidth = 2.dp, color = c.primary)
            Spacer(Modifier.width(8.dp))
            Text(stringResource(R.string.files_searching), style = Aura.typography.caption, color = c.onSurfaceMuted)
        }
        if (!s.running && s.results.isEmpty() && (s.text.isNotBlank() || !s.kinds.isNullOrEmpty())) {
            EmptyState(AuraIcons.Search, stringResource(R.string.files_no_results), Modifier.fillMaxSize())
        } else {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = bottomPadding)) {
                if (s.results.size >= FilesController.MAX_RESULTS) item("more") { Text(stringResource(R.string.files_results_capped, FilesController.MAX_RESULTS), style = Aura.typography.caption, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp)) }
                items(s.results, key = { it.path }) { e -> FileRow(e, EntryActions(actions.selecting, actions.isSelected, actions.isFavorite, onOpen = { if (it.isDirectory) { controller.closeSearch(); controller.open(it.path) } else actions.onOpen(it) }, onToggle = actions.onToggle)) }
            }
        }
    }
}

@Composable
internal fun kindLabel(k: EntryKind) = stringResource(
    when (k) {
        EntryKind.Directory -> R.string.files_kind_folders; EntryKind.Image -> R.string.files_shelf_images; EntryKind.Video -> R.string.files_shelf_videos
        EntryKind.Audio -> R.string.files_shelf_audio; EntryKind.Document -> R.string.files_shelf_documents; EntryKind.Archive -> R.string.files_shelf_archives
        EntryKind.Apk -> R.string.files_shelf_apks; EntryKind.Code -> R.string.files_kind_code; EntryKind.Text -> R.string.files_kind_text; EntryKind.Other -> R.string.files_kind_other
    },
)
