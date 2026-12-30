package com.aura.luma.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringArrayResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.aura.core.assistant.brain.BrainState
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.luma.rig.LumaState
import kotlin.math.sin

/**
 * Luma's page: the character on a lit stage above the conversation, with a text field and a
 * microphone. [argument] from navigation: `""` starts listening, `ask:<text>` sends a request.
 */
@Composable
fun LumaScreen(
    session: LumaSession,
    modifier: Modifier = Modifier,
    argument: String? = null,
    argumentKey: Any? = null,
    bottomInset: androidx.compose.ui.unit.Dp = 0.dp,
    onBack: (() -> Unit)? = null,
) {
    val host = LocalLumaHost.current
    val context = LocalContext.current
    val texts = remember(context.resources.configuration) { LumaTexts(context.resources) }
    val items by session.items.collectAsState()
    val listening by session.listening.collectAsState()
    val busy by session.busy.collectAsState()
    val state by session.puppet.state.collectAsState()
    val voiceError by session.voiceError.collectAsState()
    var draft by rememberSaveable { mutableStateOf("") }
    var menu by remember { mutableStateOf(false) }

    DisposableEffect(session) {
        val release = session.appear(Surface.Page)
        onDispose(release)
    }
    LaunchedEffect(argument, argumentKey) {
        when {
            argument == null -> Unit
            argument.isEmpty() -> micPressed(session, host)
            argument.startsWith("ask:") -> session.send(argument.removePrefix("ask:"))
        }
    }
    // Permission cards follow what the user granted in the meantime.
    LaunchedEffect(items, host) {
        if (host == null) return@LaunchedEffect
        items.filterIsInstance<ChatItem.Permission>().filter { !it.granted && host.hasCapability(it.capability) }.forEach { session.permissionGranted(it.capability) }
    }
    BackHandler(enabled = listening != null) { session.cancelListening() }

    val status = lumaStatus(session)
    val keyboard = WindowInsets.ime.getBottom(LocalDensity.current) > 0

    Column(modifier.fillMaxSize().imePadding()) {
        AuraTopBar(stringResource(R.string.luma_title), subtitle = status, onBack = onBack) {
            if (busy) AuraIconButton(AuraIcons.Close, stringResource(R.string.luma_stop), { session.stop() }, tint = Aura.colors.danger)
            Box {
                AuraIconButton(AuraIcons.More, stringResource(R.string.luma_more), { menu = true })
                AuraDropdown(
                    expanded = menu,
                    onDismissRequest = { menu = false },
                    items = buildList {
                        if (items.isNotEmpty()) add(MenuEntry(stringResource(R.string.luma_clear), AuraIcons.Trash, onClick = { menu = false; session.clear() }))
                        if (host != null) add(MenuEntry(stringResource(R.string.luma_settings), AuraIcons.Settings, onClick = { menu = false; host.openSettings() }))
                    },
                )
            }
        }
        Stage(session, state, listening, compact = items.isNotEmpty() || keyboard)
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (items.isEmpty()) Welcome { session.send(it) }
            else Conversation(items, session, texts, host)
        }
        AnimatedVisibility(voiceError != null, enter = expandVertically() + fadeIn(), exit = shrinkVertically() + fadeOut()) {
            val e = voiceError ?: return@AnimatedVisibility
            Notice(texts.voiceError(e), AuraIcons.MicOff, Aura.colors.warning) {
                if (e == SpeechError.Permission && host != null) AuraButton(stringResource(R.string.luma_allow), { session.dismissVoiceError(); host.requestMicrophone() }, compact = true, style = AuraButtonStyle.Tonal)
                AuraIconButton(AuraIcons.Close, stringResource(R.string.luma_cancel), { session.dismissVoiceError() }, size = 40.dp, iconSize = 18.dp)
            }
        }
        InputBar(
            draft = draft,
            onDraft = { draft = it },
            listening = listening,
            bottomInset = if (keyboard) 0.dp else bottomInset,
            onSend = { session.send(draft); draft = "" },
            onMic = { micPressed(session, host) },
            onCancelListening = { session.cancelListening() },
        )
    }
}

/** What Luma is doing, in a few words. */
@Composable
internal fun lumaStatus(session: LumaSession): String {
    val listening by session.listening.collectAsState()
    val thinking by session.thinking.collectAsState()
    val busy by session.busy.collectAsState()
    val state by session.puppet.state.collectAsState()
    val brain by session.brainState.collectAsState()
    val waking = brain
    return when {
        listening != null -> stringResource(R.string.luma_status_listening)
        thinking && waking is BrainState.Loading -> stringResource(R.string.luma_status_waking, (waking.progress * 100).toInt())
        thinking && waking == BrainState.Learning -> stringResource(R.string.luma_status_learning)
        thinking || state == LumaState.Thinking -> stringResource(R.string.luma_status_thinking)
        busy -> stringResource(R.string.luma_status_working)
        state == LumaState.Speaking -> stringResource(R.string.luma_status_speaking)
        state == LumaState.Sleeping -> stringResource(R.string.luma_status_sleeping)
        else -> stringResource(R.string.luma_status_ready)
    }
}

internal fun micPressed(session: LumaSession, host: LumaHost?) {
    if (session.listening.value == null && host != null && !host.microphoneGranted.value) host.requestMicrophone()
    else session.listen()
}

// ---- Stage ----------------------------------------------------------------------------------- //

@Composable
private fun Stage(session: LumaSession, state: LumaState, listening: Listening?, compact: Boolean) {
    val c = Aura.colors
    val height by animateDpAsState(if (compact) 150.dp else 280.dp, Aura.motion.spring(com.aura.core.model.theme.MotionCategory.Assistant), label = "stage")
    val tint by animateColorAsState(
        when {
            listening != null || state == LumaState.Listening -> c.cyan
            state == LumaState.Thinking -> c.violet
            state == LumaState.Working -> c.blue
            state == LumaState.Warning -> c.warning
            state == LumaState.Celebrating -> c.success
            state == LumaState.Failing -> c.rose
            state == LumaState.Sleeping -> c.onSurfaceMuted
            else -> c.primary
        },
        Aura.motion.fade(400), label = "stageTint",
    )
    val level by animateFloatAsState(listening?.level ?: 0f, label = "level")
    val frame by session.puppet.frame
    Box(
        Modifier.fillMaxWidth().height(height).drawBehind {
            val t = frame / 1e9f
            val pulse = 0.5f + 0.5f * sin(t * 1.6f)
            val r = size.minDimension * (0.62f + 0.05f * pulse + 0.25f * level)
            drawCircle(Brush.radialGradient(listOf(tint.copy(alpha = if (c.isDark) 0.30f else 0.20f), tint.copy(alpha = 0.06f), Color.Transparent), center, r), r, center)
            if (listening != null) {
                for (i in 0..2) {
                    val phase = ((t * 0.9f + i / 3f) % 1f)
                    drawCircle(tint.copy(alpha = (1f - phase) * (0.18f + 0.3f * level)), size.minDimension * (0.28f + phase * 0.3f), center, style = androidx.compose.ui.graphics.drawscope.Stroke(2.dp.toPx()))
                }
            }
        },
        contentAlignment = Alignment.Center,
    ) {
        LumaCharacter(session.puppet, Modifier.size(height), fill = 0.92f, description = stringResource(R.string.luma_character))
    }
}

// ---- Welcome --------------------------------------------------------------------------------- //

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Welcome(onSuggestion: (String) -> Unit) {
    val c = Aura.colors
    Column(Modifier.fillMaxSize().padding(horizontal = 24.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Text(stringResource(R.string.luma_greeting_title), style = Aura.typography.headline.copy(color = c.onBackground), textAlign = TextAlign.Center)
        Spacer(Modifier.height(8.dp))
        Text(stringResource(R.string.luma_greeting_body), style = Aura.typography.body.copy(color = c.onSurfaceMuted), textAlign = TextAlign.Center)
        Spacer(Modifier.height(20.dp))
        Text(stringResource(R.string.luma_try), style = Aura.typography.label.copy(color = c.onSurfaceMuted))
        Spacer(Modifier.height(8.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.CenterHorizontally), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            stringArrayResource(R.array.luma_suggestions).forEach { s -> AuraChip(s, selected = false, onClick = { onSuggestion(s) }, icon = AuraIcons.Spark) }
        }
    }
}

// ---- Conversation ---------------------------------------------------------------------------- //

@Composable
internal fun Conversation(items: List<ChatItem>, session: LumaSession, texts: LumaTexts, host: LumaHost?, compact: Boolean = false) {
    val list = rememberLazyListState()
    LaunchedEffect(items.size, items.lastOrNull()?.id) {
        if (items.isNotEmpty()) list.animateScrollToItem(items.lastIndex)
    }
    LazyColumn(
        // Older messages fade out under the character instead of being cut at a hard edge.
        Modifier.fillMaxSize()
            .graphicsLayer(compositingStrategy = CompositingStrategy.Offscreen)
            .drawWithContent {
                drawContent()
                val fade = 28.dp.toPx()
                drawRect(Brush.verticalGradient(0f to Color.Transparent, fade / size.height to Color.Black), blendMode = BlendMode.DstIn)
            },
        state = list,
        contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = if (compact) 12.dp else 16.dp, vertical = if (compact) 8.dp else 12.dp),
        verticalArrangement = Arrangement.spacedBy(if (compact) 8.dp else 10.dp),
    ) {
        items(items, key = { it.id }, contentType = { it::class }) { item ->
            ChatEntry(item, session, texts, host, Modifier.animateItem())
        }
    }
}

@Composable
internal fun ChatEntry(item: ChatItem, session: LumaSession, texts: LumaTexts, host: LumaHost?, modifier: Modifier = Modifier) {
    when (item) {
        is ChatItem.User -> UserBubble(item, modifier)
        is ChatItem.Luma -> LumaBubble(item.text, modifier) {
            if (item.undo) AuraButton(stringResource(R.string.luma_undo), { session.undo() }, icon = AuraIcons.Undo, style = AuraButtonStyle.Ghost, compact = true)
        }
        is ChatItem.Question -> QuestionCard(item, modifier) { session.choose(item.id, it) }
        is ChatItem.Approval -> ApprovalCard(item, texts, modifier, onApprove = { session.approve(item.id) }, onDeny = { session.deny(item.id) })
        is ChatItem.Task -> TaskCard(item, texts, modifier)
        is ChatItem.Notice -> NoticeCard(item, texts, modifier) { session.acceptSuggestion(item.id) }
        is ChatItem.Permission -> PermissionCard(item, texts, modifier) { host?.requestCapability(item.capability) }
    }
}

// ---- Input ----------------------------------------------------------------------------------- //

@Composable
internal fun InputBar(
    draft: String,
    onDraft: (String) -> Unit,
    listening: Listening?,
    bottomInset: androidx.compose.ui.unit.Dp,
    onSend: () -> Unit,
    onMic: () -> Unit,
    onCancelListening: () -> Unit,
    /** False in a floating window, which does not reach the navigation bar. */
    systemInsets: Boolean = true,
    buttonSize: androidx.compose.ui.unit.Dp = 52.dp,
) {
    val c = Aura.colors
    val insets = if (systemInsets) Modifier.navigationBarsPadding() else Modifier
    Column(Modifier.fillMaxWidth().padding(start = 12.dp, end = 12.dp, top = 6.dp, bottom = 10.dp + bottomInset).then(insets)) {
        AnimatedVisibility(listening != null, enter = expandVertically() + fadeIn(), exit = shrinkVertically() + fadeOut()) {
            Row(Modifier.fillMaxWidth().padding(bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                val heard = listening?.partial.orEmpty()
                Text(
                    heard.ifEmpty { stringResource(R.string.luma_listening_hint) },
                    Modifier.weight(1f).padding(horizontal = 8.dp),
                    style = Aura.typography.body.copy(color = if (heard.isEmpty()) c.onSurfaceMuted else c.onSurface, textDirection = androidx.compose.ui.text.style.TextDirection.Content),
                    maxLines = 3,
                )
                AuraButton(stringResource(R.string.luma_cancel), onCancelListening, style = AuraButtonStyle.Ghost, compact = true)
            }
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            AuraTextField(
                draft, onDraft, Modifier.weight(1f),
                placeholder = stringResource(R.string.luma_input_hint),
                singleLine = false, maxLines = 4,
                imeAction = ImeAction.Send,
                onImeAction = { if (draft.isNotBlank()) onSend() },
                enabled = listening == null,
            )
            Spacer(Modifier.width(8.dp))
            if (draft.isNotBlank() && listening == null) {
                AuraIconButton(AuraIcons.Send, stringResource(R.string.luma_send), onSend, tint = c.onBackground, background = c.primary.copy(alpha = 0.22f), size = buttonSize)
            } else {
                val active = listening != null
                val level = listening?.level ?: 0f
                AuraIconButton(
                    if (active) AuraIcons.Check else AuraIcons.Mic,
                    stringResource(if (active) R.string.luma_mic_stop else R.string.luma_mic),
                    onMic,
                    modifier = Modifier.drawBehind {
                        if (active) drawCircle(c.cyan.copy(alpha = 0.25f + 0.35f * level), size.minDimension / 2f * (1.05f + 0.35f * level))
                    },
                    tint = if (active) c.cyan else c.onBackground,
                    background = (if (active) c.cyan else c.primary).copy(alpha = 0.22f),
                    size = buttonSize,
                )
            }
        }
    }
}

@Composable
internal fun Notice(text: String, icon: androidx.compose.ui.graphics.vector.ImageVector, color: Color, actions: @Composable () -> Unit) {
    Row(
        Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 4.dp)
            .noticeBackground(color),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, null, Modifier.padding(start = 12.dp).size(20.dp), tint = color)
        Text(text, Modifier.weight(1f).padding(horizontal = 10.dp, vertical = 10.dp), style = Aura.typography.bodySmall.copy(color = Aura.colors.onSurface))
        actions()
    }
}

private fun Modifier.noticeBackground(color: Color): Modifier =
    drawBehind { drawRoundRect(color.copy(alpha = 0.14f), cornerRadius = androidx.compose.ui.geometry.CornerRadius(18.dp.toPx())) }
