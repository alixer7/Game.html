package com.aura.core.system.notify

import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification

/** Receives notifications after the user grants notification access; feeds [NotificationHub] and [MediaHub]. */
class AuraNotificationListener : NotificationListenerService() {
    override fun onListenerConnected() {
        NotificationHub.listener = this
        NotificationHub.setConnected(true)
        runCatching { NotificationHub.replaceAll(activeNotifications.orEmpty().toList()) }
        MediaHub.attach(this)
    }

    override fun onListenerDisconnected() {
        if (NotificationHub.listener === this) NotificationHub.listener = null
        NotificationHub.setConnected(false)
        MediaHub.detach()
    }

    override fun onNotificationPosted(sbn: StatusBarNotification) = NotificationHub.posted(sbn)

    override fun onNotificationRemoved(sbn: StatusBarNotification) = NotificationHub.removed(sbn.key)
}
