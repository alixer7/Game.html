package com.aura.feature.settings

import android.content.Context
import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.config.LanguagePref
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.system.capability.CapabilityText
import com.aura.core.system.tasks.ControlOutcome

/** Status-line texts for [SettingsMessage]s, resolved once per configuration. */
internal class SettingsTexts(private val context: Context) {
    fun describe(m: SettingsMessage): String = when (m) {
        SettingsMessage.BackupCreated -> s(R.string.set_msg_backup)
        SettingsMessage.Restored -> s(R.string.set_msg_restored)
        SettingsMessage.RestoreFailed -> s(R.string.set_msg_restore_failed)
        SettingsMessage.Exported -> s(R.string.set_msg_exported)
        SettingsMessage.ExportFailed -> s(R.string.set_msg_export_failed)
        SettingsMessage.Imported -> s(R.string.set_msg_imported)
        SettingsMessage.ImportFailed -> s(R.string.set_msg_import_failed)
        SettingsMessage.ResetDone -> s(R.string.set_msg_reset)
        SettingsMessage.KeySaved -> s(R.string.set_msg_key_saved)
        SettingsMessage.KeyInvalid -> s(R.string.set_msg_key_invalid)
        SettingsMessage.KeyRemoved -> s(R.string.set_msg_key_removed)
        SettingsMessage.RootDenied -> s(R.string.set_msg_root_denied)
        SettingsMessage.PageUnavailable -> s(R.string.set_msg_page_unavailable)
        SettingsMessage.PlaceSaved -> s(R.string.set_msg_place_saved)
        is SettingsMessage.Tile -> s(
            when (m.result) {
                TileAddResult.Added -> R.string.set_tiles_added
                TileAddResult.AlreadyAdded -> R.string.set_tiles_already
                TileAddResult.NotAdded -> R.string.set_tiles_not_added
                TileAddResult.Failed -> R.string.set_tiles_failed
            },
        )
        is SettingsMessage.Control -> when (val o = m.outcome) {
            is ControlOutcome.Done -> when (m.action) {
                AppControl.ForceStop -> context.getString(R.string.set_msg_stopped, m.label)
                AppControl.AllowBackground -> context.getString(R.string.set_msg_background_on, m.label)
                AppControl.RestrictBackground -> context.getString(R.string.set_msg_background_off, m.label)
            }
            is ControlOutcome.OpenedSystemScreen -> s(R.string.set_msg_finish_in_system)
            is ControlOutcome.NeedsCapability -> context.getString(R.string.set_msg_needs, s(CapabilityText.title(o.capability)))
            is ControlOutcome.Refused -> context.getString(R.string.set_msg_refused, m.label)
            is ControlOutcome.NeedsConfirmation -> s(R.string.set_msg_refused_generic)
            is ControlOutcome.Failed -> s(R.string.set_msg_failed)
        }
    }

    private fun s(@StringRes id: Int) = context.getString(id)

    companion object {
        @Composable
        fun remember(): SettingsTexts {
            val context = LocalContext.current
            val configuration = LocalConfiguration.current
            return remember(context, configuration) { SettingsTexts(context) }
        }
    }
}

@StringRes
internal fun profileLabel(p: PerformanceProfile): Int = when (p) {
    PerformanceProfile.Economy -> R.string.set_profile_economy
    PerformanceProfile.Balanced -> R.string.set_profile_balanced
    PerformanceProfile.Ultra -> R.string.set_profile_ultra
}

@StringRes
internal fun languageLabel(l: LanguagePref): Int = when (l) {
    LanguagePref.System -> R.string.set_lang_system
    LanguagePref.English -> R.string.set_lang_english
    LanguagePref.Arabic -> R.string.set_lang_arabic
}

@StringRes
internal fun systemPageTitle(p: SystemPage): Int = when (p) {
    SystemPage.Wifi -> R.string.sys_wifi
    SystemPage.Bluetooth -> R.string.sys_bluetooth
    SystemPage.Display -> R.string.sys_display
    SystemPage.Sound -> R.string.sys_sound
    SystemPage.Battery -> R.string.sys_battery
    SystemPage.Storage -> R.string.sys_storage
    SystemPage.Location -> R.string.sys_location
    SystemPage.Security -> R.string.sys_security
    SystemPage.Privacy -> R.string.sys_privacy
    SystemPage.Accessibility -> R.string.sys_accessibility
    SystemPage.Notifications -> R.string.sys_notifications
    SystemPage.Defaults -> R.string.sys_defaults
    SystemPage.Language -> R.string.sys_language
    SystemPage.DateTime -> R.string.sys_datetime
    SystemPage.Developer -> R.string.sys_developer
    SystemPage.AboutPhone -> R.string.sys_about
    SystemPage.AuraInfo -> R.string.sys_aura
}

internal fun systemPageIcon(p: SystemPage): ImageVector = when (p) {
    SystemPage.Wifi -> AuraIcons.Wifi
    SystemPage.Bluetooth -> AuraIcons.Bluetooth
    SystemPage.Display -> AuraIcons.Sun
    SystemPage.Sound -> AuraIcons.Speaker
    SystemPage.Battery -> AuraIcons.Battery
    SystemPage.Storage -> AuraIcons.Storage
    SystemPage.Location -> AuraIcons.Globe
    SystemPage.Security -> AuraIcons.Lock
    SystemPage.Privacy -> AuraIcons.Shield
    SystemPage.Accessibility -> AuraIcons.Hand
    SystemPage.Notifications -> AuraIcons.Bell
    SystemPage.Defaults -> AuraIcons.Apps
    SystemPage.Language -> AuraIcons.Text
    SystemPage.DateTime -> AuraIcons.Clock
    SystemPage.Developer -> AuraIcons.Tune
    SystemPage.AboutPhone -> AuraIcons.Info
    SystemPage.AuraInfo -> AuraIcons.Spark
}
