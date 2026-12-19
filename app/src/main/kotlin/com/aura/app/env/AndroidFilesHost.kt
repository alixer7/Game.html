package com.aura.app.env

import android.content.ActivityNotFoundException
import android.content.ClipData
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.pdf.PdfRenderer
import android.media.ThumbnailUtils
import android.net.Uri
import android.os.ParcelFileDescriptor
import android.os.storage.StorageManager
import android.os.StatFs
import android.provider.MediaStore
import android.util.Size
import android.webkit.MimeTypeMap
import androidx.activity.ComponentActivity
import androidx.activity.result.IntentSenderRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.core.content.FileProvider
import androidx.core.graphics.drawable.toBitmap
import androidx.lifecycle.lifecycleScope
import com.aura.app.AuraGraph
import com.aura.app.shell.ShellState
import com.aura.core.files.EntryKind
import com.aura.core.files.FileEntry
import com.aura.core.files.FileKinds
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaFilter
import com.aura.core.system.content.MediaItem
import com.aura.feature.files.FileVolume
import com.aura.feature.files.FilesHost
import com.aura.launcher.R
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.withContext
import java.io.File

/**
 * The file manager's Android side: volumes from [StorageManager], FileProvider URIs with one-time
 * read grants for open/share, thumbnails (images, video, audio art, APK icons, PDF first pages),
 * the media index for browsing without All files access, and system-confirmed media deletion.
 */
class AndroidFilesHost(
    private val activity: ComponentActivity,
    private val graph: AuraGraph,
    private val shell: ShellState,
    private val requester: CapabilityRequester,
) : FilesHost {
    private val app = activity.applicationContext
    private val resolver = activity.contentResolver
    private val authority = "${app.packageName}.files"
    private val deleteLauncher = activity.registerForActivityResult(ActivityResultContracts.StartIntentSenderForResult()) { }

    override val allFilesAccess: StateFlow<Boolean> = graph.capabilities.state
        .map { it[Capability.AllFiles]?.granted == true }
        .stateIn(activity.lifecycleScope, SharingStarted.Eagerly, graph.capabilities.has(Capability.AllFiles))

    override fun requestAllFiles() = requester.request(Capability.AllFiles)
    override fun requestMedia() = requester.request(Capability.Media)

    override fun volumes(): List<FileVolume> = runCatching {
        val sm = app.getSystemService(StorageManager::class.java)
        val samples = com.aura.core.system.monitor.StorageVolumes.read(app)
        sm.storageVolumes.mapNotNull { v ->
            val dir = v.directory ?: return@mapNotNull null
            if (v.state != android.os.Environment.MEDIA_MOUNTED) return@mapNotNull null
            val sample = if (v.isPrimary) samples.firstOrNull { it.id == "primary" } else samples.firstOrNull { it.id == (v.uuid ?: dir.name) }
            val fs = if (sample == null) runCatching { StatFs(dir.path) }.getOrNull() else null
            FileVolume(
                id = if (v.isPrimary) "primary" else v.uuid ?: dir.name,
                label = v.getDescription(app) ?: dir.name,
                path = dir.path,
                totalBytes = sample?.totalBytes ?: fs?.totalBytes ?: 0L,
                freeBytes = sample?.freeBytes ?: fs?.availableBytes ?: 0L,
                primary = v.isPrimary,
                removable = v.isRemovable,
            )
        }
    }.getOrDefault(emptyList())

    private fun uriFor(path: String): Uri? = runCatching { FileProvider.getUriForFile(app, authority, File(path)) }.getOrNull()

    private fun mimeOf(name: String): String =
        MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: FileKinds.mime(name)

    private fun start(intent: Intent) {
        try {
            activity.startActivity(intent)
        } catch (_: ActivityNotFoundException) {
            shell.message = activity.getString(R.string.shell_no_app)
        } catch (_: SecurityException) {
            shell.message = activity.getString(R.string.shell_no_app)
        }
    }

    override fun open(entry: FileEntry) {
        if (entry.kind == EntryKind.Apk) {
            // Installing goes through Android's package installer, which asks the user.
            val uri = uriFor(entry.path) ?: return
            start(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
            return
        }
        val uri = uriFor(entry.path) ?: return
        start(Intent(Intent.ACTION_VIEW).setDataAndType(uri, mimeOf(entry.name)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
    }

    override fun openWith(entry: FileEntry) {
        val uri = uriFor(entry.path) ?: return
        val view = Intent(Intent.ACTION_VIEW).setDataAndType(uri, mimeOf(entry.name)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        start(Intent.createChooser(view, entry.name))
    }

    override fun share(entries: List<FileEntry>) {
        val uris = entries.filterNot { it.isDirectory }.mapNotNull { uriFor(it.path) }
        if (uris.isEmpty()) return
        val mimes = entries.map { mimeOf(it.name) }.distinct()
        val type = if (mimes.size == 1) mimes.first() else mimes.map { it.substringBefore('/') }.distinct().singleOrNull()?.let { "$it/*" } ?: "*/*"
        val send = if (uris.size == 1) {
            Intent(Intent.ACTION_SEND).setType(type).putExtra(Intent.EXTRA_STREAM, uris.first())
        } else {
            Intent(Intent.ACTION_SEND_MULTIPLE).setType(type).putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(uris))
        }
        send.clipData = ClipData.newRawUri(null, uris.first()).apply { uris.drop(1).forEach { addItem(ClipData.Item(it)) } }
        send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        start(Intent.createChooser(send, null))
    }

    override suspend fun thumbnail(entry: FileEntry, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        val file = File(entry.path)
        val size = Size(sizePx, sizePx)
        runCatching {
            when (entry.kind) {
                EntryKind.Image -> ThumbnailUtils.createImageThumbnail(file, size, null)
                EntryKind.Video -> ThumbnailUtils.createVideoThumbnail(file, size, null)
                EntryKind.Audio -> ThumbnailUtils.createAudioThumbnail(file, size, null)
                EntryKind.Apk -> apkIcon(entry.path, sizePx)
                EntryKind.Document -> if (entry.name.endsWith(".pdf", ignoreCase = true)) pdfPage(file, sizePx) else null
                else -> null
            }?.asImageBitmap()
        }.getOrNull()
    }

    private fun apkIcon(path: String, sizePx: Int): Bitmap? {
        val pm = app.packageManager
        val info = pm.getPackageArchiveInfo(path, 0)?.applicationInfo ?: return null
        info.sourceDir = path
        info.publicSourceDir = path
        return info.loadIcon(pm).toBitmap(sizePx, sizePx)
    }

    private fun pdfPage(file: File, sizePx: Int): Bitmap? =
        ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY).use { fd ->
            PdfRenderer(fd).use { renderer ->
                if (renderer.pageCount == 0) return null
                renderer.openPage(0).use { page ->
                    val scale = sizePx.toFloat() / maxOf(page.width, page.height)
                    val bmp = Bitmap.createBitmap((page.width * scale).toInt().coerceAtLeast(1), (page.height * scale).toInt().coerceAtLeast(1), Bitmap.Config.ARGB_8888)
                    Canvas(bmp).drawColor(Color.WHITE)
                    page.render(bmp, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY)
                    bmp
                }
            }
        }

    override fun scan(paths: Collection<String>) {
        val list = paths.filter { it.isNotEmpty() }.distinct()
        if (list.isEmpty()) return
        android.media.MediaScannerConnection.scanFile(app, list.toTypedArray(), null, null)
    }

    private fun mediaAllowed() = graph.capabilities.has(Capability.Media) || graph.capabilities.has(Capability.AllFiles)

    override suspend fun media(category: MediaCategory, limit: Int): List<MediaItem>? =
        if (!mediaAllowed()) null else graph.media.byCategory(category, limit)

    override suspend fun find(filter: MediaFilter, limit: Int): List<MediaItem>? = if (!mediaAllowed()) null else graph.media.find(filter, limit)

    override suspend fun recent(limit: Int): List<MediaItem>? = if (!mediaAllowed()) null else graph.media.recentFiles(limit)

    override fun openMedia(item: MediaItem) {
        start(Intent(Intent.ACTION_VIEW).setDataAndType(item.uri, item.mime ?: "*/*").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
    }

    override fun shareMedia(items: List<MediaItem>) {
        if (items.isEmpty()) return
        val uris = ArrayList(items.map { it.uri })
        val type = items.mapNotNull { it.mime }.distinct().singleOrNull() ?: "*/*"
        val send = if (uris.size == 1) Intent(Intent.ACTION_SEND).setType(type).putExtra(Intent.EXTRA_STREAM, uris.first())
        else Intent(Intent.ACTION_SEND_MULTIPLE).setType(type).putParcelableArrayListExtra(Intent.EXTRA_STREAM, uris)
        send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        start(Intent.createChooser(send, null))
    }

    /** Android shows its own confirmation for each request; nothing is deleted without it. */
    override fun deleteMedia(items: List<MediaItem>) {
        if (items.isEmpty()) return
        runCatching {
            val pending = MediaStore.createDeleteRequest(resolver, items.map { it.uri })
            deleteLauncher.launch(IntentSenderRequest.Builder(pending.intentSender).build())
        }.onFailure { shell.message = activity.getString(R.string.shell_tool_failed) }
    }

    override suspend fun mediaThumbnail(item: MediaItem, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        runCatching { resolver.loadThumbnail(item.uri, Size(sizePx, sizePx), null).asImageBitmap() }.getOrNull()
    }
}
