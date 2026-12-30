package com.aura.app.shell

import androidx.compose.runtime.Stable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.ContextMenuPrefs
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability

/** A full-screen page shown above the tabs (Task Manager, Search, Design Studio…). */
/** A page above the tabs; [serial] changes whenever an argument is delivered to it again. */
data class ShellEntry(val destination: AuraDestination, val argument: String?, val id: Long, val serial: Long = 0)

/**
 * An explanation shown before Aura sends the user to a system screen to grant [capability]. With
 * [restrictedHint] Android may keep the switch closed until it is opened on [appInfo]'s page.
 */
data class Explanation(val capability: Capability, val restrictedHint: Boolean, val appInfo: () -> Unit, val proceed: () -> Unit)

/**
 * Where the launcher is: the selected tab of the five-destination bar, the pages stacked above
 * it, and the one-shot signals the home screen reacts to. Back closes pages first, then returns to
 * Home; at Home it does nothing (a launcher never finishes on Back).
 */
@Stable
class ShellState(initialTab: AuraDestination = AuraDestination.Home) {
    var tab by mutableStateOf(initialTab)
        private set
    /** Argument passed with the last navigation to each tab (a Comms sub-page, a Settings section…). */
    var tabArgument by mutableStateOf<String?>(null)
        private set
    /** Changes on every navigation to a tab, so the same argument can be delivered twice. */
    var tabArgumentSerial by mutableStateOf(0L)
        private set
    val stack = mutableStateListOf<ShellEntry>()
    var homeSignal by mutableIntStateOf(0)
        private set
    var arrangeSignal by mutableIntStateOf(0)
        private set
    var pickerSignal by mutableIntStateOf(0)
        private set
    var appActions by mutableStateOf<AppEntry?>(null)
    var explanation by mutableStateOf<Explanation?>(null)
    /** A short status line shown above the navigation bar ("Added to home", "No flashlight"). */
    var message by mutableStateOf<String?>(null)
    private var nextId = 1L

    val top: ShellEntry? get() = stack.lastOrNull()

    fun navigate(destination: AuraDestination, argument: String? = null) {
        appActions = null
        when (destination) {
            AuraDestination.Home -> {
                stack.clear(); tab = AuraDestination.Home; tabArgument = argument
                if (argument == ContextMenuPrefs.ARRANGE) arrangeSignal++
            }
            AuraDestination.Widgets -> { stack.clear(); tab = AuraDestination.Home; pickerSignal++ }
            AuraDestination.Library, AuraDestination.Files, AuraDestination.Comms, AuraDestination.Settings -> showTab(destination, argument)
            AuraDestination.Dialer -> showTab(AuraDestination.Comms, joined("dialer", argument))
            AuraDestination.Contacts -> showTab(AuraDestination.Comms, joined("contacts", argument))
            AuraDestination.Messages -> showTab(AuraDestination.Comms, joined("messages", argument))
            AuraDestination.Permissions -> showTab(AuraDestination.Settings, joined("permissions", argument))
            AuraDestination.AppManager -> showTab(AuraDestination.Settings, joined("apps", argument))
            AuraDestination.About -> showTab(AuraDestination.Settings, "about")
            AuraDestination.Weather -> showTab(AuraDestination.Settings, "weather")
            AuraDestination.EdgePanelSettings -> showTab(AuraDestination.Settings, joined("edge", argument))
            AuraDestination.Performance -> push(AuraDestination.TaskManager, joined("performance", argument))
            AuraDestination.Startup -> push(AuraDestination.TaskManager, "startup")
            AuraDestination.ThemeLibrary -> push(AuraDestination.DesignStudio, joined("themes", argument))
            AuraDestination.Wallpaper -> push(AuraDestination.DesignStudio, joined("wallpaper", argument))
            else -> push(destination, argument)
        }
    }

    private fun joined(section: String, argument: String?) = if (argument.isNullOrBlank()) section else "$section:$argument"

    private fun showTab(destination: AuraDestination, argument: String?) {
        stack.clear()
        tab = destination
        tabArgument = argument
        tabArgumentSerial++
    }

    private fun push(destination: AuraDestination, argument: String?) {
        // Re-opening the page on top only updates its argument (no duplicate pages).
        val top = stack.lastOrNull()
        if (top != null && top.destination == destination) stack[stack.lastIndex] = top.copy(argument = argument, serial = top.serial + 1)
        else stack += ShellEntry(destination, argument, nextId++)
    }

    fun selectTab(destination: AuraDestination) {
        appActions = null
        if (stack.isEmpty() && tab == destination && destination == AuraDestination.Home) { homeSignal++; return }
        showTab(destination, null)
    }

    /** Returns false when there is nothing to go back to (the launcher stays on Home). */
    fun back(): Boolean = when {
        explanation != null -> { explanation = null; true }
        appActions != null -> { appActions = null; true }
        stack.isNotEmpty() -> { stack.removeAt(stack.lastIndex); true }
        tab != AuraDestination.Home -> { showTab(AuraDestination.Home, null); true }
        else -> false
    }

    /** The Home button was pressed while Aura was in front. */
    fun pressHome() {
        explanation = null
        appActions = null
        val wasHome = stack.isEmpty() && tab == AuraDestination.Home
        stack.clear()
        tab = AuraDestination.Home
        tabArgument = null
        if (wasHome) homeSignal++
    }

    companion object {
        val Tabs = listOf(AuraDestination.Library, AuraDestination.Files, AuraDestination.Home, AuraDestination.Comms, AuraDestination.Settings)
    }
}
