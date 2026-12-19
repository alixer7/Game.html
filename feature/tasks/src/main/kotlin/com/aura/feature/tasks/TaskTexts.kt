package com.aura.feature.tasks

import android.text.format.DateUtils
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.config.TaskManagerTab
import com.aura.core.monitor.Availability
import com.aura.core.monitor.ChargeStatus
import com.aura.core.monitor.PowerSource
import com.aura.core.monitor.ProcessCategory
import com.aura.core.monitor.Shell
import com.aura.core.monitor.Source
import com.aura.core.system.tasks.SystemScreen
import com.aura.core.system.tasks.Via
import java.util.Locale
import kotlin.math.abs

/** Formats with the default locale, whose digits match the rest of the UI (Arabic-Indic in Arabic). */
internal fun fmt(pattern: String, vararg args: Any): String = String.format(Locale.getDefault(), pattern, *args)

internal fun formatBytes(bytes: Long): String {
    if (bytes < 1024) return fmt("%d B", bytes)
    val units = listOf("KB", "MB", "GB", "TB")
    var v = bytes / 1024.0
    var i = 0
    while (v >= 1024 && i < units.lastIndex) { v /= 1024; i++ }
    return if (v >= 100) fmt("%.0f %s", v, units[i]) else fmt("%.1f %s", v, units[i])
}

internal fun formatRate(bytesPerSec: Float): String = formatBytes(bytesPerSec.toLong().coerceAtLeast(0)) + "/s"

internal fun formatPercent(v: Float): String = if (v < 10f && v > 0f) fmt("%.1f%%", v) else fmt("%.0f%%", v)

internal fun formatMhz(mhz: Float): String = if (mhz >= 1000f) fmt("%.2f GHz", mhz / 1000f) else fmt("%.0f MHz", mhz)

internal fun formatCelsius(c: Float): String = fmt("%.1f °C", c)

/** "2 h 05 min", "12 min", "45 s". */
@Composable
internal fun durationText(ms: Long): String {
    val totalSec = (ms / 1000).coerceAtLeast(0)
    val h = totalSec / 3600
    val m = (totalSec % 3600) / 60
    return when {
        h > 0 -> stringResource(R.string.tm_dur_hm, h.toInt(), m.toInt())
        m > 0 -> stringResource(R.string.tm_dur_m, m.toInt())
        else -> stringResource(R.string.tm_dur_s, totalSec.toInt())
    }
}

/** "5 minutes ago", localized by Android. */
internal fun agoText(timeMs: Long, nowMs: Long = System.currentTimeMillis()): String =
    if (abs(nowMs - timeMs) < 60_000) DateUtils.getRelativeTimeSpanString(timeMs, nowMs, DateUtils.SECOND_IN_MILLIS).toString()
    else DateUtils.getRelativeTimeSpanString(timeMs, nowMs, DateUtils.MINUTE_IN_MILLIS).toString()

internal fun tabTitle(t: TaskManagerTab): Int = when (t) {
    TaskManagerTab.Processes -> R.string.tm_tab_processes
    TaskManagerTab.Performance -> R.string.tm_tab_performance
    TaskManagerTab.History -> R.string.tm_tab_history
    TaskManagerTab.Startup -> R.string.tm_tab_startup
    TaskManagerTab.Services -> R.string.tm_tab_services
    TaskManagerTab.Alerts -> R.string.tm_tab_alerts
}

internal fun resourceTitle(r: Resource): Int = when (r) {
    Resource.Cpu -> R.string.tm_res_cpu
    Resource.Gpu -> R.string.tm_res_gpu
    Resource.Memory -> R.string.tm_res_memory
    Resource.Storage -> R.string.tm_res_storage
    Resource.Network -> R.string.tm_res_network
    Resource.Battery -> R.string.tm_res_battery
    Resource.Thermal -> R.string.tm_res_thermal
}

internal fun resourceIcon(r: Resource): ImageVector = when (r) {
    Resource.Cpu -> AuraIcons.Cpu
    Resource.Gpu -> AuraIcons.Layers
    Resource.Memory -> AuraIcons.Memory
    Resource.Storage -> AuraIcons.Storage
    Resource.Network -> AuraIcons.Network
    Resource.Battery -> AuraIcons.Battery
    Resource.Thermal -> AuraIcons.Thermometer
}

internal fun categoryTitle(c: ProcessCategory): Int = when (c) {
    ProcessCategory.App -> R.string.tm_cat_apps
    ProcessCategory.Background -> R.string.tm_cat_background
    ProcessCategory.System -> R.string.tm_cat_system
}

internal fun sourceText(s: Source): Int = when (s) {
    Source.PublicApi -> R.string.tm_src_api
    Source.Procfs -> R.string.tm_src_proc
    Source.Sysfs -> R.string.tm_src_sys
    Source.UsageStats -> R.string.tm_src_usage
    Source.Shizuku -> R.string.tm_src_shizuku
    Source.Root -> R.string.tm_src_root
}

/** Why a measurement is missing: it needs more access, or this phone does not report it. */
internal fun missingText(a: Availability?): Int = when (a) {
    is Availability.NeedsAccess -> if (a.options.any { it == com.aura.core.monitor.Access.UsageAccess }) R.string.tm_missing_usage else R.string.tm_missing_access
    else -> R.string.tm_missing_unsupported
}

internal fun viaText(v: Via): Int = when (v) {
    Via.PublicApi -> R.string.tm_via_api
    Via.Accessibility -> R.string.tm_via_accessibility
    Via.Shizuku -> R.string.tm_via_shizuku
    Via.Root -> R.string.tm_via_root
}

internal fun actionTitle(a: TaskAction): Int = when (a) {
    TaskAction.EndTask -> R.string.tm_act_end_task
    TaskAction.StopBackground -> R.string.tm_act_stop_background
    TaskAction.ForceStop -> R.string.tm_act_force_stop
    TaskAction.StopService -> R.string.tm_act_stop_service
    TaskAction.DisableStartup -> R.string.tm_act_disable_startup
    TaskAction.EnableStartup -> R.string.tm_act_enable_startup
    TaskAction.RestrictBackground -> R.string.tm_act_restrict
    TaskAction.AllowBackground -> R.string.tm_act_allow
}

/** What each action does, shown in menus and confirmations, so close, stop and force stop are never confused. */
internal fun actionExplain(a: TaskAction): Int = when (a) {
    TaskAction.EndTask -> R.string.tm_explain_end_task
    TaskAction.StopBackground -> R.string.tm_explain_stop_background
    TaskAction.ForceStop -> R.string.tm_explain_force_stop
    TaskAction.StopService -> R.string.tm_explain_stop_service
    TaskAction.DisableStartup -> R.string.tm_explain_disable_startup
    TaskAction.EnableStartup -> R.string.tm_explain_enable_startup
    TaskAction.RestrictBackground -> R.string.tm_explain_restrict
    TaskAction.AllowBackground -> R.string.tm_explain_allow
}

internal fun doneText(a: TaskAction): Int = when (a) {
    TaskAction.EndTask -> R.string.tm_done_end_task
    TaskAction.StopBackground -> R.string.tm_done_stop_background
    TaskAction.ForceStop -> R.string.tm_done_force_stop
    TaskAction.StopService -> R.string.tm_done_stop_service
    TaskAction.DisableStartup -> R.string.tm_done_disable_startup
    TaskAction.EnableStartup -> R.string.tm_done_enable_startup
    TaskAction.RestrictBackground -> R.string.tm_done_restrict
    TaskAction.AllowBackground -> R.string.tm_done_allow
}

internal fun reasonText(reason: String): Int = when (reason) {
    "self" -> R.string.tm_reason_self
    "critical" -> R.string.tm_reason_critical
    "system_app" -> R.string.tm_reason_system_app
    "default_app" -> R.string.tm_reason_default_app
    "force_stop" -> R.string.tm_reason_force_stop
    else -> R.string.tm_reason_invalid
}

internal fun screenText(s: SystemScreen): Int = when (s) {
    SystemScreen.AppInfo -> R.string.tm_opened_app_info
    SystemScreen.Recents -> R.string.tm_opened_recents
    SystemScreen.BatterySettings -> R.string.tm_opened_battery
}

internal fun bucketText(b: Shell.StandbyBucket): Int = when (b) {
    Shell.StandbyBucket.Exempted -> R.string.tm_bucket_exempted
    Shell.StandbyBucket.Active -> R.string.tm_bucket_active
    Shell.StandbyBucket.WorkingSet -> R.string.tm_bucket_working_set
    Shell.StandbyBucket.Frequent -> R.string.tm_bucket_frequent
    Shell.StandbyBucket.Rare -> R.string.tm_bucket_rare
    Shell.StandbyBucket.Restricted -> R.string.tm_bucket_restricted
    Shell.StandbyBucket.Never -> R.string.tm_bucket_never
}

internal fun chargeText(s: ChargeStatus): Int = when (s) {
    ChargeStatus.Charging -> R.string.tm_charge_charging
    ChargeStatus.Discharging -> R.string.tm_charge_discharging
    ChargeStatus.Full -> R.string.tm_charge_full
    ChargeStatus.NotCharging -> R.string.tm_charge_not_charging
    else -> R.string.tm_unknown
}

internal fun powerSourceText(s: PowerSource): Int = when (s) {
    PowerSource.Ac -> R.string.tm_power_ac
    PowerSource.Usb -> R.string.tm_power_usb
    PowerSource.Wireless -> R.string.tm_power_wireless
    PowerSource.Dock -> R.string.tm_power_dock
    else -> R.string.tm_power_battery
}

/** PowerManager.THERMAL_STATUS_* → label. */
internal fun thermalStatusText(status: Int?): Int = when (status) {
    0 -> R.string.tm_thermal_none
    1 -> R.string.tm_thermal_light
    2 -> R.string.tm_thermal_moderate
    3 -> R.string.tm_thermal_severe
    4 -> R.string.tm_thermal_critical
    5 -> R.string.tm_thermal_emergency
    6 -> R.string.tm_thermal_shutdown
    else -> R.string.tm_unknown
}
