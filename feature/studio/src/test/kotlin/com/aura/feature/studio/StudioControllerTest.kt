package com.aura.feature.studio

import android.net.Uri
import androidx.compose.ui.unit.IntSize
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.scene.SceneSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.ThemeSpec
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runTest
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class StudioControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private var scope: CoroutineScope? = null
    @After fun tearDown() { scope?.cancel() }

    private lateinit var host: FakeStudioHost
    private lateinit var store: ConfigStore
    private lateinit var library: ThemeLibrary
    private lateinit var storage: StudioStorage
    private var now = 1_766_000_000_000L

    private fun widget(id: String, type: WidgetType, x: Float, y: Float, w: Float, h: Float, depth: Float) = LayerSpec(
        id = id, name = type.name, kind = LayerKind.Widget, frame = Frame(x, y, w, h), depth = depth,
        content = LayerContent.Widget(WidgetSpec(type)),
    )

    /** Aurora's look with a small, known composition. */
    private fun testTheme(): ThemeSpec = BuiltInThemes.aurora().copy(
        scene = SceneSpec(
            listOf(
                PageSpec(
                    "p1", "One", listOf(
                        LayerSpec("bg-1", "Background", LayerKind.Background, depth = -100f, content = LayerContent.Gradient(GradientSpec.linear(90f, ColorRef.Primary, ColorRef.Secondary))),
                        LayerSpec("light-1", "Light", LayerKind.Light, Frame(0.1f, 0.2f, 0.5f, 0.4f), depth = -5f, content = LayerContent.Light(ColorRef.Primary)),
                        widget("w-a", WidgetType.Clock, 0.06f, 0.1f, 0.4f, 0.2f, 1f),
                        widget("w-b", WidgetType.Battery, 0.5f, 0.1f, 0.4f, 0.2f, 2f),
                        widget("w-c", WidgetType.Media, 0.06f, 0.5f, 0.88f, 0.3f, 3f),
                    ),
                ),
                PageSpec("p2", "Two", listOf(widget("w-d", WidgetType.Notes, 0.06f, 0.1f, 0.42f, 0.42f, 1f))),
            ),
        ),
    )

    private fun TestScope.controller(theme: ThemeSpec = testTheme(), checkpointEveryMs: Long = 3 * 60_000L): StudioController {
        host = FakeStudioHost()
        val dispatcher = StandardTestDispatcher(testScheduler)
        val s = CoroutineScope(SupervisorJob() + dispatcher).also { scope = it }
        store = ConfigStore(tmp.newFolder("config"), s, io = dispatcher, clock = { now }, defaults = { AuraConfig(theme = theme) })
        library = ThemeLibrary(tmp.newFolder("themes"), io = dispatcher, clock = { now })
        storage = StudioStorage(tmp.newFolder("studio"), io = dispatcher, clock = { now })
        var n = 0
        return StudioController(
            store, library, storage, host, s,
            clock = { now += 16; now }, newId = { "n${n++}" }, checkpointEveryMs = checkpointEveryMs,
        ).also { it.metrics = CanvasMetrics(IntSize(1000, 2200)) }
    }

    private fun TestScope.messages(c: StudioController): MutableList<StudioMessage> {
        val list = mutableListOf<StudioMessage>()
        scope!!.launch { c.messages.collect { list += it } }
        testScheduler.runCurrent()
        return list
    }

    private fun StudioController.layer(id: String) = currentPage().layer(id)!!

    @Test fun editsAreUndoableAndReachTheLiveConfiguration() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        val glow = c.draft.value.lighting.glow
        c.editTheme("Glow", "lighting.glow") { it.copy(lighting = it.lighting.copy(glow = 0.2f)) }
        c.editTheme("Glow", "lighting.glow") { it.copy(lighting = it.lighting.copy(glow = 0.3f)) }
        assertEquals(1, c.historyState.value.steps, "slider steps merge")
        assertEquals("Glow", c.historyState.value.undoLabel)
        advanceUntilIdle()
        assertEquals(0.3f, store.current.theme.lighting.glow)

        c.undo(); advanceUntilIdle()
        assertEquals(glow, c.draft.value.lighting.glow)
        assertEquals(glow, store.current.theme.lighting.glow)
        assertTrue(c.historyState.value.canRedo)
        c.redo(); advanceUntilIdle()
        assertEquals(0.3f, store.current.theme.lighting.glow)
    }

    @Test fun aDragIsOneUndoStepAndSnapsToTheCentreLine() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.select("w-a")
        c.beginMove()
        // Clock spans 60..460 px; moving it 232 px puts its centre 8 px from the page centre.
        c.dragMove(100f, 0f)
        c.dragMove(200f, 0f)
        now += 5_000 // a pause in the middle of the drag still merges
        c.dragMove(232f, 0f)
        assertEquals(0.30f, c.layer("w-a").frame.x, 1e-3f)
        assertTrue(c.guides.value.any { it.vertical && kotlin.math.abs(it.position - 0.5f) < 1e-4f })
        c.endGesture()
        assertTrue(c.guides.value.isEmpty())
        assertEquals(1, c.historyState.value.steps)

        c.beginMove()
        c.dragMove(10f, 33f, snap = false)
        c.endGesture()
        assertEquals(0.31f, c.layer("w-a").frame.x, 1e-3f)
        assertEquals(0.133f, c.layer("w-a").frame.y, 1e-3f)
        assertEquals(2, c.historyState.value.steps)

        c.undo(); c.undo()
        assertEquals(0.06f, c.layer("w-a").frame.x, 1e-4f)
    }

    @Test fun resizeAndRotateSnapAndRespectLocks() = runTest {
        val c = controller()
        val events = messages(c)
        c.open(); advanceUntilIdle()
        c.beginResize("w-a")
        c.dragResize(SceneOps.Handle.End, 50f, 0f)
        c.dragResize(SceneOps.Handle.End, 100f, 0f)
        c.endGesture()
        assertEquals(0.5f, c.layer("w-a").frame.width, 1e-4f)
        assertEquals(1, c.historyState.value.steps)

        c.beginRotate("w-a")
        c.dragRotate("w-a", 44f)
        assertEquals(45f, c.layer("w-a").rotation)
        c.dragRotate("w-a", 37f)
        assertEquals(37f, c.layer("w-a").rotation)
        c.endGesture()

        c.setLocked("w-b", true)
        c.select("w-b")
        c.beginMove()
        c.dragMove(300f, 300f)
        c.endGesture()
        c.beginResize("w-b")
        c.dragResize(SceneOps.Handle.BottomEnd, 200f, 200f)
        c.endGesture()
        assertEquals(Frame(0.5f, 0.1f, 0.4f, 0.2f), c.layer("w-b").frame)
        advanceUntilIdle()
        assertTrue(events.count { it == StudioMessage.Locked } >= 2)
    }

    @Test fun groupsMoveTogetherAndCanBeTakenApart() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.select("w-a"); c.select("w-b", additive = true)
        c.groupSelection()
        val group = c.selection.value.single()
        assertEquals(LayerKind.Group, c.layer(group).kind)
        assertEquals("w-a", c.currentPage().layers.first { it.groupId == group }.id)

        c.beginMove()
        c.dragMove(0f, 300f, snap = false)
        c.endGesture()
        assertEquals(0.4f, c.layer("w-a").frame.y, 1e-4f)
        assertEquals(0.4f, c.layer("w-b").frame.y, 1e-4f)
        assertEquals(0.4f, c.layer(group).frame.y, 1e-4f)

        // Tapping a member selects its group first, then the member itself.
        c.select(null)
        c.tapCanvas(200f, 480f)
        assertEquals(setOf(group), c.selection.value)
        c.tapCanvas(200f, 480f)
        assertEquals(setOf("w-a"), c.selection.value)

        c.select(group)
        c.ungroupSelection()
        assertEquals(setOf("w-a", "w-b"), c.selection.value)
        assertNull(c.currentPage().layer(group))
        assertTrue(c.currentPage().layers.none { it.groupId != null })
    }

    @Test fun layerCommandsDuplicateCopyPasteArrangeAndMoveBetweenPages() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.select("w-a")
        c.duplicateSelection()
        val copy = c.selection.value.single()
        assertNotEquals("w-a", copy)
        assertEquals(0.1f, c.layer(copy).frame.x, 1e-4f)
        assertEquals("Clock copy", c.layer(copy).name)

        c.arrange(StudioController.Arrange.Back)
        assertEquals(copy, c.currentPage().drawOrder().first().id)
        c.arrange(StudioController.Arrange.Front)
        assertEquals(copy, c.currentPage().drawOrder().last().id)

        c.copySelection()
        c.selectPage("p2")
        c.paste()
        val pasted = c.selection.value.single()
        assertEquals(WidgetType.Clock, ((c.layer(pasted).content as LayerContent.Widget).widget.type))

        c.selectPage("p1")
        c.select(copy)
        c.moveSelectionToPage("p2")
        assertNull(c.currentPage().layer(copy))
        assertNotNull(c.draft.value.scene.pages[1].layer(copy))

        c.select("w-c")
        c.deleteSelection()
        assertNull(c.currentPage().layer("w-c"))
        c.undo()
        assertNotNull(c.currentPage().layer("w-c"))
    }

    @Test fun alignmentAndDistributionWorkOnTheSelection() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.select("w-a"); c.select("w-c", additive = true)
        c.align(SceneOps.Align.End)
        assertEquals(0.94f, c.layer("w-a").frame.let { it.x + it.width }, 1e-4f)
        c.select("w-b")
        c.align(SceneOps.Align.CenterHorizontal)
        assertEquals(0.3f, c.layer("w-b").frame.x, 1e-4f)

        c.select("w-a"); c.select("w-b", additive = true); c.select("w-c", additive = true)
        c.distribute(horizontal = false)
        val tops = listOf("w-a", "w-b", "w-c").map { c.layer(it).frame.y }.sorted()
        assertEquals(0.1f, tops.first(), 1e-4f)
    }

    @Test fun pagesCanBeAddedDuplicatedReorderedAndDeleted() = runTest {
        val c = controller()
        val events = messages(c)
        c.open(); advanceUntilIdle()
        c.addPage(name = "Three")
        val added = c.pageId.value
        assertEquals(listOf("p1", added, "p2"), c.draft.value.scene.pages.map { it.id })
        // A new page keeps the background of the page it was added after.
        assertEquals(LayerKind.Background, c.currentPage().layers.single().kind)

        c.duplicatePage("p1")
        assertEquals(4, c.draft.value.scene.pages.size)
        assertEquals("One copy", c.currentPage().name)
        assertEquals(5, c.currentPage().layers.size)
        assertTrue(c.currentPage().layers.map { it.id }.intersect(c.draft.value.scene.pages[0].layers.map { it.id }.toSet()).isEmpty())

        c.movePage("p2", 0)
        assertEquals("p2", c.draft.value.scene.pages[0].id)
        assertEquals("p1", c.draft.value.scene.pages[c.draft.value.scene.homePage].id, "home stays on its page")
        c.setHomePage("p2")
        assertEquals(0, c.draft.value.scene.homePage)

        c.renamePage("p2", "  Second  ")
        assertEquals("Second", c.draft.value.scene.pages[0].name)

        val copyId = c.draft.value.scene.pages.first { it.name == "One copy" }.id
        listOf(added, copyId, "p1").forEach { c.deletePage(it) }
        assertEquals(listOf("p2"), c.draft.value.scene.pages.map { it.id })
        c.deletePage("p2")
        assertEquals(1, c.draft.value.scene.pages.size)
        advanceUntilIdle()
        assertTrue(StudioMessage.LastPage in events)
    }

    @Test fun addingElementsPlacesThemInFreeSpaceAndSelectsThem() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.addWidget(WidgetType.Weather)
        val id = c.selection.value.single()
        val frame = c.layer(id).frame
        val taken = listOf("w-a", "w-b", "w-c").map { c.layer(it).frame.toRect(2.2f) }
        val r = frame.toRect(2.2f)
        assertTrue(taken.none { it.left < r.right && r.left < it.right && it.top < r.bottom && r.top < it.bottom }, "placed in free space: $frame")
        assertTrue(c.layer(id).depth > 3f)

        c.addElement(NewElement.Light)
        val light = c.layer(c.selection.value.single())
        assertEquals(LayerKind.Light, light.kind)
        assertTrue(light.depth < 1f, "decoration stays under widgets")

        c.addImage(Uri.parse("content://media/picked/1"), background = true)
        advanceUntilIdle()
        val image = c.layer(c.selection.value.single())
        assertEquals(host.imageResult, (image.content as LayerContent.Image).uri)
        assertTrue(image.frame.coversPage)
        assertEquals(image.id, c.currentPage().drawOrder().first().id)

        host.imageResult = null
        val events = messages(c)
        c.addImage(Uri.parse("content://media/picked/2"), background = false)
        advanceUntilIdle()
        assertTrue(StudioMessage.ImageFailed in events)
    }

    @Test fun templatesAreSavedReusedAndBuiltInPagesBecomePages() = runTest {
        val c = controller()
        val events = messages(c)
        c.open(); advanceUntilIdle()
        c.select("w-a"); c.select("w-b", additive = true)
        c.saveSelectionAsTemplate("Top pair")
        advanceUntilIdle()
        val template = c.userTemplates.value.single()
        assertEquals("Top pair", template.name)
        assertEquals(listOf(0f, 0.44f), template.layers.map { it.frame.x }.map { (it * 100).toInt() / 100f })
        assertTrue(template.layers.all { it.frame.y == 0f })
        assertTrue(StudioMessage.TemplateSaved("Top pair") in events)
        assertEquals(template, TemplateCodec.decode(TemplateCodec.encode(template)).getOrThrow())

        c.selectPage("p2")
        c.insertTemplate(template)
        val inserted = c.selection.value
        assertEquals(2, inserted.size)
        assertTrue(inserted.none { it == "w-a" || it == "w-b" })
        assertEquals(3, c.currentPage().layers.size)

        val pageTemplate = c.builtInTemplates.first { it.kind == TemplateKind.Page }
        c.insertTemplate(pageTemplate)
        assertEquals(3, c.draft.value.scene.pages.size)
        assertEquals(pageTemplate.layers.size, c.currentPage().layers.size)

        val other = c.builtInTemplates.first { it.kind == TemplateKind.Page && it != pageTemplate }
        c.applyPageTemplate(other)
        assertEquals(pageTemplate.name, c.currentPage().name, "the page keeps its name")
        assertEquals(other.layers.size, c.currentPage().layers.size)
        advanceUntilIdle()
        assertTrue(storage.checkpoints.value.any { it.reason == CheckpointReason.BeforeApply }, "the replaced page can be recovered")

        c.deleteTemplate(template.id); advanceUntilIdle()
        assertTrue(c.userTemplates.value.isEmpty())
        // Element templates built into the Studio insert cleanly too.
        c.builtInTemplates.filter { it.kind == TemplateKind.Element }.forEach { c.insertTemplate(it) }
        assertEquals(c.currentPage().layers.size, c.currentPage().layers.map { it.id }.toSet().size)
    }

    @Test fun checkpointsAreKeptAndRestorable() = runTest {
        val c = controller(checkpointEveryMs = 0)
        val events = messages(c)
        c.open(); advanceUntilIdle()
        val start = c.checkpoints.value.single()
        assertEquals(CheckpointReason.SessionStart, start.reason)

        // Reopening without changes does not add a checkpoint.
        c.close(); c.open(); advanceUntilIdle()
        assertEquals(1, c.checkpoints.value.size)

        c.editTheme("Glow") { it.copy(lighting = it.lighting.copy(glow = 0.05f)) }
        advanceUntilIdle()
        assertEquals(CheckpointReason.Autosave, c.checkpoints.value.first().reason)

        c.restoreCheckpoint(start); advanceUntilIdle()
        assertEquals(testTheme().lighting, c.draft.value.lighting)
        assertTrue(StudioMessage.Restored in events)
        // The state before the restore is kept (here it already was: the newest autosave holds it).
        assertTrue(c.checkpoints.value.any { c.loadCheckpoint(it)?.lighting?.glow == 0.05f })
        c.undo()
        assertEquals(0.05f, c.draft.value.lighting.glow)

        c.revertToSessionStart()
        assertEquals(testTheme().scene, c.draft.value.scene)
        assertEquals(testTheme().lighting, c.draft.value.lighting)
    }

    @Test fun libraryThemesApplyAsUndoableStepsAndSavingAdoptsTheSavedEntry() = runTest {
        val c = controller()
        val events = messages(c)
        c.open(); advanceUntilIdle()
        val pearl = BuiltInThemes.pearl()
        c.previewTheme(pearl.id)
        assertEquals(pearl.id, c.preview.value?.id)
        c.applyTheme(pearl.id, keepLayout = true)
        assertNull(c.preview.value)
        assertEquals(pearl.light, c.draft.value.light)
        assertTrue(c.draft.value.scene.pages[0].layers.any { it.id == "w-a" }, "kept the layout")
        advanceUntilIdle()
        assertTrue(StudioMessage.Applied(pearl.name) in events)
        assertTrue(c.checkpoints.value.any { c.loadCheckpoint(it)?.scene == testTheme().scene }, "the design before applying is recoverable")
        c.undo()
        assertEquals(BuiltInThemes.aurora().light, c.draft.value.light)

        // Aurora is built in, so the first save makes a user copy that later saves update.
        assertTrue(c.isModified())
        c.saveToLibrary(); advanceUntilIdle()
        val savedId = c.draft.value.id
        assertTrue(savedId.startsWith("user-"))
        assertEquals(7, library.entries.value.size)
        assertFalse(c.isModified())
        c.editTheme("Glow") { it.copy(lighting = it.lighting.copy(glow = 0.4f)) }
        assertTrue(c.isModified())
        c.undo(); c.undo()
        assertEquals(savedId, c.draft.value.id, "undo keeps the saved identity")
        c.saveToLibrary(); advanceUntilIdle()
        assertEquals(7, library.entries.value.size)
        c.saveToLibrary("My aurora"); advanceUntilIdle()
        assertEquals(8, library.entries.value.size)
        assertEquals("My aurora", c.draft.value.name)
        assertTrue(events.any { it is StudioMessage.Saved })

        c.deleteTheme(savedId); advanceUntilIdle()
        assertEquals(7, library.entries.value.size)
    }

    @Test fun importExportAndRestoringTheOriginalDesign() = runTest {
        val c = controller()
        val events = messages(c)
        c.open(); advanceUntilIdle()
        val shared = BuiltInThemes.crystal().copy(id = "someone.else", name = "Shared crystal", builtIn = false)
        host.documents["content://docs/shared.json"] = ConfigCodec.encodeTheme(shared)
        c.importTheme(Uri.parse("content://docs/shared.json"), apply = true); advanceUntilIdle()
        assertTrue(events.any { it is StudioMessage.Imported && it.name == "Shared crystal" })
        assertEquals("Shared crystal", c.draft.value.name)
        assertEquals(shared.dark, c.draft.value.dark)

        c.exportTheme(Uri.parse("content://docs/out.json")); advanceUntilIdle()
        val written = ConfigCodec.decodeTheme(host.documents.getValue("content://docs/out.json")).getOrThrow()
        assertEquals(c.draft.value.scene, written.scene)
        host.failWrites = true
        c.exportTheme(Uri.parse("content://docs/out2.json")); advanceUntilIdle()
        assertTrue(StudioMessage.ExportFailed in events)

        host.documents["content://docs/bad.json"] = "{ not a theme"
        c.importTheme(Uri.parse("content://docs/bad.json"), apply = false); advanceUntilIdle()
        assertTrue(StudioMessage.ImportFailed in events)

        // Crystal is the imported theme's origin, so restoring brings back the built-in design.
        c.restoreOriginal()
        assertEquals(BuiltInThemes.crystal().scene, c.draft.value.scene)
        assertEquals("Shared crystal", c.draft.value.name)
    }

    @Test fun changesMadeOutsideTheStudioBecomeAnUndoableStep() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        val obsidian = BuiltInThemes.obsidian()
        store.update { it.copy(theme = obsidian) }
        advanceUntilIdle()
        assertEquals(obsidian, c.draft.value)
        assertEquals("Changed outside the Studio", c.historyState.value.undoLabel)
        c.undo(); advanceUntilIdle()
        assertEquals(testTheme(), c.draft.value)
        assertEquals(testTheme(), store.current.theme)

        // While closed, outside changes simply become the starting point of the next session.
        c.close()
        store.update { it.copy(theme = obsidian) }; advanceUntilIdle()
        c.open(); advanceUntilIdle()
        assertEquals(obsidian, c.draft.value)
        assertFalse(c.historyState.value.canUndo)
    }

    @Test fun argumentsPickModulesPagesAndLayers() = runTest {
        val c = controller()
        c.open("wallpaper"); advanceUntilIdle()
        assertEquals(StudioModule.Wallpaper, c.module.value)
        c.handleArgument("themes:${BuiltInThemes.PEARL}")
        assertEquals(StudioModule.Themes, c.module.value)
        assertEquals(BuiltInThemes.PEARL, c.preview.value?.id)
        c.handleArgument("layer:p2/w-d")
        assertEquals("p2", c.pageId.value)
        assertEquals(setOf("w-d"), c.selection.value)
        assertEquals(StudioModule.Layers, c.module.value)
        c.handleArgument("lighting")
        assertEquals(StudioModule.Lighting, c.module.value)
        c.handleArgument("nonsense")
        assertEquals(StudioModule.Lighting, c.module.value)
    }

    @Test fun lockingTheWholePageAndHomeLayout() = runTest {
        val c = controller()
        c.open(); advanceUntilIdle()
        c.lockPage(true)
        assertTrue(c.currentPage().layers.all { it.locked })
        c.selectAll()
        c.beginMove(); c.dragMove(100f, 100f); c.endGesture()
        assertEquals(0.06f, c.layer("w-a").frame.x)
        c.lockPage(false)
        assertTrue(c.currentPage().layers.none { it.locked })

        c.setHomeLayoutLocked(true)
        assertTrue(store.current.home.lockLayout)
    }

    @Test fun hostedAndroidWidgetsAreNeverCopied() = runTest {
        val hosted = LayerSpec("aw-1", "Calendar", LayerKind.Widget, Frame(0.06f, 1.2f, 0.88f, 0.4f), depth = 4f, content = LayerContent.AppWidget(42, "com.example/.CalendarWidget", "Calendar"))
        val base = testTheme()
        val theme = base.copy(scene = base.scene.copy(pages = base.scene.pages.map { p -> if (p.id == "p1") p.copy(layers = p.layers + hosted) else p }))
        val c = controller(theme)
        c.open(); advanceUntilIdle()

        c.select("aw-1"); c.duplicateSelection()
        assertEquals(1, c.currentPage().layers.count { it.content is LayerContent.AppWidget }, "duplicate skips it")
        c.select("aw-1"); c.select("w-a", additive = true); c.copySelection(); c.paste()
        assertEquals(1, c.currentPage().layers.count { it.content is LayerContent.AppWidget }, "paste skips it")
        assertEquals(2, c.currentPage().layers.count { (it.content as? LayerContent.Widget)?.widget?.type == WidgetType.Clock })

        c.duplicatePage("p1")
        assertTrue(c.currentPage().layers.none { it.content is LayerContent.AppWidget }, "page copies leave it out")
        c.selectPage("p1")
        assertTrue(Templates.fromPage(c.currentPage(), "t", "T", 0L).layers.none { it.content is LayerContent.AppWidget })
        assertNull(Templates.fromSelection(c.currentPage(), setOf("aw-1"), "t", "T", c.heights(), 0L), "nothing else selected, nothing to save")

        c.select("aw-1"); c.moveSelectionToPage("p2")
        assertEquals(1, c.draft.value.scene.pages.sumOf { p -> p.layers.count { it.content is LayerContent.AppWidget } }, "moving keeps the one instance")
    }
}
