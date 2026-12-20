package com.aura.core.data

import android.util.AtomicFile
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.theme.BuiltInThemes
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
import java.util.UUID

/** One entry of the theme library. Built-in themes are read-only; user themes live in files. */
data class ThemeEntry(val theme: ThemeSpec, val builtIn: Boolean, val modifiedMs: Long)

/**
 * Saved visual configurations: the six built-in themes plus the user's own, each stored as an
 * exported theme document (the same format used for sharing) under `themes/<id>.json`.
 */
class ThemeLibrary(
    private val dir: File,
    private val io: CoroutineDispatcher = Dispatchers.IO,
    private val clock: () -> Long = System::currentTimeMillis,
    private val newId: () -> String = { "user-" + UUID.randomUUID().toString().take(8) },
) {
    private val mutex = Mutex()
    private val _entries = MutableStateFlow(builtIns())
    val entries: StateFlow<List<ThemeEntry>> = _entries.asStateFlow()

    private fun builtIns() = BuiltInThemes.all().map { ThemeEntry(it.copy(builtIn = true), builtIn = true, modifiedMs = 0) }

    suspend fun refresh(): List<ThemeEntry> = mutex.withLock {
        withContext(io) {
            val user = (dir.listFiles { f -> f.isFile && f.name.endsWith(".json") } ?: emptyArray()).mapNotNull { f ->
                runCatching { String(AtomicFile(f).readFully(), Charsets.UTF_8) }.getOrNull()
                    ?.let { ConfigCodec.decodeTheme(it).getOrNull() }
                    ?.let { ThemeEntry(it.copy(builtIn = false), builtIn = false, modifiedMs = f.lastModified()) }
            }.sortedByDescending { it.modifiedMs }
            (builtIns() + user).also { _entries.value = it }
        }
    }

    fun find(id: String): ThemeEntry? = _entries.value.firstOrNull { it.theme.id == id }

    /** Saves a user theme (built-in ids are saved as a copy so built-ins stay pristine). */
    suspend fun save(theme: ThemeSpec): ThemeSpec {
        val target = if (BuiltInThemes.byId(theme.id) != null) theme.copy(id = newId(), baseId = theme.id) else theme
        val stored = target.copy(builtIn = false, revision = target.revision + 1)
        mutex.withLock { withContext(io) { write(stored) } }
        refresh()
        return stored
    }

    /** Saves [theme] as a new user theme called [name] ("Save as"), leaving any existing entry alone. */
    suspend fun saveCopy(theme: ThemeSpec, name: String): ThemeSpec {
        val copy = theme.copy(
            id = newId(),
            name = name.trim().take(80).ifBlank { theme.name },
            builtIn = false,
            baseId = theme.baseId ?: theme.id.takeIf { BuiltInThemes.byId(it) != null },
            revision = 1,
        )
        mutex.withLock { withContext(io) { write(copy) } }
        refresh()
        return copy
    }

    suspend fun duplicate(id: String, name: String? = null): ThemeSpec? {
        val source = find(id)?.theme ?: return null
        val copy = source.copy(
            id = newId(),
            name = name ?: "${source.name} copy",
            builtIn = false,
            baseId = source.baseId ?: source.id,
            revision = 1,
        )
        mutex.withLock { withContext(io) { write(copy) } }
        refresh()
        return copy
    }

    suspend fun rename(id: String, name: String): Boolean {
        val entry = find(id)?.takeIf { !it.builtIn } ?: return false
        mutex.withLock { withContext(io) { write(entry.theme.copy(name = name.take(80))) } }
        refresh()
        return true
    }

    suspend fun delete(id: String): Boolean {
        if (find(id)?.builtIn != false) return false
        val ok = mutex.withLock { withContext(io) { fileFor(id).delete() } }
        refresh()
        return ok
    }

    /** The built-in theme a user theme was derived from, for "restore original". */
    fun original(theme: ThemeSpec): ThemeSpec? = (theme.baseId ?: theme.id).let { BuiltInThemes.byId(it) }

    /** The theme as a document to share; see [ThemeSanitizer.shareable] for what stays behind. */
    fun export(theme: ThemeSpec): String = ConfigCodec.encodeTheme(ThemeSanitizer.shareable(theme).copy(builtIn = false))

    data class Imported(val theme: ThemeSpec, val report: ThemeSanitizer.Report)

    /** Imports a theme document: validated, sanitized, given a fresh id and stored. */
    suspend fun import(text: String): Result<Imported> {
        if (text.length > MAX_IMPORT_CHARS) return Result.failure(IllegalArgumentException("file too large"))
        val decoded = ConfigCodec.decodeTheme(text).getOrElse { return Result.failure(it) }
        val (clean, report) = ThemeSanitizer.sanitize(decoded)
        val theme = clean.copy(id = newId(), builtIn = false, baseId = clean.baseId?.takeIf { BuiltInThemes.byId(it) != null })
        mutex.withLock { withContext(io) { write(theme) } }
        refresh()
        return Result.success(Imported(theme, report))
    }

    private fun fileFor(id: String) = File(dir, id.replace(Regex("[^A-Za-z0-9_-]"), "_") + ".json")

    private fun write(theme: ThemeSpec) {
        dir.mkdirs()
        val file = AtomicFile(fileFor(theme.id))
        val out = file.startWrite()
        try {
            out.write(ConfigCodec.encodeTheme(theme).toByteArray(Charsets.UTF_8))
            file.finishWrite(out)
        } catch (t: Throwable) {
            file.failWrite(out); throw t
        }
        fileFor(theme.id).setLastModified(clock())
    }

    companion object {
        private const val MAX_IMPORT_CHARS = 4 * 1024 * 1024
    }
}
