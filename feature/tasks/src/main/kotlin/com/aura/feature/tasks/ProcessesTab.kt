package com.aura.feature.tasks

import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.charts.Sparkline
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.design.theme.Aura
import com.aura.core.monitor.ProcessCategory
import com.aura.core.monitor.ProcessRow
import com.aura.core.system.capability.Capability

/** Something the action sheet acts on: an app (with its processes) or a lone system process. */
private data class SheetTarget(val packageName: String?, val label: String, val userId: Int, val processes: List<ProcessRow>)

@Composable
internal fun ProcessesTab(controller: TaskManagerController, bottomInset: Dp) {
    val state by controller.processes.collectAsState()
    val query by controller.query.collectAsState()
    val sort by controller.sort.collectAsState()
    val filter by controller.filter.collectAsState()
    val snapshot by controller.snapshot.collectAsState()
    var sheet by remember { mutableStateOf<SheetTarget?>(null) }
    TaskList(bottomInset) {
        item(key = "search") { AuraSearchBar(query, controller::setQuery, placeholder = stringResource(R.string.tm_search_hint)) }
        when (val s = state) {
            ProcessesState.Loading -> item(key = "loading") { Row(Modifier.fillMaxWidth().padding(24.dp), horizontalArrangement = Arrangement.Center) { LoadingDots() } }
            is ProcessesState.Live -> {
                item(key = "summary") {
                    val cpu = snapshot?.cpu?.totalPercent
                    val mem = snapshot?.memory?.usedPercent
                    SummaryStrip(
                        listOfNotNull(
                            stringResource(R.string.tm_sum_processes) to fmt("%d", s.processCount),
                            cpu?.let { stringResource(R.string.tm_res_cpu) to formatPercent(it) },
                            mem?.let { stringResource(R.string.tm_res_memory) to formatPercent(it) },
                        ),
                    )
                }
                item(key = "chips") {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        ChipRow(ProcessFilter.entries.map { stringResource(filterTitle(it)) }, ProcessFilter.entries.indexOf(filter)) { controller.setFilter(ProcessFilter.entries[it]) }
                        ChipRow(ProcessSort.entries.map { stringResource(sortTitle(it)) }, ProcessSort.entries.indexOf(sort), icon = AuraIcons.Sort) { controller.setSort(ProcessSort.entries[it]) }
                    }
                }
                val rows = controller.visibleRows(s, query, filter, sort)
                if (rows.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Search, stringResource(R.string.tm_no_match)) }
                var lastCategory: ProcessCategory? = null
                for (row in rows) {
                    if (filter == ProcessFilter.All && row.category != lastCategory) {
                        val cat = row.category
                        val count = rows.count { it.category == cat }
                        item(key = "h-$cat") { SectionHeader(stringResource(categoryTitle(cat)) + " · " + fmt("%d", count)) }
                        lastCategory = cat
                    }
                    item(key = "r-${row.key}") {
                        ProcessRowView(controller, row,
                            onClick = { if (row.packageName != null) controller.open(TaskPage.AppDetail(row.packageName)) else sheet = SheetTarget(null, row.label, row.userId, row.processes) },
                            onLongClick = { sheet = SheetTarget(row.packageName, row.label, row.userId, row.processes) },
                        )
                    }
                }
            }
            is ProcessesState.Recent -> {
                item(key = "note") { AccessNote(stringResource(R.string.tm_recent_note), actionText = stringResource(R.string.tm_setup_access), onAction = controller::openAdvancedAccess) }
                item(key = "own") { OwnUsage(s.ownMemoryBytes) }
                val rows = controller.visibleRecent(s, query)
                item(key = "recent-h") { SectionHeader(stringResource(R.string.tm_recent_title)) }
                if (rows.isEmpty()) item(key = "empty") { EmptyState(AuraIcons.Clock, stringResource(R.string.tm_recent_empty)) }
                items(rows, key = { "rc-" + it.packageName }) { r ->
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
                        AuraListRow(
                            r.label,
                            subtitle = if (r.inFront) stringResource(R.string.tm_in_front) else stringResource(R.string.tm_last_used, agoText(r.lastUsedMs)),
                            leading = { AppIcon(controller, r.packageName, 40.dp) },
                            trailing = { if (r.foregroundService) StatusPill(stringResource(R.string.tm_fgs), Aura.colors.secondary) },
                            maxSubtitleLines = 2,
                            onClick = { controller.open(TaskPage.AppDetail(r.packageName)) },
                            onLongClick = { sheet = SheetTarget(r.packageName, r.label, 0, emptyList()) },
                        )
                    }
                }
            }
            is ProcessesState.NoAccess -> {
                item(key = "noaccess") {
                    EmptyState(
                        AuraIcons.Lock, stringResource(R.string.tm_no_access_title), message = stringResource(R.string.tm_no_access_body),
                        action = {
                            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                AuraButton(stringResource(R.string.tm_allow_usage), { controller.request(Capability.UsageAccess) }, icon = AuraIcons.Check)
                                AuraButton(stringResource(R.string.tm_setup_access), controller::openAdvancedAccess, style = AuraButtonStyle.Tonal)
                            }
                        },
                    )
                }
                item(key = "own") { OwnUsage(s.ownMemoryBytes) }
            }
        }
    }
    sheet?.let { t -> ActionSheet(controller, t) { sheet = null } }
}

private fun filterTitle(f: ProcessFilter) = when (f) {
    ProcessFilter.All -> R.string.tm_filter_all
    ProcessFilter.Apps -> R.string.tm_cat_apps
    ProcessFilter.Background -> R.string.tm_cat_background
    ProcessFilter.System -> R.string.tm_cat_system
}

private fun sortTitle(s: ProcessSort) = when (s) {
    ProcessSort.Cpu -> R.string.tm_sort_cpu
    ProcessSort.Memory -> R.string.tm_sort_memory
    ProcessSort.Name -> R.string.tm_sort_name
}

@Composable
internal fun ChipRow(labels: List<String>, selected: Int, icon: androidx.compose.ui.graphics.vector.ImageVector? = null, onSelect: (Int) -> Unit) {
    Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        labels.forEachIndexed { i, l -> AuraChip(l, selected = i == selected, onClick = { onSelect(i) }, icon = if (i == selected) icon else null) }
    }
}

/** Label/value pairs in one row of small tiles. */
@Composable
internal fun SummaryStrip(items: List<Pair<String, String>>) {
    AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(horizontal = 16.dp, vertical = 12.dp)) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            items.forEach { (label, value) ->
                Column(Modifier.weight(1f)) {
                    Text(value, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 1)
                    Text(label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
            }
        }
    }
}

@Composable
private fun ProcessRowView(controller: TaskManagerController, row: AppRow, onClick: () -> Unit, onLongClick: () -> Unit) {
    val busy by controller.busy.collectAsState()
    val working = busy.any { it.endsWith(":" + (row.packageName ?: "-")) }
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
        AuraListRow(
            row.label,
            subtitle = if (row.processes.size > 1) pluralStringResource(R.plurals.tm_n_processes, row.processes.size, row.processes.size) else row.processes.firstOrNull()?.name,
            leading = { AppIcon(controller, row.packageName, 40.dp) },
            trailing = {
                Column(horizontalAlignment = Alignment.End) {
                    if (working) LoadingDots() else {
                        Text(row.cpuPercent?.let { formatPercent(it) } ?: "—", style = Aura.typography.label, color = cpuColor(row.cpuPercent))
                        Text(formatBytes(row.rssBytes), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
                    }
                }
            },
            onClick = onClick,
            onLongClick = onLongClick,
        )
    }
}

@Composable
private fun cpuColor(cpu: Float?) = when {
    cpu == null -> Aura.colors.onSurfaceMuted
    cpu >= 50f -> Aura.colors.rose
    cpu >= 15f -> Aura.colors.warning
    else -> Aura.colors.onSurface
}

@Composable
private fun OwnUsage(bytes: Long?) {
    if (bytes == null) return
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp)) {
        AuraListRow(
            stringResource(R.string.tm_own_title),
            subtitle = stringResource(R.string.tm_own_body),
            leading = { IconBadge(AuraIcons.Spark, Aura.colors.primary) },
            trailing = { Text(formatBytes(bytes), style = Aura.typography.label, color = Aura.colors.onSurface) },
            maxSubtitleLines = 2,
        )
    }
}

/** Close, stop and force stop side by side, each with what it actually does. */
@Composable
private fun ActionSheet(controller: TaskManagerController, target: SheetTarget, onDismiss: () -> Unit) {
    AuraBottomSheet(onDismiss) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            AppIcon(controller, target.packageName, 44.dp)
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(target.label, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Text(target.packageName ?: target.processes.firstOrNull()?.let { "PID ${it.pid}" }.orEmpty(), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
            }
        }
        val pkg = target.packageName
        if (pkg == null) {
            target.processes.forEach { p -> ProcessLine(p) }
            Spacer(Modifier.height(24.dp))
            return@AuraBottomSheet
        }
        fun run(block: () -> Unit) { block(); onDismiss() }
        SheetAction(AuraIcons.External, stringResource(R.string.tm_open), null) { run { controller.launch(pkg) } }
        SheetAction(AuraIcons.Close, stringResource(actionTitle(TaskAction.EndTask)), stringResource(actionExplain(TaskAction.EndTask))) { run { controller.endTask(pkg) } }
        SheetAction(AuraIcons.Minimize, stringResource(actionTitle(TaskAction.StopBackground)), stringResource(actionExplain(TaskAction.StopBackground))) { run { controller.stopBackground(pkg, target.userId) } }
        SheetAction(AuraIcons.Power, stringResource(actionTitle(TaskAction.ForceStop)), stringResource(actionExplain(TaskAction.ForceStop)), danger = true) { run { controller.forceStop(pkg, target.userId) } }
        SheetAction(AuraIcons.Info, stringResource(R.string.tm_app_info), null) { run { controller.openAppInfo(pkg) } }
        Spacer(Modifier.height(24.dp))
    }
}

@Composable
private fun SheetAction(icon: androidx.compose.ui.graphics.vector.ImageVector, title: String, explain: String?, danger: Boolean = false, onClick: () -> Unit) {
    AuraListRow(
        title,
        subtitle = explain,
        leading = { IconBadge(icon, if (danger) Aura.colors.rose else Aura.colors.primary, size = 36.dp) },
        onClick = onClick,
        maxSubtitleLines = 4,
    )
}

@Composable
private fun ProcessLine(p: ProcessRow) {
    AuraListRow(
        p.name,
        subtitle = listOfNotNull(
            "PID ${fmt("%d", p.pid)}",
            p.user,
            p.state?.let { stringResource(R.string.tm_state, it) },
            p.threads?.let { pluralStringResource(R.plurals.tm_threads, it, it) },
        ).joinToString(" · "),
        maxSubtitleLines = 2,
        trailing = {
            Column(horizontalAlignment = Alignment.End) {
                Text(p.cpuPercent?.let { formatPercent(it) } ?: "—", style = Aura.typography.label, color = Aura.colors.onSurface)
                Text(p.rssBytes?.let { formatBytes(it) } ?: "—", style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
            }
        },
    )
}

/** One app: live memory and CPU (with a privileged shell), its processes, usage and the controls. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun AppDetailPage(controller: TaskManagerController, packageName: String, bottomInset: Dp, onBack: () -> Unit) {
    val state by controller.processes.collectAsState()
    val access by controller.access.collectAsState()
    val live = state as? ProcessesState.Live
    val row = live?.rows?.firstOrNull { it.packageName == packageName }
    val label = remember(packageName) { controller.labelOf(packageName) }
    val usage by produceState<AppUsageSummary?>(null, packageName) { value = controller.appUsage(packageName) }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(label, subtitle = packageName, onBack = onBack)
        TaskList(bottomInset) {
            item(key = "head") {
                AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                    Column {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            AppIcon(controller, packageName, 56.dp)
                            Spacer(Modifier.width(14.dp))
                            Column(Modifier.weight(1f)) {
                                Text(label, style = Aura.typography.headline, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                val status = when {
                                    row != null -> stringResource(
                                        when (row.category) {
                                            ProcessCategory.App -> R.string.tm_in_front
                                            ProcessCategory.Background -> R.string.tm_status_background
                                            ProcessCategory.System -> R.string.tm_cat_system
                                        },
                                    )
                                    live != null -> stringResource(R.string.tm_not_running)
                                    else -> null
                                }
                                status?.let { StatusPill(it, if (row != null) Aura.colors.success else Aura.colors.onSurfaceMuted) }
                            }
                        }
                        Spacer(Modifier.height(14.dp))
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            AuraButton(stringResource(R.string.tm_open), { controller.launch(packageName) }, icon = AuraIcons.External, compact = true)
                            AuraButton(stringResource(actionTitle(TaskAction.EndTask)), { controller.endTask(packageName) }, icon = AuraIcons.Close, style = AuraButtonStyle.Tonal, compact = true)
                            AuraButton(stringResource(actionTitle(TaskAction.StopBackground)), { controller.stopBackground(packageName, row?.userId ?: 0) }, icon = AuraIcons.Minimize, style = AuraButtonStyle.Tonal, compact = true)
                            AuraButton(stringResource(actionTitle(TaskAction.ForceStop)), { controller.forceStop(packageName, row?.userId ?: 0) }, icon = AuraIcons.Power, style = AuraButtonStyle.Danger, compact = true)
                            AuraButton(stringResource(R.string.tm_app_info), { controller.openAppInfo(packageName) }, icon = AuraIcons.Info, style = AuraButtonStyle.Ghost, compact = true)
                        }
                    }
                }
            }
            if (row != null) {
                item(key = "live") {
                    val mem = remember(live.atMs) { controller.appSeries("app.rss.$packageName") }
                    val cpu = remember(live.atMs) { controller.appSeries("app.cpu.$packageName") }
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text(stringResource(R.string.tm_live_use), style = Aura.typography.title, color = Aura.colors.onSurface)
                            MetricLine(stringResource(R.string.tm_res_memory), formatBytes(row.rssBytes), mem, Aura.colors.secondary)
                            MetricLine(stringResource(R.string.tm_res_cpu), row.cpuPercent?.let { formatPercent(it) } ?: "—", cpu, Aura.colors.primary, yMax = 100f)
                            Text(stringResource(R.string.tm_recorded_note), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
                        }
                    }
                }
                item(key = "procs") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                        Column {
                            Text(pluralStringResource(R.plurals.tm_n_processes, row.processes.size, row.processes.size), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
                            row.processes.forEach { ProcessLine(it) }
                        }
                    }
                }
            } else if (access == AccessLevel.Standard) {
                item(key = "note") { AccessNote(stringResource(R.string.tm_detail_live_note), actionText = stringResource(R.string.tm_setup_access), onAction = controller::openAdvancedAccess) }
            }
            item(key = "usage") {
                val u = usage
                if (u == null) {
                    AccessNote(stringResource(R.string.tm_usage_note), actionText = stringResource(R.string.tm_allow_usage), onAction = { controller.request(Capability.UsageAccess) })
                } else {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                        Column {
                            Text(stringResource(R.string.tm_usage_title), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
                            ValueLine(stringResource(R.string.tm_screen_today), durationText(u.todayMs))
                            ValueLine(stringResource(R.string.tm_screen_week), durationText(u.weekMs))
                            ValueLine(stringResource(R.string.tm_opens_week), fmt("%d", u.opensWeek))
                            u.lastUsedMs?.let { ValueLine(stringResource(R.string.tm_last_used_label), agoText(it)) }
                            u.dataWeek?.let { ValueLine(stringResource(R.string.tm_data_week), formatBytes(it)) }
                            u.mobileWeek?.takeIf { it > 0 }?.let { ValueLine(stringResource(R.string.tm_mobile_week), formatBytes(it)) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun MetricLine(label: String, value: String, series: FloatArray, color: androidx.compose.ui.graphics.Color, yMax: Float? = null) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.width(110.dp)) {
            Text(value, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 1)
            Text(label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1)
        }
        if (series.size >= 2) Sparkline(series, color, Modifier.weight(1f).height(44.dp), yMax = yMax)
        else LinearMeter(0f, Modifier.weight(1f), color = color.copy(alpha = 0.4f))
    }
}

/** A label and its value on one line. */
@Composable
internal fun ValueLine(label: String, value: String, modifier: Modifier = Modifier) {
    Row(modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 7.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis)
        Spacer(Modifier.width(12.dp))
        Text(value, style = Aura.typography.body, color = Aura.colors.onSurface, maxLines = 2)
    }
}
