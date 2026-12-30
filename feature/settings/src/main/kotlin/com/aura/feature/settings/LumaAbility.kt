package com.aura.feature.settings

import androidx.annotation.StringRes
import androidx.compose.ui.graphics.vector.ImageVector
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.config.WeatherPrefs
import com.aura.core.model.config.WeatherSource
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo

/**
 * What Luma can do for the user: each with something to say to her, and with what Android must
 * allow for it. The order is that of the page and of the guided setup, the most useful first.
 */
internal enum class LumaAbility(
    @param:StringRes val title: Int,
    @param:StringRes val say: Int,
    val icon: ImageVector,
    val needs: List<Capability>,
    /** Any one of [needs] will do; the first does it best. */
    val anyOne: Boolean = false,
    /** Of use only to those who know what it is: not part of the guided setup or the count. */
    val expert: Boolean = false,
) {
    OpenApps(R.string.set_can_open, R.string.set_can_open_say, AuraIcons.Apps, listOf(Capability.Accessibility, Capability.Overlay), anyOne = true),
    InsideApps(R.string.set_can_inside, R.string.set_can_inside_say, AuraIcons.Hand, listOf(Capability.Accessibility)),
    Notifications(R.string.set_can_notifications, R.string.set_can_notifications_say, AuraIcons.Bell, listOf(Capability.NotificationAccess)),
    Calls(R.string.set_can_calls, R.string.set_can_calls_say, AuraIcons.Phone, listOf(Capability.Phone, Capability.Contacts, Capability.CallLog)),
    Texts(R.string.set_can_texts, R.string.set_can_texts_say, AuraIcons.Message, listOf(Capability.Sms, Capability.Contacts)),
    Agenda(R.string.set_can_agenda, R.string.set_can_agenda_say, AuraIcons.Calendar, listOf(Capability.Calendar)),
    Reminders(R.string.set_can_reminders, R.string.set_can_reminders_say, AuraIcons.Clock, listOf(Capability.PostNotifications)),
    Voice(R.string.set_can_voice, R.string.set_can_voice_say, AuraIcons.Mic, listOf(Capability.Microphone)),
    Files(R.string.set_can_files, R.string.set_can_files_say, AuraIcons.Folder, listOf(Capability.AllFiles, Capability.Media), anyOne = true),
    Phone(R.string.set_can_phone, R.string.set_can_phone_say, AuraIcons.Sliders, listOf(Capability.NotificationPolicy, Capability.WriteSettings)),
    Usage(R.string.set_can_usage, R.string.set_can_usage_say, AuraIcons.Gauge, listOf(Capability.UsageAccess)),
    Weather(R.string.set_can_weather, R.string.set_can_weather_say, AuraIcons.Sun, emptyList()),
    Awake(R.string.set_can_awake, R.string.set_can_awake_say, AuraIcons.Battery, listOf(Capability.BatteryUnrestricted)),
    Called(R.string.set_can_called, R.string.set_can_called_say, AuraIcons.Luma, listOf(Capability.AssistantRole)),
    Switches(R.string.set_can_switches, R.string.set_can_switches_say, AuraIcons.Key, listOf(Capability.Shizuku), expert = true),
    ;

    /** What the user can still allow for it. */
    fun missing(caps: Map<Capability, CapabilityInfo>): List<Capability> {
        val open = needs.filter { caps[it]?.status is CapStatus.Missing }
        return when {
            !anyOne -> open
            needs.any { caps[it]?.granted == true } -> emptyList()
            else -> open.take(1)
        }
    }

    /** Whether it works now, in full. */
    fun ready(caps: Map<Capability, CapabilityInfo>, weather: WeatherPrefs): Boolean = when {
        // Weather comes from the internet, so it has a switch of its own.
        this == Weather -> weather.consented && if (weather.source == WeatherSource.City) weather.latitude != null else caps[Capability.Location]?.granted == true
        anyOne -> needs.any { caps[it]?.granted == true }
        else -> needs.all { caps[it]?.granted == true }
    }

    companion object {
        /** What most people will want. */
        val everyday: List<LumaAbility> get() = entries.filter { !it.expert }

        /** Everything the guided setup asks for, without repeating itself. */
        fun missing(caps: Map<Capability, CapabilityInfo>): List<Capability> = everyday.flatMap { it.missing(caps) }.distinct()
    }
}
