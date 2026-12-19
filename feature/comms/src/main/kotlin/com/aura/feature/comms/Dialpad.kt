package com.aura.feature.comms

import android.content.Context
import android.media.AudioManager
import android.media.ToneGenerator
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.comms.DialMatch
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.auraClickable
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MaterialRoles

private data class DialKey(val digit: Char, val latin: String, val arabic: String)

private val KEYS = listOf(
    DialKey('1', "", ""), DialKey('2', "ABC", "ب ت ث"), DialKey('3', "DEF", "ا ء"),
    DialKey('4', "GHI", "س ش ص"), DialKey('5', "JKL", "د ذ ر ز"), DialKey('6', "MNO", "ج ح خ"),
    DialKey('7', "PQRS", "ن ه و ي"), DialKey('8', "TUV", "ف ق ك ل"), DialKey('9', "WXYZ", "ط ظ ع غ"),
    DialKey('*', "", ""), DialKey('0', "+", ""), DialKey('#', "", ""),
)

/** Plays keypad tones when the ringer is on and the user wants them (Calls settings). */
private class KeyTones(context: Context) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val tone: ToneGenerator? = runCatching { ToneGenerator(AudioManager.STREAM_DTMF, 70) }.getOrNull()

    fun play(digit: Char) {
        if (audio?.ringerMode != AudioManager.RINGER_MODE_NORMAL) return
        val t = when (digit) {
            in '0'..'9' -> ToneGenerator.TONE_DTMF_0 + (digit - '0')
            '*' -> ToneGenerator.TONE_DTMF_S
            '#' -> ToneGenerator.TONE_DTMF_P
            else -> return
        }
        tone?.startTone(t, 120)
    }

    fun release() { tone?.release() }
}

/**
 * The dial pad: typed digits, matching contacts and recent numbers above, twelve keys and the
 * call button. Long-pressing 0 types "+"; long-pressing 1 calls voicemail.
 */
@Composable
internal fun Dialpad(controller: CommsController, onClose: () -> Unit, modifier: Modifier = Modifier) {
    val dial by controller.dial.collectAsState()
    val matches by controller.dialMatches.collectAsState()
    val prefs by controller.prefs.collectAsState()
    val context = LocalContext.current
    val tones = remember { KeyTones(context) }
    DisposableEffect(Unit) { onDispose { tones.release() } }
    val haptics = rememberHaptics()
    val c = Aura.colors

    fun press(ch: Char) {
        haptics.perform(HapticKind.Tap)
        if (prefs.dtmfTones) tones.play(ch)
        controller.dialInput(ch)
    }

    Column(modifier.fillMaxWidth()) {
        if (dial.isNotEmpty() && matches.isNotEmpty()) {
            AuraCard(Modifier.fillMaxWidth().padding(horizontal = 12.dp).heightIn(max = 196.dp), contentPadding = PaddingValues(vertical = 4.dp)) {
                LazyColumn {
                    items(matches, key = { it.number + (it.contactId ?: 0) }) { m -> MatchRow(m, controller) }
                }
            }
            Spacer(Modifier.size(8.dp))
        }
        Column(
            Modifier.fillMaxWidth()
                .auraSurface(Aura.theme.material(MaterialRoles.SHEET), RoundedCornerShape(topStart = 30.dp, topEnd = 30.dp))
                .padding(start = 20.dp, end = 20.dp, top = 12.dp, bottom = 12.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            Row(Modifier.fillMaxWidth().heightIn(min = 56.dp), verticalAlignment = Alignment.CenterVertically) {
                AuraIconButton(AuraIcons.Close, stringResource(R.string.comms_hide_dialpad), onClose, tint = c.onSurfaceMuted)
                Text(
                    if (dial.isEmpty()) "" else ltr(formatNumber(dial)),
                    Modifier.weight(1f).semantics { contentDescription = context.getString(R.string.comms_dialed_number, dial.toList().joinToString(" ")) },
                    style = Aura.typography.headline.copy(color = c.onSurface, fontSize = if (dial.length > 14) 24.sp else 32.sp, textAlign = TextAlign.Center),
                    maxLines = 1,
                    overflow = TextOverflow.StartEllipsis,
                )
                if (dial.isNotEmpty()) {
                    val source = remember { MutableInteractionSource() }
                    Box(
                        Modifier.size(48.dp).pressFeedback(source, PressFeedback.Scale)
                            .auraClickable(source, onClick = { haptics.perform(HapticKind.Tap); controller.dialBackspace() }, onLongClick = { haptics.perform(HapticKind.LongPress); controller.dialClear() })
                            .semantics { contentDescription = context.getString(R.string.comms_backspace) },
                        contentAlignment = Alignment.Center,
                    ) { Icon(AuraIcons.Backspace, null, Modifier.size(24.dp), tint = c.onSurfaceMuted) }
                } else {
                    Spacer(Modifier.width(48.dp))
                }
            }
            if (dial.isNotEmpty()) {
                Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    SmallAction(AuraIcons.PersonAdd, stringResource(R.string.comms_add_to_contacts)) { controller.newContactWith(dial) }
                    SmallAction(AuraIcons.Message, stringResource(R.string.comms_message)) { controller.messageTo(listOf(dial)) }
                }
            }
            Spacer(Modifier.size(6.dp))
            val arabic = LocalConfiguration.current.locales[0].language == "ar"
            // Phone keypads keep 1-2-3 left to right in every language.
            CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) { Column {
            KEYS.chunked(3).forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                    row.forEach { key ->
                        DialKeyButton(
                            key, arabic, Modifier.weight(1f),
                            onClick = { press(key.digit) },
                            onLongClick = when (key.digit) {
                                '0' -> ({ haptics.perform(HapticKind.LongPress); controller.dialInput('+') })
                                '1' -> ({ haptics.perform(HapticKind.LongPress); controller.callVoicemail() })
                                else -> null
                            },
                        )
                    }
                }
            }
            } }
            Spacer(Modifier.size(8.dp))
            val callSource = remember { MutableInteractionSource() }
            Box(
                Modifier.size(68.dp)
                    .neonGlow(c.emerald, CircleShape, radius = 18.dp, intensity = 0.8f)
                    .pressFeedback(callSource, PressFeedback.Scale)
                    .background(Brush.linearGradient(listOf(c.emerald, c.cyan)), CircleShape)
                    .auraClickable(callSource, onClick = {
                        haptics.perform(HapticKind.Confirm)
                        // An empty pad recalls the last dialled number, as phone dialers do.
                        if (dial.isNotEmpty()) controller.call(dial) else controller.recallLast()
                    })
                    .semantics { contentDescription = context.getString(R.string.comms_call) },
                contentAlignment = Alignment.Center,
            ) {
                Icon(AuraIcons.Phone, null, Modifier.size(30.dp), tint = Color.White)
            }
        }
    }
}

@Composable
private fun DialKeyButton(key: DialKey, arabic: Boolean, modifier: Modifier, onClick: () -> Unit, onLongClick: (() -> Unit)?) {
    val source = remember { MutableInteractionSource() }
    val c = Aura.colors
    Box(modifier.padding(horizontal = 10.dp, vertical = 4.dp), contentAlignment = Alignment.Center) {
        Box(
            Modifier.fillMaxWidth().aspectRatio(1.6f)
                .pressFeedback(source, PressFeedback.Ripple)
                .auraSurface(Aura.theme.material(MaterialRoles.CHIP), RoundedCornerShape(26.dp))
                .auraClickable(source, onClick = onClick, onLongClick = onLongClick)
                .semantics { contentDescription = key.digit.toString() },
            contentAlignment = Alignment.Center,
        ) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text(key.digit.toString(), style = Aura.typography.headline.copy(color = c.onSurface, fontSize = 26.sp))
                when {
                    key.digit == '1' -> Icon(AuraIcons.Voicemail, null, Modifier.size(14.dp), tint = c.onSurfaceMuted)
                    arabic && key.arabic.isNotEmpty() -> Text(key.arabic, style = Aura.typography.caption.copy(color = c.onSurfaceMuted, fontSize = 10.sp), maxLines = 1)
                    key.latin.isNotEmpty() -> Text(key.latin, style = Aura.typography.caption.copy(color = c.onSurfaceMuted, fontSize = 10.sp, letterSpacing = 1.5.sp), maxLines = 1)
                }
            }
        }
    }
}

@Composable
private fun SmallAction(icon: androidx.compose.ui.graphics.vector.ImageVector, label: String, onClick: () -> Unit) {
    val source = remember { MutableInteractionSource() }
    Row(
        Modifier.pressFeedback(source, PressFeedback.Scale).auraClickable(source, onClick = onClick).padding(horizontal = 10.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, null, Modifier.size(16.dp), tint = Aura.colors.primary)
        Spacer(Modifier.width(6.dp))
        Text(label, style = Aura.typography.label.copy(color = Aura.colors.primary))
    }
}

@Composable
private fun MatchRow(m: DialMatch, controller: CommsController) {
    val title = m.name ?: ltr(formatNumber(m.number))
    CommsRow(
        title = title,
        leading = { ContactAvatar(m.name, m.photoUri, size = 36.dp) },
        subtitle = { Subtitle(listOfNotNull(kindLabel(m.kind, m.label).takeIf { m.name != null }, if (m.name != null) ltr(formatNumber(m.number)) else null).joinToString(" · ")) },
        trailing = { AuraIconButton(AuraIcons.Phone, stringResource(R.string.comms_call_number, title), { controller.call(m.number) }, tint = Aura.colors.emerald) },
        onClick = { controller.setDial(m.number) },
    )
}
