package com.aura.core.data

import android.util.AtomicFile
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.config.DecodeResult
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** What happened when the configuration was loaded; shown once by Settings when it matters. */
sealed interface LoadReport {
    /** No configuration existed (first run). */
    data object Fresh : LoadReport
    data class Loaded(val fromVersion: Int, val migrated: Boolean) : LoadReport
    /** The file was written by a newer Aura; it was kept as a backup and read best-effort. */
    data class FromNewerVersion(val backup: BackupInfo?) : LoadReport
    /** The main file was unreadable and a backup was restored instead. */
    data class Recovered(val backup: BackupInfo, val error: String) : LoadReport
    /** Nothing readable was found; defaults were used and the damaged file was kept. */
    data class Reset(val error: String, val damagedCopy: File?) : LoadReport
}

data class BackupInfo(val file: File, val createdMs: Long, val reason: String) {
    val id: String get() = file.name
}

/**
 * The single source of truth for Aura's configuration. Changes apply in memory at once and are
 * saved shortly after (debounced) with an atomic write, so a crash or power loss leaves either the
 * old or the new file, never a partial one. Snapshots are kept for recovery: before migrations,
 * imports, resets and restores, and at most hourly during normal use.
 */
class ConfigStore(
    private val dir: File,
    private val scope: CoroutineScope,
    private val io: CoroutineDispatcher = Dispatchers.IO,
    private val clock: () -> Long = System::currentTimeMillis,
    private val autosaveDelayMs: Long = 400,
    private val maxBackups: Int = 8,
    private val defaults: () -> AuraConfig = { AuraConfig() },
) {
    private val file = AtomicFile(File(dir, FILE_NAME))
    private val backupDir = File(dir, "backups")
    private val mutex = Mutex()
    private val _state = MutableStateFlow(defaults())
    private val _report = MutableStateFlow<LoadReport?>(null)
    private val loaded = CompletableDeferred<Unit>()
    private var pendingSave: Job? = null
    private var lastSaved: String? = null
    private var lastHourlyBackupMs = 0L

    val state: StateFlow<AuraConfig> = _state.asStateFlow()
    val report: StateFlow<LoadReport?> = _report.asStateFlow()
    val current: AuraConfig get() = _state.value

    suspend fun awaitLoaded() = loaded.await()

    /** True once [load] has read the stored configuration (for code that must not suspend). */
    val isLoaded: Boolean get() = loaded.isCompleted

    /** Reads the configuration (migrating or recovering it when needed). Call once at startup. */
    suspend fun load(): LoadReport = mutex.withLock {
        val report = withContext(io) { readWithRecovery() }
        _report.value = report
        loaded.complete(Unit)
        report
    }

    private fun readWithRecovery(): LoadReport {
        dir.mkdirs()
        val base = file.baseFile
        if (!base.exists() && !File(base.path + ".bak").exists()) {
            _state.value = defaults()
            return LoadReport.Fresh
        }
        val text = runCatching { String(file.readFully(), Charsets.UTF_8) }
        val decoded = text.map { ConfigCodec.decode(it) }.getOrElse { DecodeResult.Failure(it) }
        when (decoded) {
            is DecodeResult.Success -> {
                _state.value = decoded.config
                lastSaved = text.getOrNull()
                return when {
                    decoded.newerThanApp -> LoadReport.FromNewerVersion(snapshot("newer-version", text.getOrNull()))
                    decoded.migrated -> {
                        snapshot("before-migration-v${decoded.fromVersion}", text.getOrNull())
                        writeNow(decoded.config)
                        LoadReport.Loaded(decoded.fromVersion, migrated = true)
                    }
                    else -> LoadReport.Loaded(decoded.fromVersion, migrated = false)
                }
            }
            is DecodeResult.Failure -> {
                val error = decoded.error.message ?: decoded.error.javaClass.simpleName
                val damaged = File(backupDir, "damaged-${stamp()}.json").takeIf { text.isSuccess }?.also { f ->
                    backupDir.mkdirs(); runCatching { f.writeText(text.getOrThrow()) }
                }
                for (b in backups()) {
                    val r = runCatching { ConfigCodec.decode(b.file.readText()) }.getOrNull()
                    if (r is DecodeResult.Success) {
                        _state.value = r.config
                        writeNow(r.config)
                        return LoadReport.Recovered(b, error)
                    }
                }
                _state.value = defaults()
                writeNow(_state.value)
                return LoadReport.Reset(error, damaged)
            }
        }
    }

    /** Applies a change now and schedules an autosave. */
    fun update(transform: (AuraConfig) -> AuraConfig) {
        _state.update(transform)
        scheduleSave()
    }

    private fun scheduleSave() {
        pendingSave?.cancel()
        pendingSave = scope.launch {
            delay(autosaveDelayMs)
            save()
        }
    }

    /** Writes pending changes immediately (call when the app goes to the background). */
    suspend fun flush() {
        pendingSave?.cancel()
        save()
    }

    private suspend fun save() = mutex.withLock {
        withContext(io) {
            val cfg = _state.value
            val now = clock()
            if (now - lastHourlyBackupMs > HOUR_MS && file.baseFile.exists()) {
                lastHourlyBackupMs = now
                snapshot("autosave", runCatching { String(file.readFully(), Charsets.UTF_8) }.getOrNull())
            }
            writeNow(cfg)
        }
    }

    private fun writeNow(cfg: AuraConfig) {
        val text = ConfigCodec.encode(cfg)
        if (text == lastSaved) return
        dir.mkdirs()
        val out = file.startWrite()
        try {
            out.write(text.toByteArray(Charsets.UTF_8))
            file.finishWrite(out)
            lastSaved = text
        } catch (t: Throwable) {
            file.failWrite(out)
            throw t
        }
    }

    /** Saved snapshots, newest first. */
    fun backups(): List<BackupInfo> =
        (backupDir.listFiles { f -> f.isFile && f.name.startsWith("aura-") && f.name.endsWith(".json") } ?: emptyArray())
            .map { f -> BackupInfo(f, f.lastModified(), f.name.removePrefix("aura-").substringAfter('_').removeSuffix(".json")) }
            .sortedByDescending { it.createdMs }

    /** Keeps a copy of the current configuration under [reason]. */
    suspend fun createBackup(reason: String): BackupInfo? = mutex.withLock {
        withContext(io) { snapshot(reason, ConfigCodec.encode(_state.value)) }
    }

    private fun snapshot(reason: String, text: String?): BackupInfo? {
        if (text.isNullOrBlank()) return null
        backupDir.mkdirs()
        val safeReason = reason.replace(Regex("[^A-Za-z0-9-]"), "-").take(40)
        val f = File(backupDir, "aura-${stamp()}_$safeReason.json")
        return runCatching {
            f.writeText(text)
            f.setLastModified(clock())
            prune()
            BackupInfo(f, clock(), safeReason)
        }.getOrNull()
    }

    private fun prune() {
        backups().drop(maxBackups).forEach { it.file.delete() }
    }

    /** Restores a snapshot, keeping the current configuration as a backup first. */
    suspend fun restore(backup: BackupInfo): Boolean {
        val decoded = withContext(io) { runCatching { ConfigCodec.decode(backup.file.readText()) }.getOrNull() }
        if (decoded !is DecodeResult.Success) return false
        createBackup("before-restore")
        _state.value = decoded.config
        flush()
        return true
    }

    suspend fun resetToDefaults() {
        createBackup("before-reset")
        _state.value = defaults()
        flush()
    }

    /** The whole configuration as a JSON document (for export). */
    fun exportJson(): String = ConfigCodec.encode(_state.value)

    /** Replaces the configuration with an imported one after validating it. */
    suspend fun importJson(text: String): Result<AuraConfig> {
        if (text.length > MAX_IMPORT_CHARS) return Result.failure(IllegalArgumentException("file too large"))
        return when (val r = ConfigCodec.decode(text)) {
            is DecodeResult.Success -> {
                createBackup("before-import")
                _state.value = r.config
                flush()
                Result.success(r.config)
            }
            is DecodeResult.Failure -> Result.failure(r.error)
        }
    }

    private fun stamp(): String = SimpleDateFormat("yyyyMMdd-HHmmss-SSS", Locale.ROOT).format(Date(clock()))

    companion object {
        const val FILE_NAME = "aura.json"
        private const val HOUR_MS = 60 * 60 * 1000L
        private const val MAX_IMPORT_CHARS = 4 * 1024 * 1024
    }
}
