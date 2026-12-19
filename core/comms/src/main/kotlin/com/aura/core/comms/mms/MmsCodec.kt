package com.aura.core.comms.mms

/**
 * Encodes and decodes MMS PDUs (OMA-TS-MMS_ENC-V1_3 over WAP-230 WSP). Covers what a messaging
 * app exchanges with the MMSC: send-req/conf, notification-ind, notify-resp-ind, retrieve-conf,
 * acknowledge-ind, delivery-ind and read reports. Unknown headers are skipped, not rejected.
 */
object MmsCodec {
    private const val BCC = 0x01
    private const val CC = 0x02
    private const val CONTENT_LOCATION = 0x03
    private const val CONTENT_TYPE = 0x04
    private const val DATE = 0x05
    private const val DELIVERY_REPORT = 0x06
    private const val DELIVERY_TIME = 0x07
    private const val EXPIRY = 0x08
    private const val FROM = 0x09
    private const val MESSAGE_CLASS = 0x0A
    private const val MESSAGE_ID = 0x0B
    private const val MESSAGE_TYPE = 0x0C
    private const val MMS_VERSION = 0x0D
    private const val MESSAGE_SIZE = 0x0E
    private const val PRIORITY = 0x0F
    private const val READ_REPORT = 0x10
    private const val REPORT_ALLOWED = 0x11
    private const val RESPONSE_STATUS = 0x12
    private const val RESPONSE_TEXT = 0x13
    private const val SENDER_VISIBILITY = 0x14
    private const val STATUS = 0x15
    private const val SUBJECT = 0x16
    private const val TO = 0x17
    private const val TRANSACTION_ID = 0x18
    private const val RETRIEVE_STATUS = 0x19
    private const val RETRIEVE_TEXT = 0x1A
    private const val READ_STATUS = 0x1B

    private const val YES = 0x80
    private const val NO = 0x81
    private const val ADDRESS_PRESENT = 0x80
    private const val INSERT_ADDRESS = 0x81
    private const val ABSOLUTE = 0x80
    private const val RELATIVE = 0x81

    private const val PART_CONTENT_ID = 0x40
    private const val PART_CONTENT_LOCATION = 0x0E
    private const val PART_DISPOSITION = 0x2E
    private const val PART_DISPOSITION_14 = 0x45

    private val classes = listOf(MmsPdu.CLASS_PERSONAL, MmsPdu.CLASS_ADVERTISEMENT, MmsPdu.CLASS_INFORMATIONAL, MmsPdu.CLASS_AUTO)

    fun encode(pdu: MmsPdu): ByteArray {
        val w = PduWriter()
        fun field(code: Int) = w.u8(code or 0x80)
        fun bool(code: Int, value: Boolean?) = value?.let { field(code); w.u8(if (it) YES else NO) }

        field(MESSAGE_TYPE); w.u8(pdu.type.code)
        pdu.transactionId?.let { field(TRANSACTION_ID); w.textString(it) }
        field(MMS_VERSION); w.shortInteger(pdu.version and 0x7F)
        pdu.messageId?.let { field(MESSAGE_ID); w.textString(it) }
        pdu.date?.let { field(DATE); w.longInteger(it) }
        if (pdu.type == MmsType.SendReq || pdu.from != null) {
            field(FROM)
            val from = pdu.from
            if (from == null) {
                w.valueLength(1)
                w.u8(INSERT_ADDRESS)
            } else {
                w.withLength { u8(ADDRESS_PRESENT); encodedString(MmsAddress.encode(from)) }
            }
        }
        pdu.to.forEach { field(TO); w.encodedString(it) }
        pdu.cc.forEach { field(CC); w.encodedString(it) }
        pdu.bcc.forEach { field(BCC); w.encodedString(it) }
        pdu.subject?.let { field(SUBJECT); w.encodedString(it) }
        pdu.messageClass?.let { c ->
            field(MESSAGE_CLASS)
            val i = classes.indexOf(c.lowercase())
            if (i >= 0) w.u8(0x80 + i) else w.textString(c)
        }
        pdu.messageSize?.let { field(MESSAGE_SIZE); w.longInteger(it) }
        pdu.expiry?.let { field(EXPIRY); time(w, it) }
        pdu.deliveryTime?.let { field(DELIVERY_TIME); time(w, it) }
        pdu.contentLocation?.let { field(CONTENT_LOCATION); w.textString(it) }
        pdu.priority?.let { field(PRIORITY); w.u8(it.code) }
        bool(DELIVERY_REPORT, pdu.deliveryReport)
        bool(READ_REPORT, pdu.readReport)
        bool(REPORT_ALLOWED, pdu.reportAllowed)
        pdu.senderVisible?.let { field(SENDER_VISIBILITY); w.u8(if (it) 0x81 else 0x80) }
        pdu.status?.let { field(STATUS); w.u8(it) }
        pdu.responseStatus?.let { field(RESPONSE_STATUS); w.u8(it) }
        pdu.responseText?.let { field(RESPONSE_TEXT); w.encodedString(it) }
        pdu.retrieveStatus?.let { field(RETRIEVE_STATUS); w.u8(it) }
        pdu.retrieveText?.let { field(RETRIEVE_TEXT); w.encodedString(it) }
        pdu.readStatus?.let { field(READ_STATUS); w.u8(it) }

        val type = pdu.contentType
        if (type != null) {
            field(CONTENT_TYPE)
            w.contentType(type)
            if (type.isMultipart) multipart(w, pdu.parts) else pdu.parts.firstOrNull()?.let { w.bytes(it.data) }
        }
        return w.toByteArray()
    }

    private fun time(w: PduWriter, t: MmsTime) = w.withLength {
        u8(if (t.absolute) ABSOLUTE else RELATIVE)
        longInteger(t.value)
    }

    private fun multipart(w: PduWriter, parts: List<MmsPart>) {
        w.uintvar(parts.size.toLong())
        for (part in parts) {
            val head = PduWriter().apply {
                val params = LinkedHashMap<String, String>()
                part.charset?.let { params["charset"] = it.toString() }
                (part.name ?: part.filename ?: part.contentLocation)?.let { params["name"] = it }
                contentType(ContentType(part.contentType, params))
                part.contentId?.let { u8(PART_CONTENT_ID or 0x80); quotedString("<$it>") }
                part.contentLocation?.let { u8(PART_CONTENT_LOCATION or 0x80); textString(it) }
            }.toByteArray()
            w.uintvar(head.size.toLong())
            w.uintvar(part.data.size.toLong())
            w.bytes(head)
            w.bytes(part.data)
        }
    }

    /** Decodes [bytes]; throws [MmsFormatException] for truncated or unsupported PDUs. */
    fun decode(bytes: ByteArray): MmsPdu {
        val r = PduReader(bytes)
        if (r.u8() != (MESSAGE_TYPE or 0x80)) throw MmsFormatException("A PDU must start with X-Mms-Message-Type")
        val typeCode = r.u8()
        val type = MmsType.of(typeCode) ?: throw MmsFormatException("Unsupported message type 0x${typeCode.toString(16)}")
        var pdu = MmsPdu(type = type, version = 0)
        val to = ArrayList<String>()
        val cc = ArrayList<String>()
        val bcc = ArrayList<String>()
        while (r.remaining > 0) {
            val field = r.u8()
            if (field and 0x80 == 0) {
                // Application header: Token-text name followed by a text value.
                r.pos--
                r.textString()
                r.skipValue()
                continue
            }
            when (field and 0x7F) {
                TRANSACTION_ID -> pdu = pdu.copy(transactionId = r.textString())
                MMS_VERSION -> pdu = pdu.copy(version = r.integerValue().toInt() and 0x7F)
                MESSAGE_ID -> pdu = pdu.copy(messageId = r.textString())
                DATE -> pdu = pdu.copy(date = r.longInteger())
                FROM -> {
                    val len = r.valueLength()
                    val stop = r.pos + len
                    val token = r.u8()
                    val from = if (token == ADDRESS_PRESENT && r.pos < stop) r.bounded(stop).encodedString() else null
                    r.pos = stop
                    pdu = pdu.copy(from = from?.let(MmsAddress::decode))
                }
                TO -> to += MmsAddress.decode(r.encodedString())
                CC -> cc += MmsAddress.decode(r.encodedString())
                BCC -> bcc += MmsAddress.decode(r.encodedString())
                SUBJECT -> pdu = pdu.copy(subject = r.encodedString())
                MESSAGE_CLASS -> {
                    val b = r.peek()
                    pdu = pdu.copy(messageClass = if (b and 0x80 != 0) { r.pos++; classes.getOrElse(b - 0x80) { MmsPdu.CLASS_PERSONAL } } else r.textString())
                }
                MESSAGE_SIZE -> pdu = pdu.copy(messageSize = r.integerValue())
                EXPIRY -> pdu = pdu.copy(expiry = readTime(r))
                DELIVERY_TIME -> pdu = pdu.copy(deliveryTime = readTime(r))
                CONTENT_LOCATION -> {
                    pdu = if (r.peek() in 0..31) {
                        // MM-box form: Value-length Status-count-value Uri.
                        val len = r.valueLength()
                        val stop = r.pos + len
                        r.integerValue()
                        val uri = r.textString(stop)
                        r.pos = stop
                        pdu.copy(contentLocation = uri)
                    } else {
                        pdu.copy(contentLocation = r.textString())
                    }
                }
                PRIORITY -> {
                    val code = r.u8()
                    pdu = pdu.copy(priority = MmsPriority.entries.firstOrNull { it.code == code })
                }
                DELIVERY_REPORT -> pdu = pdu.copy(deliveryReport = r.u8() == YES)
                READ_REPORT -> pdu = pdu.copy(readReport = r.u8() == YES)
                REPORT_ALLOWED -> pdu = pdu.copy(reportAllowed = r.u8() == YES)
                SENDER_VISIBILITY -> pdu = pdu.copy(senderVisible = r.u8() == 0x81)
                STATUS -> pdu = pdu.copy(status = r.u8())
                RESPONSE_STATUS -> pdu = pdu.copy(responseStatus = r.u8())
                RESPONSE_TEXT -> pdu = pdu.copy(responseText = r.encodedString())
                RETRIEVE_STATUS -> pdu = pdu.copy(retrieveStatus = r.u8())
                RETRIEVE_TEXT -> pdu = pdu.copy(retrieveText = r.encodedString())
                READ_STATUS -> pdu = pdu.copy(readStatus = r.u8())
                CONTENT_TYPE -> {
                    val ct = r.contentType()
                    val parts = if (ct.isMultipart) {
                        multipart(r)
                    } else if (r.remaining > 0) {
                        listOf(MmsPart(ct.mediaType, r.bytes(r.remaining), ct.charset, ct.params["name"]))
                    } else {
                        emptyList()
                    }
                    pdu = pdu.copy(contentType = ct, parts = parts)
                    break
                }
                else -> r.skipValue()
            }
        }
        return pdu.copy(to = to, cc = cc, bcc = bcc)
    }

    private fun readTime(r: PduReader): MmsTime {
        val len = r.valueLength()
        val stop = r.pos + len
        val token = r.u8()
        val value = r.bounded(stop).integerValue()
        r.pos = stop
        return MmsTime(value, absolute = token == ABSOLUTE)
    }

    private fun multipart(r: PduReader): List<MmsPart> {
        val count = r.uintvar().toInt()
        if (count < 0 || count > 500) throw MmsFormatException("Implausible part count $count")
        val parts = ArrayList<MmsPart>(count)
        repeat(count) {
            val headersLength = r.uintvar().toInt()
            val dataLength = r.uintvar().toInt()
            val headersEnd = r.pos + headersLength
            val h = r.bounded(headersEnd)
            val ct = h.contentType()
            var contentId: String? = null
            var location: String? = null
            var filename: String? = null
            while (h.remaining > 0) {
                val b = h.peek()
                if (b and 0x80 != 0) {
                    h.pos++
                    when (b and 0x7F) {
                        PART_CONTENT_ID -> contentId = h.textString().trim().trim('<', '>')
                        PART_CONTENT_LOCATION -> location = h.textString()
                        PART_DISPOSITION, PART_DISPOSITION_14 -> filename = h.disposition() ?: filename
                        else -> h.skipValue()
                    }
                } else if (b >= 32) {
                    val name = h.textString().lowercase()
                    val value = h.textString()
                    when (name) {
                        "content-id" -> contentId = value.trim().trim('<', '>')
                        "content-location" -> location = value
                        "content-disposition" -> filename = Regex("filename=\"?([^\";]+)").find(value)?.groupValues?.get(1) ?: filename
                    }
                } else {
                    break
                }
            }
            r.pos = headersEnd
            val data = r.bytes(dataLength)
            parts += MmsPart(
                contentType = ct.mediaType.lowercase(),
                data = data,
                charset = ct.charset,
                name = ct.params["name"],
                contentId = contentId,
                contentLocation = location,
                filename = filename ?: ct.params["filename"],
            )
        }
        return parts
    }
}
