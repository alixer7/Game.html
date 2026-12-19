package com.aura.feature.library

import android.content.pm.ShortcutInfo
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.widgets.AppIcon
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.categoryColor
import com.aura.core.widgets.categoryIcon
import com.aura.core.widgets.categoryLabel

/**
 * Everything that can be done with one app, from anywhere in Aura: its shortcuts, open, add to
 * home, favourite, spaces, rename, category, hide, App info and uninstall (which Android confirms).
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun AppActionsSheet(entry: AppEntry, controller: LibraryController, onDismiss: () -> Unit) {
    val env = LocalWidgetEnvironment.current ?: return
    val host = LocalLibraryHost.current
    val c = Aura.colors
    val config by controller.config.collectAsState()
    val prefs = config.library
    val app = remember(entry, prefs) { LibraryModel.build(listOf(entry), prefs, null, env::category).first() }
    val shortcuts = remember(entry, host) { runCatching { host?.shortcuts(entry) }.getOrNull().orEmpty().take(5) }
    var section by remember { mutableStateOf<String?>(null) }
    var newLabel by remember(app.label) { mutableStateOf(app.label) }

    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).navigationBarsPadding().padding(bottom = 12.dp)) {
            Row(Modifier.fillMaxWidth().padding(20.dp), verticalAlignment = Alignment.CenterVertically) {
                AppIcon(entry, 56.dp)
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f)) {
                    Text(app.label, style = Aura.typography.title, color = c.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Icon(categoryIcon(app.category), null, Modifier.size(14.dp), tint = categoryColor(app.category))
                        Spacer(Modifier.width(4.dp))
                        Text(categoryLabel(app.category), style = Aura.typography.caption, color = c.onSurfaceMuted)
                        if (!entry.mainProfile) {
                            Spacer(Modifier.width(8.dp))
                            Icon(AuraIcons.Briefcase, null, Modifier.size(14.dp), tint = c.onSurfaceMuted)
                            Text(" " + stringResource(R.string.actions_work_profile), style = Aura.typography.caption, color = c.onSurfaceMuted)
                        }
                    }
                    if (entry.suspended) Text(stringResource(R.string.actions_paused), style = Aura.typography.caption, color = c.warning)
                }
            }
            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AuraButton(stringResource(R.string.actions_open), { onDismiss(); env.launch(entry, null) }, Modifier.weight(1f), icon = AuraIcons.External, compact = true, enabled = !entry.suspended)
                if (host != null) AuraButton(stringResource(R.string.actions_add_home), { onDismiss(); host.addToHome(entry) }, Modifier.weight(1f), icon = AuraIcons.Home, style = AuraButtonStyle.Tonal, compact = true)
            }

            if (shortcuts.isNotEmpty() && host != null) {
                SectionHeader(stringResource(R.string.actions_shortcuts))
                shortcuts.forEach { s -> ShortcutRow(s) { onDismiss(); host.startShortcut(s, null) } }
            }

            SectionHeader(stringResource(R.string.actions_organize))
            ActionRow(
                stringResource(if (app.favorite) R.string.actions_unfavorite else R.string.actions_favorite),
                if (app.favorite) AuraIcons.StarFilled else AuraIcons.Star,
            ) { controller.toggleFavorite(entry.key) }
            ActionRow(stringResource(R.string.actions_spaces), AuraIcons.Layers) { section = if (section == "spaces") null else "spaces" }
            if (section == "spaces") {
                FlowRow(Modifier.padding(horizontal = 20.dp, vertical = 4.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    prefs.spaces.forEach { space ->
                        val inSpace = space.apps.any { entry.matches(it) }
                        AuraChip(space.name, inSpace, onClick = {
                            if (inSpace) space.apps.filter { entry.matches(it) }.forEach { controller.removeFromSpace(space.id, it) } else controller.addToSpace(space.id, entry.key)
                        }, icon = AuraIcons.named(space.icon), accent = Aura.theme.color(space.accent))
                    }
                }
            }
            ActionRow(stringResource(R.string.actions_rename), AuraIcons.Edit) { section = if (section == "rename") null else "rename" }
            if (section == "rename") {
                Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    AuraTextField(newLabel, { newLabel = it }, Modifier.weight(1f), placeholder = entry.label, onImeAction = { controller.rename(entry.key, newLabel); section = null })
                    Spacer(Modifier.width(8.dp))
                    AuraButton(stringResource(R.string.library_save), { controller.rename(entry.key, newLabel); section = null }, compact = true)
                }
                if (prefs.labels.containsKey(entry.key)) {
                    AuraButton(stringResource(R.string.actions_restore_name), { controller.rename(entry.key, null); section = null }, Modifier.padding(horizontal = 20.dp), style = AuraButtonStyle.Ghost, compact = true)
                }
            }
            ActionRow(stringResource(R.string.actions_category), categoryIcon(app.category)) { section = if (section == "category") null else "category" }
            if (section == "category") {
                FlowRow(Modifier.padding(horizontal = 20.dp, vertical = 4.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    AppCategory.entries.forEach { cat ->
                        AuraChip(categoryLabel(cat), cat == app.category, onClick = { controller.setCategory(entry.key, cat) }, icon = categoryIcon(cat), accent = categoryColor(cat))
                    }
                    AuraChip(stringResource(R.string.actions_category_auto), !prefs.categoryOverrides.containsKey(entry.key), onClick = { controller.setCategory(entry.key, null) }, icon = AuraIcons.Refresh)
                }
            }
            ActionRow(stringResource(if (app.hidden) R.string.actions_unhide else R.string.actions_hide), if (app.hidden) AuraIcons.Eye else AuraIcons.EyeOff) {
                controller.setHidden(entry.key, !app.hidden); onDismiss()
            }

            SectionHeader(stringResource(R.string.actions_system))
            if (host != null) ActionRow(stringResource(R.string.actions_app_info), AuraIcons.Info) { onDismiss(); host.openAppInfo(entry) }
            if (host != null && !entry.system) {
                AuraListRow(
                    title = stringResource(R.string.actions_uninstall),
                    subtitle = stringResource(R.string.actions_uninstall_note),
                    leading = { IconBadge(AuraIcons.Trash, c.danger) },
                    onClick = { onDismiss(); host.uninstall(entry) },
                )
            }
        }
    }
}

@Composable
private fun ActionRow(title: String, icon: ImageVector, onClick: () -> Unit) {
    AuraListRow(title = title, leading = { Icon(icon, null, Modifier.padding(8.dp), tint = Aura.colors.primary) }, onClick = onClick)
}

@Composable
private fun ShortcutRow(shortcut: ShortcutInfo, onClick: () -> Unit) {
    val host = LocalLibraryHost.current
    val px = with(LocalDensity.current) { 32.dp.roundToPx() }
    val icon by produceState<ImageBitmap?>(null, shortcut.id) { value = host?.shortcutIcon(shortcut, px) }
    AuraListRow(
        title = (shortcut.shortLabel ?: shortcut.longLabel ?: shortcut.id).toString(),
        leading = {
            val i = icon
            if (i != null) Image(i, null, Modifier.size(32.dp)) else Icon(AuraIcons.Bolt, null, Modifier.padding(4.dp), tint = Aura.colors.primary)
        },
        onClick = onClick,
    )
}
