package com.aura.core.system.capability

import androidx.annotation.StringRes
import com.aura.core.system.R

/** The localized title, purpose and enabled features of each capability, and the reasons one is unavailable. */
object CapabilityText {
    @StringRes fun title(c: Capability): Int = when (c) {
        Capability.HomeRole -> R.string.cap_home_title
        Capability.PostNotifications -> R.string.cap_post_notifications_title
        Capability.DialerRole -> R.string.cap_dialer_title
        Capability.SmsRole -> R.string.cap_sms_title
        Capability.Contacts -> R.string.cap_contacts_title
        Capability.CallLog -> R.string.cap_call_log_title
        Capability.Phone -> R.string.cap_phone_title
        Capability.Sms -> R.string.cap_sms_permission_title
        Capability.Microphone -> R.string.cap_microphone_title
        Capability.Overlay -> R.string.cap_overlay_title
        Capability.AssistantRole -> R.string.cap_assistant_title
        Capability.NotificationAccess -> R.string.cap_notification_access_title
        Capability.Calendar -> R.string.cap_calendar_title
        Capability.Location -> R.string.cap_location_title
        Capability.UsageAccess -> R.string.cap_usage_access_title
        Capability.Accessibility -> R.string.cap_accessibility_title
        Capability.NotificationPolicy -> R.string.cap_notification_policy_title
        Capability.WriteSettings -> R.string.cap_write_settings_title
        Capability.BatteryUnrestricted -> R.string.cap_battery_unrestricted_title
        Capability.AllFiles -> R.string.cap_all_files_title
        Capability.Media -> R.string.cap_media_title
        Capability.Shizuku -> R.string.cap_shizuku_title
        Capability.Root -> R.string.cap_root_title
    }

    @StringRes fun why(c: Capability): Int = when (c) {
        Capability.HomeRole -> R.string.cap_home_why
        Capability.PostNotifications -> R.string.cap_post_notifications_why
        Capability.DialerRole -> R.string.cap_dialer_why
        Capability.SmsRole -> R.string.cap_sms_why
        Capability.Contacts -> R.string.cap_contacts_why
        Capability.CallLog -> R.string.cap_call_log_why
        Capability.Phone -> R.string.cap_phone_why
        Capability.Sms -> R.string.cap_sms_permission_why
        Capability.Microphone -> R.string.cap_microphone_why
        Capability.Overlay -> R.string.cap_overlay_why
        Capability.AssistantRole -> R.string.cap_assistant_why
        Capability.NotificationAccess -> R.string.cap_notification_access_why
        Capability.Calendar -> R.string.cap_calendar_why
        Capability.Location -> R.string.cap_location_why
        Capability.UsageAccess -> R.string.cap_usage_access_why
        Capability.Accessibility -> R.string.cap_accessibility_why
        Capability.NotificationPolicy -> R.string.cap_notification_policy_why
        Capability.WriteSettings -> R.string.cap_write_settings_why
        Capability.BatteryUnrestricted -> R.string.cap_battery_unrestricted_why
        Capability.AllFiles -> R.string.cap_all_files_why
        Capability.Media -> R.string.cap_media_why
        Capability.Shizuku -> R.string.cap_shizuku_why
        Capability.Root -> R.string.cap_root_why
    }

    @StringRes fun enables(c: Capability): Int = when (c) {
        Capability.HomeRole -> R.string.cap_home_enables
        Capability.PostNotifications -> R.string.cap_post_notifications_enables
        Capability.DialerRole -> R.string.cap_dialer_enables
        Capability.SmsRole -> R.string.cap_sms_enables
        Capability.Contacts -> R.string.cap_contacts_enables
        Capability.CallLog -> R.string.cap_call_log_enables
        Capability.Phone -> R.string.cap_phone_enables
        Capability.Sms -> R.string.cap_sms_permission_enables
        Capability.Microphone -> R.string.cap_microphone_enables
        Capability.Overlay -> R.string.cap_overlay_enables
        Capability.AssistantRole -> R.string.cap_assistant_enables
        Capability.NotificationAccess -> R.string.cap_notification_access_enables
        Capability.Calendar -> R.string.cap_calendar_enables
        Capability.Location -> R.string.cap_location_enables
        Capability.UsageAccess -> R.string.cap_usage_access_enables
        Capability.Accessibility -> R.string.cap_accessibility_enables
        Capability.NotificationPolicy -> R.string.cap_notification_policy_enables
        Capability.WriteSettings -> R.string.cap_write_settings_enables
        Capability.BatteryUnrestricted -> R.string.cap_battery_unrestricted_enables
        Capability.AllFiles -> R.string.cap_all_files_enables
        Capability.Media -> R.string.cap_media_enables
        Capability.Shizuku -> R.string.cap_shizuku_enables
        Capability.Root -> R.string.cap_root_enables
    }

    @StringRes fun group(g: CapabilityGroup): Int = when (g) {
        CapabilityGroup.Launcher -> R.string.cap_group_launcher
        CapabilityGroup.Communication -> R.string.cap_group_communication
        CapabilityGroup.Assistant -> R.string.cap_group_assistant
        CapabilityGroup.System -> R.string.cap_group_system
        CapabilityGroup.Storage -> R.string.cap_group_storage
        CapabilityGroup.Advanced -> R.string.cap_group_advanced
    }

    /** Why a capability cannot be used on this device, for [CapStatus.Unavailable.reason]. */
    @StringRes fun unavailable(reason: String): Int = when (reason) {
        "shizuku_not_installed" -> R.string.cap_reason_shizuku_not_installed
        "shizuku_too_old" -> R.string.cap_reason_shizuku_too_old
        "no_root" -> R.string.cap_reason_no_root
        "role_unavailable" -> R.string.cap_reason_role_unavailable
        else -> R.string.cap_status_unavailable
    }
}
