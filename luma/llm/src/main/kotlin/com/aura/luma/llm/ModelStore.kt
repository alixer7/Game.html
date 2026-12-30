package com.aura.luma.llm

import android.app.DownloadManager
import android.content.Context
import android.net.Uri
import android.provider.OpenableColumns
import androidx.core.content.edit
import androidx.core.net.toUri
import com.aura.core.assistant.brain.AddProblem
import com.aura.core.assistant.brain.IncomingModel
import com.aura.core.assistant.brain.IncomingStage
import com.aura.core.assistant.brain.InstalledModel
import com.aura.core.assistant.brain.KnownModel
import com.aura.core.assistant.brain.KnownModels
import com.aura.core.assistant.brain.ModelNews
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.security.MessageDigest

/**
 * The models on this phone: a folder of model files that belongs to Aura, and the ways into it.
 * Downloads are Android's own (DownloadManager), so they go on without Aura, wait for Wi-Fi and
 * pick up where they stopped. A file only gets its proper name once it is complete, is a model
 * that chats and, where the checksum is known, is exactly the published one.
 */
class ModelStore(
    context: Context,
    private val scope: CoroutineScope,
    /** A model has been added. */
    private val onAdded: (InstalledModel) -> Unit,
) {
    private val app = context.applicationContext
    private val downloads = app.getSystemService(DownloadManager::class.java)
    /** The downloads that were asked for, by DownloadManager's number. */
    private val asked = app.getSharedPreferences("luma_models", Context.MODE_PRIVATE)
    private val finishing = Mutex()

    /** DownloadManager can only write to shared storage; Aura's own part of it needs no permission. */
    val folder: File = (app.getExternalFilesDir(FOLDER) ?: File(app.filesDir, FOLDER)).also { it.mkdirs() }

    private val _installed = MutableStateFlow(list())
    val installed: StateFlow<List<InstalledModel>> = _installed.asStateFlow()

    private val downloading = MutableStateFlow(asked.all.keys.mapNotNull(String::toLongOrNull).mapNotNull(::ask).map { it.incoming(0, IncomingStage.Waiting) })
    private val copying = MutableStateFlow<List<IncomingModel>>(emptyList())
    private val copies = HashMap<String, Job>()
    private val _incoming = MutableStateFlow(downloading.value)
    val incoming: StateFlow<List<IncomingModel>> = _incoming.asStateFlow()

    private val _news = MutableStateFlow<ModelNews?>(null)
    val news: StateFlow<ModelNews?> = _news.asStateFlow()

    fun newsRead() { _news.value = null }

    init {
        scope.launch { combine(downloading, copying) { a, b -> a + b }.collect { _incoming.value = it } }
        // DownloadManager doesn't tell how far it is: asked now and then, while someone is looking.
        scope.launch {
            combine(_incoming.subscriptionCount, downloading) { seen, d -> seen > 0 && d.isNotEmpty() }.distinctUntilChanged().collectLatest { look ->
                while (look) {
                    checkDownloads()
                    delay(POLL_MS)
                }
            }
        }
    }

    fun freeBytes(): Long = folder.usableSpace

    fun file(name: String): File = File(folder, name)

    fun refresh() {
        scope.launch {
            _installed.value = withContext(Dispatchers.IO) { list() }
            checkDownloads()
        }
    }

    private fun list(): List<InstalledModel> = folder.listFiles { f -> f.isFile && f.name.endsWith(SUFFIX) }.orEmpty().map(::installedAs).sortedBy { it.title.lowercase() }

    private fun installedAs(f: File): InstalledModel {
        val known = KnownModels.ofFile(f.name, f.length())
        return InstalledModel(f.name, known?.title ?: f.name.removeSuffix(SUFFIX), f.length(), known)
    }

    fun delete(name: String) {
        file(name).delete()
        _installed.value = list()
    }

    // Downloads ------------------------------------------------------------------------------

    /** One asked for: what it is called, how large it is and its checksum, as far as known. */
    private class Ask(val id: Long, val file: String, val title: String, val bytes: Long?, val sha256: String?) {
        fun incoming(received: Long, stage: IncomingStage, total: Long? = null) = IncomingModel(file, title, received, total ?: bytes, stage)
    }

    private fun ask(id: Long): Ask? = asked.getString(id.toString(), null)?.let { runCatching { JSONObject(it) }.getOrNull() }?.let { o ->
        Ask(id, o.getString("file"), o.getString("title"), o.optLong("bytes").takeIf { it > 0 }, o.optString("sha256").takeIf { it.isNotEmpty() })
    }

    fun fetch(model: KnownModel, mobileData: Boolean) = fetch(model.url, model.file, model.title, model.sizeBytes, model.sha256, mobileData)

    fun fetchLink(link: String, mobileData: Boolean) {
        val found = ModelLink.of(link)
        if (found == null) _news.value = ModelNews.NotAdded(link.trim().take(80), AddProblem.BadLink)
        else fetch(found.url, found.file, found.file.removeSuffix(SUFFIX), null, null, mobileData)
    }

    private fun fetch(url: String, file: String, title: String, bytes: Long?, sha256: String?, mobileData: Boolean) {
        if (file(file).exists() || _incoming.value.any { it.file == file }) return
        if (freeBytes() < (bytes ?: 0) + SPARE_BYTES) {
            _news.value = ModelNews.NotAdded(title, AddProblem.NoSpace)
            return
        }
        file(file + PART).delete()
        val id = try {
            downloads.enqueue(
                DownloadManager.Request(url.toUri())
                    .setTitle(title)
                    .setDescription(app.getString(R.string.luma_model_download))
                    .setMimeType("application/octet-stream")
                    .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE)
                    .setAllowedOverMetered(mobileData)
                    .setAllowedOverRoaming(false)
                    .setDestinationInExternalFilesDir(app, FOLDER, file + PART),
            )
        } catch (_: RuntimeException) {
            // The download app is switched off, or there is no shared storage now.
            _news.value = ModelNews.NotAdded(title, AddProblem.Failed)
            return
        }
        asked.edit { putString(id.toString(), JSONObject().put("file", file).put("title", title).put("bytes", bytes ?: 0).put("sha256", sha256.orEmpty()).toString()) }
        downloading.update { it + Ask(id, file, title, bytes, sha256).incoming(0, IncomingStage.Waiting) }
    }

    /** Android says that one of its downloads has ended; true if it was one of these. */
    suspend fun downloadEnded(id: Long): Boolean {
        if (ask(id) == null) return false
        checkDownloads()
        return true
    }

    private fun forget(ask: Ask) {
        downloads.remove(ask.id)
        asked.edit { remove(ask.id.toString()) }
        file(ask.file + PART).delete()
        downloading.update { list -> list.filterNot { it.file == ask.file } }
    }

    /** Looks how the downloads are doing, and takes in what is complete. */
    private suspend fun checkDownloads(): Unit = finishing.withLock {
        withContext(Dispatchers.IO) {
            val asks = asked.all.keys.mapNotNull(String::toLongOrNull).mapNotNull(::ask)
            for (a in asks) {
                val now = downloads.query(DownloadManager.Query().setFilterById(a.id))?.use { c ->
                    if (!c.moveToFirst()) null
                    else Triple(
                        c.getInt(c.getColumnIndexOrThrow(DownloadManager.COLUMN_STATUS)),
                        c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR)),
                        c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_TOTAL_SIZE_BYTES)),
                    ) to c.getInt(c.getColumnIndexOrThrow(DownloadManager.COLUMN_REASON))
                }
                val (progress, reason) = now ?: run { forget(a); null } ?: continue
                val (status, received, total) = progress
                when (status) {
                    DownloadManager.STATUS_SUCCESSFUL -> {
                        show(a.incoming(received, IncomingStage.Checking, total.takeIf { it > 0 }))
                        val part = file(a.file + PART)
                        val problem = check(part, a.sha256) ?: if (part.renameTo(file(a.file))) null else AddProblem.Failed
                        forget(a)
                        settled(a.title, a.file, problem)
                    }
                    DownloadManager.STATUS_FAILED -> {
                        forget(a)
                        settled(a.title, a.file, if (reason == DownloadManager.ERROR_INSUFFICIENT_SPACE) AddProblem.NoSpace else AddProblem.Failed)
                    }
                    else -> show(a.incoming(received, if (status == DownloadManager.STATUS_RUNNING) IncomingStage.Running else IncomingStage.Waiting, total.takeIf { it > 0 }))
                }
            }
        }
    }

    private fun show(m: IncomingModel) = downloading.update { list -> list.map { if (it.file == m.file) m else it } }

    private fun settled(title: String, name: String, problem: AddProblem?) {
        if (problem != null) {
            _news.value = ModelNews.NotAdded(title, problem)
            return
        }
        _installed.value = list()
        val model = installedAs(file(name))
        _news.value = ModelNews.Added(model)
        onAdded(model)
    }

    /** What is wrong with a complete file, or null. */
    private fun check(part: File, sha256: String?): AddProblem? = when {
        !part.isFile -> AddProblem.Failed
        GgufFacts.of(part)?.chats != true -> AddProblem.NotAModel
        sha256 != null && sha256(part) != sha256 -> AddProblem.Damaged
        else -> null
    }

    // From a file ----------------------------------------------------------------------------

    /** Copies in the file the user picked; it may be on a card or in a cloud folder. */
    fun addFile(uri: String) {
        val source = uri.toUri()
        val (shown, size) = describe(source)
        val name = ModelLink.fileName(shown) ?: run {
            _news.value = ModelNews.NotAdded(shown, AddProblem.NotAModel)
            return
        }
        val title = name.removeSuffix(SUFFIX)
        if (_incoming.value.any { it.file == name }) return
        if (size != null && freeBytes() < size + SPARE_BYTES) {
            _news.value = ModelNews.NotAdded(title, AddProblem.NoSpace)
            return
        }
        copying.update { it + IncomingModel(name, title, 0, size, IncomingStage.Running) }
        copies[name] = scope.launch {
            val part = file(name + PART)
            val problem = try {
                withContext(Dispatchers.IO) {
                    copy(source, part) { done -> copying.update { list -> list.map { if (it.file == name) it.copy(receivedBytes = done) else it } } }
                    check(part, null) ?: if (part.renameTo(file(name))) null else AddProblem.Failed
                }
            } catch (c: CancellationException) {
                part.delete()
                throw c
            } catch (_: IOException) {
                if (freeBytes() < SPARE_BYTES) AddProblem.NoSpace else AddProblem.Failed
            } catch (_: SecurityException) {
                AddProblem.Failed
            } finally {
                copies.remove(name)
                copying.update { list -> list.filterNot { it.file == name } }
            }
            if (problem != null) part.delete()
            settled(title, name, problem)
        }
    }

    private suspend fun copy(source: Uri, target: File, onProgress: (Long) -> Unit) {
        val input = app.contentResolver.openInputStream(source) ?: throw IOException("can't be read")
        input.use { from ->
            target.outputStream().use { to ->
                val buffer = ByteArray(1 shl 20)
                var done = 0L
                var shown = 0L
                while (true) {
                    kotlinx.coroutines.currentCoroutineContext().ensureActive()
                    val n = from.read(buffer)
                    if (n < 0) break
                    to.write(buffer, 0, n)
                    done += n
                    if (done - shown >= 16L shl 20) { shown = done; onProgress(done) }
                }
            }
        }
    }

    private fun describe(uri: Uri): Pair<String, Long?> = runCatching {
        app.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
            if (c.moveToFirst()) c.getString(0).orEmpty() to (if (c.isNull(1)) null else c.getLong(1)) else null
        }
    }.getOrNull() ?: (uri.lastPathSegment.orEmpty().substringAfterLast('/') to null)

    fun stop(name: String) {
        copies[name]?.cancel()
        asked.all.keys.mapNotNull(String::toLongOrNull).mapNotNull(::ask).filter { it.file == name }.forEach(::forget)
    }

    private companion object {
        const val FOLDER = "models"
        const val SUFFIX = ModelLink.SUFFIX
        const val PART = ".part"
        const val POLL_MS = 800L

        /** Left free for the phone itself. */
        const val SPARE_BYTES = 500_000_000L

        fun sha256(f: File): String {
            val digest = MessageDigest.getInstance("SHA-256")
            f.inputStream().use { input ->
                val buffer = ByteArray(1 shl 20)
                while (true) {
                    val n = input.read(buffer)
                    if (n < 0) break
                    digest.update(buffer, 0, n)
                }
            }
            return digest.digest().joinToString("") { "%02x".format(it) }
        }
    }
}

/** A web address that a model file can be fetched from. */
internal class ModelLink private constructor(val url: String, val file: String) {
    companion object {
        const val SUFFIX = ".gguf"

        /** Reads what the user pasted; a file's page on huggingface.co counts as the file. Null if it isn't a secure link to a model file. */
        fun of(link: String): ModelLink? {
            val uri = runCatching { link.trim().toUri() }.getOrNull() ?: return null
            if (!uri.scheme.equals("https", ignoreCase = true) || uri.host.isNullOrEmpty()) return null
            val path = uri.pathSegments
            val file = fileName(path.lastOrNull().orEmpty()) ?: return null
            val hub = uri.host.equals("huggingface.co", ignoreCase = true) || uri.host.equals("hf.co", ignoreCase = true)
            // owner / model / blob / version / folders and file
            val direct = if (hub && path.size >= 5 && path[2] == "blob") uri.buildUpon().path((path.take(2) + "resolve" + path.drop(3)).joinToString("/", "/")).build() else uri
            return ModelLink(direct.toString(), file)
        }

        /** [name] as a file name for the models folder; null if it isn't a model file, or only a part of one. */
        fun fileName(name: String): String? {
            if (!name.endsWith(SUFFIX, ignoreCase = true) || SPLIT.containsMatchIn(name)) return null
            val clean = name.dropLast(SUFFIX.length).replace(Regex("[^\\p{L}\\p{N}._-]+"), "-").trim('-', '.').take(80)
            return if (clean.isEmpty()) null else clean + SUFFIX
        }

        private val SPLIT = Regex("-\\d{5}-of-\\d{5}\\.", RegexOption.IGNORE_CASE)
    }
}
