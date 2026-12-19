package com.aura.core.system.content

import android.content.ContentUris
import android.content.Context
import android.net.Uri
import android.os.Bundle
import android.provider.MediaStore
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

data class MediaItem(
    val uri: Uri,
    val name: String,
    val mime: String?,
    val sizeBytes: Long,
    val modifiedMs: Long,
    val relativePath: String?,
    val width: Int = 0,
    val height: Int = 0,
    /** Absolute path when MediaStore reports one (usable directly only with All files access). */
    val path: String? = null,
)

/** Shelves of the media index, used to browse by kind with or without All files access. */
enum class MediaCategory { Images, Videos, Audio, Documents, Archives, Apks, Downloads }

/** A query over the media index; null fields do not filter. */
data class MediaFilter(
    val category: MediaCategory? = null,
    val nameContains: String? = null,
    val modifiedAfterMs: Long? = null,
    val modifiedBeforeMs: Long? = null,
) {
    /** Compact form used in navigation arguments (`find:` in Files). */
    fun encode(): String = listOfNotNull(
        category?.let { "kind=${it.name}" },
        modifiedAfterMs?.let { "after=$it" },
        modifiedBeforeMs?.let { "before=$it" },
        nameContains?.takeIf { it.isNotBlank() }?.let { "q=" + android.net.Uri.encode(it) },
    ).joinToString(";")

    companion object {
        fun decode(s: String): MediaFilter {
            val parts = s.split(';').mapNotNull { p -> p.indexOf('=').takeIf { it > 0 }?.let { p.substring(0, it) to p.substring(it + 1) } }.toMap()
            return MediaFilter(
                category = parts["kind"]?.let { k -> MediaCategory.entries.firstOrNull { it.name == k } },
                nameContains = parts["q"]?.let { android.net.Uri.decode(it) },
                modifiedAfterMs = parts["after"]?.toLongOrNull(),
                modifiedBeforeMs = parts["before"]?.toLongOrNull(),
            )
        }
    }
}

/** Recent photos and files from MediaStore (media permissions or all-files access). */
class MediaRepository(context: Context) {
    private val resolver = context.applicationContext.contentResolver

    suspend fun recentImages(limit: Int = 24): List<MediaItem> = withContext(Dispatchers.IO) {
        val collection = MediaStore.Images.Media.getContentUri(MediaStore.VOLUME_EXTERNAL)
        query(collection, limit, null, null, MediaStore.MediaColumns.DATE_ADDED)
    }

    /** Recently modified documents, media and downloads (no folders). */
    suspend fun recentFiles(limit: Int = 20): List<MediaItem> = withContext(Dispatchers.IO) {
        val collection = MediaStore.Files.getContentUri(MediaStore.VOLUME_EXTERNAL)
        query(
            collection, limit,
            "${MediaStore.MediaColumns.MIME_TYPE} IS NOT NULL AND ${MediaStore.MediaColumns.SIZE} > 0 AND ${MediaStore.MediaColumns.IS_PENDING} = 0",
            null,
            MediaStore.MediaColumns.DATE_MODIFIED,
        )
    }

    /** Newest items of one [category]. */
    suspend fun byCategory(category: MediaCategory, limit: Int = 200): List<MediaItem> = find(MediaFilter(category), limit)

    /**
     * Indexed files matching every part of [filter] (kind, name, modification window), newest first.
     * A local MediaStore query: it sees what Android has indexed, which is every shared file with
     * media access and also documents with All files access.
     */
    suspend fun find(filter: MediaFilter, limit: Int = 200): List<MediaItem> = withContext(Dispatchers.IO) {
        val clauses = mutableListOf("${MediaStore.MediaColumns.SIZE} > 0", "${MediaStore.MediaColumns.IS_PENDING} = 0")
        val args = ArrayList<String>()
        val collection = when (filter.category) {
            MediaCategory.Images -> MediaStore.Images.Media.getContentUri(MediaStore.VOLUME_EXTERNAL)
            MediaCategory.Videos -> MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL)
            MediaCategory.Audio -> MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL)
            MediaCategory.Downloads -> MediaStore.Downloads.getContentUri(MediaStore.VOLUME_EXTERNAL)
            MediaCategory.Documents, MediaCategory.Archives, MediaCategory.Apks, null -> MediaStore.Files.getContentUri(MediaStore.VOLUME_EXTERNAL)
        }
        when (filter.category) {
            MediaCategory.Documents -> {
                clauses += "(" + DOCUMENT_MIMES.joinToString(" OR ") { "${MediaStore.MediaColumns.MIME_TYPE} LIKE ?" } + ")"
                args += DOCUMENT_MIMES
            }
            MediaCategory.Archives -> {
                clauses += "(" + ARCHIVE_MIMES.joinToString(" OR ") { "${MediaStore.MediaColumns.MIME_TYPE} = ?" } + ")"
                args += ARCHIVE_MIMES
            }
            MediaCategory.Apks -> {
                clauses += "(${MediaStore.MediaColumns.MIME_TYPE} = ? OR ${MediaStore.MediaColumns.DISPLAY_NAME} LIKE ?)"
                args += listOf("application/vnd.android.package-archive", "%.apk")
            }
            // Folders have no MIME type in the Files collection.
            null -> clauses += "${MediaStore.MediaColumns.MIME_TYPE} IS NOT NULL"
            else -> Unit
        }
        filter.nameContains?.trim()?.takeIf { it.isNotEmpty() }?.let { q ->
            clauses += "${MediaStore.MediaColumns.DISPLAY_NAME} LIKE ? ESCAPE '\\'"
            args += "%" + q.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_") + "%"
        }
        // DATE_MODIFIED is stored in seconds.
        filter.modifiedAfterMs?.let { clauses += "${MediaStore.MediaColumns.DATE_MODIFIED} >= ?"; args += (it / 1000).toString() }
        filter.modifiedBeforeMs?.let { clauses += "${MediaStore.MediaColumns.DATE_MODIFIED} < ?"; args += (it / 1000).toString() }
        query(collection, limit, clauses.joinToString(" AND "), args.toTypedArray(), MediaStore.MediaColumns.DATE_MODIFIED)
    }

    /** Files whose name contains [text] (case-insensitive), newest first. Local MediaStore query only. */
    suspend fun search(text: String, limit: Int = 20): List<MediaItem> = withContext(Dispatchers.IO) {
        val q = text.trim()
        if (q.isEmpty()) return@withContext emptyList()
        val escaped = q.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_")
        val collection = MediaStore.Files.getContentUri(MediaStore.VOLUME_EXTERNAL)
        query(
            collection, limit,
            "${MediaStore.MediaColumns.DISPLAY_NAME} LIKE ? ESCAPE '\\' AND ${MediaStore.MediaColumns.MIME_TYPE} IS NOT NULL AND ${MediaStore.MediaColumns.SIZE} > 0 AND ${MediaStore.MediaColumns.IS_PENDING} = 0",
            arrayOf("%$escaped%"),
            MediaStore.MediaColumns.DATE_MODIFIED,
        )
    }

    private fun query(collection: Uri, limit: Int, selection: String?, args: Array<String>?, sortColumn: String): List<MediaItem> {
        val projection = arrayOf(
            MediaStore.MediaColumns._ID, MediaStore.MediaColumns.DISPLAY_NAME, MediaStore.MediaColumns.MIME_TYPE,
            MediaStore.MediaColumns.SIZE, MediaStore.MediaColumns.DATE_MODIFIED, MediaStore.MediaColumns.RELATIVE_PATH,
            MediaStore.MediaColumns.WIDTH, MediaStore.MediaColumns.HEIGHT, MediaStore.MediaColumns.DATA,
        )
        val queryArgs = Bundle().apply {
            putString(android.content.ContentResolver.QUERY_ARG_SQL_SELECTION, selection)
            putStringArray(android.content.ContentResolver.QUERY_ARG_SQL_SELECTION_ARGS, args)
            putStringArray(android.content.ContentResolver.QUERY_ARG_SORT_COLUMNS, arrayOf(sortColumn))
            putInt(android.content.ContentResolver.QUERY_ARG_SORT_DIRECTION, android.content.ContentResolver.QUERY_SORT_DIRECTION_DESCENDING)
            putInt(android.content.ContentResolver.QUERY_ARG_LIMIT, limit)
        }
        val out = ArrayList<MediaItem>()
        runCatching {
            resolver.query(collection, projection, queryArgs, null)?.use { c ->
                while (c.moveToNext()) {
                    out += MediaItem(
                        uri = ContentUris.withAppendedId(collection, c.getLong(0)),
                        name = c.getString(1) ?: continue,
                        mime = c.getString(2),
                        sizeBytes = c.getLong(3),
                        modifiedMs = c.getLong(4) * 1000,
                        relativePath = c.getString(5),
                        width = c.getInt(6),
                        height = c.getInt(7),
                        path = c.getString(8),
                    )
                }
            }
        }
        return out
    }

    private companion object {
        val DOCUMENT_MIMES = listOf(
            "application/pdf", "application/msword", "application/vnd.openxmlformats-officedocument.%",
            "application/vnd.ms-%", "application/vnd.oasis.opendocument.%", "application/rtf", "application/epub+zip",
            "text/plain", "text/csv", "text/markdown", "text/html",
        )
        val ARCHIVE_MIMES = listOf(
            "application/zip", "application/x-zip-compressed", "application/x-7z-compressed", "application/x-rar-compressed",
            "application/vnd.rar", "application/x-tar", "application/gzip", "application/x-gzip",
        )
    }
}
