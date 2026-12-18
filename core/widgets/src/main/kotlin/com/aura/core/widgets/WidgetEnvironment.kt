package com.aura.core.widgets

import android.graphics.Rect
import androidx.compose.runtime.Composable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.monitor.PerformanceSnapshot
import com.aura.core.monitor.Sample
import com.aura.core.monitor.VolumeSample
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.AgendaEvent
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import com.aura.core.system.device.BatterySummary
import com.aura.core.system.notify.MediaNow
import com.aura.core.system.notify.NotificationItem
import com.aura.core.system.weather.WeatherReport
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow

/** Data that may be missing because a capability is not granted or a source has nothing yet. */
sealed interface WidgetData<out T> {
    data object Loading : WidgetData<Nothing>
    data class Ready<T>(val value: T) : WidgetData<T>
    data class NeedsCapability(val capability: Capability) : WidgetData<Nothing>
    /** [reason] is a key: "weather_setup", "no_location", "network", "unsupported". */
    data class Unavailable(val reason: String) : WidgetData<Nothing>
}

enum class MediaCommand { PlayPause, Next, Previous, OpenPlayer }

data class ToggleState(val tool: QuickToolId, val on: Boolean?, val available: Boolean)

/**
 * Everything the living widgets read or do, supplied by the app. Every source reports real device
 * data or an explicit reason why it has none; widgets never show invented values.
 */
interface WidgetEnvironment {
    val use24Hour: Boolean?
    val battery: StateFlow<BatterySummary?>
    val performance: StateFlow<PerformanceSnapshot?>
    fun liveHistory(metric: String, windowMs: Long): List<Sample>
    /** Keeps live sampling running while a performance widget is visible. */
    fun monitorWhileVisible(): AutoCloseable

    val media: StateFlow<MediaNow?>
    fun media(command: MediaCommand)

    val notificationAccess: StateFlow<Boolean>
    val notifications: StateFlow<List<NotificationItem>>
    fun openNotification(item: NotificationItem)
    fun dismissNotification(item: NotificationItem)

    val apps: StateFlow<List<AppEntry>>
    suspend fun appIcon(entry: AppEntry, sizePx: Int): ImageBitmap?
    fun appLabel(entry: AppEntry): String
    fun launch(entry: AppEntry, bounds: Rect?)
    fun showAppActions(entry: AppEntry)
    fun category(entry: AppEntry): AppCategory
    /** The user's favorite apps, or the most used ones when none are chosen. */
    val dockApps: StateFlow<List<AppEntry>>

    fun favoriteContacts(): Flow<WidgetData<List<ContactCard>>>
    suspend fun contactPhoto(contact: ContactCard, sizePx: Int): ImageBitmap?
    fun agenda(days: Int): Flow<WidgetData<List<AgendaEvent>>>
    fun busyDays(year: Int, month: Int): Flow<WidgetData<Set<Int>>>
    fun weather(): Flow<WidgetData<WeatherReport>>
    val weatherMetric: Boolean
    fun recentFiles(limit: Int): Flow<WidgetData<List<MediaItem>>>
    fun recentPhotos(limit: Int): Flow<WidgetData<List<MediaItem>>>
    suspend fun thumbnail(item: MediaItem, sizePx: Int): ImageBitmap?
    fun openFile(item: MediaItem)
    val storage: StateFlow<List<VolumeSample>>

    val toggles: StateFlow<List<ToggleState>>
    fun tool(tool: QuickToolId)

    val lumaLine: StateFlow<String?>
    fun openLuma(prompt: String? = null)

    fun navigate(destination: AuraDestination, argument: String? = null)
    fun requestCapability(capability: Capability)
    fun openContact(contact: ContactCard)
    fun dial(number: String)
    fun openClockApp()
    fun openCalendarEvent(event: AgendaEvent?)
    fun setSystemTimer(seconds: Int): Boolean
    /** Persists new options for the widget in layer [layerId] of the current theme. */
    fun updateWidgetOptions(layerId: String, options: Map<String, String>)
    fun notify(title: String, text: String)
}

val LocalWidgetEnvironment = staticCompositionLocalOf<WidgetEnvironment?> { null }

/** Draws Luma's avatar inside widgets; provided by the Luma module so widgets need no dependency on it. */
val LocalLumaAvatar = staticCompositionLocalOf<@Composable (Modifier, String) -> Unit> { { _, _ -> } }
