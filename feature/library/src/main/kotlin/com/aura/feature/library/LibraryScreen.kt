package com.aura.feature.library

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyGridScope
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AppSpace
import com.aura.core.model.config.LibraryPresentation
import com.aura.core.model.config.LibrarySort
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppUsage
import com.aura.core.widgets.AppIcon
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.categoryColor
import com.aura.core.widgets.categoryIcon
import com.aura.core.widgets.categoryLabel
import com.aura.core.widgets.press

/**
 * The application library: the user's apps as large artwork cards, an alphabetical list,
 * category carousels, personal spaces or a compact grid, with favourites, sorting by name or real
 * usage, hidden apps and instant search that hands over to universal search.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun LibraryScreen(controller: LibraryController, modifier: Modifier = Modifier, bottomInset: Dp = 0.dp) {
    val env = LocalWidgetEnvironment.current ?: return
    val host = LocalLibraryHost.current
    val config by controller.config.collectAsState()
    val prefs = config.library
    val apps by env.apps.collectAsState()
    var query by rememberSaveable { mutableStateOf("") }
    var showHidden by rememberSaveable { mutableStateOf(false) }
    var newSpace by remember { mutableStateOf(false) }
    val needsUsage = prefs.showUsage || prefs.sort == LibrarySort.MostUsed || prefs.sort == LibrarySort.RecentlyUsed
    val usage by produceState<Map<String, AppUsage>?>(null, needsUsage, host, apps.size) { value = if (needsUsage) host?.usage() else null }
    val collator = remember { LibraryModel.collator() }
    val all = remember(apps, prefs, usage) { LibraryModel.build(apps, prefs, usage, env::category) }
    val visible = remember(all, showHidden) { all.filter { it.hidden == showHidden } }
    val sorted = remember(visible, prefs.sort, collator) { LibraryModel.sort(visible, prefs.sort, collator) }
    val favorites = remember(all, prefs.favorites) { LibraryModel.favorites(all.filterNot { it.hidden }, prefs.favorites) }
    val style = prefs.cardArt ?: config.theme.cardArt
    val actions: (LibraryApp) -> Unit = { env.showAppActions(it.entry) }

    Column(modifier.fillMaxSize()) {
        AuraTopBar(
            title = stringResource(if (showHidden) R.string.library_hidden_title else R.string.library_title),
            subtitle = pluralCount(sorted.size),
            onBack = if (showHidden) ({ showHidden = false }) else null,
        ) {
            PresentationMenu(prefs.presentation, controller::setPresentation)
            SortMenu(prefs.sort, controller::setSort)
            OverflowMenu(
                listOfNotNull(
                    MenuEntry(stringResource(R.string.library_show_hidden), AuraIcons.EyeOff, selected = showHidden) { showHidden = !showHidden },
                    MenuEntry(stringResource(R.string.library_show_usage), AuraIcons.Clock, selected = prefs.showUsage) { controller.setShowUsage(!prefs.showUsage) },
                    MenuEntry(stringResource(R.string.library_new_space), AuraIcons.Plus) { newSpace = true },
                ) + listOf(1, 2, 3).map { n -> MenuEntry(stringResource(R.string.library_columns, n), AuraIcons.ViewGrid, selected = prefs.columns == n) { controller.setColumns(n) } } +
                    (listOf<CardArtStyle?>(null) + CardArtStyle.entries).map { s -> MenuEntry(artLabel(s), AuraIcons.Image, selected = prefs.cardArt == s) { controller.setCardArt(s) } },
            )
        }
        AuraSearchBar(
            query, { query = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp),
            placeholder = stringResource(R.string.library_search),
            onSearch = { LibraryModel.search(sorted, query).firstOrNull()?.let { env.launch(it.entry, null) } },
        )
        Spacer(Modifier.height(8.dp))
        if (needsUsage && usage == null && host != null && (prefs.sort == LibrarySort.MostUsed || prefs.sort == LibrarySort.RecentlyUsed)) {
            AuraListRow(
                title = stringResource(R.string.library_usage_needed),
                leading = { IconBadge(AuraIcons.Clock, Aura.colors.warning) },
                trailing = { AuraButton(stringResource(R.string.library_allow), host::requestUsageAccess, style = AuraButtonStyle.Tonal, compact = true) },
                maxSubtitleLines = 2,
            )
        }
        val pad = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = bottomInset + 20.dp)
        when {
            all.isEmpty() -> EmptyState(AuraIcons.Apps, stringResource(R.string.library_loading))
            query.isNotBlank() -> SearchResults(LibraryModel.search(sorted, query), query, pad, actions) { env.navigate(AuraDestination.Search, query) }
            sorted.isEmpty() -> EmptyState(AuraIcons.EyeOff, stringResource(if (showHidden) R.string.library_no_hidden else R.string.library_empty))
            else -> when (prefs.presentation) {
                LibraryPresentation.Cards -> LazyVerticalGrid(
                    GridCells.Fixed(prefs.columns.coerceIn(1, 3)), Modifier.fillMaxSize(), contentPadding = pad,
                    horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(12.dp),
                ) {
                    favoritesHeader(if (showHidden) emptyList() else favorites, actions)
                    item(span = { GridItemSpan(maxLineSpan) }) { SectionTitle(stringResource(R.string.library_all_apps)) }
                    val ratio = when (prefs.columns) { 1 -> 2.7f; 2 -> 1.05f; else -> 0.8f }
                    items(sorted, key = { it.key }) { app ->
                        AppCard(app, style, prefs.showUsage, Modifier.fillMaxWidth().aspectRatio(ratio).animateItem(), onLongPress = { actions(app) })
                    }
                }
                LibraryPresentation.List -> LazyColumn(Modifier.fillMaxSize(), contentPadding = pad) {
                    if (prefs.sort == LibrarySort.Name) {
                        LibraryModel.alphabetSections(sorted).forEach { (letter, group) ->
                            stickyHeader(key = "h-$letter") { LetterHeader(letter) }
                            items(group, key = { it.key }) { app -> AppRow(app, prefs.showUsage, Modifier.animateItem(), actions) }
                        }
                    } else items(sorted, key = { it.key }) { app -> AppRow(app, prefs.showUsage, Modifier.animateItem(), actions) }
                }
                LibraryPresentation.Categories -> LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(top = 4.dp, bottom = bottomInset + 20.dp)) {
                    LibraryModel.byCategory(sorted).forEach { (category, group) ->
                        item(key = "c-${category.name}") { CategoryHeader(category, group.size) }
                        item(key = "r-${category.name}") {
                            LazyRow(contentPadding = PaddingValues(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                items(group, key = { it.key }) { app -> AppTileCard(app, Modifier.width(112.dp)) { actions(app) } }
                            }
                        }
                    }
                }
                LibraryPresentation.Spaces -> LazyColumn(Modifier.fillMaxSize(), contentPadding = pad, verticalArrangement = Arrangement.spacedBy(14.dp)) {
                    LibraryModel.bySpace(sorted, prefs.spaces).forEach { (space, group) ->
                        item(key = "s-${space?.id ?: "rest"}") { SpacePanel(space, group, sorted, controller, actions) }
                    }
                    item(key = "new-space") {
                        AuraButton(stringResource(R.string.library_new_space), { newSpace = true }, Modifier.fillMaxWidth(), icon = AuraIcons.Plus, style = AuraButtonStyle.Outline)
                    }
                }
                LibraryPresentation.Compact -> LazyVerticalGrid(GridCells.Adaptive(84.dp), Modifier.fillMaxSize(), contentPadding = pad) {
                    favoritesHeader(if (showHidden) emptyList() else favorites, actions)
                    items(sorted, key = { it.key }) { app -> AppOrb(app, 48.dp, Modifier.animateItem()) { actions(app) } }
                }
            }
        }
    }
    if (newSpace) SpaceDialog(null, onDismiss = { newSpace = false }) { name, icon, accent -> controller.createSpace(name, icon, accent); newSpace = false }
}

@Composable
private fun pluralCount(n: Int): String = androidx.compose.ui.res.pluralStringResource(R.plurals.library_count, n, n)

@Composable
private fun artLabel(style: CardArtStyle?): String = stringResource(
    when (style) {
        null -> R.string.library_art_theme
        CardArtStyle.Artwork -> R.string.library_art_artwork
        CardArtStyle.Glass -> R.string.library_art_glass
        CardArtStyle.Minimal -> R.string.library_art_minimal
        CardArtStyle.Poster -> R.string.library_art_poster
    },
)

@Composable
private fun PresentationMenu(current: LibraryPresentation, onSelect: (LibraryPresentation) -> Unit) {
    var open by remember { mutableStateOf(false) }
    val icon = presentationIcon(current)
    Box {
        AuraIconButton(icon, stringResource(R.string.library_presentation), { open = true })
        AuraDropdown(open, { open = false }, LibraryPresentation.entries.map { p ->
            MenuEntry(presentationLabel(p), presentationIcon(p), selected = p == current) { open = false; onSelect(p) }
        })
    }
}

private fun presentationIcon(p: LibraryPresentation): ImageVector = when (p) {
    LibraryPresentation.Cards -> AuraIcons.ViewCards
    LibraryPresentation.List -> AuraIcons.ViewList
    LibraryPresentation.Categories -> AuraIcons.Library
    LibraryPresentation.Spaces -> AuraIcons.Layers
    LibraryPresentation.Compact -> AuraIcons.ViewGrid
}

@Composable
private fun presentationLabel(p: LibraryPresentation): String = stringResource(
    when (p) {
        LibraryPresentation.Cards -> R.string.library_cards
        LibraryPresentation.List -> R.string.library_list
        LibraryPresentation.Categories -> R.string.library_categories
        LibraryPresentation.Spaces -> R.string.library_spaces
        LibraryPresentation.Compact -> R.string.library_compact
    },
)

@Composable
private fun SortMenu(current: LibrarySort, onSelect: (LibrarySort) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        AuraIconButton(AuraIcons.Sort, stringResource(R.string.library_sort), { open = true })
        AuraDropdown(open, { open = false }, LibrarySort.entries.map { s ->
            MenuEntry(
                stringResource(
                    when (s) {
                        LibrarySort.Name -> R.string.library_sort_name
                        LibrarySort.MostUsed -> R.string.library_sort_most_used
                        LibrarySort.RecentlyUsed -> R.string.library_sort_recent
                        LibrarySort.RecentlyInstalled -> R.string.library_sort_installed
                    },
                ),
                selected = s == current,
            ) { open = false; onSelect(s) }
        })
    }
}

private fun LazyGridScope.favoritesHeader(favorites: List<LibraryApp>, onLongPress: (LibraryApp) -> Unit) {
    if (favorites.isEmpty()) return
    item(span = { GridItemSpan(maxLineSpan) }, key = "favorites") {
        Column {
            SectionTitle(stringResource(R.string.library_favorites))
            LazyRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                items(favorites, key = { "f-" + it.key }) { app -> AppOrb(app, 56.dp) { onLongPress(app) } }
            }
        }
    }
}

@Composable
private fun SectionTitle(text: String) {
    Text(
        text, style = Aura.typography.label, color = Aura.colors.primary,
        modifier = Modifier.padding(start = 4.dp, top = 10.dp, bottom = 4.dp).semantics { heading() },
    )
}

@Composable
private fun LetterHeader(letter: String) {
    Box(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Text(
            letter, style = Aura.typography.title, color = Aura.colors.primary,
            modifier = Modifier.auraSurface(Aura.theme.material(MaterialRoles.CHIP), RoundedCornerShape(50)).padding(horizontal = 14.dp, vertical = 4.dp).semantics { heading() },
        )
    }
}

@Composable
internal fun AppRow(app: LibraryApp, showUsage: Boolean, modifier: Modifier = Modifier, onLongPress: (LibraryApp) -> Unit) {
    val c = Aura.colors
    Row(
        modifier.fillMaxWidth().launches(app, com.aura.core.model.scene.PressFeedback.Ripple) { onLongPress(app) }.padding(horizontal = 6.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        AppIcon(app.entry, 44.dp)
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(app.label, style = Aura.typography.body, color = c.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text((if (showUsage) usageText(app) else null) ?: categoryLabel(app.category), style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1)
        }
        if (app.favorite) Icon(AuraIcons.StarFilled, null, Modifier.size(16.dp), tint = c.warm)
        if (!app.entry.mainProfile) Icon(AuraIcons.Briefcase, null, Modifier.padding(start = 6.dp).size(16.dp), tint = c.onSurfaceMuted)
    }
}

@Composable
private fun CategoryHeader(category: AppCategory, count: Int) {
    val color = categoryColor(category)
    Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, top = 18.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        IconBadge(categoryIcon(category), color, size = 32.dp)
        Spacer(Modifier.width(10.dp))
        Text(categoryLabel(category), style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.weight(1f).semantics { heading() })
        Text(count.toString(), style = Aura.typography.label, color = Aura.colors.onSurfaceMuted)
    }
}

@Composable
private fun SearchResults(results: List<LibraryApp>, query: String, pad: PaddingValues, onLongPress: (LibraryApp) -> Unit, onEverywhere: () -> Unit) {
    LazyColumn(Modifier.fillMaxSize(), contentPadding = pad) {
        item(key = "everywhere") {
            AuraListRow(
                title = stringResource(R.string.library_search_everywhere, query),
                leading = { IconBadge(AuraIcons.Globe, Aura.colors.primary) },
                onClick = onEverywhere,
            )
        }
        if (results.isEmpty()) item(key = "none") { EmptyState(AuraIcons.Search, stringResource(R.string.library_no_results)) }
        items(results, key = { it.key }) { app -> AppRow(app, false, Modifier, onLongPress) }
    }
}

/**
 * A personal space: a lit panel with its apps, an "add apps" picker and rename/delete. The last
 * panel (space = null) holds the apps in no space.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SpacePanel(space: AppSpace?, apps: List<LibraryApp>, all: List<LibraryApp>, controller: LibraryController, onLongPress: (LibraryApp) -> Unit) {
    val theme = Aura.theme
    val c = theme.colors
    val accent = space?.let { theme.color(it.accent) } ?: c.onSurfaceMuted
    var expanded by rememberSaveable(space?.id) { mutableStateOf(space != null) }
    var adding by remember { mutableStateOf(false) }
    var renaming by remember { mutableStateOf(false) }
    val shown = if (expanded || apps.size <= 12) apps else apps.take(12)
    Column(
        Modifier.fillMaxWidth().auraSurface(theme.material(MaterialRoles.PANEL), RoundedCornerShape(28.dp))
            .border(1.dp, accent.copy(alpha = 0.35f), RoundedCornerShape(28.dp)).padding(14.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconBadge(space?.let { AuraIcons.named(it.icon) } ?: AuraIcons.Apps, accent, size = 36.dp)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(space?.name ?: stringResource(R.string.library_everything_else), style = Aura.typography.title, color = c.onSurface, modifier = Modifier.semantics { heading() })
                Text(pluralCount(apps.size), style = Aura.typography.caption, color = c.onSurfaceMuted)
            }
            if (space != null) {
                AuraIconButton(AuraIcons.Plus, stringResource(R.string.library_add_apps), { adding = true }, size = 40.dp, iconSize = 20.dp, tint = accent)
                OverflowMenu(listOf(
                    MenuEntry(stringResource(R.string.library_rename_space), AuraIcons.Edit) { renaming = true },
                    MenuEntry(stringResource(R.string.library_delete_space), AuraIcons.Trash, danger = true) { controller.deleteSpace(space.id) },
                ))
            }
        }
        if (apps.isEmpty() && space != null) {
            Text(stringResource(R.string.library_space_empty), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(vertical = 12.dp))
        } else {
            // A steady four-column grid, so short rows line up with the rows above them.
            Column(Modifier.fillMaxWidth().padding(top = 8.dp)) {
                shown.chunked(4).forEach { row ->
                    Row(Modifier.fillMaxWidth()) {
                        row.forEach { app -> Box(Modifier.weight(1f), contentAlignment = Alignment.TopCenter) { AppOrb(app, 50.dp) { onLongPress(app) } } }
                        repeat(4 - row.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
            if (apps.size > 12) {
                AuraButton(
                    stringResource(if (expanded) R.string.library_show_less else R.string.library_show_all, apps.size),
                    { expanded = !expanded }, Modifier.align(Alignment.CenterHorizontally), style = AuraButtonStyle.Ghost, compact = true,
                )
            }
        }
    }
    if (adding && space != null) {
        AppChooserDialog(
            title = stringResource(R.string.library_add_to, space.name),
            apps = all, chosen = apps.map { it.key }.toSet(),
            onDismiss = { adding = false },
        ) { key, chosen -> if (chosen) controller.addToSpace(space.id, key) else controller.removeFromSpace(space.id, key) }
    }
    if (renaming && space != null) {
        SpaceDialog(space, onDismiss = { renaming = false }) { name, icon, a -> controller.renameSpace(space.id, name); controller.setSpaceStyle(space.id, icon, a); renaming = false }
    }
}

@Composable
private fun AppChooserDialog(title: String, apps: List<LibraryApp>, chosen: Set<String>, onDismiss: () -> Unit, onToggle: (String, Boolean) -> Unit) {
    var filter by remember { mutableStateOf("") }
    var picked by remember { mutableStateOf(chosen) }
    AuraDialog(onDismissRequest = onDismiss, title = title, confirmText = stringResource(R.string.library_done), onConfirm = onDismiss, dismissText = null) {
        AuraSearchBar(filter, { filter = it }, Modifier.fillMaxWidth())
        LazyColumn(Modifier.fillMaxWidth().height(360.dp)) {
            items(LibraryModel.search(apps, filter), key = { it.key }) { app ->
                val on = app.key in picked
                AuraListRow(
                    title = app.label,
                    leading = { AppIcon(app.entry, 36.dp) },
                    trailing = { if (on) Icon(AuraIcons.Check, null, tint = Aura.colors.primary) },
                    selected = on,
                    onClick = { picked = if (on) picked - app.key else picked + app.key; onToggle(app.key, !on) },
                )
            }
        }
    }
}

private val spaceIcons = listOf("briefcase", "spark", "heart", "music", "globe", "leaf", "fire", "library", "camera", "message")
private val spaceAccents = listOf(ColorRole.Cyan, ColorRole.Violet, ColorRole.Emerald, ColorRole.Rose, ColorRole.Blue, ColorRole.Warm)

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SpaceDialog(space: AppSpace?, onDismiss: () -> Unit, onSave: (String, String, ColorRef) -> Unit) {
    val theme = Aura.theme
    var name by remember { mutableStateOf(space?.name ?: "") }
    var icon by remember { mutableStateOf(space?.icon ?: "spark") }
    var accent by remember { mutableStateOf(space?.accent ?: ColorRef.of(ColorRole.Cyan)) }
    AuraDialog(
        onDismissRequest = onDismiss,
        title = stringResource(if (space == null) R.string.library_new_space else R.string.library_rename_space),
        confirmText = stringResource(R.string.library_save),
        onConfirm = { if (name.isNotBlank()) onSave(name, icon, accent) },
    ) {
        AuraTextField(name, { name = it }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.library_space_name))
        Spacer(Modifier.height(12.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            spaceIcons.forEach { key ->
                val on = key == icon
                AuraIconButton(
                    AuraIcons.named(key), key, { icon = key }, size = 44.dp, iconSize = 22.dp, tint = theme.color(accent),
                    background = if (on) theme.color(accent).copy(alpha = 0.25f) else null, glow = on,
                )
            }
        }
        Spacer(Modifier.height(12.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            spaceAccents.forEach { role ->
                val ref = ColorRef.of(role)
                val color = theme.color(ref)
                val on = accent == ref
                Box(
                    Modifier.size(34.dp).background(color, androidx.compose.foundation.shape.CircleShape)
                        .border(if (on) 3.dp else 0.dp, theme.colors.onSurface.copy(alpha = if (on) 0.9f else 0f), androidx.compose.foundation.shape.CircleShape)
                        .press(role = androidx.compose.ui.semantics.Role.RadioButton) { accent = ref },
                )
            }
        }
    }
}
