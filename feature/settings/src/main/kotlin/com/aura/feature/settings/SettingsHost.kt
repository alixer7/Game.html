package com.aura.feature.settings

import android.net.Uri
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.assistant.brain.BrainControl
import com.aura.core.model.config.LanguagePref
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.privileged.ShizukuManager
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.weather.Place
import com.aura.core.system.edge.EdgePanelHosting
import kotlinx.coroutines.flow.StateFlow

/** What Settings shows about one installed app; every value is null when Android does not tell Aura. */
data class AppDetails(
    val versionName: String?,
    val versionCode: Long,
    val targetSdk: Int,
    val installedBy: String?,
    /** Storage used, from StorageStatsManager (needs usage access for other apps). */
    val appBytes: Long?,
    val dataBytes: Long?,
    val cacheBytes: Long?,
    /** Foreground time over the last 7 days and the last use (usage access). */
    val foregroundMs: Long?,
    val lastUsedMs: Long?,
    /** Whether the app may run in the background (RUN_ANY_IN_BACKGROUND app-op, Shizuku or root). */
    val backgroundAllowed: Boolean?,
    val requestedPermissions: Int,
    val grantedPermissions: Int,
)

data class AboutInfo(
    val versionName: String,
    val versionCode: Long,
    val debugBuild: Boolean,
    val device: String,
    val android: String,
    val sdk: Int,
)

/** Pages of Android's own Settings app that Aura links to. */
enum class SystemPage(val key: String) {
    Wifi("wifi"), Bluetooth("bluetooth"), Display("display"), Sound("sound"), Battery("battery"),
    Storage("storage"), Location("location"), Security("security"), Privacy("privacy"),
    Accessibility("accessibility"), Notifications("notifications"), Defaults("defaults"),
    Language("language"), DateTime("datetime"), Developer("developer"), AboutPhone("about"), AuraInfo("aura"),
    ;

    companion object {
        fun of(key: String): SystemPage? = entries.firstOrNull { it.key == key }
    }
}

/**
 * Settings' window onto Android and Aura's services. The app implements it over the capability
 * registry, the app catalog, task control, the secret store and the content resolver; tests use
 * an in-memory fake.
 */
interface SettingsHost {
    val capabilities: StateFlow<Map<Capability, CapabilityInfo>>

    /**
     * Asks Android for a capability (permission dialog, role request, or a settings screen).
     * [explained]: the user has just read what it is for, so nothing comes in between.
     */
    fun request(capability: Capability, explained: Boolean = false)

    /** Opens the Android screen where a granted capability can be changed or turned off. */
    fun manage(capability: Capability)

    val shizuku: StateFlow<ShizukuManager.Status>
    fun requestShizuku()

    /** Opens the Shizuku app, or its store page when it is not installed. */
    fun openShizuku()

    /** Asks for root (the su prompt) or closes the root session; true when root is now in use. */
    suspend fun setRoot(enabled: Boolean): Boolean

    val apps: StateFlow<List<AppEntry>>
    suspend fun icon(entry: AppEntry, sizePx: Int): ImageBitmap?
    suspend fun details(entry: AppEntry): AppDetails
    fun launch(entry: AppEntry)
    fun openAppInfo(entry: AppEntry)

    /** Starts Android's uninstall confirmation (Android asks the user; Aura never uninstalls silently). */
    fun uninstall(entry: AppEntry)
    suspend fun forceStop(entry: AppEntry, confirmed: Boolean): ControlOutcome
    suspend fun setBackgroundAllowed(entry: AppEntry, allowed: Boolean, confirmed: Boolean): ControlOutcome

    /** System pages this device can open. */
    fun availablePages(): Set<SystemPage>
    fun openPage(page: SystemPage): Boolean

    /** Android 13+ lets each app choose its language; older versions follow the system. */
    val perAppLanguage: Boolean
    fun applyLanguage(language: LanguagePref)

    fun hasApiKey(): Boolean
    fun saveApiKey(key: String)
    fun clearApiKey()

    /** Luma's on-device brain and its models. */
    val brain: BrainControl

    suspend fun searchPlaces(query: String): Result<List<Place>>

    suspend fun writeText(uri: Uri, text: String): Boolean
    suspend fun readText(uri: Uri): String?

    val about: AboutInfo

    /** Refresh rates the display supports, highest first. */
    fun refreshRates(): List<Float>
    fun openUrl(url: String)

    /** Where the edge panel runs right now (from its switch and the access Aura has). */
    val edgePanel: StateFlow<EdgePanelHosting>
    /** Where floating Luma runs right now (from her switches and the access Aura has). */
    val floatingLuma: StateFlow<EdgePanelHosting>
    /** Whether this phone lets Aura open other apps in floating windows (freeform, or Shizuku/root). */
    val floatingWindows: Boolean
    /** Opens the edge panel over this screen; false when it is not running. */
    fun showEdgePanel(): Boolean

    /** Whether Android can add an Aura tile to Quick Settings from here (Android 13 and later). */
    val tileRequestSupported: Boolean

    /** Asks Android to add tile [slot] (0 = Aura Tools, 1–3 = the shortcut tiles) to Quick Settings. */
    suspend fun requestAddTile(slot: Int): TileAddResult
}

val LocalSettingsHost = staticCompositionLocalOf<SettingsHost?> { null }

/** Android's answer when Aura asks to add one of its tiles to Quick Settings. */
enum class TileAddResult { Added, AlreadyAdded, NotAdded, Failed }
