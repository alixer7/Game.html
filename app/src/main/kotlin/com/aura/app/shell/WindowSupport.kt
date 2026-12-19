package com.aura.app.shell

import android.app.Activity
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.compose.runtime.Composable
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.lifecycleScope
import com.aura.app.AuraGraph
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import kotlinx.coroutines.launch

/**
 * Keeps the system splash up until the user's configuration is loaded (a few milliseconds), so
 * the default theme never flashes before the user's own.
 */
fun ComponentActivity.holdUntilConfigLoaded(graph: AuraGraph) {
    var ready = false
    val content = findViewById<View>(android.R.id.content)
    content.viewTreeObserver.addOnPreDrawListener(object : ViewTreeObserver.OnPreDrawListener {
        override fun onPreDraw(): Boolean {
            if (!ready) return false
            content.viewTreeObserver.removeOnPreDrawListener(this)
            return true
        }
    })
    lifecycleScope.launch { graph.config.awaitLoaded(); ready = true; content.invalidate() }
}

/** Status-bar icon colour, status-bar visibility, wallpaper and preferred refresh rate. */
fun Activity.applyWindowLook(look: WindowLook) {
    val controller = WindowCompat.getInsetsController(window, window.decorView)
    controller.isAppearanceLightStatusBars = !look.dark
    controller.isAppearanceLightNavigationBars = !look.dark
    if (look.showStatusBar) controller.show(WindowInsetsCompat.Type.statusBars())
    else {
        controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        controller.hide(WindowInsetsCompat.Type.statusBars())
    }
    if (look.showWallpaper) window.addFlags(WindowManager.LayoutParams.FLAG_SHOW_WALLPAPER)
    else window.clearFlags(WindowManager.LayoutParams.FLAG_SHOW_WALLPAPER)
    window.attributes = window.attributes.apply { preferredRefreshRate = look.maxFps.toFloat() }
}

/**
 * The user's theme and render quality for one of Aura's secondary windows (Phone, the call
 * screen): an opaque window with the status bar shown.
 */
@Composable
fun AuraWindowTheme(graph: AuraGraph, activity: Activity, content: @Composable () -> Unit) {
    val config by graph.config.state.collectAsState()
    val quality = rememberRenderQuality(graph, config.performance)
    AuraTheme(config.theme, quality = quality) {
        val dark = Aura.colors.isDark
        SideEffect { activity.applyWindowLook(WindowLook(dark, showStatusBar = true, showWallpaper = false, maxFps = quality.maxFps)) }
        content()
    }
}
