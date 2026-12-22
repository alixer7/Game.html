package com.aura.core.model.config

import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.theme.AppLaunchStyle
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.ThemeSpec
import kotlinx.serialization.Serializable

/**
 * Root of Aura's persisted configuration. Every field has a default so that files written by older
 * versions decode cleanly; structural changes go through [ConfigMigrations].
 */
@Serializable
data class AuraConfig(
    val schemaVersion: Int = ConfigCodec.CURRENT_SCHEMA,
    val theme: ThemeSpec = BuiltInThemes.default(),
    val navigation: NavigationPrefs = NavigationPrefs(),
    val home: HomePrefs = HomePrefs(),
    val contextMenu: ContextMenuPrefs = ContextMenuPrefs(),
    val library: LibraryPrefs = LibraryPrefs(),
    val edgePanel: EdgePanelPrefs = EdgePanelPrefs(),
    val luma: LumaPrefs = LumaPrefs(),
    val performance: PerformancePrefs = PerformancePrefs(),
    val files: FilesPrefs = FilesPrefs(),
    val comms: CommsPrefs = CommsPrefs(),
    val taskManager: TaskManagerPrefs = TaskManagerPrefs(),
    val quickTiles: QuickTilePrefs = QuickTilePrefs(),
    val general: GeneralPrefs = GeneralPrefs(),
    val privileged: PrivilegedPrefs = PrivilegedPrefs(),
    val weather: WeatherPrefs = WeatherPrefs(),
)

enum class WeatherSource { Device, City }

/**
 * Weather is fetched from Open-Meteo only after the user agrees ([consented]); the request carries
 * only coordinates rounded to about 1 km (device location or the chosen city).
 */
@Serializable
data class WeatherPrefs(
    val consented: Boolean = false,
    val source: WeatherSource = WeatherSource.City,
    val city: String? = null,
    val latitude: Double? = null,
    val longitude: Double? = null,
    val metric: Boolean = true,
)

/** Optional elevated access. Shizuku is used when the user has set it up; root only when turned on here. */
@Serializable
data class PrivilegedPrefs(
    val useShizuku: Boolean = true,
    val useRoot: Boolean = false,
)

enum class LanguagePref(val tag: String?) { System(null), English("en"), Arabic("ar") }

@Serializable
data class GeneralPrefs(
    val language: LanguagePref = LanguagePref.System,
    val onboardingDone: Boolean = false,
    val haptics: Boolean = true,
    val use24h: Boolean? = null,
    val showStatusBar: Boolean = true,
    val lastSeenVersion: Int = 0,
    /** Changing theme keeps the user's widgets and apps and takes only the new theme's art and look. */
    val keepLayoutOnThemeChange: Boolean = true,
)

@Serializable
data class NavigationPrefs(
    val showLabels: Boolean = true,
    val haptics: Boolean = true,
    val emphasizeHome: Boolean = true,
)

@Serializable
data class HomePrefs(
    val lockLayout: Boolean = false,
    val showPageIndicator: Boolean = true,
    val pageIndex: Int = 0,
    val showSearchBar: Boolean = true,
)

@Serializable
data class MenuItemPrefs(
    val id: String,
    val action: AuraAction,
    val icon: String,
    val label: String? = null,
    val enabled: Boolean = true,
)

@Serializable
data class ContextMenuPrefs(
    val items: List<MenuItemPrefs> = defaultMenuItems(),
    val styleOverride: MenuStyle? = null,
    val speedOverride: Float? = null,
) {
    companion object {
        /** Argument of `Navigate(Home)` that opens the home screen in arrange mode. */
        const val ARRANGE = "arrange"

        fun defaultMenuItems() = listOf(
            MenuItemPrefs("task_manager", AuraAction.Navigate(AuraDestination.TaskManager), "pulse"),
            MenuItemPrefs("studio", AuraAction.Navigate(AuraDestination.DesignStudio), "palette"),
            MenuItemPrefs("widgets", AuraAction.Navigate(AuraDestination.Widgets), "widgets"),
            MenuItemPrefs("arrange", AuraAction.Navigate(AuraDestination.Home, ARRANGE), "drag"),
            MenuItemPrefs("wallpaper", AuraAction.Navigate(AuraDestination.Wallpaper), "image"),
            MenuItemPrefs("tools", AuraAction.Navigate(AuraDestination.QuickTools), "bolt"),
            MenuItemPrefs("luma", AuraAction.AskLuma(), "luma"),
            MenuItemPrefs("settings", AuraAction.Navigate(AuraDestination.Settings), "settings"),
            MenuItemPrefs("themes", AuraAction.Navigate(AuraDestination.ThemeLibrary), "layers", enabled = false),
        )
    }
}

enum class LibraryPresentation { Cards, List, Categories, Spaces, Compact }

enum class LibrarySort { Name, MostUsed, RecentlyUsed, RecentlyInstalled }

@Serializable
data class AppSpace(
    val id: String,
    val name: String,
    val icon: String = "spark",
    val accent: ColorRef = ColorRef.Primary,
    /** App keys (`package` or `package/activity`). */
    val apps: List<String> = emptyList(),
)

@Serializable
data class LibraryPrefs(
    val presentation: LibraryPresentation = LibraryPresentation.Cards,
    val sort: LibrarySort = LibrarySort.Name,
    val cardArt: CardArtStyle? = null,
    val columns: Int = 2,
    val showUsage: Boolean = true,
    val spaces: List<AppSpace> = listOf(
        AppSpace("work", "Work", "briefcase", ColorRef.parse("blue")),
        AppSpace("play", "Play", "spark", ColorRef.parse("rose")),
    ),
    val categoryOverrides: Map<String, String> = emptyMap(),
    val hidden: Set<String> = emptySet(),
    val labels: Map<String, String> = emptyMap(),
    val favorites: List<String> = emptyList(),
)

enum class EdgeSide { Left, Right }

enum class PanelAnimation { Slide, Fade, Elastic, Scale }

@Serializable
data class EdgePanelPrefs(
    val enabled: Boolean = true,
    val side: EdgeSide = EdgeSide.Right,
    /** Handle centre as a fraction of screen height. */
    val handleY: Float = 0.38f,
    val handleHeight: Float = 110f,
    val handleWidth: Float = 8f,
    val handleOpacity: Float = 0.75f,
    val panelWidth: Float = 92f,
    val panelOpacity: Float = 0.94f,
    val material: String = "edge",
    val pinned: List<String> = emptyList(),
    val showRecents: Boolean = true,
    val recentsCount: Int = 6,
    val showControls: Boolean = true,
    val animation: PanelAnimation = PanelAnimation.Elastic,
    val animationSpeed: Float = 1f,
    val launchStyle: AppLaunchStyle = AppLaunchStyle.Zoom,
    val launchSpeed: Float = 1f,
    val hideInFullscreen: Boolean = true,
    val autoCollapseMs: Long = 5000,
    /** Behind the open panel: blurred where Android supports window blur, dimmed, or left as is. */
    val backdrop: EdgeBackdrop = EdgeBackdrop.Blur,
)

enum class EdgeBackdrop { None, Dim, Blur }

enum class InterruptionLevel { Silent, Essential, Balanced, Proactive }

enum class SpeakingStyle { Calm, Cheerful, Concise, Playful }

enum class AppVisibility { Show, Minimized, Hidden }

/**
 * Who handles what Luma's built-in commands don't cover: nobody ([Local], built-in commands only),
 * a language model running on the phone ([OnDevice]), or Claude over the internet ([Claude]).
 */
enum class ProviderKind { Local, OnDevice, Claude }

enum class AssistantEffort { Low, Medium, High }

@Serializable
data class AiProviderPrefs(
    val kind: ProviderKind = ProviderKind.Local,
    /** True only after the user accepted the data-sharing explanation for the external provider. */
    val consentGiven: Boolean = false,
    val model: String = "claude-opus-5-5",
    val effort: AssistantEffort = AssistantEffort.Medium,
    val shareDeviceStatus: Boolean = true,
    val shareAppNames: Boolean = true,
    val shareNotifications: Boolean = false,
    val shareContactNames: Boolean = false,
    val shareFileNames: Boolean = false,
    /** What is on screen in other apps (for Luma working in them). */
    val shareScreen: Boolean = false,
    /** Text messages, call history and notification contents. */
    val shareMessages: Boolean = false,
    /** Calendar events and Luma's reminders. */
    val shareCalendar: Boolean = false,
    /** Luma's notes and lists. */
    val shareNotes: Boolean = false,
)

/** The language model Luma runs on the phone. */
@Serializable
data class LocalModelPrefs(
    /** File name of the chosen model in Aura's models folder; null until one is added. */
    val file: String? = null,
    /** Tokens the model keeps in mind at once: the conversation, the tools and what it read. */
    val contextTokens: Int = 4096,
    /** CPU threads; 0 picks from the phone's fast cores. */
    val threads: Int = 0,
    val temperature: Float = 0.2f,
    /** Load the model when Aura starts, so the first request is quick (uses memory). */
    val loadOnStart: Boolean = true,
    /** Most tool calls Luma makes for one request. */
    val maxSteps: Int = 16,
)

/** What Luma may do on its own when it works for the user. */
@Serializable
data class AgentPrefs(
    /** Read and operate other apps' screens through Aura's accessibility service. */
    val screenControl: Boolean = true,
    /** Ask before every tap in another app, not only before sending, paying or deleting. */
    val confirmEveryTap: Boolean = false,
    /** Apps Luma never reads or operates (package names). */
    val blockedApps: List<String> = emptyList(),
)

@Serializable
data class LumaPrefs(
    val enabled: Boolean = true,
    val floating: Boolean = false,
    val size: Float = 1f,
    val dockSide: EdgeSide = EdgeSide.Right,
    val positionY: Float = 0.62f,
    val opacity: Float = 1f,
    val interruption: InterruptionLevel = InterruptionLevel.Balanced,
    val voice: Boolean = true,
    val speechRate: Float = 1f,
    val speechPitch: Float = 1.08f,
    val speakNotifications: Boolean = false,
    val style: SpeakingStyle = SpeakingStyle.Cheerful,
    val appRules: Map<String, AppVisibility> = emptyMap(),
    val hideInFullscreen: Boolean = true,
    val hideInGames: Boolean = true,
    val proactiveMonitoring: Boolean = true,
    /** Minutes after midnight; null disables quiet hours. */
    val quietStart: Int? = 23 * 60,
    val quietEnd: Int? = 7 * 60,
    val batteryLowPercent: Int = 15,
    val temperatureWarnC: Float = 42f,
    val memoryWarnPercent: Int = 92,
    val storageWarnPercent: Int = 95,
    val eyeTracking: Boolean = true,
    val idleSleepMinutes: Int = 3,
    val animationQuality: Float = 1f,
    val provider: AiProviderPrefs = AiProviderPrefs(),
    val localModel: LocalModelPrefs = LocalModelPrefs(),
    val agent: AgentPrefs = AgentPrefs(),
)

enum class PerformanceProfile { Economy, Balanced, Ultra }

@Serializable
data class PerformancePrefs(
    val profile: PerformanceProfile = PerformanceProfile.Balanced,
    val thermalAware: Boolean = true,
    val blurOverride: Boolean? = null,
    val shaderOverride: Boolean? = null,
    val parallaxOverride: Boolean? = null,
    val showFrameStats: Boolean = false,
)

enum class FileViewMode { List, Grid, Gallery, Columns }

enum class FileSort { Name, Size, Modified, Type }

@Serializable
data class FilesPrefs(
    val view: FileViewMode = FileViewMode.List,
    val sort: FileSort = FileSort.Name,
    val ascending: Boolean = true,
    val foldersFirst: Boolean = true,
    val showHidden: Boolean = false,
    val favorites: List<String> = emptyList(),
    val confirmDelete: Boolean = true,
    val useTrash: Boolean = true,
)

enum class CommsTab { Calls, Messages, Contacts, Favorites }

@Serializable
data class CommsPrefs(
    val defaultTab: CommsTab = CommsTab.Calls,
    val showPhotos: Boolean = true,
    val groupCallLog: Boolean = true,
    val deliveryReports: Boolean = false,
    val dtmfTones: Boolean = true,
)

enum class TaskManagerTab { Processes, Performance, History, Startup, Services, Alerts }

@Serializable
data class TaskManagerPrefs(
    val sampleIntervalMs: Long = 1000,
    val historyRetentionHours: Int = 24,
    val backgroundSampling: Boolean = false,
    val alertsEnabled: Boolean = true,
    val cpuAlertPercent: Int = 90,
    val memoryAlertPercent: Int = 92,
    val temperatureAlertC: Float = 44f,
    val defaultTab: TaskManagerTab = TaskManagerTab.Processes,
)

@Serializable
data class QuickTilePrefs(
    /** What tapping the main "Aura Tools" tile does: null = open the tools panel. */
    val primaryAction: QuickToolId? = null,
    val tools: List<QuickToolId> = listOf(
        QuickToolId.Flashlight, QuickToolId.TaskManager, QuickToolId.Luma, QuickToolId.EdgePanel,
        QuickToolId.Screenshot, QuickToolId.LockScreen, QuickToolId.InternetPanel, QuickToolId.Notes,
    ),
    /**
     * The tools of the three "Aura shortcut" tiles, in tile order; null leaves a tile unassigned
     * (tapping it opens the tile settings).
     */
    val slots: List<QuickToolId?> = listOf(QuickToolId.EdgePanel, QuickToolId.TaskManager, QuickToolId.Luma),
    /** The quick note kept by the Notes tool (plain text, on this device only). */
    val quickNote: String = "",
)
