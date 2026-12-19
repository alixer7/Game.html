package com.aura.feature.settings

import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.theme.Aura

/** A Settings page: the top bar with Back and a scrolling column of groups. */
@Composable
internal fun SettingsPageScaffold(
    title: String,
    onBack: () -> Unit,
    bottomInset: Dp,
    modifier: Modifier = Modifier,
    subtitle: String? = null,
    state: LazyListState = rememberLazyListState(),
    actions: @Composable RowScope.() -> Unit = {},
    content: LazyListScope.() -> Unit,
) {
    Column(modifier.fillMaxSize()) {
        AuraTopBar(title, subtitle = subtitle, onBack = onBack, actions = actions)
        LazyColumn(
            Modifier.fillMaxWidth().weight(1f), state = state,
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = bottomInset + 32.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
            content = content,
        )
    }
}

/** A titled card of rows. */
@Composable
internal fun SettingsGroup(title: String?, modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    Column(modifier.fillMaxWidth()) {
        if (title != null) SectionHeader(title, Modifier.padding(start = 0.dp))
        AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
            Column(Modifier.fillMaxWidth(), content = content)
        }
    }
}

/** A setting with a few mutually exclusive choices shown as a segmented control. */
@Composable
internal fun <T> SegmentedSetting(title: String, options: List<T>, selected: T, label: @Composable (T) -> String, onSelect: (T) -> Unit, subtitle: String? = null) {
    Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 10.dp)) {
        Text(title, style = Aura.typography.title, color = Aura.colors.onSurface)
        if (subtitle != null) Text(subtitle, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        Spacer(Modifier.size(8.dp))
        val labels = options.map { label(it) }
        AuraSegmented(labels, options.indexOf(selected).coerceAtLeast(0), { onSelect(options[it]) }, Modifier.fillMaxWidth())
    }
}

/** Formats numbers with the UI locale's digits, so Arabic shows the same digits as the strings around it. */
@Composable
internal fun localFormat(pattern: String, vararg args: Any): String =
    String.format(LocalConfiguration.current.locales[0], pattern, *args)

/** A setting with many choices shown as chips that wrap. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun <T> ChipSetting(title: String, options: List<T>, selected: T, label: @Composable (T) -> String, onSelect: (T) -> Unit, subtitle: String? = null) {
    Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 10.dp)) {
        Text(title, style = Aura.typography.title, color = Aura.colors.onSurface)
        if (subtitle != null) Text(subtitle, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        Spacer(Modifier.size(8.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            options.forEach { o -> AuraChip(label(o), selected = o == selected, onClick = { onSelect(o) }) }
        }
    }
}

/** A short explanation under a group, with an icon. */
@Composable
internal fun Note(text: String, modifier: Modifier = Modifier, icon: ImageVector? = null, color: Color = Aura.colors.onSurfaceMuted) {
    Row(modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp), verticalAlignment = Alignment.Top) {
        if (icon != null) {
            Icon(icon, null, Modifier.size(18.dp).padding(top = 1.dp), tint = color)
            Spacer(Modifier.width(10.dp))
        }
        Text(text, style = Aura.typography.bodySmall, color = color, modifier = Modifier.weight(1f))
    }
}

/** A label and its value on one line (About, app details). */
@Composable
internal fun ValueLine(label: String, value: String, modifier: Modifier = Modifier) {
    Row(modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 9.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f))
        Spacer(Modifier.width(12.dp))
        Text(value, style = Aura.typography.body, color = Aura.colors.onSurface)
    }
}

/** Human-readable byte sizes ("1.4 GB"). */
internal fun formatBytes(bytes: Long): String {
    if (bytes < 1024) return "$bytes B"
    val units = listOf("KB", "MB", "GB", "TB")
    var v = bytes / 1024.0
    var i = 0
    while (v >= 1024 && i < units.lastIndex) { v /= 1024; i++ }
    return if (v >= 100) "%.0f %s".format(v, units[i]) else "%.1f %s".format(v, units[i])
}

/** "3 h 12 min", "45 min", "under a minute". */
internal fun formatDuration(ms: Long, hours: String, minutes: String, lessThanMinute: String): String {
    val totalMin = ms / 60_000
    if (totalMin < 1) return lessThanMinute
    val h = totalMin / 60
    val m = totalMin % 60
    // format() rather than templates, so the digits follow the locale like the sizes beside them.
    return if (h > 0) "%d %s %d %s".format(h, hours, m, minutes) else "%d %s".format(m, minutes)
}
