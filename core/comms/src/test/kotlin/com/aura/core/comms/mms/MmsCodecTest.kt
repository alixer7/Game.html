package com.aura.core.comms.mms

import kotlin.test.Test
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertNull
import kotlin.test.assertTrue

class MmsCodecTest {
    private fun pdu(vararg chunks: Any): ByteArray {
        val out = java.io.ByteArrayOutputStream()
        for (c in chunks) when (c) {
            is Int -> out.write(c)
            is String -> out.write(c.toByteArray(Charsets.UTF_8))
            is ByteArray -> out.write(c)
            else -> error("unsupported $c")
        }
        return out.toByteArray()
    }

    @Test
    fun decodesHandBuiltNotification() {
        val from = "+15550100/TYPE=PLMN"
        val bytes = pdu(
            0x8C, 0x82,
            0x98, "T123", 0,
            0x8D, 0x92,
            0x89, 1 + from.length + 1, 0x80, from, 0,
            0x96, "Hi", 0,
            0x8A, 0x80,
            0x8E, 0x02, 0x01, 0xF4,
            0x88, 0x05, 0x81, 0x03, 0x09, 0x3A, 0x80,
            0x83, "http://mmsc.example/m/abc", 0,
        )
        val n = MmsCodec.decode(bytes)
        assertEquals(MmsType.NotificationInd, n.type)
        assertEquals("T123", n.transactionId)
        assertEquals(0x12, n.version)
        assertEquals("+15550100", n.from)
        assertEquals("Hi", n.subject)
        assertEquals(MmsPdu.CLASS_PERSONAL, n.messageClass)
        assertEquals(500L, n.messageSize)
        assertEquals(MmsTime(604_800, absolute = false), n.expiry)
        assertEquals("http://mmsc.example/m/abc", n.contentLocation)
    }

    @Test
    fun decodesUcs2SubjectAndSkipsUnknownHeaders() {
        val text = "مرحبا".toByteArray(Charsets.UTF_16BE)
        val bytes = pdu(
            0x8C, 0x82, 0x98, "T1", 0, 0x8D, 0x93,
            // An unknown well-known header with a short-length value, then an application header.
            0xBB, 0x02, 0x01, 0x02,
            "X-Vendor", 0, "value", 0,
            0x96, 3 + text.size + 2, 0x02, 0x03, 0xE8, text, 0, 0,
            0x83, "http://x", 0,
        )
        val n = MmsCodec.decode(bytes)
        assertEquals("مرحبا", n.subject)
        assertEquals(0x13, n.version)
        assertEquals("http://x", n.contentLocation)
    }

    @Test
    fun sendRequestRoundTripsWithSmil() {
        val image = ByteArray(2048) { (it * 31).toByte() }
        val req = MmsPdu.sendRequest(
            to = listOf("+971 50 123 4567", "friend@example.com"),
            parts = listOf(MmsPart.text("صباح الخير ☀️"), MmsPart("image/jpeg", image, filename = "photo 1.jpg")),
            subject = "Trip ✈️",
            deliveryReport = true,
            dateSeconds = 1_766_000_000,
            transactionId = "Tabc",
        )
        val bytes = MmsCodec.encode(req)
        // Header order the MMSC expects: type, transaction id, version first.
        assertEquals(listOf(0x8C, 0x80, 0x98), bytes.take(3).map { it.toInt() and 0xFF })

        val back = MmsCodec.decode(bytes)
        assertEquals(MmsType.SendReq, back.type)
        assertEquals("Tabc", back.transactionId)
        assertNull(back.from)
        assertEquals(listOf("+971501234567", "friend@example.com"), back.to)
        assertEquals("Trip ✈️", back.subject)
        assertEquals(true, back.deliveryReport)
        assertEquals(MmsTime(MmsPdu.DEFAULT_EXPIRY_SECONDS, false), back.expiry)
        assertEquals(ContentType.MULTIPART_RELATED, back.contentType?.mediaType)
        assertEquals("<smil>", back.contentType?.params?.get("start"))
        assertEquals(ContentType.SMIL, back.contentType?.params?.get("type"))
        assertEquals(3, back.parts.size)
        assertTrue(back.parts[0].isSmil)
        val smil = back.parts[0].text()
        assertTrue("<img src=\"photo_1.jpg\" region=\"Image\"/>" in smil, smil)
        assertTrue("<text src=\"text0.txt\"" in smil, smil)
        assertEquals("صباح الخير ☀️", back.textBody)
        val img = back.mediaParts.single()
        assertEquals("image/jpeg", img.contentType)
        assertContentEquals(image, img.data)
        assertEquals("image0", img.contentId)
        assertEquals("photo_1.jpg", img.contentLocation)
        // File names travel as the part name and location; the original file name stays local.
        assertEquals(req.parts.map { it.copy(filename = null) }, back.parts)
    }

    @Test
    fun retrieveConfWithDispositionAndCharsetName() {
        val textPart = "Hello".toByteArray()
        val head = pdu(
            // Content type: value-length, text/plain (0x83), charset param (0x81) us-ascii (0x83)
            0x03, 0x83, 0x81, 0x83,
            // Content-ID header as quoted string
            0xC0, 0x22, "<t1>", 0,
            // Content-Disposition: value-length, attachment (0x81), filename (0x98 v1.4) "note.txt"
            0xC5, 1 + 1 + "note.txt".length + 1, 0x81, 0x98, "note.txt", 0,
        )
        val bytes = pdu(
            0x8C, 0x84, 0x98, "R1", 0, 0x8D, 0x92,
            0x8B, "msg-1", 0,
            0x85, 0x04, 0x69, 0x43, 0x5E, 0x00,
            0x89, 0x01, 0x81,
            0x97, "+15550100/TYPE=PLMN", 0,
            0x99, 0x80,
            0x84, 0xA3, // multipart/mixed (0x23)
            0x01, head.size, textPart.size, head, textPart,
        )
        val conf = MmsCodec.decode(bytes)
        assertEquals(MmsType.RetrieveConf, conf.type)
        assertEquals("msg-1", conf.messageId)
        assertEquals(0x69435E00L, conf.date)
        assertNull(conf.from)
        assertEquals(listOf("+15550100"), conf.to)
        assertEquals(MmsResponse.OK, conf.retrieveStatus)
        val part = conf.parts.single()
        assertEquals("text/plain", part.contentType)
        assertEquals(3, part.charset)
        assertEquals("t1", part.contentId)
        assertEquals("note.txt", part.filename)
        assertEquals("Hello", conf.textBody)
    }

    @Test
    fun notifyResponseAndAcknowledgeEncodeMinimalHeaders() {
        val resp = MmsCodec.encode(MmsPdu.notifyResponse("T9", MmsStatus.RETRIEVED, reportAllowed = false))
        assertContentEquals(pdu(0x8C, 0x83, 0x98, "T9", 0, 0x8D, 0x92, 0x91, 0x81, 0x95, 0x81), resp)
        val ack = MmsCodec.encode(MmsPdu.acknowledge("T9"))
        assertContentEquals(pdu(0x8C, 0x85, 0x98, "T9", 0, 0x8D, 0x92), ack)
        assertEquals(MmsStatus.RETRIEVED, MmsCodec.decode(resp).status)
    }

    @Test
    fun longValuesUseUintvarLengths() {
        val longSubject = "ع".repeat(200)
        val back = MmsCodec.decode(MmsCodec.encode(MmsPdu(MmsType.SendReq, "T", subject = longSubject, to = listOf("1/TYPE=PLMN"))))
        assertEquals(longSubject, back.subject)
        val big = ByteArray(300_000) { it.toByte() }
        val req = MmsPdu.sendRequest(listOf("123"), listOf(MmsPart("video/mp4", big)), smil = false)
        val decoded = MmsCodec.decode(MmsCodec.encode(req))
        assertEquals(ContentType.MULTIPART_MIXED, decoded.contentType?.mediaType)
        assertContentEquals(big, decoded.parts.single().data)
    }

    @Test
    fun rejectsGarbage() {
        assertFailsWith<MmsFormatException> { MmsCodec.decode(byteArrayOf(0x01, 0x02)) }
        assertFailsWith<MmsFormatException> { MmsCodec.decode(pdu(0x8C, 0x99)) }
        assertFailsWith<MmsFormatException> { MmsCodec.decode(pdu(0x8C, 0x82, 0x8E, 0x05, 0x01)) }
    }

    @Test
    fun addresses() {
        assertEquals("+15550100/TYPE=PLMN", MmsAddress.encode("+1 555-0100"))
        assertEquals("a@b.c", MmsAddress.encode("a@b.c"))
        assertEquals("+15550100", MmsAddress.decode("+15550100/TYPE=PLMN"))
    }
}
