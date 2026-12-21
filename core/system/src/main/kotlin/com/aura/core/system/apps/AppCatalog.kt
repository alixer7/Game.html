package com.aura.core.system.apps

import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.LauncherActivityInfo
import android.content.pm.LauncherApps
import android.content.pm.PackageManager
import android.content.pm.ShortcutInfo
import android.graphics.Bitmap
import android.graphics.Rect
import android.graphics.drawable.Drawable
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.UserHandle
import android.os.UserManager
import android.util.LruCache
import androidx.core.graphics.drawable.toBitmap
import com.aura.core.assistant.device.AppRef
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

/**
 * Every launchable app in every profile of the user (main, work, private), kept current through
 * LauncherApps callbacks. Launches go through LauncherApps so work-profile apps open in their
 * profile, with the system's own animation from the tapped bounds.
 */
class AppCatalog(context: Context, private val scope: CoroutineScope) {
    private val app = context.applicationContext
    private val launcher = app.getSystemService(LauncherApps::class.java)
    private val users = app.getSystemService(UserManager::class.java)
    private val usageStats = app.getSystemService(UsageStatsManager::class.java)
    private val pm = app.packageManager
    private val categorizer = AppCategorizer(pm)
    private val icons = object : LruCache<String, Bitmap>(24 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap) = value.allocationByteCount
    }
    private val _apps = MutableStateFlow<List<AppEntry>>(emptyList())
    val apps: StateFlow<List<AppEntry>> = _apps.asStateFlow()
    private val _loading = MutableStateFlow(true)
    val loading: StateFlow<Boolean> = _loading.asStateFlow()
    private val translations = AppLabelTranslations(app)
    /** Each app's names in English and Arabic besides its label (filled in after loading). */
    private val otherNames = MutableStateFlow<Map<String, List<String>>>(emptyMap())
    private var reloadJob: Job? = null
    private var started = false

    private val callback = object : LauncherApps.Callback() {
        override fun onPackageRemoved(packageName: String, user: UserHandle) = changed(packageName)
        override fun onPackageAdded(packageName: String, user: UserHandle) = changed(packageName)
        override fun onPackageChanged(packageName: String, user: UserHandle) = changed(packageName)
        override fun onPackagesAvailable(packageNames: Array<out String>, user: UserHandle, replacing: Boolean) = changed(null)
        override fun onPackagesUnavailable(packageNames: Array<out String>, user: UserHandle, replacing: Boolean) = changed(null)
        override fun onPackagesSuspended(packageNames: Array<out String>, user: UserHandle) = changed(null)
        override fun onPackagesUnsuspended(packageNames: Array<out String>, user: UserHandle) = changed(null)
    }

    private fun changed(packageName: String?) {
        if (packageName != null) evictIcons(packageName)
        categorizer.invalidate()
        reload(debounceMs = 300)
    }

    fun start() {
        if (started) return
        started = true
        launcher.registerCallback(callback, Handler(Looper.getMainLooper()))
        reload(0)
    }

    fun stop() {
        if (!started) return
        started = false
        launcher.unregisterCallback(callback)
    }

    fun reload(debounceMs: Long = 0) {
        reloadJob?.cancel()
        reloadJob = scope.launch {
            if (debounceMs > 0) delay(debounceMs)
            val list = withContext(Dispatchers.IO) { query() }
            _apps.value = list
            _loading.value = false
            otherNames.value = withContext(Dispatchers.IO) { translations.labelsFor(list) }
        }
    }

    /** Waits (briefly) for the first load, for callers that may run right after Aura starts. */
    suspend fun awaitLoaded(timeoutMs: Long = 4_000): Boolean =
        withTimeoutOrNull(timeoutMs) { _loading.first { !it } } != null

    private fun query(): List<AppEntry> {
        val profiles = runCatching { launcher.profiles }.getOrElse { listOf(android.os.Process.myUserHandle()) }
        val me = android.os.Process.myUserHandle()
        val out = ArrayList<AppEntry>()
        for (user in profiles) {
            val serial = users.getSerialNumberForUser(user)
            val quiet = runCatching { users.isQuietModeEnabled(user) }.getOrDefault(false)
            val activities = runCatching { launcher.getActivityList(null, user) }.getOrDefault(emptyList())
            for (a in activities) {
                if (a.componentName.packageName == app.packageName && user == me) continue
                out += entry(a, user, serial, user == me, quiet)
            }
        }
        return out.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.label })
    }

    private fun entry(a: LauncherActivityInfo, user: UserHandle, serial: Long, main: Boolean, quiet: Boolean): AppEntry {
        val info: ApplicationInfo? = a.applicationInfo
        val pkgInfo = runCatching { pm.getPackageInfo(a.componentName.packageName, 0) }.getOrNull()
        return AppEntry(
            packageName = a.componentName.packageName,
            activity = a.componentName.className,
            label = a.label?.toString()?.trim().orEmpty().ifEmpty { a.componentName.packageName },
            user = user,
            userSerial = serial,
            mainProfile = main,
            category = categorizer.categorize(a.componentName.packageName, info),
            installedMs = pkgInfo?.firstInstallTime ?: a.firstInstallTime,
            updatedMs = pkgInfo?.lastUpdateTime ?: 0L,
            system = info != null && info.flags and ApplicationInfo.FLAG_SYSTEM != 0 && info.flags and ApplicationInfo.FLAG_UPDATED_SYSTEM_APP == 0,
            suspended = quiet || (info != null && info.flags and ApplicationInfo.FLAG_SUSPENDED != 0),
        )
    }

    fun find(key: String): AppEntry? = _apps.value.firstOrNull { it.matches(key) }

    fun forPackage(packageName: String): List<AppEntry> = _apps.value.filter { it.packageName == packageName }

    /** Badged icon (work profile badge included) at [sizePx]; cached. Call off the main thread. */
    fun icon(entry: AppEntry, sizePx: Int): Bitmap? {
        val cacheKey = "${entry.key}:$sizePx"
        icons.get(cacheKey)?.let { return it }
        val drawable: Drawable = runCatching {
            launcher.resolveActivity(Intent(Intent.ACTION_MAIN).setComponent(entry.component), entry.user)?.getBadgedIcon(densityFor(sizePx))
        }.getOrNull() ?: return null
        val bmp = runCatching { drawable.toBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888) }.getOrNull() ?: return null
        icons.put(cacheKey, bmp)
        return bmp
    }

    private fun densityFor(sizePx: Int): Int = when {
        sizePx <= 48 -> 160
        sizePx <= 96 -> 320
        sizePx <= 144 -> 480
        else -> 640
    }

    /** Drops cached icons (they are redrawn on demand) when the system asks Aura to use less memory. */
    fun trimMemory() = icons.evictAll()

    private fun evictIcons(packageName: String) {
        icons.snapshot().keys.filter { it.startsWith("$packageName/") }.forEach { icons.remove(it) }
    }

    /** Starts the app's main activity in its profile. Returns false if it could not be launched. */
    fun launch(entry: AppEntry, sourceBounds: Rect? = null, options: Bundle? = null): Boolean = try {
        launcher.startMainActivity(entry.component, entry.user, sourceBounds, options)
        true
    } catch (_: ActivityNotFoundException) {
        false
    } catch (_: SecurityException) {
        false
    } catch (_: IllegalStateException) {
        false
    }

    fun openAppInfo(entry: AppEntry, sourceBounds: Rect? = null): Boolean = runCatching {
        launcher.startAppDetailsActivity(entry.component, entry.user, sourceBounds, null); true
    }.getOrDefault(false)

    /** The system uninstall confirmation (the user confirms in the system dialog). */
    fun uninstallIntent(entry: AppEntry): Intent =
        Intent(Intent.ACTION_DELETE, Uri.parse("package:${entry.packageName}"))
            .putExtra(Intent.EXTRA_USER, entry.user)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

    /** App shortcuts; only available while Aura is the default home app. */
    fun shortcuts(entry: AppEntry): List<ShortcutInfo> {
        if (!runCatching { launcher.hasShortcutHostPermission() }.getOrDefault(false)) return emptyList()
        val q = LauncherApps.ShortcutQuery()
            .setPackage(entry.packageName)
            .setQueryFlags(LauncherApps.ShortcutQuery.FLAG_MATCH_DYNAMIC or LauncherApps.ShortcutQuery.FLAG_MATCH_MANIFEST or LauncherApps.ShortcutQuery.FLAG_MATCH_PINNED)
        return runCatching { launcher.getShortcuts(q, entry.user) }.getOrNull().orEmpty()
            .filter { it.isEnabled }
            .sortedBy { it.rank }
    }

    fun startShortcut(shortcut: ShortcutInfo, sourceBounds: Rect? = null): Boolean = runCatching {
        launcher.startShortcut(shortcut, sourceBounds, null); true
    }.getOrDefault(false)

    fun shortcutIcon(shortcut: ShortcutInfo, sizePx: Int): Bitmap? = runCatching {
        launcher.getShortcutIconDrawable(shortcut, densityFor(sizePx))?.toBitmap(sizePx, sizePx)
    }.getOrNull()

    /**
     * Foreground time and launches per package over [days] (requires usage access; returns an
     * empty map otherwise).
     */
    suspend fun usage(days: Int = 7): Map<String, AppUsage> = withContext(Dispatchers.IO) {
        val end = System.currentTimeMillis()
        val start = end - days * 86_400_000L
        val stats = runCatching { usageStats.queryAndAggregateUsageStats(start, end) }.getOrNull() ?: return@withContext emptyMap()
        val launches = HashMap<String, Int>()
        runCatching {
            val events = usageStats.queryEvents(maxOf(start, end - 2 * 86_400_000L), end)
            val e = UsageEvents.Event()
            while (events.hasNextEvent()) {
                events.getNextEvent(e)
                if (e.eventType == UsageEvents.Event.ACTIVITY_RESUMED) launches.merge(e.packageName, 1, Int::plus)
            }
        }
        stats.mapValues { (pkg, s) -> AppUsage(pkg, s.totalTimeInForeground, s.lastTimeUsed, launches[pkg] ?: 0) }
    }

    /** Recently resumed apps, newest first (usage access); empty when not granted. */
    suspend fun recentForeground(windowMs: Long = 6 * 3_600_000L, limit: Int = 12): List<String> = withContext(Dispatchers.IO) {
        val end = System.currentTimeMillis()
        val events = runCatching { usageStats.queryEvents(end - windowMs, end) }.getOrNull() ?: return@withContext emptyList()
        val order = LinkedHashMap<String, Long>()
        val e = UsageEvents.Event()
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            if (e.eventType == UsageEvents.Event.ACTIVITY_RESUMED && e.packageName != app.packageName) order[e.packageName] = e.timeStamp
        }
        order.entries.sortedByDescending { it.value }.map { it.key }.filter { pkg -> _apps.value.any { it.packageName == pkg } }.take(limit)
    }

    /**
     * The apps for Luma, one per launcher entry: a package with two entries (a phone app that also
     * lists "Contacts") gives two references told apart by [AppRef.activity]. Names are Aura's own
     * label if the user set one, the app's label, and its English and Arabic names.
     */
    fun toRefs(labels: Map<String, String> = emptyMap(), running: Set<String> = emptySet()): List<AppRef> {
        val main = _apps.value.filter { it.mainProfile }.distinctBy { it.key }
        val perPackage = main.groupingBy { it.packageName }.eachCount()
        val names = otherNames.value
        return main.map { e ->
            val custom = labels[e.key] ?: labels[e.packageName]
            val alt = (listOfNotNull(e.label.takeIf { custom != null }) + names[e.key].orEmpty()).distinct().filter { it != (custom ?: e.label) }
            AppRef(
                packageName = e.packageName,
                label = custom ?: e.label,
                altLabels = alt,
                running = e.packageName in running,
                activity = e.activity.takeIf { (perPackage[e.packageName] ?: 0) > 1 },
            )
        }
    }

    companion object {
        fun hasPackage(pm: PackageManager, packageName: String) = runCatching { pm.getPackageInfo(packageName, 0); true }.getOrDefault(false)
    }
}
