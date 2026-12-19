package com.aura.app

import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.os.Looper
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.test.junit4.createEmptyComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.test.core.app.ActivityScenario
import androidx.test.core.app.ApplicationProvider
import com.aura.app.tiles.AuraShortcut2TileService
import com.aura.app.tiles.AuraToolsTileService
import com.aura.app.tiles.TileIcons
import com.aura.app.tiles.TileSettingsActivity
import com.aura.app.tiles.ToolsPanelActivity
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.system.AuraLinks
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Test
import org.junit.Rule
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertTrue

/**
 * The Quick Settings tiles and the tools panel with the real graph: what the manifest offers the
 * system, what each tile shows, where a tap leads, and what the panel says when a tool cannot run.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class QuickTilesTest {
    @get:Rule val compose = createEmptyComposeRule()
    private val context: Context get() = ApplicationProvider.getApplicationContext()

    private fun idle() = shadowOf(Looper.getMainLooper()).idle()

    private fun settle(ms: Long = 600) {
        repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }
    }

    @Test fun theManifestOffersFourTilesAndTheirLongPressPage() {
        val pm = context.packageManager
        val tiles = pm.queryIntentServices(Intent(TileService.ACTION_QS_TILE).setPackage(context.packageName), 0)
        assertEquals(4, tiles.size)
        assertTrue(tiles.all { it.serviceInfo.permission == android.Manifest.permission.BIND_QUICK_SETTINGS_TILE }, "only the system may bind the tiles")
        val prefs = pm.queryIntentActivities(Intent(TileService.ACTION_QS_TILE_PREFERENCES).setPackage(context.packageName), 0)
        assertEquals(TileSettingsActivity::class.java.name, prefs.single().activityInfo.name)
    }

    @Test fun tileIconsAreWhiteMasksOfAurasLineIcons() {
        val bitmap = TileIcons.render(AuraIcons.Flashlight, 72)
        val pixels = IntArray(72 * 72).also { bitmap.getPixels(it, 0, 72, 0, 0, 72, 72) }
        val drawn = pixels.filter { Color.alpha(it) > 200 }
        assertTrue(drawn.size in 200..2_000, "the outline is drawn, not filled: ${drawn.size} px")
        assertTrue(drawn.all { Color.red(it) > 240 && Color.green(it) > 240 && Color.blue(it) > 240 }, "white, for the system to tint")
    }

    @Test fun theMainTileShowsThePanelOrItsOwnToolsRealState() {
        val service = Robolectric.buildService(AuraToolsTileService::class.java).create().get()
        service.onStartListening(); idle()
        val tile = service.qsTile
        assertEquals("Aura Tools", tile.label)
        assertEquals("Tools panel", tile.subtitle)
        assertEquals(Tile.STATE_INACTIVE, tile.state)

        // This test phone has no flash: the tile says so instead of pretending to switch it.
        context.auraGraph.config.update { it.copy(quickTiles = it.quickTiles.copy(primaryAction = QuickToolId.Flashlight)) }
        idle()
        assertEquals(Tile.STATE_UNAVAILABLE, tile.state)
        assertEquals("Not on this phone", tile.subtitle)
        service.onStopListening()
    }

    @Test fun aShortcutTileHandsItsToolToThePanel() {
        context.auraGraph.config.update { it.copy(quickTiles = it.quickTiles.copy(slots = listOf(null, QuickToolId.TaskManager, null))) }
        idle()
        val service = Robolectric.buildService(AuraShortcut2TileService::class.java).create().get()
        service.onStartListening(); idle()
        assertEquals("Task Manager", service.qsTile.label)
        service.onClick()
        // The tile first asks which app is in front (off the main thread), then opens the panel.
        var started: Intent? = null
        repeat(60) {
            if (started == null) { Thread.sleep(25); idle(); started = shadowOf(context as android.app.Application).nextStartedActivity }
        }
        assertNotNull(started)
        assertEquals(ToolsPanelActivity::class.java.name, started!!.component?.className)
        assertEquals(QuickToolId.TaskManager.name, started!!.getStringExtra(ToolsPanelActivity.EXTRA_RUN))
        service.onStopListening()
    }

    @Test fun thePanelOpensAuraForInAppToolsAndCloses() {
        val controller = Robolectric.buildActivity(ToolsPanelActivity::class.java, ToolsPanelActivity.intent(context, QuickToolId.TaskManager)).setup()
        idle()
        val next = assertNotNull(shadowOf(controller.get()).nextStartedActivity)
        assertEquals(AuraDestination.TaskManager to null, AuraLinks.parse(next))
        assertTrue(controller.get().isFinishing)
    }

    @Test fun thePanelSaysWhatAToolNeedsInsteadOfFailing() {
        context.auraGraph.config.update {
            it.copy(quickTiles = it.quickTiles.copy(tools = listOf(QuickToolId.Flashlight, QuickToolId.TaskManager, QuickToolId.Screenshot, QuickToolId.LockScreen, QuickToolId.EdgePanel, QuickToolId.Luma)))
        }
        idle()
        ActivityScenario.launch<ToolsPanelActivity>(ToolsPanelActivity.intent(context)).use {
            compose.mainClock.autoAdvance = false
            settle(1200)
            compose.onNodeWithText("Aura Tools").assertExists()
            compose.onNodeWithText("Task Manager").assertExists()
            // The accessibility service is off here, so a screenshot cannot be taken: the panel says what to turn on.
            compose.onNodeWithText("Screenshot").performClick()
            settle(800)
            compose.onNodeWithText("Needs", substring = true).assertExists()
            compose.onNodeWithText("Set up").assertExists()
            compose.onRoot().captureRoboImage("build/outputs/roborazzi/tiles-panel-needs.png")
        }
    }
}
