package com.aura.app.luma

import android.app.ActivityManager
import android.content.Context
import android.os.BatteryManager
import android.os.Environment
import android.os.StatFs
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.DeviceSnapshot
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.ThemeRef
import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.device.WeatherAccess
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.model.config.WeatherSource
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.content.CalendarRepository
import com.aura.core.system.content.ContactsRepository
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaFilter
import com.aura.core.system.content.MediaRepository
import com.aura.core.system.device.DeviceState
import com.aura.core.system.monitor.MonitorRepository
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.notify.NotificationItem
import kotlin.math.roundToInt
import kotlinx.coroutines.runBlocking

/**
 * What Luma can look up on this device, read from the same sources as the rest of Aura: the app
 * catalog, Contacts, the media index, the theme library, the calendar, the notification shade, her
 * own notebook and the live device state. Lookups that
 * need a permission the user has not granted say so instead of returning an empty result.
 *
 * The planner calls these from the assistant's background thread, so the blocking reads below
 * never run on the main thread.
 */
class AndroidDeviceDirectory(
    context: Context,
    private val config: ConfigStore,
    private val catalog: AppCatalog,
    private val capabilities: CapabilityRegistry,
    private val contacts: ContactsRepository,
    private val media: MediaRepository,
    private val themes: ThemeLibrary,
    private val device: DeviceState,
    private val monitor: MonitorRepository,
    private val notebook: LumaNotebook,
    private val calendar: CalendarRepository,
    private val now: () -> Long = System::currentTimeMillis,
) : DeviceDirectory {
    private val app = context.applicationContext
    private val activityManager = app.getSystemService(ActivityManager::class.java)
    private val batteryManager = app.getSystemService(BatteryManager::class.java)

    @Volatile private var contactCache: Pair<Long, List<ContactRef>>? = null

    /** Waits for the first app list if Luma is asked something right after Aura starts. */
    override fun apps(): List<AppRef> {
        if (catalog.loading.value) runBlocking { catalog.awaitLoaded() }
        return catalog.toRefs(config.current.library.labels)
    }

    override fun contacts(): Lookup<ContactRef> {
        if (!capabilities.has(Capability.Contacts)) return Lookup.PermissionMissing("contacts.read")
        val cached = contactCache
        // A short cache: a multi-step request ("call Sara, then text her") reads contacts twice.
        if (cached != null && now() - cached.first < CONTACT_CACHE_MS) return Lookup.Ok(cached.second)
        val list = runCatching { runBlocking { contacts.refs() } }.getOrDefault(emptyList())
        contactCache = now() to list
        return Lookup.Ok(list)
    }

    override fun files(query: FileQuery): Lookup<FileRef> {
        if (!capabilities.has(Capability.Media) && !capabilities.has(Capability.AllFiles)) return Lookup.PermissionMissing("storage.read")
        val filter = filterOf(query.nameContains, query.kind, query.modifiedAfterMs, query.modifiedBeforeMs)
        val items = runCatching { runBlocking { media.find(filter, query.limit) } }.getOrDefault(emptyList())
        return Lookup.Ok(items.mapNotNull { m -> m.path?.let { FileRef(it, m.name, m.sizeBytes, m.modifiedMs, m.mime) } })
    }

    override fun themes(): List<ThemeRef> = themes.entries.value.map { e ->
        val name = e.theme.name
        ThemeRef(e.theme.id, listOf(name, name.removePrefix("Aura ").trim()).distinct())
    }

    // ---- The user's day ------------------------------------------------------------------------- //

    override fun reminders(): List<ReminderRef> = notebook.reminders().map { it.ref() }
    override fun notes(): List<NoteRef> = notebook.notes().map { it.ref() }

    /** What the user would call their notifications: not Aura's own, lasting ones or summaries of others. */
    fun shown(): List<NotificationItem> = NotificationHub.items.value.filter { !it.ongoing && !it.groupSummary && it.packageName != app.packageName }

    fun appName(packageName: String): String = catalog.forPackage(packageName).firstOrNull()?.label
        ?: runCatching { app.packageManager.let { pm -> pm.getApplicationLabel(pm.getApplicationInfo(packageName, 0)).toString() } }.getOrDefault(packageName)

    override fun notifications(): Lookup<NotificationRef> {
        if (!capabilities.has(Capability.NotificationAccess)) return Lookup.PermissionMissing("notifications.read")
        return Lookup.Ok(shown().map { NotificationRef(it.key, appName(it.packageName), it.title, it.text, it.replyAction != null, time(it.postedMs)) })
    }

    override fun events(days: Int): Lookup<EventRef> {
        if (!capabilities.has(Capability.Calendar)) return Lookup.PermissionMissing("calendar.read")
        return Lookup.Ok(runCatching { runBlocking { calendar.upcoming(days, MAX_EVENTS, now()) } }.getOrDefault(emptyList()).map { it.ref() })
    }

    override fun weather(): WeatherAccess = config.current.weather.let { w ->
        WeatherAccess(w.consented, if (w.source == WeatherSource.City) w.latitude != null && w.longitude != null else capabilities.has(Capability.Location))
    }

    override fun snapshot(): DeviceSnapshot {
        val battery = device.battery.value
        val mem = runCatching { ActivityManager.MemoryInfo().also { activityManager.getMemoryInfo(it) } }.getOrNull()
        val stat = runCatching { StatFs(Environment.getDataDirectory().path) }.getOrNull()
        val sample = monitor.snapshot.value?.takeIf { now() - it.atMs < CPU_SAMPLE_MAX_AGE_MS }
        // The system's own estimate; -1 means it has none (not charging, or not yet known).
        val chargeMs = if (battery?.charging == true) runCatching { batteryManager.computeChargeTimeRemaining() }.getOrDefault(-1L) else -1L
        return DeviceSnapshot(
            batteryPercent = battery?.percent,
            charging = battery?.charging,
            batteryTempC = battery?.temperatureC,
            chargeMinutesRemaining = chargeMs.takeIf { it >= 0 }?.let { (it / 60_000).toInt() },
            memUsedBytes = mem?.let { it.totalMem - it.availMem },
            memTotalBytes = mem?.totalMem,
            storageFreeBytes = stat?.availableBytes,
            storageTotalBytes = stat?.totalBytes,
            network = device.network.value,
            cpuLoadPercent = sample?.cpu?.totalPercent?.roundToInt(),
            cpuCores = Runtime.getRuntime().availableProcessors(),
            thermal = ThermalLevel.entries.getOrNull(device.thermalStatus.value),
        )
    }

    companion object {
        private const val CONTACT_CACHE_MS = 30_000L
        private const val CPU_SAMPLE_MAX_AGE_MS = 30_000L
        private const val MAX_EVENTS = 400

        fun categoryOf(kind: FileKind): MediaCategory? = when (kind) {
            FileKind.Image -> MediaCategory.Images
            FileKind.Video -> MediaCategory.Videos
            FileKind.Audio -> MediaCategory.Audio
            FileKind.Document -> MediaCategory.Documents
            FileKind.Archive -> MediaCategory.Archives
            FileKind.Apk -> MediaCategory.Apks
            FileKind.Download -> MediaCategory.Downloads
            FileKind.Any -> null
        }

        fun filterOf(name: String?, kind: FileKind, afterMs: Long?, beforeMs: Long?) =
            MediaFilter(category = categoryOf(kind), nameContains = name?.takeIf { it.isNotBlank() }, modifiedAfterMs = afterMs, modifiedBeforeMs = beforeMs)
    }
}
