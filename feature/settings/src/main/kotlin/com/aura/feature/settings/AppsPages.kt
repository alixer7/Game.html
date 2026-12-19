package com.aura.feature.settings

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import java.text.DateFormat
import java.util.Date

/** Every installed app: search, filters, and the way into each app's page. */
@Composable
internal fun AppsPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val apps by controller.appList.collectAsState()
    val query by controller.appQuery.collectAsState()
    val filter by controller.appFilter.collectAsState()
    val config by controller.config.collectAsState()
    SettingsPageScaffold(stringResource(R.string.set_apps), onBack, bottomInset, subtitle = stringResource(R.string.set_apps_count, apps.size)) {
        item {
            AuraSearchBar(query, controller::setAppQuery, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.set_apps_search))
            Spacer(Modifier.height(10.dp))
            Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AppFilter.entries.forEach { f ->
                    AuraChip(stringResource(filterLabel(f)), selected = f == filter, onClick = { controller.setAppFilter(f) })
                }
            }
        }
        if (apps.isEmpty()) {
            item { EmptyState(AuraIcons.Apps, stringResource(R.string.set_apps_none), Modifier.fillMaxWidth().padding(top = 32.dp)) }
        }
        items(apps, key = { it.key }) { entry ->
            val hidden = config.library.hidden.any { entry.matches(it) }
            AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(0.dp), onClick = { controller.openApp(entry) }, onClickLabel = entry.label) {
                AuraListRow(
                    config.library.labels[entry.key] ?: entry.label,
                    subtitle = entry.packageName,
                    leading = { AppIcon(controller, entry, 40.dp) },
                    trailing = {
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            if (!entry.mainProfile) StatusPill(stringResource(R.string.set_app_work), Aura.colors.blue)
                            if (hidden) StatusPill(stringResource(R.string.set_app_hidden), Aura.colors.onSurfaceMuted)
                            if (entry.suspended) StatusPill(stringResource(R.string.set_app_paused), Aura.colors.warning)
                        }
                    },
                )
            }
        }
    }
}

@Composable
internal fun AppIcon(controller: SettingsController, entry: AppEntry, size: Dp) {
    val px = with(LocalDensity.current) { size.roundToPx() }
    var icon by remember(entry.key) { mutableStateOf<ImageBitmap?>(null) }
    LaunchedEffect(entry.key) { icon = controller.icon(entry, px) }
    Box(Modifier.size(size).clip(RoundedCornerShape(size / 3.2f)).background(Aura.colors.primary.copy(alpha = 0.12f)), contentAlignment = Alignment.Center) {
        icon?.let { Image(it, null, Modifier.size(size)) } ?: Icon(AuraIcons.Apps, null, Modifier.size(size / 2), tint = Aura.colors.primary)
    }
}

/** One app: what Android reports about it, and what Aura can do with it. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun AppDetailPage(controller: SettingsController, key: String, onBack: () -> Unit, bottomInset: Dp) {
    val entry = remember(key) { controller.app(key) }
    val details by controller.details.collectAsState()
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    var confirmStop by remember { mutableStateOf(false) }
    var renaming by remember { mutableStateOf(false) }
    if (entry == null) {
        SettingsPageScaffold(stringResource(R.string.set_apps), onBack, bottomInset) {
            item { EmptyState(AuraIcons.Apps, stringResource(R.string.set_app_gone), Modifier.fillMaxWidth().padding(top = 48.dp)) }
        }
        return
    }
    val label = config.library.labels[entry.key] ?: entry.label
    val hidden = config.library.hidden.any { entry.matches(it) }
    val usageAccess = caps[Capability.UsageAccess]?.granted == true
    SettingsPageScaffold(label, onBack, bottomInset) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Column {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        AppIcon(controller, entry, 64.dp)
                        Spacer(Modifier.size(16.dp))
                        Column(Modifier.weight(1f)) {
                            Text(label, style = Aura.typography.headline, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            Text(entry.packageName, style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            details?.versionName?.let { Text(stringResource(R.string.set_app_version, it), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted) }
                        }
                    }
                    Spacer(Modifier.height(16.dp))
                    // Natural widths that wrap: long labels (Arabic, large fonts) never get cut.
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        AuraButton(stringResource(R.string.set_app_open), { controller.launch(entry) }, icon = AuraIcons.External, compact = true)
                        AuraButton(stringResource(R.string.set_app_info), { controller.openAppInfo(entry) }, icon = AuraIcons.Info, style = AuraButtonStyle.Tonal, compact = true)
                        if (!entry.system) AuraButton(stringResource(R.string.set_app_uninstall), { controller.uninstall(entry) }, icon = AuraIcons.Trash, style = AuraButtonStyle.Danger, compact = true)
                    }
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_app_usage)) {
                val d = details
                when {
                    d == null -> Box(Modifier.fillMaxWidth().padding(20.dp), contentAlignment = Alignment.Center) { LoadingDots() }
                    !usageAccess && d.appBytes == null -> {
                        Note(stringResource(R.string.set_app_usage_needs), icon = AuraIcons.Info)
                        Box(Modifier.padding(start = 20.dp, bottom = 12.dp)) {
                            AuraButton(stringResource(R.string.set_cap_allow), { controller.request(Capability.UsageAccess) }, compact = true, style = AuraButtonStyle.Tonal)
                        }
                    }
                    else -> {
                        val h = stringResource(R.string.set_unit_h)
                        val m = stringResource(R.string.set_unit_min)
                        val lt = stringResource(R.string.set_under_minute)
                        d.appBytes?.let { ValueLine(stringResource(R.string.set_app_size), formatBytes(it)) }
                        d.dataBytes?.let { ValueLine(stringResource(R.string.set_app_data), formatBytes(it)) }
                        d.cacheBytes?.let { ValueLine(stringResource(R.string.set_app_cache), formatBytes(it)) }
                        d.foregroundMs?.let { ValueLine(stringResource(R.string.set_app_screen_time), formatDuration(it, h, m, lt)) }
                        d.lastUsedMs?.takeIf { it > 0 }?.let { ValueLine(stringResource(R.string.set_app_last_used), DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT).format(Date(it))) }
                    }
                }
                details?.let { d ->
                    ValueLine(stringResource(R.string.set_app_permissions), stringResource(R.string.set_app_permissions_value, d.grantedPermissions, d.requestedPermissions))
                    ValueLine(stringResource(R.string.set_app_target), "API ${d.targetSdk}")
                    d.installedBy?.let { ValueLine(stringResource(R.string.set_app_installer), it) }
                }
                ValueLine(stringResource(R.string.set_app_installed), DateFormat.getDateInstance(DateFormat.MEDIUM).format(Date(entry.installedMs)))
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_app_in_aura)) {
                ToggleRow(stringResource(R.string.set_app_hide), hidden, { controller.setHidden(entry, it) }, subtitle = stringResource(R.string.set_app_hide_sub), icon = AuraIcons.EyeOff)
                NavRow(stringResource(R.string.set_app_rename), { renaming = true }, subtitle = label, icon = AuraIcons.Edit)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_app_control)) {
                NavRow(stringResource(R.string.set_app_force_stop), { confirmStop = true }, subtitle = stringResource(R.string.set_app_force_stop_sub), icon = AuraIcons.Power, accent = Aura.colors.danger)
                val bg = details?.backgroundAllowed
                if (bg != null) {
                    ToggleRow(stringResource(R.string.set_app_background), bg, { controller.setBackgroundAllowed(entry, it) }, subtitle = stringResource(R.string.set_app_background_sub), icon = AuraIcons.Battery)
                } else {
                    Note(stringResource(R.string.set_app_background_needs), icon = AuraIcons.Info)
                }
            }
        }
    }
    if (confirmStop) {
        AuraDialog(
            onDismissRequest = { confirmStop = false },
            title = stringResource(R.string.set_app_force_stop_title, label),
            icon = AuraIcons.Warning,
            message = stringResource(if (entry.system) R.string.set_app_force_stop_system else R.string.set_app_force_stop_body),
            confirmText = stringResource(R.string.set_app_force_stop),
            onConfirm = { confirmStop = false; controller.forceStop(entry) },
            dismissText = stringResource(R.string.set_cancel),
            danger = true,
        )
    }
    if (renaming) {
        var text by remember { mutableStateOf(label) }
        AuraDialog(
            onDismissRequest = { renaming = false },
            title = stringResource(R.string.set_app_rename),
            icon = AuraIcons.Edit,
            confirmText = stringResource(R.string.set_save),
            onConfirm = { renaming = false; controller.rename(entry, text) },
            dismissText = stringResource(R.string.set_cancel),
        ) {
            AuraTextField(text, { text = it.take(40) }, Modifier.fillMaxWidth(), placeholder = entry.label, singleLine = true)
            Spacer(Modifier.height(6.dp))
            Text(stringResource(R.string.set_app_rename_hint), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
        }
    }
}

private fun filterLabel(f: AppFilter): Int = when (f) {
    AppFilter.User -> R.string.set_filter_user
    AppFilter.System -> R.string.set_filter_system
    AppFilter.All -> R.string.set_filter_all
    AppFilter.Hidden -> R.string.set_filter_hidden
}
