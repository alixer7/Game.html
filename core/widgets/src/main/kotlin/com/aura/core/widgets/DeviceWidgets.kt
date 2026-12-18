package com.aura.core.widgets

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.design.charts.Sparkline
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.monitor.Metrics
import com.aura.core.system.device.BatterySummary
import kotlin.math.PI
import kotlin.math.sin

// ---------------------------------------------------------------------------------------------
// Battery
// ---------------------------------------------------------------------------------------------

@Composable
fun BatteryWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val battery by env.battery.collectAsState()
    val perf by env.performance.collectAsState()
    val b = battery ?: BatterySummary(null, false, null, false)
    val pct = b.percent ?: return WidgetMessage(AuraIcons.Battery, stringResource(R.string.widget_unavailable), ink, modifier)
    val c = Aura.colors
    val color = when {
        b.charging -> c.emerald
        pct <= 15 -> c.danger
        pct <= 30 -> c.warning
        else -> ink.accent
    }
    val status = when {
        b.charging -> perf?.battery?.chargeTimeRemainingMin?.takeIf { it > 0 }?.let { stringResource(R.string.battery_full_in, WidgetFormat.duration(it)) } ?: stringResource(R.string.battery_charging)
        else -> stringResource(R.string.battery_on_battery)
    }
    val desc = "${stringResource(R.string.battery_title)} ${WidgetFormat.percent(pct.toFloat())}, $status"
    Box(modifier.fillMaxSize().semantics { contentDescription = desc }) {
        when (spec.variant) {
            "neon-bar" -> BatteryBar(pct, b, color, status, ink)
            "drop" -> BatteryDrop(pct, b, color, ink)
            else -> BatteryRing(pct, b, color, status, ink)
        }
    }
}

@Composable
private fun BatteryRing(pct: Int, b: BatterySummary, color: Color, status: String, ink: WidgetInk) {
    val time = LocalAmbientTime.current
    Column(Modifier.fillMaxSize().padding(12.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
        Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
            Canvas(Modifier.fillMaxSize()) {
                val r = size.minDimension / 2f - 8.dp.toPx()
                val center = Offset(size.width / 2, size.height / 2)
                val stroke = 8.dp.toPx()
                drawCircle(ink.muted.copy(alpha = 0.16f), r, center, style = Stroke(stroke))
                val sweep = 360f * pct / 100f
                val glow = if (b.charging) 0.35f + 0.25f * sin(time.value * 2.4f) else 0.3f
                drawArc(color.copy(alpha = glow), -90f, sweep, false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(stroke * 2.2f, cap = StrokeCap.Round))
                drawArc(Brush.sweepGradient(listOf(color.copy(alpha = 0.6f), color), center), -90f, sweep, false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(stroke, cap = StrokeCap.Round))
            }
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                if (b.charging) Icon(AuraIcons.Bolt, null, Modifier.size(14.dp), tint = color)
                Text(WidgetFormat.percent(pct.toFloat()), style = Aura.typography.headline, color = ink.primary)
            }
        }
        Text(status, style = Aura.typography.caption, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
private fun BatteryBar(pct: Int, b: BatterySummary, color: Color, status: String, ink: WidgetInk) {
    val time = LocalAmbientTime.current
    Column(Modifier.fillMaxSize().padding(14.dp), verticalArrangement = Arrangement.SpaceBetween) {
        WidgetHeader(AuraIcons.Battery, stringResource(R.string.battery_title), ink)
        Text(WidgetFormat.percent(pct.toFloat()), style = Aura.typography.display.copy(fontSize = 34.sp), color = ink.primary)
        Canvas(Modifier.fillMaxWidth().height(14.dp)) {
            val radius = CornerRadius(size.height / 2)
            drawRoundRect(ink.muted.copy(alpha = 0.18f), cornerRadius = radius)
            val w = size.width * pct / 100f
            drawRoundRect(color.copy(alpha = 0.35f), Offset(0f, -size.height * 0.3f), Size(w, size.height * 1.6f), CornerRadius(size.height))
            drawRoundRect(Brush.horizontalGradient(listOf(color.copy(alpha = 0.7f), color)), size = Size(w, size.height), cornerRadius = radius)
            if (b.charging) {
                val x = (time.value * 0.35f % 1f) * w
                drawCircle(Color.White.copy(alpha = 0.7f), size.height * 0.28f, Offset(x, size.height / 2))
            }
        }
        Text(status + (b.temperatureC?.let { " · " + WidgetFormat.number(it) + "°" } ?: ""), style = Aura.typography.caption, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
private fun BatteryDrop(pct: Int, b: BatterySummary, color: Color, ink: WidgetInk) {
    val time = LocalAmbientTime.current
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val level = size.height * (1f - pct / 100f)
            val t = time.value
            val wave = Path().apply {
                moveTo(0f, level)
                val steps = 24
                for (i in 0..steps) {
                    val x = size.width * i / steps
                    val amp = if (b.charging) 6.dp.toPx() else 3.dp.toPx()
                    lineTo(x, level + amp * sin(i / steps.toFloat() * 2 * PI.toFloat() * 1.5f + t * 1.6f))
                }
                lineTo(size.width, size.height); lineTo(0f, size.height); close()
            }
            clipPath(Path().apply { addRect(androidx.compose.ui.geometry.Rect(Offset.Zero, size)) }) {
                drawPath(wave, Brush.verticalGradient(listOf(color.copy(alpha = 0.85f), color.copy(alpha = 0.45f)), startY = level, endY = size.height))
            }
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            if (b.charging) Icon(AuraIcons.Bolt, null, Modifier.size(16.dp), tint = ink.primary)
            Text(WidgetFormat.percent(pct.toFloat()), style = Aura.typography.headline, color = ink.primary)
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Performance
// ---------------------------------------------------------------------------------------------

@Composable
fun PerformanceWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    DisposableEffect(env) {
        val handle = env.monitorWhileVisible()
        onDispose { handle.close() }
    }
    val snap by env.performance.collectAsState()
    val context = LocalContext.current
    val graph = spec.option(WidgetOptions.GRAPH) ?: "cpu"
    val c = Aura.colors
    data class Reading(val title: String, val value: String, val fraction: Float?, val metric: String, val color: Color, val max: Float?)
    val reading: Reading? = when (graph) {
        "memory" -> snap?.memory?.let { m ->
            Reading(stringResource(R.string.perf_memory), WidgetFormat.bytes(context, m.usedBytes) + " / " + WidgetFormat.bytes(context, m.totalBytes), m.usedPercent / 100f, Metrics.MEM_USED_PERCENT, c.violet, 100f)
        }
        "network" -> snap?.network?.let { n ->
            val rx = n.rxBytesPerSec ?: 0f
            val tx = n.txBytesPerSec ?: 0f
            Reading(stringResource(R.string.perf_network), stringResource(R.string.perf_down, WidgetFormat.bytes(context, rx.toLong())) + "\n" + stringResource(R.string.perf_up, WidgetFormat.bytes(context, tx.toLong())), null, Metrics.NET_RX, c.cyan, null)
        }
        else -> snap?.cpu?.let { cpu ->
            val load = cpu.totalPercent
            if (load != null) Reading(stringResource(R.string.perf_cpu), WidgetFormat.percent(load), load / 100f, Metrics.CPU_TOTAL, c.emerald, 100f)
            else {
                // Without load access, show the measured average frequency (labelled as such).
                val cores = cpu.cores.filter { it.curMhz != null && it.maxMhz != null && it.maxMhz!! > 0f }
                if (cores.isEmpty()) null else {
                    val frac = cores.map { it.curMhz!! / it.maxMhz!! }.average().toFloat()
                    Reading(stringResource(R.string.perf_cpu_freq), WidgetFormat.number(cores.map { it.curMhz!! }.average().toInt()) + " MHz", frac, Metrics.cpuFreq(cores.first().core), c.emerald, null)
                }
            }
        }
    }
    if (snap == null) return Box(modifier.fillMaxSize())
    if (reading == null) return WidgetMessage(AuraIcons.Cpu, stringResource(R.string.perf_cpu_unavailable), ink, modifier)
    if (spec.variant == "ring" && reading.fraction != null) {
        Column(modifier.fillMaxSize().padding(12.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Text(reading.title, style = Aura.typography.label, color = ink.muted)
            Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
                Canvas(Modifier.fillMaxSize()) {
                    val r = size.minDimension / 2f - 6.dp.toPx()
                    val center = Offset(size.width / 2, size.height / 2)
                    val start = 135f
                    val sweep = 270f
                    drawArc(ink.muted.copy(alpha = 0.16f), start, sweep, false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(7.dp.toPx(), cap = StrokeCap.Round))
                    drawArc(Brush.sweepGradient(listOf(reading.color.copy(alpha = 0.5f), reading.color, c.warm), center), start, sweep * reading.fraction.coerceIn(0f, 1f), false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(7.dp.toPx(), cap = StrokeCap.Round))
                }
                Text(reading.value, style = Aura.typography.title, color = ink.primary, maxLines = 1)
            }
        }
    } else {
        val history = remember(snap?.atMs) { env.liveHistory(reading.metric, 120_000L) }
        Column(modifier.fillMaxSize().padding(14.dp)) {
            WidgetHeader(AuraIcons.Pulse, reading.title, ink)
            Text(reading.value, style = if (reading.value.contains('\n')) Aura.typography.label else Aura.typography.title, color = ink.primary, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Spacer(Modifier.height(6.dp))
            Sparkline(history.map { it.value }.toFloatArray(), reading.color, Modifier.fillMaxWidth().weight(1f), yMax = reading.max, capacity = 120)
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Storage
// ---------------------------------------------------------------------------------------------

@Composable
fun StorageWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val volumes by env.storage.collectAsState()
    val context = LocalContext.current
    val main = volumes.firstOrNull { !it.removable } ?: volumes.firstOrNull()
        ?: return WidgetMessage(AuraIcons.Storage, stringResource(R.string.widget_unavailable), ink, modifier)
    val frac = if (main.totalBytes > 0) main.usedBytes.toFloat() / main.totalBytes else 0f
    val c = Aura.colors
    val color = if (frac > 0.92f) c.danger else if (frac > 0.8f) c.warning else ink.accent
    Column(modifier.fillMaxSize().padding(12.dp).press { env.navigate(com.aura.core.model.action.AuraDestination.Files, "storage") }, horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
            Canvas(Modifier.fillMaxSize()) {
                val r = size.minDimension / 2f - 6.dp.toPx()
                val center = Offset(size.width / 2, size.height / 2)
                if (spec.variant == "facet") {
                    val n = 6
                    val filled = (frac * n * 4).toInt()
                    for (i in 0 until n * 4) {
                        val a0 = -90f + i * (360f / (n * 4))
                        drawArc(if (i < filled) color else ink.muted.copy(alpha = 0.16f), a0 + 1.5f, 360f / (n * 4) - 3f, false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(9.dp.toPx()))
                    }
                } else {
                    drawCircle(ink.muted.copy(alpha = 0.16f), r, center, style = Stroke(8.dp.toPx()))
                    drawArc(color, -90f, 360f * frac, false, Offset(center.x - r, center.y - r), Size(r * 2, r * 2), style = Stroke(8.dp.toPx(), cap = StrokeCap.Round))
                }
            }
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Icon(AuraIcons.Storage, null, Modifier.size(14.dp), tint = ink.accent)
                Text(WidgetFormat.percent(frac * 100f), style = Aura.typography.title, color = ink.primary)
            }
        }
        Text(stringResource(R.string.storage_free, WidgetFormat.bytes(context, main.freeBytes)), style = Aura.typography.caption, color = ink.muted, maxLines = 1)
    }
}
