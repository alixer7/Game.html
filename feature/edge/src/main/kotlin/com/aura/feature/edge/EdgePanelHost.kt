package com.aura.feature.edge

import android.graphics.Rect
import android.view.View
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.tasks.ControlOutcome
import kotlinx.coroutines.flow.StateFlow

/** Where a launch started, for launch animations that grow out of the tapped icon. */
class LaunchSource(val view: View, val boundsInView: Rect)

/**
 * The edge panel's window onto Android: the app catalog, which app is in front, recent and running
 * tasks, and task control. The app implements it over Aura's services; tests use a fake.
 */
interface EdgePanelHost {
    /** Aura's own package: on Aura's home there is no "current app" to control. */
    val ownPackage: String
    val apps: StateFlow<List<AppEntry>>
    suspend fun icon(packageName: String, sizePx: Int): ImageBitmap?
    fun label(packageName: String): String?

    /** The app the user is in (accessibility events or usage history), or null when unknown. */
    suspend fun currentApp(): String?

    /** Apps used recently, newest first; null without usage access. */
    suspend fun recentApps(limit: Int): List<String>?

    /** Packages with a task right now (privileged shell); null when Android doesn't say. */
    suspend fun runningTasks(): Set<String>?

    fun launch(packageName: String, source: LaunchSource?): Boolean

    /** True when this phone lets launchers open other apps in floating windows. */
    val floatingSupported: Boolean
    suspend fun openFloating(packageName: String): ControlOutcome
    fun openSplit(packageName: String): ControlOutcome
    suspend fun closeTask(packageName: String, confirmed: Boolean): ControlOutcome
    fun minimize(): ControlOutcome
    suspend fun stopBackground(packageName: String, confirmed: Boolean): ControlOutcome
    suspend fun forceStop(packageName: String, confirmed: Boolean): ControlOutcome
    fun openAppInfo(packageName: String)

    val capabilities: StateFlow<Map<Capability, CapabilityInfo>>

    /** Opens Aura on a page: the Task Manager, the edge panel settings or a permission. */
    fun openTaskManager()
    fun openSettings()
    fun requestCapability(capability: Capability)
}
