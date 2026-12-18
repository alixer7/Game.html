package com.aura.core.files

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.Path
import java.nio.file.Paths
import java.time.Clock
import java.util.UUID
import kotlin.io.path.isDirectory
import kotlin.io.path.name

@Serializable
data class TrashItem(
    val id: String,
    val originalPath: String,
    val name: String,
    val deletedAtMs: Long,
    val sizeBytes: Long,
    val isDirectory: Boolean,
)

/**
 * Aura's own recycle bin for one storage volume: deleted items are moved (renamed, so it is instant)
 * into `<volume>/.aura-trash/files/<id>` with a JSON record of where they came from. A `.nomedia`
 * marker keeps trashed photos out of galleries. Items can be restored or purged after a retention
 * period.
 */
class Trash(val root: Path, private val clock: Clock = Clock.systemUTC()) {
    private val filesDir = root.resolve("files")
    private val infoDir = root.resolve("info")
    private val json = Json { ignoreUnknownKeys = true }

    private fun ensure() {
        Files.createDirectories(filesDir)
        Files.createDirectories(infoDir)
        val marker = root.resolve(".nomedia")
        if (!Files.exists(marker)) Files.createFile(marker)
    }

    fun put(path: Path): TrashItem {
        ensure()
        val abs = path.toAbsolutePath().normalize()
        require(!abs.startsWith(root.toAbsolutePath().normalize())) { "already in the trash" }
        val id = UUID.randomUUID().toString()
        val item = TrashItem(id, abs.toString(), abs.name, clock.millis(), FileOps.sizeOf(abs), abs.isDirectory(LinkOption.NOFOLLOW_LINKS))
        Files.write(infoDir.resolve("$id.json"), json.encodeToString(TrashItem.serializer(), item).toByteArray())
        try {
            Files.move(abs, filesDir.resolve(id))
        } catch (t: Throwable) {
            Files.deleteIfExists(infoDir.resolve("$id.json"))
            throw t
        }
        return item
    }

    fun items(): List<TrashItem> {
        if (!Files.isDirectory(infoDir)) return emptyList()
        return Files.newDirectoryStream(infoDir, "*.json").use { s ->
            s.mapNotNull { f -> runCatching { json.decodeFromString(TrashItem.serializer(), Files.readString(f)) }.getOrNull() }
        }.filter { Files.exists(filesDir.resolve(it.id), LinkOption.NOFOLLOW_LINKS) }.sortedByDescending { it.deletedAtMs }
    }

    val totalBytes: Long get() = items().sumOf { it.sizeBytes }

    /** Moves an item back to where it was; a name clash gets a numbered name. Returns the restored path. */
    fun restore(id: String): Path {
        val item = items().firstOrNull { it.id == id } ?: throw OpException(FailureReason.NotFound)
        val original = Paths.get(item.originalPath)
        val parent = original.parent ?: throw OpException(FailureReason.NotFound)
        Files.createDirectories(parent)
        val target = FileNames.unique(parent, original.name)
        Files.move(filesDir.resolve(id), target)
        Files.deleteIfExists(infoDir.resolve("$id.json"))
        return target
    }

    fun purge(id: String) {
        val p = filesDir.resolve(id)
        if (Files.exists(p, LinkOption.NOFOLLOW_LINKS)) FileOps.deleteRecursively(p)
        Files.deleteIfExists(infoDir.resolve("$id.json"))
    }

    /** Permanently removes items older than [retentionMs]; returns how many were removed. */
    fun purgeOlderThan(retentionMs: Long): Int {
        val cutoff = clock.millis() - retentionMs
        val old = items().filter { it.deletedAtMs < cutoff }
        old.forEach { purge(it.id) }
        return old.size
    }

    fun empty() = items().forEach { purge(it.id) }
}
