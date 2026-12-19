package com.aura.core.comms.mms

import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer
import java.nio.charset.CharacterCodingException
import java.nio.charset.Charset
import java.nio.charset.CodingErrorAction

class MmsFormatException(message: String) : Exception(message)

/** IANA MIBenum charset numbers as WSP encodes them (WAP-230 table 42), mapped to Java charsets. */
object WspCharsets {
    const val ANY = 0
    const val US_ASCII = 3
    const val ISO_8859_1 = 4
    const val UTF_8 = 106
    const val UCS2 = 1000

    private val byNumber: Map<Int, String> = mapOf(
        3 to "US-ASCII", 4 to "ISO-8859-1", 5 to "ISO-8859-2", 6 to "ISO-8859-3", 7 to "ISO-8859-4",
        8 to "ISO-8859-5", 9 to "ISO-8859-6", 10 to "ISO-8859-7", 11 to "ISO-8859-8", 12 to "ISO-8859-9",
        17 to "Shift_JIS", 18 to "EUC-JP", 38 to "EUC-KR", 39 to "ISO-2022-JP", 106 to "UTF-8",
        113 to "GBK", 114 to "GB18030", 1000 to "UTF-16BE", 1013 to "UTF-16BE", 1014 to "UTF-16LE", 1015 to "UTF-16",
        2025 to "GB2312", 2026 to "Big5", 2084 to "KOI8-R", 2250 to "windows-1250", 2251 to "windows-1251",
        2252 to "windows-1252", 2253 to "windows-1253", 2254 to "windows-1254", 2255 to "windows-1255", 2256 to "windows-1256",
    )

    fun name(number: Int?): String? = number?.let(byNumber::get)

    fun number(name: String): Int? {
        val n = name.trim().lowercase()
        if (n == "utf8") return UTF_8
        if (n == "iso-10646-ucs-2" || n == "ucs-2") return UCS2
        return byNumber.entries.firstOrNull { it.value.lowercase() == n }?.key
    }

    /** Decodes [bytes] in [number]'s charset; unknown charsets and invalid UTF-8 fall back sensibly. */
    fun decode(bytes: ByteArray, number: Int?): String {
        val name = name(number)
        if (name != null && name != "UTF-8" && name != "US-ASCII") {
            return runCatching { String(bytes, Charset.forName(name)) }.getOrElse { lenient(bytes) }
        }
        return lenient(bytes)
    }

    /** Strict UTF-8 first (most carriers send it undeclared), ISO-8859-1 when that fails. */
    fun lenient(bytes: ByteArray): String = try {
        Charsets.UTF_8.newDecoder()
            .onMalformedInput(CodingErrorAction.REPORT)
            .onUnmappableCharacter(CodingErrorAction.REPORT)
            .decode(ByteBuffer.wrap(bytes)).toString()
    } catch (_: CharacterCodingException) {
        String(bytes, Charsets.ISO_8859_1)
    }
}

/** WSP well-known content types (WAP-230 table 40 and the OMA registry), indexed by code. */
object WellKnownMedia {
    private val types = listOf(
        "*/*", "text/*", "text/html", "text/plain", "text/x-hdml", "text/x-ttml", "text/x-vCalendar", "text/x-vCard",
        "text/vnd.wap.wml", "text/vnd.wap.wmlscript", "text/vnd.wap.wta-event", "multipart/*", "multipart/mixed",
        "multipart/form-data", "multipart/byterantes", "multipart/alternative", "application/*", "application/java-vm",
        "application/x-www-form-urlencoded", "application/x-hdmlc", "application/vnd.wap.wmlc", "application/vnd.wap.wmlscriptc",
        "application/vnd.wap.wta-eventc", "application/vnd.wap.uaprof", "application/vnd.wap.wtls-ca-certificate",
        "application/vnd.wap.wtls-user-certificate", "application/x-x509-ca-cert", "application/x-x509-user-cert",
        "image/*", "image/gif", "image/jpeg", "image/tiff", "image/png", "image/vnd.wap.wbmp",
        "application/vnd.wap.multipart.*", "application/vnd.wap.multipart.mixed", "application/vnd.wap.multipart.form-data",
        "application/vnd.wap.multipart.byteranges", "application/vnd.wap.multipart.alternative", "application/xml", "text/xml",
        "application/vnd.wap.wbxml", "application/x-x968-cross-cert", "application/x-x968-ca-cert", "application/x-x968-user-cert",
        "text/vnd.wap.si", "application/vnd.wap.sic", "text/vnd.wap.sl", "application/vnd.wap.slc", "text/vnd.wap.co",
        "application/vnd.wap.coc", "application/vnd.wap.multipart.related", "application/vnd.wap.sia",
        "text/vnd.wap.connectivity-xml", "application/vnd.wap.connectivity-wbxml", "application/pkcs7-mime",
        "application/vnd.wap.hashed-certificate", "application/vnd.wap.signed-certificate", "application/vnd.wap.cert-response",
        "application/xhtml+xml", "application/wml+xml", "text/css", "application/vnd.wap.mms-message",
        "application/vnd.wap.rollover-certificate", "application/vnd.wap.locc+wbxml", "application/vnd.wap.loc+xml",
        "application/vnd.syncml.dm+wbxml", "application/vnd.syncml.dm+xml", "application/vnd.syncml.notification",
        "application/vnd.wap.xhtml+xml", "application/vnd.wv.csp.cir", "application/vnd.oma.dd+xml",
        "application/vnd.oma.drm.message", "application/vnd.oma.drm.content", "application/vnd.oma.drm.rights+xml",
        "application/vnd.oma.drm.rights+wbxml", "application/vnd.wv.csp+xml", "application/vnd.wv.csp+wbxml",
        "application/vnd.syncml.ds.notification", "audio/*", "video/*", "application/vnd.oma.dd2+xml", "application/mikey",
    )

    fun type(code: Int): String = types.getOrNull(code) ?: "application/octet-stream"

    fun code(type: String): Int? = types.indexOfFirst { it.equals(type, ignoreCase = true) }.takeIf { it >= 0 }
}

/** A media type with its parameters (charset as a MIBenum number, type, start, name …). */
data class ContentType(val mediaType: String, val params: Map<String, String> = emptyMap()) {
    val charset: Int? get() = params["charset"]?.toIntOrNull()
    val isMultipart: Boolean
        get() = mediaType.startsWith("multipart/", true) || mediaType.startsWith("application/vnd.wap.multipart.", true)

    companion object {
        const val MULTIPART_RELATED = "application/vnd.wap.multipart.related"
        const val MULTIPART_MIXED = "application/vnd.wap.multipart.mixed"
        const val SMIL = "application/smil"
        const val TEXT_PLAIN = "text/plain"
    }
}

/** Reads WSP primitives (WAP-230 §8.4.2) from a byte range. */
internal class PduReader(private val data: ByteArray, start: Int = 0, val end: Int = data.size) {
    var pos: Int = start

    val remaining: Int get() = end - pos

    /** A reader over the next bytes up to [stop], sharing this buffer. */
    fun bounded(stop: Int): PduReader {
        if (stop > end) throw MmsFormatException("Section ending at $stop runs past the end")
        return PduReader(data, pos, stop)
    }

    /** Content-Disposition: returns the file name it carries, if any. */
    fun disposition(): String? {
        val b = peek()
        if (b and 0x80 != 0) { pos++; return null }
        if (b >= 32) { textString(); return null }
        val len = valueLength()
        val stop = pos + len
        if (stop > end) throw MmsFormatException("Disposition runs past the end")
        if (peek() and 0x80 != 0) pos++ else textString(stop)
        val params = LinkedHashMap<String, String>()
        while (pos < stop) parameter(params, stop)
        pos = stop
        return params["filename"] ?: params["name"]
    }

    fun peek(): Int = if (pos < end) data[pos].toInt() and 0xFF else -1

    fun u8(): Int {
        if (pos >= end) throw MmsFormatException("Unexpected end of PDU at $pos")
        return data[pos++].toInt() and 0xFF
    }

    fun bytes(n: Int): ByteArray {
        if (n < 0 || pos + n > end) throw MmsFormatException("Length $n at $pos runs past the end")
        val out = data.copyOfRange(pos, pos + n)
        pos += n
        return out
    }

    fun uintvar(): Long {
        var v = 0L
        repeat(5) {
            val b = u8()
            v = (v shl 7) or (b and 0x7F).toLong()
            if (b and 0x80 == 0) return v
        }
        throw MmsFormatException("uintvar too long at $pos")
    }

    fun longInteger(): Long {
        val len = u8()
        if (len > 8) throw MmsFormatException("Long-integer of $len octets at $pos")
        var v = 0L
        repeat(len) { v = (v shl 8) or u8().toLong() }
        return v
    }

    /** Short-integer (one octet with the high bit set) or Long-integer. */
    fun integerValue(): Long {
        val b = peek()
        if (b and 0x80 != 0) {
            pos++
            return (b and 0x7F).toLong()
        }
        return longInteger()
    }

    fun valueLength(): Int {
        val b = u8()
        return when {
            b < 31 -> b
            b == 31 -> uintvar().toInt()
            else -> throw MmsFormatException("Expected a value length at ${pos - 1}, found $b")
        }
    }

    /** The raw bytes of a Text-string or Quoted-string, without quote and terminator. */
    fun textBytes(limit: Int = end): ByteArray {
        if (peek() == 0x7F || peek() == 0x22) pos++
        val start = pos
        while (pos < limit && data[pos].toInt() != 0) pos++
        val out = data.copyOfRange(start, pos)
        if (pos < limit) pos++ // the NUL
        return out
    }

    fun textString(limit: Int = end): String = WspCharsets.lenient(textBytes(limit))

    /** Encoded-string-value: Text-string, or Value-length Char-set Text-string. */
    fun encodedString(): String {
        val b = peek()
        if (b in 0..31) {
            val len = valueLength()
            val stop = pos + len
            if (stop > end) throw MmsFormatException("Encoded string runs past the end")
            val charset = charset()
            if (peek() == 0x7F) pos++
            var raw = data.copyOfRange(pos, stop)
            pos = stop
            // Trim the terminator (two zero octets for UTF-16 text).
            while (raw.isNotEmpty() && raw.last().toInt() == 0) raw = raw.copyOf(raw.size - 1)
            return WspCharsets.decode(raw, charset)
        }
        return textString()
    }

    /** Well-known-charset: Any-charset (128), Integer-value, or (leniently) a charset name. */
    fun charset(): Int? {
        val b = peek()
        return when {
            b == 0x80 -> { pos++; null }
            b and 0x80 != 0 || b in 0..30 -> integerValue().toInt()
            else -> WspCharsets.number(textString())
        }
    }

    /** Text-value: No-value (0), Token-text, or Quoted-string. */
    fun textValue(): String {
        if (peek() == 0) {
            pos++
            return ""
        }
        return textString()
    }

    fun contentType(): ContentType {
        val b = peek()
        if (b and 0x80 != 0) {
            pos++
            return ContentType(WellKnownMedia.type(b and 0x7F))
        }
        if (b >= 32) return ContentType(textString())
        val len = valueLength()
        val stop = pos + len
        if (stop > end) throw MmsFormatException("Content type runs past the end")
        val m = peek()
        val media = when {
            m and 0x80 != 0 -> { pos++; WellKnownMedia.type(m and 0x7F) }
            m in 0..30 -> WellKnownMedia.type(longInteger().toInt())
            else -> textString(stop)
        }
        val params = LinkedHashMap<String, String>()
        while (pos < stop) parameter(params, stop)
        pos = stop
        return ContentType(media, params)
    }

    private fun parameter(params: MutableMap<String, String>, stop: Int) {
        val b = peek()
        if (b and 0x80 != 0 || b in 0..30) {
            when (val token = integerValue().toInt()) {
                0x01 -> charset()?.let { params["charset"] = it.toString() }
                0x03 -> params["type"] = integerValue().toString()
                0x09 -> params["type"] = if (peek() and 0x80 != 0) WellKnownMedia.type(u8() and 0x7F) else textString(stop)
                0x05, 0x17 -> params["name"] = textValue()
                0x06, 0x18 -> params["filename"] = textValue()
                0x0A, 0x19 -> params["start"] = textValue()
                0x0B, 0x1A -> params["start-info"] = textValue()
                0x00 -> uintvar()
                0x16 -> params["size"] = integerValue().toString()
                0x13, 0x14, 0x15 -> longInteger()
                else -> {
                    // Unknown typed parameter (token $token): its value is an integer or a text.
                    if (peek() and 0x80 != 0 || peek() in 0..30) integerValue() else textValue()
                }
            }
        } else {
            val name = textString(stop).lowercase()
            val value = if (peek() and 0x80 != 0 || peek() in 0..30) integerValue().toString() else textValue()
            params[name] = value
        }
    }

    /** Skips one header value whatever its encoding. */
    fun skipValue() {
        val b = peek()
        when {
            b < 0 -> return
            b < 31 -> { val len = valueLength(); bytes(len) }
            b == 31 -> { pos++; val len = uintvar().toInt(); bytes(len) }
            b < 128 -> textBytes()
            else -> pos++
        }
    }
}

/** Writes WSP primitives. */
internal class PduWriter {
    private val out = ByteArrayOutputStream()

    fun toByteArray(): ByteArray = out.toByteArray()

    fun u8(v: Int) = out.write(v and 0xFF)

    fun bytes(b: ByteArray) = out.write(b, 0, b.size)

    fun uintvar(value: Long) {
        require(value >= 0)
        val tmp = ByteArray(5)
        var i = 4
        var v = value
        tmp[i] = (v and 0x7F).toByte()
        v = v shr 7
        while (v > 0) {
            i--
            tmp[i] = ((v and 0x7F) or 0x80).toByte()
            v = v shr 7
        }
        out.write(tmp, i, 5 - i)
    }

    fun shortInteger(v: Int) {
        require(v in 0..127) { "Short-integer out of range: $v" }
        u8(v or 0x80)
    }

    fun longInteger(value: Long) {
        require(value >= 0)
        var n = 0
        var t = value
        do { n++; t = t shr 8 } while (t > 0)
        u8(n)
        for (i in n - 1 downTo 0) u8(((value shr (8 * i)) and 0xFF).toInt())
    }

    fun integerValue(v: Long) = if (v in 0..127) shortInteger(v.toInt()) else longInteger(v)

    fun valueLength(n: Int) {
        if (n < 31) u8(n) else { u8(31); uintvar(n.toLong()) }
    }

    fun textString(s: String) {
        val b = s.toByteArray(Charsets.UTF_8)
        if (b.isNotEmpty() && b[0].toInt() and 0x80 != 0) u8(0x7F)
        bytes(b)
        u8(0)
    }

    fun quotedString(s: String) {
        u8(0x22)
        bytes(s.toByteArray(Charsets.UTF_8))
        u8(0)
    }

    /** ASCII as a plain Text-string; anything else as UTF-8 with an explicit charset. */
    fun encodedString(s: String) {
        if (s.all { it.code in 32..126 }) {
            textString(s)
            return
        }
        val b = s.toByteArray(Charsets.UTF_8)
        val quote = b.isNotEmpty() && b[0].toInt() and 0x80 != 0
        valueLength(1 + (if (quote) 1 else 0) + b.size + 1)
        shortInteger(WspCharsets.UTF_8)
        if (quote) u8(0x7F)
        bytes(b)
        u8(0)
    }

    /** Writes what [block] produces, preceded by its Value-length. */
    fun withLength(block: PduWriter.() -> Unit) {
        val inner = PduWriter().apply(block).toByteArray()
        valueLength(inner.size)
        bytes(inner)
    }

    fun contentType(type: ContentType) {
        val code = WellKnownMedia.code(type.mediaType)
        if (type.params.isEmpty()) {
            if (code != null) shortInteger(code) else textString(type.mediaType)
            return
        }
        withLength {
            if (code != null) shortInteger(code) else textString(type.mediaType)
            for ((key, value) in type.params) {
                when (key.lowercase()) {
                    "charset" -> {
                        val n = value.toIntOrNull() ?: WspCharsets.number(value) ?: continue
                        shortInteger(0x01)
                        integerValue(n.toLong())
                    }
                    "type" -> { shortInteger(0x09); textString(value) }
                    "start" -> { shortInteger(0x0A); textString(value) }
                    "name" -> { shortInteger(0x05); textString(value) }
                    "filename" -> { shortInteger(0x06); textString(value) }
                    else -> { textString(key); textString(value) }
                }
            }
        }
    }
}
