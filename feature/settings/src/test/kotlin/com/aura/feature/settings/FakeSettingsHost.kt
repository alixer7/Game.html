package com.aura.feature.settings

import android.net.Uri
import android.os.Process
import androidx.compose.ui.graphics.ImageBitmap
import com.aura.core.model.config.LanguagePref
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.privileged.ShizukuManager
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.Via
import com.aura.core.system.weather.Place
import kotlinx.coroutines.flow.MutableStateFlow
import com.aura.core.system.edge.EdgePanelHosting

/** In-memory Android for Settings tests: records every request instead of acting. */
class FakeSettingsHost(granted: Set<Capability> = setOf(Capability.HomeRole, Capability.PostNotifications, Capability.Contacts)) : SettingsHost {
    override val capabilities = MutableStateFlow(
        Capability.entries.associateWith { c ->
            val status = when {
                c in granted -> CapStatus.Granted
                c == Capability.Root -> CapStatus.Unavailable("no_root")
                else -> CapStatus.Missing()
            }
            CapabilityInfo(c, status, GrantRoute.Runtime(emptyList()))
        },
    )
    val requested = mutableListOf<Capability>()
    val managed = mutableListOf<Capability>()
    /** Those asked for right away, without an explanation in between. */
    val explained = mutableListOf<Capability>()
    override fun request(capability: Capability, explained: Boolean) { requested += capability; if (explained) this.explained += capability }

    /** What the user does in Android's own dialog or screen. */
    fun grant(capability: Capability) { capabilities.value += capability to capabilities.value.getValue(capability).copy(status = CapStatus.Granted) }
    override fun manage(capability: Capability) { managed += capability }

    override val shizuku = MutableStateFlow<ShizukuManager.Status>(ShizukuManager.Status.NotInstalled)
    var shizukuRequests = 0
    var shizukuOpened = 0
    override fun requestShizuku() { shizukuRequests++ }
    override fun openShizuku() { shizukuOpened++ }

    var rootAnswer = false
    var rootCalls = 0
    override suspend fun setRoot(enabled: Boolean): Boolean { rootCalls++; return enabled && rootAnswer }

    private val user = Process.myUserHandle()
    private fun app(pkg: String, label: String, system: Boolean = false, main: Boolean = true, cat: AppCategory = AppCategory.Other, suspended: Boolean = false) =
        AppEntry(pkg, "$pkg.Main", label, user, if (main) 0 else 10, main, cat, installedMs = 1_700_000_000_000, updatedMs = 1_700_000_000_000, system = system, suspended = suspended)

    override val apps = MutableStateFlow(
        listOf(
            app("com.example.chat", "Chat", cat = AppCategory.Communication),
            app("com.example.maps", "Maps", cat = AppCategory.Travel),
            app("com.example.notes", "Notes", cat = AppCategory.Productivity),
            app("com.example.ecole", "École", cat = AppCategory.Education),
            app("com.example.camera", "Camera", system = true, cat = AppCategory.Photos),
            app("com.example.clock", "Clock", system = true, cat = AppCategory.Tools),
            app("com.example.work", "Work Mail", main = false, cat = AppCategory.Communication),
            app("com.example.game", "Puzzle", cat = AppCategory.Games, suspended = true),
            app("com.example.arabic", "قارئ القرآن", cat = AppCategory.Education),
        ),
    )
    override suspend fun icon(entry: AppEntry, sizePx: Int): ImageBitmap? = null

    var detailsCalls = 0
    override suspend fun details(entry: AppEntry): AppDetails {
        detailsCalls++
        return AppDetails(
            versionName = "4.2.1", versionCode = 421, targetSdk = 35, installedBy = "Play Store",
            appBytes = 48_000_000, dataBytes = 12_500_000, cacheBytes = 3_200_000,
            foregroundMs = 5_400_000, lastUsedMs = 1_766_000_000_000, backgroundAllowed = true,
            requestedPermissions = 14, grantedPermissions = 6,
        )
    }

    val launched = mutableListOf<String>()
    val infoOpened = mutableListOf<String>()
    val uninstalled = mutableListOf<String>()
    override fun launch(entry: AppEntry) { launched += entry.packageName }
    override fun openAppInfo(entry: AppEntry) { infoOpened += entry.packageName }
    override fun uninstall(entry: AppEntry) { uninstalled += entry.packageName }

    var controlOutcome: ControlOutcome = ControlOutcome.Done(Via.Shizuku)
    val stops = mutableListOf<Pair<String, Boolean>>()
    val backgroundChanges = mutableListOf<Triple<String, Boolean, Boolean>>()
    override suspend fun forceStop(entry: AppEntry, confirmed: Boolean): ControlOutcome { stops += entry.packageName to confirmed; return controlOutcome }
    override suspend fun setBackgroundAllowed(entry: AppEntry, allowed: Boolean, confirmed: Boolean): ControlOutcome {
        backgroundChanges += Triple(entry.packageName, allowed, confirmed); return controlOutcome
    }

    var pages = SystemPage.entries.toSet() - SystemPage.Developer
    val openedPages = mutableListOf<SystemPage>()
    override fun availablePages(): Set<SystemPage> = pages
    override fun openPage(page: SystemPage): Boolean { if (page !in pages) return false; openedPages += page; return true }

    override var perAppLanguage = true
    val languages = mutableListOf<LanguagePref>()
    override fun applyLanguage(language: LanguagePref) { languages += language }

    var savedKey: String? = null
    override fun hasApiKey(): Boolean = savedKey != null
    override fun saveApiKey(key: String) { savedKey = key }
    override fun clearApiKey() { savedKey = null }

    override val brain = FakeBrain()

    val searches = mutableListOf<String>()
    var placeResult: Result<List<Place>> = Result.success(listOf(Place("Amman", "Jordan", 31.95, 35.93), Place("Amsterdam", "Netherlands", 52.37, 4.89)))
    override suspend fun searchPlaces(query: String): Result<List<Place>> { searches += query; return placeResult }

    val files = mutableMapOf<String, String>()
    override suspend fun writeText(uri: Uri, text: String): Boolean { files[uri.toString()] = text; return true }
    override suspend fun readText(uri: Uri): String? = files[uri.toString()]

    override val about = AboutInfo("1.0.0", 1, debugBuild = false, device = "Samsung SM-S928B", android = "16", sdk = 36)
    override fun refreshRates(): List<Float> = listOf(120f, 96f, 60f)
    val urls = mutableListOf<String>()
    override fun openUrl(url: String) { urls += url }

    override val edgePanel = MutableStateFlow(EdgePanelHosting.Off)
    override val floatingLuma = MutableStateFlow(EdgePanelHosting.Off)
    override var floatingWindows = false
    var edgeShown = 0
    override fun showEdgePanel(): Boolean {
        if (edgePanel.value != EdgePanelHosting.Accessibility && edgePanel.value != EdgePanelHosting.Overlay) return false
        edgeShown++
        return true
    }

    override var tileRequestSupported = true
    var tileResult = TileAddResult.Added
    val tileRequests = mutableListOf<Int>()
    override suspend fun requestAddTile(slot: Int): TileAddResult { tileRequests += slot; return tileResult }
}
