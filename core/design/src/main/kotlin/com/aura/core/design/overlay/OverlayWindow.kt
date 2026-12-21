package com.aura.core.design.overlay

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.PixelFormat
import android.graphics.Rect
import android.os.Build
import android.view.Gravity
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowInsets
import android.view.WindowManager
import android.widget.FrameLayout
import android.window.OnBackInvokedCallback
import android.window.OnBackInvokedDispatcher
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.ComposeView
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.LifecycleRegistry
import androidx.lifecycle.ViewModelStore
import androidx.lifecycle.ViewModelStoreOwner
import androidx.lifecycle.setViewTreeLifecycleOwner
import androidx.lifecycle.setViewTreeViewModelStoreOwner
import androidx.savedstate.SavedStateRegistry
import androidx.savedstate.SavedStateRegistryController
import androidx.savedstate.SavedStateRegistryOwner
import androidx.savedstate.setViewTreeSavedStateRegistryOwner

/**
 * A Compose window above other apps: an accessibility overlay (opened from Aura's accessibility
 * service) or an application overlay (needs "Display over other apps"). It owns its lifecycle:
 * composition exists only while the window is attached, so a hidden window costs no frames.
 *
 * [type] is a `WindowManager.LayoutParams` window type; [context] must be allowed to add it (the
 * accessibility service itself for `TYPE_ACCESSIBILITY_OVERLAY`).
 *
 * A [focusable] window takes input focus while shown, so Back reaches [onBack] instead of the app
 * underneath, and [onFocusLost] tells when the user moved on (Home, Recents, the notification shade).
 *
 * With [excludeSystemGestures], touches that start on the window are kept from gesture navigation:
 * without it, a swipe that starts on a window at the screen edge is taken as the system Back
 * gesture. Android honours at most 200 dp of such exclusion per screen edge.
 */
class OverlayWindow(
    private val context: Context,
    type: Int,
    private val onOutsideTouch: (() -> Unit)? = null,
    /** Called with true while another app hides the status bar (full screen, games), where reported. */
    private val onFullscreenChanged: ((Boolean) -> Unit)? = null,
    focusable: Boolean = false,
    private val onBack: (() -> Unit)? = null,
    private val onFocusLost: (() -> Unit)? = null,
    private val excludeSystemGestures: Boolean = false,
    private val content: @Composable () -> Unit,
) : LifecycleOwner, SavedStateRegistryOwner, ViewModelStoreOwner {
    private val windowManager = context.getSystemService(WindowManager::class.java)
    private val registry = LifecycleRegistry(this)
    private val savedState = SavedStateRegistryController.create(this)
    override val lifecycle: Lifecycle get() = registry
    override val savedStateRegistry: SavedStateRegistry get() = savedState.savedStateRegistry
    override val viewModelStore = ViewModelStore()
    private var view: View? = null
    private var lastFullscreen: Boolean? = null
    private var backCallback: Any? = null

    /** The window's layout; change it through [show] or [update]. */
    val params = WindowManager.LayoutParams(
        WindowManager.LayoutParams.WRAP_CONTENT,
        WindowManager.LayoutParams.WRAP_CONTENT,
        type,
        (if (focusable) 0 else WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE) or
            WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or
            WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or
            (if (onOutsideTouch != null) WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH else 0),
        PixelFormat.TRANSLUCENT,
    ).apply {
        gravity = Gravity.TOP or Gravity.START
        layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
        setFitInsetsTypes(0)
    }

    val isShown: Boolean get() = view != null

    init {
        savedState.performAttach()
        savedState.performRestore(null)
        registry.currentState = Lifecycle.State.CREATED
    }

    /** Adds the window (or updates it when already shown). Returns false when Android refuses it. */
    @SuppressLint("ClickableViewAccessibility")
    fun show(configure: WindowManager.LayoutParams.() -> Unit = {}): Boolean {
        check(registry.currentState != Lifecycle.State.DESTROYED) { "overlay destroyed" }
        params.configure()
        view?.let { v -> return runCatching { windowManager.updateViewLayout(v, params) }.isSuccess }
        val compose = ComposeView(context).apply { setContent(content) }
        val root = Root(context, onBack, excludeSystemGestures).apply {
            setViewTreeLifecycleOwner(this@OverlayWindow)
            setViewTreeSavedStateRegistryOwner(this@OverlayWindow)
            setViewTreeViewModelStoreOwner(this@OverlayWindow)
            addView(compose, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))
            if (onOutsideTouch != null) {
                setOnTouchListener { _, e -> if (e.actionMasked == MotionEvent.ACTION_OUTSIDE) onOutsideTouch.invoke(); false }
            }
            if (onFullscreenChanged != null) {
                setOnApplyWindowInsetsListener { view, insets ->
                    val fullscreen = !insets.isVisible(WindowInsets.Type.statusBars())
                    if (fullscreen != lastFullscreen) { lastFullscreen = fullscreen; onFullscreenChanged.invoke(fullscreen) }
                    view.onApplyWindowInsets(insets)
                }
            }
            if (onFocusLost != null) {
                var hadFocus = false
                viewTreeObserver.addOnWindowFocusChangeListener(ViewTreeObserver.OnWindowFocusChangeListener { has ->
                    if (has) hadFocus = true else if (hadFocus) { hadFocus = false; onFocusLost.invoke() }
                })
            }
            if (onBack != null && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                addOnAttachStateChangeListener(object : View.OnAttachStateChangeListener {
                    override fun onViewAttachedToWindow(v: View) = registerBack(v)
                    override fun onViewDetachedFromWindow(v: View) = unregisterBack(v)
                })
            }
        }
        // Throws when the permission was revoked or the accessibility service went away.
        if (runCatching { windowManager.addView(root, params) }.isFailure) {
            compose.disposeComposition()
            return false
        }
        view = root
        registry.currentState = Lifecycle.State.RESUMED
        return true
    }

    /** Android 13+: Back arrives as a callback when the app opts into predictive back, else as a key. */
    private fun registerBack(v: View) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) return
        val dispatcher = v.findOnBackInvokedDispatcher() ?: return
        val cb = OnBackInvokedCallback { onBack?.invoke() }
        dispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_OVERLAY, cb)
        backCallback = cb
    }

    private fun unregisterBack(v: View) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) return
        val cb = backCallback as? OnBackInvokedCallback ?: return
        v.findOnBackInvokedDispatcher()?.unregisterOnBackInvokedCallback(cb)
        backCallback = null
    }

    /** The window's root: delivers the Back key where Android still sends it as a key. */
    private class Root(context: Context, private val onBack: (() -> Unit)?, private val exclude: Boolean) : FrameLayout(context) {
        override fun onLayout(changed: Boolean, left: Int, top: Int, right: Int, bottom: Int) {
            super.onLayout(changed, left, top, right, bottom)
            if (exclude && changed) systemGestureExclusionRects = listOf(Rect(0, 0, right - left, bottom - top))
        }

        override fun dispatchKeyEvent(event: KeyEvent): Boolean {
            if (onBack != null && event.keyCode == KeyEvent.KEYCODE_BACK) {
                if (event.action == KeyEvent.ACTION_UP && !event.isCanceled) onBack.invoke()
                return true
            }
            return super.dispatchKeyEvent(event)
        }
    }

    fun update(configure: WindowManager.LayoutParams.() -> Unit) {
        params.configure()
        view?.let { v -> runCatching { windowManager.updateViewLayout(v, params) } }
    }

    /** Removes the window and its composition; [show] adds it again. */
    fun hide() {
        val v = view ?: return
        view = null
        registry.currentState = Lifecycle.State.CREATED
        runCatching { windowManager.removeViewImmediate(v) }
        ((v as? FrameLayout)?.getChildAt(0) as? ComposeView)?.disposeComposition()
    }

    fun destroy() {
        hide()
        registry.currentState = Lifecycle.State.DESTROYED
        viewModelStore.clear()
    }
}
