package com.aura.core.system.comms

import android.Manifest
import android.app.Activity
import android.app.PendingIntent
import android.content.ContentValues
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.Telephony
import android.telephony.SmsManager
import android.telephony.SmsMessage
import androidx.core.content.FileProvider
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.comms.mms.MmsCodec
import com.aura.core.comms.mms.MmsPart
import com.aura.core.comms.mms.MmsPdu
import com.aura.core.comms.mms.MmsResponse
import com.aura.core.comms.mms.MmsType
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File

/**
 * Sends SMS and MMS the user wrote and confirmed (the send button, or a reply typed into a
 * notification). Nothing here sends on its own. As the default messaging app Aura records the
 * message in the system store and follows it through sent and delivered; otherwise Android
 * records it.
 */
class MessageSender internal constructor(private val sys: CommsSystem) {
    private val app = sys.app

    sealed interface Outcome {
        data class Queued(val threadId: Long?) : Outcome
        data class Rejected(val reason: Reason) : Outcome
    }

    enum class Reason { NoPermission, NoRecipients, Empty, TooLarge, MmsUnavailable, Failed }

    private fun manager(subId: Int?): SmsManager {
        val base = app.getSystemService(SmsManager::class.java)
        return if (subId != null && subId >= 0) base.createForSubscriptionId(subId) else base
    }

    suspend fun send(recipients: List<String>, text: String, attachments: List<OutgoingAttachment> = emptyList(), subject: String? = null, subId: Int? = null): Outcome =
        withContext(Dispatchers.IO) {
            val to = recipients.map { it.trim() }.filter { it.isNotEmpty() }.distinct()
            if (to.isEmpty()) return@withContext Outcome.Rejected(Reason.NoRecipients)
            if (text.isBlank() && attachments.isEmpty()) return@withContext Outcome.Rejected(Reason.Empty)
            if (app.checkSelfPermission(Manifest.permission.SEND_SMS) != PackageManager.PERMISSION_GRANTED) return@withContext Outcome.Rejected(Reason.NoPermission)
            val sms = manager(subId)
            val config = runCatching { sms.carrierConfigValues }.getOrNull()
            val groupMms = config?.getBoolean(SmsManager.MMS_CONFIG_GROUP_MMS_ENABLED, true) ?: true
            val needsMms = attachments.isNotEmpty() || !subject.isNullOrBlank() || to.any { it.contains('@') } || (to.size > 1 && groupMms)
            try {
                when {
                    needsMms -> sendMms(sms, to, text, attachments, subject, subId)
                    to.size == 1 -> sendSms(sms, to.single(), text, subId)
                    else -> to.map { sendSms(sms, it, text, subId) }.firstOrNull { it is Outcome.Rejected } ?: Outcome.Queued(null)
                }
            } catch (e: SecurityException) {
                Outcome.Rejected(Reason.NoPermission)
            } catch (e: Exception) {
                Outcome.Rejected(Reason.Failed)
            }
        }

    private fun sendSms(sms: SmsManager, address: String, text: String, subId: Int?): Outcome {
        val parts = sms.divideMessage(text)
        val delivery = sys.settings.deliveryReports
        var uri: Uri? = null
        var thread: Long? = null
        if (sys.messages.isDefaultApp) {
            thread = Telephony.Threads.getOrCreateThreadId(app, address)
            uri = app.contentResolver.insert(Telephony.Sms.Outbox.CONTENT_URI, ContentValues().apply {
                put(Telephony.Sms.ADDRESS, address)
                put(Telephony.Sms.BODY, text)
                put(Telephony.Sms.DATE, System.currentTimeMillis())
                put(Telephony.Sms.READ, 1)
                put(Telephony.Sms.SEEN, 1)
                put(Telephony.Sms.TYPE, Telephony.Sms.MESSAGE_TYPE_OUTBOX)
                put(Telephony.Sms.STATUS, if (delivery) Telephony.Sms.STATUS_PENDING else Telephony.Sms.STATUS_NONE)
                put(Telephony.Sms.THREAD_ID, thread)
                subId?.let { put(Telephony.Sms.SUBSCRIPTION_ID, it) }
            })
        }
        val key = uri ?: Uri.parse("aura-sms://${System.nanoTime()}")
        val sent = ArrayList<PendingIntent>()
        val delivered = ArrayList<PendingIntent>()
        parts.indices.forEach { i ->
            sent += status(ACTION_SMS_SENT, key, i, parts.size, thread)
            if (delivery) delivered += status(ACTION_SMS_DELIVERED, key, i, parts.size, thread)
        }
        try {
            if (parts.size <= 1) sms.sendTextMessage(address, null, text, sent.first(), delivered.firstOrNull())
            else sms.sendMultipartTextMessage(address, null, parts, sent, if (delivery) delivered else null)
        } catch (e: Exception) {
            uri?.let { markSms(it, Telephony.Sms.MESSAGE_TYPE_FAILED) }
            throw e
        }
        return Outcome.Queued(thread)
    }

    private fun status(action: String, uri: Uri, part: Int, count: Int, thread: Long?): PendingIntent {
        val intent = Intent(app, MessageStatusReceiver::class.java)
            .setAction(action)
            .setData(uri.buildUpon().appendQueryParameter("part", part.toString()).build())
            .putExtra(EXTRA_PART, part)
            .putExtra(EXTRA_COUNT, count)
            .putExtra(EXTRA_THREAD, thread ?: -1L)
        return PendingIntent.getBroadcast(app, 0, intent, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    }

    private fun sendMms(sms: SmsManager, to: List<String>, text: String, attachments: List<OutgoingAttachment>, subject: String?, subId: Int?): Outcome {
        val config = runCatching { sms.carrierConfigValues }.getOrNull()
        if (config?.getBoolean(SmsManager.MMS_CONFIG_MMS_ENABLED, true) == false) return Outcome.Rejected(Reason.MmsUnavailable)
        val maxSize = config?.getInt(SmsManager.MMS_CONFIG_MAX_MESSAGE_SIZE, DEFAULT_MAX_SIZE)?.takeIf { it > 0 } ?: DEFAULT_MAX_SIZE
        val maxWidth = config?.getInt(SmsManager.MMS_CONFIG_MAX_IMAGE_WIDTH, 1280)?.takeIf { it > 0 } ?: 1280
        val maxHeight = config?.getInt(SmsManager.MMS_CONFIG_MAX_IMAGE_HEIGHT, 1280)?.takeIf { it > 0 } ?: 1280
        val parts = ArrayList<MmsPart>()
        if (text.isNotBlank()) parts += MmsPart.text(text)
        val budget = (maxSize * 0.92).toInt() - text.toByteArray().size - 3_000
        val media = MmsMedia.prepare(app, attachments, budget, maxWidth, maxHeight) ?: return Outcome.Rejected(Reason.TooLarge)
        parts += media
        val pdu = MmsPdu.sendRequest(to, parts, subject, deliveryReport = sys.settings.deliveryReports, dateSeconds = System.currentTimeMillis() / 1000)
        val bytes = MmsCodec.encode(pdu)
        if (bytes.size > maxSize) return Outcome.Rejected(Reason.TooLarge)
        val stored = if (sys.messages.isDefaultApp) sys.mms.insertOutgoing(pdu, to, subId ?: -1) else null
        val file = pduFile("send")
        file.writeBytes(bytes)
        val intent = Intent(app, MessageStatusReceiver::class.java)
            .setAction(ACTION_MMS_SENT)
            .setData(stored?.first ?: Uri.parse("aura-mms://send/${file.name}"))
            .putExtra(EXTRA_FILE, file.absolutePath)
            .putExtra(EXTRA_THREAD, stored?.second ?: -1L)
        val pi = PendingIntent.getBroadcast(app, 0, intent, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        try {
            sms.sendMultimediaMessage(app, contentUri(file), null, null, pi)
        } catch (e: Exception) {
            file.delete()
            stored?.let { sys.mms.markSent(it.first, ok = false, messageId = null, responseStatus = null) }
            throw e
        }
        return Outcome.Queued(stored?.second)
    }

    internal fun pduFile(prefix: String): File = File(File(app.cacheDir, "mms").apply { mkdirs() }, "$prefix-${System.nanoTime()}.pdu")

    internal fun contentUri(file: File): Uri = FileProvider.getUriForFile(app, "${app.packageName}.files", file)

    internal fun sendRaw(pdu: MmsPdu, subId: Int) {
        val file = pduFile("resp")
        file.writeBytes(MmsCodec.encode(pdu))
        val intent = Intent(app, MessageStatusReceiver::class.java)
            .setAction(ACTION_MMS_RESPONSE_SENT)
            .setData(Uri.parse("aura-mms://resp/${file.name}"))
            .putExtra(EXTRA_FILE, file.absolutePath)
        val pi = PendingIntent.getBroadcast(app, 0, intent, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        runCatching { manager(subId).sendMultimediaMessage(app, contentUri(file), null, null, pi) }.onFailure { file.delete() }
    }

    // --- Results reported back by the platform -------------------------------------------------

    internal fun onSmsSent(intent: Intent, resultCode: Int) {
        val uri = baseUri(intent) ?: return
        val part = intent.getIntExtra(EXTRA_PART, 0)
        val count = intent.getIntExtra(EXTRA_COUNT, 1)
        if (resultCode != Activity.RESULT_OK) {
            markSms(uri, Telephony.Sms.MESSAGE_TYPE_FAILED, error = resultCode)
            sys.notifier.sendFailed(intent.getLongExtra(EXTRA_THREAD, -1))
        } else if (part == count - 1) {
            markSms(uri, Telephony.Sms.MESSAGE_TYPE_SENT)
        }
    }

    internal fun onSmsDelivered(intent: Intent) {
        val uri = baseUri(intent) ?: return
        val pdu = intent.getByteArrayExtra("pdu") ?: return
        val format = intent.getStringExtra("format") ?: SmsMessage.FORMAT_3GPP
        val message = runCatching { SmsMessage.createFromPdu(pdu, format) }.getOrNull() ?: return
        val raw = message.status
        val status = if (format == SmsMessage.FORMAT_3GPP2) {
            when ((raw shr 24) and 0x03) {
                0 -> Telephony.Sms.STATUS_COMPLETE
                2 -> Telephony.Sms.STATUS_PENDING
                else -> Telephony.Sms.STATUS_FAILED
            }
        } else {
            when {
                raw < 0x20 -> Telephony.Sms.STATUS_COMPLETE
                raw < 0x40 -> Telephony.Sms.STATUS_PENDING
                else -> Telephony.Sms.STATUS_FAILED
            }
        }
        runCatching { app.contentResolver.update(uri, ContentValues().apply { put(Telephony.Sms.STATUS, status) }, null, null) }
    }

    internal fun onMmsSent(intent: Intent, resultCode: Int) {
        intent.getStringExtra(EXTRA_FILE)?.let { File(it).delete() }
        val uri = intent.data?.takeIf { it.scheme == "content" } ?: return
        val conf = intent.getByteArrayExtra(SmsManager.EXTRA_MMS_DATA)?.let { runCatching { MmsCodec.decode(it) }.getOrNull() }
        val ok = resultCode == Activity.RESULT_OK && (conf == null || conf.type != MmsType.SendConf || conf.responseStatus == null || conf.responseStatus == MmsResponse.OK)
        sys.mms.markSent(uri, ok, conf?.messageId, conf?.responseStatus)
        if (!ok) sys.notifier.sendFailed(intent.getLongExtra(EXTRA_THREAD, -1))
    }

    private fun markSms(uri: Uri, type: Int, error: Int? = null) {
        runCatching {
            val values = ContentValues().apply {
                put(Telephony.Sms.TYPE, type)
                error?.let { put(Telephony.Sms.ERROR_CODE, it) }
            }
            // Never turn a failed message back into a sent one when a later part succeeds.
            val where = if (type == Telephony.Sms.MESSAGE_TYPE_SENT) "${Telephony.Sms.TYPE} != ${Telephony.Sms.MESSAGE_TYPE_FAILED}" else null
            app.contentResolver.update(uri, values, where, null)
        }
    }

    private fun baseUri(intent: Intent): Uri? {
        val data = intent.data ?: return null
        if (data.scheme != "content") return null
        return data.buildUpon().clearQuery().build()
    }

    companion object {
        const val ACTION_SMS_SENT = "com.aura.comms.SMS_SENT"
        const val ACTION_SMS_DELIVERED = "com.aura.comms.SMS_DELIVERED"
        const val ACTION_MMS_SENT = "com.aura.comms.MMS_SENT"
        const val ACTION_MMS_DOWNLOADED = "com.aura.comms.MMS_DOWNLOADED"
        const val ACTION_MMS_RESPONSE_SENT = "com.aura.comms.MMS_RESPONSE_SENT"
        const val ACTION_REPLY = "com.aura.comms.REPLY"
        const val ACTION_MARK_READ = "com.aura.comms.MARK_READ"
        const val EXTRA_PART = "part"
        const val EXTRA_COUNT = "count"
        const val EXTRA_THREAD = "thread"
        const val EXTRA_FILE = "file"
        const val EXTRA_ADDRESSES = "addresses"
        const val EXTRA_SUB = "sub"
        const val EXTRA_LOCATION = "location"
        const val EXTRA_TRANSACTION = "transaction"
        const val DEFAULT_MAX_SIZE = 300 * 1024
    }
}
