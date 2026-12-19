package com.aura.feature.library

import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import com.aura.core.widgets.ContactAvatar
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.WidgetFormat
import com.aura.core.widgets.mimeColor
import com.aura.core.widgets.mimeIcon
import kotlinx.coroutines.delay

/** An Aura tool or an Android settings page that search can open. */
internal data class SettingEntry(@StringRes val title: Int, val keywords: String, val icon: String, val action: AuraAction)

/** Android settings pages are opened by the Settings feature through system intents ("system:…"). */
internal val settingEntries = listOf(
    SettingEntry(R.string.find_task_manager, "task manager processes cpu ram memory kill", "pulse", AuraAction.Navigate(AuraDestination.TaskManager)),
    SettingEntry(R.string.find_performance, "performance fps economy balanced ultra gpu thermal refresh", "gauge", AuraAction.Navigate(AuraDestination.Performance)),
    SettingEntry(R.string.find_startup, "startup autostart background boot", "bolt", AuraAction.Navigate(AuraDestination.Startup)),
    SettingEntry(R.string.find_studio, "design studio customize theme layers colors lighting materials motion", "palette", AuraAction.Navigate(AuraDestination.DesignStudio)),
    SettingEntry(R.string.find_themes, "themes theme library pearl obsidian aurora organic crystal living world", "layers", AuraAction.Navigate(AuraDestination.ThemeLibrary)),
    SettingEntry(R.string.find_wallpaper, "wallpaper background", "image", AuraAction.Navigate(AuraDestination.Wallpaper)),
    SettingEntry(R.string.find_widgets, "widgets", "widgets", AuraAction.Navigate(AuraDestination.Widgets)),
    SettingEntry(R.string.find_edge, "edge panel sidebar taskbar floating window split", "split", AuraAction.Navigate(AuraDestination.EdgePanelSettings)),
    SettingEntry(R.string.find_permissions, "permissions access capabilities shizuku root accessibility usage", "shield", AuraAction.Navigate(AuraDestination.Permissions)),
    SettingEntry(R.string.find_luma, "luma assistant voice ai chat", "luma", AuraAction.Navigate(AuraDestination.Luma)),
    SettingEntry(R.string.find_tools, "quick tools flashlight torch screenshot lock timer notes", "bolt", AuraAction.Navigate(AuraDestination.QuickTools)),
    SettingEntry(R.string.find_apps, "apps app manager uninstall storage", "apps", AuraAction.Navigate(AuraDestination.AppManager)),
    SettingEntry(R.string.find_about, "about version aura", "info", AuraAction.Navigate(AuraDestination.About)),
    SettingEntry(R.string.find_wifi, "wifi wi-fi internet network", "wifi", AuraAction.Navigate(AuraDestination.Settings, "system:wifi")),
    SettingEntry(R.string.find_bluetooth, "bluetooth headphones pair", "speaker", AuraAction.Navigate(AuraDestination.Settings, "system:bluetooth")),
    SettingEntry(R.string.find_display, "display brightness screen refresh rate dark", "sun", AuraAction.Navigate(AuraDestination.Settings, "system:display")),
    SettingEntry(R.string.find_sound, "sound volume ringtone vibration", "speaker", AuraAction.Navigate(AuraDestination.Settings, "system:sound")),
    SettingEntry(R.string.find_battery, "battery power saver charging", "battery", AuraAction.Navigate(AuraDestination.Settings, "system:battery")),
    SettingEntry(R.string.find_storage, "storage space cleanup", "storage", AuraAction.Navigate(AuraDestination.Settings, "system:storage")),
    SettingEntry(R.string.find_location, "location gps", "globe", AuraAction.Navigate(AuraDestination.Settings, "system:location")),
    SettingEntry(R.string.find_security, "security privacy lock screen password", "lock", AuraAction.Navigate(AuraDestination.Settings, "system:security")),
    SettingEntry(R.string.find_accessibility, "accessibility talkback font size", "hand", AuraAction.Navigate(AuraDestination.Settings, "system:accessibility")),
    SettingEntry(R.string.find_language, "language arabic english locale keyboard", "globe", AuraAction.Navigate(AuraDestination.Settings, "system:language")),
    SettingEntry(R.string.find_notifications, "notifications alerts", "bell", AuraAction.Navigate(AuraDestination.Settings, "system:notifications")),
    SettingEntry(R.string.find_defaults, "default apps launcher home dialer phone sms messages", "apps", AuraAction.Navigate(AuraDestination.Settings, "system:defaults")),
)

/**
 * Universal search: apps, contacts, files, Aura tools and Android settings, plus asking Luma. All
 * lookups are local; contacts and files appear only with their permissions, and their absence is
 * shown with a way to grant it.
 */
@Composable
fun SearchScreen(controller: LibraryController, initialQuery: String = "", modifier: Modifier = Modifier, bottomInset: Dp = 0.dp, onClose: () -> Unit) {
    val env = LocalWidgetEnvironment.current ?: return
    val sources = LocalSearchSources.current
    val navigator = LocalAuraNavigator.current
    val context = LocalContext.current
    val config by controller.config.collectAsState()
    val apps by env.apps.collectAsState()
    var query by rememberSaveable { mutableStateOf(initialQuery) }
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { runCatching { focus.requestFocus() } }

    val library = remember(apps, config.library) { LibraryModel.build(apps, config.library, null, env::category).filterNot { it.hidden } }
    val appHits = remember(library, query) { if (query.isBlank()) emptyList() else LibraryModel.search(library, query).take(8) }
    val settingHits = remember(query) {
        if (query.isBlank()) emptyList()
        else settingEntries.map { it to maxOf(SearchText.score(query, context.getString(it.title)), SearchText.score(query, it.keywords) / 2) }
            .filter { it.second > 0 }.sortedByDescending { it.second }.map { it.first }.take(6)
    }
    // Contacts and files are looked up after a short pause in typing.
    val contacts by produceState<List<ContactCard>?>(emptyList(), query, sources) {
        if (query.isBlank() || sources == null) { value = emptyList(); return@produceState }
        delay(180); value = sources.contacts(query, 6)
    }
    val files by produceState<List<MediaItem>?>(emptyList(), query, sources) {
        if (query.isBlank() || sources == null) { value = emptyList(); return@produceState }
        delay(220); value = sources.files(query, 8)
    }

    Column(modifier.fillMaxSize().statusBarsPadding()) {
        Row(Modifier.fillMaxWidth().padding(start = 4.dp, end = 16.dp, top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            AuraIconButton(AuraIcons.Back, stringResource(R.string.search_close), onClose)
            AuraSearchBar(
                query, { query = it }, Modifier.weight(1f), placeholder = stringResource(R.string.search_hint), focusRequester = focus,
                onSearch = { appHits.firstOrNull()?.let { env.launch(it.entry, null) } },
            )
        }
        if (query.isBlank()) {
            EmptyState(AuraIcons.Search, stringResource(R.string.search_empty_title), message = stringResource(R.string.search_empty_message))
            return@Column
        }
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = bottomInset + 20.dp)) {
            if (appHits.isNotEmpty()) {
                item("apps-h") { SectionHeader(stringResource(R.string.search_apps)) }
                item("apps") {
                    LazyRow(contentPadding = PaddingValues(horizontal = 12.dp)) {
                        items(appHits, key = { it.key }) { app -> AppOrb(app, 52.dp) { env.showAppActions(app.entry) } }
                    }
                }
            }
            item("contacts-h") { SectionHeader(stringResource(R.string.search_contacts)) }
            when (val list = contacts) {
                null -> item("contacts-perm") { PermissionRow(R.string.search_contacts_permission) { env.requestCapability(Capability.Contacts) } }
                else -> if (list.isEmpty()) item("contacts-none") { NoneRow() } else items(list, key = { "c" + it.id }) { contact ->
                    AuraListRow(
                        title = contact.name,
                        subtitle = contact.primaryNumber,
                        leading = { ContactAvatar(contact, 40.dp) },
                        trailing = {
                            contact.primaryNumber?.let { n -> AuraIconButton(AuraIcons.Phone, stringResource(R.string.search_call, contact.name), { env.dial(n) }, tint = Aura.colors.emerald) }
                        },
                        onClick = { env.openContact(contact) },
                    )
                }
            }
            item("files-h") { SectionHeader(stringResource(R.string.search_files)) }
            when (val list = files) {
                null -> item("files-perm") { PermissionRow(R.string.search_files_permission) { env.requestCapability(Capability.Media) } }
                else -> if (list.isEmpty()) item("files-none") { NoneRow() } else items(list, key = { "f" + it.uri }) { f ->
                    AuraListRow(
                        title = f.name,
                        subtitle = listOfNotNull(WidgetFormat.bytes(context, f.sizeBytes), f.relativePath?.trimEnd('/')).joinToString(" · "),
                        leading = { IconBadge(mimeIcon(f.mime), mimeColor(f.mime)) },
                        onClick = { env.openFile(f) },
                    )
                }
            }
            if (settingHits.isNotEmpty()) {
                item("settings-h") { SectionHeader(stringResource(R.string.search_settings)) }
                items(settingHits, key = { "s" + it.title }) { s ->
                    AuraListRow(
                        title = stringResource(s.title),
                        leading = { IconBadge(AuraIcons.named(s.icon), Aura.colors.primary) },
                        onClick = { navigator.perform(s.action) },
                    )
                }
            }
            item("luma") {
                Spacer(Modifier.height(8.dp))
                AuraListRow(
                    title = stringResource(R.string.search_ask_luma, query),
                    leading = { IconBadge(AuraIcons.Luma, Aura.colors.violet) },
                    onClick = { env.openLuma(query) },
                )
            }
        }
    }
}

@Composable
private fun PermissionRow(@StringRes text: Int, onGrant: () -> Unit) {
    AuraListRow(
        title = stringResource(text),
        leading = { IconBadge(AuraIcons.Lock, Aura.colors.warning) },
        trailing = { AuraButton(stringResource(R.string.library_allow), onGrant, style = AuraButtonStyle.Tonal, compact = true) },
        maxSubtitleLines = 2,
    )
}

@Composable
private fun NoneRow() {
    Text(stringResource(R.string.library_no_results), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 6.dp))
}
