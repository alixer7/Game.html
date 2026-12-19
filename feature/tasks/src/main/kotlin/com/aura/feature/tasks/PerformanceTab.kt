package com.aura.feature.tasks

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.charts.BarChart
import com.aura.core.design.charts.ChartSeries
import com.aura.core.design.charts.LineChart
import com.aura.core.design.charts.niceMax
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.design.theme.Aura
import com.aura.core.monitor.Access
import com.aura.core.monitor.Availability
import com.aura.core.monitor.Metrics
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.system.capability.Capability

@Composable
internal fun PerformanceTab(controller: TaskManagerController, bottomInset: Dp) {
    val snapshot by controller.snapshot.collectAsState()
    val availability by controller.availability.collectAsState()
    val s = snapshot
    TaskList(bottomInset) {
        item(key = "device") { DeviceCard(controller.device) }
        val resources = Resource.entries
        for (pair in resources.chunked(2)) {
            item(key = "row-" + pair.first().key) {
                Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    pair.forEach { r ->
                        ResourceCard(controller, r, s, availability[r.feature], Modifier.weight(1f).fillMaxHeight()) { controller.open(TaskPage.ResourceDetail(r)) }
                    }
                    if (pair.size == 1) Spacer(Modifier.weight(1f))
                }
            }
        }
        item(key = "note") {
            Text(stringResource(R.string.tm_perf_note), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 4.dp))
        }
    }
}

@Composable
private fun DeviceCard(d: DeviceInfo) {
    AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconBadge(AuraIcons.Gauge, Aura.colors.primary, size = 48.dp)
            Spacer(Modifier.width(14.dp))
            Column(Modifier.weight(1f)) {
                Text(d.model, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                val parts = listOfNotNull(
                    d.soc,
                    pluralStringResource(R.plurals.tm_dev_cores, d.cores, d.cores),
                    d.totalRamBytes?.let { stringResource(R.string.tm_dev_ram, formatBytes(it)) },
                    stringResource(R.string.tm_dev_android, d.android),
                    d.refreshRateHz?.let { fmt("%.0f Hz", it) },
                )
                Text(parts.joinToString(" · "), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, maxLines = 3)
            }
        }
    }
}

/** Color of each resource's charts, shared by the card and its page. */
@Composable
internal fun resourceColor(r: Resource): Color = when (r) {
    Resource.Cpu -> Aura.colors.primary
    Resource.Gpu -> Aura.colors.violet
    Resource.Memory -> Aura.colors.secondary
    Resource.Storage -> Aura.colors.cyan
    Resource.Network -> Aura.colors.emerald
    Resource.Battery -> Aura.colors.success
    Resource.Thermal -> Aura.colors.warm
}

/** Main value and a short detail line of a resource, from the latest snapshot. */
private data class Reading(val value: String, val detail: String?, val progress: Float?)

@Composable
private fun reading(r: Resource, s: PerformanceSnapshot?): Reading? {
    s ?: return null
    return when (r) {
        Resource.Cpu -> s.cpu?.let { c ->
            val maxCur = c.cores.mapNotNull { it.curMhz }.maxOrNull()
            Reading(c.totalPercent?.let { formatPercent(it) } ?: "—", listOfNotNull(pluralStringResource(R.plurals.tm_dev_cores, c.cores.size, c.cores.size), maxCur?.let { formatMhz(it) }).joinToString(" · "), c.totalPercent?.div(100f))
        }
        Resource.Gpu -> s.gpu?.let { g -> Reading(g.loadPercent?.let { formatPercent(it) } ?: "—", g.curMhz?.let { formatMhz(it) }, g.loadPercent?.div(100f)) }
        Resource.Memory -> s.memory?.let { m -> Reading(formatPercent(m.usedPercent), stringResource(R.string.tm_x_of_y, formatBytes(m.usedBytes), formatBytes(m.totalBytes)), m.usedPercent / 100f) }
        Resource.Storage -> s.storage?.let { st ->
            val main = st.volumes.firstOrNull { !it.removable } ?: st.volumes.firstOrNull()
            if (main == null) Reading("—", null, null)
            else Reading(formatPercent(main.usedBytes * 100f / main.totalBytes.coerceAtLeast(1)), stringResource(R.string.tm_free, formatBytes(main.freeBytes)), main.usedBytes.toFloat() / main.totalBytes.coerceAtLeast(1))
        }
        Resource.Network -> s.network?.let { n -> Reading("↓ " + (n.rxBytesPerSec?.let { formatRate(it) } ?: "—"), "↑ " + (n.txBytesPerSec?.let { formatRate(it) } ?: "—"), null) }
        Resource.Battery -> s.battery?.let { b ->
            Reading(b.levelPercent?.let { fmt("%d%%", it) } ?: "—", listOfNotNull(stringResource(chargeText(b.status)), b.temperatureC?.let { formatCelsius(it) }).joinToString(" · "), b.levelPercent?.div(100f))
        }
        Resource.Thermal -> s.thermal?.let { t ->
            Reading(stringResource(thermalStatusText(t.status)), t.hottest?.let { formatCelsius(it.celsius) } ?: s.battery?.temperatureC?.let { formatCelsius(it) }, null)
        }
    }
}

/** The live metrics drawn for a resource; the first is its main one. */
private fun resourceMetrics(r: Resource): List<String> = when (r) {
    Resource.Cpu -> listOf(Metrics.CPU_TOTAL)
    Resource.Gpu -> listOf(Metrics.GPU_LOAD)
    Resource.Memory -> listOf(Metrics.MEM_USED_PERCENT)
    Resource.Storage -> listOf(Metrics.STORAGE_READ, Metrics.STORAGE_WRITE)
    Resource.Network -> listOf(Metrics.NET_RX, Metrics.NET_TX)
    Resource.Battery -> listOf(Metrics.BATTERY_LEVEL)
    Resource.Thermal -> listOf(Metrics.BATTERY_TEMP)
}

/** Percent metrics share a fixed 0–100 axis; rates and temperatures scale to their data. */
private fun percentScale(r: Resource) = r in setOf(Resource.Cpu, Resource.Gpu, Resource.Memory, Resource.Battery)

@Composable
private fun ResourceCard(controller: TaskManagerController, r: Resource, s: PerformanceSnapshot?, availability: Availability?, modifier: Modifier, onClick: () -> Unit) {
    val color = resourceColor(r)
    val second = if (r == Resource.Network || r == Resource.Storage) Aura.colors.rose else color
    val title = stringResource(resourceTitle(r))
    val read = reading(r, s)
    AuraCard(modifier, onClick = onClick, onClickLabel = title, contentPadding = PaddingValues(14.dp)) {
        Column(Modifier.fillMaxSize()) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                IconBadge(resourceIcon(r), color, size = 32.dp)
                Spacer(Modifier.width(10.dp))
                Text(title, style = Aura.typography.label, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
            }
            Spacer(Modifier.height(10.dp))
            if (read == null) {
                Text(stringResource(if (availability == null || availability is Availability.Available) R.string.tm_measuring else missingText(availability)), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, maxLines = 4)
            } else {
                Text(read.value, style = Aura.typography.headline, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
                read.detail?.let { Text(it, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 2, overflow = TextOverflow.Ellipsis) }
                Spacer(Modifier.weight(1f).height(8.dp))
                val metrics = resourceMetrics(r)
                val series = remember(s?.atMs) { metrics.map { controller.series(it, ChartRange.Live) } }
                if (series.first().size >= 2) {
                    LineChart(
                        series.mapIndexed { i, v -> ChartSeries(v, if (i == 0) color else second, fill = i == 0) },
                        Modifier.fillMaxWidth().height(40.dp), yMax = if (percentScale(r)) 100f else null, gridLines = 0, capacity = series.first().size.coerceAtLeast(2),
                    )
                } else if (read.progress != null) {
                    LinearMeter(read.progress.coerceIn(0f, 1f), Modifier.fillMaxWidth(), color = color)
                }
            }
        }
    }
}

// Detail page --------------------------------------------------------------------------------

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun ResourcePage(controller: TaskManagerController, resource: Resource, bottomInset: Dp, onBack: () -> Unit) {
    val snapshot by controller.snapshot.collectAsState()
    val availability by controller.availability.collectAsState()
    var rangeIndex by rememberSaveable(resource) { mutableStateOf(0) }
    val range = ChartRange.entries[rangeIndex]
    val s = snapshot
    val a = availability[resource.feature]
    val source = (a as? Availability.Available)?.source
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(stringResource(resourceTitle(resource)), subtitle = source?.let { stringResource(R.string.tm_source, stringResource(sourceText(it))) }, onBack = onBack)
        TaskList(bottomInset) {
            if (a != null && a !is Availability.Available) item(key = "missing") { MissingNote(controller, a) }
            item(key = "range") {
                AuraSegmented(
                    listOf(stringResource(R.string.tm_range_live), stringResource(R.string.tm_range_hour), stringResource(R.string.tm_range_day)),
                    rangeIndex, { rangeIndex = it }, Modifier.fillMaxWidth(),
                )
            }
            for (chart in chartsFor(resource)) {
                item(key = "chart-" + chart.title) { ChartCard(controller, chart, range, s?.atMs, locked = a?.takeIf { it !is Availability.Available }) }
            }
            item(key = "details") { DetailsCard(resource, s) }
            if (resource == Resource.Cpu) s?.cpu?.takeIf { it.cores.isNotEmpty() }?.let { cpu ->
                item(key = "cores") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            Text(stringResource(R.string.tm_per_core), style = Aura.typography.title, color = Aura.colors.onSurface)
                            val usage = cpu.cores.map { (it.usagePercent ?: 0f) / 100f }.toFloatArray()
                            if (cpu.cores.any { it.usagePercent != null }) {
                                BarChart(
                                    usage, Modifier.fillMaxWidth().height(120.dp), max = 1f, color = Aura.colors.primary,
                                    labels = cpu.cores.map { fmt("%d", it.core) }, description = stringResource(R.string.tm_per_core),
                                )
                            }
                            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                cpu.cores.forEach { c ->
                                    val text = buildString {
                                        append(fmt("CPU%d", c.core))
                                        if (!c.online) append(" · ").append(stringResource(R.string.tm_offline))
                                        else {
                                            c.usagePercent?.let { append(" · ").append(formatPercent(it)) }
                                            c.curMhz?.let { append(" · ").append(formatMhz(it)) }
                                        }
                                    }
                                    StatusPill(text, if (c.online) Aura.colors.primary else Aura.colors.onSurfaceMuted)
                                }
                            }
                            val ranges = cpu.cores.mapNotNull { c -> val lo = c.minMhz; val hi = c.maxMhz; if (lo != null && hi != null) lo to hi else null }.distinct()
                            if (ranges.isNotEmpty()) {
                                Text(
                                    stringResource(R.string.tm_freq_ranges) + " " + ranges.joinToString(" · ") { formatMhz(it.first) + "–" + formatMhz(it.second) },
                                    style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted,
                                )
                            }
                        }
                    }
                }
            }
            if (resource == Resource.Storage) s?.storage?.volumes?.takeIf { it.isNotEmpty() }?.let { vols ->
                item(key = "volumes") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
                            Text(stringResource(R.string.tm_volumes), style = Aura.typography.title, color = Aura.colors.onSurface)
                            vols.forEach { v ->
                                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                                    Row {
                                        Text(v.label, style = Aura.typography.body, color = Aura.colors.onSurface, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                                        Text(stringResource(R.string.tm_x_of_y, formatBytes(v.usedBytes), formatBytes(v.totalBytes)), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                                    }
                                    LinearMeter((v.usedBytes.toFloat() / v.totalBytes.coerceAtLeast(1)).coerceIn(0f, 1f), Modifier.fillMaxWidth(), color = Aura.colors.cyan)
                                    Text(stringResource(R.string.tm_free, formatBytes(v.freeBytes)) + if (v.removable) " · " + stringResource(R.string.tm_removable) else "", style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
                                }
                            }
                        }
                    }
                }
            }
            if (resource == Resource.Thermal) s?.thermal?.zones?.takeIf { it.isNotEmpty() }?.let { zones ->
                item(key = "zones") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                        Column {
                            Text(pluralStringResource(R.plurals.tm_zones, zones.size, zones.size), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
                            zones.sortedByDescending { it.celsius }.take(24).forEach { z -> ValueLine(z.type, formatCelsius(z.celsius)) }
                        }
                    }
                }
            }
            item(key = "history-note") {
                Text(stringResource(R.string.tm_history_note), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 4.dp))
            }
        }
    }
}

@Composable
private fun MissingNote(controller: TaskManagerController, a: Availability) {
    val needs = a as? Availability.NeedsAccess
    when {
        needs != null && needs.options.firstOrNull() == Access.UsageAccess ->
            AccessNote(stringResource(missingText(a)), actionText = stringResource(R.string.tm_allow_usage), onAction = { controller.request(Capability.UsageAccess) })
        needs != null -> AccessNote(stringResource(missingText(a)), actionText = stringResource(R.string.tm_setup_access), onAction = controller::openAdvancedAccess)
        else -> AccessNote(stringResource(missingText(a)))
    }
}

/** Accent of a chart line, resolved against the current theme. */
private enum class Hue { Primary, Violet, Blue, Secondary, Cyan, Rose, Emerald, Success, Warm }

@Composable
private fun Hue.color(): Color = when (this) {
    Hue.Primary -> Aura.colors.primary
    Hue.Violet -> Aura.colors.violet
    Hue.Blue -> Aura.colors.blue
    Hue.Secondary -> Aura.colors.secondary
    Hue.Cyan -> Aura.colors.cyan
    Hue.Rose -> Aura.colors.rose
    Hue.Emerald -> Aura.colors.emerald
    Hue.Success -> Aura.colors.success
    Hue.Warm -> Aura.colors.warm
}

/** One chart of a resource page: its metrics, colors and how values read. */
private class ChartSpec(
    val title: String,
    val lines: List<Pair<String, Hue>>,
    val labels: List<Int>,
    val yMax: Float?,
    val format: (Float) -> String,
    /** Fit the axis around the data instead of starting at zero (temperatures). */
    val fit: Boolean = false,
)

private fun chartsFor(r: Resource): List<ChartSpec> {
    val pct: (Float) -> String = { fmt("%.0f%%", it) }
    val rate: (Float) -> String = { formatRate(it) }
    return when (r) {
        Resource.Cpu -> listOf(ChartSpec("cpu", listOf(Metrics.CPU_TOTAL to Hue.Primary), listOf(R.string.tm_line_usage), 100f, pct))
        Resource.Gpu -> listOf(
            ChartSpec("gpu", listOf(Metrics.GPU_LOAD to Hue.Violet), listOf(R.string.tm_line_usage), 100f, pct),
            ChartSpec("gpufreq", listOf(Metrics.GPU_FREQ to Hue.Blue), listOf(R.string.tm_line_freq), null, { formatMhz(it) }),
        )
        Resource.Memory -> listOf(
            ChartSpec("mem", listOf(Metrics.MEM_USED_PERCENT to Hue.Secondary, Metrics.SWAP_USED_PERCENT to Hue.Violet), listOf(R.string.tm_line_ram, R.string.tm_line_swap), 100f, pct),
        )
        Resource.Storage -> listOf(ChartSpec("io", listOf(Metrics.STORAGE_READ to Hue.Cyan, Metrics.STORAGE_WRITE to Hue.Rose), listOf(R.string.tm_line_read, R.string.tm_line_write), null, rate))
        Resource.Network -> listOf(ChartSpec("net", listOf(Metrics.NET_RX to Hue.Emerald, Metrics.NET_TX to Hue.Blue), listOf(R.string.tm_line_down, R.string.tm_line_up), null, rate))
        Resource.Battery -> listOf(
            ChartSpec("level", listOf(Metrics.BATTERY_LEVEL to Hue.Success), listOf(R.string.tm_line_level), 100f, pct),
            ChartSpec("power", listOf(Metrics.BATTERY_POWER to Hue.Warm), listOf(R.string.tm_line_power), null, { fmt("%.1f W", it) }),
            ChartSpec("btemp", listOf(Metrics.BATTERY_TEMP to Hue.Rose), listOf(R.string.tm_line_temp), null, { formatCelsius(it) }, fit = true),
        )
        Resource.Thermal -> listOf(
            ChartSpec("headroom", listOf(Metrics.THERMAL_HEADROOM to Hue.Warm), listOf(R.string.tm_line_headroom), null, { fmt("%.2f", it) }),
            ChartSpec("ttemp", listOf(Metrics.BATTERY_TEMP to Hue.Rose), listOf(R.string.tm_line_temp), null, { formatCelsius(it) }, fit = true),
        )
    }
}

@Composable
private fun ChartCard(controller: TaskManagerController, spec: ChartSpec, range: ChartRange, tick: Long?, locked: Availability?) {
    val colors = spec.lines.map { it.second.color() }
    // Live charts follow every sample; minute history only needs reading when a minute may have closed.
    val key = if (range == ChartRange.Live) tick else tick?.div(30_000)
    val data = remember(key, range) { spec.lines.map { controller.series(it.first, range) } }
    val stats = remember(key, range) { controller.stats(spec.lines.first().first, range) }
    val labels = spec.labels.map { stringResource(it) }
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                labels.forEachIndexed { i, l -> StatusPill(l, colors[i]) }
            }
            val measured = data.any { v -> v.any { !it.isNaN() } }
            if (!measured || data.first().size < 2) {
                val why = when {
                    locked != null -> missingText(locked)
                    range == ChartRange.Live -> R.string.tm_measuring
                    else -> R.string.tm_no_history
                }
                Text(stringResource(why), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(vertical = 24.dp))
            } else {
                val values = data.flatMap { v -> v.filter { !it.isNaN() } }
                val lo = values.minOrNull() ?: 0f
                val hi = values.maxOrNull() ?: 1f
                // Temperatures move a few degrees; an axis from zero would flatten them.
                val bottom = if (spec.fit) (kotlin.math.floor((lo - 1f) / 5f) * 5f).coerceAtLeast(0f) else 0f
                val top = spec.yMax ?: if (spec.fit) maxOf(bottom + 5f, kotlin.math.ceil((hi + 1f) / 5f) * 5f) else niceMax(hi)
                // Time runs left to right in both languages, like the numbers on the axis.
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        LineChart(
                            data.mapIndexed { i, v -> ChartSeries(v, colors[i], labels.getOrElse(i) { "" }, fill = i == 0) },
                            Modifier.fillMaxWidth().height(170.dp), yMin = bottom, yMax = top, yLabel = spec.format,
                            capacity = if (range == ChartRange.Live) null else data.first().size,
                            description = labels.joinToString(", "),
                        )
                        Row(Modifier.fillMaxWidth()) {
                            Text(stringResource(rangeStartText(range)), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f))
                            Text(stringResource(R.string.tm_now), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
                        }
                    }
                }
            }
            stats?.let { (min, avg, max) ->
                Row(Modifier.fillMaxWidth()) {
                    StatCell(stringResource(R.string.tm_stat_min), spec.format(min), Modifier.weight(1f))
                    StatCell(stringResource(R.string.tm_stat_avg), spec.format(avg), Modifier.weight(1f))
                    StatCell(stringResource(R.string.tm_stat_max), spec.format(max), Modifier.weight(1f))
                }
            }
        }
    }
}

private fun rangeStartText(r: ChartRange) = when (r) {
    ChartRange.Live -> R.string.tm_ago_live
    ChartRange.Hour -> R.string.tm_ago_hour
    ChartRange.Day -> R.string.tm_ago_day
}

@Composable
private fun StatCell(label: String, value: String, modifier: Modifier) {
    Column(modifier) {
        Text(value, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 1)
        Text(label, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1)
    }
}

@Composable
private fun DetailsCard(r: Resource, s: PerformanceSnapshot?) {
    val lines = detailLines(r, s)
    if (lines.isEmpty()) return
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
        Column {
            SectionHeader(stringResource(R.string.tm_details), Modifier.padding(horizontal = 20.dp, vertical = 4.dp))
            lines.forEach { (label, value) -> ValueLine(label, value) }
        }
    }
}

@Composable
private fun detailLines(r: Resource, s: PerformanceSnapshot?): List<Pair<String, String>> {
    s ?: return emptyList()
    val out = ArrayList<Pair<String, String>>()
    @Composable fun add(label: Int, value: String?) { if (value != null) out += stringResource(label) to value }
    when (r) {
        Resource.Cpu -> s.cpu?.let { c ->
            add(R.string.tm_d_usage, c.totalPercent?.let { formatPercent(it) })
            add(R.string.tm_d_cores_online, fmt("%d / %d", c.cores.count { it.online }, c.cores.size))
            add(R.string.tm_d_fastest, c.cores.mapNotNull { it.curMhz }.maxOrNull()?.let { formatMhz(it) })
            add(R.string.tm_d_load_source, c.loadSource?.let { stringResource(sourceText(it)) })
            add(R.string.tm_d_freq_source, c.freqSource?.let { stringResource(sourceText(it)) })
        }
        Resource.Gpu -> s.gpu?.let { g ->
            add(R.string.tm_d_usage, g.loadPercent?.let { formatPercent(it) })
            add(R.string.tm_d_freq, g.curMhz?.let { formatMhz(it) })
            add(R.string.tm_d_max_freq, g.maxMhz?.let { formatMhz(it) })
            add(R.string.tm_d_source, stringResource(sourceText(g.source)))
        }
        Resource.Memory -> s.memory?.let { m ->
            add(R.string.tm_d_used, formatBytes(m.usedBytes))
            add(R.string.tm_d_available, formatBytes(m.availableBytes))
            add(R.string.tm_d_total, formatBytes(m.totalBytes))
            add(R.string.tm_d_cached, m.cachedBytes?.let { formatBytes(it) })
            val swap = m.swapTotalBytes
            if (swap != null && swap > 0) add(R.string.tm_d_swap, stringResource(R.string.tm_x_of_y, formatBytes(m.swapUsedBytes ?: 0), formatBytes(swap)))
            add(R.string.tm_d_low_memory, m.lowMemory?.let { stringResource(if (it) R.string.tm_yes else R.string.tm_no) })
        }
        Resource.Storage -> s.storage?.let { st ->
            add(R.string.tm_d_read, st.readBytesPerSec?.let { formatRate(it) })
            add(R.string.tm_d_write, st.writeBytesPerSec?.let { formatRate(it) })
        }
        Resource.Network -> s.network?.let { n ->
            add(R.string.tm_d_down, n.rxBytesPerSec?.let { formatRate(it) })
            add(R.string.tm_d_up, n.txBytesPerSec?.let { formatRate(it) })
            add(R.string.tm_d_received, formatBytes(n.rxTotalBytes))
            add(R.string.tm_d_sent, formatBytes(n.txTotalBytes))
        }
        Resource.Battery -> s.battery?.let { b ->
            add(R.string.tm_d_level, b.levelPercent?.let { fmt("%d%%", it) })
            add(R.string.tm_d_status, stringResource(chargeText(b.status)))
            add(R.string.tm_d_power_source, stringResource(powerSourceText(b.source)))
            add(R.string.tm_d_health, stringResource(healthText(b.health)))
            add(R.string.tm_d_temp, b.temperatureC?.let { formatCelsius(it) })
            add(R.string.tm_d_voltage, b.voltageV?.let { fmt("%.2f V", it) })
            add(R.string.tm_d_current, b.currentMa?.let { fmt("%+.0f mA", it) })
            add(R.string.tm_d_power, b.powerW?.let { fmt("%.2f W", it) })
            add(R.string.tm_d_cycles, b.cycleCount?.let { fmt("%d", it) })
            add(R.string.tm_d_capacity, b.estimatedCapacityMah?.let { fmt("≈ %d mAh", it) })
            add(R.string.tm_d_health_pct, b.healthPercent?.let { fmt("≈ %d%%", it) })
            add(R.string.tm_d_time_full, b.chargeTimeRemainingMin?.let { durationText(it * 60_000L) })
        }
        Resource.Thermal -> s.thermal?.let { t ->
            add(R.string.tm_d_status, stringResource(thermalStatusText(t.status)))
            add(R.string.tm_d_headroom, t.headroom?.let { fmt("%.2f", it) })
            add(R.string.tm_d_hottest, t.hottest?.let { it.type + " · " + formatCelsius(it.celsius) })
            add(R.string.tm_d_battery_temp, s.battery?.temperatureC?.let { formatCelsius(it) })
        }
    }
    return out
}

private fun healthText(h: com.aura.core.monitor.BatteryHealth) = when (h) {
    com.aura.core.monitor.BatteryHealth.Good -> R.string.tm_health_good
    com.aura.core.monitor.BatteryHealth.Overheat -> R.string.tm_health_overheat
    com.aura.core.monitor.BatteryHealth.Dead -> R.string.tm_health_dead
    com.aura.core.monitor.BatteryHealth.OverVoltage -> R.string.tm_health_over_voltage
    com.aura.core.monitor.BatteryHealth.Cold -> R.string.tm_health_cold
    com.aura.core.monitor.BatteryHealth.Failure -> R.string.tm_health_failure
    com.aura.core.monitor.BatteryHealth.Unknown -> R.string.tm_unknown
}
