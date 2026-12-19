package com.aura.app.env

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.ImageDecoder
import android.net.Uri
import android.provider.ContactsContract
import android.provider.Telephony
import android.util.Size
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.core.content.FileProvider
import com.aura.app.AuraGraph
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
import com.aura.core.system.capability.Capability
import com.aura.core.system.comms.CallHub
import com.aura.core.system.comms.CommsRouting
import com.aura.core.system.comms.CommsSystem
import com.aura.core.system.comms.MessageSender
import com.aura.feature.comms.CommsAccess
import com.aura.feature.comms.CommsHost
import com.aura.feature.comms.CommsNeed
import com.aura.feature.comms.SendFailure
import com.aura.feature.comms.SendResult
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.merge
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.withContext
import java.io.File

/**
 * Phone & Messages over Android: the call log, contacts and SMS/MMS providers through
 * [CommsSystem], calls through Telecom and [CallHub], and permission or role requests through
 * [request]. Every call, send and delete here is the result of a user action in the UI.
 */
class AndroidCommsHost(
    context: Context,
    private val graph: AuraGraph,
    scope: CoroutineScope,
    private val request: (Capability) -> Unit,
    private val launch: (Intent) -> Unit,
) : CommsHost {
    private val app = context.applicationContext
    private val sys = CommsSystem.get(app)
    private val telephony = app.packageManager.hasSystemFeature(PackageManager.FEATURE_TELEPHONY)

    override val access: StateFlow<CommsAccess> = graph.capabilities.state.map { caps ->
        fun ok(c: Capability) = caps[c]?.granted == true
        CommsAccess(
            contacts = ok(Capability.Contacts), callLog = ok(Capability.CallLog), phone = ok(Capability.Phone),
            sms = ok(Capability.Sms), defaultDialer = ok(Capability.DialerRole), defaultSms = ok(Capability.SmsRole), telephony = telephony,
        )
    }.stateIn(scope, SharingStarted.Eagerly, CommsAccess(telephony = telephony))

    override fun request(need: CommsNeed) = request(
        when (need) {
            CommsNeed.Contacts -> Capability.Contacts
            CommsNeed.CallLog -> Capability.CallLog
            CommsNeed.Phone -> Capability.Phone
            CommsNeed.Sms -> Capability.Sms
            CommsNeed.DialerRole -> Capability.DialerRole
            CommsNeed.SmsRole -> Capability.SmsRole
        },
    )

    override fun changes(): Flow<Unit> = merge(sys.callLog.changes(), sys.contacts.changes(), sys.messages.changes())

    override suspend fun callLog(limit: Int): List<CallRecord> = sys.callLog.recent(limit)
    override suspend fun deleteCalls(ids: Collection<Long>): Int = sys.callLog.delete(ids)
    override suspend fun markMissedSeen() { sys.callLog.markMissedSeen() }

    override suspend fun contacts(): List<Contact> = sys.contacts.all()
    override suspend fun contact(id: Long): Contact? = sys.contacts.get(id)
    override suspend fun saveContact(draft: ContactDraft): Long? = sys.contacts.save(draft)
    override suspend fun deleteContact(id: Long): Boolean = sys.contacts.delete(id)
    override suspend fun setStarred(id: Long, starred: Boolean): Boolean = sys.contacts.setStarred(id, starred)

    override suspend fun conversations(): List<Conversation> = sys.messages.conversations()
    override suspend fun messages(threadId: Long, limit: Int, before: Long?): List<Message> = sys.messages.messages(threadId, limit, before)
    override suspend fun markRead(threadId: Long) {
        sys.messages.markRead(threadId)
        sys.notifier.cancel(threadId)
    }
    override suspend fun deleteConversations(threadIds: Collection<Long>): Int = sys.messages.deleteThreads(threadIds)
    override suspend fun deleteMessage(message: Message): Boolean = sys.messages.deleteMessage(message.kind, message.id)
    override suspend fun searchMessages(query: String): List<Message> = sys.messages.search(query)

    override suspend fun send(recipients: List<String>, text: String, attachments: List<OutgoingAttachment>, subject: String?): SendResult =
        when (val r = sys.sender.send(recipients, text, attachments, subject)) {
            is MessageSender.Outcome.Queued -> SendResult.Queued(r.threadId)
            is MessageSender.Outcome.Rejected -> SendResult.Rejected(
                when (r.reason) {
                    MessageSender.Reason.NoPermission -> SendFailure.NoPermission
                    MessageSender.Reason.NoRecipients -> SendFailure.NoRecipients
                    MessageSender.Reason.Empty -> SendFailure.Empty
                    MessageSender.Reason.TooLarge -> SendFailure.TooLarge
                    MessageSender.Reason.MmsUnavailable -> SendFailure.MmsUnavailable
                    MessageSender.Reason.Failed -> SendFailure.Failed
                },
            )
        }

    override suspend fun threadFor(recipients: List<String>): Long? = withContext(Dispatchers.IO) {
        runCatching { Telephony.Threads.getOrCreateThreadId(app, recipients.toSet()) }.getOrNull()
    }

    override fun downloadMms(message: Message): Boolean = sys.receiver.download(Uri.parse("content://mms/${message.id}"))

    override fun setVisibleThread(threadId: Long?) {
        CommsRouting.visibleThread = threadId
        threadId?.let(sys.notifier::cancel)
    }

    override fun placeCall(number: String): Boolean {
        if (!telephony) return false
        if (graph.capabilities.info(Capability.Phone).granted.not()) {
            // Ask for the permission; the user presses call again once it is granted.
            request(Capability.Phone)
            return false
        }
        return sys.phone.placeCall(number)
    }

    override fun voicemailNumber(): String? = sys.phone.voicemailNumber()
    override val canBlock: Boolean get() = sys.phone.canBlock()
    override suspend fun blockedNumbers(): List<String> = sys.phone.blocked()
    override suspend fun block(number: String): Boolean = sys.phone.block(number)
    override suspend fun unblock(number: String): Boolean = sys.phone.unblock(number)

    /** Contact photos and MMS images, decoded straight to the size shown. */
    override suspend fun photo(uri: String, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        runCatching {
            val source = ImageDecoder.createSource(app.contentResolver, Uri.parse(uri))
            ImageDecoder.decodeBitmap(source) { decoder, info, _ ->
                val w = info.size.width
                val h = info.size.height
                val scale = minOf(1f, sizePx.toFloat() / maxOf(w, h))
                decoder.setTargetSize(maxOf(1, (w * scale).toInt()), maxOf(1, (h * scale).toInt()))
                decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
            }.asImageBitmap()
        }.getOrNull()
    }

    /**
     * Opens an attachment in the app the user picks. MMS parts live in the telephony provider,
     * which other apps cannot read, so they are copied to Aura's share cache first.
     */
    override fun openAttachment(attachment: MessageAttachment) {
        val uri = Uri.parse(attachment.uri)
        val shared = if (uri.authority == "mms") copyToShare(uri, attachment.name ?: "attachment") ?: return else uri
        val intent = Intent(Intent.ACTION_VIEW).setDataAndType(shared, attachment.mime).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        launchChooser(intent)
    }

    private fun copyToShare(uri: Uri, name: String): Uri? = runCatching {
        val dir = File(app.cacheDir, "shared").apply { mkdirs() }
        val safe = name.replace(Regex("[^A-Za-z0-9._-]"), "_").take(80).ifEmpty { "attachment" }
        val file = File(dir, safe)
        app.contentResolver.openInputStream(uri)!!.use { input -> file.outputStream().use { input.copyTo(it) } }
        FileProvider.getUriForFile(app, "${app.packageName}.files", file)
    }.getOrNull()

    override fun email(address: String) = launchChooser(Intent(Intent.ACTION_SENDTO, Uri.fromParts("mailto", address, null)))

    override fun shareContact(contact: Contact) {
        val vcard = Uri.withAppendedPath(ContactsContract.Contacts.CONTENT_VCARD_URI, contact.lookupKey)
        val send = Intent(Intent.ACTION_SEND).setType(ContactsContract.Contacts.CONTENT_VCARD_TYPE)
            .putExtra(Intent.EXTRA_STREAM, vcard).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        launch(Intent.createChooser(send, contact.name))
    }

    private fun launchChooser(intent: Intent) {
        try {
            launch(intent)
        } catch (_: ActivityNotFoundException) {
        }
    }

    override val calls: StateFlow<List<ActiveCall>> get() = CallHub.calls
    override val audio: StateFlow<CallAudio> get() = CallHub.audio
    override fun callCommand(callId: String?, command: CallCommand) = CallHub.command(callId, command)
}
