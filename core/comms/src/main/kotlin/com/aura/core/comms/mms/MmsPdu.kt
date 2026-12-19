package com.aura.core.comms.mms

import java.security.SecureRandom

/** X-Mms-Message-Type values (OMA-TS-MMS_ENC §7.3.30). */
enum class MmsType(val code: Int) {
    SendReq(0x80),
    SendConf(0x81),
    NotificationInd(0x82),
    NotifyRespInd(0x83),
    RetrieveConf(0x84),
    AcknowledgeInd(0x85),
    DeliveryInd(0x86),
    ReadRecInd(0x87),
    ReadOrigInd(0x88),
    ;

    companion object {
        fun of(code: Int): MmsType? = entries.firstOrNull { it.code == code }
    }
}

enum class MmsPriority(val code: Int) { Low(0x80), Normal(0x81), High(0x82) }

/** X-Mms-Status values used in notify-resp and delivery reports. */
object MmsStatus {
    const val EXPIRED = 0x80
    const val RETRIEVED = 0x81
    const val REJECTED = 0x82
    const val DEFERRED = 0x83
    const val UNRECOGNISED = 0x84
    const val INDETERMINATE = 0x85
    const val FORWARDED = 0x86
    const val UNREACHABLE = 0x87
}

/** X-Mms-Response-Status / X-Mms-Retrieve-Status: OK is 0x80; 0xC0.. transient, 0xE0.. permanent. */
object MmsResponse {
    const val OK = 0x80
    fun isTransient(code: Int) = code in 0xC0..0xDF
}

/** Expiry or delivery time: absolute (epoch seconds) or relative (seconds from now). */
data class MmsTime(val value: Long, val absolute: Boolean) {
    fun epochSeconds(nowSeconds: Long): Long = if (absolute) value else nowSeconds + value
}

data class MmsPart(
    val contentType: String,
    val data: ByteArray,
    val charset: Int? = null,
    val name: String? = null,
    /** Without angle brackets. */
    val contentId: String? = null,
    val contentLocation: String? = null,
    val filename: String? = null,
) {
    val isText: Boolean get() = contentType.equals(ContentType.TEXT_PLAIN, true)
    val isSmil: Boolean get() = contentType.equals(ContentType.SMIL, true)

    fun text(): String = WspCharsets.decode(data, charset)

    /** The best file name the part carries. */
    val displayName: String? get() = filename ?: name ?: contentLocation

    override fun equals(other: Any?): Boolean = other is MmsPart && contentType == other.contentType && data.contentEquals(other.data) &&
        charset == other.charset && name == other.name && contentId == other.contentId &&
        contentLocation == other.contentLocation && filename == other.filename

    override fun hashCode(): Int = (contentType.hashCode() * 31 + data.contentHashCode()) * 31 + (contentId?.hashCode() ?: 0)

    companion object {
        fun text(text: String, id: String = "text0") = MmsPart(
            ContentType.TEXT_PLAIN, text.toByteArray(Charsets.UTF_8), WspCharsets.UTF_8, contentId = id, contentLocation = "$id.txt",
        )
    }
}

/**
 * One MMS PDU. The same class carries every message type; which fields matter depends on
 * [type] (send-req: to/subject/parts; notification-ind: contentLocation/size/expiry …).
 */
data class MmsPdu(
    val type: MmsType,
    val transactionId: String? = null,
    /** X-Mms-MMS-Version as major shl 4 or minor (0x12 = 1.2). */
    val version: Int = VERSION_1_2,
    val messageId: String? = null,
    /** Epoch seconds. */
    val date: Long? = null,
    /** Null on a send-req asks the MMSC to insert the sender's address. */
    val from: String? = null,
    val to: List<String> = emptyList(),
    val cc: List<String> = emptyList(),
    val bcc: List<String> = emptyList(),
    val subject: String? = null,
    val messageClass: String? = null,
    val messageSize: Long? = null,
    val expiry: MmsTime? = null,
    val deliveryTime: MmsTime? = null,
    val contentLocation: String? = null,
    val priority: MmsPriority? = null,
    val deliveryReport: Boolean? = null,
    val readReport: Boolean? = null,
    val reportAllowed: Boolean? = null,
    val senderVisible: Boolean? = null,
    val status: Int? = null,
    val responseStatus: Int? = null,
    val responseText: String? = null,
    val retrieveStatus: Int? = null,
    val retrieveText: String? = null,
    val readStatus: Int? = null,
    val contentType: ContentType? = null,
    val parts: List<MmsPart> = emptyList(),
) {
    val textBody: String get() = parts.filter { it.isText }.joinToString("\n") { it.text() }
    val mediaParts: List<MmsPart> get() = parts.filter { !it.isText && !it.isSmil }

    companion object {
        const val VERSION_1_2 = 0x12
        const val VERSION_1_3 = 0x13
        const val CLASS_PERSONAL = "personal"
        const val CLASS_ADVERTISEMENT = "advertisement"
        const val CLASS_INFORMATIONAL = "informational"
        const val CLASS_AUTO = "auto"
        const val DEFAULT_EXPIRY_SECONDS = 7L * 24 * 3600

        private val random = SecureRandom()

        fun newTransactionId(): String {
            val bytes = ByteArray(6).also(random::nextBytes)
            return "T" + java.lang.Long.toHexString(System.currentTimeMillis()) + bytes.joinToString("") { "%02x".format(it) }
        }

        /**
         * A send request for [to] carrying [parts] (text and media). With [smil] a SMIL
         * presentation is generated so every handset lays the slides out the same way.
         */
        fun sendRequest(
            to: List<String>,
            parts: List<MmsPart>,
            subject: String? = null,
            cc: List<String> = emptyList(),
            deliveryReport: Boolean = false,
            readReport: Boolean = false,
            expirySeconds: Long? = DEFAULT_EXPIRY_SECONDS,
            dateSeconds: Long? = null,
            transactionId: String = newTransactionId(),
            smil: Boolean = true,
        ): MmsPdu {
            require(to.isNotEmpty() || cc.isNotEmpty()) { "An MMS needs a recipient" }
            require(parts.isNotEmpty()) { "An MMS needs content" }
            val named = Smil.nameParts(parts)
            val body = if (smil) listOf(Smil.part(named)) + named else named
            val related = smil
            val ct = if (related) {
                ContentType(ContentType.MULTIPART_RELATED, linkedMapOf("start" to "<${Smil.CONTENT_ID}>", "type" to ContentType.SMIL))
            } else {
                ContentType(ContentType.MULTIPART_MIXED)
            }
            return MmsPdu(
                type = MmsType.SendReq,
                transactionId = transactionId,
                date = dateSeconds,
                to = to.map(MmsAddress::encode),
                cc = cc.map(MmsAddress::encode),
                subject = subject?.takeIf { it.isNotBlank() },
                messageClass = CLASS_PERSONAL,
                expiry = expirySeconds?.let { MmsTime(it, absolute = false) },
                priority = MmsPriority.Normal,
                deliveryReport = deliveryReport,
                readReport = readReport,
                contentType = ct,
                parts = body,
            )
        }

        /** Tells the MMSC what happened to a notification (retrieved, deferred, rejected …). */
        fun notifyResponse(transactionId: String, status: Int, reportAllowed: Boolean? = null) = MmsPdu(
            type = MmsType.NotifyRespInd, transactionId = transactionId, status = status, reportAllowed = reportAllowed,
        )

        /** Confirms a deferred download. */
        fun acknowledge(transactionId: String, reportAllowed: Boolean? = null) = MmsPdu(
            type = MmsType.AcknowledgeInd, transactionId = transactionId, reportAllowed = reportAllowed,
        )
    }
}

/** MMS addresses: phone numbers carry a "/TYPE=PLMN" suffix on the wire, e-mail addresses do not. */
object MmsAddress {
    fun encode(address: String): String {
        val a = address.trim()
        if (a.contains("/TYPE=", ignoreCase = true) || a.contains('@')) return a
        val digits = a.filter { it.isDigit() || it == '+' }
        return "${digits.ifEmpty { a }}/TYPE=PLMN"
    }

    fun decode(address: String): String {
        val i = address.indexOf("/TYPE=", ignoreCase = true)
        return (if (i >= 0) address.substring(0, i) else address).trim()
    }
}
