package com.aura.core.files

import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import java.io.IOException
import java.nio.file.AccessDeniedException
import java.nio.file.AtomicMoveNotSupportedException
import java.nio.file.DirectoryNotEmptyException
import java.nio.file.FileAlreadyExistsException
import java.nio.file.FileSystemException
import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.NoSuchFileException
import java.nio.file.Path
import java.nio.file.StandardCopyOption
import java.nio.file.attribute.FileTime
import kotlin.coroutines.cancellation.CancellationException
import kotlin.io.path.isDirectory
import kotlin.io.path.name

enum class SortKey { Name, Size, Modified, Type }

data class ListOptions(
    val sort: SortKey = SortKey.Name,
    val ascending: Boolean = true,
    val foldersFirst: Boolean = true,
    val showHidden: Boolean = false,
    val kinds: Set<EntryKind>? = null,
    val nameFilter: String? = null,
)

enum class ConflictPolicy { Skip, Replace, KeepBoth }

enum class FailureReason { NotFound, AlreadyExists, PermissionDenied, InvalidName, IntoItself, NoSpace, Io, Unsupported }

data class Failure(val path: String, val reason: FailureReason, val message: String? = null)

/** Outcome of an operation on several items; [affected] lists paths whose content changed (for media rescans). */
data class OpResult(
    val succeeded: List<String> = emptyList(),
    val skipped: List<String> = emptyList(),
    val failed: List<Failure> = emptyList(),
    val affected: Set<String> = emptySet(),
) {
    val ok: Boolean get() = failed.isEmpty()
}

data class Progress(val doneBytes: Long, val totalBytes: Long, val doneItems: Int, val totalItems: Int, val current: String?) {
    val fraction: Float get() = if (totalBytes > 0) (doneBytes.toDouble() / totalBytes).toFloat().coerceIn(0f, 1f) else if (totalItems > 0) doneItems.toFloat() / totalItems else 0f
}

fun interface ProgressListener {
    fun onProgress(p: Progress)
}

/**
 * File operations for the integrated file manager. All long operations are suspend functions that
 * honour coroutine cancellation (a partially written file is removed) and report byte progress.
 * Symbolic links are never followed.
 */
class FileOps(private val trash: ((Path) -> Trash?)? = null) {

    fun list(dir: Path, options: ListOptions = ListOptions()): List<FileEntry> {
        val entries = ArrayList<FileEntry>()
        Files.newDirectoryStream(dir).use { stream ->
            for (p in stream) {
                val e = runCatching {
                    val attrs = Files.readAttributes(p, java.nio.file.attribute.BasicFileAttributes::class.java, LinkOption.NOFOLLOW_LINKS)
                    val count = if (attrs.isDirectory) runCatching { Files.newDirectoryStream(p).use { s -> s.count { options.showHidden || !it.name.startsWith(".") } } }.getOrNull() else null
                    FileEntry.of(p, attrs, count)
                }.getOrNull() ?: continue
                if (!options.showHidden && e.hidden) continue
                if (options.kinds != null && !e.isDirectory && e.kind !in options.kinds) continue
                if (options.nameFilter != null && !SearchText.normalize(e.name).contains(SearchText.normalize(options.nameFilter))) continue
                entries += e
            }
        }
        return sort(entries, options)
    }

    fun sort(entries: List<FileEntry>, options: ListOptions): List<FileEntry> {
        val byName = compareBy<FileEntry, String>(String.CASE_INSENSITIVE_ORDER) { it.name }
        var cmp: Comparator<FileEntry> = when (options.sort) {
            SortKey.Name -> byName
            SortKey.Size -> compareBy<FileEntry> { it.size }.then(byName)
            SortKey.Modified -> compareBy<FileEntry> { it.modifiedMs }.then(byName)
            SortKey.Type -> compareBy<FileEntry, String>(String.CASE_INSENSITIVE_ORDER) { it.extension }.then(byName)
        }
        if (!options.ascending) cmp = cmp.reversed()
        if (options.foldersFirst) cmp = compareBy<FileEntry> { !it.isDirectory }.then(cmp)
        return entries.sortedWith(cmp)
    }

    fun createFolder(parent: Path, name: String): Result<Path> {
        FileNames.validate(name)?.let { return Result.failure(OpException(FailureReason.InvalidName, it)) }
        val target = parent.resolve(name)
        return runCatching { Files.createDirectory(target) }.recoverCatching { throw it.toOp(target) }
    }

    fun rename(source: Path, newName: String): Result<Path> {
        FileNames.validate(newName)?.let { return Result.failure(OpException(FailureReason.InvalidName, it)) }
        if (!Files.exists(source, LinkOption.NOFOLLOW_LINKS)) return Result.failure(OpException(FailureReason.NotFound))
        val target = source.resolveSibling(newName)
        if (target == source) return Result.success(source)
        return runCatching {
            if (Files.exists(target, LinkOption.NOFOLLOW_LINKS)) {
                // Case-only rename on a case-insensitive volume: go through a temporary name.
                if (!Files.isSameFile(source, target)) throw OpException(FailureReason.AlreadyExists)
                val tmp = FileNames.unique(source.parent, ".aura-rename-${System.nanoTime()}")
                Files.move(source, tmp)
                Files.move(tmp, target)
            } else Files.move(source, target)
            target
        }.recoverCatching { throw if (it is OpException) it else it.toOp(target) }
    }

    /** Items in [sources] whose names already exist in [destDir], so the UI can ask how to resolve them. */
    fun conflicts(sources: List<Path>, destDir: Path): List<Path> =
        sources.filter { Files.exists(destDir.resolve(it.name), LinkOption.NOFOLLOW_LINKS) && destDir.resolve(it.name) != it }

    suspend fun copy(sources: List<Path>, destDir: Path, policy: ConflictPolicy, progress: ProgressListener? = null): OpResult =
        transfer(sources, destDir, policy, move = false, progress)

    suspend fun move(sources: List<Path>, destDir: Path, policy: ConflictPolicy, progress: ProgressListener? = null): OpResult =
        transfer(sources, destDir, policy, move = true, progress)

    /** Deletes items, moving them to the volume's trash when [toTrash] and a trash is available. */
    suspend fun delete(paths: List<Path>, toTrash: Boolean, progress: ProgressListener? = null): OpResult {
        val ok = ArrayList<String>()
        val failed = ArrayList<Failure>()
        val affected = HashSet<String>()
        for ((i, p) in paths.withIndex()) {
            currentCoroutineContext().ensureActive()
            progress?.onProgress(Progress(0, 0, i, paths.size, p.toString()))
            try {
                if (!Files.exists(p, LinkOption.NOFOLLOW_LINKS)) throw NoSuchFileException(p.toString())
                val bin = if (toTrash) trash?.invoke(p) else null
                if (bin != null) bin.put(p) else deleteRecursively(p)
                ok += p.toString()
                affected += p.toString()
            } catch (c: CancellationException) {
                throw c
            } catch (t: Throwable) {
                failed += Failure(p.toString(), t.reason(), t.message)
            }
        }
        progress?.onProgress(Progress(0, 0, paths.size, paths.size, null))
        return OpResult(ok, emptyList(), failed, affected)
    }

    // ---------------------------------------------------------------------------------------- //

    private class Counter(val total: Long, val items: Int, val listener: ProgressListener?) {
        var done = 0L
        var doneItems = 0
        fun report(current: String?) = listener?.onProgress(Progress(done, total, doneItems, items, current))
    }

    private suspend fun transfer(sources: List<Path>, destDir: Path, policy: ConflictPolicy, move: Boolean, progress: ProgressListener?): OpResult {
        val ok = ArrayList<String>()
        val skipped = ArrayList<String>()
        val failed = ArrayList<Failure>()
        val affected = HashSet<String>()
        val counter = Counter(sources.sumOf { runCatching { sizeOf(it) }.getOrDefault(0L) }, sources.size, progress)
        for (src in sources) {
            currentCoroutineContext().ensureActive()
            try {
                if (!Files.exists(src, LinkOption.NOFOLLOW_LINKS)) throw OpException(FailureReason.NotFound)
                val absSrc = src.toAbsolutePath().normalize()
                val absDest = destDir.toAbsolutePath().normalize()
                if (src.isDirectory(LinkOption.NOFOLLOW_LINKS) && absDest.startsWith(absSrc)) throw OpException(FailureReason.IntoItself)
                var target = destDir.resolve(src.name)
                if (target.toAbsolutePath().normalize() == absSrc) {
                    // Copying onto itself creates a numbered copy; moving onto itself is a no-op.
                    if (move) { skipped += src.toString(); continue }
                    target = FileNames.unique(destDir, src.name)
                } else if (Files.exists(target, LinkOption.NOFOLLOW_LINKS)) {
                    when (policy) {
                        ConflictPolicy.Skip -> {
                            skipped += src.toString()
                            counter.done += runCatching { sizeOf(src) }.getOrDefault(0L)
                            counter.doneItems++
                            counter.report(null)
                            continue
                        }
                        ConflictPolicy.KeepBoth -> target = FileNames.unique(destDir, src.name)
                        ConflictPolicy.Replace -> if (!(src.isDirectory(LinkOption.NOFOLLOW_LINKS) && target.isDirectory(LinkOption.NOFOLLOW_LINKS))) deleteRecursively(target)
                    }
                }
                if (move && tryRename(src, target)) {
                    counter.done += runCatching { sizeOf(target) }.getOrDefault(0L)
                } else {
                    copyTree(src, target, counter)
                    if (move) deleteRecursively(src)
                }
                counter.doneItems++
                counter.report(null)
                ok += target.toString()
                affected += target.toString()
                if (move) affected += src.toString()
            } catch (c: CancellationException) {
                throw c
            } catch (t: Throwable) {
                failed += Failure(src.toString(), t.reason(), t.message)
            }
        }
        return OpResult(ok, skipped, failed, affected)
    }

    /** Same-volume move by rename; false when it has to be copied instead. */
    private fun tryRename(src: Path, target: Path): Boolean {
        if (Files.exists(target, LinkOption.NOFOLLOW_LINKS)) return false // merging directories
        return try {
            Files.move(src, target, StandardCopyOption.ATOMIC_MOVE)
            true
        } catch (e: AtomicMoveNotSupportedException) {
            false
        } catch (e: FileSystemException) {
            if (e is NoSuchFileException || e is AccessDeniedException || e is FileAlreadyExistsException) throw e
            false
        }
    }

    private suspend fun copyTree(src: Path, target: Path, counter: Counter) {
        if (src.isDirectory(LinkOption.NOFOLLOW_LINKS)) {
            if (!Files.exists(target)) Files.createDirectory(target)
            val children = Files.newDirectoryStream(src).use { it.toList() }
            for (child in children) {
                currentCoroutineContext().ensureActive()
                val t = target.resolve(child.name)
                if (Files.exists(t, LinkOption.NOFOLLOW_LINKS) && !(child.isDirectory(LinkOption.NOFOLLOW_LINKS) && t.isDirectory(LinkOption.NOFOLLOW_LINKS))) deleteRecursively(t)
                copyTree(child, t, counter)
            }
            runCatching { Files.setLastModifiedTime(target, Files.getLastModifiedTime(src)) }
        } else if (Files.isSymbolicLink(src)) {
            Files.copy(src, target, LinkOption.NOFOLLOW_LINKS)
        } else {
            copyFile(src, target, counter)
        }
    }

    private suspend fun copyFile(src: Path, target: Path, counter: Counter) {
        val buf = ByteArray(256 * 1024)
        var complete = false
        try {
            Files.newInputStream(src).use { input ->
                Files.newOutputStream(target).use { out ->
                    while (true) {
                        currentCoroutineContext().ensureActive()
                        val n = input.read(buf)
                        if (n < 0) break
                        out.write(buf, 0, n)
                        counter.done += n
                        counter.report(src.name)
                    }
                }
            }
            runCatching { Files.setLastModifiedTime(target, FileTime.fromMillis(Files.getLastModifiedTime(src).toMillis())) }
            complete = true
        } finally {
            if (!complete) runCatching { Files.deleteIfExists(target) }
        }
    }

    companion object {
        fun sizeOf(p: Path): Long {
            if (!p.isDirectory(LinkOption.NOFOLLOW_LINKS)) return Files.size(p)
            var total = 0L
            Files.walk(p).use { s -> s.forEach { if (!Files.isDirectory(it, LinkOption.NOFOLLOW_LINKS)) total += runCatching { Files.size(it) }.getOrDefault(0L) } }
            return total
        }

        fun deleteRecursively(p: Path) {
            if (p.isDirectory(LinkOption.NOFOLLOW_LINKS)) {
                Files.newDirectoryStream(p).use { s -> s.toList() }.forEach { deleteRecursively(it) }
            }
            Files.delete(p)
        }
    }
}

class OpException(val reason: FailureReason, message: String? = null) : IOException(message ?: reason.name)

internal fun Throwable.reason(): FailureReason = when (this) {
    is OpException -> reason
    is NoSuchFileException -> FailureReason.NotFound
    is FileAlreadyExistsException -> FailureReason.AlreadyExists
    is DirectoryNotEmptyException -> FailureReason.AlreadyExists
    is AccessDeniedException, is SecurityException -> FailureReason.PermissionDenied
    is IOException -> if (message?.contains("space", ignoreCase = true) == true) FailureReason.NoSpace else FailureReason.Io
    else -> FailureReason.Io
}

internal fun Throwable.toOp(target: Path): OpException = this as? OpException ?: OpException(reason(), message ?: target.toString())
