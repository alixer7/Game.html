package com.aura.app.edge

import android.content.ComponentCallbacks
import android.content.Context
import android.content.res.Configuration
import android.os.SystemClock
import android.view.Gravity
import android.view.WindowInsets
import android.view.WindowManager
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import com.aura.app.AuraGraph
import com.aura.app.shell.rememberRenderQuality
import com.aura.core.design.overlay.OverlayWindow
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.EdgeBackdrop
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.theme.ReduceMotionMode
import com.aura.feature.edge.EdgeHandle
import com.aura.feature.edge.EdgeNoticeBubble
import com.aura.feature.edge.EdgePanelController
import com.aura.feature.edge.EdgePanelLayer
import com.aura.feature.edge.HandleTouchWidth
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlin.math.max
import kotlin.math.roundToInt

/**
 * The edge panel above other apps, in three windows so that only the thin handle stays on screen:
 *
 *  - the handle on the screen edge, never focusable. In full-screen apps it is made invisible and
 *    untouchable rather than removed, so Android keeps telling it when the status bar returns;
 *  - while the panel is open, a full-screen window that takes focus, so Back and a tap outside
 *    close it, with the app behind blurred (where Android allows window blur) or dimmed;
 *  - a small bubble with the result of an action, which outlives the panel.
 *
 * [context] must be allowed to add [windowType] windows: Aura's accessibility service for
 * accessibility overlays, a window context for app overlays.
 */
class EdgePanelOverlay(
    private val context: Context,
    private val windowType: Int,
    private val graph: AuraGraph,
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val wm = context.getSystemService(WindowManager::class.java)
    private val density get() = context.resources.displayMetrics.density
    val controller = EdgePanelController(graph.config, AndroidEdgePanelHost(context, graph), scope)

    private var fullscreen = false
    private var backdropLevel = 0f
    private var backdropJob: Job? = null

    private val handle: OverlayWindow = OverlayWindow(context, windowType, onFullscreenChanged = ::onFullscreen) {
        Themed {
            val prefs by controller.prefs.collectAsState()
            val expanded by controller.expanded.collectAsState()
            val alpha by animateFloatAsState(if (expanded) 0f else 1f, label = "handle")
            EdgeHandle(prefs, onOpen = controller::open, onMove = ::moveHandle, onMoveEnd = controller::endHandleDrag, modifier = Modifier.alpha(alpha))
        }
    }

    private val panel: OverlayWindow = OverlayWindow(context, windowType, focusable = true, onBack = ::back, onFocusLost = ::onPanelFocusLost) {
        Themed { EdgePanelLayer(controller, onHidden = ::hidePanel) }
    }

    private val bubble: OverlayWindow = OverlayWindow(context, windowType) {
        Themed { EdgeNoticeBubble(controller, onHidden = ::hideBubble) }
    }

    /** Rotation and screen-size changes move the handle with the screen. */
    private val configCallbacks = object : ComponentCallbacks {
        override fun onConfigurationChanged(newConfig: Configuration) { scope.launch(Dispatchers.Main) { placeHandle() } }
        @Deprecated("Deprecated in Java") override fun onLowMemory() = Unit
    }

    /** Shows the handle; false when Android refuses the window (permission revoked, service gone). */
    fun start(): Boolean {
        if (!placeHandle()) { stop(); return false }
        context.applicationContext.registerComponentCallbacks(configCallbacks)
        scope.launch { controller.prefs.collect { placeHandle(); if (panel.isShown) applyBackdrop(backdropLevel) } }
        scope.launch { controller.dragY.collect { if (it != null) placeHandle() } }
        scope.launch { controller.expanded.collect { open -> if (open) showPanel() else animateBackdrop(0f) } }
        scope.launch { controller.notice.collect { if (it != null && !bubble.isShown) showBubble() } }
        return true
    }

    fun stop() {
        scope.cancel()
        runCatching { context.applicationContext.unregisterComponentCallbacks(configCallbacks) }
        handle.destroy()
        panel.destroy()
        bubble.destroy()
    }

    // ---- Handle --------------------------------------------------------------------------------

    private fun screenHeight(): Int =
        runCatching { wm.maximumWindowMetrics.bounds.height() }.getOrNull()?.takeIf { it > 0 } ?: context.resources.displayMetrics.heightPixels

    private fun placeHandle(): Boolean {
        val p = controller.prefs.value
        val hidden = p.hideInFullscreen && fullscreen
        val screen = screenHeight()
        val w = (max(HandleTouchWidth.value, p.handleWidth) * density).roundToInt()
        val h = (p.handleHeight * density).roundToInt()
        val centre = (controller.dragY.value ?: p.handleY) * screen
        return handle.show {
            width = w
            height = h
            // LEFT/RIGHT, not START/END: the screen edge does not flip in right-to-left languages.
            gravity = Gravity.TOP or if (p.side == EdgeSide.Right) Gravity.RIGHT else Gravity.LEFT
            x = 0
            y = (centre - h / 2f).roundToInt().coerceIn(0, max(0, screen - h))
            alpha = if (hidden) 0f else 1f
            flags = if (hidden) flags or WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE else flags and WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE.inv()
        }
    }

    private fun moveHandle(rawY: Float) { controller.dragHandle(rawY / screenHeight()) }

    private fun onFullscreen(on: Boolean) {
        fullscreen = on
        // Reported while Android dispatches insets: re-lay the window out afterwards.
        scope.launch(Dispatchers.Main) {
            placeHandle()
            if (on && controller.prefs.value.hideInFullscreen) controller.close()
        }
    }

    // ---- Panel ---------------------------------------------------------------------------------

    private fun showPanel() {
        val shown = panel.show {
            width = WindowManager.LayoutParams.MATCH_PARENT
            height = WindowManager.LayoutParams.MATCH_PARENT
            gravity = Gravity.TOP or Gravity.LEFT
            x = 0
            y = 0
        }
        if (!shown) { controller.close(); return }
        animateBackdrop(1f)
    }

    private fun hidePanel() {
        backdropJob?.cancel()
        backdropLevel = 0f
        panel.hide()
    }

    private fun back() { if (!controller.back()) controller.close() }

    /** Home, Recents or the notification shade took over: fold the panel away. */
    private fun onPanelFocusLost() { controller.close() }

    private fun applyBackdrop(level: Float) {
        val mode = controller.prefs.value.backdrop
        val blur = mode == EdgeBackdrop.Blur && wm.isCrossWindowBlurEnabled
        panel.update {
            if (blur) {
                flags = flags or WindowManager.LayoutParams.FLAG_BLUR_BEHIND
                blurBehindRadius = (BLUR_DP * density * level).roundToInt()
            } else {
                flags = flags and WindowManager.LayoutParams.FLAG_BLUR_BEHIND.inv()
            }
            if (mode == EdgeBackdrop.None) {
                flags = flags and WindowManager.LayoutParams.FLAG_DIM_BEHIND.inv()
            } else {
                flags = flags or WindowManager.LayoutParams.FLAG_DIM_BEHIND
                // A blur needs only a touch of dim; without blur (off, unsupported, battery saver) dim a little more.
                dimAmount = (if (blur) 0.1f else 0.24f) * level
            }
        }
    }

    /** Fades the blur and dim with the panel (the window manager has no animation for them). */
    private fun animateBackdrop(to: Float) {
        backdropJob?.cancel()
        if (!panel.isShown) return
        val reduce = graph.config.current.theme.motion.reduceMotion == ReduceMotionMode.On
        if (reduce || controller.prefs.value.backdrop == EdgeBackdrop.None) {
            backdropLevel = to
            applyBackdrop(to)
            return
        }
        val from = backdropLevel
        val ms = (if (to > from) 220f else 160f) / controller.prefs.value.animationSpeed.coerceIn(0.25f, 3f)
        backdropJob = scope.launch {
            val start = SystemClock.uptimeMillis()
            while (isActive) {
                val t = ((SystemClock.uptimeMillis() - start) / ms).coerceIn(0f, 1f)
                backdropLevel = from + (to - from) * t
                applyBackdrop(backdropLevel)
                if (t >= 1f) break
                delay(16)
            }
        }
    }

    // ---- Result bubble -------------------------------------------------------------------------

    private fun showBubble() {
        val navBar = runCatching { wm.maximumWindowMetrics.windowInsets.getInsets(WindowInsets.Type.navigationBars()).bottom }.getOrDefault(0)
        bubble.show {
            width = WindowManager.LayoutParams.WRAP_CONTENT
            height = WindowManager.LayoutParams.WRAP_CONTENT
            gravity = Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL
            y = navBar + (BUBBLE_LIFT_DP * density).roundToInt()
        }
    }

    private fun hideBubble() { bubble.hide() }

    /** The user's theme and render quality, as in Aura's own windows. */
    @Composable
    private fun Themed(content: @Composable () -> Unit) {
        val config by graph.config.state.collectAsState()
        val quality = rememberRenderQuality(graph, config.performance)
        AuraTheme(config.theme, quality = quality, content = content)
    }

    private companion object {
        const val BLUR_DP = 18f
        const val BUBBLE_LIFT_DP = 72f
    }
}
