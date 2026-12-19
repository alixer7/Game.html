package com.aura.app.shell

import android.content.Intent
import android.net.Uri
import com.aura.app.AuraGraph
import com.aura.launcher.R
import com.aura.core.design.nav.AuraNavigator
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.widgets.WidgetEnvironment

/**
 * Performs actions configured in themes, menus and widgets. Only harmless actions exist here:
 * opening apps, shortcuts, web links, the dialer (pre-filled, never calling) and Aura's own pages.
 */
class ShellNavigator(
    private val activity: android.app.Activity,
    private val graph: AuraGraph,
    private val shell: ShellState,
    private val env: WidgetEnvironment,
) : AuraNavigator {
    override fun navigate(destination: AuraDestination, argument: String?) = shell.navigate(destination, argument)

    override fun back(): Boolean = shell.back()

    override fun perform(action: AuraAction) {
        when (action) {
            is AuraAction.OpenApp -> {
                val candidates = graph.catalog.forPackage(action.packageName)
                val entry = candidates.firstOrNull { (action.activity == null || it.activity == action.activity) && (action.userSerial == null || it.userSerial == action.userSerial) }
                    ?: candidates.firstOrNull()
                if (entry != null) env.launch(entry, null) else shell.message = activity.getString(R.string.shell_app_missing)
            }
            is AuraAction.Navigate -> shell.navigate(action.destination, action.argument)
            is AuraAction.Shortcut -> {
                val shortcut = graph.catalog.forPackage(action.packageName).firstNotNullOfOrNull { e -> graph.catalog.shortcuts(e).firstOrNull { it.id == action.shortcutId } }
                if (shortcut == null || !graph.catalog.startShortcut(shortcut)) shell.message = activity.getString(R.string.shell_shortcut_missing)
            }
            is AuraAction.OpenUrl -> {
                val uri = runCatching { Uri.parse(action.url) }.getOrNull()
                if (uri?.scheme == "https" || uri?.scheme == "http") {
                    runCatching { activity.startActivity(Intent(Intent.ACTION_VIEW, uri)) }.onFailure { shell.message = activity.getString(R.string.shell_no_app) }
                }
            }
            is AuraAction.Dial -> env.dial(action.number)
            is AuraAction.Tool -> env.tool(action.tool)
            is AuraAction.AskLuma -> shell.navigate(AuraDestination.Luma, action.prompt.ifBlank { null })
            AuraAction.ContextMenu, AuraAction.Expand, AuraAction.None -> Unit
        }
    }
}
