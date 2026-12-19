package com.aura.app.env

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.ActivityNotFoundException
import android.content.ContentUris
import android.content.Intent
import android.content.pm.ShortcutInfo
import android.graphics.Rect
import android.net.Uri
import android.provider.AlarmClock
import android.provider.CalendarContract
import android.util.Size
import androidx.activity.ComponentActivity
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.core.app.NotificationCompat
import androidx.lifecycle.lifecycleScope
import com.aura.app.AuraGraph
import com.aura.launcher.R
import com.aura.app.shell.ShellState
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.WeatherSource
import com.aura.core.model.scene.AppTileStyle
import com.aura.core.monitor.Sample
import com.aura.core.monitor.VolumeSample
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.apps.AppUsage
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.AgendaEvent
import com.aura.core.system.content.ContactCard
import com.aura.core.system.content.MediaItem
import com.aura.core.system.monitor.MonitorDemand
import com.aura.core.system.monitor.StorageVolumes
import com.aura.core.system.notify.MediaHub
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.notify.NotificationItem
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.core.system.tools.ToolOutcome
import com.aura.core.system.weather.WeatherReport
import com.aura.core.widgets.MediaCommand
import com.aura.core.widgets.ToggleState
import com.aura.core.widgets.WidgetData
import com.aura.core.widgets.WidgetEnvironment
import com.aura.feature.library.LibraryHost
import com.aura.feature.library.SearchSources
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOn
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.transformLatest
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import com.aura.core.model.theme.ReduceMotionMode
import com.aura.core.system.apps.LaunchAnimations

/**
 * What widgets, the library and search see of Android: real apps, notifications, media sessions,
 * contacts, calendar, files, device measurements and quick tools from [AuraGraph], with missing
 * permissions reported as such ([WidgetData.NeedsCapability]) rather than replaced by sample data.
 */
@OptIn(kotlinx.coroutines.ExperimentalCoroutinesApi::class)
class AndroidEnvironment(
    private val activity: ComponentActivity,
    private val graph: AuraGraph,
    private val shell: ShellState,
    private val requester: CapabilityRequester,
) : WidgetEnvironment, LibraryHost, SearchSources {
    private val scope = activity.lifecycleScope
    private val resolver = activity.contentResolver
    private val caps = graph.capabilities

    // ---- Device ------------------------------------------------------------------------------

    override val use24Hour: Boolean? get() = graph.config.current.general.use24h
    override val battery = graph.device.battery
    override val performance = graph.monitor.snapshot
    override fun liveHistory(metric: String, windowMs: Long): List<Sample> = graph.monitor.store.live(metric, System.currentTimeMillis() - windowMs)
    override fun monitorWhileVisible(): AutoCloseable = graph.monitor.demand(MonitorDemand.LiveWidgets)

    private val volumes = MutableStateFlow(emptyList<VolumeSample>())
    override val storage: StateFlow<List<VolumeSample>> = combine(volumes, graph.monitor.snapshot.map { it?.storage?.volumes }.distinctUntilChanged()) { read, sampled ->
        sampled?.takeIf { it.isNotEmpty() } ?: read
    }.stateIn(scope, SharingStarted.WhileSubscribed(5_000), emptyList())

    init {
        scope.launch { volumes.value = withContext(Dispatchers.IO) { StorageVolumes.read(activity) } }
    }

    // ---- Media and notifications -------------------------------------------------------------

    override val media = MediaHub.now
    override fun media(command: MediaCommand) {
        when (command) {
            MediaCommand.PlayPause -> MediaHub.playPause()
            MediaCommand.Next -> MediaHub.next()
            MediaCommand.Previous -> MediaHub.previous()
            MediaCommand.OpenPlayer -> MediaHub.openPlayer(activity)
        }
    }

    override val notificationAccess = NotificationHub.connected
    override val notifications = NotificationHub.items
    override fun openNotification(item: NotificationItem) {
        if (!NotificationHub.open(activity, item)) graph.catalog.forPackage(item.packageName).firstOrNull()?.let { launch(it, null) }
    }
    override fun dismissNotification(item: NotificationItem) { NotificationHub.dismiss(item.key) }

    // ---- Apps --------------------------------------------------------------------------------

    override val apps = graph.catalog.apps
    override suspend fun appIcon(entry: AppEntry, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) { graph.catalog.icon(entry, sizePx)?.asImageBitmap() }
    override fun appLabel(entry: AppEntry): String {
        val labels = graph.config.current.library.labels
        return labels[entry.key]?.takeIf { it.isNotBlank() } ?: labels[entry.packageName]?.takeIf { it.isNotBlank() } ?: entry.label
    }
    override fun launch(entry: AppEntry, bounds: Rect?) {
        // The theme's launch style; the bounds are in window coordinates, which the decor view's are.
        val motion = graph.config.current.theme.motion
        val options = LaunchAnimations.options(
            activity, motion.appLaunch, motion.speed, activity.window.decorView, bounds,
            reduceMotion = motion.reduceMotion == ReduceMotionMode.On,
        )
        if (!graph.catalog.launch(entry, bounds, options)) shell.message = activity.getString(R.string.shell_cannot_open, appLabel(entry))
    }
    override fun showAppActions(entry: AppEntry) { shell.appActions = entry }
    override fun category(entry: AppEntry): AppCategory {
        val o = graph.config.current.library.categoryOverrides
        val name = o[entry.key] ?: o[entry.packageName] ?: return entry.category
        return AppCategory.entries.firstOrNull { it.name.equals(name, true) } ?: entry.category
    }

    /** The dock: the user's library favourites, or the phone, messages, browser and camera apps. */
    override val dockApps: StateFlow<List<AppEntry>> = combine(graph.catalog.apps, graph.config.state.map { it.library.favorites }.distinctUntilChanged()) { all, favs ->
        val chosen = favs.mapNotNull { k -> all.firstOrNull { it.matches(k) } }.distinctBy { it.key }
        chosen.ifEmpty { DefaultApps.dock(activity, all) }.take(5)
    }.stateIn(scope, SharingStarted.WhileSubscribed(5_000), emptyList())

    // ---- People, calendar and files ----------------------------------------------------------

    /** Emits [block]'s result when [capability] is granted, re-checked whenever capabilities change. */
    private fun <T> gated(capability: Capability, vararg alternatives: Capability, refreshMs: Long = 0, block: suspend () -> T): Flow<WidgetData<T>> =
        caps.state.map { s -> (listOf(capability) + alternatives).any { s[it]?.granted == true } }.distinctUntilChanged().transformLatest { granted ->
            if (!granted) { emit(WidgetData.NeedsCapability(capability)); return@transformLatest }
            while (true) {
                emit(runCatching { WidgetData.Ready(block()) }.getOrElse { WidgetData.Unavailable("error") })
                if (refreshMs <= 0) break
                delay(refreshMs)
            }
        }

    override fun favoriteContacts() = gated(Capability.Contacts, refreshMs = 10 * 60_000L) { graph.contacts.favorites(8) }
    override suspend fun contactPhoto(contact: ContactCard, sizePx: Int): ImageBitmap? = contact.photoUri?.let { thumb(it, sizePx) }
    override fun agenda(days: Int) = gated(Capability.Calendar, refreshMs = 5 * 60_000L) { graph.calendar.upcoming(days) }
    override fun busyDays(year: Int, month: Int) = gated(Capability.Calendar) { graph.calendar.busyDays(year, month) }
    override fun recentFiles(limit: Int) = gated(Capability.Media, Capability.AllFiles, refreshMs = 2 * 60_000L) { graph.media.recentFiles(limit) }
    override fun recentPhotos(limit: Int) = gated(Capability.Media, refreshMs = 2 * 60_000L) { graph.media.recentImages(limit) }
    override suspend fun thumbnail(item: MediaItem, sizePx: Int): ImageBitmap? = thumb(item.uri, sizePx)

    private suspend fun thumb(uri: Uri, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        runCatching { resolver.loadThumbnail(uri, Size(sizePx, sizePx), null).asImageBitmap() }.getOrNull()
    }

    override fun openFile(item: MediaItem) {
        val view = Intent(Intent.ACTION_VIEW).setDataAndType(item.uri, item.mime ?: "*/*").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        start(Intent.createChooser(view, item.name))
    }

    override fun openContact(contact: ContactCard) { start(Intent(Intent.ACTION_VIEW, contact.contentUri)) }

    /** Opens the dialer with the number filled in; Aura never places a call from a widget. */
    override fun dial(number: String) { start(Intent(Intent.ACTION_DIAL, Uri.fromParts("tel", number, null))) }

    override fun openClockApp() { start(Intent(AlarmClock.ACTION_SHOW_ALARMS)) }

    override fun openCalendarEvent(event: AgendaEvent?) {
        val intent = if (event != null) Intent(Intent.ACTION_VIEW, ContentUris.withAppendedId(CalendarContract.Events.CONTENT_URI, event.eventId))
        else Intent(Intent.ACTION_VIEW, CalendarContract.CONTENT_URI.buildUpon().appendPath("time").appendPath(System.currentTimeMillis().toString()).build())
        start(intent)
    }

    override fun setSystemTimer(seconds: Int): Boolean {
        val intent = Intent(AlarmClock.ACTION_SET_TIMER).putExtra(AlarmClock.EXTRA_LENGTH, seconds).putExtra(AlarmClock.EXTRA_SKIP_UI, false)
        return start(intent, quiet = true)
    }

    // ---- Weather -----------------------------------------------------------------------------

    override val weatherMetric: Boolean get() = graph.config.current.weather.metric

    /**
     * Weather is fetched only after the user agreed in the weather settings; until then, or
     * without a place, the widget offers set-up instead of showing invented conditions.
     */
    override fun weather(): Flow<WidgetData<WeatherReport>> =
        combine(graph.config.state.map { it.weather }.distinctUntilChanged(), caps.state.map { it[Capability.Location]?.granted == true }.distinctUntilChanged()) { p, loc -> p to loc }
            .transformLatest { (prefs, location) ->
                when {
                    !prefs.consented -> { emit(WidgetData.Unavailable("weather_setup")); return@transformLatest }
                    prefs.source == WeatherSource.Device && !location -> { emit(WidgetData.NeedsCapability(Capability.Location)); return@transformLatest }
                }
                graph.weather.cached()?.let { emit(WidgetData.Ready(it)) }
                while (true) {
                    val r = graph.weather.report(prefs)
                    emit(r.fold({ WidgetData.Ready(it) }, { e -> if (e.message == "location") WidgetData.Unavailable("no_location") else graph.weather.cached()?.let { WidgetData.Ready(it) } ?: WidgetData.Unavailable("error") }))
                    delay(30 * 60_000L)
                }
            }.flowOn(Dispatchers.Default)

    // ---- Tools -------------------------------------------------------------------------------

    override val toggles: StateFlow<List<ToggleState>> = combine(graph.tools.torchOn, graph.tools.dndOn, AuraAccessibilityService.connected, caps.state) { _, _, _, _ ->
        QuickToolId.entries.map { ToggleState(it, graph.tools.state(it), graph.tools.ready(it)) }
    }.stateIn(scope, SharingStarted.WhileSubscribed(5_000), emptyList())

    override fun tool(tool: QuickToolId) {
        // The edge panel opens over Aura when it is running; otherwise its settings page explains how to turn it on.
        if (tool == QuickToolId.EdgePanel && graph.edge.openPanel()) return
        scope.launch {
            when (val outcome = graph.tools.run(tool, activity)) {
                ToolOutcome.Done, ToolOutcome.OpenedSystemUi -> Unit
                is ToolOutcome.Navigate -> shell.navigate(outcome.destination, outcome.argument)
                is ToolOutcome.NeedsCapability -> requester.request(outcome.capability)
                is ToolOutcome.Unavailable -> shell.message = activity.getString(
                    when (outcome.reason) {
                        "no_flash" -> R.string.shell_no_flash
                        "no_nfc" -> R.string.shell_no_nfc
                        "no_app" -> R.string.shell_no_app
                        else -> R.string.shell_tool_failed
                    },
                )
            }
        }
    }

    // ---- Luma and navigation -----------------------------------------------------------------

    /** Luma's latest one-line status for the assistant widget; set by the assistant service. */
    override val lumaLine: StateFlow<String?> get() = graph.luma.session.lastLine
    override fun openLuma(prompt: String?) = shell.navigate(AuraDestination.Luma, prompt)
    override fun navigate(destination: AuraDestination, argument: String?) = shell.navigate(destination, argument)
    override fun requestCapability(capability: Capability) = requester.request(capability)
    override fun updateWidgetOptions(layerId: String, options: Map<String, String>) = graph.home.updateWidgetOptions(layerId, options)

    /** Posts an Aura notification when allowed, otherwise shows the text in the launcher. */
    override fun notify(title: String, text: String) {
        if (!caps.has(Capability.PostNotifications)) { shell.message = "$title · $text"; return }
        val nm = activity.getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CHANNEL_GENERAL, activity.getString(R.string.channel_general), NotificationManager.IMPORTANCE_DEFAULT))
        val n = NotificationCompat.Builder(activity, CHANNEL_GENERAL)
            .setSmallIcon(R.drawable.ic_stat_aura).setContentTitle(title).setContentText(text).setAutoCancel(true).build()
        runCatching { nm.notify((System.currentTimeMillis() % Int.MAX_VALUE).toInt(), n) }
    }

    // ---- Library host ------------------------------------------------------------------------

    override suspend fun usage(): Map<String, AppUsage>? = if (caps.has(Capability.UsageAccess)) runCatching { graph.catalog.usage(7) }.getOrNull() else null
    override fun requestUsageAccess() = requester.request(Capability.UsageAccess)
    override fun shortcuts(entry: AppEntry): List<ShortcutInfo> = graph.catalog.shortcuts(entry)
    override suspend fun shortcutIcon(shortcut: ShortcutInfo, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) { graph.catalog.shortcutIcon(shortcut, sizePx)?.asImageBitmap() }
    override fun startShortcut(shortcut: ShortcutInfo, bounds: Rect?) { graph.catalog.startShortcut(shortcut, bounds) }
    override fun openAppInfo(entry: AppEntry) { graph.catalog.openAppInfo(entry) }
    override fun uninstall(entry: AppEntry) { start(graph.catalog.uninstallIntent(entry)) }

    override fun addToHome(entry: AppEntry) {
        val c = graph.config.current
        val pages = c.theme.scene.pages
        val page = pages.getOrNull(c.home.pageIndex) ?: pages.getOrNull(c.theme.scene.homePage) ?: return
        graph.home.addApp(page.id, entry.packageName, entry.activity, null, AppTileStyle.Orb, page.designHeight)
        shell.message = activity.getString(R.string.shell_added_home, appLabel(entry))
    }

    // ---- Search sources ----------------------------------------------------------------------

    override suspend fun contacts(query: String, limit: Int): List<ContactCard>? =
        if (caps.has(Capability.Contacts)) runCatching { graph.contacts.search(query, limit) }.getOrDefault(emptyList()) else null

    override suspend fun files(query: String, limit: Int): List<MediaItem>? =
        if (caps.has(Capability.Media) || caps.has(Capability.AllFiles)) runCatching { graph.media.search(query, limit) }.getOrDefault(emptyList()) else null

    // ------------------------------------------------------------------------------------------

    private fun start(intent: Intent, quiet: Boolean = false): Boolean = try {
        activity.startActivity(intent); true
    } catch (_: ActivityNotFoundException) {
        if (!quiet) shell.message = activity.getString(R.string.shell_no_app)
        false
    } catch (_: SecurityException) {
        if (!quiet) shell.message = activity.getString(R.string.shell_no_app)
        false
    }

    companion object {
        const val CHANNEL_GENERAL = "aura.general"
    }
}
