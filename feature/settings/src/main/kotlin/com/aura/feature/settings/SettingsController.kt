package com.aura.feature.settings

import android.net.Uri
import com.aura.core.data.BackupInfo
import com.aura.core.data.ConfigStore
import com.aura.core.data.LoadReport
import com.aura.core.data.ThemeEntry
import com.aura.core.data.ThemeLibrary
import com.aura.core.assistant.brain.BrainControl
import com.aura.core.model.config.AgentPrefs
import com.aura.core.model.config.AiProviderPrefs
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ContextMenuPrefs
import com.aura.core.model.config.LanguagePref
import com.aura.core.model.config.LocalModelPrefs
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.ProviderKind
import com.aura.core.model.config.WeatherPrefs
import com.aura.core.model.config.WeatherSource
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.ThemeSwitch
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.privileged.ShizukuManager
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.weather.Place
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import com.aura.core.system.edge.EdgePanelHosting

/** A page of Settings above the overview. */
sealed interface SettingsPage {
    data class Permissions(val focus: Capability? = null) : SettingsPage
    data object Apps : SettingsPage
    data class AppDetail(val key: String) : SettingsPage
    data object Appearance : SettingsPage
    data object HomeAndMenu : SettingsPage
    data object Performance : SettingsPage
    data object EdgePanel : SettingsPage
    data object QuickTiles : SettingsPage
    data object Assistant : SettingsPage
    /** What Luma thinks with: her built-in commands, a model on this phone, or Claude. */
    data object Brain : SettingsPage
    /** What Luma can do, and what each of these things needs. */
    data object Abilities : SettingsPage
    /** The permissions Luma lacks, one after the other. */
    data class LumaSetup(val steps: List<Capability>) : SettingsPage
    data object IntegratedApps : SettingsPage
    data object Weather : SettingsPage
    data object Language : SettingsPage
    data object Advanced : SettingsPage
    data object Data : SettingsPage
    data object System : SettingsPage
    data object About : SettingsPage
}

enum class AppFilter { User, System, All, Hidden }

enum class AppControl { ForceStop, AllowBackground, RestrictBackground }

/** Things Settings reports in a short status line. */
sealed interface SettingsMessage {
    data object BackupCreated : SettingsMessage
    data object Restored : SettingsMessage
    data object RestoreFailed : SettingsMessage
    data object Exported : SettingsMessage
    data object ExportFailed : SettingsMessage
    data object Imported : SettingsMessage
    data object ImportFailed : SettingsMessage
    data object ResetDone : SettingsMessage
    data class Control(val label: String, val action: AppControl, val outcome: ControlOutcome) : SettingsMessage
    data object KeySaved : SettingsMessage
    data object KeyInvalid : SettingsMessage
    data object KeyRemoved : SettingsMessage
    data object RootDenied : SettingsMessage
    data object PageUnavailable : SettingsMessage
    data object PlaceSaved : SettingsMessage
    data class Tile(val result: TileAddResult) : SettingsMessage
}

sealed interface PlaceSearch {
    data object Idle : PlaceSearch
    data object Searching : PlaceSearch
    data class Results(val places: List<Place>) : PlaceSearch
    data object Failed : PlaceSearch
}

/**
 * State and actions of Settings: a stack of pages over the overview, search, and every change
 * to Aura's configuration (saved by [ConfigStore] with autosave and backups). Android-side work
 * goes through [SettingsHost]; nothing sensitive happens without a user action, and actions
 * Android must confirm (uninstall, permissions, roles) are left to Android's own dialogs.
 */
class SettingsController(
    private val store: ConfigStore,
    private val themes: ThemeLibrary,
    private val host: SettingsHost,
    private val scope: CoroutineScope,
) {
    val config: StateFlow<AuraConfig> get() = store.state
    val loadReport: StateFlow<LoadReport?> get() = store.report
    val capabilities: StateFlow<Map<Capability, CapabilityInfo>> get() = host.capabilities
    val shizuku: StateFlow<ShizukuManager.Status> get() = host.shizuku
    val themeEntries: StateFlow<List<ThemeEntry>> get() = themes.entries
    val about: AboutInfo get() = host.about
    val edgePanel: StateFlow<EdgePanelHosting> get() = host.edgePanel
    val floatingLuma: StateFlow<EdgePanelHosting> get() = host.floatingLuma
    val floatingWindows: Boolean get() = host.floatingWindows
    fun showEdgePanel(): Boolean = host.showEdgePanel()

    val tileRequestSupported: Boolean get() = host.tileRequestSupported

    /** Asks Android to add one of Aura's tiles; the answer arrives as a [SettingsMessage.Tile]. */
    fun addTile(slot: Int) {
        scope.launch { _messages.emit(SettingsMessage.Tile(runCatching { host.requestAddTile(slot) }.getOrDefault(TileAddResult.Failed))) }
    }

    private val _pages = MutableStateFlow<List<SettingsPage>>(emptyList())
    val pages: StateFlow<List<SettingsPage>> = _pages.asStateFlow()
    val page: SettingsPage? get() = _pages.value.lastOrNull()

    private val _query = MutableStateFlow("")
    val query: StateFlow<String> = _query.asStateFlow()

    private val _messages = MutableSharedFlow<SettingsMessage>(extraBufferCapacity = 8)
    val messages: SharedFlow<SettingsMessage> = _messages.asSharedFlow()

    private val _appQuery = MutableStateFlow("")
    val appQuery: StateFlow<String> = _appQuery.asStateFlow()
    private val _appFilter = MutableStateFlow(AppFilter.User)
    val appFilter: StateFlow<AppFilter> = _appFilter.asStateFlow()

    /** Apps for the app manager: one row per package and profile, filtered and sorted by name. */
    val appList: StateFlow<List<AppEntry>> = combine(host.apps, _appQuery, _appFilter, store.state) { apps, q, filter, cfg ->
        val hidden = cfg.library.hidden
        val needle = TextFold.fold(q.trim())
        apps.distinctBy { it.packageName to it.userSerial }
            .filter { a ->
                val isHidden = hidden.any { a.matches(it) }
                when (filter) {
                    AppFilter.User -> !a.system
                    AppFilter.System -> a.system
                    AppFilter.All -> true
                    AppFilter.Hidden -> isHidden
                }
            }
            .filter { needle.isEmpty() || TextFold.fold(cfg.library.labels[it.key] ?: it.label).contains(needle) || it.packageName.contains(needle) }
            .sortedBy { TextFold.fold(cfg.library.labels[it.key] ?: it.label) }
    }.stateIn(scope, SharingStarted.Eagerly, emptyList())

    private val _details = MutableStateFlow<AppDetails?>(null)
    val details: StateFlow<AppDetails?> = _details.asStateFlow()

    private val _backups = MutableStateFlow<List<BackupInfo>>(emptyList())
    val backups: StateFlow<List<BackupInfo>> = _backups.asStateFlow()

    private val _places = MutableStateFlow<PlaceSearch>(PlaceSearch.Idle)
    val places: StateFlow<PlaceSearch> = _places.asStateFlow()
    private var placeJob: Job? = null

    private val _hasApiKey = MutableStateFlow(host.hasApiKey())
    val hasApiKey: StateFlow<Boolean> = _hasApiKey.asStateFlow()

    private val _busy = MutableStateFlow(false)
    /** A long operation (restore, import, root request) is running. */
    val busy: StateFlow<Boolean> = _busy.asStateFlow()

    // Navigation -----------------------------------------------------------------------------

    /**
     * Opens a page from a navigation argument: "permissions[:key]", "apps[:package]",
     * "system[:page]", "appearance", "home", "performance", "assistant", "brain", "abilities",
     * "setup", "apps-prefs", "weather", "language", "advanced", "data", "about".
     */
    fun handle(argument: String) {
        val kind = argument.substringBefore(':')
        val value = argument.substringAfter(':', "")
        _query.value = ""
        when (kind) {
            "permissions" -> setPages(listOf(SettingsPage.Permissions(Capability.entries.firstOrNull { it.key == value })))
            "apps" -> {
                val entry = value.takeIf { it.isNotEmpty() }?.let { pkg -> host.apps.value.firstOrNull { it.packageName == pkg || it.key == pkg } }
                setPages(listOfNotNull(SettingsPage.Apps, entry?.let { SettingsPage.AppDetail(it.key) }))
                entry?.let(::loadDetails)
            }
            "system" -> {
                setPages(listOf(SettingsPage.System))
                SystemPage.of(value)?.let(::openSystemPage)
            }
            "appearance" -> setPages(listOf(SettingsPage.Appearance))
            "home", "menu" -> setPages(listOf(SettingsPage.HomeAndMenu))
            "performance" -> setPages(listOf(SettingsPage.Performance))
            "edge" -> setPages(listOf(SettingsPage.EdgePanel))
            "tiles" -> setPages(listOf(SettingsPage.QuickTiles))
            "assistant", "luma" -> setPages(listOf(SettingsPage.Assistant))
            "brain" -> setPages(listOf(SettingsPage.Assistant, SettingsPage.Brain))
            "abilities" -> setPages(listOf(SettingsPage.Assistant, SettingsPage.Abilities))
            "setup" -> { setPages(listOf(SettingsPage.Assistant, SettingsPage.Abilities)); startLumaSetup() }
            "apps-prefs", "files", "phone" -> setPages(listOf(SettingsPage.IntegratedApps))
            "weather" -> setPages(listOf(SettingsPage.Weather))
            "language" -> setPages(listOf(SettingsPage.Language))
            "advanced", "privileged" -> setPages(listOf(SettingsPage.Advanced))
            "data", "backup" -> { setPages(listOf(SettingsPage.Data)); refreshBackups() }
            "about" -> setPages(listOf(SettingsPage.About))
            else -> setPages(emptyList())
        }
    }

    fun open(page: SettingsPage) {
        if (page is SettingsPage.Data) refreshBackups()
        setPages(_pages.value + page)
    }

    fun back(): Boolean {
        if (_pages.value.isEmpty()) {
            if (_query.value.isEmpty()) return false
            _query.value = ""
            return true
        }
        setPages(_pages.value.dropLast(1))
        return true
    }

    fun closeAll() = setPages(emptyList())

    private fun setPages(pages: List<SettingsPage>) {
        _pages.value = pages
        if (pages.lastOrNull() !is SettingsPage.AppDetail) _details.value = null
        if (pages.lastOrNull() !is SettingsPage.Weather) { placeJob?.cancel(); _places.value = PlaceSearch.Idle }
    }

    fun setQuery(query: String) { _query.value = query }

    // Configuration --------------------------------------------------------------------------

    fun update(transform: (AuraConfig) -> AuraConfig) = store.update(transform)

    fun updateLuma(transform: (LumaPrefs) -> LumaPrefs) = update { it.copy(luma = transform(it.luma)) }

    private fun updateProvider(transform: (AiProviderPrefs) -> AiProviderPrefs) = updateLuma { it.copy(provider = transform(it.provider)) }

    /**
     * Applies a theme from the library. By default the user's widgets and apps stay where they are
     * and only the new theme's art and look come in; replacing the layout keeps a backup first.
     */
    fun applyTheme(id: String) {
        val entry = themes.find(id) ?: return
        val keep = store.state.value.general.keepLayoutOnThemeChange
        scope.launch {
            if (!keep) store.createBackup("before-theme")
            store.update { it.copy(theme = ThemeSwitch.apply(it.theme, entry.theme, keep)) }
        }
    }

    fun setProfile(profile: PerformanceProfile) = update { it.copy(performance = it.performance.copy(profile = profile)) }

    fun setLanguage(language: LanguagePref) {
        update { it.copy(general = it.general.copy(language = language)) }
        host.applyLanguage(language)
    }

    // Home menu ------------------------------------------------------------------------------

    fun moveMenuItem(id: String, delta: Int) = update { cfg ->
        val items = cfg.contextMenu.items.toMutableList()
        val from = items.indexOfFirst { it.id == id }
        val to = (from + delta).coerceIn(0, items.lastIndex)
        if (from < 0 || from == to) return@update cfg
        items.add(to, items.removeAt(from))
        cfg.copy(contextMenu = cfg.contextMenu.copy(items = items))
    }

    fun setMenuItemEnabled(id: String, enabled: Boolean) = update { cfg ->
        val items = cfg.contextMenu.items.map { if (it.id == id) it.copy(enabled = enabled) else it }
        // The menu keeps at least one entry, so a long press always leads somewhere.
        if (items.none { it.enabled }) cfg else cfg.copy(contextMenu = cfg.contextMenu.copy(items = items))
    }

    fun setMenuStyle(style: MenuStyle?) = update { it.copy(contextMenu = it.contextMenu.copy(styleOverride = style)) }

    fun setMenuSpeed(speed: Float?) = update { it.copy(contextMenu = it.contextMenu.copy(speedOverride = speed)) }

    fun resetMenu() = update { it.copy(contextMenu = ContextMenuPrefs()) }

    // Permissions and privileged access ------------------------------------------------------

    fun request(capability: Capability, explained: Boolean = false) = host.request(capability, explained)

    fun manage(capability: Capability) = host.manage(capability)

    fun requestShizuku() = host.requestShizuku()

    fun openShizuku() = host.openShizuku()

    fun setUseShizuku(on: Boolean) = update { it.copy(privileged = it.privileged.copy(useShizuku = on)) }

    /** Turning root on asks the su manager; the setting stays off if the user or the device says no. */
    fun setRoot(on: Boolean) {
        scope.launch {
            _busy.value = true
            // Ask su first and only then turn the preference on, so the prompt appears once.
            val granted = host.setRoot(on)
            update { it.copy(privileged = it.privileged.copy(useRoot = on && granted)) }
            if (on && !granted) _messages.emit(SettingsMessage.RootDenied)
            _busy.value = false
        }
    }

    // Apps -----------------------------------------------------------------------------------

    fun setAppQuery(query: String) { _appQuery.value = query }

    fun setAppFilter(filter: AppFilter) { _appFilter.value = filter }

    fun openApp(entry: AppEntry) {
        open(SettingsPage.AppDetail(entry.key))
        loadDetails(entry)
    }

    fun app(key: String): AppEntry? = host.apps.value.firstOrNull { it.key == key }

    /** Every launchable app, for pickers; the main profile's copy of each package comes first. */
    val allApps: StateFlow<List<AppEntry>> get() = host.apps

    /** The app a package name refers to (the edge panel pins packages), preferring the main profile. */
    fun appForPackage(packageName: String): AppEntry? = host.apps.value
        .filter { it.packageName == packageName }
        .minByOrNull { if (it.mainProfile) 0 else 1 }

    /** The name the user sees for an app: their own label from the library, or the app's. */
    fun labelOf(entry: AppEntry): String = store.current.library.labels[entry.key] ?: entry.label

    private fun loadDetails(entry: AppEntry) {
        _details.value = null
        scope.launch {
            val d = runCatching { host.details(entry) }.getOrNull()
            if ((page as? SettingsPage.AppDetail)?.key == entry.key) _details.value = d
        }
    }

    suspend fun icon(entry: AppEntry, sizePx: Int) = host.icon(entry, sizePx)

    fun launch(entry: AppEntry) = host.launch(entry)

    fun openAppInfo(entry: AppEntry) = host.openAppInfo(entry)

    fun uninstall(entry: AppEntry) = host.uninstall(entry)

    fun setHidden(entry: AppEntry, hidden: Boolean) = update { cfg ->
        val lib = cfg.library
        val keys = if (hidden) lib.hidden + entry.key else lib.hidden.filterNot { entry.matches(it) }.toSet()
        cfg.copy(library = lib.copy(hidden = keys, favorites = if (hidden) lib.favorites.filterNot { entry.matches(it) } else lib.favorites))
    }

    fun rename(entry: AppEntry, label: String?) = update { cfg ->
        val lib = cfg.library
        val labels = if (label.isNullOrBlank() || label.trim() == entry.label) lib.labels - entry.key else lib.labels + (entry.key to label.trim())
        cfg.copy(library = lib.copy(labels = labels))
    }

    /** Force stop after the user confirmed it in the dialog. */
    fun forceStop(entry: AppEntry) {
        scope.launch {
            val outcome = host.forceStop(entry, confirmed = true)
            _messages.emit(SettingsMessage.Control(entry.label, AppControl.ForceStop, outcome))
        }
    }

    fun setBackgroundAllowed(entry: AppEntry, allowed: Boolean) {
        scope.launch {
            val outcome = host.setBackgroundAllowed(entry, allowed, confirmed = true)
            if (outcome is ControlOutcome.Done) _details.value = _details.value?.copy(backgroundAllowed = allowed)
            _messages.emit(SettingsMessage.Control(entry.label, if (allowed) AppControl.AllowBackground else AppControl.RestrictBackground, outcome))
        }
    }

    // System pages ---------------------------------------------------------------------------

    fun availablePages(): Set<SystemPage> = host.availablePages()

    fun openSystemPage(page: SystemPage) {
        if (!host.openPage(page)) _messages.tryEmit(SettingsMessage.PageUnavailable)
    }

    val perAppLanguage: Boolean get() = host.perAppLanguage

    fun refreshRates(): List<Float> = host.refreshRates()

    fun openUrl(url: String) = host.openUrl(url)

    // Assistant ------------------------------------------------------------------------------

    val brain: BrainControl get() = host.brain

    /** What answers the user now: the choice, as far as what it needs is there. */
    fun providerInUse(luma: LumaPrefs): ProviderKind = when (luma.provider.kind) {
        ProviderKind.Claude -> if (luma.provider.consentGiven) ProviderKind.Claude else ProviderKind.Local
        ProviderKind.OnDevice -> if (luma.localModel.file != null) ProviderKind.OnDevice else ProviderKind.Local
        ProviderKind.Local -> ProviderKind.Local
    }

    /**
     * What stays on the phone needs no consent. Claude is used only after the user agreed to send
     * requests to Anthropic (the screen asks first).
     */
    fun setProvider(kind: ProviderKind, consent: Boolean = false) = updateProvider { p ->
        when {
            kind != ProviderKind.Claude -> p.copy(kind = kind)
            consent || p.consentGiven -> p.copy(kind = kind, consentGiven = true)
            else -> p
        }
    }

    /** Withdraws consent: Luma goes back to working on the device only. */
    fun revokeProviderConsent() = updateLuma {
        it.copy(provider = it.provider.copy(kind = if (it.localModel.file != null) ProviderKind.OnDevice else ProviderKind.Local, consentGiven = false))
    }

    /** Thinks with the model in [file] from now on. */
    fun chooseModel(file: String) = updateLuma { it.copy(localModel = it.localModel.copy(file = file), provider = it.provider.copy(kind = ProviderKind.OnDevice)) }

    fun updateLocalModel(transform: (LocalModelPrefs) -> LocalModelPrefs) = updateLuma { it.copy(localModel = transform(it.localModel)) }

    fun updateAgent(transform: (AgentPrefs) -> AgentPrefs) = updateLuma { it.copy(agent = transform(it.agent)) }

    /** Walks through everything Luma still lacks, the most useful first. */
    fun startLumaSetup() = open(SettingsPage.LumaSetup(LumaAbility.missing(capabilities.value)))

    fun updateSharing(transform: (AiProviderPrefs) -> AiProviderPrefs) = updateProvider(transform)

    fun saveApiKey(key: String) {
        val k = key.trim()
        if (!looksLikeKey(k)) {
            _messages.tryEmit(SettingsMessage.KeyInvalid)
            return
        }
        host.saveApiKey(k)
        _hasApiKey.value = true
        _messages.tryEmit(SettingsMessage.KeySaved)
    }

    fun clearApiKey() {
        host.clearApiKey()
        _hasApiKey.value = false
        _messages.tryEmit(SettingsMessage.KeyRemoved)
    }

    // Weather --------------------------------------------------------------------------------

    fun updateWeather(transform: (WeatherPrefs) -> WeatherPrefs) = update { it.copy(weather = transform(it.weather)) }

    fun setWeatherConsent(on: Boolean) = updateWeather { it.copy(consented = on) }

    /** Searches places as the user types (after a short pause). */
    fun searchPlaces(query: String) {
        placeJob?.cancel()
        val q = query.trim()
        if (q.length < 2) { _places.value = PlaceSearch.Idle; return }
        placeJob = scope.launch {
            delay(PLACE_DEBOUNCE_MS)
            _places.value = PlaceSearch.Searching
            _places.value = host.searchPlaces(q).fold({ PlaceSearch.Results(it) }, { PlaceSearch.Failed })
        }
    }

    fun choosePlace(place: Place) {
        updateWeather {
            it.copy(source = WeatherSource.City, city = listOfNotNull(place.name, place.country).joinToString(", "), latitude = place.latitude, longitude = place.longitude)
        }
        _places.value = PlaceSearch.Idle
        _messages.tryEmit(SettingsMessage.PlaceSaved)
    }

    /** Uses the phone's location; asks for the location permission when it is missing. */
    fun useDeviceLocation() {
        updateWeather { it.copy(source = WeatherSource.Device) }
        if (host.capabilities.value[Capability.Location]?.granted != true) host.request(Capability.Location)
    }

    // Data -----------------------------------------------------------------------------------

    fun refreshBackups() {
        scope.launch { _backups.value = store.backups() }
    }

    fun createBackup() {
        scope.launch {
            val b = store.createBackup("manual")
            _backups.value = store.backups()
            if (b != null) _messages.emit(SettingsMessage.BackupCreated)
        }
    }

    fun restore(backup: BackupInfo) = busy {
        val ok = store.restore(backup)
        _backups.value = store.backups()
        _messages.emit(if (ok) SettingsMessage.Restored else SettingsMessage.RestoreFailed)
    }

    fun export(uri: Uri) = busy {
        _messages.emit(if (host.writeText(uri, store.exportJson())) SettingsMessage.Exported else SettingsMessage.ExportFailed)
    }

    fun import(uri: Uri) = busy {
        val text = host.readText(uri)
        val result = text?.let { store.importJson(it) }
        _backups.value = store.backups()
        _messages.emit(if (result?.isSuccess == true) SettingsMessage.Imported else SettingsMessage.ImportFailed)
    }

    /** Back to Aura's defaults (a backup is kept); onboarding and the language choice are kept too. */
    fun resetAll() = busy {
        val general = store.state.value.general
        store.resetToDefaults()
        store.update { it.copy(general = it.general.copy(onboardingDone = general.onboardingDone, language = general.language)) }
        _backups.value = store.backups()
        _messages.emit(SettingsMessage.ResetDone)
    }

    private fun busy(block: suspend () -> Unit) {
        scope.launch {
            _busy.value = true
            try { block() } finally { _busy.value = false }
        }
    }

    // Onboarding -----------------------------------------------------------------------------

    fun finishOnboarding() = update { it.copy(general = it.general.copy(onboardingDone = true)) }

    companion object {
        const val PLACE_DEBOUNCE_MS = 400L

        /** A plausible API key: one token of printable characters (it is checked by the provider on first use). */
        fun looksLikeKey(key: String): Boolean = key.length in 20..400 && key.none { it.isWhitespace() || it.code < 33 || it.code > 126 }
    }
}

/** Case, accent and Arabic letter-form insensitive matching for search. */
object TextFold {
    private val marks = Regex("\\p{Mn}+")

    fun fold(text: String): String {
        val decomposed = java.text.Normalizer.normalize(text.lowercase(), java.text.Normalizer.Form.NFD)
        val sb = StringBuilder(decomposed.length)
        for (ch in marks.replace(decomposed, "")) {
            sb.append(
                when (ch) {
                    'أ', 'إ', 'آ', 'ٱ' -> 'ا'
                    'ة' -> 'ه'
                    'ى' -> 'ي'
                    'ؤ' -> 'و'
                    'ئ' -> 'ي'
                    'ـ' -> continue
                    else -> ch
                },
            )
        }
        return sb.toString()
    }

    /** Every word of [query] appears in [text]. */
    fun matches(query: String, text: String): Boolean {
        val hay = fold(text)
        return fold(query).split(' ').filter { it.isNotEmpty() }.all { hay.contains(it) }
    }
}
