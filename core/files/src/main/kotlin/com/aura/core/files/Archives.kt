package com.aura.core.files

import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.EOFException
import java.io.InputStream
import java.nio.charset.Charset
import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.Path
import java.nio.file.attribute.FileTime
import java.util.Locale
import java.util.zip.GZIPInputStream
import java.util.zip.ZipEntry
import java.util.zip.ZipException
import java.util.zip.ZipFile
import java.util.zip.ZipOutputStream
import kotlin.io.path.isDirectory
import kotlin.io.path.name

data class ArchiveEntry(val name: String, val size: Long, val isDirectory: Boolean, val modifiedMs: Long)

enum class ArchiveFormat { Zip, Tar, TarGz, Gzip }

/** Limits that protect against malicious archives (path traversal, decompression bombs). */
data class ExtractLimits(val maxEntries: Int = 100_000, val maxTotalBytes: Long = 32L shl 30)

/**
 * Archive support for the file manager: create ZIP; list and extract ZIP (incl. APK/JAR), TAR,
 * TAR.GZ/TGZ and single-file GZ. Entries are never written outside the destination directory and
 * links inside archives are skipped. RAR and 7z are detected but not extracted (they can be opened
 * with another installed app).
 */
object Archives {

    fun format(name: String): ArchiveFormat? {
        val n = name.lowercase(Locale.ROOT)
        return when {
            n.endsWith(".tar.gz") || n.endsWith(".tgz") -> ArchiveFormat.TarGz
            n.endsWith(".tar") -> ArchiveFormat.Tar
            n.endsWith(".gz") -> ArchiveFormat.Gzip
            n.endsWith(".zip") || n.endsWith(".apk") || n.endsWith(".jar") || n.endsWith(".epub") || n.endsWith(".xapk") || n.endsWith(".apks") -> ArchiveFormat.Zip
            else -> null
        }
    }

    // ---- Create ---------------------------------------------------------------------------- //

    suspend fun zip(sources: List<Path>, target: Path, progress: ProgressListener? = null) {
        val total = sources.sumOf { FileOps.sizeOf(it) }
        var done = 0L
        var complete = false
        try {
            ZipOutputStream(BufferedOutputStream(Files.newOutputStream(target), 256 * 1024)).use { zos ->
                val buf = ByteArray(256 * 1024)
                suspend fun add(p: Path, entryName: String) {
                    currentCoroutineContext().ensureActive()
                    if (Files.isSymbolicLink(p)) return
                    if (p.isDirectory(LinkOption.NOFOLLOW_LINKS)) {
                        zos.putNextEntry(ZipEntry("$entryName/").apply { lastModifiedTime = Files.getLastModifiedTime(p) })
                        zos.closeEntry()
                        val children = Files.newDirectoryStream(p).use { it.toList() }.sortedBy { it.name }
                        for (c in children) add(c, "$entryName/${c.name}")
                    } else {
                        zos.putNextEntry(ZipEntry(entryName).apply { lastModifiedTime = Files.getLastModifiedTime(p) })
                        Files.newInputStream(p).use { input ->
                            while (true) {
                                currentCoroutineContext().ensureActive()
                                val n = input.read(buf)
                                if (n < 0) break
                                zos.write(buf, 0, n)
                                done += n
                                progress?.onProgress(Progress(done, total, 0, sources.size, p.name))
                            }
                        }
                        zos.closeEntry()
                    }
                }
                for (s in sources) add(s, s.name)
            }
            complete = true
        } finally {
            if (!complete) runCatching { Files.deleteIfExists(target) }
        }
    }

    // ---- List ------------------------------------------------------------------------------ //

    suspend fun list(archive: Path): List<ArchiveEntry> = when (format(archive.name)) {
        ArchiveFormat.Zip -> openZip(archive).use { zf -> zf.entries().toList().map { ArchiveEntry(it.name, it.size, it.isDirectory, it.time) } }
        ArchiveFormat.Tar -> Files.newInputStream(archive).use { tarEntries(BufferedInputStream(it), null) }
        ArchiveFormat.TarGz -> Files.newInputStream(archive).use { tarEntries(BufferedInputStream(GZIPInputStream(it, 64 * 1024)), null) }
        ArchiveFormat.Gzip -> listOf(ArchiveEntry(archive.name.dropLast(3), -1, false, Files.getLastModifiedTime(archive).toMillis()))
        null -> throw OpException(FailureReason.Unsupported, "unsupported archive")
    }

    // ---- Extract --------------------------------------------------------------------------- //

    /** Extracts into [dest] (created if needed). Returns the top-level paths that were created. */
    suspend fun extract(archive: Path, dest: Path, limits: ExtractLimits = ExtractLimits(), progress: ProgressListener? = null): List<Path> {
        Files.createDirectories(dest)
        val root = dest.toAbsolutePath().normalize()
        val created = LinkedHashSet<Path>()
        val budget = Budget(limits)
        when (format(archive.name)) {
            ArchiveFormat.Zip -> openZip(archive).use { zf ->
                val entries = zf.entries().toList()
                val total = entries.sumOf { it.size.coerceAtLeast(0) }
                var done = 0L
                for (e in entries) {
                    currentCoroutineContext().ensureActive()
                    budget.entry()
                    val out = safeResolve(root, e.name) ?: continue
                    topLevel(root, out)?.let { created.add(it) }
                    if (e.isDirectory) {
                        Files.createDirectories(out)
                        continue
                    }
                    Files.createDirectories(out.parent)
                    zf.getInputStream(e).use { input -> done += write(input, out, budget) { n -> progress?.onProgress(Progress(done + n, total, 0, entries.size, e.name)) } }
                    if (e.time > 0) runCatching { Files.setLastModifiedTime(out, FileTime.fromMillis(e.time)) }
                }
            }
            ArchiveFormat.Tar -> Files.newInputStream(archive).use { tarEntries(BufferedInputStream(it), TarSink(root, budget, created, progress)) }
            ArchiveFormat.TarGz -> Files.newInputStream(archive).use { tarEntries(BufferedInputStream(GZIPInputStream(it, 64 * 1024)), TarSink(root, budget, created, progress)) }
            ArchiveFormat.Gzip -> {
                val out = FileNames.unique(root, archive.name.dropLast(3))
                GZIPInputStream(Files.newInputStream(archive), 64 * 1024).use { write(it, out, budget) { n -> progress?.onProgress(Progress(n, -1, 0, 1, out.name)) } }
                created.add(out)
            }
            null -> throw OpException(FailureReason.Unsupported, "unsupported archive")
        }
        return created.toList()
    }

    // ---------------------------------------------------------------------------------------- //

    private class Budget(val limits: ExtractLimits) {
        var entries = 0
        var bytes = 0L
        fun entry() {
            if (++entries > limits.maxEntries) throw OpException(FailureReason.Unsupported, "archive has too many entries")
        }
        fun add(n: Int) {
            bytes += n
            if (bytes > limits.maxTotalBytes) throw OpException(FailureReason.NoSpace, "archive expands beyond the allowed size")
        }
    }

    private class TarSink(val root: Path, val budget: Budget, val created: MutableSet<Path>, val progress: ProgressListener?)

    /** Resolves an entry name inside [root]; null for names that would escape it (zip-slip). */
    internal fun safeResolve(root: Path, name: String): Path? {
        if (name.isEmpty() || name.contains('\u0000') || name.startsWith("/") || name.startsWith("\\") || Regex("^[A-Za-z]:").containsMatchIn(name)) return null
        val out = root.resolve(name.replace('\\', '/')).normalize()
        return if (out.startsWith(root) && out != root) out else null
    }

    private fun topLevel(root: Path, p: Path): Path? = root.relativize(p).firstOrNull()?.let { root.resolve(it) }

    private suspend fun write(input: InputStream, out: Path, budget: Budget, onBytes: (Long) -> Unit): Long {
        var written = 0L
        var complete = false
        try {
            Files.newOutputStream(out).use { os ->
                val buf = ByteArray(128 * 1024)
                while (true) {
                    currentCoroutineContext().ensureActive()
                    val n = input.read(buf)
                    if (n < 0) break
                    budget.add(n)
                    os.write(buf, 0, n)
                    written += n
                    onBytes(written)
                }
            }
            complete = true
        } finally {
            if (!complete) runCatching { Files.deleteIfExists(out) }
        }
        return written
    }

    private fun openZip(p: Path): ZipFile = try {
        ZipFile(p.toFile(), Charsets.UTF_8)
    } catch (e: ZipException) {
        // Older Windows tools store names in the OEM code page instead of UTF-8.
        ZipFile(p.toFile(), Charset.forName("IBM437"))
    }

    // ---- Minimal ustar/GNU tar reader -------------------------------------------------------- //

    private fun readFully(input: InputStream, buf: ByteArray): Boolean {
        var off = 0
        while (off < buf.size) {
            val n = input.read(buf, off, buf.size - off)
            if (n < 0) {
                if (off == 0) return false
                throw EOFException("truncated tar")
            }
            off += n
        }
        return true
    }

    private fun field(h: ByteArray, off: Int, len: Int): String {
        var end = off
        while (end < off + len && h[end] != 0.toByte()) end++
        return String(h, off, end - off, Charsets.UTF_8)
    }

    private fun octal(h: ByteArray, off: Int, len: Int): Long {
        // GNU base-256 encoding for large sizes.
        if (h[off].toInt() and 0x80 != 0) {
            var v = 0L
            for (i in off + 1 until off + len) v = (v shl 8) or (h[i].toLong() and 0xff)
            return v
        }
        val s = field(h, off, len).trim()
        return if (s.isEmpty()) 0 else s.toLong(8)
    }

    private fun skip(input: InputStream, n: Long) {
        var left = n
        val buf = ByteArray(8192)
        while (left > 0) {
            val r = input.read(buf, 0, minOf(buf.size.toLong(), left).toInt())
            if (r < 0) throw EOFException("truncated tar")
            left -= r
        }
    }

    private suspend fun tarEntries(input: InputStream, sink: TarSink?): List<ArchiveEntry> {
        val out = ArrayList<ArchiveEntry>()
        val header = ByteArray(512)
        var longName: String? = null
        while (readFully(input, header)) {
            currentCoroutineContext().ensureActive()
            if (header.all { it == 0.toByte() }) break
            val size = octal(header, 124, 12)
            val type = header[156].toInt().toChar()
            val padded = (size + 511) / 512 * 512
            val prefix = if (field(header, 257, 6).startsWith("ustar")) field(header, 345, 155) else ""
            var name = longName ?: (if (prefix.isNotEmpty()) "$prefix/" else "") + field(header, 0, 100)
            longName = null
            when (type) {
                'L', 'x' -> {
                    // GNU long name or PAX extended header carrying a path.
                    val data = ByteArray(size.toInt().coerceAtMost(1 shl 20))
                    readFully(input, data)
                    skip(input, padded - data.size)
                    val text = String(data, Charsets.UTF_8)
                    longName = if (type == 'L') text.trimEnd('\u0000') else Regex("\\d+ path=([^\\n]*)\\n").find(text)?.groupValues?.get(1)
                    continue
                }
                'g' -> { skip(input, padded); continue }
            }
            val mtime = octal(header, 136, 12) * 1000
            val isDir = type == '5' || name.endsWith("/")
            val isFile = type == '0' || type == '\u0000' || type == '7'
            name = name.trimEnd('/')
            if (sink == null) {
                if (isDir || isFile) out += ArchiveEntry(name, if (isDir) 0 else size, isDir, mtime)
                skip(input, padded)
                continue
            }
            sink.budget.entry()
            val target = safeResolve(sink.root, name)
            if (target == null || !(isDir || isFile)) { skip(input, padded); continue } // links and devices are skipped
            topLevel(sink.root, target)?.let { sink.created.add(it) }
            if (isDir) {
                Files.createDirectories(target)
                skip(input, padded)
                continue
            }
            Files.createDirectories(target.parent)
            val bounded = object : InputStream() {
                var left = size
                override fun read(): Int = if (left <= 0) -1 else input.read().also { if (it >= 0) left-- }
                override fun read(b: ByteArray, off: Int, len: Int): Int {
                    if (left <= 0) return -1
                    val n = input.read(b, off, minOf(len.toLong(), left).toInt())
                    if (n > 0) left -= n
                    return n
                }
            }
            write(bounded, target, sink.budget) { n -> sink.progress?.onProgress(Progress(n, size, 0, 0, name)) }
            skip(input, padded - size)
            if (mtime > 0) runCatching { Files.setLastModifiedTime(target, FileTime.fromMillis(mtime)) }
        }
        return out
    }
}
