package com.aura.feature.comms

import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.comms.ActiveCall
import com.aura.core.comms.CallAudio
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallRecord
import com.aura.core.comms.Contact
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.Conversation
import com.aura.core.comms.Message
import com.aura.core.comms.MessageAttachment
import com.aura.core.comms.OutgoingAttachment
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow

/** What Phone & Messages may do right now (permissions and default-app roles). */
data class CommsAccess(
    val contacts: Boolean = false,
    val callLog: Boolean = false,
    val phone: Boolean = false,
    val sms: Boolean = false,
    val defaultDialer: Boolean = false,
    val defaultSms: Boolean = false,
    /** Whether this device can place calls / send messages at all (tablets may not). */
    val telephony: Boolean = true,
)

enum class CommsNeed { Contacts, CallLog, Phone, Sms, DialerRole, SmsRole }

sealed interface SendResult {
    data class Queued(val threadId: Long?) : SendResult
    data class Rejected(val reason: SendFailure) : SendResult
}

enum class SendFailure { NoPermission, NoRecipients, Empty, TooLarge, MmsUnavailable, Failed }

/**
 * The platform side of Phone & Messages, implemented by the app over the system telephony
 * services and by fakes in tests. Every call, send and delete here follows a user action.
 */
interface CommsHost {
    val access: StateFlow<CommsAccess>
    fun request(need: CommsNeed)

    /** Emits when the call log, contacts or messages change. */
    fun changes(): Flow<Unit>

    suspend fun callLog(limit: Int = 500): List<CallRecord>
    suspend fun deleteCalls(ids: Collection<Long>): Int
    suspend fun markMissedSeen()

    suspend fun contacts(): List<Contact>
    suspend fun contact(id: Long): Contact?
    suspend fun saveContact(draft: ContactDraft): Long?
    suspend fun deleteContact(id: Long): Boolean
    suspend fun setStarred(id: Long, starred: Boolean): Boolean

    suspend fun conversations(): List<Conversation>
    suspend fun messages(threadId: Long, limit: Int = 200, before: Long? = null): List<Message>
    suspend fun markRead(threadId: Long)
    suspend fun deleteConversations(threadIds: Collection<Long>): Int
    suspend fun deleteMessage(message: Message): Boolean
    suspend fun searchMessages(query: String): List<Message>
    suspend fun send(recipients: List<String>, text: String, attachments: List<OutgoingAttachment>, subject: String?): SendResult

    /** The conversation thread for these recipients (created when needed). */
    suspend fun threadFor(recipients: List<String>): Long?
    fun downloadMms(message: Message): Boolean
    fun setVisibleThread(threadId: Long?)

    /** Places a call the user asked for; false when Aura may not (no permission, no telephony). */
    fun placeCall(number: String): Boolean
    fun voicemailNumber(): String?
    val canBlock: Boolean
    suspend fun blockedNumbers(): List<String>
    suspend fun block(number: String): Boolean
    suspend fun unblock(number: String): Boolean

    suspend fun photo(uri: String, sizePx: Int): ImageBitmap?
    fun openAttachment(attachment: MessageAttachment)
    fun email(address: String)
    fun shareContact(contact: Contact)

    val calls: StateFlow<List<ActiveCall>>
    val audio: StateFlow<CallAudio>
    fun callCommand(callId: String?, command: CallCommand)
}

val LocalCommsHost = staticCompositionLocalOf<CommsHost?> { null }
