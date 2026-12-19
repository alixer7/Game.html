package com.aura.core.system.comms

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.provider.Telephony
import com.aura.core.comms.Conversation
import com.aura.core.comms.Message
import com.aura.core.comms.MessageAttachment
import com.aura.core.comms.MessageKind
import com.aura.core.comms.MessageStatus
import com.aura.core.comms.mms.WspCharsets
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.withContext

/**
 * Conversations and messages from the system SMS/MMS store (READ_SMS). Writing (mark read,
 * delete) only takes effect while Aura is the default messaging app; Android ignores it otherwise.
 */
class MessagesRepository(context: Context) {
    private val app = context.applicationContext
    private val resolver = app.contentResolver

    fun changes(): Flow<Unit> = resolver.changes(Telephony.Sms.CONTENT_URI, Telephony.Mms.CONTENT_URI, Telephony.MmsSms.CONTENT_URI)

    val isDefaultApp: Boolean get() = runCatching { Telephony.Sms.getDefaultSmsPackage(app) == app.packageName }.getOrDefault(false)

    suspend fun conversations(limit: Int = 400): List<Conversation> = withContext(Dispatchers.IO) {
        safeQuery(emptyList()) {
            class Row(val id: Long, val date: Long, val count: Int, val recipients: List<Long>, val snippet: String, val read: Boolean, val error: Boolean, val attachment: Boolean)
            val rows = ArrayList<Row>()
            val uri = Telephony.Threads.CONTENT_URI.buildUpon().appendQueryParameter("simple", "true").build()
            resolver.query(
                uri,
                arrayOf(Telephony.Threads._ID, Telephony.Threads.DATE, Telephony.Threads.MESSAGE_COUNT, Telephony.Threads.RECIPIENT_IDS,
                    Telephony.Threads.SNIPPET, Telephony.Threads.SNIPPET_CHARSET, Telephony.Threads.READ, Telephony.Threads.ERROR,
                    Telephony.Threads.HAS_ATTACHMENT),
                null, null, "${Telephony.Threads.DATE} DESC",
            )?.use { c ->
                while (c.moveToNext() && rows.size < limit) {
                    val count = c.getInt(2)
                    if (count == 0) continue
                    val ids = c.getString(3).orEmpty().split(' ').mapNotNull { it.toLongOrNull() }
                    rows += Row(c.getLong(0), c.getLong(1), count, ids, decodeStored(c.getString(4), c.getInt(5)), c.getInt(6) == 1, c.getInt(7) != 0, c.getInt(8) == 1)
                }
            }
            val addresses = canonicalAddresses()
            val unread = unreadCounts()
            rows.map { r ->
                Conversation(
                    threadId = r.id,
                    recipients = r.recipients.mapNotNull { addresses[it] }.ifEmpty { listOf("") },
                    snippet = r.snippet,
                    timestamp = r.date,
                    unreadCount = unread[r.id] ?: if (r.read) 0 else 1,
                    messageCount = r.count,
                    hasAttachment = r.attachment,
                    error = r.error,
                )
            }
        }
    }

    private fun canonicalAddresses(): Map<Long, String> {
        val out = HashMap<Long, String>()
        resolver.query(Uri.parse("content://mms-sms/canonical-addresses"), arrayOf("_id", "address"), null, null, null)?.use { c ->
            while (c.moveToNext()) out[c.getLong(0)] = c.getString(1).orEmpty()
        }
        return out
    }

    private fun unreadCounts(): Map<Long, Int> {
        val out = HashMap<Long, Int>()
        resolver.query(Telephony.Sms.Inbox.CONTENT_URI, arrayOf(Telephony.Sms.THREAD_ID), "${Telephony.Sms.READ} = 0", null, null)?.use { c ->
            while (c.moveToNext()) out.merge(c.getLong(0), 1, Int::plus)
        }
        resolver.query(Telephony.Mms.Inbox.CONTENT_URI, arrayOf(Telephony.Mms.THREAD_ID), "${Telephony.Mms.READ} = 0", null, null)?.use { c ->
            while (c.moveToNext()) out.merge(c.getLong(0), 1, Int::plus)
        }
        return out
    }

    /** The thread's addresses (from the canonical address table). */
    suspend fun recipients(threadId: Long): List<String> = withContext(Dispatchers.IO) {
        conversations().firstOrNull { it.threadId == threadId }?.recipients.orEmpty()
    }

    /** Messages of [threadId], oldest first, at most [limit], optionally older than [before] (ms). */
    suspend fun messages(threadId: Long, limit: Int = 200, before: Long? = null): List<Message> = withContext(Dispatchers.IO) {
        safeQuery(emptyList()) {
            val sms = sms("${Telephony.Sms.THREAD_ID} = ?" + if (before != null) " AND ${Telephony.Sms.DATE} < ?" else "",
                listOfNotNull(threadId.toString(), before?.toString()).toTypedArray(), limit)
            val mms = mms("${Telephony.Mms.THREAD_ID} = ? AND ${Telephony.Mms.MESSAGE_TYPE} IN (128,130,132)" + if (before != null) " AND ${Telephony.Mms.DATE} < ?" else "",
                listOfNotNull(threadId.toString(), before?.let { (it / 1000).toString() }).toTypedArray(), limit)
            (sms + mms).sortedByDescending { it.timestamp }.take(limit).reversed()
        }
    }

    /** One message by kind and id, for notifications and status updates. */
    suspend fun message(kind: MessageKind, id: Long): Message? = withContext(Dispatchers.IO) {
        safeQuery(null) {
            when (kind) {
                MessageKind.Sms -> sms("${Telephony.Sms._ID} = ?", arrayOf(id.toString()), 1)
                MessageKind.Mms -> mms("${Telephony.Mms._ID} = ?", arrayOf(id.toString()), 1)
            }.firstOrNull()
        }
    }

    /** Unread incoming messages of a thread, oldest first (for the notification). */
    suspend fun unread(threadId: Long, limit: Int = 8): List<Message> = withContext(Dispatchers.IO) {
        safeQuery(emptyList()) {
            val sms = sms("${Telephony.Sms.THREAD_ID} = ? AND ${Telephony.Sms.READ} = 0 AND ${Telephony.Sms.TYPE} = ${Telephony.Sms.MESSAGE_TYPE_INBOX}", arrayOf(threadId.toString()), limit)
            val mms = mms("${Telephony.Mms.THREAD_ID} = ? AND ${Telephony.Mms.READ} = 0 AND ${Telephony.Mms.MESSAGE_BOX} = ${Telephony.Mms.MESSAGE_BOX_INBOX}", arrayOf(threadId.toString()), limit)
            (sms + mms).sortedByDescending { it.timestamp }.take(limit).reversed()
        }
    }

    /** Threads with unread incoming messages. */
    suspend fun unreadThreads(): Set<Long> = withContext(Dispatchers.IO) { safeQuery(emptySet()) { unreadCounts().keys } }

    private fun sms(selection: String, args: Array<String>, limit: Int): List<Message> {
        val out = ArrayList<Message>()
        resolver.query(
            Telephony.Sms.CONTENT_URI,
            arrayOf(Telephony.Sms._ID, Telephony.Sms.THREAD_ID, Telephony.Sms.ADDRESS, Telephony.Sms.BODY, Telephony.Sms.DATE,
                Telephony.Sms.TYPE, Telephony.Sms.STATUS, Telephony.Sms.READ, Telephony.Sms.SUBJECT),
            selection, args, "${Telephony.Sms.DATE} DESC",
        )?.use { c ->
            while (c.moveToNext() && out.size < limit) {
                val type = c.getInt(5)
                val status = c.getInt(6)
                out += Message(
                    id = c.getLong(0),
                    kind = MessageKind.Sms,
                    threadId = c.getLong(1),
                    address = c.getString(2).orEmpty(),
                    body = c.getString(3).orEmpty(),
                    timestamp = c.getLong(4),
                    outgoing = type != Telephony.Sms.MESSAGE_TYPE_INBOX,
                    status = when (type) {
                        Telephony.Sms.MESSAGE_TYPE_INBOX -> MessageStatus.Received
                        Telephony.Sms.MESSAGE_TYPE_SENT -> when (status) {
                            Telephony.Sms.STATUS_COMPLETE -> MessageStatus.Delivered
                            Telephony.Sms.STATUS_FAILED -> MessageStatus.Failed
                            else -> MessageStatus.Sent
                        }
                        Telephony.Sms.MESSAGE_TYPE_DRAFT -> MessageStatus.Draft
                        Telephony.Sms.MESSAGE_TYPE_FAILED -> MessageStatus.Failed
                        else -> MessageStatus.Sending
                    },
                    read = c.getInt(7) == 1,
                    subject = c.getString(8)?.takeIf { it.isNotBlank() },
                )
            }
        }
        return out
    }

    private fun mms(selection: String, args: Array<String>, limit: Int): List<Message> {
        class Row(val id: Long, val thread: Long, val date: Long, val box: Int, val read: Boolean, val type: Int, val subject: String?, val size: Long, val st: Int)
        val rows = ArrayList<Row>()
        resolver.query(
            Telephony.Mms.CONTENT_URI,
            arrayOf(Telephony.Mms._ID, Telephony.Mms.THREAD_ID, Telephony.Mms.DATE, Telephony.Mms.MESSAGE_BOX, Telephony.Mms.READ,
                Telephony.Mms.MESSAGE_TYPE, Telephony.Mms.SUBJECT, Telephony.Mms.SUBJECT_CHARSET, Telephony.Mms.MESSAGE_SIZE, Telephony.Mms.STATUS),
            selection, args, "${Telephony.Mms.DATE} DESC",
        )?.use { c ->
            while (c.moveToNext() && rows.size < limit) {
                rows += Row(c.getLong(0), c.getLong(1), c.getLong(2) * 1000, c.getInt(3), c.getInt(4) == 1, c.getInt(5),
                    c.getString(6)?.let { decodeStored(it, c.getInt(7)) }?.takeIf { it.isNotBlank() }, c.getLong(8), if (c.isNull(9)) 0 else c.getInt(9))
            }
        }
        if (rows.isEmpty()) return emptyList()
        val parts = parts(rows.map { it.id })
        return rows.map { r ->
            val p = parts[r.id].orEmpty()
            val outgoing = r.box != Telephony.Mms.MESSAGE_BOX_INBOX
            Message(
                id = r.id,
                kind = MessageKind.Mms,
                threadId = r.thread,
                address = address(r.id, if (outgoing) MmsStore.ADDR_TO else MmsStore.ADDR_FROM),
                body = p.filter { it.first != null }.joinToString("\n") { it.first!! },
                timestamp = r.date,
                outgoing = outgoing,
                status = when {
                    r.type == 130 -> if (r.st == MmsStore.DOWNLOADING) MessageStatus.Downloading else MessageStatus.Downloadable
                    r.box == Telephony.Mms.MESSAGE_BOX_INBOX -> MessageStatus.Received
                    r.box == Telephony.Mms.MESSAGE_BOX_SENT -> if (r.st == 0x81) MessageStatus.Delivered else MessageStatus.Sent
                    r.box == Telephony.Mms.MESSAGE_BOX_DRAFTS -> MessageStatus.Draft
                    r.box == Telephony.Mms.MESSAGE_BOX_FAILED -> MessageStatus.Failed
                    else -> MessageStatus.Sending
                },
                read = r.read,
                attachments = p.mapNotNull { it.second },
                subject = r.subject,
                pendingSize = r.size.takeIf { r.type == 130 && it > 0 },
            )
        }
    }

    /** Text (first) or attachment (second) of each part, grouped by message id. */
    private fun parts(ids: List<Long>): Map<Long, List<Pair<String?, MessageAttachment?>>> {
        val out = HashMap<Long, MutableList<Pair<String?, MessageAttachment?>>>()
        ids.chunked(200).forEach { chunk ->
            resolver.query(
                Uri.parse("content://mms/part"),
                arrayOf(Telephony.Mms.Part._ID, Telephony.Mms.Part.MSG_ID, Telephony.Mms.Part.CONTENT_TYPE, Telephony.Mms.Part.TEXT,
                    Telephony.Mms.Part.NAME, Telephony.Mms.Part.FILENAME, Telephony.Mms.Part.CONTENT_LOCATION),
                "${Telephony.Mms.Part.MSG_ID} IN (${chunk.joinToString(",")})", null, "${Telephony.Mms.Part.SEQ} ASC",
            )?.use { c ->
                while (c.moveToNext()) {
                    val type = c.getString(2).orEmpty().lowercase()
                    if (type == "application/smil") continue
                    val list = out.getOrPut(c.getLong(1)) { ArrayList() }
                    if (type == "text/plain") {
                        c.getString(3)?.takeIf { it.isNotEmpty() }?.let { list += it to null }
                    } else {
                        val name = c.getString(5) ?: c.getString(4) ?: c.getString(6)
                        list += null to MessageAttachment("content://mms/part/${c.getLong(0)}", type, name)
                    }
                }
            }
        }
        return out
    }

    private fun address(messageId: Long, type: Int): String =
        resolver.query(Uri.parse("content://mms/$messageId/addr"), arrayOf(Telephony.Mms.Addr.ADDRESS), "${Telephony.Mms.Addr.TYPE} = $type", null, null)
            ?.use { c -> if (c.moveToFirst()) c.getString(0) else null }
            ?.takeIf { it != MmsStore.INSERT_ADDRESS }.orEmpty()

    /** Full-text search over SMS bodies and MMS text parts. */
    suspend fun search(query: String, limit: Int = 100): List<Message> = withContext(Dispatchers.IO) {
        val q = query.trim()
        if (q.length < 2) return@withContext emptyList()
        safeQuery(emptyList()) {
            val like = "%" + q.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_") + "%"
            val sms = sms("${Telephony.Sms.BODY} LIKE ? ESCAPE '\\'", arrayOf(like), limit)
            val mmsIds = HashSet<Long>()
            resolver.query(Uri.parse("content://mms/part"), arrayOf(Telephony.Mms.Part.MSG_ID), "${Telephony.Mms.Part.TEXT} LIKE ? ESCAPE '\\'", arrayOf(like), null)
                ?.use { c -> while (c.moveToNext() && mmsIds.size < limit) mmsIds += c.getLong(0) }
            val mms = if (mmsIds.isEmpty()) emptyList() else mms("${Telephony.Mms._ID} IN (${mmsIds.joinToString(",")})", emptyArray(), limit)
            (sms + mms).sortedByDescending { it.timestamp }.take(limit)
        }
    }

    suspend fun markRead(threadId: Long): Int = withContext(Dispatchers.IO) {
        safeQuery(0) {
            val values = ContentValues().apply { put("read", 1); put("seen", 1) }
            val sel = "thread_id = ? AND (read = 0 OR seen = 0)"
            resolver.update(Telephony.Sms.Inbox.CONTENT_URI, values, sel, arrayOf(threadId.toString())) +
                resolver.update(Telephony.Mms.Inbox.CONTENT_URI, values, sel, arrayOf(threadId.toString()))
        }
    }

    suspend fun deleteThreads(threadIds: Collection<Long>): Int = withContext(Dispatchers.IO) {
        safeQuery(0) { threadIds.sumOf { resolver.delete(ContentUris.withAppendedId(Telephony.Threads.CONTENT_URI, it), null, null) } }
    }

    suspend fun deleteMessage(kind: MessageKind, id: Long): Boolean = withContext(Dispatchers.IO) {
        safeQuery(false) {
            val base = if (kind == MessageKind.Sms) Telephony.Sms.CONTENT_URI else Telephony.Mms.CONTENT_URI
            resolver.delete(ContentUris.withAppendedId(base, id), null, null) > 0
        }
    }

    companion object {
        /** MMS subjects and snippets are stored as ISO-8859-1 strings of the raw bytes plus a charset. */
        fun decodeStored(text: String?, charset: Int): String {
            if (text.isNullOrEmpty()) return ""
            if (charset == 0) return text
            return WspCharsets.decode(text.toByteArray(Charsets.ISO_8859_1), charset)
        }

        fun encodeStored(text: String): String = String(text.toByteArray(Charsets.UTF_8), Charsets.ISO_8859_1)
    }
}
