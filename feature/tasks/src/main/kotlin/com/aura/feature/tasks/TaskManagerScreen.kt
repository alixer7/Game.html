package com.aura.feature.tasks

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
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
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTabs
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.design.material.auraSurface
import com.aura.core.model.theme.MotionCategory
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.TaskManagerTab
import com.aura.core.system.capability.CapabilityText
import kotlinx.coroutines.delay

/**
 * Aura's Task Manager: processes, live performance with history, app usage history, startup,
 * services and alerts. [argument] opens a part of it (see [TaskManagerController.handle]).
 */
@Composable
fun TaskManagerScreen(
    controller: TaskManagerController,
    modifier: Modifier = Modifier,
    argument: String? = null,
    argumentKey: Any? = null,
    bottomInset: Dp = 0.dp,
    onBack: () -> Unit,
) {
    LaunchedEffect(argument, argumentKey) { controller.handle(argument) }
    DisposableEffect(controller) {
        val handle = controller.attach()
        onDispose { handle.close() }
    }
    val pages by controller.pages.collectAsState()
    BackHandler(enabled = pages.isNotEmpty()) { controller.back() }
    var banner by remember { mutableStateOf<String?>(null) }
    val context = LocalContext.current
    LaunchedEffect(controller) {
        controller.messages.collect { m ->
            banner = when (m) {
                is TaskMessage.Done -> context.getString(doneText(m.action), m.label) + " · " + context.getString(viaText(m.via))
                is TaskMessage.Opened -> context.getString(screenText(m.screen))
                is TaskMessage.Needs -> context.getString(R.string.tm_msg_needs, context.getString(CapabilityText.title(m.capability)))
                is TaskMessage.Refused -> context.getString(reasonText(m.reason))
                is TaskMessage.Failed -> context.getString(R.string.tm_msg_failed, context.getString(actionTitle(m.action)), m.message.take(120))
            }
        }
    }
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val slide = Aura.motion.enabled(MotionCategory.Navigation)
    Box(modifier) {
        AnimatedContent(
            targetState = pages.size to pages.lastOrNull(),
            transitionSpec = {
                val forward = targetState.first >= initialState.first
                val dir = if (rtl) -1 else 1
                if (!slide) fadeIn() togetherWith fadeOut()
                else if (forward) (slideInHorizontally { dir * it / 5 } + fadeIn()) togetherWith (slideOutHorizontally { -dir * it / 10 } + fadeOut())
                else (slideInHorizontally { -dir * it / 10 } + fadeIn()) togetherWith (slideOutHorizontally { dir * it / 5 } + fadeOut())
            },
            contentKey = { (depth, page) -> depth to page },
            label = "tm-page",
        ) { (_, page) ->
            when (page) {
                null -> TaskHome(controller, bottomInset, onBack)
                is TaskPage.ResourceDetail -> ResourcePage(controller, page.resource, bottomInset) { controller.back() }
                is TaskPage.AppDetail -> AppDetailPage(controller, page.packageName, bottomInset) { controller.back() }
            }
        }
        ConfirmationDialog(controller)
        TaskBanner(banner, Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 16.dp)) { banner = null }
    }
}

@Composable
private fun TaskHome(controller: TaskManagerController, bottomInset: Dp, onBack: () -> Unit) {
    val tab by controller.tab.collectAsState()
    val access by controller.access.collectAsState()
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(
            stringResource(R.string.tm_title),
            subtitle = stringResource(
                when (access) {
                    AccessLevel.Standard -> R.string.tm_access_standard
                    AccessLevel.Shizuku -> R.string.tm_access_shizuku
                    AccessLevel.Root -> R.string.tm_access_root
                },
            ),
            onBack = onBack,
            actions = { AuraIconButton(AuraIcons.Refresh, stringResource(R.string.tm_refresh), { controller.refresh() }) },
        )
        val tabs = TaskManagerTab.entries
        AuraTabs(tabs.map { stringResource(tabTitle(it)) }, tabs.indexOf(tab), { controller.selectTab(tabs[it]) })
        Spacer(Modifier.height(6.dp))
        Box(Modifier.fillMaxWidth().weight(1f)) {
            when (tab) {
                TaskManagerTab.Processes -> ProcessesTab(controller, bottomInset)
                TaskManagerTab.Performance -> PerformanceTab(controller, bottomInset)
                TaskManagerTab.History -> HistoryTab(controller, bottomInset)
                TaskManagerTab.Startup -> StartupTab(controller, bottomInset)
                TaskManagerTab.Services -> ServicesTab(controller, bottomInset)
                TaskManagerTab.Alerts -> AlertsTab(controller, bottomInset)
            }
        }
    }
}

/** A scrolling page body with the Task Manager's spacing. */
@Composable
internal fun TaskList(bottomInset: Dp, modifier: Modifier = Modifier, state: LazyListState = rememberLazyListState(), content: LazyListScope.() -> Unit) {
    LazyColumn(
        modifier.fillMaxSize(), state = state,
        contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 4.dp, bottom = bottomInset + 32.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
        content = content,
    )
}

/** Explains what more access would show, with the way to get it. */
@Composable
internal fun AccessNote(text: String, modifier: Modifier = Modifier, actionText: String? = null, onAction: (() -> Unit)? = null) {
    AuraCard(modifier.fillMaxWidth(), role = MaterialRoles.CHIP, contentPadding = PaddingValues(14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconBadge(AuraIcons.Key, Aura.colors.secondary, size = 36.dp)
            Spacer(Modifier.size(12.dp))
            Column(Modifier.weight(1f)) {
                Text(text, style = Aura.typography.bodySmall, color = Aura.colors.onSurface)
                if (actionText != null && onAction != null) {
                    Spacer(Modifier.height(8.dp))
                    AuraButton(actionText, onAction, style = AuraButtonStyle.Tonal, compact = true)
                }
            }
        }
    }
}

@Composable
internal fun AppIcon(controller: TaskManagerController, packageName: String?, size: Dp) {
    val px = with(LocalDensity.current) { size.roundToPx() }
    var icon by remember(packageName) { mutableStateOf<ImageBitmap?>(null) }
    LaunchedEffect(packageName) { if (packageName != null) icon = controller.icon(packageName, px) }
    Box(Modifier.size(size).clip(RoundedCornerShape(size / 3.2f)).background(Aura.colors.primary.copy(alpha = 0.12f)), contentAlignment = Alignment.Center) {
        icon?.let { Image(it, null, Modifier.size(size)) } ?: Icon(if (packageName == null) AuraIcons.Cpu else AuraIcons.Apps, null, Modifier.size(size / 2), tint = Aura.colors.primary)
    }
}

@Composable
private fun ConfirmationDialog(controller: TaskManagerController) {
    val c by controller.confirmation.collectAsState()
    val pending = c ?: return
    AuraDialog(
        onDismissRequest = controller::dismissConfirmation,
        title = stringResource(R.string.tm_confirm_title, stringResource(actionTitle(pending.action)), pending.label),
        icon = AuraIcons.Warning,
        message = stringResource(reasonText(pending.reason)) + "\n\n" + stringResource(actionExplain(pending.action)),
        confirmText = stringResource(actionTitle(pending.action)),
        onConfirm = controller::confirm,
        danger = true,
    )
}

@Composable
private fun TaskBanner(text: String?, modifier: Modifier, onDone: () -> Unit) {
    LaunchedEffect(text) { if (text != null) { delay(3_500); onDone() } }
    AnimatedVisibility(text != null, modifier, enter = fadeIn() + slideInVertically { it / 2 }, exit = fadeOut()) {
        Text(
            text.orEmpty(), style = Aura.typography.bodySmall, color = Aura.colors.onSurface, textAlign = TextAlign.Center,
            modifier = Modifier.widthIn(max = 380.dp).padding(horizontal = 24.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.CHIP), Aura.theme.chipShape)
                .padding(horizontal = 18.dp, vertical = 10.dp).semantics { liveRegion = LiveRegionMode.Polite },
        )
    }
}
