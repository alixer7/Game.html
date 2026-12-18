package com.aura.core.design.components

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.background
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.DpOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.Popup
import androidx.compose.ui.window.PopupProperties
import com.aura.core.design.R
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles

/**
 * Dialog on the theme's dialog material. Used for confirmations; the sensitive-action approval
 * (calls, messages, deletions) uses [danger] to colour the confirm button.
 */
@Composable
fun AuraDialog(
    onDismissRequest: () -> Unit,
    title: String,
    modifier: Modifier = Modifier,
    icon: ImageVector? = null,
    message: String? = null,
    confirmText: String? = null,
    onConfirm: (() -> Unit)? = null,
    dismissText: String? = stringResource(R.string.aura_cancel),
    danger: Boolean = false,
    dismissOnOutside: Boolean = true,
    content: (@Composable ColumnScope.() -> Unit)? = null,
) {
    val theme = Aura.theme
    val c = theme.colors
    Dialog(onDismissRequest, DialogProperties(dismissOnClickOutside = dismissOnOutside, usePlatformDefaultWidth = false)) {
        Column(
            modifier
                .padding(24.dp)
                .widthIn(max = 460.dp)
                .fillMaxWidth()
                .auraSurface(theme.material(MaterialRoles.DIALOG), theme.dialogShape)
                .semantics { paneTitle = title }
                .padding(24.dp),
        ) {
            if (icon != null) {
                IconBadge(icon, if (danger) c.danger else c.primary, size = 48.dp)
                Spacer(Modifier.height(14.dp))
            }
            Text(title, style = theme.typography.headline.copy(color = c.onSurface))
            if (message != null) {
                Spacer(Modifier.height(8.dp))
                Text(message, style = theme.typography.body.copy(color = c.onSurfaceMuted))
            }
            if (content != null) {
                Spacer(Modifier.height(14.dp))
                Column(Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState()), content = content)
            }
            if (confirmText != null || dismissText != null) {
                Spacer(Modifier.height(22.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp, Alignment.End)) {
                    if (dismissText != null) AuraButton(dismissText, onDismissRequest, style = AuraButtonStyle.Ghost)
                    if (confirmText != null && onConfirm != null) AuraButton(confirmText, onConfirm, style = if (danger) AuraButtonStyle.Danger else AuraButtonStyle.Primary)
                }
            }
        }
    }
}

/** Bottom sheet whose surface is the theme's sheet material. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AuraBottomSheet(onDismissRequest: () -> Unit, modifier: Modifier = Modifier, skipPartiallyExpanded: Boolean = true, content: @Composable ColumnScope.() -> Unit) {
    val theme = Aura.theme
    val state = rememberModalBottomSheetState(skipPartiallyExpanded = skipPartiallyExpanded)
    ModalBottomSheet(
        onDismissRequest = onDismissRequest, sheetState = state, containerColor = Color.Transparent, contentColor = theme.colors.onSurface,
        tonalElevation = 0.dp, dragHandle = null, scrimColor = Color.Black.copy(alpha = if (theme.isDark) 0.5f else 0.28f),
    ) {
        Column(
            modifier.fillMaxWidth().auraSurface(theme.material(MaterialRoles.SHEET), theme.sheetShape)
                .windowInsetsPadding(WindowInsets.navigationBars).padding(bottom = 12.dp),
        ) {
            Box(Modifier.fillMaxWidth().padding(top = 10.dp, bottom = 6.dp), contentAlignment = Alignment.Center) {
                Box(Modifier.size(36.dp, 4.dp).clip(RoundedCornerShape(50)).background(theme.colors.outline.copy(alpha = 0.5f)))
            }
            content()
        }
    }
}

data class MenuEntry(
    val label: String,
    val icon: ImageVector? = null,
    val selected: Boolean = false,
    val danger: Boolean = false,
    val enabled: Boolean = true,
    val onClick: () -> Unit,
)

/** Anchored popup menu on the theme's menu material, scaling out of its anchor. */
@Composable
fun AuraDropdown(expanded: Boolean, onDismissRequest: () -> Unit, items: List<MenuEntry>, modifier: Modifier = Modifier, offset: DpOffset = DpOffset(12.dp, 0.dp)) {
    val theme = Aura.theme
    val c = theme.colors
    val visible = remember { MutableTransitionState(false) }
    visible.targetState = expanded
    if (!visible.currentState && !visible.targetState) return
    val density = androidx.compose.ui.platform.LocalDensity.current
    Popup(
        alignment = Alignment.TopEnd,
        offset = with(density) { androidx.compose.ui.unit.IntOffset(offset.x.roundToPx(), offset.y.roundToPx()) },
        onDismissRequest = onDismissRequest,
        properties = PopupProperties(focusable = true),
    ) {
        AnimatedVisibility(visible, enter = fadeIn(theme.motion.fade<Float>(140)) + scaleIn(theme.motion.spring<Float>(com.aura.core.model.theme.MotionCategory.Menus), 0.85f, TransformOrigin(1f, 0f)), exit = fadeOut(theme.motion.fade<Float>(100)) + scaleOut(targetScale = 0.9f, transformOrigin = TransformOrigin(1f, 0f))) {
            Column(
                modifier.widthIn(min = 200.dp, max = 320.dp).auraSurface(theme.material(MaterialRoles.MENU), RoundedCornerShape(20.dp)).padding(vertical = 6.dp)
                    .heightIn(max = 480.dp).verticalScroll(rememberScrollState()),
            ) {
                items.forEach { item ->
                    val fg = when { item.danger -> c.danger; item.selected -> c.primary; else -> c.onSurface }
                    AuraListRow(
                        title = item.label, enabled = item.enabled, selected = item.selected,
                        leading = item.icon?.let { { Icon(it, null, tint = fg) } },
                        trailing = if (item.selected) ({ Icon(AuraIcons.Check, null, tint = c.primary) }) else null,
                        onClick = if (item.enabled) item.onClick else null,
                        modifier = Modifier.heightIn(min = 48.dp),
                    )
                }
            }
        }
    }
}

/** Overflow button that opens a dropdown. */
@Composable
fun OverflowMenu(items: List<MenuEntry>, modifier: Modifier = Modifier) {
    val open = remember { androidx.compose.runtime.mutableStateOf(false) }
    Box(modifier) {
        AuraIconButton(AuraIcons.More, stringResource(R.string.aura_more), { open.value = true })
        AuraDropdown(open.value, { open.value = false }, items.map { e -> e.copy(onClick = { open.value = false; e.onClick() }) })
    }
}

/** Space between list sections. */
@Composable
fun VSpace(height: androidx.compose.ui.unit.Dp) = Spacer(Modifier.height(height))

@Composable
fun HSpace(width: androidx.compose.ui.unit.Dp) = Spacer(Modifier.width(width))
