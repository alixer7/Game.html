package com.aura.core.files

import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.Path
import java.nio.file.attribute.BasicFileAttributes
import java.util.Locale

enum class EntryKind { Directory, Image, Video, Audio, Document, Archive, Apk, Code, Text, Other }

data class FileEntry(
    val path: String,
    val name: String,
    val isDirectory: Boolean,
    val size: Long,
    val modifiedMs: Long,
    val hidden: Boolean,
    val kind: EntryKind,
    /** Number of visible children for directories when listed; null when not computed. */
    val childCount: Int? = null,
) {
    val extension: String get() = FileNames.extension(name)

    companion object {
        fun of(p: Path, attrs: BasicFileAttributes = Files.readAttributes(p, BasicFileAttributes::class.java, LinkOption.NOFOLLOW_LINKS), childCount: Int? = null): FileEntry {
            val name = p.fileName?.toString() ?: p.toString()
            return FileEntry(
                path = p.toString(),
                name = name,
                isDirectory = attrs.isDirectory,
                size = if (attrs.isDirectory) 0 else attrs.size(),
                modifiedMs = attrs.lastModifiedTime().toMillis(),
                hidden = name.startsWith("."),
                kind = if (attrs.isDirectory) EntryKind.Directory else FileKinds.classify(name),
                childCount = childCount,
            )
        }
    }
}

object FileKinds {
    private val byExt: Map<String, EntryKind> = buildMap {
        listOf("jpg", "jpeg", "png", "gif", "webp", "heic", "heif", "bmp", "avif", "dng", "svg").forEach { put(it, EntryKind.Image) }
        listOf("mp4", "mkv", "webm", "mov", "avi", "3gp", "m4v", "ts").forEach { put(it, EntryKind.Video) }
        listOf("mp3", "m4a", "aac", "flac", "ogg", "opus", "wav", "amr", "mid", "midi").forEach { put(it, EntryKind.Audio) }
        listOf("pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "odt", "ods", "odp", "rtf", "epub", "csv").forEach { put(it, EntryKind.Document) }
        listOf("zip", "rar", "7z", "tar", "gz", "tgz", "bz2", "xz", "tar.gz", "tar.bz2", "tar.xz").forEach { put(it, EntryKind.Archive) }
        listOf("apk", "apks", "xapk", "apkm").forEach { put(it, EntryKind.Apk) }
        listOf("kt", "kts", "java", "js", "ts", "py", "c", "cpp", "h", "rs", "go", "swift", "sh", "html", "css", "json", "xml", "yaml", "yml", "gradle", "sql").forEach { put(it, EntryKind.Code) }
        listOf("txt", "md", "log", "ini", "conf", "srt", "vtt").forEach { put(it, EntryKind.Text) }
    }

    private val mimes: Map<String, String> = mapOf(
        "jpg" to "image/jpeg", "jpeg" to "image/jpeg", "png" to "image/png", "gif" to "image/gif", "webp" to "image/webp",
        "heic" to "image/heic", "heif" to "image/heif", "bmp" to "image/bmp", "avif" to "image/avif", "svg" to "image/svg+xml",
        "mp4" to "video/mp4", "mkv" to "video/x-matroska", "webm" to "video/webm", "mov" to "video/quicktime", "3gp" to "video/3gpp",
        "mp3" to "audio/mpeg", "m4a" to "audio/mp4", "aac" to "audio/aac", "flac" to "audio/flac", "ogg" to "audio/ogg",
        "opus" to "audio/opus", "wav" to "audio/wav", "amr" to "audio/amr",
        "pdf" to "application/pdf", "doc" to "application/msword",
        "docx" to "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "xls" to "application/vnd.ms-excel", "xlsx" to "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "ppt" to "application/vnd.ms-powerpoint", "pptx" to "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "epub" to "application/epub+zip", "csv" to "text/csv", "rtf" to "application/rtf",
        "zip" to "application/zip", "rar" to "application/vnd.rar", "7z" to "application/x-7z-compressed", "tar" to "application/x-tar",
        "gz" to "application/gzip", "tgz" to "application/gzip", "apk" to "application/vnd.android.package-archive",
        "txt" to "text/plain", "md" to "text/markdown", "log" to "text/plain", "html" to "text/html", "css" to "text/css",
        "json" to "application/json", "xml" to "text/xml", "js" to "text/javascript",
    )

    fun classify(name: String): EntryKind = byExt[FileNames.extension(name).lowercase(Locale.ROOT)] ?: EntryKind.Other

    fun mime(name: String): String = mimes[FileNames.extension(name).lowercase(Locale.ROOT).substringAfterLast('.')] ?: "application/octet-stream"
}

/** File name rules shared by every operation. */
object FileNames {
    private val compoundExtensions = listOf("tar.gz", "tar.bz2", "tar.xz")

    /** Characters rejected so files stay valid on FAT/exFAT SD cards and USB drives as well. */
    private const val FORBIDDEN = "/\\:*?\"<>|\u0000"

    fun extension(name: String): String {
        val lower = name.lowercase(Locale.ROOT)
        compoundExtensions.firstOrNull { lower.endsWith(".$it") && lower.length > it.length + 1 }?.let { return name.takeLast(it.length) }
        val dot = name.lastIndexOf('.')
        return if (dot > 0 && dot < name.length - 1) name.substring(dot + 1) else ""
    }

    fun baseName(name: String): String {
        val ext = extension(name)
        return if (ext.isEmpty()) name else name.dropLast(ext.length + 1)
    }

    /** Null when valid, otherwise a short reason. */
    fun validate(name: String): String? = when {
        name.isBlank() -> "empty"
        name == "." || name == ".." -> "reserved"
        name.any { it in FORBIDDEN || it.code < 0x20 } -> "invalid character"
        name.endsWith(' ') || name.endsWith('.') -> "trailing space or dot"
        name.toByteArray(Charsets.UTF_8).size > 255 -> "too long"
        else -> null
    }

    /** "photo.jpg" → "photo (1).jpg", "photo (2).jpg", … until [exists] is false. */
    fun unique(dir: Path, name: String, exists: (Path) -> Boolean = { Files.exists(it, LinkOption.NOFOLLOW_LINKS) }): Path {
        val first = dir.resolve(name)
        if (!exists(first)) return first
        val ext = extension(name)
        val base = baseName(name).replace(Regex(" \\((\\d+)\\)$"), "")
        var n = 1
        while (true) {
            val candidate = dir.resolve(if (ext.isEmpty()) "$base ($n)" else "$base ($n).$ext")
            if (!exists(candidate)) return candidate
            n++
        }
    }
}

/** Light normalisation for name search: case, Arabic letter variants and digits. */
object SearchText {
    fun normalize(s: String): String {
        val sb = StringBuilder(s.length)
        for (raw in s) {
            val c = raw.lowercaseChar()
            when (c) {
                in '\u064B'..'\u065F', '\u0670', '\u0640' -> Unit
                'أ', 'إ', 'آ', 'ٱ' -> sb.append('ا')
                'ى' -> sb.append('ي')
                'ة' -> sb.append('ه')
                in '٠'..'٩' -> sb.append('0' + (c - '٠'))
                in '۰'..'۹' -> sb.append('0' + (c - '۰'))
                else -> sb.append(c)
            }
        }
        return sb.toString()
    }
}
