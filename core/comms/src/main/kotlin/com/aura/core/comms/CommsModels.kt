package com.aura.core.comms

/** How a call-log entry came about (CallLog.Calls.TYPE, collapsed to what the UI distinguishes). */
enum class CallDirection { Incoming, Outgoing, Missed, Rejected, Blocked, Voicemail }

data class CallRecord(
    val id: Long,
    val number: String,
    /** The cached contact name the call log stored, or the live contact name when known. */
    val name: String? = null,
    val contactId: Long? = null,
    val photoUri: String? = null,
    val direction: CallDirection,
    /** Epoch milliseconds. */
    val timestamp: Long,
    val durationSec: Long = 0,
    /** Missed calls the user has not looked at yet. */
    val isNew: Boolean = false,
    /** The contact's kind for this number (Mobile, Work …), when the call log cached it. */
    val numberKind: PhoneKind? = null,
    /** A custom label the contact gave this number. */
    val numberLabel: String? = null,
    val video: Boolean = false,
    /** Phone-account (SIM) label when the device has more than one. */
    val account: String? = null,
    /** Geocoded location for unknown numbers, when the call log has one. */
    val location: String? = null,
) {
    val displayName: String get() = name?.takeIf { it.isNotBlank() } ?: number.ifBlank { "" }
    val isPrivate: Boolean get() = number.isBlank() || number.startsWith("-")
}

enum class PhoneKind { Mobile, Home, Work, Main, Other }

data class ContactPhone(
    val number: String,
    val kind: PhoneKind = PhoneKind.Mobile,
    val label: String? = null,
    val primary: Boolean = false,
)

data class ContactEmail(val address: String, val label: String? = null)

/** A contact as lists and search need it (one row per aggregate contact). */
data class Contact(
    val id: Long,
    val lookupKey: String,
    val name: String,
    val photoUri: String? = null,
    val starred: Boolean = false,
    val phones: List<ContactPhone> = emptyList(),
    val emails: List<ContactEmail> = emptyList(),
    val organization: String? = null,
    val note: String? = null,
    /** True when the contact lives only in read-only accounts (it can be viewed, not edited here). */
    val readOnly: Boolean = false,
) {
    val primaryPhone: ContactPhone? get() = phones.firstOrNull { it.primary } ?: phones.firstOrNull()

    /** First letter for the index rail; digits and symbols share "#". */
    val indexLetter: String
        get() {
            val ch = name.trimStart().firstOrNull() ?: return "#"
            return if (ch.isLetter()) ch.uppercaseChar().toString() else "#"
        }
}

/** What the contact editor saves. [id] null creates a new contact. */
data class ContactDraft(
    val id: Long? = null,
    val name: String = "",
    val phones: List<ContactPhone> = listOf(ContactPhone("")),
    val emails: List<ContactEmail> = emptyList(),
    val organization: String = "",
    val note: String = "",
    val starred: Boolean = false,
) {
    val cleanPhones: List<ContactPhone> get() = phones.filter { PhoneNumbers.normalize(it.number).isNotEmpty() }
    val cleanEmails: List<ContactEmail> get() = emails.filter { it.address.isNotBlank() }
    val isValid: Boolean get() = name.isNotBlank() || cleanPhones.isNotEmpty() || cleanEmails.isNotEmpty()

    companion object {
        fun from(contact: Contact) = ContactDraft(
            id = contact.id,
            name = contact.name,
            phones = contact.phones.ifEmpty { listOf(ContactPhone("")) },
            emails = contact.emails,
            organization = contact.organization.orEmpty(),
            note = contact.note.orEmpty(),
            starred = contact.starred,
        )
    }
}

data class Conversation(
    val threadId: Long,
    val recipients: List<String>,
    val snippet: String,
    /** Epoch milliseconds of the newest message. */
    val timestamp: Long,
    val unreadCount: Int = 0,
    val messageCount: Int = 0,
    val hasAttachment: Boolean = false,
    val error: Boolean = false,
    /** Resolved contact names, parallel to [recipients] (null where unknown). */
    val names: List<String?> = emptyList(),
    val photoUri: String? = null,
) {
    val isGroup: Boolean get() = recipients.size > 1
    fun title(): String = recipients.indices.joinToString(", ") { i -> names.getOrNull(i) ?: recipients[i] }
}

enum class MessageKind { Sms, Mms }

enum class MessageStatus {
    Received,
    /** Queued or being sent. */
    Sending,
    Sent,
    Delivered,
    Failed,
    Draft,
    /** An MMS that was announced but not downloaded yet. */
    Downloadable,
    Downloading,
}

data class MessageAttachment(
    /** content:// URI the platform can open. */
    val uri: String,
    val mime: String,
    val name: String? = null,
    val size: Long? = null,
) {
    val isImage: Boolean get() = mime.startsWith("image/")
    val isVideo: Boolean get() = mime.startsWith("video/")
    val isAudio: Boolean get() = mime.startsWith("audio/")
    val isContactCard: Boolean get() = mime.equals("text/x-vcard", true) || mime.equals("text/vcard", true)
}

data class Message(
    val id: Long,
    val kind: MessageKind,
    val threadId: Long,
    /** The other party (sender for incoming, first recipient for outgoing). */
    val address: String,
    val body: String,
    /** Epoch milliseconds. */
    val timestamp: Long,
    val outgoing: Boolean,
    val status: MessageStatus,
    val read: Boolean = true,
    val attachments: List<MessageAttachment> = emptyList(),
    val subject: String? = null,
    /** Size in bytes of an MMS that is waiting to be downloaded. */
    val pendingSize: Long? = null,
)

/** An attachment chosen for a new message, before it is encoded. */
data class OutgoingAttachment(
    val uri: String,
    val mime: String,
    val name: String? = null,
    val size: Long? = null,
)

enum class CallState { Ringing, Dialing, Connecting, Active, Holding, Disconnecting, Disconnected }

enum class AudioRoute { Earpiece, Speaker, Bluetooth, Wired, Streaming }

data class ActiveCall(
    val id: String,
    val number: String?,
    val name: String? = null,
    val photoUri: String? = null,
    val state: CallState,
    /** Epoch milliseconds when the call connected; null until then. */
    val connectedAt: Long? = null,
    val canHold: Boolean = false,
    val canMute: Boolean = true,
    val canMerge: Boolean = false,
    val canSwap: Boolean = false,
    val isConference: Boolean = false,
    val video: Boolean = false,
    /** Why the call ended, when it has. */
    val disconnectReason: String? = null,
    val account: String? = null,
) {
    val label: String get() = name ?: number.orEmpty()
}

data class CallAudio(
    val muted: Boolean = false,
    val route: AudioRoute = AudioRoute.Earpiece,
    val routes: Set<AudioRoute> = setOf(AudioRoute.Earpiece, AudioRoute.Speaker),
)

/** What the in-call screen can ask the phone to do. */
sealed interface CallCommand {
    data object Answer : CallCommand
    data object Reject : CallCommand
    data class RejectWithMessage(val text: String) : CallCommand
    data object Hangup : CallCommand
    data class Hold(val on: Boolean) : CallCommand
    data class Mute(val on: Boolean) : CallCommand
    data class Route(val route: AudioRoute) : CallCommand
    data class Dtmf(val digit: Char) : CallCommand
    data object Merge : CallCommand
    data object Swap : CallCommand
}
