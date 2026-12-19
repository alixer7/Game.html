package com.aura.app.tiles

import android.app.PendingIntent
import android.content.Intent
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.aura.app.auraGraph
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.system.AuraLinks
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.core.system.tools.ToolOutcome
import com.aura.core.widgets.toolIcon
import com.aura.core.widgets.toolLabelRes
import com.aura.launcher.R
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlin.math.roundToInt

/**
 * Aura's Quick Settings tiles. The main "Aura Tools" tile opens the tools panel over the current
 * app, or runs the one tool the user chose for it; the shortcut tiles each run a chosen tool.
 * Torch and Do Not Disturb switch in place and show their real state; everything else starts
 * from [ToolsPanelActivity], which collapses the shade and closes itself first when the tool acts
 * on the screen. Tiles only listen while the shade shows them: nothing runs in between.
 */
abstract class AuraTileService : TileService() {
    /** 0: "Aura Tools"; 1–3: the shortcut tiles. */
    protected abstract val slot: Int
    private var listening: Job? = null

    private fun tool(): QuickToolId? = auraGraph.config.current.quickTiles.toolFor(slot)

    override fun onStartListening() {
        super.onStartListening()
        val graph = auraGraph
        graph.tools.start()
        listening?.cancel()
        listening = graph.scope.launch {
            combine(graph.config.state, graph.tools.torchOn, graph.tools.dndOn, AuraAccessibilityService.connected, graph.edge.hosting) { _, _, _, _, _ -> }
                .collect { render() }
        }
    }

    override fun onStopListening() {
        listening?.cancel()
        listening = null
        // The torch and Do Not Disturb listeners are Aura's while it is on screen; otherwise they stop with the shade.
        if (!auraGraph.inForeground) auraGraph.tools.stop()
        super.onStopListening()
    }

    private fun render() {
        val tile = qsTile ?: return
        val graph = auraGraph
        val tool = tool()
        val sizePx = (24 * resources.displayMetrics.density).roundToInt()
        if (tool == null) {
            tile.label = getString(if (slot == 0) R.string.tile_tools else shortcutLabel())
            tile.subtitle = getString(if (slot == 0) R.string.tile_panel else R.string.tile_choose)
            tile.icon = TileIcons.icon(AuraIcons.Spark, sizePx)
            tile.state = Tile.STATE_INACTIVE
            tile.stateDescription = null
        } else {
            val name = getString(toolLabelRes(tool))
            val on = graph.tools.state(tool)
            val ready = graph.toolReady(tool)
            tile.label = if (slot == 0) getString(R.string.tile_tools) else name
            tile.subtitle = when {
                !ready && !fixable(tool) -> getString(R.string.tile_unavailable)
                !ready -> getString(R.string.tile_needs_setup)
                on != null -> getString(if (on) R.string.tile_on else R.string.tile_off).let { if (slot == 0) "$name · $it" else it }
                else -> if (slot == 0) name else getString(R.string.tile_tools)
            }
            tile.icon = TileIcons.icon(toolIcon(tool), sizePx)
            tile.state = when {
                !ready && !fixable(tool) -> Tile.STATE_UNAVAILABLE
                on == true -> Tile.STATE_ACTIVE
                else -> Tile.STATE_INACTIVE
            }
            tile.stateDescription = on?.let { getString(if (it) R.string.tile_on else R.string.tile_off) }
        }
        tile.updateTile()
    }

    /** A tool that is not ready yet but can be: a permission or service the user can turn on. */
    private fun fixable(tool: QuickToolId) = tool != QuickToolId.Flashlight && tool != QuickToolId.NfcPanel

    private fun shortcutLabel() = when (slot) {
        1 -> R.string.tile_shortcut_1
        2 -> R.string.tile_shortcut_2
        else -> R.string.tile_shortcut_3
    }

    override fun onClick() {
        super.onClick()
        val tool = tool()
        if (tool != null && kindOf(tool) == TileToolKind.Toggle && auraGraph.toolReady(tool)) {
            toggle(tool)
            return
        }
        // Anything that opens a window waits for the user to unlock first.
        if (isLocked) unlockAndRun { open(tool) } else open(tool)
    }

    private fun toggle(tool: QuickToolId) {
        val graph = auraGraph
        graph.scope.launch {
            when (graph.tools.run(tool)) {
                is ToolOutcome.NeedsCapability, is ToolOutcome.Unavailable -> if (isLocked) unlockAndRun { open(tool) } else open(tool)
                else -> render()
            }
        }
    }

    private fun open(tool: QuickToolId?) {
        if (tool == null && slot != 0) {
            collapseInto(AuraLinks.intent(this, AuraDestination.Settings, "tiles"), REQUEST_SETTINGS + slot)
            return
        }
        val graph = auraGraph
        graph.scope.launch {
            // Taken now, while the app is still the one in front: App info is about it, not about Aura.
            val front = runCatching { graph.tasks.currentApp() }.getOrNull()?.takeIf { it != packageName }
            val intent = Intent(this@AuraTileService, ToolsPanelActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TASK)
                .putExtra(ToolsPanelActivity.EXTRA_FRONT_APP, front)
                .apply { if (tool != null) putExtra(ToolsPanelActivity.EXTRA_RUN, tool.name) }
            collapseInto(intent, REQUEST_PANEL + slot)
        }
    }

    private fun collapseInto(intent: Intent, requestCode: Int) {
        val pending = PendingIntent.getActivity(this, requestCode, intent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val started = runCatching {
            if (Build.VERSION.SDK_INT >= 34) {
                startActivityAndCollapse(pending)
            } else {
                @Suppress("DEPRECATION")
                startActivityAndCollapse(intent)
            }
        }.isSuccess
        // Only if the shade could not take the request (its service restarting): send it directly.
        if (!started) runCatching { pending.send() }
    }

    private companion object {
        const val REQUEST_PANEL = 7_100
        const val REQUEST_SETTINGS = 7_200
    }
}

/** The "Aura Tools" tile. */
class AuraToolsTileService : AuraTileService() { override val slot = 0 }

class AuraShortcut1TileService : AuraTileService() { override val slot = 1 }

class AuraShortcut2TileService : AuraTileService() { override val slot = 2 }

class AuraShortcut3TileService : AuraTileService() { override val slot = 3 }
