package com.aura.feature.settings

import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.data.ThemeEntry
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraToggle
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.SliderRow
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.scene.ScenePreview
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.design.components.auraClickable
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.LibraryPresentation
import com.aura.core.model.config.LibrarySort
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.ModePreference
import com.aura.core.model.theme.NavBarStyle
import com.aura.core.model.theme.NavIndicator
import com.aura.core.model.theme.AppLaunchStyle
import com.aura.core.model.theme.ReduceMotionMode
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.runtime.remember

/** Theme, light and dark, navigation bar, status bar, motion and feel. */
@Composable
internal fun AppearancePage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val entries by controller.themeEntries.collectAsState()
    val navigator = LocalAuraNavigator.current
    val theme = config.theme
    fun editTheme(t: (com.aura.core.model.theme.ThemeSpec) -> com.aura.core.model.theme.ThemeSpec) = controller.update { it.copy(theme = t(it.theme)) }
    SettingsPageScaffold(stringResource(R.string.set_appearance), onBack, bottomInset) {
        item {
            SettingsGroup(stringResource(R.string.set_themes)) {
                LazyRow(contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    items(entries, key = { it.theme.id }) { e -> ThemeCard(e, selected = e.theme.id == theme.id) { controller.applyTheme(e.theme.id) } }
                }
                ToggleRow(
                    stringResource(R.string.set_keep_layout), config.general.keepLayoutOnThemeChange,
                    { on -> controller.update { it.copy(general = it.general.copy(keepLayoutOnThemeChange = on)) } },
                    subtitle = stringResource(if (config.general.keepLayoutOnThemeChange) R.string.set_keep_layout_on else R.string.set_keep_layout_off),
                    icon = AuraIcons.Layers,
                )
                NavRow(stringResource(R.string.set_open_studio), { navigator.navigate(AuraDestination.DesignStudio) }, subtitle = stringResource(R.string.set_open_studio_sub), icon = AuraIcons.Palette)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_look)) {
                SegmentedSetting(
                    stringResource(R.string.set_theme_mode), ModePreference.entries, theme.mode,
                    { stringResource(when (it) { ModePreference.System -> R.string.set_mode_system; ModePreference.Light -> R.string.set_mode_light; ModePreference.Dark -> R.string.set_mode_dark }) },
                    { m -> editTheme { it.copy(mode = m) } },
                )
                ChipSetting(
                    stringResource(R.string.set_card_art), CardArtStyle.entries, theme.cardArt,
                    { stringResource(when (it) { CardArtStyle.Artwork -> R.string.set_art_artwork; CardArtStyle.Glass -> R.string.set_art_glass; CardArtStyle.Minimal -> R.string.set_art_minimal; CardArtStyle.Poster -> R.string.set_art_poster }) },
                    { a -> editTheme { it.copy(cardArt = a) } },
                )
                ToggleRow(stringResource(R.string.set_system_wallpaper), theme.useSystemWallpaper, { on -> editTheme { it.copy(useSystemWallpaper = on) } }, subtitle = stringResource(R.string.set_system_wallpaper_sub), icon = AuraIcons.Image)
                ToggleRow(stringResource(R.string.set_status_bar), config.general.showStatusBar, { on -> controller.update { it.copy(general = it.general.copy(showStatusBar = on)) } }, icon = AuraIcons.ViewList)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_nav_bar)) {
                val nav = theme.nav
                ChipSetting(
                    stringResource(R.string.set_nav_style), NavBarStyle.entries, nav.style,
                    { stringResource(when (it) { NavBarStyle.FloatingPill -> R.string.set_nav_floating; NavBarStyle.Docked -> R.string.set_nav_docked; NavBarStyle.Minimal -> R.string.set_nav_minimal; NavBarStyle.Orbital -> R.string.set_nav_orbital }) },
                    { s -> editTheme { it.copy(nav = it.nav.copy(style = s)) } },
                )
                ChipSetting(
                    stringResource(R.string.set_nav_indicator), NavIndicator.entries, nav.indicator,
                    { stringResource(when (it) { NavIndicator.Glow -> R.string.set_ind_glow; NavIndicator.Pill -> R.string.set_ind_pill; NavIndicator.Dot -> R.string.set_ind_dot; NavIndicator.Underline -> R.string.set_ind_underline }) },
                    { i -> editTheme { it.copy(nav = it.nav.copy(indicator = i)) } },
                )
                ToggleRow(stringResource(R.string.set_nav_labels), config.navigation.showLabels, { on -> controller.update { it.copy(navigation = it.navigation.copy(showLabels = on)) } })
                ToggleRow(stringResource(R.string.set_nav_emphasize), config.navigation.emphasizeHome, { on -> controller.update { it.copy(navigation = it.navigation.copy(emphasizeHome = on)) } })
                SliderRow(stringResource(R.string.set_nav_height), nav.height, { v -> editTheme { it.copy(nav = it.nav.copy(height = v)) } }, valueRange = 56f..84f, valueLabel = { "${it.toInt()} dp" })
                SliderRow(stringResource(R.string.set_nav_icons), nav.iconScale, { v -> editTheme { it.copy(nav = it.nav.copy(iconScale = v)) } }, valueRange = 0.8f..1.3f, valueLabel = { "${(it * 100).toInt()}%" })
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_motion)) {
                SegmentedSetting(
                    stringResource(R.string.set_reduce_motion), ReduceMotionMode.entries, theme.motion.reduceMotion,
                    { stringResource(when (it) { ReduceMotionMode.FollowSystem -> R.string.set_follow_system; ReduceMotionMode.On -> R.string.set_on; ReduceMotionMode.Off -> R.string.set_off }) },
                    { m -> editTheme { it.copy(motion = it.motion.copy(reduceMotion = m)) } },
                    subtitle = stringResource(R.string.set_reduce_motion_sub),
                )
                SliderRow(stringResource(R.string.set_anim_speed), theme.motion.speed, { v -> editTheme { it.copy(motion = it.motion.copy(speed = v)) } }, valueRange = 0.5f..2f, valueLabel = { "%.1f×".format(it) })
                ChipSetting(
                    stringResource(R.string.set_app_opening), AppLaunchStyle.entries, theme.motion.appLaunch,
                    { stringResource(launchLabel(it)) }, { s -> editTheme { it.copy(motion = it.motion.copy(appLaunch = s)) } },
                    subtitle = stringResource(R.string.set_app_opening_sub),
                )
                SliderRow(stringResource(R.string.set_anim_intensity), theme.motion.intensity, { v -> editTheme { it.copy(motion = it.motion.copy(intensity = v)) } }, valueRange = 0f..1.5f)
                ToggleRow(stringResource(R.string.set_haptics), config.general.haptics, { on -> controller.update { it.copy(general = it.general.copy(haptics = on), navigation = it.navigation.copy(haptics = on)) } }, subtitle = stringResource(R.string.set_haptics_sub), icon = AuraIcons.Hand)
            }
        }
    }
}

/** A live miniature of a theme's home page, drawn with that theme's own colors and art. */
@Composable
internal fun ThemeCard(entry: ThemeEntry, selected: Boolean, onClick: () -> Unit) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    val shape = RoundedCornerShape(22.dp)
    val name = entry.theme.name
    Column(
        Modifier.width(112.dp).semantics { contentDescription = name; role = Role.RadioButton; this.selected = selected }
            .pressFeedback(source, PressFeedback.Scale).auraClickable(source, onClick),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(
            Modifier.size(112.dp, 196.dp).neonGlow(c.primary, shape, radius = 18.dp, intensity = 0.6f, enabled = selected).clip(shape)
                .border(if (selected) 2.dp else 1.dp, if (selected) c.primary else c.outline.copy(alpha = 0.35f), shape),
        ) {
            AuraTheme(entry.theme) {
                val page = entry.theme.scene.pages[entry.theme.scene.homePage.coerceIn(0, entry.theme.scene.pages.lastIndex)]
                Box(Modifier.fillMaxSize()) { ScenePreview(page, Modifier.fillMaxSize()) }
            }
            if (selected) {
                Box(Modifier.align(Alignment.TopEnd).padding(8.dp).size(24.dp).clip(CircleShape).neonGlow(c.primary, CircleShape, 8.dp), contentAlignment = Alignment.Center) {
                    Box(Modifier.fillMaxSize().clip(CircleShape).border(0.dp, c.primary, CircleShape))
                    Icon(AuraIcons.Check, null, Modifier.size(16.dp), tint = c.primary)
                }
            }
        }
        Spacer(Modifier.height(6.dp))
        Text(name, style = Aura.typography.label, color = if (selected) c.primary else c.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** Home screen, the long-press menu and the app library. */
@Composable
internal fun HomeAndMenuPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val menu = config.contextMenu
    val labels = menuLabels()
    SettingsPageScaffold(stringResource(R.string.set_home_menu), onBack, bottomInset) {
        item {
            SettingsGroup(stringResource(R.string.set_home)) {
                ToggleRow(stringResource(R.string.set_lock_layout), config.home.lockLayout, { on -> controller.update { it.copy(home = it.home.copy(lockLayout = on)) } }, subtitle = stringResource(R.string.set_lock_layout_sub), icon = AuraIcons.Lock)
                ToggleRow(stringResource(R.string.set_page_indicator), config.home.showPageIndicator, { on -> controller.update { it.copy(home = it.home.copy(showPageIndicator = on)) } }, icon = AuraIcons.More)
                ToggleRow(stringResource(R.string.set_search_bar), config.home.showSearchBar, { on -> controller.update { it.copy(home = it.home.copy(showSearchBar = on)) } }, icon = AuraIcons.Search)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_menu)) {
                ChipSetting(
                    stringResource(R.string.set_menu_style), listOf<MenuStyle?>(null) + MenuStyle.entries, menu.styleOverride,
                    { stringResource(menuStyleLabel(it)) }, controller::setMenuStyle, subtitle = stringResource(R.string.set_menu_style_sub),
                )
                ToggleRow(stringResource(R.string.set_menu_speed_theme), menu.speedOverride == null, { follow -> controller.setMenuSpeed(if (follow) null else 1f) })
                menu.speedOverride?.let { speed ->
                    SliderRow(stringResource(R.string.set_menu_speed), speed, { controller.setMenuSpeed(it) }, valueRange = 0.5f..2f, valueLabel = { "%.1f×".format(it) })
                }
                Note(stringResource(R.string.set_menu_items_sub))
                menu.items.forEachIndexed { i, item ->
                    MenuItemRow(
                        label = item.label?.takeIf { it.isNotBlank() } ?: labels[item.id] ?: item.id, icon = AuraIcons.named(item.icon), enabled = item.enabled,
                        canUp = i > 0, canDown = i < menu.items.lastIndex,
                        onToggle = { controller.setMenuItemEnabled(item.id, it) },
                        onUp = { controller.moveMenuItem(item.id, -1) }, onDown = { controller.moveMenuItem(item.id, 1) },
                    )
                }
                Box(Modifier.padding(start = 20.dp, top = 4.dp, bottom = 12.dp)) {
                    AuraButton(stringResource(R.string.set_menu_reset), controller::resetMenu, style = AuraButtonStyle.Ghost, compact = true, icon = AuraIcons.Refresh)
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_library)) {
                val lib = config.library
                ChipSetting(
                    stringResource(R.string.set_library_view), LibraryPresentation.entries, lib.presentation,
                    { stringResource(when (it) { LibraryPresentation.Cards -> R.string.set_lib_cards; LibraryPresentation.List -> R.string.set_lib_list; LibraryPresentation.Categories -> R.string.set_lib_categories; LibraryPresentation.Spaces -> R.string.set_lib_spaces; LibraryPresentation.Compact -> R.string.set_lib_compact }) },
                    { p -> controller.update { it.copy(library = it.library.copy(presentation = p)) } },
                )
                ChipSetting(
                    stringResource(R.string.set_library_sort), LibrarySort.entries, lib.sort,
                    { stringResource(when (it) { LibrarySort.Name -> R.string.set_sort_name; LibrarySort.MostUsed -> R.string.set_sort_most_used; LibrarySort.RecentlyUsed -> R.string.set_sort_recent; LibrarySort.RecentlyInstalled -> R.string.set_sort_installed }) },
                    { s -> controller.update { it.copy(library = it.library.copy(sort = s)) } },
                )
                SegmentedSetting(stringResource(R.string.set_library_columns), listOf(1, 2, 3), lib.columns.coerceIn(1, 3), { "$it" }, { n -> controller.update { it.copy(library = it.library.copy(columns = n)) } })
                ToggleRow(stringResource(R.string.set_library_usage), lib.showUsage, { on -> controller.update { it.copy(library = it.library.copy(showUsage = on)) } }, subtitle = stringResource(R.string.set_library_usage_sub))
                NavRow(stringResource(R.string.set_hidden_apps), { controller.setAppFilter(AppFilter.Hidden); controller.open(SettingsPage.Apps) }, subtitle = stringResource(R.string.set_hidden_apps_sub, lib.hidden.size), icon = AuraIcons.EyeOff)
            }
        }
    }
}

@Composable
private fun MenuItemRow(label: String, icon: androidx.compose.ui.graphics.vector.ImageVector, enabled: Boolean, canUp: Boolean, canDown: Boolean, onToggle: (Boolean) -> Unit, onUp: () -> Unit, onDown: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 2.dp, bottom = 2.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, Modifier.size(22.dp), tint = if (enabled) Aura.colors.primary else Aura.colors.onSurfaceMuted)
        Spacer(Modifier.width(14.dp))
        Text(label, style = Aura.typography.body, color = if (enabled) Aura.colors.onSurface else Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
        AuraIconButton(AuraIcons.ChevronUp, stringResource(R.string.set_move_up, label), onUp, enabled = canUp, size = 40.dp)
        AuraIconButton(AuraIcons.ChevronDown, stringResource(R.string.set_move_down, label), onDown, enabled = canDown, size = 40.dp)
        Spacer(Modifier.width(4.dp))
        AuraToggle(enabled, onToggle, contentDescription = label)
    }
}

@Composable
private fun menuLabels(): Map<String, String> = mapOf(
    "task_manager" to stringResource(R.string.set_menu_task_manager),
    "studio" to stringResource(R.string.set_menu_studio),
    "widgets" to stringResource(R.string.set_menu_widgets),
    "arrange" to stringResource(R.string.set_menu_arrange),
    "wallpaper" to stringResource(R.string.set_menu_wallpaper),
    "tools" to stringResource(R.string.set_menu_tools),
    "luma" to stringResource(R.string.set_menu_luma),
    "settings" to stringResource(R.string.set_menu_settings),
    "themes" to stringResource(R.string.set_menu_themes),
)

private fun menuStyleLabel(s: MenuStyle?): Int = when (s) {
    null -> R.string.set_menu_style_theme
    MenuStyle.Orbit -> R.string.set_menu_orbit
    MenuStyle.Bloom -> R.string.set_menu_bloom
    MenuStyle.Stack -> R.string.set_menu_stack
    MenuStyle.Arc -> R.string.set_menu_arc
    MenuStyle.Bubbles -> R.string.set_menu_bubbles
    MenuStyle.List -> R.string.set_menu_list
}
