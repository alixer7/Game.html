package com.aura.luma.ui

import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.unit.dp
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.proactive.Severity
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.MaterialRoles
import kotlinx.coroutines.delay

private val UserShape = RoundedCornerShape(22.dp, 22.dp, 6.dp, 22.dp)
private val LumaShape = RoundedCornerShape(22.dp, 22.dp, 22.dp, 6.dp)

@Composable
internal fun UserBubble(item: ChatItem.User, modifier: Modifier = Modifier) {
    val c = Aura.colors
    val material = Aura.theme.material(MaterialRoles.BUBBLE).let { it.copy(tint = ColorRef.Primary, tintStrength = (it.tintStrength + 0.25f).coerceAtMost(0.85f)) }
    Box(modifier.fillMaxWidth(), contentAlignment = Alignment.CenterEnd) {
        Row(
            Modifier.widthIn(max = 300.dp).auraSurface(material, UserShape).padding(horizontal = 14.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            if (item.spoken) {
                Icon(AuraIcons.Mic, stringResource(R.string.luma_spoken), Modifier.size(14.dp), tint = c.onSurfaceMuted)
                Spacer(Modifier.width(6.dp))
            }
            Text(item.text, style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content))
        }
    }
}

@Composable
internal fun LumaBubble(text: String, modifier: Modifier = Modifier, footer: @Composable () -> Unit = {}) {
    val c = Aura.colors
    Row(modifier.fillMaxWidth(), verticalAlignment = Alignment.Bottom) {
        IconBadge(AuraIcons.Luma, c.primary, size = 28.dp)
        Spacer(Modifier.width(8.dp))
        Column(Modifier.widthIn(max = 300.dp).auraSurface(Aura.theme.material(MaterialRoles.BUBBLE), LumaShape).padding(horizontal = 14.dp, vertical = 10.dp)) {
            Text(text, style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content))
            footer()
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun QuestionCard(item: ChatItem.Question, modifier: Modifier = Modifier, onChoose: (Int) -> Unit) {
    Column(modifier.fillMaxWidth()) {
        LumaBubble(item.text)
        Spacer(Modifier.height(8.dp))
        FlowRow(
            Modifier.padding(start = 36.dp).alpha(if (item.closed && item.chosen == null) 0.5f else 1f),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            item.options.forEachIndexed { i, option ->
                AuraChip(option, selected = item.chosen == i, onClick = { if (!item.closed) onChoose(i) })
            }
        }
    }
}

@Composable
internal fun ApprovalCard(item: ChatItem.Approval, texts: LumaTexts, modifier: Modifier = Modifier, onApprove: () -> Unit, onDeny: () -> Unit) {
    val c = Aura.colors
    val accent = when (item.decision) {
        null -> c.warning
        Decision.Approved -> c.success
        Decision.Denied -> c.onSurfaceMuted
        Decision.Expired -> c.warning
    }
    val remaining by produceState(item.expiresAtMs - System.currentTimeMillis(), item.decision, item.expiresAtMs) {
        while (item.decision == null && value > 0) {
            delay(1000)
            value = item.expiresAtMs - System.currentTimeMillis()
        }
    }
    val shape = Aura.theme.cardShape
    Column(
        modifier.fillMaxWidth().padding(start = 36.dp)
            .auraSurface(Aura.theme.material(MaterialRoles.CARD), shape)
            .border(1.dp, accent.copy(alpha = 0.45f), shape)
            .padding(14.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconBadge(actionIcon(item.action), accent, size = 36.dp)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(texts.action(item.action), style = Aura.typography.title.copy(color = c.onSurface))
                texts.detail(item.action)?.let { Text(it, style = Aura.typography.bodySmall.copy(color = c.onSurfaceMuted, textDirection = TextDirection.Content)) }
            }
        }
        val body = (item.action as? Action.SendMessage)?.body
        if (body != null) {
            Spacer(Modifier.height(10.dp))
            Text(
                "“$body”",
                Modifier.fillMaxWidth().auraSurface(Aura.theme.material(MaterialRoles.BUBBLE), RoundedCornerShape(14.dp)).padding(12.dp),
                style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content),
            )
        }
        Spacer(Modifier.height(8.dp))
        Text(item.text, style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content))
        Spacer(Modifier.height(10.dp))
        when (item.decision) {
            null -> {
                Text(
                    stringResource(if (item.voiceAllowed) R.string.luma_voice_ok else R.string.luma_tap_only) + "  " +
                        stringResource(R.string.luma_expires_in, clock(remaining)),
                    style = Aura.typography.caption.copy(color = c.onSurfaceMuted),
                )
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    AuraButton(stringResource(R.string.luma_deny), onDeny, Modifier.weight(1f), style = AuraButtonStyle.Outline)
                    AuraButton(stringResource(R.string.luma_approve), onApprove, Modifier.weight(1f), icon = AuraIcons.Check)
                }
            }
            Decision.Approved -> StatusPill(stringResource(R.string.luma_approved), accent, icon = AuraIcons.Check)
            Decision.Denied -> StatusPill(stringResource(R.string.luma_denied), accent, icon = AuraIcons.Close)
            Decision.Expired -> StatusPill(stringResource(R.string.luma_expired), accent, icon = AuraIcons.Clock)
        }
    }
}

@Composable
internal fun TaskCard(item: ChatItem.Task, texts: LumaTexts, modifier: Modifier = Modifier) {
    val c = Aura.colors
    val failed = item.steps.any { it.status == StepStatus.Failed }
    val progress = if (item.finished && failed) stringResource(R.string.luma_task_stopped, item.completed, item.steps.size)
    else stringResource(R.string.luma_task_progress, item.completed, item.steps.size)
    Column(
        modifier.fillMaxWidth().padding(start = 36.dp)
            .auraSurface(Aura.theme.material(MaterialRoles.CARD), Aura.theme.cardShape)
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Text(progress, style = Aura.typography.label.copy(color = if (failed) c.danger else if (item.finished) c.success else c.primary))
        item.steps.forEach { s ->
            val (icon, color) = when (s.status) {
                StepStatus.Waiting -> AuraIcons.Clock to c.onSurfaceMuted
                StepStatus.Running -> AuraIcons.Pulse to c.primary
                StepStatus.Approval -> AuraIcons.Lock to c.warning
                StepStatus.Done -> AuraIcons.Check to c.success
                StepStatus.Failed -> AuraIcons.Close to c.danger
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(icon, null, Modifier.size(18.dp), tint = color)
                Spacer(Modifier.width(10.dp))
                Text(
                    texts.action(s.action),
                    Modifier.weight(1f),
                    style = Aura.typography.bodySmall.copy(color = if (s.status == StepStatus.Waiting) c.onSurfaceMuted else c.onSurface),
                )
            }
        }
    }
}

@Composable
internal fun NoticeCard(item: ChatItem.Notice, texts: LumaTexts, modifier: Modifier = Modifier, onAccept: () -> Unit) {
    val c = Aura.colors
    val color = when (item.severity) {
        Severity.Info -> c.primary
        Severity.Low -> c.cyan
        Severity.Medium -> c.warning
        Severity.High -> c.warm
        Severity.Critical -> c.danger
    }
    Row(
        modifier.fillMaxWidth().padding(start = 36.dp)
            .auraSurface(Aura.theme.material(MaterialRoles.CARD), Aura.theme.cardShape)
            .padding(14.dp),
        verticalAlignment = Alignment.Top,
    ) {
        IconBadge(noticeIcon(item.kind), color, size = 36.dp)
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text(item.text, style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content))
            item.suggestion?.let { s ->
                Spacer(Modifier.height(10.dp))
                if (item.accepted) StatusPill(stringResource(R.string.luma_accepted), c.success, icon = AuraIcons.Check)
                else AuraButton(texts.action(s), onAccept, style = AuraButtonStyle.Tonal, compact = true)
            }
        }
    }
}

@Composable
internal fun PermissionCard(item: ChatItem.Permission, texts: LumaTexts, modifier: Modifier = Modifier, onAllow: () -> Unit) {
    val c = Aura.colors
    Row(
        modifier.fillMaxWidth().padding(start = 36.dp)
            .auraSurface(Aura.theme.material(MaterialRoles.CARD), Aura.theme.cardShape)
            .padding(14.dp)
            .semantics { contentDescription = texts.capability(item.capability) },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconBadge(AuraIcons.Shield, if (item.granted) c.success else c.warning, size = 36.dp)
        Spacer(Modifier.width(10.dp))
        Text(stringResource(R.string.luma_needs, texts.capability(item.capability)), Modifier.weight(1f), style = Aura.typography.body.copy(color = c.onSurface))
        Spacer(Modifier.width(8.dp))
        if (item.granted) StatusPill(stringResource(R.string.luma_allowed), c.success, icon = AuraIcons.Check)
        else AuraButton(stringResource(R.string.luma_allow), onAllow, style = AuraButtonStyle.Tonal, compact = true)
    }
}

internal fun actionIcon(a: Action): ImageVector = when (a) {
    is Action.PlaceCall -> AuraIcons.Phone
    is Action.SendMessage -> AuraIcons.Message
    is Action.DeleteFiles -> AuraIcons.Trash
    is Action.ForceStop, is Action.EndTask -> AuraIcons.Block
    else -> AuraIcons.Shield
}

internal fun noticeIcon(kind: String): ImageVector = when {
    kind.startsWith("battery") -> AuraIcons.Battery
    kind == "hot" || kind == "overheat" || kind == "thermal" -> AuraIcons.Thermometer
    kind == "memory" -> AuraIcons.Memory
    kind == "storage" -> AuraIcons.Storage
    kind == "notification" -> AuraIcons.Bell
    else -> AuraIcons.Info
}

private fun clock(ms: Long): String {
    val s = (ms.coerceAtLeast(0) + 999) / 1000
    return "%d:%02d".format(s / 60, s % 60)
}

@Suppress("unused")
private val Transparent = Color.Transparent
