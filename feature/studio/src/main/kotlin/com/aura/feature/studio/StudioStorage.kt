package com.aura.feature.studio

import android.util.AtomicFile
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.theme.ThemeSpec
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** A saved state of the theme being designed, kept so a session can be recovered or rolled back. */
data class Checkpoint(
    val id: String,
    val createdMs: Long,
    val reason: CheckpointReason,
    val themeName: String,
)

/** Why a checkpoint was written; shown in the recovery list. */
enum class CheckpointReason(val key: String) {
    SessionStart("session-start"),
    Autosave("autosave"),
    BeforeApply("before-apply"),
    BeforeImport("before-import"),
    BeforeRestore("before-restore"),
    BeforeReset("before-reset"),
    Manual("manual");

    companion object {
        fun of(key: String): CheckpointReason = entries.firstOrNull { it.key == key } ?: Autosave
    }
}

/**
 * The Studio's files: recovery checkpoints of the theme being edited (`checkpoints/`), the user's
 * own templates (`templates/`) and the pictures copied in for image layers (`images/`, written by
 * the host). Checkpoints use the shareable theme format, so one can also be read by the theme
 * library; every write is atomic.
 */
class StudioStorage(
    private val dir: File,
    private val io: CoroutineDispatcher = Dispatchers.IO,
    private val clock: () -> Long = System::currentTimeMillis,
    private val maxCheckpoints: Int = 16,
) {
    private val checkpointDir = File(dir, "checkpoints")
    private val templateDir = File(dir, "templates")
    private val mutex = Mutex()
    private val _checkpoints = MutableStateFlow<List<Checkpoint>>(emptyList())
    private val _templates = MutableStateFlow<List<StudioTemplate>>(emptyList())

    /** Newest first. */
    val checkpoints: StateFlow<List<Checkpoint>> = _checkpoints.asStateFlow()

    /** The user's templates, newest first. */
    val templates: StateFlow<List<StudioTemplate>> = _templates.asStateFlow()

    suspend fun refresh() = mutex.withLock { withContext(io) { readCheckpoints(); readTemplates() } }

    /**
     * Keeps a copy of [theme]. Nothing is written when it matches the newest checkpoint, so opening
     * the Studio repeatedly without changes does not push older states out.
     */
    suspend fun checkpoint(theme: ThemeSpec, reason: CheckpointReason): Checkpoint? = mutex.withLock {
        withContext(io) {
            val text = ConfigCodec.encodeTheme(theme)
            val newest = checkpointFiles().maxByOrNull { it.lastModified() }
            if (newest != null && runCatching { readFile(newest) }.getOrNull() == text) return@withContext null
            checkpointDir.mkdirs()
            val now = clock()
            var file = File(checkpointDir, "cp-${stamp(now)}_${reason.key}.json")
            var n = 1
            while (file.exists()) file = File(checkpointDir, "cp-${stamp(now)}-${n++}_${reason.key}.json")
            val ok = runCatching { writeFile(file, text); file.setLastModified(now) }.isSuccess
            checkpointFiles().sortedByDescending { it.lastModified() }.drop(maxCheckpoints).forEach { it.delete() }
            readCheckpoints()
            if (ok) Checkpoint(file.name, now, reason, theme.name) else null
        }
    }

    suspend fun load(checkpoint: Checkpoint): ThemeSpec? = withContext(io) {
        val file = File(checkpointDir, checkpoint.id).takeIf { it.isFile && it.parentFile == checkpointDir } ?: return@withContext null
        runCatching { ConfigCodec.decodeTheme(readFile(file)).getOrThrow() }.getOrNull()
    }

    suspend fun delete(checkpoint: Checkpoint) = mutex.withLock {
        withContext(io) {
            File(checkpointDir, checkpoint.id).takeIf { it.parentFile == checkpointDir }?.delete()
            readCheckpoints()
        }
    }

    suspend fun saveTemplate(template: StudioTemplate): Boolean = mutex.withLock {
        withContext(io) {
            templateDir.mkdirs()
            val ok = runCatching { writeFile(templateFile(template.id), TemplateCodec.encode(template)) }.isSuccess
            readTemplates()
            ok
        }
    }

    suspend fun deleteTemplate(id: String): Boolean = mutex.withLock {
        withContext(io) {
            val ok = templateFile(id).delete()
            readTemplates()
            ok
        }
    }

    /** Where pictures the user adds are copied (at screen size) by the host. */
    val imagesDir: File get() = File(dir, "images")

    /**
     * Deletes copied pictures that no saved file mentions any more: not the configuration or its
     * backups, a library theme, a checkpoint or a template. Every `.json` file under [roots] is
     * searched for the picture's file name. Pictures newer than [minAgeMs] are always kept (one
     * just added may not be written anywhere yet), and nothing is deleted if [roots] is empty or a
     * file can't be read. Returns how many pictures were removed.
     */
    suspend fun pruneImages(roots: List<File>, minAgeMs: Long = 6 * 60 * 60_000L): Int = mutex.withLock {
        withContext(io) {
            if (roots.isEmpty()) return@withContext 0
            val now = clock()
            val unused = (imagesDir.listFiles { f -> f.isFile } ?: emptyArray())
                .filter { now - it.lastModified() >= minAgeMs }
                .mapTo(mutableSetOf()) { it.name }
            if (unused.isEmpty()) return@withContext 0
            for (root in roots) {
                for (f in root.walkTopDown().onEnter { it != imagesDir }) {
                    if (unused.isEmpty()) break
                    if (!f.isFile || ".json" !in f.name) continue
                    val text = runCatching { f.readText(Charsets.UTF_8) }.getOrNull() ?: return@withContext 0
                    unused.removeAll { it in text }
                }
            }
            unused.count { File(imagesDir, it).delete() }
        }
    }

    private fun readCheckpoints() {
        _checkpoints.value = checkpointFiles().sortedByDescending { it.lastModified() }.map { f ->
            val reason = CheckpointReason.of(f.name.substringAfter('_').removeSuffix(".json"))
            val name = runCatching { ConfigCodec.decodeTheme(readFile(f)).getOrThrow().name }.getOrDefault("")
            Checkpoint(f.name, f.lastModified(), reason, name)
        }
    }

    private fun readTemplates() {
        _templates.value = (templateDir.listFiles { f -> f.isFile && f.name.endsWith(".json") } ?: emptyArray())
            .mapNotNull { f -> runCatching { TemplateCodec.decode(readFile(f)).getOrThrow() }.getOrNull()?.copy(builtIn = false) }
            .sortedByDescending { it.createdMs }
    }

    private fun checkpointFiles(): List<File> =
        (checkpointDir.listFiles { f -> f.isFile && f.name.startsWith("cp-") && f.name.endsWith(".json") } ?: emptyArray()).toList()

    private fun templateFile(id: String) = File(templateDir, id.replace(Regex("[^A-Za-z0-9_-]"), "_") + ".json")

    private fun readFile(f: File): String = String(AtomicFile(f).readFully(), Charsets.UTF_8)

    private fun writeFile(f: File, text: String) {
        val file = AtomicFile(f)
        val out = file.startWrite()
        try {
            out.write(text.toByteArray(Charsets.UTF_8))
            file.finishWrite(out)
        } catch (t: Throwable) {
            file.failWrite(out); throw t
        }
    }

    private fun stamp(ms: Long) = SimpleDateFormat("yyyyMMdd-HHmmss-SSS", Locale.ROOT).format(Date(ms))
}
