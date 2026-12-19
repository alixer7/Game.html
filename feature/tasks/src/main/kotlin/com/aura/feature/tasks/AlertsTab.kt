package com.aura.feature.tasks

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.lazy.items
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.ChoiceRow
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.components.SliderRow
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.TaskManagerTab
import com.aura.core.monitor.AlertRules
import com.aura.core.system.capability.Capability
import com.aura.core.system.monitor.AlertRecord
import kotlin.math.roundToInt

@Composable
internal fun AlertsTab(controller: TaskManagerController, bottomInset: Dp) {
    val prefs by controller.prefs.collectAsState()
    val log by controller.alertLog.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val canNotify = caps[Capability.PostNotifications]?.granted != false
    TaskList(bottomInset) {
        item(key = "enable") {
            AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                ToggleRow(
                    stringResource(R.string.tm_alerts_enable), prefs.alertsEnabled, { on -> controller.updatePrefs { it.copy(alertsEnabled = on) } },
                    subtitle = stringResource(R.string.tm_alerts_enable_sub), icon = AuraIcons.Bell,
                )
            }
        }
        if (prefs.alertsEnabled && !canNotify) item(key = "notify") {
            AccessNote(stringResource(R.string.tm_alerts_notify_note), actionText = stringResource(R.string.tm_alerts_allow_notify), onAction = { controller.request(Capability.PostNotifications) })
        }
        item(key = "limits-h") { SectionHeader(stringResource(R.string.tm_alerts_limits)) }
        item(key = "limits") {
            AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                Column {
                    var cpu by remember(prefs.cpuAlertPercent) { mutableFloatStateOf(prefs.cpuAlertPercent.toFloat()) }
                    SliderRow(
                        stringResource(R.string.tm_alerts_cpu), cpu, { cpu = it }, valueRange = 50f..100f, steps = 9,
                        valueLabel = { fmt("%d%%", it.roundToInt()) }, enabled = prefs.alertsEnabled,
                        onValueChangeFinished = { controller.updatePrefs { p -> p.copy(cpuAlertPercent = cpu.roundToInt()) } },
                    )
                    var mem by remember(prefs.memoryAlertPercent) { mutableFloatStateOf(prefs.memoryAlertPercent.toFloat()) }
                    SliderRow(
                        stringResource(R.string.tm_alerts_memory), mem, { mem = it }, valueRange = 60f..99f, steps = 38,
                        valueLabel = { fmt("%d%%", it.roundToInt()) }, enabled = prefs.alertsEnabled,
                        onValueChangeFinished = { controller.updatePrefs { p -> p.copy(memoryAlertPercent = mem.roundToInt()) } },
                    )
                    var temp by remember(prefs.temperatureAlertC) { mutableFloatStateOf(prefs.temperatureAlertC) }
                    SliderRow(
                        stringResource(R.string.tm_alerts_temp), temp, { temp = it }, valueRange = 38f..50f, steps = 23,
                        valueLabel = { formatCelsius(it) }, enabled = prefs.alertsEnabled,
                        onValueChangeFinished = { controller.updatePrefs { p -> p.copy(temperatureAlertC = (temp * 2).roundToInt() / 2f) } },
                    )
                }
            }
        }
        item(key = "limits-note") { Note(stringResource(R.string.tm_alerts_limits_note)) }
        item(key = "monitor-h") { SectionHeader(stringResource(R.string.tm_alerts_monitoring)) }
        item(key = "monitor") {
            AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                Column {
                    val retentionLabels = RETENTION.associateWith { h -> stringResource(R.string.tm_hours, h) }
                    val tabLabels = TaskManagerTab.entries.associateWith { stringResource(tabTitle(it)) }
                    ChoiceRow(
                        stringResource(R.string.tm_alerts_interval), INTERVALS, INTERVALS.minBy { kotlin.math.abs(it - prefs.sampleIntervalMs) },
                        label = { fmt("%d s", it / 1000) },
                        onSelect = { v -> controller.updatePrefs { it.copy(sampleIntervalMs = v) } },
                        subtitle = stringResource(R.string.tm_alerts_interval_sub), icon = AuraIcons.Clock,
                    )
                    ChoiceRow(
                        stringResource(R.string.tm_alerts_retention), RETENTION, RETENTION.minBy { kotlin.math.abs(it - prefs.historyRetentionHours) },
                        label = { retentionLabels.getValue(it) },
                        onSelect = { v -> controller.updatePrefs { it.copy(historyRetentionHours = v) } },
                        subtitle = stringResource(R.string.tm_alerts_retention_sub), icon = AuraIcons.History,
                    )
                    ToggleRow(
                        stringResource(R.string.tm_alerts_background), prefs.backgroundSampling, { on -> controller.updatePrefs { it.copy(backgroundSampling = on) } },
                        subtitle = stringResource(R.string.tm_alerts_background_sub), icon = AuraIcons.Gauge,
                    )
                    ChoiceRow(
                        stringResource(R.string.tm_alerts_default_tab), TaskManagerTab.entries.toList(), prefs.defaultTab,
                        label = { tabLabels.getValue(it) },
                        onSelect = { v -> controller.updatePrefs { it.copy(defaultTab = v) } },
                        icon = AuraIcons.Apps,
                    )
                }
            }
        }
        item(key = "log-h") {
            SectionHeader(stringResource(R.string.tm_alerts_log), action = if (log.isNotEmpty()) ({ AuraButton(stringResource(R.string.tm_clear), controller::clearAlertLog, style = AuraButtonStyle.Ghost, compact = true) }) else null)
        }
        if (log.isEmpty()) item(key = "log-empty") { EmptyState(AuraIcons.Check, stringResource(R.string.tm_alerts_log_empty), message = stringResource(R.string.tm_alerts_log_empty_sub)) }
        items(log.take(50), key = { "a-${it.atMs}-${it.ruleId}-${it.raised}" }) { r -> AlertRow(r) }
    }
}

@Composable
private fun AlertRow(r: AlertRecord) {
    val (icon, title) = when (r.ruleId) {
        AlertRules.CPU -> AuraIcons.Cpu to R.string.tm_alert_cpu
        AlertRules.MEMORY -> AuraIcons.Memory to R.string.tm_alert_memory
        AlertRules.BATTERY_TEMP -> AuraIcons.Thermometer to R.string.tm_alert_temp
        AlertRules.THERMAL -> AuraIcons.Thermometer to R.string.tm_alert_thermal
        else -> AuraIcons.Warning to R.string.tm_alert_other
    }
    val value = when (r.ruleId) {
        AlertRules.CPU, AlertRules.MEMORY -> fmt("%.0f%%", r.value) to fmt("%.0f%%", r.threshold)
        AlertRules.BATTERY_TEMP -> formatCelsius(r.value) to formatCelsius(r.threshold)
        else -> fmt("%.2f", r.value) to fmt("%.2f", r.threshold)
    }
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
        AuraListRow(
            stringResource(title) + " · " + stringResource(if (r.raised) R.string.tm_alert_raised else R.string.tm_alert_cleared),
            subtitle = stringResource(R.string.tm_alert_value, value.first, value.second) + " · " + agoText(r.atMs),
            maxSubtitleLines = 2, maxTitleLines = 2,
            leading = { IconBadge(icon, if (r.raised) Aura.colors.warning else Aura.colors.success) },
        )
    }
}

private val INTERVALS = listOf(1_000L, 2_000L, 5_000L)
private val RETENTION = listOf(6, 24, 48, 72)
