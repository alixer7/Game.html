package com.aura.feature.settings

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.CommsTab
import com.aura.core.model.config.FileSort
import com.aura.core.model.config.FileViewMode
import com.aura.core.model.config.LanguagePref
import com.aura.core.model.config.WeatherSource
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.capability.Capability
import com.aura.core.system.privileged.ShizukuManager

/** Preferences of the integrated File manager and Phone & Messages, and their default-app roles. */
@Composable
internal fun IntegratedAppsPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val files = config.files
    val comms = config.comms
    SettingsPageScaffold(stringResource(R.string.set_integrated), onBack, bottomInset) {
        item {
            SettingsGroup(stringResource(R.string.set_files)) {
                ChipSetting(
                    stringResource(R.string.set_files_view), FileViewMode.entries, files.view,
                    { stringResource(when (it) { FileViewMode.List -> R.string.set_view_list; FileViewMode.Grid -> R.string.set_view_grid; FileViewMode.Gallery -> R.string.set_view_gallery; FileViewMode.Columns -> R.string.set_view_columns }) },
                    { v -> controller.update { it.copy(files = it.files.copy(view = v)) } },
                )
                ChipSetting(
                    stringResource(R.string.set_files_sort), FileSort.entries, files.sort,
                    { stringResource(when (it) { FileSort.Name -> R.string.set_sort_name; FileSort.Size -> R.string.set_fsort_size; FileSort.Modified -> R.string.set_fsort_modified; FileSort.Type -> R.string.set_fsort_type }) },
                    { s -> controller.update { it.copy(files = it.files.copy(sort = s)) } },
                )
                ToggleRow(stringResource(R.string.set_files_folders_first), files.foldersFirst, { on -> controller.update { it.copy(files = it.files.copy(foldersFirst = on)) } })
                ToggleRow(stringResource(R.string.set_files_hidden), files.showHidden, { on -> controller.update { it.copy(files = it.files.copy(showHidden = on)) } }, subtitle = stringResource(R.string.set_files_hidden_sub))
                ToggleRow(stringResource(R.string.set_trash), files.useTrash, { on -> controller.update { it.copy(files = it.files.copy(useTrash = on)) } }, subtitle = stringResource(R.string.set_trash_sub), icon = AuraIcons.Trash)
                ToggleRow(stringResource(R.string.set_files_confirm), files.confirmDelete, { on -> controller.update { it.copy(files = it.files.copy(confirmDelete = on)) } })
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_phone)) {
                RoleRow(stringResource(R.string.set_default_dialer), caps[Capability.DialerRole]?.granted == true) { controller.request(Capability.DialerRole) }
                RoleRow(stringResource(R.string.set_default_sms), caps[Capability.SmsRole]?.granted == true) { controller.request(Capability.SmsRole) }
                ChipSetting(
                    stringResource(R.string.set_phone_tab), CommsTab.entries, comms.defaultTab,
                    { stringResource(when (it) { CommsTab.Calls -> R.string.set_tab_calls; CommsTab.Messages -> R.string.set_tab_messages; CommsTab.Contacts -> R.string.set_tab_contacts; CommsTab.Favorites -> R.string.set_tab_favorites }) },
                    { t -> controller.update { it.copy(comms = it.comms.copy(defaultTab = t)) } },
                )
                ToggleRow(stringResource(R.string.set_phone_photos), comms.showPhotos, { on -> controller.update { it.copy(comms = it.comms.copy(showPhotos = on)) } })
                ToggleRow(stringResource(R.string.set_phone_group), comms.groupCallLog, { on -> controller.update { it.copy(comms = it.comms.copy(groupCallLog = on)) } }, subtitle = stringResource(R.string.set_phone_group_sub))
                ToggleRow(stringResource(R.string.set_delivery_reports), comms.deliveryReports, { on -> controller.update { it.copy(comms = it.comms.copy(deliveryReports = on)) } }, subtitle = stringResource(R.string.set_delivery_reports_sub), icon = AuraIcons.Message)
                ToggleRow(stringResource(R.string.set_phone_tones), comms.dtmfTones, { on -> controller.update { it.copy(comms = it.comms.copy(dtmfTones = on)) } }, icon = AuraIcons.Dialpad)
            }
        }
    }
}

@Composable
private fun RoleRow(title: String, held: Boolean, onRequest: () -> Unit) {
    AuraListRow(
        title,
        subtitle = stringResource(if (held) R.string.set_role_held else R.string.set_role_not_held),
        maxTitleLines = 2,
        leading = { IconBadge(AuraIcons.Shield, if (held) Aura.colors.success else Aura.colors.primary) },
        trailing = {
            if (held) StatusPill(stringResource(R.string.set_cap_on), Aura.colors.success, icon = AuraIcons.Check)
            else AuraButton(stringResource(R.string.set_make_default), onRequest, compact = true, style = AuraButtonStyle.Tonal)
        },
    )
}

/** Weather: consent first, then the place (a city or the phone's location) and units. */
@Composable
internal fun WeatherPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val search by controller.places.collectAsState()
    val weather = config.weather
    var query by remember { mutableStateOf("") }
    SettingsPageScaffold(stringResource(R.string.set_weather), onBack, bottomInset) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Column {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        IconBadge(AuraIcons.Cloud, Aura.colors.blue, size = 48.dp)
                        Spacer(Modifier.size(14.dp))
                        Text(stringResource(R.string.set_weather_title), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.weight(1f))
                    }
                    Spacer(Modifier.height(10.dp))
                    Text(stringResource(R.string.set_weather_privacy), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                }
            }
        }
        item {
            SettingsGroup(null) {
                ToggleRow(stringResource(R.string.set_weather_allow), weather.consented, controller::setWeatherConsent, icon = AuraIcons.Globe)
            }
        }
        if (weather.consented) {
            item {
                SettingsGroup(stringResource(R.string.set_weather_place)) {
                    SegmentedSetting(
                        stringResource(R.string.set_weather_source), WeatherSource.entries, weather.source,
                        { stringResource(if (it == WeatherSource.City) R.string.set_weather_city else R.string.set_weather_device) },
                        { s -> if (s == WeatherSource.Device) controller.useDeviceLocation() else controller.updateWeather { it.copy(source = WeatherSource.City) } },
                    )
                    if (weather.source == WeatherSource.Device) {
                        val granted = caps[Capability.Location]?.granted == true
                        Note(stringResource(if (granted) R.string.set_weather_device_ok else R.string.set_weather_device_needs), icon = if (granted) AuraIcons.Check else AuraIcons.Warning, color = if (granted) Aura.colors.success else Aura.colors.warning)
                        if (!granted) Box(Modifier.padding(start = 20.dp, bottom = 10.dp)) { AuraButton(stringResource(R.string.set_cap_allow), { controller.request(Capability.Location) }, compact = true) }
                    } else {
                        weather.city?.let { AuraListRow(it, subtitle = stringResource(R.string.set_weather_current), leading = { IconBadge(AuraIcons.Globe, Aura.colors.primary) }) }
                        AuraSearchBar(query, { query = it; controller.searchPlaces(it) }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), placeholder = stringResource(R.string.set_weather_search))
                        when (val s = search) {
                            PlaceSearch.Searching -> Box(Modifier.fillMaxWidth().padding(12.dp), contentAlignment = Alignment.Center) { LoadingDots() }
                            PlaceSearch.Failed -> Note(stringResource(R.string.set_weather_search_failed), icon = AuraIcons.Warning, color = Aura.colors.warning)
                            is PlaceSearch.Results -> if (s.places.isEmpty()) Note(stringResource(R.string.set_weather_no_places)) else s.places.forEach { p ->
                                AuraListRow(p.name, subtitle = p.country, onClick = { query = ""; controller.choosePlace(p) }, leading = { IconBadge(AuraIcons.Globe, Aura.colors.secondary) })
                            }
                            PlaceSearch.Idle -> Unit
                        }
                    }
                }
            }
            item {
                SettingsGroup(null) {
                    SegmentedSetting(
                        stringResource(R.string.set_weather_units), listOf(true, false), weather.metric,
                        { stringResource(if (it) R.string.set_celsius else R.string.set_fahrenheit) },
                        { m -> controller.updateWeather { it.copy(metric = m) } },
                    )
                }
            }
        }
        item { Note(stringResource(R.string.set_weather_attribution), Modifier.padding(top = 4.dp)) }
    }
}

/** Aura's language (Android 13+ per-app language) and the time format. */
@Composable
internal fun LanguagePage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val perApp = controller.perAppLanguage
    SettingsPageScaffold(stringResource(R.string.set_language), onBack, bottomInset) {
        item {
            SettingsGroup(stringResource(R.string.set_language_app)) {
                LanguagePref.entries.forEach { lang ->
                    val selected = config.general.language == lang
                    AuraListRow(
                        stringResource(languageLabel(lang)),
                        subtitle = if (lang == LanguagePref.System) stringResource(R.string.set_lang_system_sub) else null,
                        selected = selected, enabled = perApp || lang == LanguagePref.System,
                        modifier = Modifier.semantics { role = Role.RadioButton; this.selected = selected },
                        leading = { IconBadge(AuraIcons.Globe, if (selected) Aura.colors.primary else Aura.colors.onSurfaceMuted) },
                        trailing = { if (selected) Icon(AuraIcons.Check, null, tint = Aura.colors.primary) },
                        onClick = { controller.setLanguage(lang) },
                    )
                }
                if (!perApp) {
                    Note(stringResource(R.string.set_lang_follow_system), icon = AuraIcons.Info)
                    Box(Modifier.padding(start = 20.dp, bottom = 12.dp)) {
                        AuraButton(stringResource(R.string.sys_language), { controller.openSystemPage(SystemPage.Language) }, compact = true, style = AuraButtonStyle.Tonal)
                    }
                }
            }
        }
        item {
            SettingsGroup(null) {
                SegmentedSetting(
                    stringResource(R.string.set_clock_24h), listOf(null, false, true), config.general.use24h,
                    { stringResource(when (it) { null -> R.string.set_follow_system; false -> R.string.set_clock_12; true -> R.string.set_clock_24 }) },
                    { v -> controller.update { it.copy(general = it.general.copy(use24h = v)) } },
                )
            }
        }
    }
}

/** Shizuku and root: optional, for the few controls Android reserves for the system. */
@Composable
internal fun AdvancedPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val shizuku by controller.shizuku.collectAsState()
    val busy by controller.busy.collectAsState()
    SettingsPageScaffold(stringResource(R.string.set_advanced), onBack, bottomInset) {
        item { Note(stringResource(R.string.set_advanced_intro), icon = AuraIcons.Info) }
        item {
            SettingsGroup(stringResource(R.string.set_shizuku)) {
                val (status, color) = when (val s = shizuku) {
                    ShizukuManager.Status.NotInstalled -> stringResource(R.string.set_shizuku_not_installed) to Aura.colors.onSurfaceMuted
                    ShizukuManager.Status.NotRunning -> stringResource(R.string.set_shizuku_not_running) to Aura.colors.warning
                    is ShizukuManager.Status.PermissionRequired -> stringResource(R.string.set_shizuku_permission) to Aura.colors.warning
                    is ShizukuManager.Status.Unsupported -> stringResource(R.string.set_shizuku_old, s.version) to Aura.colors.danger
                    is ShizukuManager.Status.Ready -> stringResource(if (s.uid == 0) R.string.set_shizuku_ready_root else R.string.set_shizuku_ready_adb) to Aura.colors.success
                }
                AuraListRow(stringResource(R.string.set_shizuku_status), subtitle = status, maxSubtitleLines = 2, leading = { IconBadge(AuraIcons.Key, color) })
                Note(stringResource(R.string.set_shizuku_enables))
                Row(Modifier.padding(start = 20.dp, end = 20.dp, bottom = 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    when (shizuku) {
                        is ShizukuManager.Status.PermissionRequired -> AuraButton(stringResource(R.string.set_shizuku_grant), controller::requestShizuku, compact = true)
                        is ShizukuManager.Status.Ready -> Unit
                        else -> AuraButton(stringResource(if (shizuku == ShizukuManager.Status.NotInstalled) R.string.set_shizuku_get else R.string.set_shizuku_open), controller::openShizuku, compact = true, style = AuraButtonStyle.Tonal, icon = AuraIcons.External)
                    }
                }
                ToggleRow(stringResource(R.string.set_shizuku_use), config.privileged.useShizuku, controller::setUseShizuku)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_root)) {
                ToggleRow(stringResource(R.string.set_root_use), config.privileged.useRoot, controller::setRoot, subtitle = stringResource(R.string.set_root_sub), icon = AuraIcons.Lock, enabled = !busy)
                Note(stringResource(R.string.set_root_warning), icon = AuraIcons.Warning, color = Aura.colors.warning)
            }
        }
    }
}

/** Shortcuts into Android's own Settings, only for pages this device has. */
@Composable
internal fun SystemPagesPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val pages = remember { SystemPage.entries.filter { it in controller.availablePages() } }
    SettingsPageScaffold(stringResource(R.string.set_system), onBack, bottomInset, subtitle = stringResource(R.string.set_system_intro)) {
        pages.chunked(2).forEach { row ->
            item(key = row.first().key) {
                Row(Modifier.height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    row.forEach { p ->
                        AuraCard(Modifier.weight(1f).fillMaxHeight().heightIn(min = 96.dp), onClick = { controller.openSystemPage(p) }, onClickLabel = stringResource(systemPageTitle(p)), contentPadding = PaddingValues(14.dp)) {
                            Column {
                                IconBadge(systemPageIcon(p), Aura.colors.primary, size = 36.dp)
                                Spacer(Modifier.height(10.dp))
                                Text(stringResource(systemPageTitle(p)), style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            }
                        }
                    }
                    if (row.size == 1) Spacer(Modifier.weight(1f))
                }
            }
        }
    }
}
