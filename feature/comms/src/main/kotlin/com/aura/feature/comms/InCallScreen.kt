package com.aura.feature.comms

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.comms.ActiveCall
import com.aura.core.comms.AudioRoute
import com.aura.core.comms.CallAudio
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallState
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.auraClickable
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import kotlinx.coroutines.delay
import kotlin.math.sin

/**
 * The call screen shown by the in-call activity: who is calling, the call's state and timer,
 * answer and decline for a ringing call, and mute, keypad, audio route, hold, add, merge and
 * swap for a connected one. [onAddCall] opens the dialer for a second call.
 */
@Composable
fun InCallScreen(
    calls: List<ActiveCall>,
    audio: CallAudio,
    onCommand: (String?, CallCommand) -> Unit,
    onAddCall: () -> Unit,
    modifier: Modifier = Modifier,
    photo: (@Composable (ActiveCall) -> Unit)? = null,
) {
    val primary = calls.firstOrNull() ?: return
    val others = calls.drop(1)
    val c = Aura.colors
    var keypad by rememberSaveable { mutableStateOf(false) }
    var dtmf by rememberSaveable(primary.id) { mutableStateOf("") }
    val ringing = primary.state == CallState.Ringing

    Box(
        modifier.fillMaxSize().background(
            Brush.verticalGradient(listOf(c.background, lerpColor(c.background, if (ringing) c.emerald else c.primary, 0.18f), c.background)),
        ),
    ) {
        Column(
            Modifier.fillMaxSize().statusBarsPadding().navigationBarsPadding().padding(horizontal = 24.dp, vertical = 16.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            others.forEach { other -> HeldCallCard(other) { onCommand(other.id, CallCommand.Swap) } }
            Spacer(Modifier.height(if (others.isEmpty()) 36.dp else 12.dp))
            CallerHalo(primary, ringing, photo)
            Spacer(Modifier.height(20.dp))
            Text(
                primary.label.ifEmpty { stringResource(R.string.incall_unknown_caller) }.let { if (primary.name == null) ltr(formatNumber(it)) else it },
                style = Aura.typography.display.copy(color = c.onBackground, fontSize = 30.sp, textAlign = TextAlign.Center),
                maxLines = 2,
            )
            if (primary.name != null && !primary.number.isNullOrEmpty()) {
                Text(ltr(formatNumber(primary.number!!)), style = Aura.typography.body.copy(color = c.onSurfaceMuted))
            }
            Spacer(Modifier.height(8.dp))
            CallStatus(primary)
            if (dtmf.isNotEmpty() && keypad) {
                Text(dtmf, Modifier.padding(top = 8.dp), style = Aura.typography.headline.copy(color = c.onBackground), maxLines = 1)
            }
            Spacer(Modifier.weight(1f))
            AnimatedContent(
                targetState = when {
                    ringing -> 0
                    keypad -> 1
                    else -> 2
                },
                transitionSpec = { fadeIn() togetherWith fadeOut() },
                label = "incall",
            ) { mode ->
                when (mode) {
                    0 -> RingingControls(primary, onCommand)
                    1 -> CallKeypad(onKey = { d -> dtmf += d; onCommand(primary.id, CallCommand.Dtmf(d)) }, onHide = { keypad = false })
                    else -> ActiveControls(primary, others, audio, onCommand, onKeypad = { keypad = true }, onAddCall = onAddCall)
                }
            }
            if (!ringing) {
                Spacer(Modifier.height(20.dp))
                RoundAction(
                    AuraIcons.CallEnd, stringResource(R.string.incall_hang_up), c.danger, filled = true, size = 72,
                    enabled = primary.state != CallState.Disconnected && primary.state != CallState.Disconnecting,
                ) { onCommand(primary.id, CallCommand.Hangup) }
            }
        }
    }
}

private fun lerpColor(a: Color, b: Color, t: Float) = androidx.compose.ui.graphics.lerp(a, b, t)

@Composable
private fun CallerHalo(call: ActiveCall, ringing: Boolean, photo: (@Composable (ActiveCall) -> Unit)?) {
    val c = Aura.colors
    val time = LocalAmbientTime.current
    val motion = Aura.motion
    val ring = if (ringing) c.emerald else c.primary
    Box(
        Modifier.size(196.dp).drawBehind {
            val t = if (motion.enabled(MotionCategory.Feedback)) time.value else 0f
            val base = size.minDimension / 2f
            for (i in 0 until 3) {
                // Ringing calls send out slow ripples; connected calls keep one calm ring.
                val phase = if (ringing) ((t * 0.6f + i / 3f) % 1f) else 0f
                val r = if (ringing) base * (0.58f + 0.42f * phase) else base * (0.6f + 0.06f * i)
                val a = if (ringing) (1f - phase) * 0.5f else 0.18f - 0.05f * i
                drawCircle(ring.copy(alpha = a.coerceIn(0f, 1f)), r, center, style = Stroke(width = 2.dp.toPx()))
            }
            drawCircle(Brush.radialGradient(listOf(ring.copy(alpha = 0.22f + 0.06f * sin(t * 2f)), Color.Transparent), center, base * 0.8f), base * 0.8f, center)
        },
        contentAlignment = Alignment.Center,
    ) {
        if (photo != null) photo(call) else ContactAvatar(call.name, call.photoUri, size = 116.dp, glow = true, group = call.isConference)
    }
}

@Composable
private fun CallStatus(call: ActiveCall) {
    val c = Aura.colors
    val text = when (call.state) {
        CallState.Ringing -> stringResource(if (call.video) R.string.incall_incoming_video else R.string.incall_incoming)
        CallState.Dialing -> stringResource(R.string.incall_dialing)
        CallState.Connecting -> stringResource(R.string.incall_connecting)
        CallState.Holding -> stringResource(R.string.incall_on_hold)
        CallState.Disconnecting -> stringResource(R.string.incall_ending)
        CallState.Disconnected -> call.disconnectReason?.takeIf { it.isNotBlank() } ?: stringResource(R.string.incall_ended)
        CallState.Active -> {
            val connectedAt = call.connectedAt
            val elapsed by produceState(0L, connectedAt) {
                while (connectedAt != null) {
                    value = (System.currentTimeMillis() - connectedAt) / 1000
                    delay(1000 - (System.currentTimeMillis() - connectedAt) % 1000)
                }
            }
            if (connectedAt == null) stringResource(R.string.incall_active) else formatDuration(elapsed)
        }
    }
    val color = when (call.state) {
        CallState.Holding -> c.warning
        CallState.Disconnected, CallState.Disconnecting -> c.danger
        CallState.Active -> c.emerald
        else -> c.onSurfaceMuted
    }
    Text(
        text,
        Modifier.semantics { liveRegion = LiveRegionMode.Polite },
        style = Aura.typography.title.copy(color = color, textAlign = TextAlign.Center),
    )
}

@Composable
private fun HeldCallCard(call: ActiveCall, onSwap: () -> Unit) {
    val c = Aura.colors
    AuraCard(Modifier.fillMaxWidth().padding(bottom = 8.dp), onClick = onSwap, onClickLabel = stringResource(R.string.incall_swap), contentPadding = PaddingValues(12.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            ContactAvatar(call.name, call.photoUri, size = 36.dp)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(call.label.ifEmpty { stringResource(R.string.incall_unknown_caller) }, style = Aura.typography.title.copy(color = c.onSurface), maxLines = 1)
                Text(
                    stringResource(if (call.state == CallState.Ringing) R.string.incall_waiting else R.string.incall_on_hold),
                    style = Aura.typography.caption.copy(color = c.warning),
                )
            }
            Icon(AuraIcons.Swap, null, Modifier.size(22.dp), tint = c.primary)
        }
    }
}

@Composable
private fun RingingControls(call: ActiveCall, onCommand: (String?, CallCommand) -> Unit) {
    val c = Aura.colors
    var replies by remember { mutableStateOf(false) }
    val quick = listOf(
        stringResource(R.string.incall_quick_1), stringResource(R.string.incall_quick_2),
        stringResource(R.string.incall_quick_3), stringResource(R.string.incall_quick_4),
    )
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.fillMaxWidth()) {
        Box {
            Row(
                Modifier.auraSurface(Aura.theme.material(MaterialRoles.CHIP), CircleShape)
                    .auraClickable(remember { MutableInteractionSource() }, onClick = { replies = true })
                    .padding(horizontal = 16.dp, vertical = 10.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Icon(AuraIcons.Message, null, Modifier.size(18.dp), tint = c.violet)
                Spacer(Modifier.width(8.dp))
                Text(stringResource(R.string.incall_reply_message), style = Aura.typography.label.copy(color = c.onSurface))
            }
            AuraDropdown(
                expanded = replies,
                onDismissRequest = { replies = false },
                items = quick.map { text -> MenuEntry(text, AuraIcons.Send, onClick = { replies = false; onCommand(call.id, CallCommand.RejectWithMessage(text)) }) },
            )
        }
        Spacer(Modifier.height(36.dp))
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
            RoundAction(AuraIcons.CallEnd, stringResource(R.string.incall_decline), c.danger, filled = true, size = 76) { onCommand(call.id, CallCommand.Reject) }
            RoundAction(AuraIcons.Phone, stringResource(R.string.incall_answer), c.emerald, filled = true, size = 76) { onCommand(call.id, CallCommand.Answer) }
        }
    }
}

@Composable
private fun ActiveControls(
    call: ActiveCall,
    others: List<ActiveCall>,
    audio: CallAudio,
    onCommand: (String?, CallCommand) -> Unit,
    onKeypad: () -> Unit,
    onAddCall: () -> Unit,
) {
    val c = Aura.colors
    var routes by remember { mutableStateOf(false) }
    val holding = call.state == CallState.Holding
    val live = call.state == CallState.Active || holding
    val manyRoutes = audio.routes.size > 2 || AudioRoute.Bluetooth in audio.routes
    val routeIcon = when (audio.route) {
        AudioRoute.Speaker -> AuraIcons.Speaker
        AudioRoute.Bluetooth -> AuraIcons.Bluetooth
        else -> AuraIcons.Speaker
    }
    val routeLabel = stringResource(
        when (audio.route) {
            AudioRoute.Speaker -> R.string.incall_speaker
            AudioRoute.Bluetooth -> R.string.incall_bluetooth
            AudioRoute.Wired -> R.string.incall_wired
            AudioRoute.Streaming -> R.string.incall_streaming
            AudioRoute.Earpiece -> R.string.incall_earpiece
        },
    )
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
            ToggleAction(if (audio.muted) AuraIcons.MicOff else AuraIcons.Mic, stringResource(if (audio.muted) R.string.incall_unmute else R.string.incall_mute), audio.muted, enabled = call.canMute && live) {
                onCommand(call.id, CallCommand.Mute(!audio.muted))
            }
            ToggleAction(AuraIcons.Dialpad, stringResource(R.string.incall_keypad), false, enabled = live, onClick = onKeypad)
            Box {
                ToggleAction(routeIcon, if (manyRoutes) routeLabel else stringResource(R.string.incall_speaker), audio.route == AudioRoute.Speaker || audio.route == AudioRoute.Bluetooth) {
                    if (manyRoutes) routes = true
                    else onCommand(call.id, CallCommand.Route(if (audio.route == AudioRoute.Speaker) AudioRoute.Earpiece else AudioRoute.Speaker))
                }
                AuraDropdown(
                    expanded = routes,
                    onDismissRequest = { routes = false },
                    items = audio.routes.sortedBy { it.ordinal }.map { r ->
                        MenuEntry(
                            stringResource(
                                when (r) {
                                    AudioRoute.Speaker -> R.string.incall_speaker
                                    AudioRoute.Bluetooth -> R.string.incall_bluetooth
                                    AudioRoute.Wired -> R.string.incall_wired
                                    AudioRoute.Streaming -> R.string.incall_streaming
                                    AudioRoute.Earpiece -> R.string.incall_earpiece
                                },
                            ),
                            when (r) { AudioRoute.Bluetooth -> AuraIcons.Bluetooth; AudioRoute.Speaker -> AuraIcons.Speaker; else -> AuraIcons.Phone },
                            selected = r == audio.route,
                            onClick = { routes = false; onCommand(call.id, CallCommand.Route(r)) },
                        )
                    },
                )
            }
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
            ToggleAction(AuraIcons.Hold, stringResource(if (holding) R.string.incall_resume else R.string.incall_hold), holding, enabled = call.canHold && live) {
                onCommand(call.id, CallCommand.Hold(!holding))
            }
            ToggleAction(AuraIcons.Plus, stringResource(R.string.incall_add_call), false, enabled = live, onClick = onAddCall)
            when {
                call.canMerge || others.any { it.canMerge } ->
                    ToggleAction(AuraIcons.Merge, stringResource(R.string.incall_merge), false) { onCommand(call.id, CallCommand.Merge) }
                call.canSwap || others.isNotEmpty() ->
                    ToggleAction(AuraIcons.Swap, stringResource(R.string.incall_swap), false) { onCommand(call.id, CallCommand.Swap) }
                else -> Unit
            }
        }
    }
}

@Composable
private fun CallKeypad(onKey: (Char) -> Unit, onHide: () -> Unit) {
    val c = Aura.colors
    val haptics = rememberHaptics()
    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
        androidx.compose.runtime.CompositionLocalProvider(androidx.compose.ui.platform.LocalLayoutDirection provides androidx.compose.ui.unit.LayoutDirection.Ltr) { Column {
        listOf("123", "456", "789", "*0#").forEach { row ->
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                row.forEach { d ->
                    val source = remember { MutableInteractionSource() }
                    Box(
                        Modifier.weight(1f).padding(8.dp).aspectRatio(1.7f)
                            .pressFeedback(source, PressFeedback.Ripple)
                            .auraSurface(Aura.theme.material(MaterialRoles.CHIP), RoundedCornerShape(24.dp))
                            .auraClickable(source, onClick = { haptics.perform(HapticKind.Tap); onKey(d) })
                            .semantics { contentDescription = d.toString() },
                        contentAlignment = Alignment.Center,
                    ) { Text(d.toString(), style = Aura.typography.headline.copy(color = c.onSurface)) }
                }
            }
        }
        } }
        Text(
            stringResource(R.string.incall_hide_keypad),
            Modifier.padding(top = 6.dp).auraClickable(remember { MutableInteractionSource() }, onClick = onHide).padding(8.dp),
            style = Aura.typography.label.copy(color = c.primary),
        )
    }
}

@Composable
private fun ToggleAction(icon: ImageVector, label: String, active: Boolean, enabled: Boolean = true, onClick: () -> Unit) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.width(92.dp)) {
        Box(
            Modifier.size(64.dp)
                .pressFeedback(source, PressFeedback.Scale)
                .then(if (active) Modifier.background(c.onBackground, CircleShape) else Modifier.auraSurface(Aura.theme.material(MaterialRoles.CHIP), CircleShape))
                .auraClickable(source, onClick = { haptics.perform(HapticKind.Tap); onClick() }, enabled = enabled)
                .semantics { contentDescription = label },
            contentAlignment = Alignment.Center,
        ) {
            Icon(icon, null, Modifier.size(26.dp), tint = when {
                !enabled -> c.onSurfaceMuted.copy(alpha = 0.4f)
                active -> c.background
                else -> c.onSurface
            })
        }
        Spacer(Modifier.height(6.dp))
        Text(label, style = Aura.typography.caption.copy(color = if (enabled) c.onSurface else c.onSurfaceMuted.copy(alpha = 0.5f), textAlign = TextAlign.Center), maxLines = 1)
    }
}

@Composable
private fun RoundAction(icon: ImageVector, label: String, color: Color, filled: Boolean, size: Int, enabled: Boolean = true, onClick: () -> Unit) {
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier.size(size.dp)
                .drawBehind { drawCircle(color.copy(alpha = 0.22f), radius = this.size.minDimension / 2f + 10.dp.toPx(), center = Offset(this.size.width / 2f, this.size.height / 2f)) }
                .pressFeedback(source, PressFeedback.Scale)
                .background(if (filled) color else color.copy(alpha = 0.16f), CircleShape)
                .auraClickable(source, onClick = { haptics.perform(HapticKind.Confirm); onClick() }, enabled = enabled)
                .semantics { contentDescription = label },
            contentAlignment = Alignment.Center,
        ) { Icon(icon, null, Modifier.size((size * 0.42f).dp), tint = if (filled) Color.White else color) }
        Spacer(Modifier.height(8.dp))
        Text(label, style = Aura.typography.label.copy(color = Aura.colors.onBackground))
    }
}

