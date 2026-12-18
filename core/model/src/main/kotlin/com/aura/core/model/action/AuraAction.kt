package com.aura.core.model.action

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

/** Top-level places in Aura that can be navigated to from anywhere (menus, widgets, Luma, tiles). */
enum class AuraDestination {
    Home, Library, Files, Comms, Settings,
    TaskManager, DesignStudio, Widgets, Wallpaper, QuickTools, Luma, Search,
    Notifications, Permissions, EdgePanelSettings, ThemeLibrary, Performance, Startup,
    Dialer, Contacts, Messages, AppManager, About, Weather, Calendar,
}

/** Utilities reachable from the context menu, Quick Settings tile, edge panel and Luma. */
enum class QuickToolId {
    Flashlight, LockScreen, Screenshot, Recents, SplitScreen, NotificationShade, QuickSettingsShade,
    InternetPanel, VolumePanel, NfcPanel, Timer, Notes, TaskManager, Luma, EdgePanel, DoNotDisturb,
    Brightness, AppInfo,
}

/**
 * Something the user can trigger from a configurable element. Sensitive operations (calls, messages,
 * deletions) are deliberately *not* representable here: they only exist as assistant actions that go
 * through explicit authorization.
 */
@Serializable
sealed interface AuraAction {
    @Serializable @SerialName("open_app")
    data class OpenApp(val packageName: String, val activity: String? = null, val userSerial: Long? = null) : AuraAction

    @Serializable @SerialName("navigate")
    data class Navigate(val destination: AuraDestination, val argument: String? = null) : AuraAction

    @Serializable @SerialName("shortcut")
    data class Shortcut(val packageName: String, val shortcutId: String) : AuraAction

    @Serializable @SerialName("url")
    data class OpenUrl(val url: String) : AuraAction

    /** Opens the dialer pre-filled; never places the call. */
    @Serializable @SerialName("dial")
    data class Dial(val number: String) : AuraAction

    @Serializable @SerialName("tool")
    data class Tool(val tool: QuickToolId) : AuraAction

    @Serializable @SerialName("ask_luma")
    data class AskLuma(val prompt: String = "") : AuraAction

    @Serializable @SerialName("context_menu")
    data object ContextMenu : AuraAction

    @Serializable @SerialName("expand")
    data object Expand : AuraAction

    @Serializable @SerialName("none")
    data object None : AuraAction
}
