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
    suspend fun byCategory(category: MediaCategory, limit: Int = 200): List<MediaItem> = withContext(Dispatchers.IO) {
        val ready = "${MediaStore.MediaColumns.SIZE} > 0 AND ${MediaStore.MediaColumns.IS_PENDING} = 0"
        fun files(mimeClause: String, args: Array<String>) =
            query(MediaStore.Files.getContentUri(MediaStore.VOLUME_EXTERNAL), limit, "$ready AND ($mimeClause)", args, MediaStore.MediaColumns.DATE_MODIFIED)
        when (category) {
            MediaCategory.Images -> query(MediaStore.Images.Media.getContentUri(MediaStore.VOLUME_EXTERNAL), limit, ready, null, MediaStore.MediaColumns.DATE_MODIFIED)
            MediaCategory.Videos -> query(MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL), limit, ready, null, MediaStore.MediaColumns.DATE_MODIFIED)
            MediaCategory.Audio -> query(MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL), limit, ready, null, MediaStore.MediaColumns.DATE_MODIFIED)
            MediaCategory.Downloads -> query(MediaStore.Downloads.getContentUri(MediaStore.VOLUME_EXTERNAL), limit, ready, null, MediaStore.MediaColumns.DATE_MODIFIED)
            MediaCategory.Documents -> {
                val mimes = DOCUMENT_MIMES
                files(mimes.joinToString(" OR ") { "${MediaStore.MediaColumns.MIME_TYPE} LIKE ?" }, mimes.toTypedArray())
            }
            MediaCategory.Archives -> files(ARCHIVE_MIMES.joinToString(" OR ") { "${MediaStore.MediaColumns.MIME_TYPE} = ?" }, ARCHIVE_MIMES.toTypedArray())
            MediaCategory.Apks -> files("${MediaStore.MediaColumns.MIME_TYPE} = ? OR ${MediaStore.MediaColumns.DISPLAY_NAME} LIKE ?", arrayOf("application/vnd.android.package-archive", "%.apk"))
        }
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
