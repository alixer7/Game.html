package com.aura.app.env

import android.app.Activity
import android.app.StatusBarManager
import android.content.ComponentName
import android.graphics.drawable.Icon
import com.aura.app.tiles.AuraShortcut1TileService
import com.aura.app.tiles.AuraShortcut2TileService
import com.aura.app.tiles.AuraShortcut3TileService
import com.aura.app.tiles.AuraToolsTileService
import com.aura.feature.settings.TileAddResult
import com.aura.launcher.R
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume
import android.app.LocaleManager
import android.app.usage.StorageStatsManager
import android.content.ActivityNotFoundException
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.LauncherApps
import android.content.pm.PackageInfo
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.LocaleList
import android.os.storage.StorageManager
import android.provider.Settings
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.aura.app.AuraGraph
import com.aura.core.assistant.brain.BrainControl
import com.aura.core.data.SecretKeys
import com.aura.core.data.SecretStore
import com.aura.core.model.config.LanguagePref
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.privileged.ShizukuManager
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.weather.Place
import com.aura.feature.settings.AboutInfo
import com.aura.feature.settings.AppDetails
import com.aura.feature.settings.SettingsHost
import com.aura.feature.settings.SystemPage
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.withContext
import java.util.Locale
import com.aura.core.system.edge.EdgePanelHosting

/**
 * Settings over Android: the capability registry and requester, the app catalog and task control,
 * Shizuku and root, the secret store, Android's own Settings pages and the content resolver.
 * Nothing here acts without the user: uninstalling and role changes go through Android's own
 * confirmation, and force stop / background changes arrive already confirmed by Settings' dialog.
 */
class AndroidSettingsHost(
    private val activity: Activity,
    private val graph: AuraGraph,
    private val secrets: SecretStore,
    private val request: (Capability, explained: Boolean) -> Unit,
) : SettingsHost {
    private val app = activity.applicationContext
    private val pm = app.packageManager

    override val capabilities: StateFlow<Map<Capability, CapabilityInfo>> get() = graph.capabilities.state

    override fun request(capability: Capability, explained: Boolean) = request.invoke(capability, explained)

    override val brain: BrainControl get() = graph.brain

    override fun manage(capability: Capability) {
        val route = graph.capabilities.info(capability).route
        val intent = when (route) {
            is GrantRoute.Role -> Intent(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)
            // The battery request is a yes/no prompt; the list is where it can be turned off again.
            is GrantRoute.SystemSettings -> if (capability == Capability.BatteryUnrestricted) route.fallback ?: route.intent else route.intent
            else -> auraDetails()
        }
        if (!start(intent)) start(auraDetails())
    }

    override val shizuku: StateFlow<ShizukuManager.Status> get() = graph.privileged.shizuku.status

    override fun requestShizuku() {
        graph.privileged.shizuku.requestPermission()
    }

    override fun openShizuku() {
        val launchIntent = pm.getLaunchIntentForPackage(SHIZUKU_PACKAGE)
        if (launchIntent != null && start(launchIntent)) return
        if (!start(Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=$SHIZUKU_PACKAGE")))) {
            start(Intent(Intent.ACTION_VIEW, Uri.parse("https://play.google.com/store/apps/details?id=$SHIZUKU_PACKAGE")))
        }
    }

    override suspend fun setRoot(enabled: Boolean): Boolean {
        val privileged = graph.privileged
        if (!enabled) {
            privileged.closeRoot()
            graph.capabilities.refresh()
            return false
        }
        val ok = privileged.rootGranted || privileged.openRoot()
        graph.capabilities.refresh()
        return ok
    }

    override val apps: StateFlow<List<AppEntry>> get() = graph.catalog.apps

    override suspend fun icon(entry: AppEntry, sizePx: Int): ImageBitmap? = withContext(Dispatchers.IO) {
        graph.catalog.icon(entry, sizePx)?.asImageBitmap()
    }

    override suspend fun details(entry: AppEntry): AppDetails = withContext(Dispatchers.IO) {
        val info = packageInfo(entry)
        val appInfo = info?.applicationInfo ?: runCatching {
            app.getSystemService(LauncherApps::class.java).getApplicationInfo(entry.packageName, 0, entry.user)
        }.getOrNull()
        val requested = info?.requestedPermissions?.size ?: 0
        val granted = info?.requestedPermissionsFlags?.count { it and PackageInfo.REQUESTED_PERMISSION_GRANTED != 0 } ?: 0
        val stats = runCatching {
            app.getSystemService(StorageStatsManager::class.java).queryStatsForPackage(StorageManager.UUID_DEFAULT, entry.packageName, entry.user)
        }.getOrNull()
        val usage = if (graph.capabilities.info(Capability.UsageAccess).granted && entry.mainProfile) {
            runCatching { graph.catalog.usage(7)[entry.packageName] }.getOrNull()
        } else {
            null
        }
        val usageKnown = graph.capabilities.info(Capability.UsageAccess).granted && entry.mainProfile
        AppDetails(
            versionName = info?.versionName,
            versionCode = info?.longVersionCode ?: 0L,
            targetSdk = appInfo?.targetSdkVersion ?: 0,
            installedBy = installerLabel(entry.packageName),
            appBytes = stats?.appBytes,
            dataBytes = stats?.let { it.dataBytes - it.cacheBytes }?.coerceAtLeast(0),
            cacheBytes = stats?.cacheBytes,
            foregroundMs = if (usageKnown) usage?.foregroundMs ?: 0L else null,
            lastUsedMs = usage?.lastUsedMs,
            backgroundAllowed = runCatching { graph.tasks.backgroundAllowed(entry.packageName, userId(entry)) }.getOrNull(),
            requestedPermissions = requested,
            grantedPermissions = granted,
        )
    }

    override fun launch(entry: AppEntry) {
        graph.catalog.launch(entry)
    }

    override fun openAppInfo(entry: AppEntry) {
        graph.catalog.openAppInfo(entry)
    }

    override fun uninstall(entry: AppEntry) {
        start(graph.catalog.uninstallIntent(entry))
    }

    override suspend fun forceStop(entry: AppEntry, confirmed: Boolean): ControlOutcome =
        graph.tasks.forceStop(entry.packageName, userId(entry), confirmed)

    override suspend fun setBackgroundAllowed(entry: AppEntry, allowed: Boolean, confirmed: Boolean): ControlOutcome =
        graph.tasks.setBackgroundAllowed(entry.packageName, allowed, userId(entry), confirmed)

    override fun availablePages(): Set<SystemPage> = SystemPage.entries.filter { page -> pageIntent(page) != null }.toSet()

    override fun openPage(page: SystemPage): Boolean = pageIntent(page)?.let(::start) ?: false

    override val perAppLanguage: Boolean get() = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU

    override fun applyLanguage(language: LanguagePref) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) return
        val locales = when (language) {
            LanguagePref.System -> LocaleList.getEmptyLocaleList()
            LanguagePref.English -> LocaleList.forLanguageTags("en")
            LanguagePref.Arabic -> LocaleList.forLanguageTags("ar")
        }
        // Android recreates the activities with the new language.
        runCatching { app.getSystemService(LocaleManager::class.java).applicationLocales = locales }
    }

    override fun hasApiKey(): Boolean = runCatching { secrets.contains(SecretKeys.CLAUDE_API_KEY) }.getOrDefault(false)

    override fun saveApiKey(key: String) {
        secrets.put(SecretKeys.CLAUDE_API_KEY, key)
    }

    override fun clearApiKey() {
        secrets.remove(SecretKeys.CLAUDE_API_KEY)
    }

    override suspend fun searchPlaces(query: String): Result<List<Place>> =
        graph.weather.searchPlaces(query, Locale.getDefault().language)

    override suspend fun writeText(uri: Uri, text: String): Boolean = withContext(Dispatchers.IO) {
        runCatching {
            app.contentResolver.openOutputStream(uri, "wt")?.use { it.write(text.toByteArray(Charsets.UTF_8)) } != null
        }.getOrDefault(false)
    }

    override suspend fun readText(uri: Uri): String? = withContext(Dispatchers.IO) {
        runCatching {
            app.contentResolver.openInputStream(uri)?.use { input ->
                val bytes = input.readNBytes(MAX_IMPORT_BYTES + 1)
                if (bytes.size > MAX_IMPORT_BYTES) null else String(bytes, Charsets.UTF_8)
            }
        }.getOrNull()
    }

    override val about: AboutInfo by lazy {
        val info = runCatching { pm.getPackageInfo(app.packageName, 0) }.getOrNull()
        AboutInfo(
            versionName = info?.versionName.orEmpty(),
            versionCode = info?.longVersionCode ?: 0L,
            debugBuild = app.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE != 0,
            device = listOf(Build.MANUFACTURER.replaceFirstChar { it.titlecase(Locale.ROOT) }, Build.MODEL)
                .distinct().joinToString(" ").trim(),
            android = Build.VERSION.RELEASE,
            sdk = Build.VERSION.SDK_INT,
        )
    }

    override fun refreshRates(): List<Float> = runCatching {
        activity.display?.supportedModes?.map { it.refreshRate }?.distinct()?.sortedDescending()
    }.getOrNull().orEmpty()

    override fun openUrl(url: String) {
        start(Intent(Intent.ACTION_VIEW, Uri.parse(url)))
    }

    override val edgePanel: StateFlow<EdgePanelHosting> get() = graph.edge.hosting
    override val floatingLuma: StateFlow<EdgePanelHosting> get() = graph.floatingLuma.hosting
    override val floatingWindows: Boolean get() = graph.tasks.floatingSupported
    override fun showEdgePanel(): Boolean = graph.edge.openPanel()

    // Android 13+ can offer to add a tile in one step; earlier versions only through Quick Settings' editor.
    override val tileRequestSupported: Boolean get() = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU

    override suspend fun requestAddTile(slot: Int): TileAddResult {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) return TileAddResult.Failed
        val (service, label) = when (slot) {
            0 -> AuraToolsTileService::class.java to R.string.tile_tools
            1 -> AuraShortcut1TileService::class.java to R.string.tile_shortcut_1
            2 -> AuraShortcut2TileService::class.java to R.string.tile_shortcut_2
            else -> AuraShortcut3TileService::class.java to R.string.tile_shortcut_3
        }
        val bar = activity.getSystemService(StatusBarManager::class.java) ?: return TileAddResult.Failed
        return suspendCancellableCoroutine { cont ->
            runCatching {
                bar.requestAddTileService(
                    ComponentName(activity, service), activity.getString(label),
                    Icon.createWithResource(activity, R.drawable.ic_stat_aura), activity.mainExecutor,
                ) { code ->
                    if (cont.isActive) cont.resume(
                        when (code) {
                            StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ADDED -> TileAddResult.Added
                            StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ALREADY_ADDED -> TileAddResult.AlreadyAdded
                            StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_NOT_ADDED -> TileAddResult.NotAdded
                            else -> TileAddResult.Failed
                        },
                    )
                }
            }.onFailure { if (cont.isActive) cont.resume(TileAddResult.Failed) }
        }
    }

    // ---------------------------------------------------------------------------------------

    private fun start(intent: Intent): Boolean = try {
        activity.startActivity(intent)
        true
    } catch (_: ActivityNotFoundException) {
        false
    } catch (_: SecurityException) {
        false
    }

    private fun auraDetails() = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${app.packageName}"))

    private fun pageIntent(page: SystemPage): Intent? {
        val candidates = when (page) {
            SystemPage.Wifi -> listOf(Settings.ACTION_WIFI_SETTINGS)
            SystemPage.Bluetooth -> listOf(Settings.ACTION_BLUETOOTH_SETTINGS)
            SystemPage.Display -> listOf(Settings.ACTION_DISPLAY_SETTINGS)
            SystemPage.Sound -> listOf(Settings.ACTION_SOUND_SETTINGS)
            SystemPage.Battery -> listOf(Intent.ACTION_POWER_USAGE_SUMMARY, Settings.ACTION_BATTERY_SAVER_SETTINGS)
            SystemPage.Storage -> listOf(Settings.ACTION_INTERNAL_STORAGE_SETTINGS)
            SystemPage.Location -> listOf(Settings.ACTION_LOCATION_SOURCE_SETTINGS)
            SystemPage.Security -> listOf(Settings.ACTION_SECURITY_SETTINGS)
            SystemPage.Privacy -> listOf(Settings.ACTION_PRIVACY_SETTINGS)
            SystemPage.Accessibility -> listOf(Settings.ACTION_ACCESSIBILITY_SETTINGS)
            SystemPage.Notifications -> listOf(ACTION_ALL_APPS_NOTIFICATIONS, ACTION_NOTIFICATION_SETTINGS)
            SystemPage.Defaults -> listOf(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)
            SystemPage.Language -> listOf(Settings.ACTION_LOCALE_SETTINGS)
            SystemPage.DateTime -> listOf(Settings.ACTION_DATE_SETTINGS)
            SystemPage.Developer -> if (developerOptionsOn()) listOf(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS) else emptyList()
            SystemPage.AboutPhone -> listOf(Settings.ACTION_DEVICE_INFO_SETTINGS)
            SystemPage.AuraInfo -> return auraDetails()
        }
        return candidates.asSequence().map(::Intent).firstOrNull { resolves(it) }
    }

    @Suppress("DEPRECATION") // the flags overload needs API 33; minSdk is 31
    private fun resolves(intent: Intent): Boolean = pm.resolveActivity(intent, PackageManager.MATCH_DEFAULT_ONLY) != null

    private fun developerOptionsOn(): Boolean =
        Settings.Global.getInt(app.contentResolver, Settings.Global.DEVELOPMENT_SETTINGS_ENABLED, 0) != 0

    @Suppress("DEPRECATION") // the flags overload needs API 33; minSdk is 31
    private fun packageInfo(entry: AppEntry): PackageInfo? = runCatching {
        pm.getPackageInfo(entry.packageName, PackageManager.GET_PERMISSIONS)
    }.getOrNull()

    private fun installerLabel(packageName: String): String? {
        val installer = runCatching { pm.getInstallSourceInfo(packageName).installingPackageName }.getOrNull() ?: return null
        return runCatching { pm.getApplicationLabel(pm.getApplicationInfo(installer, 0)).toString() }.getOrDefault(installer)
    }

    /** UserHandle's hash is its user id, the number `am` and `cmd appops` expect. */
    private fun userId(entry: AppEntry): Int = entry.user.hashCode()

    private companion object {
        const val SHIZUKU_PACKAGE = "moe.shizuku.privileged.api"
        const val ACTION_ALL_APPS_NOTIFICATIONS = "android.settings.ALL_APPS_NOTIFICATION_SETTINGS"
        const val ACTION_NOTIFICATION_SETTINGS = "android.settings.NOTIFICATION_SETTINGS"
        const val MAX_IMPORT_BYTES = 4 * 1024 * 1024
    }
}
