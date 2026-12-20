package com.aura.feature.home

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.Column
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.expands
import com.aura.core.widgets.widgetTypeIcon
import com.aura.core.widgets.widgetTypeLabel
import kotlinx.coroutines.launch

/**
 * What can be done with one thing on the home screen: open or expand it, move and resize it,
 * restack it, send it to another page, edit it in the Design Studio, or remove it. A locked
 * layout hides the editing actions and offers to unlock instead.
 */
@Composable
internal fun LayerSheet(
    controller: HomeController,
    page: PageSpec,
    layer: LayerSpec,
    pages: List<PageSpec>,
    pageHeight: Float,
    locked: Boolean,
    onDismiss: () -> Unit,
    onExpand: () -> Unit,
    onArrange: () -> Unit,
) {
    val theme = Aura.theme
    val c = theme.colors
    val navigator = LocalAuraNavigator.current
    val env = LocalWidgetEnvironment.current
    val binder = LocalAppWidgetBinder.current
    val scope = rememberCoroutineScope()
    var confirmRemove by remember { mutableStateOf(false) }
    val apps by (env?.apps ?: remember { kotlinx.coroutines.flow.MutableStateFlow(emptyList()) }).collectAsState()
    val content = layer.content
    val entry = (content as? LayerContent.App)?.let { a -> apps.firstOrNull { it.packageName == a.packageName && (a.activity == null || it.activity == a.activity) } }
    val title = when (content) {
        is LayerContent.Widget -> widgetTypeLabel(content.widget.type)
        is LayerContent.App -> content.label?.takeIf { it.isNotBlank() } ?: entry?.let { env?.appLabel(it) } ?: content.packageName
        is LayerContent.AppWidget -> content.label.ifBlank { stringResource(R.string.layer_android_widget) }
        else -> layer.name
    }
    val icon: ImageVector = when (content) {
        is LayerContent.Widget -> widgetTypeIcon(content.widget.type)
        is LayerContent.App -> AuraIcons.Apps
        is LayerContent.AppWidget -> AuraIcons.Widgets
        else -> AuraIcons.Layers
    }

    AuraBottomSheet(onDismissRequest = onDismiss) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).navigationBarsPadding().padding(bottom = 12.dp)) {
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, top = 20.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                IconBadge(icon, c.primary)
                Spacer(Modifier.width(14.dp))
                Text(title, style = Aura.typography.title, color = c.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f).semantics { heading() })
            }

            if (content is LayerContent.Widget && content.widget.type.expands()) {
                ActionRow(stringResource(R.string.layer_expand), AuraIcons.Expand, onExpand)
            }
            if (content is LayerContent.App && entry != null && env != null) {
                ActionRow(stringResource(R.string.layer_open), AuraIcons.External) { onDismiss(); env.launch(entry, null) }
                ActionRow(stringResource(R.string.layer_app_actions), AuraIcons.More) { onDismiss(); env.showAppActions(entry) }
            }
            if (content is LayerContent.AppWidget && binder != null && controller.appWidgetHost?.canReconfigure(content.appWidgetId) == true) {
                ActionRow(stringResource(R.string.layer_reconfigure), AuraIcons.Tune) { onDismiss(); scope.launch { binder.reconfigure(content.appWidgetId) } }
            }

            if (locked) {
                AuraListRow(
                    title = stringResource(R.string.home_locked_title),
                    subtitle = stringResource(R.string.home_locked_message),
                    leading = { IconBadge(AuraIcons.Lock, c.onSurfaceMuted) },
                    trailing = { AuraButton(stringResource(R.string.home_unlock), { controller.setLocked(false) }, style = AuraButtonStyle.Tonal, compact = true) },
                    maxSubtitleLines = 2,
                )
            } else if (!layer.locked) {
                ActionRow(stringResource(R.string.layer_arrange), AuraIcons.Drag, onArrange)
                Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    AuraButton(stringResource(R.string.layer_smaller), { controller.scaleLayer(page.id, layer.id, 0.87f, pageHeight) }, Modifier.weight(1f), icon = AuraIcons.Minus, style = AuraButtonStyle.Tonal, compact = true)
                    AuraButton(stringResource(R.string.layer_bigger), { controller.scaleLayer(page.id, layer.id, 1.15f, pageHeight) }, Modifier.weight(1f), icon = AuraIcons.Plus, style = AuraButtonStyle.Tonal, compact = true)
                }
                ActionRow(stringResource(R.string.layer_front), AuraIcons.ChevronUp) { controller.bringToFront(page.id, layer.id); onDismiss() }
                ActionRow(stringResource(R.string.layer_back), AuraIcons.ChevronDown) { controller.sendToBack(page.id, layer.id); onDismiss() }
                pages.forEachIndexed { i, other ->
                    if (other.id != page.id) ActionRow(stringResource(R.string.layer_to_page, i + 1), AuraIcons.Next) {
                        controller.moveToPage(page.id, layer.id, other.id, pageHeight); onDismiss()
                    }
                }
            }
            ActionRow(stringResource(R.string.layer_edit_studio), AuraIcons.Palette) {
                onDismiss(); navigator.navigate(AuraDestination.DesignStudio, "layer:${page.id}:${layer.id}")
            }
            if (!locked && !layer.locked) {
                AuraListRow(
                    title = stringResource(if (confirmRemove) R.string.layer_remove_confirm else R.string.layer_remove),
                    leading = { IconBadge(AuraIcons.Trash, c.danger) },
                    onClick = {
                        if (confirmRemove) { controller.removeLayer(page.id, layer.id); onDismiss() } else confirmRemove = true
                    },
                )
            }
        }
    }
}

@Composable
private fun ActionRow(title: String, icon: ImageVector, onClick: () -> Unit) {
    AuraListRow(title = title, leading = { Icon(icon, null, Modifier.padding(8.dp), tint = Aura.colors.primary) }, onClick = onClick)
}

/**
 * What Home calls a widget, app tile or Android widget: the name the user gave it, or what it is
 * in the user's language (built-in themes use the widget type's key, such as "AppDock", as name).
 */
@Composable
internal fun homeLayerLabel(layer: LayerSpec): String {
    val own = layer.name.trim()
    return when (val c = layer.content) {
        is LayerContent.Widget -> own.takeIf { it.isNotEmpty() && it != c.widget.type.name } ?: widgetTypeLabel(c.widget.type)
        is LayerContent.App -> c.label?.takeIf { it.isNotBlank() } ?: own.ifEmpty { c.packageName.substringAfterLast('.') }
        is LayerContent.AppWidget -> c.label.ifBlank { own.ifEmpty { stringResource(R.string.layer_android_widget) } }
        else -> layer.name
    }
}
