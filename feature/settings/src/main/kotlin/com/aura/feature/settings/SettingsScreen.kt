package com.aura.feature.settings

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.CircleShape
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.background
import com.aura.core.data.LoadReport
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.ProgressRing
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import com.aura.core.system.capability.Capability
import com.aura.core.system.edge.EdgePanelHosting
import com.aura.core.system.capability.CapabilityText
import kotlinx.coroutines.delay

/**
 * Aura's Settings: an overview of live tiles and groups, search across every setting,
 * permission and Android page, and pages for each area. [argument] comes from navigation (see
 * [SettingsController.handle]); a new [argumentKey] applies the same argument again.
 */
@Composable
fun SettingsScreen(
    controller: SettingsController,
    modifier: Modifier = Modifier,
    bottomInset: Dp = 0.dp,
    argument: String? = null,
    argumentKey: Any? = argument,
) {
    val pages by controller.pages.collectAsState()
    val query by controller.query.collectAsState()
    var banner by remember { mutableStateOf<String?>(null) }
    val texts = SettingsTexts.remember()

    LaunchedEffect(argumentKey) { argument?.let(controller::handle) }
    LaunchedEffect(controller) { controller.messages.collect { banner = texts.describe(it) } }
    BackHandler(enabled = pages.isNotEmpty() || query.isNotEmpty()) { controller.back() }

    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val slide = Aura.motion.enabled(MotionCategory.Navigation)
    Box(modifier.fillMaxSize()) {
        AnimatedContent(
            targetState = pages.size to pages.lastOrNull(),
            transitionSpec = {
                val forward = targetState.first >= initialState.first
                val dir = if (rtl) -1 else 1
                if (!slide) fadeIn() togetherWith fadeOut()
                else if (forward) (slideInHorizontally { dir * it / 5 } + fadeIn()) togetherWith (slideOutHorizontally { -dir * it / 10 } + fadeOut())
                else (slideInHorizontally { -dir * it / 10 } + fadeIn()) togetherWith (slideOutHorizontally { dir * it / 5 } + fadeOut())
            },
            contentKey = { (depth, page) -> depth to page?.let { it::class } },
            label = "settings-page",
        ) { (_, page) ->
            val back = { controller.back(); Unit }
            when (page) {
                null -> Overview(controller, bottomInset)
                is SettingsPage.Permissions -> PermissionsPage(controller, page.focus, back, bottomInset)
                SettingsPage.Apps -> AppsPage(controller, back, bottomInset)
                is SettingsPage.AppDetail -> AppDetailPage(controller, page.key, back, bottomInset)
                SettingsPage.Appearance -> AppearancePage(controller, back, bottomInset)
                SettingsPage.HomeAndMenu -> HomeAndMenuPage(controller, back, bottomInset)
                SettingsPage.Performance -> PerformancePage(controller, back, bottomInset)
                SettingsPage.Assistant -> AssistantPage(controller, back, bottomInset)
                SettingsPage.Brain -> BrainPage(controller, back, bottomInset)
                SettingsPage.Abilities -> AbilitiesPage(controller, back, bottomInset)
                is SettingsPage.LumaSetup -> LumaSetupPage(controller, page.steps, back, bottomInset)
                SettingsPage.IntegratedApps -> IntegratedAppsPage(controller, back, bottomInset)
                SettingsPage.Weather -> WeatherPage(controller, back, bottomInset)
                SettingsPage.Language -> LanguagePage(controller, back, bottomInset)
                SettingsPage.Advanced -> AdvancedPage(controller, back, bottomInset)
                SettingsPage.Data -> DataPage(controller, back, bottomInset)
                SettingsPage.System -> SystemPagesPage(controller, back, bottomInset)
                SettingsPage.About -> AboutPage(controller, back, bottomInset)
                SettingsPage.EdgePanel -> EdgePanelPage(controller, back, bottomInset)
                SettingsPage.QuickTiles -> QuickTilesPage(controller, back, bottomInset)
            }
        }
        SettingsBanner(banner, Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 16.dp)) { banner = null }
    }
}

@Composable
private fun SettingsBanner(text: String?, modifier: Modifier, onDone: () -> Unit) {
    LaunchedEffect(text) { if (text != null) { delay(3_000); onDone() } }
    AnimatedVisibility(text != null, modifier, enter = fadeIn() + slideInVertically { it / 2 }, exit = fadeOut()) {
        Text(
            text.orEmpty(), style = Aura.typography.bodySmall, color = Aura.colors.onSurface, textAlign = TextAlign.Center,
            modifier = Modifier.widthIn(max = 360.dp).padding(horizontal = 24.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.CHIP), Aura.theme.chipShape)
                .padding(horizontal = 18.dp, vertical = 10.dp).semantics { liveRegion = LiveRegionMode.Polite },
        )
    }
}

/** The overview: a status hero, live tiles and grouped links, or search results while typing. */
@Composable
private fun Overview(controller: SettingsController, bottomInset: Dp) {
    val query by controller.query.collectAsState()
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val report by controller.loadReport.collectAsState()
    val reportText = report?.let { reportNote(it) }
    val entries = rememberSearchEntries(controller)
    val c = Aura.colors

    Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.statusBars)) {
        Text(
            stringResource(R.string.set_title), style = Aura.typography.headline, color = c.onBackground,
            modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 12.dp, bottom = 8.dp).semantics { heading() },
        )
        AuraSearchBar(query, controller::setQuery, Modifier.fillMaxWidth().padding(horizontal = 16.dp), placeholder = stringResource(R.string.set_search_hint))
        Spacer(Modifier.height(8.dp))
        if (query.isNotBlank()) {
            val results = remember(query, entries) { entries.filter { TextFold.matches(query, it.title + " " + it.section + " " + it.keywords) }.take(40) }
            if (results.isEmpty()) {
                EmptyState(AuraIcons.Search, stringResource(R.string.set_search_none), Modifier.fillMaxWidth().padding(top = 48.dp))
            } else {
                LazyColumn(Modifier.fillMaxWidth().weight(1f), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = bottomInset + 24.dp)) {
                    item {
                        AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                            Column {
                                results.forEach { e ->
                                    AuraListRow(e.title, overline = e.section, leading = { IconBadge(e.icon, c.primary) }, onClick = { controller.setQuery(""); e.open() })
                                }
                            }
                        }
                    }
                }
            }
            return@Column
        }

        val important = remember { listOf(Capability.HomeRole, Capability.PostNotifications, Capability.NotificationAccess, Capability.UsageAccess, Capability.Overlay, Capability.Contacts, Capability.Media) }
        val granted = important.count { caps[it]?.granted == true }
        val allGranted = Capability.entries.count { caps[it]?.granted == true }
        val isHome = caps[Capability.HomeRole]?.granted == true
        val edgeHosting by controller.edgePanel.collectAsState()
        val themeName = config.theme.name
        val models by controller.brain.installed.collectAsState()
        val providerLabel = brainLabel(controller.providerInUse(config.luma), models.find { it.file == config.luma.localModel.file })

        LazyColumn(
            Modifier.fillMaxWidth().weight(1f),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = bottomInset + 32.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            reportText?.let { (title, body) -> item { ReportCard(title, body) { controller.open(SettingsPage.Data) } } }
            item {
                StatusHero(
                    progress = granted / important.size.toFloat(), granted = granted, total = important.size, isHome = isHome,
                    onMakeHome = { controller.request(Capability.HomeRole) }, onPermissions = { controller.open(SettingsPage.Permissions()) },
                )
            }
            item {
                Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Tile(stringResource(R.string.set_appearance), themeName, AuraIcons.Palette, c.violet, Modifier.weight(1f)) { controller.open(SettingsPage.Appearance) }
                        Tile(stringResource(R.string.set_performance), stringResource(profileLabel(config.performance.profile)), AuraIcons.Gauge, c.emerald, Modifier.weight(1f)) { controller.open(SettingsPage.Performance) }
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Tile(stringResource(R.string.set_assistant), providerLabel, AuraIcons.Luma, c.cyan, Modifier.weight(1f)) { controller.open(SettingsPage.Assistant) }
                        Tile(stringResource(R.string.set_permissions), stringResource(R.string.set_allowed_of, allGranted, Capability.entries.size), AuraIcons.Shield, c.rose, Modifier.weight(1f)) { controller.open(SettingsPage.Permissions()) }
                    }
                }
            }
            item {
                SettingsGroup(stringResource(R.string.set_group_personal)) {
                    NavRow(stringResource(R.string.set_home_menu), { controller.open(SettingsPage.HomeAndMenu) }, subtitle = stringResource(R.string.set_home_menu_sub), icon = AuraIcons.Home)
                    NavRow(stringResource(R.string.set_language), { controller.open(SettingsPage.Language) }, subtitle = stringResource(languageLabel(config.general.language)), icon = AuraIcons.Globe)
                    NavRow(stringResource(R.string.set_weather), { controller.open(SettingsPage.Weather) }, subtitle = stringResource(if (config.weather.consented) R.string.set_on else R.string.set_off), icon = AuraIcons.Sun)
                }
            }
            item {
                SettingsGroup(stringResource(R.string.set_group_apps)) {
                    NavRow(stringResource(R.string.set_apps), { controller.open(SettingsPage.Apps) }, subtitle = stringResource(R.string.set_apps_sub), icon = AuraIcons.Apps)
                    NavRow(stringResource(R.string.set_integrated), { controller.open(SettingsPage.IntegratedApps) }, subtitle = stringResource(R.string.set_integrated_sub), icon = AuraIcons.Folder)
                    NavRow(
                        stringResource(R.string.set_edge), { controller.open(SettingsPage.EdgePanel) },
                        subtitle = stringResource(
                            when (edgeHosting) {
                                EdgePanelHosting.Off -> R.string.set_off
                                EdgePanelHosting.Accessibility, EdgePanelHosting.Overlay -> R.string.set_on
                                EdgePanelHosting.NeedsPermission -> R.string.set_edge_status_needs
                            },
                        ),
                        icon = AuraIcons.Layers,
                    )
                    NavRow(stringResource(R.string.set_tiles), { controller.open(SettingsPage.QuickTiles) }, subtitle = stringResource(R.string.set_tiles_sub), icon = AuraIcons.Sliders)
                }
            }
            item {
                SettingsGroup(stringResource(R.string.set_group_system)) {
                    NavRow(stringResource(R.string.set_advanced), { controller.open(SettingsPage.Advanced) }, subtitle = stringResource(R.string.set_advanced_sub), icon = AuraIcons.Key)
                    NavRow(stringResource(R.string.set_system), { controller.open(SettingsPage.System) }, subtitle = stringResource(R.string.set_system_sub), icon = AuraIcons.Settings)
                    NavRow(stringResource(R.string.set_data), { controller.open(SettingsPage.Data) }, subtitle = stringResource(R.string.set_data_sub), icon = AuraIcons.Archive)
                    NavRow(stringResource(R.string.set_about), { controller.open(SettingsPage.About) }, subtitle = stringResource(R.string.set_version, controller.about.versionName), icon = AuraIcons.Info)
                }
            }
        }
    }
}

@Composable
private fun StatusHero(progress: Float, granted: Int, total: Int, isHome: Boolean, onMakeHome: () -> Unit, onPermissions: () -> Unit) {
    val c = Aura.colors
    AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, onClick = onPermissions, onClickLabel = stringResource(R.string.set_permissions), contentPadding = PaddingValues(18.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            ProgressRing(progress, size = 76.dp, stroke = 7.dp, color = c.primary, secondColor = c.secondary) {
                Text(localFormat("%d/%d", granted, total), style = Aura.typography.title, color = c.onSurface)
            }
            Spacer(Modifier.size(16.dp))
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.set_hero_title), style = Aura.typography.title, color = c.onSurface)
                Text(stringResource(R.string.set_hero_body), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, maxLines = 3)
                Spacer(Modifier.height(10.dp))
                if (isHome) StatusPill(stringResource(R.string.set_is_home), c.success, icon = AuraIcons.Check)
                else AuraButton(stringResource(R.string.set_make_home), onMakeHome, icon = AuraIcons.Home, compact = true)
            }
        }
    }
}

@Composable
private fun Tile(title: String, value: String, icon: ImageVector, accent: Color, modifier: Modifier, onClick: () -> Unit) {
    AuraCard(modifier.heightIn(min = 118.dp), onClick = onClick, onClickLabel = title, contentPadding = PaddingValues(16.dp)) {
        Column {
            Box(Modifier.size(40.dp).clip(CircleShape).background(accent.copy(alpha = 0.18f)), contentAlignment = Alignment.Center) {
                Icon(icon, null, Modifier.size(22.dp), tint = accent)
            }
            Spacer(Modifier.height(12.dp))
            Text(title, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(value, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun ReportCard(title: String, body: String, onOpen: () -> Unit) {
    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
        Column {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(AuraIcons.Warning, null, Modifier.size(20.dp), tint = Aura.colors.warning)
                Spacer(Modifier.size(10.dp))
                Text(title, style = Aura.typography.title, color = Aura.colors.onSurface)
            }
            Spacer(Modifier.height(6.dp))
            Text(body, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
            Spacer(Modifier.height(10.dp))
            AuraButton(stringResource(R.string.set_data), onOpen, style = AuraButtonStyle.Tonal, compact = true, icon = AuraIcons.Archive)
        }
    }
}

/** What to tell the user about how the configuration was loaded (nothing when all went normally). */
@Composable
private fun reportNote(report: LoadReport): Pair<String, String>? = when (report) {
    is LoadReport.Recovered -> stringResource(R.string.set_report_recovered_title) to stringResource(R.string.set_report_recovered_body)
    is LoadReport.Reset -> stringResource(R.string.set_report_reset_title) to stringResource(R.string.set_report_reset_body)
    is LoadReport.FromNewerVersion -> stringResource(R.string.set_report_newer_title) to stringResource(R.string.set_report_newer_body)
    else -> null
}

/** A searchable setting, permission or Android page. */
internal data class SearchEntry(val title: String, val section: String, val keywords: String, val icon: ImageVector, val open: () -> Unit)

@Composable
private fun rememberSearchEntries(controller: SettingsController): List<SearchEntry> {
    val context = LocalContext.current
    val configuration = androidx.compose.ui.platform.LocalConfiguration.current
    return remember(controller, configuration) {
        val r = context.resources
        fun s(id: Int) = r.getString(id)
        val out = ArrayList<SearchEntry>()
        fun page(title: Int, section: Int, keywords: Int, icon: ImageVector, target: SettingsPage) =
            out.add(SearchEntry(s(title), s(section), s(keywords), icon) { controller.open(target) })
        val personal = R.string.set_group_personal
        val apps = R.string.set_group_apps
        val system = R.string.set_group_system
        page(R.string.set_appearance, personal, R.string.kw_appearance, AuraIcons.Palette, SettingsPage.Appearance)
        page(R.string.set_theme_mode, R.string.set_appearance, R.string.kw_theme_mode, AuraIcons.Moon, SettingsPage.Appearance)
        page(R.string.set_nav_bar, R.string.set_appearance, R.string.kw_nav_bar, AuraIcons.ViewCards, SettingsPage.Appearance)
        page(R.string.set_reduce_motion, R.string.set_appearance, R.string.kw_motion, AuraIcons.Motion, SettingsPage.Appearance)
        page(R.string.set_haptics, R.string.set_appearance, R.string.kw_haptics, AuraIcons.Hand, SettingsPage.Appearance)
        page(R.string.set_home_menu, personal, R.string.kw_home, AuraIcons.Home, SettingsPage.HomeAndMenu)
        page(R.string.set_menu_items, R.string.set_home_menu, R.string.kw_menu, AuraIcons.Spark, SettingsPage.HomeAndMenu)
        page(R.string.set_performance, personal, R.string.kw_performance, AuraIcons.Gauge, SettingsPage.Performance)
        page(R.string.set_language, personal, R.string.kw_language, AuraIcons.Globe, SettingsPage.Language)
        page(R.string.set_clock_24h, R.string.set_language, R.string.kw_clock, AuraIcons.Clock, SettingsPage.Language)
        page(R.string.set_weather, personal, R.string.kw_weather, AuraIcons.Sun, SettingsPage.Weather)
        page(R.string.set_assistant, personal, R.string.kw_assistant, AuraIcons.Luma, SettingsPage.Assistant)
        page(R.string.set_abilities, R.string.set_assistant, R.string.kw_abilities, AuraIcons.Spark, SettingsPage.Abilities)
        page(R.string.set_agent, R.string.set_assistant, R.string.kw_agent, AuraIcons.Hand, SettingsPage.Abilities)
        page(R.string.set_brain, R.string.set_assistant, R.string.kw_brain, AuraIcons.Cpu, SettingsPage.Brain)
        page(R.string.set_api_key, R.string.set_assistant, R.string.kw_api_key, AuraIcons.Key, SettingsPage.Brain)
        page(R.string.set_quiet_hours, R.string.set_assistant, R.string.kw_quiet, AuraIcons.Moon, SettingsPage.Assistant)
        page(R.string.set_apps, apps, R.string.kw_apps, AuraIcons.Apps, SettingsPage.Apps)
        page(R.string.set_integrated, apps, R.string.kw_integrated, AuraIcons.Folder, SettingsPage.IntegratedApps)
        page(R.string.set_edge, apps, R.string.kw_edge, AuraIcons.Layers, SettingsPage.EdgePanel)
        page(R.string.set_tiles, apps, R.string.kw_tiles, AuraIcons.Sliders, SettingsPage.QuickTiles)
        page(R.string.set_app_opening, R.string.set_appearance, R.string.kw_motion, AuraIcons.Motion, SettingsPage.Appearance)
        page(R.string.set_trash, R.string.set_integrated, R.string.kw_trash, AuraIcons.Trash, SettingsPage.IntegratedApps)
        page(R.string.set_delivery_reports, R.string.set_integrated, R.string.kw_delivery, AuraIcons.Message, SettingsPage.IntegratedApps)
        page(R.string.set_permissions, system, R.string.kw_permissions, AuraIcons.Shield, SettingsPage.Permissions())
        page(R.string.set_advanced, system, R.string.kw_advanced, AuraIcons.Key, SettingsPage.Advanced)
        page(R.string.set_system, system, R.string.kw_system, AuraIcons.Settings, SettingsPage.System)
        page(R.string.set_data, system, R.string.kw_data, AuraIcons.Archive, SettingsPage.Data)
        page(R.string.set_about, system, R.string.kw_about, AuraIcons.Info, SettingsPage.About)
        Capability.entries.forEach { cap ->
            out.add(SearchEntry(s(CapabilityText.title(cap)), s(R.string.set_permissions), s(CapabilityText.enables(cap)), AuraIcons.Shield) { controller.open(SettingsPage.Permissions(cap)) })
        }
        val available = controller.availablePages()
        SystemPage.entries.filter { it in available }.forEach { p ->
            out.add(SearchEntry(s(systemPageTitle(p)), s(R.string.set_system), "", systemPageIcon(p)) { controller.openSystemPage(p) })
        }
        out
    }
}
