package com.aura.app.luma

import android.content.ComponentCallbacks
import android.content.Context
import android.content.Intent
import android.content.res.Configuration
import android.graphics.Insets
import android.graphics.Rect
import android.os.SystemClock
import android.provider.Settings
import android.view.Gravity
import android.view.WindowInsets
import android.view.WindowManager
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.aura.app.AuraGraph
import com.aura.app.overlay.OverlayTheme
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.design.overlay.OverlayWindow
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.ReduceMotionMode
import com.aura.core.system.AuraLinks
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.GrantRoute
import com.aura.luma.ui.Bubble
import com.aura.luma.ui.FloatingBubbleCard
import com.aura.luma.ui.FloatingChatPanel
import com.aura.luma.ui.FloatingFigure
import com.aura.luma.ui.FloatingFigureSize
import com.aura.luma.ui.FloatingMode
import com.aura.luma.ui.FloatingRules
import com.aura.luma.ui.FrontApp
import com.aura.luma.ui.LocalLumaHost
import com.aura.luma.ui.LumaHost
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/**
 * Luma above other apps, in three windows:
 *
 *  - the figure, small and never focusable, docked to a screen edge. While she must not show
 *    (full screen, a game, an app rule, Aura itself in front) the window stays as an invisible,
 *    untouchable pixel, so Android keeps reporting when the status bar comes back;
 *  - a bubble next to her with a notice or an approval, which goes away on its own;
 *  - the chat card, which takes focus for typing. Back or a touch outside folds it away.
 *
 * [context] must be allowed to add [windowType] windows: Aura's accessibility service for
 * accessibility overlays, a window context for app overlays.
 */
class FloatingLumaOverlay(
    private val context: Context,
    private val windowType: Int,
    private val graph: AuraGraph,
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val wm = context.getSystemService(WindowManager::class.java)
    private val density get() = context.resources.displayMetrics.density
    private val engine = graph.luma
    private val session = engine.session
    private val prefs get() = graph.config.current.luma
    private val host = OverlayLumaHost(context, graph, scope)

    /** Tucked away by a long press, until a tap or a drag brings her back. */
    private val tucked = MutableStateFlow(false)
    private val mode = MutableStateFlow(FloatingMode.Hidden)
    private val bubble = MutableStateFlow<Bubble?>(null)
    /** Out from behind the edge while a bubble or the chat is up. */
    private val peeking = MutableStateFlow(false)
    private var bubbleTimer: Job? = null
    private var moveJob: Job? = null
    private var dragOrigin: IntArray? = null
    private var x = 0
    private var y = 0
    private var placed = false
    private var chatClosedAt = 0L

    private val figure: OverlayWindow = OverlayWindow(context, windowType, onFullscreenChanged = ::onFullscreen) {
        OverlayTheme(graph) {
            val m by mode.collectAsState()
            val peek by peeking.collectAsState()
            val config by graph.config.state.collectAsState()
            if (m != FloatingMode.Hidden) {
                FloatingFigure(
                    session,
                    tucked = m == FloatingMode.Minimized && !peek,
                    side = config.luma.dockSide,
                    onTap = ::tap,
                    onLongPress = ::toggleTuck,
                    onDragStart = ::dragStart,
                    onDrag = ::drag,
                    onDragEnd = ::dragEnd,
                    modifier = Modifier.fillMaxSize(),
                    maxFps = when (config.performance.profile) {
                        PerformanceProfile.Economy -> 24
                        PerformanceProfile.Balanced -> 30
                        PerformanceProfile.Ultra -> 60
                    },
                )
            }
        }
    }

    private val bubbleWindow: OverlayWindow = OverlayWindow(context, windowType) {
        OverlayTheme(graph) {
            val b by bubble.collectAsState()
            val config by graph.config.state.collectAsState()
            FloatingBubbleCard(b, config.luma.dockSide, onOpen = { openChat() }, onDismiss = ::dismissBubble, onHidden = ::bubbleHidden)
        }
    }

    private val chat: OverlayWindow = OverlayWindow(context, windowType, onOutsideTouch = ::closeChat, focusable = true, onBack = ::closeChat) {
        OverlayTheme(graph) {
            CompositionLocalProvider(LocalLumaHost provides host) {
                FloatingChatPanel(session, onClose = ::closeChat, onOpenPage = ::openPage, modifier = Modifier.fillMaxSize().padding(4.dp))
            }
        }
    }

    /** Rotation and screen-size changes move her with the screen. */
    private val configCallbacks = object : ComponentCallbacks {
        override fun onConfigurationChanged(newConfig: Configuration) {
            scope.launch(Dispatchers.Main) {
                closeChat()
                dismissBubble()
                place(animate = false)
            }
        }
        @Deprecated("Deprecated in Java") override fun onLowMemory() = Unit
    }

    /** Adds her windows; false when Android refuses them (permission revoked, service gone). */
    fun start(): Boolean {
        if (!figure.show { sentinel() }) { stop(); return false }
        context.applicationContext.registerComponentCallbacks(configCallbacks)
        scope.launch {
            combine(graph.config.state.map { it.luma }.distinctUntilChanged(), engine.foreground, graph.visible, tucked) { p, front, auraVisible, t ->
                FloatingRules.mode(p, FrontApp(front.packageName, front.fullscreen, front.isGame, aura = auraVisible || front.packageName == context.packageName), t)
            }.distinctUntilChanged().collect(::applyMode)
        }
        scope.launch {
            // Size, side, height and opacity changed in Settings or by a drag.
            graph.config.state.map { Placement(it.luma.size, it.luma.dockSide, it.luma.positionY, it.luma.opacity) }
                .distinctUntilChanged().drop(1).collect { place(animate = true) }
        }
        scope.launch { session.bubbles.collect(::onBubble) }
        return true
    }

    fun stop() {
        scope.cancel()
        runCatching { context.applicationContext.unregisterComponentCallbacks(configCallbacks) }
        figure.destroy()
        bubbleWindow.destroy()
        chat.destroy()
    }

    private data class Placement(val size: Float, val side: EdgeSide, val y: Float, val opacity: Float)

    // ---- Visibility --------------------------------------------------------------------------- //

    private fun applyMode(m: FloatingMode) {
        mode.value = m
        if (m == FloatingMode.Hidden) {
            closeChat()
            dismissBubble()
            moveJob?.cancel()
            figure.update { sentinel() }
            placed = false
        } else {
            if (m == FloatingMode.Shown) peeking.value = false
            place(animate = placed)
            placed = true
        }
    }

    private fun onFullscreen(on: Boolean) {
        // Reported while Android dispatches insets: act afterwards.
        scope.launch(Dispatchers.Main) { engine.reportFullscreen(on) }
    }

    private fun WindowManager.LayoutParams.sentinel() {
        width = 1
        height = 1
        gravity = Gravity.TOP or Gravity.LEFT
        x = 0
        y = 0
        alpha = 0f
        flags = flags or WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
    }

    // ---- Placement ---------------------------------------------------------------------------- //

    private fun bounds(): Rect =
        runCatching { wm.maximumWindowMetrics.bounds }.getOrNull()?.takeIf { !it.isEmpty }
            ?: Rect(0, 0, context.resources.displayMetrics.widthPixels, context.resources.displayMetrics.heightPixels)

    /** System bars and cutouts, whether shown or not, so her place does not jump when they hide. */
    private fun insets(): Insets = runCatching {
        wm.maximumWindowMetrics.windowInsets.getInsetsIgnoringVisibility(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
    }.getOrDefault(Insets.NONE)

    private fun figureSize(): Int = (FloatingFigureSize.value * prefs.size.coerceIn(0.6f, 1.6f) * density).roundToInt()

    private fun dp(v: Float): Int = (v * density).roundToInt()

    /** Where she rests: on her side, at her height, tucked half behind the edge when minimized. */
    private fun restingPosition(): IntArray {
        val p = prefs
        val s = figureSize()
        val b = bounds()
        val i = insets()
        val tuck = mode.value == FloatingMode.Minimized && !peeking.value
        val hidden = (s * TUCKED_SHARE).roundToInt()
        val rx = when {
            p.dockSide == EdgeSide.Left && tuck -> -hidden
            p.dockSide == EdgeSide.Left -> i.left + dp(EDGE_MARGIN_DP)
            tuck -> b.width() - s + hidden
            else -> b.width() - i.right - dp(EDGE_MARGIN_DP) - s
        }
        val top = i.top + dp(EDGE_MARGIN_DP)
        val bottom = b.height() - i.bottom - dp(EDGE_MARGIN_DP) - s
        val ry = (p.positionY * b.height() - s / 2f).roundToInt().coerceIn(top, max(top, bottom))
        return intArrayOf(rx, ry)
    }

    private fun place(animate: Boolean) {
        if (mode.value == FloatingMode.Hidden || dragOrigin != null) return
        val (tx, ty) = restingPosition()
        moveTo(tx, ty, animate)
    }

    private fun animationsOff(): Boolean =
        graph.config.current.theme.motion.reduceMotion == ReduceMotionMode.On ||
            Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) == 0f

    /** Glides the figure window to its place (the window manager has no animation for moves). */
    private fun moveTo(tx: Int, ty: Int, animate: Boolean) {
        moveJob?.cancel()
        if (!animate || animationsOff() || (x == tx && y == ty)) {
            x = tx
            y = ty
            layoutFigure()
            followFigure()
            return
        }
        val fx = x
        val fy = y
        val ms = SETTLE_MS / graph.config.current.theme.motion.speed.coerceIn(0.25f, 3f)
        moveJob = scope.launch {
            val start = SystemClock.uptimeMillis()
            while (isActive) {
                val t = ((SystemClock.uptimeMillis() - start) / ms).coerceIn(0f, 1f)
                val e = 1f - (1f - t) * (1f - t) * (1f - t)
                x = (fx + (tx - fx) * e).roundToInt()
                y = (fy + (ty - fy) * e).roundToInt()
                layoutFigure()
                if (t >= 1f) break
                delay(16)
            }
            followFigure()
        }
    }

    private fun layoutFigure() {
        val s = figureSize()
        figure.update {
            width = s
            height = s
            // LEFT, not START: the screen edge does not flip in right-to-left languages.
            gravity = Gravity.TOP or Gravity.LEFT
            this.x = this@FloatingLumaOverlay.x
            this.y = this@FloatingLumaOverlay.y
            alpha = prefs.opacity.coerceIn(0.3f, 1f)
            flags = flags and WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE.inv()
        }
    }

    /** The bubble and the chat stay next to her. */
    private fun followFigure() {
        if (bubbleWindow.isShown) bubbleWindow.update { bubbleLayout() }
        if (chat.isShown) chat.update { chatLayout() }
    }

    // ---- Touch -------------------------------------------------------------------------------- //

    private fun tap() {
        if (tucked.value) { tucked.value = false; return }
        // The touch that just folded the chat away (it lands outside the chat) must not reopen it.
        if (SystemClock.uptimeMillis() - chatClosedAt < REOPEN_GUARD_MS) return
        if (chat.isShown) closeChat() else openChat()
    }

    private fun toggleTuck() {
        closeChat()
        tucked.value = !tucked.value
    }

    private fun dragStart() {
        moveJob?.cancel()
        closeChat()
        dismissBubble()
        dragOrigin = intArrayOf(x, y)
    }

    private fun drag(dx: Float, dy: Float) {
        val o = dragOrigin ?: return
        x = o[0] + dx.roundToInt()
        y = o[1] + dy.roundToInt()
        layoutFigure()
    }

    private fun dragEnd(vx: Float, vy: Float) {
        dragOrigin = null
        val s = figureSize()
        val b = bounds()
        val i = insets()
        val margin = dp(EDGE_MARGIN_DP)
        val side = FloatingRules.dockSide(x + s / 2f, b.width().toFloat(), vx, FLING_DP_PER_S * density)
        val restY = FloatingRules.restY(
            centerY = y + s / 2f, velocityY = vy,
            top = i.top + margin + s / 2f, bottom = b.height() - i.bottom - margin - s / 2f,
            screenHeight = b.height().toFloat(),
        )
        // Moving her on purpose brings her out from behind the edge.
        tucked.value = false
        val moved = prefs.dockSide != side || prefs.positionY != restY
        graph.config.update { it.copy(luma = it.luma.copy(dockSide = side, positionY = restY)) }
        // A change of side or height is placed by the configuration collector.
        if (!moved) place(animate = true)
    }

    // ---- Bubbles ------------------------------------------------------------------------------ //

    private fun onBubble(b: Bubble) {
        if (chat.isShown) return // The conversation already shows it.
        if (!FloatingRules.showsBubble(mode.value, b)) return
        bubbleTimer?.cancel()
        bubble.value = b
        if (mode.value == FloatingMode.Minimized && !peeking.value) {
            peeking.value = true
            place(animate = true)
        }
        if (!bubbleWindow.show { bubbleLayout() }) bubble.value = null
        bubbleTimer = scope.launch {
            delay(FloatingRules.bubbleMillis(b))
            bubble.value = null
        }
    }

    private fun WindowManager.LayoutParams.bubbleLayout() {
        val s = figureSize()
        val gap = dp(BUBBLE_GAP_DP)
        val (fx, fy) = restingPosition()
        val right = prefs.dockSide == EdgeSide.Right
        width = WindowManager.LayoutParams.WRAP_CONTENT
        height = WindowManager.LayoutParams.WRAP_CONTENT
        gravity = Gravity.TOP or if (right) Gravity.RIGHT else Gravity.LEFT
        // With RIGHT gravity x is measured from the right edge to the window's right edge.
        x = if (right) bounds().width() - fx + gap else fx + s + gap
        y = fy + (s * 0.08f).roundToInt()
    }

    private fun dismissBubble() {
        bubbleTimer?.cancel()
        bubble.value = null
    }

    /** The bubble finished fading out. */
    private fun bubbleHidden() {
        bubbleWindow.hide()
        if (peeking.value && !chat.isShown) {
            peeking.value = false
            place(animate = true)
        }
    }

    // ---- Chat --------------------------------------------------------------------------------- //

    private fun openChat() {
        if (mode.value == FloatingMode.Hidden) return
        dismissBubble()
        if (mode.value == FloatingMode.Minimized && !peeking.value) {
            peeking.value = true
            place(animate = true)
        }
        chat.show { chatLayout() }
    }

    private fun closeChat() {
        if (!chat.isShown) return
        chat.hide()
        chatClosedAt = SystemClock.uptimeMillis()
        if (peeking.value && bubble.value == null) {
            peeking.value = false
            place(animate = true)
        }
    }

    /**
     * Beside her side of the screen, above her when she sits low and below her when she sits high,
     * so it covers neither her nor (mostly) the keyboard.
     */
    private fun WindowManager.LayoutParams.chatLayout() {
        val b = bounds()
        val i = insets()
        val margin = dp(CHAT_MARGIN_DP)
        val gap = dp(CHAT_GAP_DP)
        val s = figureSize()
        val (_, fy) = restingPosition()
        val w = min(b.width() - i.left - i.right - 2 * margin, dp(CHAT_MAX_WIDTH_DP))
        val maxH = dp(CHAT_MAX_HEIGHT_DP)
        val minH = min(dp(CHAT_MIN_HEIGHT_DP), b.height() - i.top - i.bottom - 2 * margin)
        val top = i.top + margin
        val bottom = b.height() - i.bottom - margin
        val (t, h) = if (fy + s / 2 < b.height() / 2) {
            val start = fy + s + gap
            val h = (bottom - start).coerceIn(minH, maxH)
            min(start, bottom - h) to h
        } else {
            val h = (fy - gap - top).coerceIn(minH, maxH)
            max(top, fy - gap - h) to h
        }
        width = w
        height = h
        gravity = Gravity.TOP or Gravity.LEFT
        x = if (prefs.dockSide == EdgeSide.Right) b.width() - i.right - margin - w else i.left + margin
        y = t
        softInputMode = WindowManager.LayoutParams.SOFT_INPUT_ADJUST_PAN
    }

    private fun openPage() {
        closeChat()
        host.open(AuraDestination.Luma, null)
    }

    private companion object {
        const val TUCKED_SHARE = 0.55f
        const val EDGE_MARGIN_DP = 4f
        const val BUBBLE_GAP_DP = 2f
        const val CHAT_MARGIN_DP = 12f
        const val CHAT_GAP_DP = 8f
        const val CHAT_MAX_WIDTH_DP = 400f
        const val CHAT_MAX_HEIGHT_DP = 520f
        const val CHAT_MIN_HEIGHT_DP = 300f
        const val SETTLE_MS = 320f
        const val FLING_DP_PER_S = 900f
        const val REOPEN_GUARD_MS = 400L
    }
}

/**
 * Luma's host in windows above other apps. Settings screens open directly; what needs an activity
 * (runtime permissions, the microphone prompt) continues on Luma's page in Aura, where the same
 * conversation and the same permission card are waiting.
 */
internal class OverlayLumaHost(private val context: Context, private val graph: AuraGraph, scope: CoroutineScope) : LumaHost {
    override val microphoneGranted: StateFlow<Boolean> = graph.capabilities.state
        .map { it[Capability.Microphone]?.granted ?: graph.capabilities.has(Capability.Microphone) }
        .stateIn(scope, SharingStarted.Eagerly, graph.capabilities.has(Capability.Microphone))

    /** Android shows the microphone prompt only over an activity: Luma's page asks, then listens. */
    override fun requestMicrophone() = open(AuraDestination.Luma, "")

    override fun requestCapability(capability: String) {
        val c = LumaCapabilities.forKey(capability) ?: return
        val route = graph.capabilities.info(c).route
        if (route is GrantRoute.SystemSettings && (start(route.intent) || route.fallback?.let(::start) == true)) return
        open(AuraDestination.Luma, null)
    }

    override fun hasCapability(capability: String): Boolean = graph.capabilities.check(capability) == CapabilityState.Available

    override fun openSettings() = open(AuraDestination.Settings, "luma")

    fun open(destination: AuraDestination, argument: String?) {
        start(AuraLinks.intent(context, destination, argument))
    }

    private fun start(intent: Intent): Boolean =
        runCatching { context.startActivity(Intent(intent).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); true }.getOrDefault(false)
}
