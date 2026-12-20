package com.aura.app

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.ViewModel
import androidx.lifecycle.lifecycleScope
import com.aura.app.env.AndroidCommsHost
import com.aura.app.env.AndroidEnvironment
import com.aura.app.env.AndroidFilesHost
import com.aura.app.env.AndroidSettingsHost
import com.aura.app.env.AndroidStudioHost
import com.aura.app.env.AndroidTaskManagerHost
import com.aura.app.env.CapabilityRequester
import com.aura.app.luma.AndroidLumaHost
import com.aura.app.shell.AuraShell
import com.aura.app.shell.ShellFeatures
import com.aura.app.shell.ShellNavigator
import com.aura.app.shell.ShellState
import com.aura.app.shell.WindowLook
import com.aura.app.shell.applyWindowLook
import com.aura.app.shell.holdUntilConfigLoaded
import com.aura.core.system.AuraLinks
import com.aura.feature.comms.CommsController
import com.aura.feature.files.FilesController
import com.aura.feature.home.ActivityAppWidgetBinder
import com.aura.feature.settings.SettingsController
import com.aura.feature.studio.StudioController
import com.aura.feature.studio.StudioStorage
import com.aura.feature.tasks.TaskManagerController
import java.io.File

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
        val commsHost = AndroidCommsHost(this, graph, lifecycleScope, requester::request) { startActivity(it) }
        val comms = CommsController(graph.config, commsHost, lifecycleScope)
        val settingsHost = AndroidSettingsHost(this, graph, graph.secrets, requester::request)
        val settings = SettingsController(graph.config, graph.themes, settingsHost, lifecycleScope)
        val tasksHost = AndroidTaskManagerHost(this, graph, lifecycleScope, requester::request, shell::navigate)
        val tasks = TaskManagerController(graph.config, tasksHost, lifecycleScope)
        val lumaHost = AndroidLumaHost(graph, shell, lifecycleScope, requester::request)
        val studioStorage = StudioStorage(File(filesDir, "studio"))
        val studio = StudioController(
            graph.config, graph.themes, studioStorage,
            AndroidStudioHost(this, graph, studioStorage.imagesDir, shell::navigate), lifecycleScope,
        )
        val features = ShellFeatures(
            files = files, filesHost = filesHost, comms = comms, commsHost = commsHost,
            settings = settings, settingsHost = settingsHost, tasks = tasks,
            luma = graph.luma.session, lumaHost = lumaHost, studio = studio,
        )
        // A notification, the Quick Settings tile or the edge panel asked for a page (navigation only).
        if (savedInstanceState == null) AuraLinks.parse(intent)?.let { (destination, argument) -> shell.navigate(destination, argument) }

        holdUntilConfigLoaded(graph)

        setContent { AuraShell(graph, shell, env, navigator, binder, features, onWindowLook = ::applyLook) }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (intent.action == Intent.ACTION_MAIN && intent.hasCategory(Intent.CATEGORY_HOME)) {
            model.shell.pressHome()
        }
        AuraLinks.parse(intent)?.let { (destination, argument) -> model.shell.navigate(destination, argument) }
    }

    override fun onStart() {
        super.onStart()
        graph.appWidgetHost.startListening()
        graph.luma.attach(this)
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
        graph.luma.attach(null)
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
        applyWindowLook(look)
    }
}
