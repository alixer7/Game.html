package com.aura.app.tiles

import com.aura.app.AuraGraph
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.QuickTilePrefs
import com.aura.core.system.edge.EdgePanelHosting

/** How a tool behaves when started from Quick Settings: it decides whether a window may be in front. */
internal enum class TileToolKind {
    /** Switches something in place (torch, Do Not Disturb): the tile itself does it. */
    Toggle,

    /** Acts on whatever is on screen (screenshot, lock, recents, split screen, the edge panel): Aura's panel goes first. */
    Screen,

    /** Opens a system screen over the current app. */
    System,

    /** Opens a page of Aura. */
    InApp,
}

internal fun kindOf(tool: QuickToolId): TileToolKind = when (tool) {
    QuickToolId.Flashlight, QuickToolId.DoNotDisturb -> TileToolKind.Toggle
    QuickToolId.LockScreen, QuickToolId.Screenshot, QuickToolId.Recents, QuickToolId.SplitScreen,
    QuickToolId.NotificationShade, QuickToolId.QuickSettingsShade, QuickToolId.EdgePanel, QuickToolId.VolumePanel,
    -> TileToolKind.Screen
    QuickToolId.InternetPanel, QuickToolId.NfcPanel, QuickToolId.Timer, QuickToolId.AppInfo -> TileToolKind.System
    QuickToolId.Notes, QuickToolId.Brightness, QuickToolId.TaskManager, QuickToolId.Luma -> TileToolKind.InApp
}

/** Tiles: 0 is "Aura Tools", 1–3 the shortcut tiles. */
internal const val TILE_COUNT = 4

/** The tool a tile runs; null means the tools panel (main tile) or an unassigned shortcut. */
internal fun QuickTilePrefs.toolFor(slot: Int): QuickToolId? = if (slot == 0) primaryAction else slots.getOrNull(slot - 1)

/** Whether [tool] can run right now; the edge panel only opens while something hosts it. */
internal fun AuraGraph.toolReady(tool: QuickToolId): Boolean = when (tool) {
    QuickToolId.EdgePanel -> edge.hosting.value.let { it == EdgePanelHosting.Accessibility || it == EdgePanelHosting.Overlay }
    else -> tools.ready(tool)
}
