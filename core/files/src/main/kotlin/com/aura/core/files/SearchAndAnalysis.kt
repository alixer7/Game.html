package com.aura.core.files

import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.flow
import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.Path
import java.nio.file.attribute.BasicFileAttributes
import java.security.MessageDigest
import kotlin.io.path.name

data class SearchQuery(
    val text: String? = null,
    val kinds: Set<EntryKind>? = null,
    val modifiedAfterMs: Long? = null,
    val modifiedBeforeMs: Long? = null,
    val minSize: Long? = null,
    val includeHidden: Boolean = false,
    val includeFolders: Boolean = true,
    val maxResults: Int = 2000,
)

/** Directories apps cannot read on Android 11+ (and that are never useful to scan). */
private val SKIP_DIRS = setOf("Android/data", "Android/obb")

private fun skipDir(root: Path, dir: Path, includeHidden: Boolean): Boolean {
    if (dir == root) return false
    if (!includeHidden && dir.name.startsWith(".")) return true
    val rel = root.relativize(dir).toString().replace('\\', '/')
    return rel in SKIP_DIRS
}

/** Depth-first walk that never follows links and can be cancelled between entries. */
private suspend fun walk(root: Path, includeHidden: Boolean, visit: suspend (Path, BasicFileAttributes) -> Boolean) {
    val stack = ArrayDeque<Path>()
    stack.addLast(root)
    while (stack.isNotEmpty()) {
        currentCoroutineContext().ensureActive()
        val dir = stack.removeLast()
        val children = runCatching { Files.newDirectoryStream(dir).use { it.toList() } }.getOrNull() ?: continue
        for (c in children) {
            val attrs = runCatching { Files.readAttributes(c, BasicFileAttributes::class.java, LinkOption.NOFOLLOW_LINKS) }.getOrNull() ?: continue
            if (attrs.isSymbolicLink) continue
            if (attrs.isDirectory && skipDir(root, c, includeHidden)) continue
            if (!includeHidden && !attrs.isDirectory && c.name.startsWith(".")) continue
            if (!visit(c, attrs)) return
            if (attrs.isDirectory) stack.addLast(c)
        }
    }
}

object FileSearch {
    /** Emits matches as they are found, so results appear while the scan continues. */
    fun search(root: Path, q: SearchQuery): Flow<FileEntry> = flow {
        val needle = q.text?.let { SearchText.normalize(it.trim()) }?.takeIf { it.isNotEmpty() }
        var count = 0
        walk(root, q.includeHidden) { p, attrs ->
            val e = FileEntry.of(p, attrs)
            val match = (needle == null || SearchText.normalize(e.name).contains(needle)) &&
                (q.includeFolders || !e.isDirectory) &&
                (q.kinds == null || e.kind in q.kinds) &&
                (q.modifiedAfterMs == null || e.modifiedMs >= q.modifiedAfterMs) &&
                (q.modifiedBeforeMs == null || e.modifiedMs < q.modifiedBeforeMs) &&
                (q.minSize == null || (!e.isDirectory && e.size >= q.minSize))
            if (match) {
                emit(e)
                count++
            }
            count < q.maxResults
        }
    }
}

data class KindUsage(val kind: EntryKind, val bytes: Long, val count: Int)

data class DuplicateGroup(val size: Long, val paths: List<String>) {
    val wastedBytes: Long get() = size * (paths.size - 1)
}

data class StorageReport(
    val totalBytes: Long,
    val fileCount: Int,
    val dirCount: Int,
    val byKind: List<KindUsage>,
    val largestFiles: List<FileEntry>,
    val largestDirs: List<Pair<String, Long>>,
    val duplicates: List<DuplicateGroup>,
    /** True when duplicate detection stopped early because of its hashing budget. */
    val duplicatesPartial: Boolean,
    val oldDownloads: List<FileEntry>,
    val installers: List<FileEntry>,
    val emptyDirs: List<String>,
    val thumbnailCaches: List<Pair<String, Long>>,
)

enum class CleanupCategory { Duplicates, Installers, OldDownloads, ThumbnailCaches, EmptyFolders }

data class CleanupItem(val category: CleanupCategory, val paths: List<String>, val bytes: Long)

/**
 * Scans a storage root to explain where space goes: usage by type, largest files and folders,
 * duplicates (size → partial hash → full SHA-256), old downloads, installer files, empty folders
 * and thumbnail caches. Everything is measured from the file system; nothing is estimated.
 */
class StorageAnalyzer(
    private val nowMs: () -> Long = System::currentTimeMillis,
    private val minDuplicateBytes: Long = 1L shl 20,
    private val hashBudgetBytes: Long = 2L shl 30,
    private val oldDownloadAgeMs: Long = 90L * 24 * 3600 * 1000,
) {
    suspend fun analyze(root: Path, progress: ProgressListener? = null): StorageReport {
        val byKind = HashMap<EntryKind, LongArray>()
        val dirSizes = HashMap<Path, Long>()
        val bySize = HashMap<Long, MutableList<Path>>()
        val files = ArrayList<FileEntry>()
        val dirs = ArrayList<Path>()
        val nonEmpty = HashSet<Path>()
        var total = 0L
        var scanned = 0
        walk(root, includeHidden = true) { p, attrs ->
            p.parent?.let { nonEmpty.add(it) }
            if (attrs.isDirectory) {
                dirs.add(p)
            } else {
                val e = FileEntry.of(p, attrs)
                files += e
                total += e.size
                byKind.getOrPut(e.kind) { LongArray(2) }.let { it[0] += e.size; it[1]++ }
                // Attribute the size to the first two directory levels below the root.
                val rel = root.relativize(p)
                if (rel.nameCount > 1) dirSizes.merge(root.resolve(rel.getName(0)), e.size, Long::plus)
                if (rel.nameCount > 2) dirSizes.merge(root.resolve(rel.subpath(0, 2)), e.size, Long::plus)
                if (e.size >= minDuplicateBytes) bySize.getOrPut(e.size) { ArrayList() }.add(p)
                if (++scanned % 500 == 0) progress?.onProgress(Progress(total, -1, scanned, -1, p.name))
            }
            true
        }

        // Duplicates: same size, then same hash of head+tail, then same full hash.
        var hashed = 0L
        var partial = false
        val duplicates = ArrayList<DuplicateGroup>()
        for ((size, paths) in bySize.entries.sortedByDescending { it.key }) {
            if (paths.size < 2) continue
            if (hashed + size * paths.size > hashBudgetBytes) { partial = true; continue }
            val byQuick = paths.groupBy { quickHash(it, size) }.values.filter { it.size > 1 }
            for (group in byQuick) {
                currentCoroutineContext().ensureActive()
                hashed += size * group.size
                group.groupBy { fullHash(it) }.values.filter { it.size > 1 }.forEach { same ->
                    duplicates += DuplicateGroup(size, same.map { it.toString() }.sorted())
                }
            }
        }

        val downloads = root.resolve("Download")
        val now = nowMs()
        val emptyDirs = dirs.filter { it !in nonEmpty && !it.name.startsWith(".") }.map { it.toString() }
        val thumbs = dirs.filter { it.name == ".thumbnails" }.map { d -> d.toString() to files.filter { it.path.startsWith(d.toString() + "/") }.sumOf { it.size } }
        return StorageReport(
            totalBytes = total,
            fileCount = files.size,
            dirCount = dirs.size,
            byKind = byKind.map { (k, v) -> KindUsage(k, v[0], v[1].toInt()) }.sortedByDescending { it.bytes },
            largestFiles = files.sortedByDescending { it.size }.take(20),
            largestDirs = dirSizes.entries.sortedByDescending { it.value }.take(12).map { it.key.toString() to it.value },
            duplicates = duplicates.sortedByDescending { it.wastedBytes },
            duplicatesPartial = partial,
            oldDownloads = files.filter { it.path.startsWith("$downloads/") && now - it.modifiedMs > oldDownloadAgeMs }.sortedBy { it.modifiedMs },
            installers = files.filter { it.kind == EntryKind.Apk },
            emptyDirs = emptyDirs,
            thumbnailCaches = thumbs.filter { it.second > 0 },
        )
    }

    /** Suggestions Luma can offer; every deletion still needs the user's approval. Duplicates keep the first copy. */
    fun cleanup(report: StorageReport): List<CleanupItem> = listOfNotNull(
        report.duplicates.takeIf { it.isNotEmpty() }?.let { g -> CleanupItem(CleanupCategory.Duplicates, g.flatMap { it.paths.drop(1) }, g.sumOf { it.wastedBytes }) },
        report.installers.takeIf { it.isNotEmpty() }?.let { f -> CleanupItem(CleanupCategory.Installers, f.map { it.path }, f.sumOf { it.size }) },
        report.oldDownloads.filter { it.kind != EntryKind.Apk }.takeIf { it.isNotEmpty() }?.let { f -> CleanupItem(CleanupCategory.OldDownloads, f.map { it.path }, f.sumOf { it.size }) },
        report.thumbnailCaches.takeIf { it.isNotEmpty() }?.let { t -> CleanupItem(CleanupCategory.ThumbnailCaches, t.map { it.first }, t.sumOf { it.second }) },
        report.emptyDirs.takeIf { it.isNotEmpty() }?.let { CleanupItem(CleanupCategory.EmptyFolders, it, 0) },
    ).sortedByDescending { it.bytes }

    private fun quickHash(p: Path, size: Long): String = runCatching {
        val md = MessageDigest.getInstance("SHA-256")
        Files.newByteChannel(p).use { ch ->
            val buf = java.nio.ByteBuffer.allocate(64 * 1024)
            ch.read(buf); buf.flip(); md.update(buf)
            if (size > 128 * 1024) {
                buf.clear(); ch.position(size - 64 * 1024); ch.read(buf); buf.flip(); md.update(buf)
            }
        }
        md.digest().joinToString("") { "%02x".format(it) }
    }.getOrElse { "error:$p" }

    private fun fullHash(p: Path): String = runCatching {
        val md = MessageDigest.getInstance("SHA-256")
        Files.newInputStream(p).use { input ->
            val buf = ByteArray(256 * 1024)
            while (true) {
                val n = input.read(buf)
                if (n < 0) break
                md.update(buf, 0, n)
            }
        }
        md.digest().joinToString("") { "%02x".format(it) }
    }.getOrElse { "error:$p" }
}
