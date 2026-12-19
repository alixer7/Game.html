package com.aura.feature.files

import android.net.Uri
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.core.data.ConfigStore
import com.aura.core.files.ConflictPolicy
import com.aura.core.files.EntryKind
import com.aura.core.files.FailureReason
import com.aura.core.files.FileEntry
import com.aura.core.model.config.FileSort
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaItem
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runTest
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.io.File
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** A storage volume rooted in a temporary folder; records media-index notifications. */
class FakeFilesHost(root: File, private val drawThumbnails: Boolean = false) : FilesHost {
    val volume = FileVolume("primary", "Internal storage", root.absolutePath, 64L shl 30, 20L shl 30, primary = true, removable = false)
    val scanned = mutableListOf<String>()
    val opened = mutableListOf<String>()
    val shared = mutableListOf<List<String>>()
    val access = MutableStateFlow(true)
    var accessRequests = 0
    override val allFilesAccess: StateFlow<Boolean> get() = access
    override fun requestAllFiles() { accessRequests++ }
    override fun volumes() = listOf(volume)
    override fun open(entry: FileEntry) { opened += entry.path }
    override fun openWith(entry: FileEntry) { opened += entry.path }
    override fun share(entries: List<FileEntry>) { shared += entries.map { it.path } }
    override suspend fun thumbnail(entry: FileEntry, sizePx: Int): ImageBitmap? =
        if (drawThumbnails && entry.kind == EntryKind.Image) gradientThumb(entry.name.hashCode(), sizePx) else null
    override fun scan(paths: Collection<String>) { scanned += paths }
    override suspend fun media(category: MediaCategory, limit: Int): List<MediaItem>? = emptyList()
    override suspend fun recent(limit: Int): List<MediaItem>? = listOf(MediaItem(Uri.parse("content://media/external/file/1"), "notes.txt", "text/plain", 12, 0, "Documents/"))
    override fun requestMedia() {}
    override fun openMedia(item: MediaItem) {}
    override fun shareMedia(items: List<MediaItem>) {}
    override fun deleteMedia(items: List<MediaItem>) {}
    override suspend fun mediaThumbnail(item: MediaItem, sizePx: Int): ImageBitmap? = if (drawThumbnails) gradientThumb(item.name.hashCode(), sizePx) else null

    /** A stand-in photo: a soft two-colour gradient with a sun, different per seed. */
    private fun gradientThumb(seed: Int, size: Int): ImageBitmap {
        val bmp = android.graphics.Bitmap.createBitmap(size, size, android.graphics.Bitmap.Config.ARGB_8888)
        val canvas = android.graphics.Canvas(bmp)
        val hues = floatArrayOf(((seed ushr 3) % 360).toFloat(), ((seed ushr 11) % 360).toFloat())
        val c1 = android.graphics.Color.HSVToColor(floatArrayOf(hues[0], 0.55f, 0.95f))
        val c2 = android.graphics.Color.HSVToColor(floatArrayOf(hues[1], 0.65f, 0.55f))
        val paint = android.graphics.Paint().apply { shader = android.graphics.LinearGradient(0f, 0f, 0f, size.toFloat(), c1, c2, android.graphics.Shader.TileMode.CLAMP) }
        canvas.drawRect(0f, 0f, size.toFloat(), size.toFloat(), paint)
        canvas.drawCircle(size * 0.7f, size * 0.32f, size * 0.12f, android.graphics.Paint().apply { color = android.graphics.Color.argb(220, 255, 244, 214) })
        return bmp.asImageBitmap()
    }
}

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class FilesControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private val storeScope = CoroutineScope(SupervisorJob())
    private var controllerScope: CoroutineScope? = null
    @After fun tearDown() { controllerScope?.cancel(); storeScope.cancel() }

    private lateinit var root: File
    private lateinit var host: FakeFilesHost

    private fun TestScope.controller(): FilesController {
        root = tmp.newFolder("storage")
        File(root, "Download").mkdirs()
        File(root, "Pictures/Trips").mkdirs()
        File(root, "Download/report.pdf").writeText("pdf")
        File(root, "Download/notes.txt").writeText("hello world")
        File(root, "Pictures/beach.jpg").writeBytes(ByteArray(2048))
        File(root, ".hidden").writeText("x")
        host = FakeFilesHost(root)
        // A scope on the test scheduler (not backgroundScope, which advanceUntilIdle does not drain).
        val dispatcher = StandardTestDispatcher(testScheduler)
        val scope = CoroutineScope(SupervisorJob() + dispatcher).also { controllerScope = it }
        return FilesController(ConfigStore(tmp.newFolder("config"), storeScope), host, scope, io = dispatcher)
    }

    private fun FilesController.names() = (listing.value as Listing.Ready).entries.map { it.name }

    @Test fun browsesFoldersFirstHidesDotFilesAndClimbsBackToTheOverview() = runTest {
        val c = controller()
        c.open(root.path); advanceUntilIdle()
        assertEquals(listOf("Download", "Pictures"), c.names())
        c.setShowHidden(true); advanceUntilIdle()
        assertTrue(".hidden" in c.names())
        c.open(File(root, "Pictures/Trips").path); advanceUntilIdle()
        assertEquals(listOf("Internal storage", "Pictures", "Trips"), c.crumbs().map { it.first })
        assertTrue(c.up()); advanceUntilIdle()
        assertEquals(File(root, "Pictures").path, c.dir.value)
        assertTrue(c.up()); assertTrue(c.up())
        assertNull(c.dir.value, "the volume root goes back to the overview")
        assertFalse(c.up())
    }

    @Test fun sortingBySizeAndToggleDirection() = runTest {
        val c = controller()
        c.open(File(root, "Download").path); advanceUntilIdle()
        assertEquals(listOf("notes.txt", "report.pdf"), c.names())
        c.setSort(FileSort.Size); advanceUntilIdle()
        assertEquals(listOf("notes.txt", "report.pdf"), c.names(), "largest first")
        c.setSort(FileSort.Size); advanceUntilIdle()
        assertEquals(listOf("report.pdf", "notes.txt"), c.names(), "a second tap reverses")
    }

    @Test fun copyPasteDuplicatesInPlaceAndAsksOnRealConflicts() = runTest {
        val c = controller()
        val notes = File(root, "Download/notes.txt")
        c.open(File(root, "Download").path); advanceUntilIdle()
        c.toggle(notes.path); c.copy()
        assertEquals(Clip(listOf(notes.path), cut = false), c.clip.value)
        c.paste(); advanceUntilIdle()
        assertNull(c.pendingPaste.value, "pasting into the same folder makes a copy without asking")
        assertTrue(File(root, "Download/notes (1).txt").exists())
        assertTrue(host.scanned.any { it.endsWith("notes (1).txt") }, "the media index hears about new files")
        assertNotNull(c.clip.value, "a copy can be pasted again")

        File(root, "Pictures/notes.txt").writeText("other")
        c.open(File(root, "Pictures").path); advanceUntilIdle()
        c.paste(); advanceUntilIdle()
        val pending = assertNotNull(c.pendingPaste.value, "a different file with the same name is a conflict")
        assertEquals(listOf(notes.path), pending.conflicts)
        c.resolvePaste(ConflictPolicy.Skip); advanceUntilIdle()
        assertEquals("other", File(root, "Pictures/notes.txt").readText(), "skip leaves the existing file")
        c.paste(); advanceUntilIdle()
        c.resolvePaste(ConflictPolicy.Replace); advanceUntilIdle()
        assertEquals("hello world", File(root, "Pictures/notes.txt").readText())
    }

    @Test fun cutPasteMovesAndClearsTheClipboard() = runTest {
        val c = controller()
        val pdf = File(root, "Download/report.pdf")
        c.cut(listOf(pdf.path))
        c.open(File(root, "Pictures").path); advanceUntilIdle()
        c.paste(); advanceUntilIdle()
        assertFalse(pdf.exists())
        assertTrue(File(root, "Pictures/report.pdf").exists())
        assertNull(c.clip.value)
        assertTrue("report.pdf" in c.names())
    }

    @Test fun deleteGoesToTheVolumeTrashAndRestores() = runTest {
        val c = controller()
        val jpg = File(root, "Pictures/beach.jpg")
        assertTrue(c.canTrash(listOf(jpg.path)))
        c.delete(listOf(jpg.path), permanently = false); advanceUntilIdle()
        assertFalse(jpg.exists())
        assertTrue(File(root, FilesController.TRASH_DIR).isDirectory, "the trash lives on the same volume")
        c.loadTrash(); advanceUntilIdle()
        val entry = c.trash.value.single()
        assertEquals("beach.jpg", entry.item.name)
        c.restore(entry); advanceUntilIdle()
        assertTrue(jpg.exists())
        assertTrue(c.trash.value.isEmpty())
    }

    @Test fun permanentDeleteWhenTrashIsOff() = runTest {
        val c = controller()
        c.setUseTrash(false); advanceUntilIdle()
        val txt = File(root, "Download/notes.txt")
        assertFalse(c.canTrash(listOf(txt.path)))
        c.delete(listOf(txt.path), permanently = false); advanceUntilIdle()
        assertFalse(txt.exists())
        c.loadTrash(); advanceUntilIdle()
        assertTrue(c.trash.value.isEmpty())
    }

    @Test fun renameValidatesNamesAndCreatesFolders() = runTest {
        val c = controller()
        c.open(File(root, "Download").path); advanceUntilIdle()
        val txt = File(root, "Download/notes.txt")
        assertEquals(FailureReason.InvalidName, c.rename(txt.path, "bad/name"))
        assertEquals(FailureReason.AlreadyExists, c.rename(txt.path, "report.pdf"))
        assertNull(c.rename(txt.path, "todo.txt"))
        advanceUntilIdle()
        assertTrue(File(root, "Download/todo.txt").exists())
        assertNull(c.createFolder("Projects")); advanceUntilIdle()
        assertTrue(File(root, "Download/Projects").isDirectory)
        assertEquals(listOf("Projects", "report.pdf", "todo.txt"), c.names())
    }

    @Test fun compressAndExtractRoundTrip() = runTest {
        val c = controller()
        c.open(File(root, "Download").path); advanceUntilIdle()
        c.compress(listOf(File(root, "Download/notes.txt").path, File(root, "Download/report.pdf").path), "bundle"); advanceUntilIdle()
        val zip = File(root, "Download/bundle.zip")
        assertTrue(zip.exists())
        assertEquals(setOf("notes.txt", "report.pdf"), c.archiveEntries(zip.path)!!.map { it.name }.toSet())
        c.extract(zip.path); advanceUntilIdle()
        assertEquals("hello world", File(root, "Download/bundle/notes.txt").readText())
    }

    @Test fun searchStreamsMatchesAndFiltersByKind() = runTest {
        val c = controller()
        c.search("note", root = root.path); advanceUntilIdle()
        val s = assertNotNull(c.search.value)
        assertFalse(s.running)
        assertEquals(listOf("notes.txt"), s.results.map { it.name })
        c.search("", setOf(EntryKind.Image)); advanceUntilIdle()
        assertEquals(listOf("beach.jpg"), c.search.value!!.results.map { it.name })
        c.closeSearch()
        assertNull(c.search.value)
    }

    @Test fun favoritesAndAnalysis() = runTest {
        val c = controller()
        val dl = File(root, "Download").path
        c.toggleFavorite(dl); advanceUntilIdle()
        assertTrue(c.isFavorite(dl))
        c.toggleFavorite(dl); advanceUntilIdle()
        assertFalse(c.isFavorite(dl))
        c.analyze(host.volume); advanceUntilIdle()
        val report = assertNotNull(c.analysis.value?.report)
        assertTrue(report.fileCount >= 3)
        assertEquals("beach.jpg", report.largestFiles.first().name)
    }
}
