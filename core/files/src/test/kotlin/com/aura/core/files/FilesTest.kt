package com.aura.core.files

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.Rule
import org.junit.rules.TemporaryFolder
import java.io.ByteArrayOutputStream
import java.nio.file.Files
import java.nio.file.Path
import java.nio.file.attribute.FileTime
import java.time.Clock
import java.time.Instant
import java.time.ZoneOffset
import java.util.zip.GZIPOutputStream
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream
import kotlin.io.path.name
import kotlin.io.path.readText
import kotlin.io.path.writeBytes
import kotlin.io.path.writeText
import kotlin.random.Random
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class FilesTest {
    @get:Rule
    val tmp = TemporaryFolder()

    private val ops = FileOps()

    private fun root(): Path = tmp.newFolder().toPath()

    private fun file(p: Path, text: String = "x", mtime: Long? = null): Path {
        Files.createDirectories(p.parent)
        p.writeText(text)
        mtime?.let { Files.setLastModifiedTime(p, FileTime.fromMillis(it)) }
        return p
    }

    private fun bytes(p: Path, n: Int, seed: Int = 1): Path {
        Files.createDirectories(p.parent)
        p.writeBytes(Random(seed).nextBytes(n))
        return p
    }

    @Test
    fun namesAreValidatedAndMadeUnique() {
        assertEquals(null, FileNames.validate("Holiday 2026.jpg"))
        assertEquals(null, FileNames.validate("تقرير.pdf"))
        listOf("", " ", ".", "..", "a/b", "a:b", "what?", "name.", "x".repeat(256)).forEach { assertTrue(FileNames.validate(it) != null, it) }
        assertEquals("tar.gz", FileNames.extension("backup.tar.gz"))
        assertEquals("", FileNames.extension(".nomedia"))
        val dir = root()
        file(dir.resolve("photo.jpg"))
        file(dir.resolve("photo (1).jpg"))
        assertEquals("photo (2).jpg", FileNames.unique(dir, "photo.jpg").name)
        file(dir.resolve("backup.tar.gz"))
        assertEquals("backup (1).tar.gz", FileNames.unique(dir, "backup.tar.gz").name)
    }

    @Test
    fun listingSortsFiltersAndHidesDotFiles() {
        val dir = root()
        file(dir.resolve("b.txt"), "12345", mtime = 3_000)
        file(dir.resolve("a.jpg"), "1", mtime = 1_000)
        file(dir.resolve("صورة العائلة.png"), "123", mtime = 2_000)
        file(dir.resolve(".secret"), "s")
        Files.createDirectory(dir.resolve("zeta"))
        file(dir.resolve("zeta/inner.txt"))
        assertEquals(listOf("zeta", "a.jpg", "b.txt", "صورة العائلة.png"), ops.list(dir).map { it.name })
        assertEquals(1, ops.list(dir).first().childCount)
        assertEquals(listOf("zeta", "b.txt", "صورة العائلة.png", "a.jpg"), ops.list(dir, ListOptions(sort = SortKey.Size, ascending = false)).map { it.name })
        assertEquals(listOf("a.jpg", "صورة العائلة.png", "b.txt", "zeta"), ops.list(dir, ListOptions(sort = SortKey.Modified, foldersFirst = false)).map { it.name }.filter { it != "zeta" } + "zeta")
        assertEquals(5, ops.list(dir, ListOptions(showHidden = true)).size)
        assertEquals(listOf("zeta", "a.jpg", "صورة العائلة.png"), ops.list(dir, ListOptions(kinds = setOf(EntryKind.Image))).map { it.name })
        // Arabic letter variants match: ة/ه.
        assertEquals(listOf("صورة العائلة.png"), ops.list(dir, ListOptions(nameFilter = "صوره")).map { it.name })
    }

    @Test
    fun renameAndCreateFolder() {
        val dir = root()
        val a = file(dir.resolve("a.txt"), "A")
        file(dir.resolve("b.txt"), "B")
        assertEquals(FailureReason.InvalidName, (ops.rename(a, "bad/name").exceptionOrNull() as OpException).reason)
        assertEquals(FailureReason.AlreadyExists, (ops.rename(a, "b.txt").exceptionOrNull() as OpException).reason)
        val renamed = ops.rename(a, "Notes.txt").getOrThrow()
        assertEquals("A", renamed.readText())
        assertFalse(Files.exists(a))
        assertTrue(Files.isDirectory(ops.createFolder(dir, "Projects").getOrThrow()))
        assertEquals(FailureReason.AlreadyExists, (ops.createFolder(dir, "Projects").exceptionOrNull() as OpException).reason)
    }

    @Test
    fun copyHandlesFoldersConflictsAndProgress() = runBlocking {
        val src = root()
        val dest = root()
        file(src.resolve("album/one.jpg"), "1", mtime = 1_700_000_000_000)
        file(src.resolve("album/sub/two.jpg"), "22")
        file(src.resolve("note.txt"), "note")
        file(dest.resolve("note.txt"), "old")
        val seen = ArrayList<Progress>()
        val r = ops.copy(listOf(src.resolve("album"), src.resolve("note.txt")), dest, ConflictPolicy.Skip) { seen += it }
        assertEquals(listOf(src.resolve("note.txt").toString()), r.skipped)
        assertEquals("22", dest.resolve("album/sub/two.jpg").readText())
        assertEquals(1_700_000_000_000, Files.getLastModifiedTime(dest.resolve("album/one.jpg")).toMillis())
        assertEquals("old", dest.resolve("note.txt").readText())
        assertEquals(seen.last().totalBytes, seen.last().doneBytes)

        ops.copy(listOf(src.resolve("note.txt")), dest, ConflictPolicy.KeepBoth)
        assertEquals("note", dest.resolve("note (1).txt").readText())
        ops.copy(listOf(src.resolve("note.txt")), dest, ConflictPolicy.Replace)
        assertEquals("note", dest.resolve("note.txt").readText())

        // Copy into itself is refused; copy onto its own folder makes a numbered copy.
        assertEquals(FailureReason.IntoItself, ops.copy(listOf(src.resolve("album")), src.resolve("album/sub"), ConflictPolicy.Skip).failed.single().reason)
        val dup = ops.copy(listOf(src.resolve("note.txt")), src, ConflictPolicy.Skip)
        assertEquals(src.resolve("note (1).txt").toString(), dup.succeeded.single())
    }

    @Test
    fun moveRenamesOrMergesAndRefusesCycles() = runBlocking {
        val a = root()
        val b = root()
        file(a.resolve("docs/x.txt"), "x")
        file(b.resolve("docs/y.txt"), "y")
        file(a.resolve("solo.txt"), "s")
        val r = ops.move(listOf(a.resolve("docs"), a.resolve("solo.txt")), b, ConflictPolicy.Replace)
        assertTrue(r.ok, r.failed.toString())
        assertEquals(setOf("x.txt", "y.txt"), Files.list(b.resolve("docs")).use { s -> s.map { it.name }.toList().toSet() })
        assertFalse(Files.exists(a.resolve("docs")))
        assertFalse(Files.exists(a.resolve("solo.txt")))
        assertTrue(a.resolve("solo.txt").toString() in r.affected && b.resolve("solo.txt").toString() in r.affected)
        assertEquals(FailureReason.IntoItself, ops.move(listOf(b.resolve("docs")), b.resolve("docs"), ConflictPolicy.Skip).failed.single().reason)
    }

    @Test
    fun cancelledCopyLeavesNoPartialFile() {
        val src = root()
        val dest = root()
        val big = bytes(src.resolve("big.bin"), 4 * 1024 * 1024)
        runBlocking {
            var job: Job? = null
            job = launch(Dispatchers.IO) {
                ops.copy(listOf(big), dest, ConflictPolicy.Skip) { p -> if (p.doneBytes >= 512 * 1024) job?.cancel() }
            }
            job.join()
            assertTrue(job.isCancelled)
        }
        assertFalse(Files.exists(dest.resolve("big.bin")))
    }

    @Test
    fun trashRestoresAndPurges() = runBlocking {
        val vol = root()
        val clock = object : Clock() {
            var ms = 1_000_000L
            override fun getZone() = ZoneOffset.UTC
            override fun withZone(zone: java.time.ZoneId?) = this
            override fun instant(): Instant = Instant.ofEpochMilli(ms)
        }
        val trash = Trash(vol.resolve(".aura-trash"), clock)
        val trashingOps = FileOps { trash }
        val photo = file(vol.resolve("DCIM/photo.jpg"), "pixels")
        val folder = file(vol.resolve("Docs/a/b.txt"), "b").parent.parent
        val r = trashingOps.delete(listOf(photo, folder), toTrash = true)
        assertTrue(r.ok)
        assertFalse(Files.exists(photo))
        assertTrue(Files.exists(vol.resolve(".aura-trash/.nomedia")))
        assertEquals(2, trash.items().size)
        val item = trash.items().first { it.name == "photo.jpg" }
        assertEquals(6, item.sizeBytes)
        file(photo, "new photo with the same name")
        val restored = trash.restore(item.id)
        assertEquals("photo (1).jpg", restored.name)
        assertEquals("pixels", restored.readText())
        clock.ms += 31L * 24 * 3600 * 1000
        assertEquals(1, trash.purgeOlderThan(30L * 24 * 3600 * 1000))
        assertTrue(trash.items().isEmpty())
        // Permanent delete without a trash.
        val gone = file(vol.resolve("tmp.txt"))
        ops.delete(listOf(gone), toTrash = true)
        assertFalse(Files.exists(gone))
    }

    @Test
    fun zipRoundTripAndSafety() = runBlocking {
        val src = root()
        file(src.resolve("Trip/day1.txt"), "beach")
        file(src.resolve("Trip/photos/sunset.jpg"), "orange")
        file(src.resolve("readme.md"), "# hi")
        val zip = src.resolve("trip.zip")
        Archives.zip(listOf(src.resolve("Trip"), src.resolve("readme.md")), zip)
        assertEquals(setOf("Trip/", "Trip/day1.txt", "Trip/photos/", "Trip/photos/sunset.jpg", "readme.md"), Archives.list(zip).map { it.name }.toSet())
        val out = root()
        val top = Archives.extract(zip, out)
        assertEquals(setOf("Trip", "readme.md"), top.map { it.name }.toSet())
        assertEquals("orange", out.resolve("Trip/photos/sunset.jpg").readText())

        // Zip-slip: entries escaping the destination are never written.
        val evil = src.resolve("evil.zip")
        ZipOutputStream(Files.newOutputStream(evil)).use { z ->
            for (name in listOf("../escaped.txt", "/abs.txt", "ok/../../up.txt", "safe.txt")) {
                z.putNextEntry(ZipEntry(name)); z.write("pwn".toByteArray()); z.closeEntry()
            }
        }
        val dest = root().resolve("inner")
        Archives.extract(evil, dest)
        assertTrue(Files.exists(dest.resolve("safe.txt")))
        assertFalse(Files.exists(dest.parent.resolve("escaped.txt")))
        assertFalse(Files.exists(dest.parent.resolve("up.txt")))
        assertEquals(listOf("safe.txt"), Files.list(dest).use { s -> s.map { it.name }.toList() })

        // Decompression bombs stop at the size limit and leave no partial file.
        val bomb = src.resolve("bomb.zip")
        ZipOutputStream(Files.newOutputStream(bomb)).use { z -> z.putNextEntry(ZipEntry("zeros.bin")); z.write(ByteArray(2_000_000)); z.closeEntry() }
        val bombDest = root()
        val e = assertFailsWith<OpException> { Archives.extract(bomb, bombDest, ExtractLimits(maxTotalBytes = 1_000_000)) }
        assertEquals(FailureReason.NoSpace, e.reason)
        assertFalse(Files.exists(bombDest.resolve("zeros.bin")))
    }

    /** Minimal ustar writer for test fixtures. */
    private fun tarBytes(entries: List<Triple<String, Char, ByteArray>>): ByteArray {
        val out = ByteArrayOutputStream()
        fun header(name: String, type: Char, size: Int, prefix: String = "") {
            val h = ByteArray(512)
            name.toByteArray().copyInto(h, 0)
            "0000644".toByteArray().copyInto(h, 100)
            "%011o".format(size).toByteArray().copyInto(h, 124)
            "%011o".format(1_700_000_000).toByteArray().copyInto(h, 136)
            h[156] = type.code.toByte()
            "ustar\u000000".toByteArray().copyInto(h, 257)
            prefix.toByteArray().copyInto(h, 345)
            "        ".toByteArray().copyInto(h, 148)
            val sum = h.sumOf { it.toInt() and 0xff }
            "%06o\u0000 ".format(sum).toByteArray().copyInto(h, 148)
            out.write(h)
        }
        fun data(b: ByteArray) {
            out.write(b)
            out.write(ByteArray((512 - b.size % 512) % 512))
        }
        for ((name, type, body) in entries) {
            if (name.length > 100) {
                header("././@LongLink", 'L', name.length + 1)
                data(name.toByteArray() + 0)
                header(name.take(100), type, body.size)
            } else header(name, type, body.size)
            if (body.isNotEmpty()) data(body)
        }
        out.write(ByteArray(1024))
        return out.toByteArray()
    }

    @Test
    fun tarGzExtractionSkipsLinksAndHandlesLongNames() = runBlocking {
        val src = root()
        val longName = "project/" + "deep-folder-name/".repeat(7) + "file.txt"
        val tar = tarBytes(
            listOf(
                Triple("project/", '5', ByteArray(0)),
                Triple("project/a.txt", '0', "alpha".toByteArray()),
                Triple("project/link", '2', ByteArray(0)),
                Triple(longName, '0', "long".toByteArray()),
                Triple("../outside.txt", '0', "no".toByteArray()),
            ),
        )
        val tgz = src.resolve("backup.tar.gz")
        GZIPOutputStream(Files.newOutputStream(tgz)).use { it.write(tar) }
        assertEquals(listOf("project", "project/a.txt", longName, "../outside.txt"), Archives.list(tgz).map { it.name })
        val dest = root().resolve("x")
        Archives.extract(tgz, dest)
        assertEquals("alpha", dest.resolve("project/a.txt").readText())
        assertEquals("long", dest.resolve(longName).readText())
        assertFalse(Files.exists(dest.resolve("project/link")))
        assertFalse(Files.exists(dest.parent.resolve("outside.txt")))
    }

    @Test
    fun searchStreamsMatchesAndSkipsPrivateFolders() = runBlocking {
        val vol = root()
        file(vol.resolve("Documents/فاتورة الكهرباء.pdf"))
        file(vol.resolve("Documents/Invoice March.pdf"))
        file(vol.resolve("Pictures/invoice-scan.jpg"))
        file(vol.resolve(".hidden/invoice.txt"))
        file(vol.resolve("Android/data/com.app/invoice.db"))
        val hits = FileSearch.search(vol, SearchQuery(text = "invoice")).toList().map { it.name }.toSet()
        assertEquals(setOf("Invoice March.pdf", "invoice-scan.jpg"), hits)
        assertEquals(listOf("Invoice March.pdf"), FileSearch.search(vol, SearchQuery(text = "invoice", kinds = setOf(EntryKind.Document))).toList().map { it.name })
        assertEquals(listOf("فاتورة الكهرباء.pdf"), FileSearch.search(vol, SearchQuery(text = "فاتوره")).toList().map { it.name })
        assertEquals(1, FileSearch.search(vol, SearchQuery(maxResults = 1)).toList().size)
    }

    @Test
    fun analyzerFindsDuplicatesAndCleanupCandidates() = runBlocking {
        val vol = root()
        val now = 1_800_000_000_000L
        bytes(vol.resolve("DCIM/clip.mp4"), 3_000_000, seed = 7)
        bytes(vol.resolve("Download/clip copy.mp4"), 3_000_000, seed = 7)
        bytes(vol.resolve("Download/other.mp4"), 3_000_000, seed = 8) // same size, different content
        val oldPdf = bytes(vol.resolve("Download/manual.pdf"), 10_000)
        Files.setLastModifiedTime(oldPdf, FileTime.fromMillis(now - 200L * 24 * 3600 * 1000))
        bytes(vol.resolve("Download/game.apk"), 50_000)
        bytes(vol.resolve("DCIM/.thumbnails/t1.jpg"), 20_000)
        Files.createDirectories(vol.resolve("Empty/Nested"))
        val report = StorageAnalyzer(nowMs = { now }).analyze(vol)
        assertEquals(6, report.fileCount)
        assertEquals(9_080_000L, report.totalBytes)
        assertEquals(EntryKind.Video, report.byKind.first().kind)
        val dup = report.duplicates.single()
        assertEquals(listOf(vol.resolve("DCIM/clip.mp4").toString(), vol.resolve("Download/clip copy.mp4").toString()), dup.paths)
        assertEquals(3_000_000L, dup.wastedBytes)
        assertFalse(report.duplicatesPartial)
        assertEquals(listOf("manual.pdf"), report.oldDownloads.map { it.name })
        assertEquals(listOf("game.apk"), report.installers.map { it.name })
        assertEquals(listOf(vol.resolve("Empty/Nested").toString()), report.emptyDirs)
        assertEquals(vol.resolve("Download").toString(), report.largestDirs.first().first)
        val cleanup = StorageAnalyzer(nowMs = { now }).cleanup(report)
        assertEquals(CleanupCategory.Duplicates, cleanup.first().category)
        assertEquals(listOf(vol.resolve("Download/clip copy.mp4").toString()), cleanup.first().paths)
        assertEquals(setOf(CleanupCategory.Duplicates, CleanupCategory.Installers, CleanupCategory.OldDownloads, CleanupCategory.ThumbnailCaches, CleanupCategory.EmptyFolders), cleanup.map { it.category }.toSet())
    }
}
