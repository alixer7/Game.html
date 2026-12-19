package com.aura.core.comms.mms

/** Builds the SMIL presentation that tells the receiving phone how to show an MMS's parts. */
object Smil {
    const val CONTENT_ID = "smil"

    /** Gives every part a unique Content-ID, Content-Location and name, keeping ones it has. */
    fun nameParts(parts: List<MmsPart>): List<MmsPart> {
        val used = HashSet<String>()
        val counters = HashMap<String, Int>()
        return parts.map { part ->
            val base = when {
                part.isText -> "text"
                part.contentType.startsWith("image/") -> "image"
                part.contentType.startsWith("video/") -> "video"
                part.contentType.startsWith("audio/") -> "audio"
                else -> "file"
            }
            var id = part.contentId?.trim('<', '>')?.takeIf { it.isNotBlank() && it !in used }
            if (id == null) {
                do {
                    val n = counters.getOrDefault(base, 0)
                    counters[base] = n + 1
                    id = "$base$n"
                } while (id in used)
            }
            used += id!!
            val location = part.contentLocation ?: part.filename?.let(::safeName) ?: (id + extension(part.contentType))
            part.copy(contentId = id, contentLocation = location, name = part.name ?: location)
        }
    }

    /** The SMIL part for [parts] (already named): one slide per media item, text on the first. */
    fun part(parts: List<MmsPart>): MmsPart {
        val xml = document(parts)
        return MmsPart(
            contentType = ContentType.SMIL,
            data = xml.toByteArray(Charsets.UTF_8),
            charset = WspCharsets.UTF_8,
            name = "smil.xml",
            contentId = CONTENT_ID,
            contentLocation = "smil.xml",
        )
    }

    fun document(parts: List<MmsPart>): String {
        val texts = parts.filter { it.isText }
        val media = parts.filter { !it.isText && !it.isSmil }
        val hasVisual = media.any { it.contentType.startsWith("image/") || it.contentType.startsWith("video/") }
        val sb = StringBuilder()
        sb.append("<smil><head><layout><root-layout/>")
        if (hasVisual) sb.append("<region id=\"Image\" fit=\"meet\" top=\"0\" left=\"0\" height=\"80%\" width=\"100%\"/>")
        sb.append("<region id=\"Text\" top=\"").append(if (hasVisual) "80%" else "0").append("\" left=\"0\" height=\"")
            .append(if (hasVisual) "20%" else "100%").append("\" width=\"100%\"/>")
        sb.append("</layout></head><body>")
        val slides = maxOf(media.size, if (texts.isNotEmpty()) 1 else 0)
        for (i in 0 until slides) {
            sb.append("<par dur=\"5000ms\">")
            media.getOrNull(i)?.let { m ->
                val tag = when {
                    m.contentType.startsWith("image/") -> "img"
                    m.contentType.startsWith("video/") -> "video"
                    m.contentType.startsWith("audio/") -> "audio"
                    else -> "ref"
                }
                sb.append('<').append(tag).append(" src=\"").append(escape(m.contentLocation ?: "")).append('"')
                if (tag == "img" || tag == "video") sb.append(" region=\"Image\"")
                sb.append("/>")
            }
            if (i == 0) texts.forEach { t -> sb.append("<text src=\"").append(escape(t.contentLocation ?: "")).append("\" region=\"Text\"/>") }
            sb.append("</par>")
        }
        sb.append("</body></smil>")
        return sb.toString()
    }

    private fun escape(s: String) = s.replace("&", "&amp;").replace("\"", "&quot;").replace("<", "&lt;").replace(">", "&gt;")

    private fun safeName(name: String) = name.replace(Regex("[^A-Za-z0-9._-]"), "_").take(60)

    fun extension(mime: String): String = when (mime.lowercase()) {
        "text/plain" -> ".txt"
        "image/jpeg", "image/jpg" -> ".jpg"
        "image/png" -> ".png"
        "image/gif" -> ".gif"
        "image/webp" -> ".webp"
        "image/heic" -> ".heic"
        "video/mp4" -> ".mp4"
        "video/3gpp" -> ".3gp"
        "audio/amr" -> ".amr"
        "audio/mpeg", "audio/mp3" -> ".mp3"
        "audio/mp4", "audio/aac" -> ".m4a"
        "audio/ogg" -> ".ogg"
        "text/x-vcard", "text/vcard" -> ".vcf"
        "application/pdf" -> ".pdf"
        else -> ""
    }
}
