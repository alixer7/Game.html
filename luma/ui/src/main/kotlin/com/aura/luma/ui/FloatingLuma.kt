package com.aura.luma.ui

import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.ViewConfiguration
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.ExitTransition
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.sizeIn
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.shape.AbsoluteRoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.Alignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.input.pointer.pointerInteropFilter
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.onLongClick
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.assistant.proactive.Severity
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.MotionCategory
import com.aura.luma.rig.LumaEvent
import com.aura.luma.rig.LumaPainter
import com.aura.luma.rig.LumaState
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.hypot
import kotlin.math.min

// ---- Rules ----------------------------------------------------------------------------------- //

/** How the floating companion appears over other apps right now. */
enum class FloatingMode {
    /** No character and no bubbles. */
    Hidden,
    /** Tucked half behind the screen edge; only approvals and warnings peek out. */
    Minimized,
    Shown,
}

/**
 * What Aura knows about the screen. The package of the app in front is known only while Aura's
 * accessibility service is on; full screen is reported by the floating window itself.
 */
data class FrontApp(
    val packageName: String? = null,
    val fullscreen: Boolean = false,
    val isGame: Boolean = false,
    /** One of Aura's own screens is in front, where Luma already has her page and widget. */
    val aura: Boolean = false,
)

/** The user's visibility settings applied to the app in front. Pure, so it is tested on the JVM. */
object FloatingRules {
    fun mode(prefs: LumaPrefs, front: FrontApp, tuckedByUser: Boolean): FloatingMode {
        if (!prefs.enabled || !prefs.floating || front.aura) return FloatingMode.Hidden
        val rule = front.packageName?.let { prefs.appRules[it] }
        // An explicit Show for this app outranks the full-screen and game switches.
        if (rule != AppVisibility.Show) {
            if (front.fullscreen && prefs.hideInFullscreen) return FloatingMode.Hidden
            if (front.isGame && prefs.hideInGames) return FloatingMode.Hidden
        }
        return when (rule) {
            AppVisibility.Hidden -> FloatingMode.Hidden
            AppVisibility.Minimized -> FloatingMode.Minimized
            AppVisibility.Show, null -> if (tuckedByUser) FloatingMode.Minimized else FloatingMode.Shown
        }
    }

    /**
     * Whether [bubble] may appear in [mode]. Hidden means hidden: nothing interrupts a game or a
     * full-screen video. Tucked away, only what needs the user (an approval, a warning) peeks out.
     */
    fun showsBubble(mode: FloatingMode, bubble: Bubble): Boolean = when (mode) {
        FloatingMode.Hidden -> false
        FloatingMode.Minimized -> bubble.approval || (bubble.severity ?: Severity.Info) >= Severity.High
        FloatingMode.Shown -> true
    }

    /** How long a bubble stays up: approvals wait longest, warnings longer than news. */
    fun bubbleMillis(bubble: Bubble): Long = when {
        bubble.approval -> 30_000L
        (bubble.severity ?: Severity.Info) >= Severity.High -> 12_000L
        else -> 7_000L
    }

    /** The side she docks to when let go: where she is, unless she was thrown sideways. */
    fun dockSide(centerX: Float, screenWidth: Float, velocityX: Float, flingVelocity: Float): EdgeSide = when {
        velocityX > flingVelocity -> EdgeSide.Right
        velocityX < -flingVelocity -> EdgeSide.Left
        centerX < screenWidth / 2f -> EdgeSide.Left
        else -> EdgeSide.Right
    }

    /**
     * Where she comes to rest vertically, as a share of the screen height: carried a little
     * further by a vertical fling and kept between [top] and [bottom] (pixels of her centre).
     */
    fun restY(centerY: Float, velocityY: Float, top: Float, bottom: Float, screenHeight: Float): Float {
        val carried = centerY + velocityY * MOMENTUM_SECONDS
        return carried.coerceIn(top, maxOf(top, bottom)) / screenHeight.coerceAtLeast(1f)
    }

    private const val MOMENTUM_SECONDS = 0.12f
}

// ---- Character ------------------------------------------------------------------------------- //

/** The floating figure's box at size 100 %: Luma with room for her halo and gestures. */
val FloatingFigureSize: Dp = 88.dp

private const val FIGURE_FILL = 0.94f

/**
 * Luma floating over other apps. A tap calls [onTap], a drag reports the finger's travel in
 * screen pixels (the window follows it, so window-relative positions would chase themselves),
 * and a long press calls [onLongPress]. She reacts to all of it: she looks at the finger, dangles
 * while dragged and settles when let go.
 */
@OptIn(ExperimentalComposeUiApi::class)
@Composable
fun FloatingFigure(
    session: LumaSession,
    tucked: Boolean,
    side: EdgeSide,
    onTap: () -> Unit,
    onLongPress: () -> Unit,
    onDragStart: () -> Unit,
    onDrag: (dx: Float, dy: Float) -> Unit,
    onDragEnd: (vx: Float, vy: Float) -> Unit,
    modifier: Modifier = Modifier,
    maxFps: Int = 30,
) {
    DisposableEffect(session) {
        val release = session.appear(Surface.Floating)
        onDispose(release)
    }
    val puppet = session.puppet
    val unseen by session.unseen.collectAsState()
    val view = LocalView.current
    val scope = rememberCoroutineScope()
    val slop = remember(view) { ViewConfiguration.get(view.context).scaledTouchSlop.toFloat() }
    val longPressMs = remember { ViewConfiguration.getLongPressTimeout().toLong() }
    val gesture = remember { FigureGesture() }
    val tap = rememberUpdatedState(onTap)
    val longPress = rememberUpdatedState(onLongPress)
    val dragStart = rememberUpdatedState(onDragStart)
    val drag = rememberUpdatedState(onDrag)
    val dragEnd = rememberUpdatedState(onDragEnd)
    var width by remember { mutableFloatStateOf(1f) }
    var height by remember { mutableFloatStateOf(1f) }
    val description = stringResource(if (tucked) R.string.luma_float_tucked else R.string.luma_float_figure)
    val unseenText = if (unseen > 0) pluralStringResource(R.plurals.luma_float_unseen, unseen, unseen) else null

    fun unit() = min(width, height) * FIGURE_FILL / (2f * LumaPainter.EXTENT)
    fun lookAt(e: MotionEvent) = LumaEvent.LookAt((e.x - width / 2f) / unit(), (e.y - height / 2f) / unit())

    Box(
        modifier
            .onSizeChanged { width = it.width.toFloat().coerceAtLeast(1f); height = it.height.toFloat().coerceAtLeast(1f) }
            .semantics {
                contentDescription = listOfNotNull(description, unseenText).joinToString(". ")
                onClick { tap.value(); true }
                onLongClick { longPress.value(); true }
            }
            .pointerInteropFilter { e ->
                when (e.actionMasked) {
                    MotionEvent.ACTION_DOWN -> {
                        gesture.down(e.rawX, e.rawY, e.eventTime)
                        puppet.handle(lookAt(e))
                        gesture.timer?.cancel()
                        gesture.timer = scope.launch {
                            delay(longPressMs)
                            if (gesture.mode == FigureGesture.Mode.Pending) {
                                gesture.mode = FigureGesture.Mode.Done
                                view.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS)
                                puppet.handle(LumaEvent.LookAway)
                                longPress.value()
                            }
                        }
                    }
                    MotionEvent.ACTION_MOVE -> {
                        val dx = e.rawX - gesture.downX
                        val dy = e.rawY - gesture.downY
                        if (gesture.mode == FigureGesture.Mode.Pending && hypot(dx, dy) > slop) {
                            gesture.mode = FigureGesture.Mode.Dragging
                            gesture.timer?.cancel()
                            puppet.handle(LumaEvent.DragStart)
                            dragStart.value()
                        }
                        if (gesture.mode == FigureGesture.Mode.Dragging) {
                            gesture.track(e.rawX, e.rawY, e.eventTime)
                            puppet.handle(LumaEvent.DragMove(gesture.vx / unit(), gesture.vy / unit()))
                            drag.value(dx, dy)
                        } else if (gesture.mode == FigureGesture.Mode.Pending) {
                            puppet.handle(lookAt(e))
                        }
                    }
                    MotionEvent.ACTION_UP -> {
                        gesture.timer?.cancel()
                        when (gesture.mode) {
                            FigureGesture.Mode.Pending -> {
                                puppet.handle(LumaEvent.LookAway)
                                puppet.handle(LumaEvent.Tap((e.x - width / 2f) / unit(), (e.y - height / 2f) / unit()))
                                tap.value()
                            }
                            FigureGesture.Mode.Dragging -> {
                                // A finger that stopped before lifting does not throw her.
                                val still = e.eventTime - gesture.lastT > STILL_MS
                                puppet.handle(LumaEvent.DragEnd)
                                dragEnd.value(if (still) 0f else gesture.vx, if (still) 0f else gesture.vy)
                            }
                            else -> puppet.handle(LumaEvent.LookAway)
                        }
                        gesture.mode = FigureGesture.Mode.Idle
                    }
                    MotionEvent.ACTION_CANCEL -> {
                        gesture.timer?.cancel()
                        if (gesture.mode == FigureGesture.Mode.Dragging) {
                            puppet.handle(LumaEvent.DragEnd)
                            dragEnd.value(0f, 0f)
                        }
                        puppet.handle(LumaEvent.LookAway)
                        gesture.mode = FigureGesture.Mode.Idle
                    }
                }
                true
            },
    ) {
        LumaCharacter(puppet, Modifier.fillMaxSize(), fill = FIGURE_FILL, maxFps = maxFps, interactive = false)
        // On the side facing the screen: the outer half may be tucked behind the edge.
        if (unseen > 0) UnseenBadge(unseen, Modifier.align(if (side == EdgeSide.Right) AbsoluteAlignment.TopLeft else AbsoluteAlignment.TopRight))
    }
}

private const val STILL_MS = 80L

/** One touch on the figure: a tap, a long press, or a drag with a smoothed velocity. */
private class FigureGesture {
    enum class Mode { Idle, Pending, Dragging, Done }

    var mode = Mode.Idle
    var downX = 0f
    var downY = 0f
    var lastT = 0L
    var vx = 0f
    var vy = 0f
    var timer: Job? = null
    private var lastX = 0f
    private var lastY = 0f

    fun down(x: Float, y: Float, t: Long) {
        mode = Mode.Pending
        downX = x; downY = y; lastX = x; lastY = y; lastT = t
        vx = 0f; vy = 0f
    }

    fun track(x: Float, y: Float, t: Long) {
        val dt = (t - lastT).coerceAtLeast(1L) / 1000f
        // Smoothed, so one jittery sample cannot fling her across the screen.
        vx = 0.6f * vx + 0.4f * (x - lastX) / dt
        vy = 0.6f * vy + 0.4f * (y - lastY) / dt
        lastX = x; lastY = y; lastT = t
    }
}

@Composable
private fun UnseenBadge(count: Int, modifier: Modifier) {
    val c = Aura.colors
    Box(
        modifier.padding(6.dp).sizeIn(minWidth = 18.dp, minHeight = 18.dp).clip(CircleShape).background(c.rose).padding(horizontal = 5.dp),
        contentAlignment = Alignment.Center,
    ) {
        Text(if (count > 9) "9+" else count.toString(), style = Aura.typography.label.copy(color = Color.White, fontSize = 11.sp))
    }
}

// ---- Bubble ---------------------------------------------------------------------------------- //

/**
 * A notice or an approval next to the floating figure, on the side facing the screen. A tap
 * opens the conversation. It animates out after [bubble] becomes null, then calls [onHidden] so
 * the window can be removed.
 */
@Composable
fun FloatingBubbleCard(
    bubble: Bubble?,
    side: EdgeSide,
    onOpen: (Bubble) -> Unit,
    onDismiss: () -> Unit,
    onHidden: () -> Unit,
    modifier: Modifier = Modifier,
) {
    var shown by remember { mutableStateOf<Bubble?>(null) }
    if (bubble != null) shown = bubble
    val visible = remember { MutableTransitionState(false) }
    visible.targetState = bubble != null
    LaunchedEffect(visible.isIdle, visible.currentState) {
        if (visible.isIdle && !visible.currentState) onHidden()
    }
    val motion = Aura.motion
    val animate = motion.enabled(MotionCategory.Feedback)
    val origin = TransformOrigin(if (side == EdgeSide.Right) 1f else 0f, 0.3f)
    val enter = if (animate) scaleIn(motion.spring(), initialScale = 0.6f, transformOrigin = origin) + fadeIn(motion.fade()) else fadeIn(motion.fade())
    val exit = fadeOut(motion.fade()) + if (animate) scaleOut(targetScale = 0.85f, transformOrigin = origin) else ExitTransition.None
    AnimatedVisibility(visible, modifier, enter = enter, exit = exit) {
        val b = shown ?: return@AnimatedVisibility
        val c = Aura.colors
        val accent = if (b.approval) c.primary else severityColor(b.severity)
        // The corner nearest Luma is sharp, like a speech bubble's tail. Physical corners: her side does not flip in Arabic.
        val shape = if (side == EdgeSide.Right) AbsoluteRoundedCornerShape(20.dp, 6.dp, 20.dp, 20.dp) else AbsoluteRoundedCornerShape(6.dp, 20.dp, 20.dp, 20.dp)
        Row(
            Modifier
                .padding(6.dp)
                .widthIn(max = 280.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.BUBBLE).overOtherApps(), shape)
                .clickable { onOpen(b) }
                .padding(start = 12.dp, end = 4.dp, top = 10.dp, bottom = 10.dp),
            verticalAlignment = Alignment.Top,
        ) {
            Box(Modifier.padding(top = 6.dp).size(8.dp).clip(CircleShape).background(accent))
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f, fill = false)) {
                Text(
                    b.text,
                    style = Aura.typography.bodySmall.copy(color = c.onSurface, textDirection = TextDirection.Content),
                    maxLines = 4,
                    overflow = TextOverflow.Ellipsis,
                )
                if (b.approval) {
                    Spacer(Modifier.height(8.dp))
                    AuraButton(stringResource(R.string.luma_float_review), { onOpen(b) }, style = AuraButtonStyle.Tonal, compact = true)
                }
            }
            AuraIconButton(AuraIcons.Close, stringResource(R.string.luma_float_dismiss), onDismiss, tint = c.onSurfaceMuted, size = 32.dp, iconSize = 16.dp)
        }
    }
}

@Composable
private fun severityColor(severity: Severity?): Color {
    val c = Aura.colors
    return when (severity) {
        null, Severity.Info -> c.primary
        Severity.Low -> c.cyan
        Severity.Medium -> c.warning
        Severity.High -> c.warm
        Severity.Critical -> c.danger
    }
}

// ---- Chat ------------------------------------------------------------------------------------ //

/**
 * Luma's conversation in a card above other apps: the same chat, approvals and voice input as
 * her page, in a smaller frame. [onOpenPage] continues on her page in Aura; [onClose] folds the
 * card back into the character.
 */
@Composable
fun FloatingChatPanel(
    session: LumaSession,
    onClose: () -> Unit,
    onOpenPage: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val host = LocalLumaHost.current
    val context = LocalContext.current
    val texts = remember(context.resources.configuration) { LumaTexts(context.resources) }
    val items by session.items.collectAsState()
    val listening by session.listening.collectAsState()
    val thinking by session.thinking.collectAsState()
    val busy by session.busy.collectAsState()
    val state by session.puppet.state.collectAsState()
    val voiceError by session.voiceError.collectAsState()
    var draft by rememberSaveable { mutableStateOf("") }

    DisposableEffect(session) {
        val release = session.appear(Surface.FloatingChat)
        onDispose(release)
    }
    // Permission cards follow what the user granted in the meantime.
    LaunchedEffect(items, host) {
        if (host == null) return@LaunchedEffect
        items.filterIsInstance<ChatItem.Permission>().filter { !it.granted && host.hasCapability(it.capability) }.forEach { session.permissionGranted(it.capability) }
    }

    val c = Aura.colors
    val status = when {
        listening != null -> stringResource(R.string.luma_status_listening)
        thinking || state == LumaState.Thinking -> stringResource(R.string.luma_status_thinking)
        busy -> stringResource(R.string.luma_status_working)
        state == LumaState.Speaking -> stringResource(R.string.luma_status_speaking)
        else -> stringResource(R.string.luma_status_ready)
    }
    Column(modifier.auraSurface(Aura.theme.material(MaterialRoles.PANEL).overOtherApps(), RoundedCornerShape(28.dp))) {
        Row(Modifier.fillMaxWidth().padding(start = 14.dp, end = 4.dp, top = 6.dp, bottom = 2.dp), verticalAlignment = Alignment.CenterVertically) {
            IconBadge(AuraIcons.Luma, c.primary, size = 32.dp)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.luma_title), style = Aura.typography.title.copy(color = c.onSurface), maxLines = 1)
                Text(status, style = Aura.typography.caption.copy(color = c.onSurfaceMuted), maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            if (busy) AuraIconButton(AuraIcons.Close, stringResource(R.string.luma_stop), { session.stop() }, tint = c.danger, size = 40.dp, iconSize = 20.dp)
            AuraIconButton(AuraIcons.Expand, stringResource(R.string.luma_float_open_page), onOpenPage, size = 40.dp, iconSize = 20.dp)
            AuraIconButton(AuraIcons.Minus, stringResource(R.string.luma_float_close), onClose, size = 40.dp, iconSize = 20.dp)
        }
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (items.isEmpty()) {
                Text(
                    stringResource(R.string.luma_greeting_body),
                    Modifier.align(Alignment.Center).padding(horizontal = 24.dp),
                    style = Aura.typography.bodySmall.copy(color = c.onSurfaceMuted),
                    textAlign = TextAlign.Center,
                )
            } else {
                Conversation(items, session, texts, host, compact = true)
            }
        }
        AnimatedVisibility(voiceError != null, enter = expandVertically() + fadeIn(), exit = shrinkVertically() + fadeOut()) {
            val e = voiceError ?: return@AnimatedVisibility
            Notice(texts.voiceError(e), AuraIcons.MicOff, c.warning) {
                if (e == SpeechError.Permission && host != null) AuraButton(stringResource(R.string.luma_allow), { session.dismissVoiceError(); host.requestMicrophone() }, compact = true, style = AuraButtonStyle.Tonal)
                AuraIconButton(AuraIcons.Close, stringResource(R.string.luma_cancel), { session.dismissVoiceError() }, size = 40.dp, iconSize = 18.dp)
            }
        }
        InputBar(
            draft = draft,
            onDraft = { draft = it },
            listening = listening,
            bottomInset = 0.dp,
            onSend = { session.send(draft); draft = "" },
            onMic = { micPressed(session, host) },
            onCancelListening = { session.cancelListening() },
            systemInsets = false,
            buttonSize = 44.dp,
        )
    }
}

/**
 * Luma's bubble and chat float above other apps, whose pixels Aura cannot blur, so glass there
 * falls back to its no-backdrop tint. A higher floor keeps text readable over any content.
 */
private fun MaterialSpec.overOtherApps(): MaterialSpec = if (opacity >= OVER_APPS_OPACITY) this else copy(opacity = OVER_APPS_OPACITY)

private const val OVER_APPS_OPACITY = 0.97f
