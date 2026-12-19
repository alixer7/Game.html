package com.aura.app

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.ViewModel
import androidx.lifecycle.lifecycleScope
import com.aura.app.env.AndroidEnvironment
import com.aura.app.env.AndroidFilesHost
import com.aura.app.env.CapabilityRequester
import com.aura.app.shell.AuraShell
import com.aura.app.shell.ShellNavigator
import com.aura.app.shell.ShellFeatures
import com.aura.app.shell.ShellState
import com.aura.app.shell.WindowLook
import com.aura.feature.files.FilesController
import com.aura.feature.home.ActivityAppWidgetBinder
import kotlinx.coroutines.launch

/** Keeps the launcher's place (tab, open pages) across activity re-creation. */
class ShellViewModel : ViewModel() {
    val shell = ShellState()
}

/**
 * Aura's home activity: registered for HOME, single task, never finishes on Back. It hosts the
 * shell, forwards widget-binding results, listens for app-widget updates while visible and
 * applies the theme's system-bar look and frame-rate preference to the window.
 */
class MainActivity : ComponentActivity() {
    private val graph get() = auraGraph
    private val model: ShellViewModel by viewModels()
    private lateinit var binder: ActivityAppWidgetBinder
    private var ready = false
    private var files: FilesController? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT), SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT))
        super.onCreate(savedInstanceState)
        window.isNavigationBarContrastEnforced = false
        val shell = model.shell
        val requester = CapabilityRequester(this, graph.capabilities, graph.privileged.shizuku, shell)
        val env = AndroidEnvironment(this, graph, shell, requester)
        binder = ActivityAppWidgetBinder(this, graph.appWidgetHost)
        val navigator = ShellNavigator(this, graph, shell, env)
        val filesHost = AndroidFilesHost(this, graph, shell, requester)
        val files = FilesController(graph.config, filesHost, lifecycleScope).also { this.files = it }
        val features = ShellFeatures(files = files, filesHost = filesHost)

        // Hold the system splash until the user's configuration is loaded (a few milliseconds),
        // so the default theme never flashes before the user's own.
        val content = findViewById<View>(android.R.id.content)
        content.viewTreeObserver.addOnPreDrawListener(object : ViewTreeObserver.OnPreDrawListener {
            override fun onPreDraw(): Boolean {
                if (!ready) return false
                content.viewTreeObserver.removeOnPreDrawListener(this)
                return true
            }
        })
        lifecycleScope.launch { graph.config.awaitLoaded(); ready = true; content.invalidate() }

        setContent { AuraShell(graph, shell, env, navigator, binder, features, onWindowLook = ::applyLook) }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (intent.action == Intent.ACTION_MAIN && intent.hasCategory(Intent.CATEGORY_HOME)) {
            model.shell.pressHome()
        }
    }

    override fun onStart() {
        super.onStart()
        graph.appWidgetHost.startListening()
    }

    override fun onResume() {
        super.onResume()
        graph.monitor.setLauncherVisible(true)
        graph.capabilities.refresh()
        files?.reload()
    }

    override fun onPause() {
        super.onPause()
        graph.monitor.setLauncherVisible(false)
    }

    override fun onStop() {
        super.onStop()
        graph.appWidgetHost.stopListening()
    }

    @Deprecated("Widget binding and configuration still report through activity results.")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        if (!binder.onActivityResult(requestCode, resultCode)) {
            @Suppress("DEPRECATION")
            super.onActivityResult(requestCode, resultCode, data)
        }
    }

    private var lastLook: WindowLook? = null

    /** Status-bar icon colour, status-bar visibility, wallpaper and preferred refresh rate. */
    private fun applyLook(look: WindowLook) {
        if (look == lastLook || !lifecycle.currentState.isAtLeast(Lifecycle.State.CREATED)) return
        lastLook = look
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
}
