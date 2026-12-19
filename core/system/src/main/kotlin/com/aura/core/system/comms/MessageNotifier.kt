package com.aura.core.system.comms

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.net.Uri
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.app.Person
import androidx.core.app.RemoteInput
import androidx.core.graphics.drawable.IconCompat
import com.aura.core.comms.Message
import com.aura.core.system.R

/** Message notifications: one per conversation, with reply and mark-as-read actions. */
class MessageNotifier internal constructor(private val sys: CommsSystem) {
    private val app = sys.app
    private val manager = NotificationManagerCompat.from(app)

    fun ensureChannels() {
        val nm = app.getSystemService(NotificationManager::class.java) ?: return
        nm.createNotificationChannel(NotificationChannel(CHANNEL_MESSAGES, app.getString(R.string.comms_channel_messages), NotificationManager.IMPORTANCE_HIGH).apply {
            description = app.getString(R.string.comms_channel_messages_desc)
            setShowBadge(true)
        })
        nm.createNotificationChannel(NotificationChannel(CHANNEL_CALLS_INCOMING, app.getString(R.string.comms_channel_calls_incoming), NotificationManager.IMPORTANCE_HIGH).apply {
            setSound(null, null) // Telecom plays the ringtone.
            enableVibration(false)
        })
        nm.createNotificationChannel(NotificationChannel(CHANNEL_CALLS_ONGOING, app.getString(R.string.comms_channel_calls_ongoing), NotificationManager.IMPORTANCE_LOW))
    }

    private fun allowed(): Boolean =
        sys.settings.messageNotifications && app.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    /** Shows (or refreshes, or removes) the notification of [threadId] from its unread messages. */
    suspend fun notifyThread(threadId: Long) {
        if (threadId < 0) return
        if (CommsRouting.visibleThread == threadId) return
        if (!allowed()) return
        ensureChannels()
        val unread = sys.messages.unread(threadId)
        if (unread.isEmpty()) {
            cancel(threadId)
            return
        }
        val addresses = sys.messages.recipients(threadId).ifEmpty { unread.map { it.address }.distinct() }
        val people = HashMap<String, Person>()
        suspend fun person(address: String): Person = people.getOrPut(address) {
            val contact = sys.contacts.byNumber(address)
            Person.Builder()
                .setName(contact?.name ?: address.ifBlank { app.getString(R.string.comms_unknown_sender) })
                .setKey(address)
                .apply { contact?.photoUri?.let { uri -> circle(uri)?.let { setIcon(IconCompat.createWithBitmap(it)) } } }
                .build()
        }
        val me = Person.Builder().setName(app.getString(R.string.comms_you)).build()
        val style = NotificationCompat.MessagingStyle(me)
        if (addresses.size > 1) {
            style.isGroupConversation = true
            style.conversationTitle = addresses.size.let { app.resources.getQuantityString(R.plurals.comms_group_title, it, it) }
        }
        for (m in unread) style.addMessage(text(m), m.timestamp, person(m.address))
        val open = PendingIntent.getActivity(
            app, threadId.toInt(), CommsRouting.conversation(app, threadId, addresses).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val reply = PendingIntent.getBroadcast(
            app, threadId.toInt(),
            Intent(app, MessageStatusReceiver::class.java).setAction(MessageSender.ACTION_REPLY)
                .setData(Uri.parse("aura-thread://$threadId"))
                .putExtra(MessageSender.EXTRA_THREAD, threadId)
                .putExtra(MessageSender.EXTRA_ADDRESSES, addresses.toTypedArray()),
            PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val markRead = PendingIntent.getBroadcast(
            app, threadId.toInt(),
            Intent(app, MessageStatusReceiver::class.java).setAction(MessageSender.ACTION_MARK_READ)
                .setData(Uri.parse("aura-thread://$threadId"))
                .putExtra(MessageSender.EXTRA_THREAD, threadId),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val replyAction = NotificationCompat.Action.Builder(IconCompat.createWithResource(app, R.drawable.aura_ic_reply), app.getString(R.string.comms_reply), reply)
            .addRemoteInput(RemoteInput.Builder(KEY_REPLY).setLabel(app.getString(R.string.comms_reply_hint)).build())
            .setSemanticAction(NotificationCompat.Action.SEMANTIC_ACTION_REPLY)
            .setShowsUserInterface(false)
            .setAllowGeneratedReplies(true)
            .build()
        val readAction = NotificationCompat.Action.Builder(IconCompat.createWithResource(app, R.drawable.aura_ic_done), app.getString(R.string.comms_mark_read), markRead)
            .setSemanticAction(NotificationCompat.Action.SEMANTIC_ACTION_MARK_AS_READ)
            .setShowsUserInterface(false)
            .build()
        val notification = NotificationCompat.Builder(app, CHANNEL_MESSAGES)
            .setSmallIcon(R.drawable.aura_ic_stat_message)
            .setStyle(style)
            .setCategory(NotificationCompat.CATEGORY_MESSAGE)
            .setContentIntent(open)
            .setAutoCancel(true)
            .setOnlyAlertOnce(false)
            .setNumber(unread.size)
            .setWhen(unread.last().timestamp)
            .setShowWhen(true)
            .setGroup(GROUP)
            .addAction(replyAction)
            .addAction(readAction)
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
            .build()
        runCatching { manager.notify(TAG, threadId.toInt(), notification) }
        summary()
    }

    private fun text(m: Message): CharSequence {
        if (m.body.isNotBlank()) return m.body
        val a = m.attachments.firstOrNull()
        return when {
            m.pendingSize != null || a == null -> app.getString(R.string.comms_mms_waiting)
            a.isImage -> app.getString(R.string.comms_photo)
            a.isVideo -> app.getString(R.string.comms_video)
            a.isAudio -> app.getString(R.string.comms_audio)
            else -> app.getString(R.string.comms_attachment)
        }
    }

    private fun summary() {
        val active = runCatching { manager.activeNotifications.count { it.tag == TAG && it.id != SUMMARY_ID } }.getOrDefault(0)
        if (active < 2) {
            manager.cancel(TAG, SUMMARY_ID)
            return
        }
        val n = NotificationCompat.Builder(app, CHANNEL_MESSAGES)
            .setSmallIcon(R.drawable.aura_ic_stat_message)
            .setContentTitle(app.resources.getQuantityString(R.plurals.comms_conversations_unread, active, active))
            .setGroup(GROUP)
            .setGroupSummary(true)
            .setGroupAlertBehavior(NotificationCompat.GROUP_ALERT_CHILDREN)
            .setAutoCancel(true)
            .build()
        runCatching { manager.notify(TAG, SUMMARY_ID, n) }
    }

    fun cancel(threadId: Long) {
        if (threadId < 0) return
        manager.cancel(TAG, threadId.toInt())
        summary()
    }

    /** A message could not be sent: say so, with a way back to the conversation. */
    fun sendFailed(threadId: Long) {
        if (!allowed()) return
        ensureChannels()
        val open = PendingIntent.getActivity(
            app, threadId.toInt(), CommsRouting.conversation(app, threadId, emptyList()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val n = NotificationCompat.Builder(app, CHANNEL_MESSAGES)
            .setSmallIcon(R.drawable.aura_ic_stat_message)
            .setContentTitle(app.getString(R.string.comms_send_failed))
            .setContentText(app.getString(R.string.comms_send_failed_body))
            .setCategory(NotificationCompat.CATEGORY_ERROR)
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        runCatching { manager.notify(TAG_FAILED, threadId.toInt(), n) }
    }

    private fun circle(uri: String): Bitmap? = runCatching {
        val src = app.contentResolver.openInputStream(Uri.parse(uri))?.use { BitmapFactory.decodeStream(it) } ?: return null
        val size = minOf(src.width, src.height)
        val out = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(out)
        val path = Path().apply { addCircle(size / 2f, size / 2f, size / 2f, Path.Direction.CW) }
        canvas.clipPath(path)
        canvas.drawBitmap(src, ((size - src.width) / 2).toFloat(), ((size - src.height) / 2).toFloat(), Paint(Paint.ANTI_ALIAS_FLAG))
        out
    }.getOrNull()

    companion object {
        const val CHANNEL_MESSAGES = "aura_messages"
        const val CHANNEL_CALLS_INCOMING = "aura_calls_incoming"
        const val CHANNEL_CALLS_ONGOING = "aura_calls_ongoing"
        const val KEY_REPLY = "reply"
        private const val TAG = "aura_thread"
        private const val TAG_FAILED = "aura_send_failed"
        private const val GROUP = "aura_messages"
        private const val SUMMARY_ID = Int.MIN_VALUE + 1
    }
}
