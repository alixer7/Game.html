package com.aura.core.system.comms

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.provider.Telephony
import com.aura.core.comms.PhoneNumbers
import com.aura.core.comms.mms.MmsPdu
import com.aura.core.comms.mms.MmsType
import com.aura.core.comms.mms.WspCharsets

/**
 * Writes MMS PDUs into the system MMS store the way other messaging apps expect to find them
 * (message row, address rows, part rows with their data). Only works for the default SMS app.
 */
class MmsStore(context: Context) {
    private val app = context.applicationContext
    private val resolver = app.contentResolver

    /** Stores an announced (not yet downloaded) message; returns its row URI, or null for a duplicate. */
    fun insertNotification(pdu: MmsPdu, subId: Int): Uri? {
        val location = pdu.contentLocation ?: return null
        val exists = resolver.query(Telephony.Mms.CONTENT_URI, arrayOf(Telephony.Mms._ID), "${Telephony.Mms.CONTENT_LOCATION} = ? AND ${Telephony.Mms.MESSAGE_TYPE} = 130", arrayOf(location), null)
            ?.use { it.count > 0 } ?: false
        if (exists) return null
        val from = pdu.from.orEmpty()
        val thread = Telephony.Threads.getOrCreateThreadId(app, from.ifEmpty { "unknown" })
        val now = System.currentTimeMillis() / 1000
        val values = ContentValues().apply {
            put(Telephony.Mms.THREAD_ID, thread)
            put(Telephony.Mms.DATE, now)
            put(Telephony.Mms.MESSAGE_BOX, Telephony.Mms.MESSAGE_BOX_INBOX)
            put(Telephony.Mms.READ, 0)
            put(Telephony.Mms.SEEN, 0)
            put(Telephony.Mms.MESSAGE_TYPE, MmsType.NotificationInd.code)
            put(Telephony.Mms.MMS_VERSION, pdu.version)
            put(Telephony.Mms.CONTENT_LOCATION, location)
            pdu.transactionId?.let { put(Telephony.Mms.TRANSACTION_ID, it) }
            pdu.messageSize?.let { put(Telephony.Mms.MESSAGE_SIZE, it) }
            pdu.expiry?.let { put(Telephony.Mms.EXPIRY, it.epochSeconds(now)) }
            pdu.messageClass?.let { put(Telephony.Mms.MESSAGE_CLASS, it) }
            pdu.subject?.let { put(Telephony.Mms.SUBJECT, MessagesRepository.encodeStored(it)); put(Telephony.Mms.SUBJECT_CHARSET, WspCharsets.UTF_8) }
            put(Telephony.Mms.STATUS, UNSTARTED)
            put(Telephony.Mms.SUBSCRIPTION_ID, subId)
        }
        val uri = resolver.insert(Telephony.Mms.Inbox.CONTENT_URI, values) ?: return null
        addresses(ContentUris.parseId(uri), listOf(from to ADDR_FROM))
        return uri
    }

    fun setStatus(uri: Uri, status: Int) {
        runCatching { resolver.update(uri, ContentValues().apply { put(Telephony.Mms.STATUS, status) }, null, null) }
    }

    /** Stores a downloaded message (retrieve-conf) and returns its URI and thread. */
    fun insertReceived(pdu: MmsPdu, subId: Int, selfNumbers: List<String>): Pair<Uri, Long>? {
        val from = pdu.from.orEmpty()
        // The thread is everyone on the message except this phone. When our own number is
        // unknown, a single recipient is assumed to be us.
        val all = pdu.to + pdu.cc
        val others = if (selfNumbers.isEmpty()) {
            if (all.size <= 1) emptyList() else all
        } else {
            all.filter { addr -> selfNumbers.none { PhoneNumbers.same(it, addr) } }
        }
        val group = (listOf(from) + others).filter { it.isNotBlank() }.distinctBy { PhoneNumbers.key(it).ifEmpty { it } }
        val thread = Telephony.Threads.getOrCreateThreadId(app, group.ifEmpty { listOf("unknown") }.toSet())
        val now = System.currentTimeMillis() / 1000
        val values = baseValues(pdu, thread, subId).apply {
            put(Telephony.Mms.DATE, now)
            pdu.date?.let { put(Telephony.Mms.DATE_SENT, it) }
            put(Telephony.Mms.MESSAGE_BOX, Telephony.Mms.MESSAGE_BOX_INBOX)
            put(Telephony.Mms.READ, 0)
            put(Telephony.Mms.SEEN, 0)
            put(Telephony.Mms.MESSAGE_TYPE, MmsType.RetrieveConf.code)
            pdu.retrieveStatus?.let { put(Telephony.Mms.RETRIEVE_STATUS, it) }
        }
        val uri = resolver.insert(Telephony.Mms.Inbox.CONTENT_URI, values) ?: return null
        val id = ContentUris.parseId(uri)
        addresses(id, listOf(from to ADDR_FROM) + pdu.to.map { it to ADDR_TO } + pdu.cc.map { it to ADDR_CC })
        parts(id, pdu)
        return uri to thread
    }

    /** Stores an outgoing message in the outbox before it is handed to the MMS service. */
    fun insertOutgoing(pdu: MmsPdu, recipients: List<String>, subId: Int): Pair<Uri, Long>? {
        val thread = Telephony.Threads.getOrCreateThreadId(app, recipients.toSet())
        val values = baseValues(pdu, thread, subId).apply {
            put(Telephony.Mms.DATE, System.currentTimeMillis() / 1000)
            put(Telephony.Mms.MESSAGE_BOX, Telephony.Mms.MESSAGE_BOX_OUTBOX)
            put(Telephony.Mms.READ, 1)
            put(Telephony.Mms.SEEN, 1)
            put(Telephony.Mms.MESSAGE_TYPE, MmsType.SendReq.code)
        }
        val uri = resolver.insert(Telephony.Mms.Outbox.CONTENT_URI, values) ?: return null
        val id = ContentUris.parseId(uri)
        addresses(id, listOf(INSERT_ADDRESS to ADDR_FROM) + recipients.map { it to ADDR_TO })
        parts(id, pdu)
        return uri to thread
    }

    fun markSent(uri: Uri, ok: Boolean, messageId: String?, responseStatus: Int?) {
        val values = ContentValues().apply {
            put(Telephony.Mms.MESSAGE_BOX, if (ok) Telephony.Mms.MESSAGE_BOX_SENT else Telephony.Mms.MESSAGE_BOX_FAILED)
            messageId?.let { put(Telephony.Mms.MESSAGE_ID, it) }
            responseStatus?.let { put(Telephony.Mms.RESPONSE_STATUS, it) }
        }
        runCatching { resolver.update(uri, values, null, null) }
    }

    /** Applies a delivery report to the sent message it refers to. */
    fun applyDelivery(messageId: String, status: Int) {
        runCatching {
            resolver.update(Telephony.Mms.Sent.CONTENT_URI, ContentValues().apply { put(Telephony.Mms.STATUS, status) }, "${Telephony.Mms.MESSAGE_ID} = ?", arrayOf(messageId))
        }
    }

    fun delete(uri: Uri) {
        runCatching { resolver.delete(uri, null, null) }
    }

    private fun baseValues(pdu: MmsPdu, thread: Long, subId: Int) = ContentValues().apply {
        put(Telephony.Mms.THREAD_ID, thread)
        put(Telephony.Mms.MMS_VERSION, pdu.version)
        pdu.messageId?.let { put(Telephony.Mms.MESSAGE_ID, it) }
        pdu.transactionId?.let { put(Telephony.Mms.TRANSACTION_ID, it) }
        pdu.subject?.let { put(Telephony.Mms.SUBJECT, MessagesRepository.encodeStored(it)); put(Telephony.Mms.SUBJECT_CHARSET, WspCharsets.UTF_8) }
        pdu.contentType?.let { put(Telephony.Mms.CONTENT_TYPE, it.mediaType) }
        pdu.messageClass?.let { put(Telephony.Mms.MESSAGE_CLASS, it) }
        pdu.priority?.let { put(Telephony.Mms.PRIORITY, it.code) }
        pdu.deliveryReport?.let { put(Telephony.Mms.DELIVERY_REPORT, if (it) 0x80 else 0x81) }
        pdu.readReport?.let { put(Telephony.Mms.READ_REPORT, if (it) 0x80 else 0x81) }
        put(Telephony.Mms.MESSAGE_SIZE, pdu.parts.sumOf { it.data.size.toLong() })
        put(Telephony.Mms.TEXT_ONLY, if (pdu.parts.all { it.isText || it.isSmil }) 1 else 0)
        put(Telephony.Mms.SUBSCRIPTION_ID, subId)
        put(Telephony.Mms.CREATOR, app.packageName)
    }

    private fun addresses(messageId: Long, entries: List<Pair<String, Int>>) {
        val uri = Uri.parse("content://mms/$messageId/addr")
        for ((address, type) in entries) {
            if (address.isBlank()) continue
            resolver.insert(uri, ContentValues().apply {
                put(Telephony.Mms.Addr.MSG_ID, messageId)
                put(Telephony.Mms.Addr.ADDRESS, address)
                put(Telephony.Mms.Addr.TYPE, type)
                put(Telephony.Mms.Addr.CHARSET, WspCharsets.UTF_8)
            })
        }
    }

    private fun parts(messageId: Long, pdu: MmsPdu) {
        val uri = Uri.parse("content://mms/$messageId/part")
        pdu.parts.forEachIndexed { i, part ->
            val values = ContentValues().apply {
                put(Telephony.Mms.Part.MSG_ID, messageId)
                put(Telephony.Mms.Part.SEQ, if (part.isSmil) -1 else i)
                put(Telephony.Mms.Part.CONTENT_TYPE, part.contentType)
                part.name?.let { put(Telephony.Mms.Part.NAME, it) }
                part.filename?.let { put(Telephony.Mms.Part.FILENAME, it) }
                part.contentId?.let { put(Telephony.Mms.Part.CONTENT_ID, "<$it>") }
                part.contentLocation?.let { put(Telephony.Mms.Part.CONTENT_LOCATION, it) }
                if (part.isText || part.isSmil) {
                    put(Telephony.Mms.Part.CHARSET, WspCharsets.UTF_8)
                    put(Telephony.Mms.Part.TEXT, part.text())
                } else {
                    part.charset?.let { put(Telephony.Mms.Part.CHARSET, it) }
                }
            }
            val partUri = resolver.insert(uri, values) ?: return@forEachIndexed
            if (!part.isText && !part.isSmil) {
                runCatching { resolver.openOutputStream(partUri)?.use { it.write(part.data) } }
            }
        }
    }

    companion object {
        const val ADDR_FROM = 137
        const val ADDR_TO = 151
        const val ADDR_CC = 130
        const val INSERT_ADDRESS = "insert-address-token"

        /** Download states kept in the notification row's status column (as AOSP Messaging does). */
        const val UNSTARTED = 0x80
        const val DOWNLOADING = 0x81
        const val TRANSIENT_FAILURE = 0x82
        const val PERMANENT_FAILURE = 0x87
    }
}
