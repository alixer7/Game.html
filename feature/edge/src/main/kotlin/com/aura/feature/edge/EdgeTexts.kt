package com.aura.feature.edge

import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.SystemScreen

internal fun doneText(action: EdgeAction): Int = when (action) {
    EdgeAction.Close -> R.string.edge_done_close
    EdgeAction.Floating -> R.string.edge_done_floating
    EdgeAction.Split -> R.string.edge_done_split
    EdgeAction.Minimize -> R.string.edge_done_minimize
    EdgeAction.StopBackground -> R.string.edge_done_stop_bg
    EdgeAction.ForceStop -> R.string.edge_done_force
    EdgeAction.Open, EdgeAction.AppInfo -> R.string.edge_done_open
}

internal fun screenText(screen: SystemScreen): Int = when (screen) {
    SystemScreen.AppInfo -> R.string.edge_opened_app_info
    SystemScreen.Recents -> R.string.edge_opened_recents
    SystemScreen.BatterySettings -> R.string.edge_opened_battery
}

internal fun needsText(capability: Capability): Int = when (capability) {
    Capability.Shizuku, Capability.Root -> R.string.edge_needs_shell
    Capability.Accessibility -> R.string.edge_needs_accessibility
    Capability.UsageAccess -> R.string.edge_needs_usage
    else -> R.string.edge_needs_other
}

internal fun reasonText(reason: String): Int = when (reason) {
    "self" -> R.string.edge_reason_self
    "critical" -> R.string.edge_reason_critical
    "system_app" -> R.string.edge_reason_system_app
    "default_app" -> R.string.edge_reason_default_app
    "force_stop" -> R.string.edge_reason_force_stop
    "no_freeform" -> R.string.edge_no_floating
    else -> R.string.edge_reason_invalid
}
