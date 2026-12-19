package com.aura.feature.home

import com.aura.core.data.ConfigStore
import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ContextMenuPrefs
import com.aura.core.model.scene.Frame
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class HomeControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    private val ph = 1.8f

    @After fun tearDown() = scope.cancel()

    private fun widget(id: String, type: WidgetType, frame: Frame) = LayerSpec(
        id = id, name = id, kind = LayerKind.Widget, frame = frame, depth = 20f, material = "widget",
        content = LayerContent.Widget(WidgetSpec(type)),
    )

    private fun controller(vararg pages: PageSpec): HomeController {
        val base = requireNotNull(BuiltInThemes.byId("aura.pearl"))
        val store = ConfigStore(tmp.root, scope, defaults = { AuraConfig(theme = base.copy(scene = SceneSpec(pages.toList()))) })
        var n = 0
        return HomeController(store, null) { "t${n++}" }
    }

    private fun page(id: String, vararg layers: LayerSpec) = PageSpec(
        id = id, name = id,
        layers = listOf(LayerSpec(id = "$id-bg", name = "bg", kind = LayerKind.Background, frame = Frame.FullPage, depth = 0f, content = LayerContent.Solid(ColorRef.of(ColorRole.Background)))) + layers,
    )

    @Test fun addedWidgetsLandWhereNothingElseIs() {
        val c = controller(page("p", widget("clock", WidgetType.Clock, Frame(0.06f, 0.06f, 0.88f, 0.4f))))
        val id = c.addWidget("p", WidgetType.Battery, ph)
        val added = assertNotNull(c.page("p")?.layer(id))
        val r = added.frame.toRect(ph)
        assertTrue(r.top >= 0.46f - 1e-4f, "placed at ${added.frame}, overlapping the clock")
        assertEquals(AuraAction.Expand, added.interaction.tap)
        assertEquals(AuraAction.ContextMenu, added.interaction.longPress)
        // Background layers never count as taken.
        val second = c.addWidget("p", WidgetType.Notes, ph)
        val r2 = assertNotNull(c.page("p")?.layer(second)).frame.toRect(ph)
        assertTrue(r2.bottom <= r.top + 1e-4f || r2.top >= r.bottom - 1e-4f || r2.left >= r.right - 1e-4f || r2.right <= r.left + 1e-4f)
    }

    @Test fun movesKeepAQuarterOfTheLayerOnThePage() {
        val c = controller(page("p", widget("w", WidgetType.Battery, Frame(0.1f, 0.2f, 0.4f, 0.3f))))
        c.moveLayer("p", "w", 5f, 9f, ph)
        val f = assertNotNull(c.page("p")?.layer("w")).frame
        val r = f.toRect(ph)
        assertEquals(1f - 0.4f * 0.25f, r.left, 1e-4f)
        assertEquals(ph - 0.3f * 0.25f, r.top, 1e-4f)
        c.moveLayer("p", "w", -0.8f, -9f, ph)
        val back = assertNotNull(c.page("p")?.layer("w")).frame.toRect(ph)
        assertEquals(0.1f, back.left, 1e-4f)
        assertEquals(-0.3f * 0.75f, back.top, 1e-4f)
    }

    @Test fun resizingKeepsTheTopStartCornerAndProportions() {
        val c = controller(page("p", widget("w", WidgetType.Battery, Frame(0.1f, 0.2f, 0.4f, 0.3f))))
        c.resizeLayer("p", "w", 1.5f, ph)
        val r = assertNotNull(c.page("p")?.layer("w")).frame.toRect(ph)
        assertEquals(0.1f, r.left, 1e-4f); assertEquals(0.2f, r.top, 1e-4f)
        assertEquals(0.6f, r.width, 1e-4f); assertEquals(0.45f, r.height, 1e-4f)
        // Right-to-left pages whose layers are not mirrored keep the right edge instead.
        c.resizeLayer("p", "w", 0.5f, ph, keepRight = true)
        val r2 = assertNotNull(c.page("p")?.layer("w")).frame.toRect(ph)
        assertEquals(0.7f, r2.right, 1e-4f); assertEquals(0.3f, r2.width, 1e-4f)
        // Never wider than the page.
        c.resizeLayer("p", "w", 10f, ph)
        val r3 = assertNotNull(c.page("p")?.layer("w")).frame.toRect(ph)
        assertEquals(1f, r3.width, 1e-4f); assertEquals(0f, r3.left, 1e-4f)
    }

    @Test fun layersMoveBetweenPagesIntoFreeSpace() {
        val c = controller(
            page("a", widget("w", WidgetType.Battery, Frame(0.1f, 0.2f, 0.4f, 0.3f))),
            page("b", widget("big", WidgetType.Clock, Frame(0.06f, 0.06f, 0.88f, 0.5f))),
        )
        c.moveToPage("a", "w", "b", ph)
        assertNull(c.page("a")?.layer("w"))
        val moved = assertNotNull(c.page("b")?.layer("w")).frame.toRect(ph)
        assertTrue(moved.top >= 0.56f - 1e-4f)
        assertEquals(0.4f, moved.width, 1e-4f)
    }

    @Test fun removingAndRestackingEditTheThemeRevision() {
        val c = controller(page("p", widget("w1", WidgetType.Battery, Frame(0.1f, 0.2f, 0.4f, 0.3f)), widget("w2", WidgetType.Notes, Frame(0.5f, 0.2f, 0.4f, 0.3f))))
        val rev = c.config.value.theme.revision
        c.bringToFront("p", "w1")
        val p = assertNotNull(c.page("p"))
        assertTrue(assertNotNull(p.layer("w1")).depth > assertNotNull(p.layer("w2")).depth)
        c.sendToBack("p", "w1")
        val p2 = assertNotNull(c.page("p"))
        assertTrue(assertNotNull(p2.layer("w1")).depth < assertNotNull(p2.layer("w2")).depth)
        assertTrue(assertNotNull(p2.layer("w1")).depth > assertNotNull(p2.layer("p-bg")).depth, "a widget is never sent behind the background")
        c.removeLayer("p", "w2")
        assertNull(c.page("p")?.layer("w2"))
        assertEquals(rev + 3, c.config.value.theme.revision)
    }

    @Test fun widgetOptionsAreSavedWhereverTheWidgetIs() {
        val c = controller(page("a"), page("b", widget("note", WidgetType.Notes, Frame(0.1f, 0.2f, 0.4f, 0.3f))))
        c.updateWidgetOptions("note", mapOf("text" to "milk"))
        val w = (assertNotNull(c.page("b")?.layer("note")).content as LayerContent.Widget).widget
        assertEquals("milk", w.options["text"])
    }

    @Test fun liveLayersGetTheirActionsOnLongPress() {
        val p = page("p", widget("w", WidgetType.Battery, Frame(0.1f, 0.2f, 0.4f, 0.3f))).withHomeInteractions()
        assertEquals(AuraAction.ContextMenu, p.layer("w")?.interaction?.longPress)
        assertNull(p.layer("p-bg")?.interaction?.longPress)
    }

    @Test fun theDefaultMenuCanOpenArrangeMode() {
        val item = ContextMenuPrefs.defaultMenuItems().single { it.id == "arrange" }
        assertEquals(AuraAction.Navigate(AuraDestination.Home, ContextMenuPrefs.ARRANGE), item.action)
    }
}
