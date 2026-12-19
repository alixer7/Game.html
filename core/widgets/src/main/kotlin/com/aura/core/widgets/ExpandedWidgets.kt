package com.aura.core.widgets

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.heading
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraDivider
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.system.apps.AppCategory
import java.time.LocalDate
import java.time.format.TextStyle
import java.util.Locale

/**
 * The detailed view a widget card expands into. It shows more of the same live data, never a
 * different or invented one, plus the actions that need more room than the card has.
 */
@Composable
fun ExpandedWidget(spec: WidgetSpec, layer: LayerSpec?, onClose: () -> Unit, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    Column(modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 20.dp)) {
        Row(Modifier.fillMaxWidth().padding(top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(widgetTypeIcon(spec.type), null, Modifier.size(20.dp), tint = Aura.colors.primary)
            Spacer(Modifier.width(10.dp))
            Text(widgetTypeLabel(spec.type), style = Aura.typography.headline, color = Aura.colors.onSurface, modifier = Modifier.weight(1f).semantics { heading() })
            com.aura.core.design.components.AuraIconButton(AuraIcons.Close, stringResource(R.string.expanded_close), onClose)
        }
        when (spec.type) {
            WidgetType.Clock -> Column {
                Big { ClockWidget(spec.copy(options = spec.options + (WidgetOptions.CLOCK_SECONDS to "true")), null) }
                AuraButton(stringResource(R.string.timer_clock_app), onClick = { env.openClockApp() }, icon = AuraIcons.Clock)
            }
            WidgetType.Greeting, WidgetType.Agenda, WidgetType.Calendar -> Column {
                Box(Modifier.fillMaxWidth().height(300.dp)) { CalendarWidget(spec.copy(type = WidgetType.Calendar), null) }
                Box(Modifier.fillMaxWidth().height(320.dp)) { AgendaWidget(spec.copy(type = WidgetType.Agenda, options = spec.options + (WidgetOptions.MAX_ITEMS to "20")), null) }
            }
            WidgetType.Weather -> ExpandedWeather(spec)
            WidgetType.Media -> Big(260) { MediaWidget(spec.copy(variant = "waveform"), null) }
            WidgetType.Battery -> ExpandedBattery(spec)
            WidgetType.Performance -> Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                listOf("cpu", "memory", "network").forEach { g ->
                    Box(Modifier.fillMaxWidth().height(150.dp)) { PerformanceWidget(spec.copy(variant = "graph", options = mapOf(WidgetOptions.GRAPH to g)), null) }
                }
                AuraButton(stringResource(R.string.expanded_task_manager), onClick = { env.navigate(AuraDestination.TaskManager) }, icon = AuraIcons.Gauge)
            }
            WidgetType.Notifications -> Column {
                Box(Modifier.fillMaxWidth().height(440.dp)) { NotificationsWidget(spec.copy(variant = "default", options = spec.options + (WidgetOptions.MAX_ITEMS to "30")), null) }
                val items by env.notifications.collectAsState()
                if (items.any { it.clearable }) AuraButton(stringResource(R.string.notifications_dismiss_all), onClick = { items.filter { it.clearable }.forEach(env::dismissNotification) }, icon = AuraIcons.Close)
            }
            WidgetType.Contacts -> Box(Modifier.fillMaxWidth().height(260.dp)) { ContactsWidget(spec.copy(variant = "default", options = spec.options + (WidgetOptions.MAX_ITEMS to "10")), null) }
            WidgetType.RecentFiles -> Column {
                Box(Modifier.fillMaxWidth().height(440.dp)) { RecentFilesWidget(spec.copy(options = spec.options + (WidgetOptions.MAX_ITEMS to "20")), null) }
                AuraButton(stringResource(R.string.expanded_open_files), onClick = { env.navigate(AuraDestination.Files) }, icon = AuraIcons.Folder)
            }
            WidgetType.Storage -> ExpandedStorage()
            WidgetType.Photos -> Box(Modifier.fillMaxWidth().height(480.dp)) { PhotosWidget(spec.copy(variant = "grid", options = spec.options + (WidgetOptions.MAX_ITEMS to "30")), null) }
            WidgetType.AppCategory -> ExpandedCategory(parseCategory(spec.option(WidgetOptions.CATEGORY)) ?: AppCategory.Social)
            WidgetType.AppDock -> Column {
                Box(Modifier.fillMaxWidth().height(110.dp)) { AppDockWidget(spec.copy(options = spec.options + (WidgetOptions.MAX_ITEMS to "8")), null) }
                AuraButton(stringResource(R.string.expanded_edit_favorites), onClick = { env.navigate(AuraDestination.Library, "favorites") }, icon = AuraIcons.Star)
            }
            WidgetType.Notes -> Box(Modifier.fillMaxWidth().height(360.dp)) { NotesWidget(spec, layer) }
            WidgetType.Timer -> Big(300) { TimerWidget(spec, layer) }
            WidgetType.QuickToggles -> Column {
                Box(Modifier.fillMaxWidth().height(120.dp)) { QuickTogglesWidget(spec.copy(options = spec.options + (WidgetOptions.MAX_ITEMS to "8")), null) }
                AuraButton(stringResource(R.string.expanded_all_tools), onClick = { env.navigate(AuraDestination.QuickTools) }, icon = AuraIcons.Sliders)
            }
            WidgetType.Assistant, WidgetType.Search -> Unit // These open Luma or search directly.
        }
        Spacer(Modifier.height(12.dp))
    }
}

/** Whether tapping the card should open [ExpandedWidget] (some cards act directly instead). */
fun WidgetType.expands(): Boolean = this != WidgetType.Assistant && this != WidgetType.Search

@Composable
private fun Big(height: Int = 220, content: @Composable () -> Unit) {
    Box(Modifier.fillMaxWidth().height(height.dp)) { content() }
}

@Composable
private fun DetailRow(label: String, value: String?) {
    Row(Modifier.fillMaxWidth().padding(vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f))
        Text(value ?: stringResource(R.string.value_unknown), style = Aura.typography.label, color = if (value == null) Aura.colors.onSurfaceMuted else Aura.colors.onSurface)
    }
}

@Composable
private fun ColumnScope.ExpandedBattery(spec: WidgetSpec) {
    val env = LocalWidgetEnvironment.current ?: return
    val perf by env.performance.collectAsState()
    Big(200) { BatteryWidget(spec.copy(variant = "ring"), null) }
    val b = perf?.battery
    Text(stringResource(R.string.battery_details), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(top = 8.dp))
    DetailRow(stringResource(R.string.battery_temperature), b?.temperatureC?.let { WidgetFormat.number(it) + " °C" })
    DetailRow(stringResource(R.string.battery_voltage), b?.voltageV?.let { WidgetFormat.number(it) + " V" })
    DetailRow(stringResource(R.string.battery_current), b?.currentMa?.let { WidgetFormat.number(it.toInt()) + " mA" })
    DetailRow(stringResource(R.string.battery_power), b?.powerW?.let { WidgetFormat.number(it) + " W" })
    DetailRow(stringResource(R.string.battery_health), b?.healthPercent?.let { WidgetFormat.percent(it.toFloat()) } ?: b?.health?.name)
    DetailRow(stringResource(R.string.battery_cycles), b?.cycleCount?.let { WidgetFormat.number(it) })
    DetailRow(stringResource(R.string.battery_capacity_est), b?.estimatedCapacityMah?.let { "≈ " + WidgetFormat.number(it) + " mAh" })
    Spacer(Modifier.height(8.dp))
    AuraButton(stringResource(R.string.expanded_task_manager), onClick = { env.navigate(AuraDestination.Performance, "battery") }, icon = AuraIcons.Gauge)
}

@Composable
private fun ColumnScope.ExpandedWeather(spec: WidgetSpec) {
    val env = LocalWidgetEnvironment.current ?: return
    Big(220) { WeatherWidget(spec.copy(variant = "animated"), null) }
    val flow = remember(env) { env.weather() }
    val data by flow.collectAsState(WidgetData.Loading)
    val r = (data as? WidgetData.Ready)?.value ?: return
    val metric = env.weatherMetric
    Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        r.windKmh?.let { Text(stringResource(R.string.weather_wind, if (metric) WidgetFormat.number(it.toInt()) + " km/h" else WidgetFormat.number((it / 1.609).toInt()) + " mph"), style = Aura.typography.body, color = Aura.colors.onSurface) }
        r.humidity?.let { Text(stringResource(R.string.weather_humidity, WidgetFormat.percent(it.toFloat())), style = Aura.typography.body, color = Aura.colors.onSurface) }
    }
    Text(stringResource(R.string.weather_days), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.padding(top = 10.dp, bottom = 4.dp))
    r.days.take(7).forEach { d ->
        val date = runCatching { LocalDate.parse(d.dateIso) }.getOrNull()
        Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(date?.dayOfWeek?.getDisplayName(TextStyle.FULL, Locale.getDefault()) ?: d.dateIso, style = Aura.typography.body, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
            val cond = com.aura.core.system.weather.WeatherService.condition(d.code)
            Icon(conditionIcon(cond, true), conditionLabel(cond), Modifier.size(20.dp), tint = Aura.colors.primary)
            Spacer(Modifier.width(12.dp))
            Text(WidgetFormat.temperature(d.minC, metric) + " / " + WidgetFormat.temperature(d.maxC, metric), style = Aura.typography.label, color = Aura.colors.onSurface)
        }
    }
    Text(stringResource(R.string.weather_updated, relativeTime(r.fetchedMs)) + " · Open-Meteo", style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(top = 6.dp))
}

@Composable
private fun ColumnScope.ExpandedStorage() {
    val env = LocalWidgetEnvironment.current ?: return
    val context = LocalContext.current
    val volumes by env.storage.collectAsState()
    Text(stringResource(R.string.storage_volumes), style = Aura.typography.title, color = Aura.colors.onSurface)
    volumes.forEach { v ->
        Column(Modifier.fillMaxWidth().padding(vertical = 10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(if (v.removable) AuraIcons.SdCard else AuraIcons.Storage, null, Modifier.size(18.dp), tint = Aura.colors.primary)
                Spacer(Modifier.width(8.dp))
                Text(v.label, style = Aura.typography.label, color = Aura.colors.onSurface, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(stringResource(R.string.storage_of, WidgetFormat.bytes(context, v.usedBytes), WidgetFormat.bytes(context, v.totalBytes)), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
            }
            Spacer(Modifier.height(6.dp))
            LinearMeter(if (v.totalBytes > 0) v.usedBytes.toFloat() / v.totalBytes else 0f)
        }
        AuraDivider(inset = 0.dp)
    }
    Spacer(Modifier.height(8.dp))
    AuraButton(stringResource(R.string.expanded_open_files), onClick = { env.navigate(AuraDestination.Files, "storage") }, icon = AuraIcons.Folder)
}

@Composable
private fun ExpandedCategory(category: AppCategory) {
    val env = LocalWidgetEnvironment.current ?: return
    val all by env.apps.collectAsState()
    val apps = remember(all, category) { all.filter { env.category(it) == category }.sortedBy { env.appLabel(it).lowercase() } }
    LazyVerticalGrid(GridCells.Adaptive(84.dp), Modifier.fillMaxWidth().height(420.dp)) {
        items(apps, key = { it.key }) { app ->
            Column(Modifier.padding(6.dp).clip(RoundedCornerShape(16.dp)).launchesApp(app).padding(6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                AppIcon(app, 52.dp)
                Spacer(Modifier.height(4.dp))
                Text(env.appLabel(app), style = Aura.typography.caption, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
    AuraButton(stringResource(R.string.expanded_open_library), onClick = { env.navigate(AuraDestination.Library, "category:" + category.name.lowercase()) }, icon = AuraIcons.Library)
}
