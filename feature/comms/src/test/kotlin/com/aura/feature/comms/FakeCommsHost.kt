package com.aura.feature.comms

import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.core.comms.ActiveCall
import com.aura.core.comms.CallAudio
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallDirection
import com.aura.core.comms.CallRecord
import com.aura.core.comms.Contact
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactEmail
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.Conversation
import com.aura.core.comms.Message
import com.aura.core.comms.MessageAttachment
import com.aura.core.comms.MessageKind
import com.aura.core.comms.MessageStatus
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.comms.PhoneKind
import com.aura.core.comms.PhoneNumbers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow

/**
 * An in-memory phone: contacts, a call log and SMS threads, with every call, send, delete and
 * block recorded so tests can check that they happened only when the user asked.
 */
class FakeCommsHost(
    full: Boolean = true,
    private val drawPhotos: Boolean = false,
    now: Long = System.currentTimeMillis(),
) : CommsHost {
    private val min = 60_000L
    private val hour = 60 * min
    private val day = 24 * hour

    val accessState = MutableStateFlow(
        if (full) CommsAccess(contacts = true, callLog = true, phone = true, sms = true, defaultDialer = true, defaultSms = true)
        else CommsAccess(),
    )
    override val access: StateFlow<CommsAccess> get() = accessState
    val requests = mutableListOf<CommsNeed>()
    override fun request(need: CommsNeed) { requests += need }

    val changeEvents = MutableSharedFlow<Unit>(extraBufferCapacity = 4)
    override fun changes(): Flow<Unit> = changeEvents

    val contactList = mutableListOf(
        Contact(1, "k1", "Amira Haddad", photoUri = "photo://1", starred = true, phones = listOf(ContactPhone("+971501234567", PhoneKind.Mobile, primary = true), ContactPhone("+97142223333", PhoneKind.Work)), emails = listOf(ContactEmail("amira@example.com")), organization = "Studio Lumen"),
        Contact(2, "k2", "Ben Carter", starred = true, phones = listOf(ContactPhone("+14155550123", PhoneKind.Mobile))),
        Contact(3, "k3", "Chloé Martin", photoUri = "photo://3", phones = listOf(ContactPhone("+33612345678", PhoneKind.Home))),
        Contact(4, "k4", "Daniel Kim", starred = true, phones = listOf(ContactPhone("+821012345678", PhoneKind.Mobile)), note = "Climbing on Thursdays"),
        Contact(5, "k5", "Emma Rossi", phones = listOf(ContactPhone("+393331234567", PhoneKind.Mobile))),
        Contact(6, "k6", "سارة العلي", photoUri = "photo://6", starred = true, phones = listOf(ContactPhone("+966551234567", PhoneKind.Mobile))),
        Contact(7, "k7", "Yusuf Demir", phones = listOf(ContactPhone("+905321234567", PhoneKind.Work))),
    )
    val callList = mutableListOf(
        CallRecord(101, "+971501234567", "Amira Haddad", 1, direction = CallDirection.Incoming, timestamp = now - 25 * min, durationSec = 312),
        CallRecord(102, "+14155550123", "Ben Carter", 2, direction = CallDirection.Missed, timestamp = now - 2 * hour, isNew = true),
        CallRecord(103, "+14155550123", "Ben Carter", 2, direction = CallDirection.Missed, timestamp = now - 2 * hour - 5 * min, isNew = true),
        CallRecord(104, "+18005550199", direction = CallDirection.Outgoing, timestamp = now - 5 * hour, durationSec = 64, location = "United States"),
        CallRecord(105, "+966551234567", "سارة العلي", 6, direction = CallDirection.Outgoing, timestamp = now - day - 2 * hour, durationSec = 1260),
        CallRecord(106, "", direction = CallDirection.Incoming, timestamp = now - day - 6 * hour, durationSec = 20),
        CallRecord(107, "+33612345678", "Chloé Martin", 3, direction = CallDirection.Rejected, timestamp = now - 3 * day),
        CallRecord(108, "+821012345678", "Daniel Kim", 4, direction = CallDirection.Incoming, timestamp = now - 9 * day, durationSec = 95, video = true),
    )
    private var nextMessageId = 500L
    private var nextThread = 40L
    val threads = linkedMapOf(
        10L to mutableListOf(
            Message(1, MessageKind.Sms, 10, "+971501234567", "Are we still on for the gallery opening tonight?", now - 3 * hour, outgoing = false, status = MessageStatus.Received),
            Message(2, MessageKind.Sms, 10, "+971501234567", "Yes! I'll pick you up at 7.", now - 3 * hour + 4 * min, outgoing = true, status = MessageStatus.Delivered),
            Message(3, MessageKind.Mms, 10, "+971501234567", "The installation is glowing ✨", now - 40 * min, outgoing = false, status = MessageStatus.Received, read = false,
                attachments = listOf(MessageAttachment("photo://gallery", "image/jpeg", "gallery.jpg", 420_000))),
        ),
        11L to mutableListOf(
            Message(4, MessageKind.Sms, 11, "+14155550123", "Call me when you land", now - day, outgoing = false, status = MessageStatus.Received),
            Message(5, MessageKind.Sms, 11, "+14155550123", "Boarding now, see you soon", now - day + 30 * min, outgoing = true, status = MessageStatus.Failed),
        ),
        12L to mutableListOf(
            Message(6, MessageKind.Sms, 12, "AURA-BANK", "Your verification code is 482913. It expires in 10 minutes.", now - 2 * day, outgoing = false, status = MessageStatus.Received),
        ),
        13L to mutableListOf(
            Message(7, MessageKind.Mms, 13, "+966551234567", "", now - 4 * day, outgoing = false, status = MessageStatus.Downloadable, pendingSize = 812_000),
        ),
    )
    private val threadRecipients = mutableMapOf(10L to listOf("+971501234567"), 11L to listOf("+14155550123"), 12L to listOf("AURA-BANK"), 13L to listOf("+966551234567"))

    val placedCalls = mutableListOf<String>()
    var callAllowed = true
    val sent = mutableListOf<Triple<List<String>, String, List<OutgoingAttachment>>>()
    var sendResult: SendResult? = null
    val deletedCalls = mutableListOf<Long>()
    val deletedThreads = mutableListOf<Long>()
    val deletedMessages = mutableListOf<Long>()
    val blockedList = mutableListOf<String>()
    val markedRead = mutableListOf<Long>()
    val downloads = mutableListOf<Long>()
    val opened = mutableListOf<String>()
    var shownThread: Long? = null
    var missedSeen = 0
    val commands = mutableListOf<Pair<String?, CallCommand>>()

    override suspend fun callLog(limit: Int): List<CallRecord> = callList.sortedByDescending { it.timestamp }.take(limit)
    override suspend fun deleteCalls(ids: Collection<Long>): Int {
        deletedCalls += ids
        val n = callList.count { it.id in ids }
        callList.removeAll { it.id in ids }
        return n
    }
    override suspend fun markMissedSeen() {
        missedSeen++
        callList.replaceAll { it.copy(isNew = false) }
    }

    override suspend fun contacts(): List<Contact> = contactList.sortedBy { it.name.lowercase() }
    override suspend fun contact(id: Long): Contact? = contactList.firstOrNull { it.id == id }
    override suspend fun saveContact(draft: ContactDraft): Long? {
        if (!draft.isValid) return null
        val id = draft.id ?: ((contactList.maxOfOrNull { it.id } ?: 0) + 1)
        val contact = Contact(
            id, "k$id", draft.name.trim(), starred = draft.starred, phones = draft.cleanPhones, emails = draft.cleanEmails,
            organization = draft.organization.ifBlank { null }, note = draft.note.ifBlank { null },
        )
        contactList.removeAll { it.id == id }
        contactList += contact
        return id
    }
    override suspend fun deleteContact(id: Long): Boolean = contactList.removeAll { it.id == id }
    override suspend fun setStarred(id: Long, starred: Boolean): Boolean {
        val i = contactList.indexOfFirst { it.id == id }
        if (i < 0) return false
        contactList[i] = contactList[i].copy(starred = starred)
        return true
    }

    override suspend fun conversations(): List<Conversation> = threads.map { (id, list) ->
        val last = list.maxBy { it.timestamp }
        val recipients = threadRecipients[id].orEmpty()
        Conversation(
            id, recipients, last.body, last.timestamp, unreadCount = list.count { !it.read && !it.outgoing }, messageCount = list.size,
            hasAttachment = list.any { it.attachments.isNotEmpty() || it.kind == MessageKind.Mms }, error = list.any { it.status == MessageStatus.Failed },
        )
    }.sortedByDescending { it.timestamp }

    override suspend fun messages(threadId: Long, limit: Int, before: Long?): List<Message> =
        threads[threadId].orEmpty().filter { before == null || it.timestamp < before }.sortedBy { it.timestamp }.takeLast(limit)

    override suspend fun markRead(threadId: Long) {
        markedRead += threadId
        threads[threadId]?.replaceAll { it.copy(read = true) }
    }
    override suspend fun deleteConversations(threadIds: Collection<Long>): Int {
        deletedThreads += threadIds
        return threadIds.count { threads.remove(it) != null }
    }
    override suspend fun deleteMessage(message: Message): Boolean {
        deletedMessages += message.id
        return threads[message.threadId]?.removeAll { it.id == message.id } == true
    }
    override suspend fun searchMessages(query: String): List<Message> =
        threads.values.flatten().filter { it.body.contains(query, ignoreCase = true) }.sortedByDescending { it.timestamp }

    override suspend fun send(recipients: List<String>, text: String, attachments: List<OutgoingAttachment>, subject: String?): SendResult {
        sendResult?.let { return it }
        sent += Triple(recipients, text, attachments)
        val id = threadFor(recipients) ?: return SendResult.Rejected(SendFailure.Failed)
        threads.getOrPut(id) { mutableListOf() } += Message(
            nextMessageId++, if (attachments.isEmpty()) MessageKind.Sms else MessageKind.Mms, id, recipients.first(), text,
            System.currentTimeMillis(), outgoing = true, status = MessageStatus.Sending,
            attachments = attachments.map { MessageAttachment(it.uri, it.mime, it.name, it.size) },
        )
        return SendResult.Queued(id)
    }

    override suspend fun threadFor(recipients: List<String>): Long? {
        threadRecipients.entries.firstOrNull { (_, r) -> r.size == recipients.size && r.all { a -> recipients.any { PhoneNumbers.same(a, it) || a == it } } }?.let { return it.key }
        val id = nextThread++
        threadRecipients[id] = recipients
        return id
    }

    override fun downloadMms(message: Message): Boolean { downloads += message.id; return true }
    override fun setVisibleThread(threadId: Long?) { shownThread = threadId }

    override fun placeCall(number: String): Boolean {
        if (!callAllowed) return false
        placedCalls += number
        return true
    }
    override fun voicemailNumber(): String? = "+971500000123"
    override val canBlock: Boolean = true
    override suspend fun blockedNumbers(): List<String> = blockedList.toList()
    override suspend fun block(number: String): Boolean { blockedList += number; return true }
    override suspend fun unblock(number: String): Boolean = blockedList.removeAll { PhoneNumbers.same(it, number) }

    override suspend fun photo(uri: String, sizePx: Int): ImageBitmap? = if (drawPhotos) portrait(uri.hashCode(), sizePx) else null
    override fun openAttachment(attachment: MessageAttachment) { opened += attachment.uri }
    override fun email(address: String) { opened += "mailto:$address" }
    override fun shareContact(contact: Contact) { opened += "share:${contact.id}" }

    val callsState = MutableStateFlow<List<ActiveCall>>(emptyList())
    val audioState = MutableStateFlow(CallAudio())
    override val calls: StateFlow<List<ActiveCall>> get() = callsState
    override val audio: StateFlow<CallAudio> get() = audioState
    override fun callCommand(callId: String?, command: CallCommand) { commands += callId to command }

    /** A stand-in portrait: a soft gradient with a head-and-shoulders silhouette, per seed. */
    private fun portrait(seed: Int, size: Int): ImageBitmap {
        val bmp = android.graphics.Bitmap.createBitmap(size, size, android.graphics.Bitmap.Config.ARGB_8888)
        val canvas = android.graphics.Canvas(bmp)
        val h1 = ((seed ushr 3) and 0x7fffffff) % 360f
        val c1 = android.graphics.Color.HSVToColor(floatArrayOf(h1, 0.45f, 0.95f))
        val c2 = android.graphics.Color.HSVToColor(floatArrayOf((h1 + 60f) % 360f, 0.6f, 0.6f))
        val paint = android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply { shader = android.graphics.LinearGradient(0f, 0f, size.toFloat(), size.toFloat(), c1, c2, android.graphics.Shader.TileMode.CLAMP) }
        canvas.drawRect(0f, 0f, size.toFloat(), size.toFloat(), paint)
        val fg = android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply { color = android.graphics.Color.argb(200, 255, 248, 240) }
        canvas.drawCircle(size * 0.5f, size * 0.4f, size * 0.18f, fg)
        canvas.drawOval(size * 0.2f, size * 0.64f, size * 0.8f, size * 1.1f, fg)
        return bmp.asImageBitmap()
    }
}
