package com.aura.core.system.comms

import android.app.Activity
import android.app.PendingIntent
import android.content.ContentValues
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Telephony
import android.telephony.SmsManager
import android.telephony.SmsMessage
import android.telephony.SubscriptionManager
import com.aura.core.comms.mms.MmsCodec
import com.aura.core.comms.mms.MmsPdu
import com.aura.core.comms.mms.MmsResponse
import com.aura.core.comms.mms.MmsStatus
import com.aura.core.comms.mms.MmsType
import java.io.File

/** Stores incoming SMS and MMS (as the default messaging app) and fetches announced MMS. */
class MessageReceiving internal constructor(private val sys: CommsSystem) {
    private val app = sys.app

    /** SMS_DELIVER: one intent carries the parts of one message from one sender. */
    internal suspend fun onSms(messages: Array<SmsMessage>, subId: Int) {
        if (messages.isEmpty()) return
        val bySender = messages.groupBy { it.displayOriginatingAddress.orEmpty() }
        val threads = HashSet<Long>()
        for ((address, parts) in bySender) {
            val first = parts.first()
            val body = parts.joinToString("") { it.displayMessageBody.orEmpty() }
            val values = ContentValues().apply {
                put(Telephony.Sms.ADDRESS, address)
                put(Telephony.Sms.BODY, body)
                put(Telephony.Sms.DATE, System.currentTimeMillis())
                put(Telephony.Sms.DATE_SENT, first.timestampMillis)
                put(Telephony.Sms.READ, 0)
                put(Telephony.Sms.SEEN, 0)
                put(Telephony.Sms.TYPE, Telephony.Sms.MESSAGE_TYPE_INBOX)
                put(Telephony.Sms.PROTOCOL, first.protocolIdentifier)
                put(Telephony.Sms.REPLY_PATH_PRESENT, if (first.isReplyPathPresent) 1 else 0)
                first.serviceCenterAddress?.let { put(Telephony.Sms.SERVICE_CENTER, it) }
                if (subId >= 0) put(Telephony.Sms.SUBSCRIPTION_ID, subId)
            }
            val uri = runCatching { app.contentResolver.insert(Telephony.Sms.Inbox.CONTENT_URI, values) }.getOrNull() ?: continue
            threadOf(uri, Telephony.Sms.THREAD_ID)?.let(threads::add)
        }
        threads.forEach { sys.notifier.notifyThread(it) }
    }

    /** WAP_PUSH_DELIVER for MMS: a notification (download it), or a delivery report. */
    internal suspend fun onWapPush(data: ByteArray, subId: Int) {
        val pdu = runCatching { MmsCodec.decode(data) }.getOrNull() ?: return
        when (pdu.type) {
            MmsType.NotificationInd -> {
                val uri = sys.mms.insertNotification(pdu, subId) ?: return
                if (sys.settings.autoDownloadMms) {
                    download(uri)
                } else {
                    pdu.transactionId?.let { sys.sender.sendRaw(MmsPdu.notifyResponse(it, MmsStatus.DEFERRED), subId) }
                    threadOf(uri, Telephony.Mms.THREAD_ID)?.let { sys.notifier.notifyThread(it) }
                }
            }
            MmsType.DeliveryInd -> pdu.messageId?.let { sys.mms.applyDelivery(it, pdu.status ?: MmsStatus.INDETERMINATE) }
            else -> Unit
        }
    }

    /** Starts (or retries) the download of the announced message stored at [notification]. */
    fun download(notification: Uri): Boolean {
        val row = app.contentResolver.query(
            notification,
            arrayOf(Telephony.Mms.CONTENT_LOCATION, Telephony.Mms.TRANSACTION_ID, Telephony.Mms.SUBSCRIPTION_ID, Telephony.Mms.THREAD_ID),
            null, null, null,
        )?.use { c -> if (c.moveToFirst()) arrayOf(c.getString(0), c.getString(1), c.getInt(2).toString(), c.getLong(3).toString()) else null } ?: return false
        val location = row[0] ?: return false
        val subId = row[2]!!.toInt()
        val file = sys.sender.pduFile("dl")
        val intent = Intent(app, MessageStatusReceiver::class.java)
            .setAction(MessageSender.ACTION_MMS_DOWNLOADED)
            .setData(notification)
            .putExtra(MessageSender.EXTRA_FILE, file.absolutePath)
            .putExtra(MessageSender.EXTRA_LOCATION, location)
            .putExtra(MessageSender.EXTRA_TRANSACTION, row[1])
            .putExtra(MessageSender.EXTRA_SUB, subId)
            .putExtra(MessageSender.EXTRA_THREAD, row[3]!!.toLong())
        val pi = PendingIntent.getBroadcast(app, 0, intent, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        sys.mms.setStatus(notification, MmsStore.DOWNLOADING)
        return try {
            val manager = app.getSystemService(SmsManager::class.java).let { if (subId >= 0) it.createForSubscriptionId(subId) else it }
            manager.downloadMultimediaMessage(app, location, sys.sender.contentUri(file), null, pi)
            true
        } catch (e: Exception) {
            file.delete()
            sys.mms.setStatus(notification, MmsStore.TRANSIENT_FAILURE)
            false
        }
    }

    internal suspend fun onDownloaded(intent: Intent, resultCode: Int) {
        val notification = intent.data ?: return
        val file = intent.getStringExtra(MessageSender.EXTRA_FILE)?.let(::File)
        val subId = intent.getIntExtra(MessageSender.EXTRA_SUB, -1)
        val transaction = intent.getStringExtra(MessageSender.EXTRA_TRANSACTION)
        val thread = intent.getLongExtra(MessageSender.EXTRA_THREAD, -1)
        try {
            val bytes = file?.takeIf { resultCode == Activity.RESULT_OK && it.exists() && it.length() > 0 }?.readBytes()
            val pdu = bytes?.let { runCatching { MmsCodec.decode(it) }.getOrNull() }
            if (pdu == null || pdu.type != MmsType.RetrieveConf) {
                sys.mms.setStatus(notification, if (resultCode == Activity.RESULT_OK) MmsStore.PERMANENT_FAILURE else MmsStore.TRANSIENT_FAILURE)
                if (thread >= 0) sys.notifier.notifyThread(thread)
                return
            }
            if (pdu.retrieveStatus != null && pdu.retrieveStatus != MmsResponse.OK) {
                sys.mms.setStatus(notification, if (MmsResponse.isTransient(pdu.retrieveStatus!!)) MmsStore.TRANSIENT_FAILURE else MmsStore.PERMANENT_FAILURE)
                if (thread >= 0) sys.notifier.notifyThread(thread)
                return
            }
            val stored = sys.mms.insertReceived(pdu, subId, selfNumbers(subId))
            if (stored == null) {
                sys.mms.setStatus(notification, MmsStore.TRANSIENT_FAILURE)
                return
            }
            sys.mms.delete(notification)
            (transaction ?: pdu.transactionId)?.let { sys.sender.sendRaw(MmsPdu.notifyResponse(it, MmsStatus.RETRIEVED), subId) }
            sys.notifier.notifyThread(stored.second)
            if (thread >= 0 && thread != stored.second) sys.notifier.notifyThread(thread)
        } finally {
            file?.delete()
        }
    }

    /** This phone's own numbers, to leave them out of group conversations. */
    private fun selfNumbers(subId: Int): List<String> {
        val sm = app.getSystemService(SubscriptionManager::class.java) ?: return emptyList()
        val out = ArrayList<String>()
        runCatching {
            if (Build.VERSION.SDK_INT >= 33) {
                val ids = sm.activeSubscriptionInfoList.orEmpty().map { it.subscriptionId }.ifEmpty { listOf(subId) }
                ids.forEach { id -> sm.getPhoneNumber(id).takeIf { it.isNotBlank() }?.let(out::add) }
            } else {
                @Suppress("DEPRECATION")
                sm.activeSubscriptionInfoList.orEmpty().mapNotNullTo(out) { it.number?.takeIf { n -> n.isNotBlank() } }
            }
        }
        return out
    }

    private fun threadOf(uri: Uri, column: String): Long? =
        runCatching { app.contentResolver.query(uri, arrayOf(column), null, null, null)?.use { c -> if (c.moveToFirst()) c.getLong(0) else null } }.getOrNull()
}
