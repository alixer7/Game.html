package com.aura.feature.files

import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.data.ConfigStore
import com.aura.core.files.ArchiveEntry
import com.aura.core.files.Archives
import com.aura.core.files.CleanupItem
import com.aura.core.files.ConflictPolicy
import com.aura.core.files.EntryKind
import com.aura.core.files.Failure
import com.aura.core.files.FailureReason
import com.aura.core.files.FileEntry
import com.aura.core.files.FileNames
import com.aura.core.files.FileOps
import com.aura.core.files.FileSearch
import com.aura.core.files.ListOptions
import com.aura.core.files.OpException
import com.aura.core.files.OpResult
import com.aura.core.files.Progress
import com.aura.core.files.ProgressListener
import com.aura.core.files.SearchQuery
import com.aura.core.files.SortKey
import com.aura.core.files.StorageAnalyzer
import com.aura.core.files.StorageReport
import com.aura.core.files.Trash
import com.aura.core.files.TrashItem
import com.aura.core.model.config.FileSort
import com.aura.core.model.config.FileViewMode
import com.aura.core.model.config.FilesPrefs
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaFilter
import com.aura.core.system.content.MediaItem
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.flowOn
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.IOException
import java.nio.charset.StandardCharsets
import java.nio.file.AccessDeniedException
import java.nio.file.FileAlreadyExistsException
import java.nio.file.Files
import java.nio.file.NoSuchFileException
import java.nio.file.Path
import java.nio.file.Paths

/** A storage volume Aura can browse (internal shared storage, SD card, USB drive). */
data class FileVolume(
    val id: String,
    val label: String,
    val path: String,
    val totalBytes: Long,
    val freeBytes: Long,
    val primary: Boolean,
    val removable: Boolean,
) {
    val usedBytes: Long get() = (totalBytes - freeBytes).coerceAtLeast(0)
}

/** What the file manager needs from Android (provided by the app). */
interface FilesHost {
    /** True when Aura may read and write shared storage directly (All files access). */
    val allFilesAccess: StateFlow<Boolean>
    fun requestAllFiles()
    fun volumes(): List<FileVolume>
    fun open(entry: FileEntry)
    fun openWith(entry: FileEntry)
    fun share(entries: List<FileEntry>)
    suspend fun thumbnail(entry: FileEntry, sizePx: Int): ImageBitmap?
    /** Tells Android's media index about changed paths so galleries and other apps see them. */
    fun scan(paths: Collection<String>)
    /** Indexed media of one shelf; null when media access is missing. */
    suspend fun media(category: MediaCategory, limit: Int): List<MediaItem>?
    /** Indexed files matching [filter] (kind, name, date); null when media access is missing. */
    suspend fun find(filter: MediaFilter, limit: Int): List<MediaItem>? = filter.category?.let { media(it, limit) }
    /** Recently changed indexed files; null when media access is missing. */
    suspend fun recent(limit: Int): List<MediaItem>?
    fun requestMedia()
    fun openMedia(item: MediaItem)
    fun shareMedia(items: List<MediaItem>)
    /** Asks Android to delete media; the system shows its own confirmation. */
    fun deleteMedia(items: List<MediaItem>)
    suspend fun mediaThumbnail(item: MediaItem, sizePx: Int): ImageBitmap?
}

val LocalFilesHost = staticCompositionLocalOf<FilesHost?> { null }

sealed interface Listing {
    data object Loading : Listing
    data class Ready(val entries: List<FileEntry>) : Listing
    data class Failed(val reason: FailureReason) : Listing
}

data class Clip(val paths: List<String>, val cut: Boolean)

enum class OpKind { Copy, Move, Delete, Compress, Extract }

data class Operation(val kind: OpKind, val progress: Progress? = null)

data class PendingPaste(val clip: Clip, val destDir: String, val conflicts: List<String>)

data class SearchState(val text: String, val kinds: Set<EntryKind>?, val root: String, val results: List<FileEntry>, val running: Boolean)

data class Analysis(val volume: FileVolume, val progress: Progress? = null, val report: StorageReport? = null)

data class TrashEntry(val volume: FileVolume, val item: TrashItem)

sealed interface FilesMessage {
    data class Finished(val kind: OpKind, val done: Int, val skipped: Int, val failed: List<Failure>) : FilesMessage
    data class Failed(val reason: FailureReason) : FilesMessage
    data class Restored(val path: String) : FilesMessage
    data object Busy : FilesMessage
}

/**
 * The file manager's state: where the user is, what is selected, the copy/cut clipboard, the
 * running operation and its progress, search, storage analysis and the per-volume trash. Every
 * filesystem call runs on [io]; Android-only work (intents, thumbnails, media index) goes
 * through [host].
 */
class FilesController(
    private val store: ConfigStore,
    private val host: FilesHost,
    private val scope: CoroutineScope,
    private val io: CoroutineDispatcher = Dispatchers.IO,
    private val trashRetentionMs: Long = 30L * 24 * 3600 * 1000,
) {
    val prefs: StateFlow<FilesPrefs> = store.state.map { it.files }.stateIn(scope, SharingStarted.Eagerly, store.state.value.files)

    private val _dir = MutableStateFlow<String?>(null)
    /** The folder being browsed; null on the Files overview. */
    val dir: StateFlow<String?> = _dir
    private val _listing = MutableStateFlow<Listing>(Listing.Ready(emptyList()))
    val listing: StateFlow<Listing> = _listing
    private val _selection = MutableStateFlow<Set<String>>(emptySet())
    val selection: StateFlow<Set<String>> = _selection
    private val _clip = MutableStateFlow<Clip?>(null)
    val clip: StateFlow<Clip?> = _clip
    private val _operation = MutableStateFlow<Operation?>(null)
    val operation: StateFlow<Operation?> = _operation
    private val _pending = MutableStateFlow<PendingPaste?>(null)
    val pendingPaste: StateFlow<PendingPaste?> = _pending
    private val _search = MutableStateFlow<SearchState?>(null)
    val search: StateFlow<SearchState?> = _search
    private val _analysis = MutableStateFlow<Analysis?>(null)
    val analysis: StateFlow<Analysis?> = _analysis
    private val _trash = MutableStateFlow<List<TrashEntry>>(emptyList())
    val trash: StateFlow<List<TrashEntry>> = _trash
    private val _messages = MutableSharedFlow<FilesMessage>(extraBufferCapacity = 8)
    val messages: SharedFlow<FilesMessage> = _messages

    private var listJob: Job? = null
    private var opJob: Job? = null
    private var searchJob: Job? = null
    private var analysisJob: Job? = null
    private val trashes = HashMap<String, Trash>()
    private val ops = FileOps { trashFor(it) }

    init {
        scope.launch { prefs.map { it.listOptions() }.distinctUntilChanged().drop(1).collect { reload() } }
    }

    // ---- Location ---------------------------------------------------------------------------

    fun volumes(): List<FileVolume> = host.volumes()

    fun volumeOf(path: String): FileVolume? =
        host.volumes().filter { path == it.path || path.startsWith(it.path.trimEnd('/') + "/") }.maxByOrNull { it.path.length }

    /** "Internal storage / Documents / Work" instead of a raw absolute path. */
    fun displayLocation(path: String): String {
        val v = volumeOf(path) ?: return path
        val rel = path.removePrefix(v.path).trim('/')
        return if (rel.isEmpty()) v.label else v.label + " / " + rel.replace("/", " / ")
    }

    fun open(path: String) {
        if (_dir.value != path) _listing.value = Listing.Loading
        _dir.value = path
        _selection.value = emptySet()
        reload()
    }

    fun home() {
        listJob?.cancel()
        _dir.value = null
        _selection.value = emptySet()
    }

    /** One level up; from a volume's root back to the overview. False when already there. */
    fun up(): Boolean {
        val d = _dir.value ?: return false
        val v = volumeOf(d)
        val parent = Paths.get(d).parent
        if (v == null || d.trimEnd('/') == v.path.trimEnd('/') || parent == null) home() else open(parent.toString())
        return true
    }

    /** Path segments from the volume root to the current folder, for breadcrumbs. */
    fun crumbs(): List<Pair<String, String>> {
        val d = _dir.value ?: return emptyList()
        val v = volumeOf(d) ?: return listOf(Paths.get(d).fileName?.toString().orEmpty() to d)
        val out = mutableListOf(v.label to v.path)
        val rel = d.removePrefix(v.path).trim('/')
        if (rel.isNotEmpty()) {
            var acc = v.path.trimEnd('/')
            for (seg in rel.split('/')) { acc = "$acc/$seg"; out += seg to acc }
        }
        return out
    }

    fun reload() {
        val d = _dir.value ?: return
        listJob?.cancel()
        listJob = scope.launch {
            _listing.value = try {
                Listing.Ready(withContext(io) { ops.list(Paths.get(d), prefs.value.listOptions()) })
            } catch (c: CancellationException) {
                throw c
            } catch (t: Throwable) {
                Listing.Failed(t.toReason())
            }
            // Entries that disappeared can no longer stay selected.
            val present = (_listing.value as? Listing.Ready)?.entries?.mapTo(HashSet()) { it.path }.orEmpty()
            _selection.update { sel -> sel.filterTo(HashSet()) { it in present } }
        }
    }

    // ---- Selection and clipboard --------------------------------------------------------------

    fun toggle(path: String) = _selection.update { if (path in it) it - path else it + path }
    fun selectAll() { (_listing.value as? Listing.Ready)?.let { r -> _selection.value = r.entries.mapTo(HashSet()) { it.path } } }
    fun clearSelection() { _selection.value = emptySet() }

    fun copy(paths: Collection<String> = _selection.value) { if (paths.isNotEmpty()) _clip.value = Clip(paths.toList(), cut = false); clearSelection() }
    fun cut(paths: Collection<String> = _selection.value) { if (paths.isNotEmpty()) _clip.value = Clip(paths.toList(), cut = true); clearSelection() }
    fun clearClip() { _clip.value = null }

    /** Pastes the clipboard into the current folder, asking first when names collide. */
    fun paste() {
        val clip = _clip.value ?: return
        val dest = _dir.value ?: return
        scope.launch {
            val conflicts = withContext(io) { ops.conflicts(clip.paths.map { Paths.get(it) }, Paths.get(dest)) }.map { it.toString() }
            if (conflicts.isEmpty()) runPaste(clip, dest, ConflictPolicy.KeepBoth) else _pending.value = PendingPaste(clip, dest, conflicts)
        }
    }

    /** Answers the conflict question; null cancels the paste. */
    fun resolvePaste(policy: ConflictPolicy?) {
        val p = _pending.value ?: return
        _pending.value = null
        if (policy != null) runPaste(p.clip, p.destDir, policy)
    }

    private fun runPaste(clip: Clip, dest: String, policy: ConflictPolicy) = runOp(if (clip.cut) OpKind.Move else OpKind.Copy) { listener ->
        val sources = clip.paths.map { Paths.get(it) }
        val r = if (clip.cut) ops.move(sources, Paths.get(dest), policy, listener) else ops.copy(sources, Paths.get(dest), policy, listener)
        if (clip.cut) _clip.value = null
        r
    }

    // ---- Edits -------------------------------------------------------------------------------

    /** Renames [path]; returns why it failed, or null. */
    suspend fun rename(path: String, newName: String): FailureReason? {
        FileNames.validate(newName)?.let { return FailureReason.InvalidName }
        val result = withContext(io) { ops.rename(Paths.get(path), newName.trim()) }
        return result.fold(
            onSuccess = { host.scan(listOf(path, it.toString())); reload(); null },
            onFailure = { it.toReason() },
        )
    }

    suspend fun createFolder(name: String): FailureReason? {
        val dir = _dir.value ?: return FailureReason.NotFound
        FileNames.validate(name)?.let { return FailureReason.InvalidName }
        val result = withContext(io) { ops.createFolder(Paths.get(dir), name.trim()) }
        return result.fold(onSuccess = { reload(); null }, onFailure = { it.toReason() })
    }

    /** True when every path can go to its volume's trash (and the user keeps the trash on). */
    fun canTrash(paths: Collection<String>): Boolean =
        prefs.value.useTrash && paths.isNotEmpty() && paths.all { !it.contains("/$TRASH_DIR") && trashFor(Paths.get(it)) != null }

    /** Deletes [paths]: to the trash when possible and wanted, permanently otherwise. */
    fun delete(paths: Collection<String>, permanently: Boolean) {
        val list = paths.toList()
        if (list.isEmpty()) return
        val toTrash = !permanently && canTrash(list)
        clearSelection()
        runOp(OpKind.Delete) { ops.delete(list.map { Paths.get(it) }, toTrash, it) }
    }

    fun compress(paths: Collection<String>, name: String) {
        val dest = _dir.value ?: return
        val sources = paths.map { Paths.get(it) }
        if (sources.isEmpty()) return
        clearSelection()
        val fileName = name.trim().ifEmpty { "archive" }.let { if (it.endsWith(".zip", ignoreCase = true)) it else "$it.zip" }
        runOp(OpKind.Compress) { listener ->
            val target = FileNames.unique(Paths.get(dest), fileName)
            Archives.zip(sources, target, listener)
            OpResult(succeeded = listOf(target.toString()), affected = setOf(target.toString()))
        }
    }

    /** Extracts [archive] into a new folder next to it. */
    fun extract(archive: String) {
        val src = Paths.get(archive)
        val parent = src.parent ?: return
        runOp(OpKind.Extract) { listener ->
            val target = FileNames.unique(parent, FileNames.baseName(src.fileName.toString()).removeSuffix(".tar"))
            val out = Archives.extract(src, target, progress = listener)
            OpResult(succeeded = out.map { it.toString() }, affected = setOf(target.toString()))
        }
    }

    suspend fun archiveEntries(archive: String, limit: Int = 200): List<ArchiveEntry>? =
        withContext(io) { runCatching { Archives.list(Paths.get(archive)).take(limit) }.getOrNull() }

    /** The start of a text file for previews (decoded leniently, at most [maxBytes]). */
    suspend fun textPreview(path: String, maxBytes: Int = 8 * 1024): String? = withContext(io) {
        runCatching {
            Files.newInputStream(Paths.get(path)).use { input ->
                val buf = ByteArray(maxBytes)
                var n = 0
                while (n < maxBytes) { val r = input.read(buf, n, maxBytes - n); if (r < 0) break; n += r }
                String(buf, 0, n, StandardCharsets.UTF_8)
            }
        }.getOrNull()
    }

    /** Total size and item count of a folder (or the file itself). */
    suspend fun measure(path: String): Pair<Long, Int> = withContext(io) {
        var bytes = 0L; var count = 0
        runCatching {
            Files.walk(Paths.get(path)).use { s -> s.forEach { p -> if (Files.isRegularFile(p)) { bytes += runCatching { Files.size(p) }.getOrDefault(0L); count++ } } }
        }
        bytes to count
    }

    fun cancelOperation() { opJob?.cancel() }

    internal suspend fun peekInternal(path: String): List<FileEntry> = withContext(io) { ops.list(Paths.get(path), prefs.value.listOptions()) }

    private fun runOp(kind: OpKind, block: suspend (ProgressListener) -> OpResult) {
        if (opJob?.isActive == true) { _messages.tryEmit(FilesMessage.Busy); return }
        _operation.value = Operation(kind)
        opJob = scope.launch {
            var last = 0L
            val listener = ProgressListener { p ->
                val now = System.nanoTime()
                if (now - last > 60_000_000L || p.doneItems == p.totalItems) { last = now; _operation.value = Operation(kind, p) }
            }
            val result = try {
                withContext(io) { block(listener) }
            } catch (c: CancellationException) {
                _operation.value = null
                reload()
                throw c
            } catch (t: Throwable) {
                OpResult(failed = listOf(Failure("", t.toReason(), t.message)))
            }
            _operation.value = null
            if (result.affected.isNotEmpty()) host.scan(result.affected)
            _messages.emit(FilesMessage.Finished(kind, result.succeeded.size, result.skipped.size, result.failed))
            reload()
            if (kind == OpKind.Delete) loadTrash()
        }
    }

    // ---- Preferences -------------------------------------------------------------------------

    private fun edit(transform: (FilesPrefs) -> FilesPrefs) = store.update { it.copy(files = transform(it.files)) }
    fun setView(mode: FileViewMode) = edit { it.copy(view = mode) }
    fun setSort(sort: FileSort) = edit { p -> if (p.sort == sort) p.copy(ascending = !p.ascending) else p.copy(sort = sort, ascending = sort == FileSort.Name || sort == FileSort.Type) }
    fun setFoldersFirst(on: Boolean) = edit { it.copy(foldersFirst = on) }
    fun setShowHidden(on: Boolean) = edit { it.copy(showHidden = on) }
    fun setUseTrash(on: Boolean) = edit { it.copy(useTrash = on) }
    fun setConfirmDelete(on: Boolean) = edit { it.copy(confirmDelete = on) }
    fun isFavorite(path: String) = path in prefs.value.favorites
    fun toggleFavorite(path: String) = edit { p -> p.copy(favorites = if (path in p.favorites) p.favorites - path else (p.favorites + path).takeLast(MAX_FAVORITES)) }

    // ---- Search ------------------------------------------------------------------------------

    /** Searches below the current folder (or the primary volume) by name and kind, streaming results. */
    fun search(text: String, kinds: Set<EntryKind>? = null, root: String? = null) {
        searchJob?.cancel()
        val base = root ?: _search.value?.root ?: _dir.value ?: host.volumes().firstOrNull { it.primary }?.path ?: return
        if (text.isBlank() && kinds.isNullOrEmpty()) { _search.value = SearchState(text, kinds, base, emptyList(), false); return }
        _search.value = SearchState(text, kinds, base, _search.value?.results.orEmpty(), true)
        searchJob = scope.launch {
            delay(SEARCH_DEBOUNCE_MS)
            val found = ArrayList<FileEntry>()
            var last = 0L
            val query = SearchQuery(text = text.trim().ifEmpty { null }, kinds = kinds?.ifEmpty { null }, includeHidden = prefs.value.showHidden, maxResults = MAX_RESULTS)
            try {
                FileSearch.search(Paths.get(base), query).flowOn(io).collect { e ->
                    found += e
                    val now = System.nanoTime()
                    if (found.size <= 20 || now - last > 150_000_000L) { last = now; _search.value = SearchState(text, kinds, base, found.toList(), true) }
                }
            } catch (c: CancellationException) {
                throw c
            } catch (_: Throwable) {
            }
            _search.value = SearchState(text, kinds, base, found.toList(), false)
        }
    }

    fun openSearch() { if (_search.value == null) _search.value = SearchState("", null, _dir.value ?: host.volumes().firstOrNull { it.primary }?.path.orEmpty(), emptyList(), false) }
    fun closeSearch() { searchJob?.cancel(); _search.value = null }

    // ---- Storage analysis --------------------------------------------------------------------

    fun analyze(volume: FileVolume) {
        analysisJob?.cancel()
        _analysis.value = Analysis(volume)
        analysisJob = scope.launch {
            var last = 0L
            val report = try {
                withContext(io) {
                    StorageAnalyzer().analyze(Paths.get(volume.path)) { p ->
                        val now = System.nanoTime()
                        if (now - last > 120_000_000L) { last = now; _analysis.value = Analysis(volume, p) }
                    }
                }
            } catch (c: CancellationException) {
                throw c
            } catch (t: Throwable) {
                _messages.emit(FilesMessage.Failed(t.toReason())); _analysis.value = null; return@launch
            }
            _analysis.value = Analysis(volume, report = report)
        }
    }

    fun closeAnalysis() { analysisJob?.cancel(); _analysis.value = null }

    /** Permanently removes a cleanup suggestion's files (asked for explicitly in the UI). */
    fun cleanup(item: CleanupItem) {
        val a = _analysis.value ?: return
        runOp(OpKind.Delete) { ops.delete(item.paths.map { Paths.get(it) }, toTrash = false, progress = it) }
        val r = a.report ?: return
        _analysis.value = a.copy(report = r.withoutPaths(item.paths.toSet()))
    }

    // ---- Trash -------------------------------------------------------------------------------

    internal fun trashFor(p: Path): Trash? {
        val v = volumeOf(p.toString()) ?: return null
        return trashes.getOrPut(v.path) { Trash(Paths.get(v.path, TRASH_DIR)) }
    }

    private fun existingTrash(v: FileVolume): Trash? {
        val root = Paths.get(v.path, TRASH_DIR)
        return if (Files.isDirectory(root)) trashes.getOrPut(v.path) { Trash(root) } else null
    }

    fun loadTrash() {
        scope.launch {
            _trash.value = withContext(io) {
                host.volumes().flatMap { v ->
                    val t = existingTrash(v) ?: return@flatMap emptyList()
                    runCatching { t.purgeOlderThan(trashRetentionMs); t.items() }.getOrDefault(emptyList()).map { TrashEntry(v, it) }
                }.sortedByDescending { it.item.deletedAtMs }
            }
        }
    }

    fun restore(entry: TrashEntry) {
        scope.launch {
            val restored = withContext(io) { runCatching { existingTrash(entry.volume)?.restore(entry.item.id) } }
            restored.onSuccess { p -> if (p != null) { host.scan(listOf(p.toString())); _messages.emit(FilesMessage.Restored(p.toString())) } }
                .onFailure { _messages.emit(FilesMessage.Failed(it.toReason())) }
            loadTrash(); reload()
        }
    }

    fun purge(entry: TrashEntry) {
        scope.launch { withContext(io) { runCatching { existingTrash(entry.volume)?.purge(entry.item.id) } }; loadTrash() }
    }

    fun emptyTrash() {
        scope.launch { withContext(io) { host.volumes().forEach { v -> runCatching { existingTrash(v)?.empty() } } }; loadTrash() }
    }

    companion object {
        /** Per-volume trash folder; on the same volume so deleting is a cheap rename. */
        const val TRASH_DIR = ".aura-trash"
        const val MAX_FAVORITES = 50
        const val MAX_RESULTS = 500
        const val SEARCH_DEBOUNCE_MS = 220L

        fun FilesPrefs.listOptions() = ListOptions(
            sort = when (sort) { FileSort.Name -> SortKey.Name; FileSort.Size -> SortKey.Size; FileSort.Modified -> SortKey.Modified; FileSort.Type -> SortKey.Type },
            ascending = ascending, foldersFirst = foldersFirst, showHidden = showHidden,
        )

        internal fun Throwable.toReason(): FailureReason = when (this) {
            is OpException -> reason
            is NoSuchFileException -> FailureReason.NotFound
            is AccessDeniedException, is SecurityException -> FailureReason.PermissionDenied
            is FileAlreadyExistsException -> FailureReason.AlreadyExists
            is IOException -> if (message?.contains("No space", ignoreCase = true) == true) FailureReason.NoSpace else FailureReason.Io
            else -> FailureReason.Io
        }

        private fun StorageReport.withoutPaths(gone: Set<String>) = copy(
            largestFiles = largestFiles.filterNot { it.path in gone },
            duplicates = duplicates.map { g -> g.copy(paths = g.paths.filterNot { it in gone }) }.filter { it.paths.size > 1 },
            oldDownloads = oldDownloads.filterNot { it.path in gone },
            installers = installers.filterNot { it.path in gone },
            emptyDirs = emptyDirs.filterNot { it in gone },
            thumbnailCaches = thumbnailCaches.filterNot { it.first in gone },
        )
    }
}

/** Lists a folder once (for Miller columns and pickers), with the user's sort and filters. */
suspend fun FilesController.peek(path: String): List<FileEntry>? = runCatching { peekInternal(path) }.getOrNull()
