package com.aura.app.luma

import com.aura.core.system.capability.Capability

/**
 * Luma speaks of capabilities by the assistant's keys ("phone.call"); the permission system knows
 * them as [Capability] values. This is the single mapping between the two, used to ask for a
 * missing capability from a chat card and to report one Android refused.
 */
object LumaCapabilities {
    fun forKey(key: String): Capability? = when (key) {
        "phone.call" -> Capability.Phone
        "sms.send" -> Capability.Sms
        "contacts.read" -> Capability.Contacts
        // Media access is enough to search and view files; All files access also sees documents.
        "storage.read" -> Capability.Media
        "storage.all" -> Capability.AllFiles
        "notification.policy" -> Capability.NotificationPolicy
        "accessibility.global_action" -> Capability.Accessibility
        "settings.write" -> Capability.WriteSettings
        "usage.access" -> Capability.UsageAccess
        "notification.access" -> Capability.NotificationAccess
        "overlay" -> Capability.Overlay
        "shizuku" -> Capability.Shizuku
        "microphone" -> Capability.Microphone
        else -> null
    }

    fun keyFor(c: Capability): String? = when (c) {
        Capability.Phone -> "phone.call"
        Capability.Sms -> "sms.send"
        Capability.Contacts -> "contacts.read"
        Capability.Media -> "storage.read"
        Capability.AllFiles -> "storage.all"
        Capability.NotificationPolicy -> "notification.policy"
        Capability.Accessibility -> "accessibility.global_action"
        Capability.WriteSettings -> "settings.write"
        Capability.UsageAccess -> "usage.access"
        Capability.NotificationAccess -> "notification.access"
        Capability.Overlay -> "overlay"
        Capability.Shizuku -> "shizuku"
        Capability.Microphone -> "microphone"
        else -> null
    }
}
