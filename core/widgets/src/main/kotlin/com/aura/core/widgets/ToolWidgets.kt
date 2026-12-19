package com.aura.core.widgets

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import kotlin.math.sin

fun toolIcon(tool: QuickToolId): ImageVector = when (tool) {
    QuickToolId.Flashlight -> AuraIcons.Flashlight
    QuickToolId.LockScreen -> AuraIcons.Lock
    QuickToolId.Screenshot -> AuraIcons.Screenshot
    QuickToolId.Recents -> AuraIcons.Recents
    QuickToolId.SplitScreen -> AuraIcons.Split
    QuickToolId.NotificationShade -> AuraIcons.Bell
    QuickToolId.QuickSettingsShade -> AuraIcons.Sliders
    QuickToolId.InternetPanel -> AuraIcons.Wifi
    QuickToolId.VolumePanel -> AuraIcons.Speaker
    QuickToolId.NfcPanel -> AuraIcons.Nfc
    QuickToolId.Timer -> AuraIcons.Timer
    QuickToolId.Notes -> AuraIcons.Note
    QuickToolId.TaskManager -> AuraIcons.Gauge
    QuickToolId.Luma -> AuraIcons.Luma
    QuickToolId.EdgePanel -> AuraIcons.Layers
    QuickToolId.DoNotDisturb -> AuraIcons.Dnd
    QuickToolId.Brightness -> AuraIcons.Sun
    QuickToolId.AppInfo -> AuraIcons.Info
}

@Composable
fun toolLabel(tool: QuickToolId): String = stringResource(toolLabelRes(tool))

/** The string resource naming [tool], for places outside composition (tiles, notifications). */
fun toolLabelRes(tool: QuickToolId): Int = when (tool) {
    QuickToolId.Flashlight -> R.string.tool_flashlight
    QuickToolId.LockScreen -> R.string.tool_lock
    QuickToolId.Screenshot -> R.string.tool_screenshot
    QuickToolId.Recents -> R.string.tool_recents
    QuickToolId.SplitScreen -> R.string.tool_split
    QuickToolId.NotificationShade -> R.string.tool_notifications
    QuickToolId.QuickSettingsShade -> R.string.tool_quick_settings
    QuickToolId.InternetPanel -> R.string.tool_internet
    QuickToolId.VolumePanel -> R.string.tool_volume
    QuickToolId.NfcPanel -> R.string.tool_nfc
    QuickToolId.Timer -> R.string.tool_timer
    QuickToolId.Notes -> R.string.tool_notes
    QuickToolId.TaskManager -> R.string.tool_task_manager
    QuickToolId.Luma -> R.string.tool_luma
    QuickToolId.EdgePanel -> R.string.tool_edge_panel
    QuickToolId.DoNotDisturb -> R.string.tool_dnd
    QuickToolId.Brightness -> R.string.tool_brightness
    QuickToolId.AppInfo -> R.string.tool_app_info
}

// ---------------------------------------------------------------------------------------------
// Quick toggles
// ---------------------------------------------------------------------------------------------

/**
 * Tools as round buttons. A button lights up only when the environment reports the tool is
 * actually on (flashlight, Do Not Disturb); tools that cannot run on this device are dimmed.
 */
@Composable
fun QuickTogglesWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val toggles by env.toggles.collectAsState()
    val shown = toggles.take(spec.int(WidgetOptions.MAX_ITEMS, 5).coerceIn(1, 8))
    if (shown.isEmpty()) return Box(modifier.fillMaxSize())
    BoxWithConstraints(modifier.fillMaxSize().padding(horizontal = 8.dp, vertical = 6.dp)) {
        val cell = maxWidth / shown.size
        val boxHeight = maxHeight
        val button = minOf(cell - 12.dp, boxHeight - 22.dp).coerceIn(36.dp, 60.dp)
        Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.SpaceEvenly, verticalAlignment = Alignment.CenterVertically) {
            shown.forEach { t ->
                val on = t.on == true
                val label = toolLabel(t.tool)
                val bg by animateColorAsState(if (on) ink.accent else ink.muted.copy(alpha = 0.14f), Aura.motion.tween(com.aura.core.model.theme.MotionCategory.Feedback, 180), label = "toggle")
                Column(
                    Modifier.width(cell).semantics(mergeDescendants = true) {
                        contentDescription = label
                        if (t.on != null) stateDescription = if (on) "on" else "off"
                    },
                    horizontalAlignment = Alignment.CenterHorizontally,
                ) {
                    Box(
                        Modifier.size(button)
                            .drawBehind { if (on) drawCircle(Brush.radialGradient(listOf(bg.copy(alpha = 0.5f), Color.Transparent)), size.minDimension * 0.8f) }
                            .clip(CircleShape).background(bg)
                            .press(enabled = t.available, role = if (t.on != null) Role.Switch else Role.Button, feedback = PressFeedback.Glow) { env.tool(t.tool) },
                        contentAlignment = Alignment.Center,
                    ) {
                        Icon(toolIcon(t.tool), null, Modifier.size(button * 0.45f), tint = if (on) Aura.colors.contentOn(ink.accent) else if (t.available) ink.primary else ink.muted.copy(alpha = 0.5f))
                    }
                    if (boxHeight > button + 18.dp) {
                        Spacer(Modifier.height(4.dp))
                        Text(label, style = Aura.typography.caption, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center)
                    }
                }
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Note
// ---------------------------------------------------------------------------------------------

/** A sticky note edited in place; the text is stored in the widget's options inside the theme. */
@Composable
fun NotesWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val saved = spec.option(WidgetOptions.NOTE_TEXT).orEmpty()
    var editing by rememberSaveable { mutableStateOf(false) }
    var text by rememberSaveable(saved) { mutableStateOf(saved) }
    val pebble = spec.variant == "pebble"
    val focus = remember { FocusRequester() }
    fun commit() {
        editing = false
        val id = layer?.id ?: return
        if (text != saved) env.updateWidgetOptions(id, spec.options + (WidgetOptions.NOTE_TEXT to text.take(2_000)))
    }
    Column(modifier.fillMaxSize().padding(if (pebble) 18.dp else 14.dp)) {
        if (!pebble) WidgetHeader(AuraIcons.Note, stringResource(R.string.widget_notes), ink, trailing = if (editing) {
            { Text(stringResource(R.string.notes_done), style = Aura.typography.label, color = ink.accent, modifier = Modifier.clip(RoundedCornerShape(50)).press { commit() }.padding(horizontal = 8.dp, vertical = 2.dp)) }
        } else null)
        if (editing) {
            LaunchedEffect(Unit) { focus.requestFocus() }
            BasicTextField(
                text, { text = it },
                Modifier.fillMaxWidth().weight(1f).padding(top = 6.dp).focusRequester(focus),
                textStyle = Aura.typography.body.copy(color = ink.primary, textAlign = if (pebble) TextAlign.Center else TextAlign.Start),
                cursorBrush = SolidColor(ink.accent),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences),
            )
            if (pebble) Text(stringResource(R.string.notes_done), style = Aura.typography.label, color = ink.accent, modifier = Modifier.align(Alignment.CenterHorizontally).clip(RoundedCornerShape(50)).press { commit() }.padding(horizontal = 10.dp, vertical = 4.dp))
        } else {
            Box(Modifier.fillMaxWidth().weight(1f).padding(top = 6.dp).clip(RoundedCornerShape(10.dp)).press(feedback = PressFeedback.None) { editing = true }, contentAlignment = if (pebble) Alignment.Center else Alignment.TopStart) {
                if (text.isBlank()) Text(stringResource(R.string.notes_hint), style = Aura.typography.bodySmall, color = ink.muted, textAlign = if (pebble) TextAlign.Center else TextAlign.Start)
                else Text(text, style = Aura.typography.body, color = ink.primary, overflow = TextOverflow.Ellipsis, textAlign = if (pebble) TextAlign.Center else TextAlign.Start)
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Luma
// ---------------------------------------------------------------------------------------------

@Composable
fun AssistantWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val line by env.lumaLine.collectAsState()
    val avatar = LocalLumaAvatar.current
    val time = LocalAmbientTime.current
    val text = line ?: stringResource(R.string.luma_idle)
    if (spec.variant == "compact") {
        Row(modifier.fillMaxSize().press { env.openLuma() }.padding(horizontal = 12.dp), verticalAlignment = Alignment.CenterVertically) {
            avatar(Modifier.size(56.dp), "idle")
            Spacer(Modifier.width(10.dp))
            Text(text, style = Aura.typography.bodySmall, color = ink.primary, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
            Box(Modifier.size(42.dp).clip(CircleShape).background(ink.accent.copy(alpha = 0.16f)).press { env.openLuma("") }, contentAlignment = Alignment.Center) {
                Icon(AuraIcons.Mic, stringResource(R.string.luma_ask), Modifier.size(20.dp), tint = ink.accent)
            }
        }
    } else {
        Row(modifier.fillMaxSize().press(feedback = PressFeedback.Tilt) { env.openLuma() }.padding(horizontal = 14.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(84.dp).drawBehind {
                val pulse = 0.5f + 0.5f * sin(time.value * 1.3f)
                drawCircle(Brush.radialGradient(listOf(ink.accent.copy(alpha = 0.18f + 0.1f * pulse), Color.Transparent)), size.minDimension * 0.6f)
            }, contentAlignment = Alignment.Center) { avatar(Modifier.size(76.dp), "idle") }
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text("Luma", style = Aura.typography.title, color = ink.primary)
                Text(text, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
            Spacer(Modifier.width(8.dp))
            Box(Modifier.size(44.dp).clip(CircleShape).background(ink.accent.copy(alpha = 0.16f)).press { env.openLuma("") }, contentAlignment = Alignment.Center) {
                Icon(AuraIcons.Mic, stringResource(R.string.luma_ask), Modifier.size(20.dp), tint = ink.accent)
            }
        }
    }
}
