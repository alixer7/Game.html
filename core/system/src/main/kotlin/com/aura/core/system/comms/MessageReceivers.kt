package com.aura.core.system.comms

import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.IBinder
import android.provider.Telephony
import android.telephony.SubscriptionManager
import androidx.core.app.RemoteInput
import kotlinx.coroutines.launch

private fun Intent.subscription(): Int =
    getIntExtra(SubscriptionManager.EXTRA_SUBSCRIPTION_INDEX, getIntExtra("subscription", SubscriptionManager.getDefaultSmsSubscriptionId()))

/** Incoming SMS, delivered only to the default messaging app (BROADCAST_SMS protects it). */
class SmsDeliverReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Telephony.Sms.Intents.SMS_DELIVER_ACTION) return
        val messages = Telephony.Sms.Intents.getMessagesFromIntent(intent) ?: return
        val sys = CommsSystem.get(context)
        val pending = goAsync()
        sys.scope.launch {
            try { sys.receiver.onSms(messages, intent.subscription()) } finally { pending.finish() }
        }
    }
}

/** MMS notifications and delivery reports pushed by the carrier (BROADCAST_WAP_PUSH protects it). */
class MmsPushReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Telephony.Sms.Intents.WAP_PUSH_DELIVER_ACTION) return
        if (intent.type != "application/vnd.wap.mms-message") return
        val data = intent.getByteArrayExtra("data") ?: return
        val sys = CommsSystem.get(context)
        val pending = goAsync()
        sys.scope.launch {
            try { sys.receiver.onWapPush(data, intent.subscription()) } finally { pending.finish() }
        }
    }
}

/** Results of sends and downloads, and the reply / mark-read actions of message notifications. */
class MessageStatusReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val sys = CommsSystem.get(context)
        val code = resultCode
        when (intent.action) {
            MessageSender.ACTION_SMS_SENT -> sys.sender.onSmsSent(intent, code)
            MessageSender.ACTION_SMS_DELIVERED -> sys.sender.onSmsDelivered(intent)
            MessageSender.ACTION_MMS_SENT -> sys.sender.onMmsSent(intent, code)
            MessageSender.ACTION_MMS_RESPONSE_SENT -> intent.getStringExtra(MessageSender.EXTRA_FILE)?.let { java.io.File(it).delete() }
            MessageSender.ACTION_MMS_DOWNLOADED -> {
                val pending = goAsync()
                sys.scope.launch { try { sys.receiver.onDownloaded(intent, code) } finally { pending.finish() } }
            }
            MessageSender.ACTION_REPLY -> {
                val text = RemoteInput.getResultsFromIntent(intent)?.getCharSequence(MessageNotifier.KEY_REPLY)?.toString()?.trim()
                val thread = intent.getLongExtra(MessageSender.EXTRA_THREAD, -1)
                val addresses = intent.getStringArrayExtra(MessageSender.EXTRA_ADDRESSES)?.toList().orEmpty()
                if (text.isNullOrEmpty() || addresses.isEmpty()) return
                val pending = goAsync()
                sys.scope.launch {
                    try {
                        // The user typed this reply into the notification and pressed send.
                        sys.sender.send(addresses, text)
                        if (thread >= 0) sys.messages.markRead(thread)
                        sys.notifier.cancel(thread)
                    } finally {
                        pending.finish()
                    }
                }
            }
            MessageSender.ACTION_MARK_READ -> {
                val thread = intent.getLongExtra(MessageSender.EXTRA_THREAD, -1)
                val pending = goAsync()
                sys.scope.launch {
                    try { sys.messages.markRead(thread); sys.notifier.cancel(thread) } finally { pending.finish() }
                }
            }
        }
    }
}

/**
 * "Respond via message" from the incoming-call screen: Android passes the quick response the
 * user picked (requires SEND_RESPOND_VIA_MESSAGE, held only by the phone app).
 */
class RespondViaMessageService : Service() {
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val text = intent?.getStringExtra(Intent.EXTRA_TEXT)?.trim()
        val number = intent?.data?.schemeSpecificPart?.substringBefore('?')
        if (intent?.action == "android.intent.action.RESPOND_VIA_MESSAGE" && !text.isNullOrEmpty() && !number.isNullOrBlank()) {
            val sys = CommsSystem.get(this)
            sys.scope.launch {
                try { sys.sender.send(number.split(',', ';').map { it.trim() }, text) } finally { stopSelf(startId) }
            }
        } else {
            stopSelf(startId)
        }
        return START_NOT_STICKY
    }
}
