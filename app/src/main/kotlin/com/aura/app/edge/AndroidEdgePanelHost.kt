package com.aura.app.edge

import android.content.Context
import android.graphics.Rect
import android.os.Process
import android.view.WindowManager
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.app.AuraGraph
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.theme.ReduceMotionMode
import com.aura.core.system.AuraLinks
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.apps.LaunchAnimations
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.tasks.ControlOutcome
import com.aura.feature.edge.EdgePanelHost
import com.aura.feature.edge.LaunchSource
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.withContext

/** The edge panel over Aura's services: the catalog, usage history, task control and navigation. */
class AndroidEdgePanelHost(context: Context, private val graph: AuraGraph) : EdgePanelHost {
    private val app = context.applicationContext
    private val pm = app.packageManager
    private val userId = Process.myUserHandle().hashCode()

    override val ownPackage: String = app.packageName
    override val apps: StateFlow<List<AppEntry>> get() = graph.catalog.apps

    private fun entry(packageName: String): AppEntry? =
        graph.catalog.forPackage(packageName).let { list -> list.firstOrNull { it.mainProfile } ?: list.firstOrNull() }

    override suspend fun icon(packageName: String, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        entry(packageName)?.let { graph.catalog.icon(it, sizePx)?.asImageBitmap() }
    }

    override fun label(packageName: String): String? =
        runCatching { pm.getApplicationLabel(pm.getApplicationInfo(packageName, 0)).toString() }.getOrNull()

    override suspend fun currentApp(): String? = graph.tasks.currentApp()

    override suspend fun recentApps(limit: Int): List<String>? =
        graph.insights.recentApps(RECENT_WINDOW_MS)?.map { it.first }?.take(limit)

    override suspend fun runningTasks(): Set<String>? = graph.tasks.tasks()?.mapTo(HashSet()) { it.packageName }

    override fun launch(packageName: String, source: LaunchSource?): Boolean {
        val entry = entry(packageName) ?: return false
        val config = graph.config.current
        val prefs = config.edgePanel
        val options = LaunchAnimations.options(
            app, prefs.launchStyle, prefs.launchSpeed, source?.view, source?.boundsInView,
            reduceMotion = config.theme.motion.reduceMotion == ReduceMotionMode.On,
        )
        // LauncherApps wants the source on screen; the panel's window fills the screen, but be exact.
        val screenBounds = source?.let { s ->
            val at = IntArray(2).also { s.view.getLocationOnScreen(it) }
            Rect(s.boundsInView).apply { offset(at[0], at[1]) }
        }
        return graph.catalog.launch(entry, screenBounds, options)
    }

    override val floatingSupported: Boolean get() = graph.tasks.floatingSupported

    override suspend fun openFloating(packageName: String): ControlOutcome {
        val entry = entry(packageName) ?: return ControlOutcome.Refused("invalid")
        return graph.tasks.openFloating(entry, floatingBounds())
    }

    /** A centred window of most of the screen width and a little over half its height. */
    private fun floatingBounds(): Rect {
        val screen = app.getSystemService(WindowManager::class.java).maximumWindowMetrics.bounds
        val w = (screen.width() * 0.86f).toInt()
        val h = (screen.height() * 0.55f).toInt()
        val left = screen.left + (screen.width() - w) / 2
        val top = screen.top + (screen.height() - h) / 2
        return Rect(left, top, left + w, top + h)
    }

    override fun openSplit(packageName: String): ControlOutcome =
        entry(packageName)?.let { graph.tasks.openSplit(it) } ?: ControlOutcome.Refused("invalid")

    override suspend fun closeTask(packageName: String, confirmed: Boolean): ControlOutcome = graph.tasks.closeTask(packageName, confirmed)
    override fun minimize(): ControlOutcome = graph.tasks.minimize()
    override suspend fun stopBackground(packageName: String, confirmed: Boolean): ControlOutcome = graph.tasks.stopBackground(packageName, userId, confirmed)
    override suspend fun forceStop(packageName: String, confirmed: Boolean): ControlOutcome = graph.tasks.forceStop(packageName, userId, confirmed)
    override fun openAppInfo(packageName: String) { graph.tasks.openAppInfo(packageName) }

    override val capabilities: StateFlow<Map<Capability, CapabilityInfo>> get() = graph.capabilities.state

    override fun openTaskManager() = open(AuraDestination.TaskManager)
    override fun openSettings() = open(AuraDestination.EdgePanelSettings)
    override fun requestCapability(capability: Capability) = open(AuraDestination.Settings, "permissions:${capability.key}")

    private fun open(destination: AuraDestination, argument: String? = null) {
        runCatching { app.startActivity(AuraLinks.intent(app, destination, argument)) }
    }

    private companion object {
        /** Recent apps are the ones used in the last three days. */
        const val RECENT_WINDOW_MS = 3 * 24 * 3_600_000L
    }
}
