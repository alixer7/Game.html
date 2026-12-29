package com.aura.core.system.notify

import android.app.ActivityOptions
import android.app.Notification
import android.app.PendingIntent
import android.app.RemoteInput
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Build
import android.os.Bundle
import android.os.Parcelable
import android.service.notification.StatusBarNotification
import androidx.core.os.BundleCompat
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow

/** One message of a chat notification. [sender]: null when the user wrote it. */
data class ChatLine(val sender: String?, val text: String, val atMs: Long)

data class NotificationAction(val title: String, val acceptsReply: Boolean, internal val action: Notification.Action)

/** A posted notification as Aura shows it (cards, Luma announcements, edge badges). */
data class NotificationItem(
    val key: String,
    val packageName: String,
    val title: String,
    val text: String,
    val subText: String?,
    val postedMs: Long,
    val category: String?,
    val ongoing: Boolean,
    val clearable: Boolean,
    val conversation: Boolean,
    val groupSummary: Boolean,
    val smallIcon: Icon?,
    val largeIcon: Icon?,
    val actions: List<NotificationAction>,
    internal val contentIntent: PendingIntent?,
    /** For a chat app's notification, the messages it lists, oldest first. */
    val chat: List<ChatLine> = emptyList(),
) {
    val replyAction: NotificationAction? get() = actions.firstOrNull { it.acceptsReply }
}

/**
 * The notifications Aura can see (only while the user has granted notification access). Contents
 * stay on the device; Luma reads them aloud only if the user turned that on.
 */
object NotificationHub {
    private val _items = MutableStateFlow<List<NotificationItem>>(emptyList())
    val items: StateFlow<List<NotificationItem>> = _items.asStateFlow()
    private val _posted = MutableSharedFlow<NotificationItem>(extraBufferCapacity = 32)
    /** Newly posted (not updated) notifications, for proactive presentation. */
    val posted: SharedFlow<NotificationItem> = _posted.asSharedFlow()
    private val _connected = MutableStateFlow(false)
    val connected: StateFlow<Boolean> = _connected.asStateFlow()

    @Volatile internal var listener: AuraNotificationListener? = null

    internal fun setConnected(value: Boolean) { _connected.value = value }

    internal fun replaceAll(list: List<StatusBarNotification>) {
        _items.value = list.mapNotNull(::toItem).sortedByDescending { it.postedMs }
    }

    internal fun posted(sbn: StatusBarNotification) {
        val item = toItem(sbn) ?: return
        val isNew = _items.value.none { it.key == item.key }
        _items.value = (listOf(item) + _items.value.filter { it.key != item.key }).sortedByDescending { it.postedMs }
        if (isNew && !item.ongoing && !item.groupSummary) _posted.tryEmit(item)
    }

    internal fun removed(key: String) {
        _items.value = _items.value.filter { it.key != key }
    }

    /** Dismisses a clearable notification (as swiping it away would). */
    fun dismiss(key: String): Boolean {
        val l = listener ?: return false
        runCatching { l.cancelNotification(key) }.onFailure { return false }
        return true
    }

    fun dismissAll(): Boolean {
        val l = listener ?: return false
        return runCatching { l.cancelAllNotifications(); true }.getOrDefault(false)
    }

    /** Opens the notification's target (call from a user interaction while Aura is visible). */
    fun open(context: Context, item: NotificationItem): Boolean {
        val pi = item.contentIntent ?: return false
        return send(context, pi, null)
    }

    fun invoke(context: Context, action: NotificationAction): Boolean = send(context, action.action.actionIntent ?: return false, null)

    /** Sends a reply through the notification's inline reply action (needs user approval upstream). */
    fun reply(context: Context, action: NotificationAction, text: String): Boolean {
        val inputs = action.action.remoteInputs?.filter { it.allowFreeFormInput } ?: return false
        if (inputs.isEmpty()) return false
        val fill = Intent()
        val results = Bundle().apply { inputs.forEach { putCharSequence(it.resultKey, text) } }
        RemoteInput.addResultsToIntent(inputs.toTypedArray(), fill, results)
        return send(context, action.action.actionIntent ?: return false, fill)
    }

    private fun send(context: Context, pi: PendingIntent, fill: Intent?): Boolean = runCatching {
        val opts = ActivityOptions.makeBasic()
        if (Build.VERSION.SDK_INT >= 34) opts.setPendingIntentBackgroundActivityStartMode(ActivityOptions.MODE_BACKGROUND_ACTIVITY_START_ALLOWED)
        pi.send(context, 0, fill, null, null, null, opts.toBundle())
        true
    }.getOrDefault(false)

    private fun toItem(sbn: StatusBarNotification): NotificationItem? {
        val n = sbn.notification ?: return null
        val extras = n.extras
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString()
            ?: extras.getCharSequence(Notification.EXTRA_CONVERSATION_TITLE)?.toString() ?: ""
        val text = (extras.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: extras.getCharSequence(Notification.EXTRA_TEXT))?.toString().orEmpty()
        if (title.isBlank() && text.isBlank() && n.flags and Notification.FLAG_GROUP_SUMMARY == 0) return null
        return NotificationItem(
            key = sbn.key,
            packageName = sbn.packageName,
            title = title,
            text = text,
            subText = extras.getCharSequence(Notification.EXTRA_SUB_TEXT)?.toString(),
            postedMs = sbn.postTime,
            category = n.category,
            ongoing = sbn.isOngoing,
            clearable = sbn.isClearable,
            conversation = n.category == Notification.CATEGORY_MESSAGE || extras.containsKey(Notification.EXTRA_MESSAGES),
            groupSummary = n.flags and Notification.FLAG_GROUP_SUMMARY != 0,
            smallIcon = n.smallIcon,
            largeIcon = n.getLargeIcon(),
            actions = n.actions.orEmpty().filter { it.title != null }.map { a ->
                NotificationAction(a.title.toString(), a.remoteInputs?.any { it.allowFreeFormInput } == true, a)
            },
            contentIntent = n.contentIntent,
            chat = chat(extras),
        )
    }

    private fun chat(extras: Bundle): List<ChatLine> = runCatching {
        val bundles = BundleCompat.getParcelableArray(extras, Notification.EXTRA_MESSAGES, Parcelable::class.java) ?: return emptyList()
        Notification.MessagingStyle.Message.getMessagesFromBundleArray(bundles).mapNotNull { m ->
            m.text?.toString()?.takeIf { it.isNotBlank() }?.let { ChatLine(m.senderPerson?.name?.toString(), it, m.timestamp) }
        }
    }.getOrDefault(emptyList())
}
