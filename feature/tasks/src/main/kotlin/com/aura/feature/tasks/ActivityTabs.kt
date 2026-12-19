package com.aura.feature.tasks

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.charts.BarChart
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraToggle
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.monitor.RunningService
import com.aura.core.system.capability.Capability

// History ------------------------------------------------------------------------------------

@Composable
internal fun HistoryTab(controller: TaskManagerController, bottomInset: Dp) {
    val state by controller.history.collectAsState()
    val range by controller.historyRange.collectAsState()
    TaskList(bottomInset) {
        item(key = "range") {
            AuraSegmented(
                listOf(stringResource(R.string.tm_hist_today), stringResource(R.string.tm_hist_week)),
                HistoryRange.entries.indexOf(range), { controller.setHistoryRange(HistoryRange.entries[it]) }, Modifier.fillMaxWidth(),
            )
        }
        when (val s = state) {
            HistoryState.Loading -> item(key = "loading") { Loading() }
            HistoryState.NoAccess -> item(key = "noaccess") {
                EmptyState(
                    AuraIcons.History, stringResource(R.string.tm_hist_no_access_title), message = stringResource(R.string.tm_hist_no_access_body),
                    action = { AuraButton(stringResource(R.string.tm_allow_usage), { controller.request(Capability.UsageAccess) }, icon = AuraIcons.Check) },
                )
            }
            is HistoryState.Ready -> {
                item(key = "summary") {
                    SummaryStrip(
                        listOfNotNull(
                            stringResource(R.string.tm_hist_screen_time) to durationText(s.totalForegroundMs),
                            if (s.dataAvailable) stringResource(R.string.tm_hist_data) to formatBytes(s.totalDataBytes) else null,
                            stringResource(R.string.tm_hist_apps) to fmt("%d", s.rows.count { it.foregroundMs > 0 }),
                        ),
                    )
                }
                if (s.range == HistoryRange.Week && s.dayTotals.size > 1) item(key = "days") { DayChart(s) }
                if (!s.dataAvailable) item(key = "datanote") { Note(stringResource(R.string.tm_hist_data_note)) }
                if (s.rows.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Clock, stringResource(R.string.tm_hist_empty)) }
                val top = s.rows.maxOfOrNull { it.foregroundMs }?.coerceAtLeast(1) ?: 1
                items(s.rows, key = { "h-" + it.packageName }) { row ->
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                        Column {
                            AuraListRow(
                                row.label,
                                subtitle = listOfNotNull(
                                    durationText(row.foregroundMs).takeIf { row.foregroundMs > 0 },
                                    if (row.opens > 0) pluralStringResource(R.plurals.tm_hist_opens, row.opens, row.opens) else null,
                                    row.dataBytes?.takeIf { it > 0 }?.let { formatBytes(it) },
                                ).joinToString(" · ").ifEmpty { null },
                                leading = { AppIcon(controller, row.packageName, 40.dp) },
                                onClick = { controller.open(TaskPage.AppDetail(row.packageName)) },
                            )
                            if (row.foregroundMs > 0) {
                                LinearMeter(row.foregroundMs.toFloat() / top, Modifier.fillMaxWidth().padding(start = 72.dp, end = 20.dp, bottom = 12.dp), color = Aura.colors.primary)
                            }
                        }
                    }
                }
                item(key = "note") { Note(stringResource(R.string.tm_hist_note)) }
            }
        }
    }
}

@Composable
private fun DayChart(s: HistoryState.Ready) {
    val locale = androidx.compose.ui.platform.LocalConfiguration.current.locales[0]
    val zone = java.time.ZoneId.systemDefault()
    // Short names where they fit ("Mon"); one-letter forms where they don't (Arabic "ن").
    val labels = s.dayStarts.map { ms ->
        val day = java.time.Instant.ofEpochMilli(ms).atZone(zone).dayOfWeek
        day.getDisplayName(java.time.format.TextStyle.SHORT, locale).takeIf { it.length <= 4 } ?: day.getDisplayName(java.time.format.TextStyle.NARROW, locale)
    }
    val hours = s.dayTotals.map { it / 3_600_000f }
    val max = maxOf(1f, kotlin.math.ceil(hours.maxOrNull() ?: 1f))
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(stringResource(R.string.tm_hist_per_day), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
                Text(stringResource(R.string.tm_hist_avg, durationText(s.dayTotals.sum() / s.dayTotals.size.coerceAtLeast(1))), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
            }
            // Days run left to right in both languages, like the Performance charts.
            CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                BarChart(hours.toFloatArray(), Modifier.fillMaxWidth().height(140.dp), max = max, color = Aura.colors.primary, labels = labels, description = stringResource(R.string.tm_hist_per_day))
            }
        }
    }
}

// Startup ------------------------------------------------------------------------------------

@Composable
internal fun StartupTab(controller: TaskManagerController, bottomInset: Dp) {
    val state by controller.startup.collectAsState()
    val includeSystem by controller.includeSystem.collectAsState()
    val busy by controller.busy.collectAsState()
    TaskList(bottomInset) {
        when (val s = state) {
            StartupState.Loading -> item(key = "loading") { Loading() }
            is StartupState.Ready -> {
                item(key = "summary") {
                    SummaryStrip(
                        listOf(
                            stringResource(R.string.tm_start_apps) to fmt("%d", s.rows.size),
                            stringResource(R.string.tm_start_enabled) to fmt("%d", s.rows.count { it.facts.startsAtBoot }),
                            stringResource(R.string.tm_start_restricted) to fmt("%d", s.rows.count { it.facts.restricted }),
                        ),
                    )
                }
                if (!s.privileged) item(key = "note") { AccessNote(stringResource(R.string.tm_start_note), actionText = stringResource(R.string.tm_setup_access), onAction = controller::openAdvancedAccess) }
                item(key = "system") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                        ToggleRow(stringResource(R.string.tm_show_system), includeSystem, controller::setIncludeSystem, subtitle = stringResource(R.string.tm_show_system_sub))
                    }
                }
                if (s.rows.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Power, stringResource(R.string.tm_start_empty)) }
                items(s.rows, key = { "s-" + it.app.packageName }) { row -> StartupRowView(controller, row, s.privileged, busy) }
                item(key = "foot") { Note(stringResource(R.string.tm_start_foot)) }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun StartupRowView(controller: TaskManagerController, row: StartupRow, privileged: Boolean, busy: Set<String>) {
    val f = row.facts
    val app = row.app
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
        Column {
            AuraListRow(
                app.label,
                subtitle = when {
                    f.enabledBootReceivers == 0 -> stringResource(R.string.tm_start_off)
                    f.backgroundAllowed == false -> stringResource(R.string.tm_start_blocked)
                    else -> pluralStringResource(R.plurals.tm_start_on, f.enabledBootReceivers, f.enabledBootReceivers)
                },
                maxSubtitleLines = 2,
                leading = { AppIcon(controller, app.packageName, 40.dp) },
                trailing = {
                    if (privileged) {
                        AuraToggle(
                            f.enabledBootReceivers > 0, { controller.setStartupEnabled(app, it) },
                            enabled = "boot:${app.packageName}" !in busy,
                            contentDescription = stringResource(R.string.tm_start_toggle, app.label),
                        )
                    } else {
                        AuraIconButton(AuraIcons.Info, stringResource(R.string.tm_app_info), { controller.openAppInfo(app.packageName) })
                    }
                },
                onClick = { controller.open(TaskPage.AppDetail(app.packageName)) },
            )
            val pills = buildList {
                if (app.system) add(stringResource(R.string.tm_system_app) to Aura.colors.onSurfaceMuted)
                f.standbyBucket?.let { add(stringResource(R.string.tm_bucket, stringResource(bucketText(it))) to if (it == com.aura.core.monitor.Shell.StandbyBucket.Restricted) Aura.colors.warning else Aura.colors.secondary) }
                if (app.receivers.any { it.directBootAware }) add(stringResource(R.string.tm_direct_boot) to Aura.colors.violet)
            }
            if (pills.isNotEmpty() || (privileged && f.backgroundAllowed != null)) {
                FlowRow(
                    Modifier.fillMaxWidth().padding(start = 72.dp, end = 16.dp, bottom = 12.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    pills.forEach { (t, c) -> StatusPill(t, c) }
                    if (privileged && f.backgroundAllowed != null) {
                        val allowed = f.backgroundAllowed == true
                        AuraButton(
                            stringResource(if (allowed) R.string.tm_act_restrict else R.string.tm_act_allow),
                            { controller.setBackgroundAllowed(app.packageName, !allowed) },
                            style = AuraButtonStyle.Ghost, compact = true,
                            enabled = "run:${app.packageName}" !in busy,
                        )
                    }
                }
            }
        }
    }
}

// Services -----------------------------------------------------------------------------------

@Composable
internal fun ServicesTab(controller: TaskManagerController, bottomInset: Dp) {
    val state by controller.services.collectAsState()
    val includeSystem by controller.includeSystem.collectAsState()
    val busy by controller.busy.collectAsState()
    TaskList(bottomInset) {
        when (val s = state) {
            ServicesState.Loading -> item(key = "loading") { Loading() }
            ServicesState.NoAccess -> item(key = "noaccess") {
                EmptyState(
                    AuraIcons.Layers, stringResource(R.string.tm_svc_no_access_title), message = stringResource(R.string.tm_svc_no_access_body),
                    action = {
                        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            AuraButton(stringResource(R.string.tm_allow_usage), { controller.request(Capability.UsageAccess) }, icon = AuraIcons.Check)
                            AuraButton(stringResource(R.string.tm_setup_access), controller::openAdvancedAccess, style = AuraButtonStyle.Tonal)
                        }
                    },
                )
            }
            is ServicesState.Running -> {
                item(key = "summary") {
                    SummaryStrip(
                        listOf(
                            stringResource(R.string.tm_svc_total) to fmt("%d", s.total),
                            stringResource(R.string.tm_svc_foreground) to fmt("%d", s.groups.sumOf { it.foreground }),
                            stringResource(R.string.tm_svc_apps) to fmt("%d", s.groups.size),
                        ),
                    )
                }
                item(key = "system") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                        ToggleRow(stringResource(R.string.tm_show_system), includeSystem, controller::setIncludeSystem, subtitle = stringResource(R.string.tm_svc_system_sub))
                    }
                }
                if (s.groups.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Layers, stringResource(R.string.tm_svc_empty)) }
                items(s.groups, key = { "g-" + it.packageName }) { g -> ServiceGroupCard(controller, g, busy) }
                item(key = "foot") { Note(stringResource(R.string.tm_svc_foot)) }
            }
            is ServicesState.FromHistory -> {
                item(key = "note") { AccessNote(stringResource(R.string.tm_svc_history_note), actionText = stringResource(R.string.tm_setup_access), onAction = controller::openAdvancedAccess) }
                val uses = s.uses.sortedWith(compareByDescending<com.aura.core.monitor.ForegroundServiceEvents.Use> { it.active }.thenByDescending { it.lastStartMs })
                if (uses.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Layers, stringResource(R.string.tm_svc_history_empty)) }
                else item(key = "h") { SectionHeader(stringResource(R.string.tm_svc_history_title)) }
                items(uses, key = { "u-" + it.packageName }) { u ->
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                        AuraListRow(
                            controller.labelOf(u.packageName),
                            subtitle = (if (u.active) stringResource(R.string.tm_svc_running_now) else stringResource(R.string.tm_svc_last_ran, agoText(u.lastStopMs ?: u.lastStartMs))) +
                                " · " + pluralStringResource(R.plurals.tm_svc_starts, u.starts, u.starts),
                            leading = { AppIcon(controller, u.packageName, 40.dp) },
                            trailing = { if (u.active) StatusPill(stringResource(R.string.tm_fgs), Aura.colors.secondary) },
                            maxSubtitleLines = 2,
                            onClick = { controller.open(TaskPage.AppDetail(u.packageName)) },
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun ServiceGroupCard(controller: TaskManagerController, g: ServiceGroup, busy: Set<String>) {
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 4.dp)) {
        Column {
            AuraListRow(
                g.label,
                subtitle = pluralStringResource(R.plurals.tm_svc_count, g.services.size, g.services.size) + if (g.foreground > 0) " · " + stringResource(R.string.tm_svc_fg_count, g.foreground) else "",
                leading = { AppIcon(controller, g.packageName, 40.dp) },
                trailing = { if (g.system) StatusPill(stringResource(R.string.tm_system_app), Aura.colors.onSurfaceMuted) },
                onClick = { controller.open(TaskPage.AppDetail(g.packageName)) },
            )
            g.services.forEach { svc -> ServiceLine(controller, svc, "svc:${svc.userId}:${svc.component}" in busy) }
        }
    }
}

@Composable
private fun ServiceLine(controller: TaskManagerController, svc: RunningService, busy: Boolean) {
    Row(Modifier.fillMaxWidth().padding(start = 72.dp, end = 8.dp, top = 2.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(svc.shortName, style = Aura.typography.body, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            val meta = listOfNotNull(
                stringResource(if (svc.foreground) R.string.tm_svc_kind_fg else if (svc.startRequested) R.string.tm_svc_kind_started else R.string.tm_svc_kind_bound),
                svc.bindings.takeIf { it > 0 }?.let { pluralStringResource(R.plurals.tm_svc_bindings, it, it) },
                svc.runningForMs?.let { stringResource(R.string.tm_svc_for, durationText(it)) },
                svc.processName?.takeIf { it != svc.packageName },
            )
            Text(meta.joinToString(" · "), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 2, overflow = TextOverflow.Ellipsis)
        }
        Spacer(Modifier.width(4.dp))
        if (busy) LoadingDots() else AuraIconButton(AuraIcons.Close, stringResource(R.string.tm_svc_stop, svc.shortName), { controller.stopService(svc) })
    }
}

// Shared --------------------------------------------------------------------------------------

@Composable
internal fun Loading() {
    Row(Modifier.fillMaxWidth().padding(32.dp), horizontalArrangement = Arrangement.Center) { LoadingDots() }
}

@Composable
internal fun Note(text: String) {
    Text(text, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 4.dp))
}
