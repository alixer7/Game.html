package com.aura.feature.files

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.longClick
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.unit.dp
import com.aura.core.data.ConfigStore
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.FileViewMode
import com.aura.core.model.config.FilesPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.captureRoboImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** A small, realistic storage tree and a Files screen over it. */
private class FilesHarness(private val compose: ComposeContentTestRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    val root: File = tmp.newFolder("storage")
    lateinit var host: FakeFilesHost
    lateinit var controller: FilesController

    init {
        listOf("DCIM/Camera", "Download", "Documents/Work", "Music", "Pictures/Screenshots", "Movies").forEach { File(root, it).mkdirs() }
        File(root, "Download/boarding-pass.pdf").writeBytes(ByteArray(180_000))
        File(root, "Download/aura-themes.zip").writeBytes(ByteArray(2_400_000))
        File(root, "Download/setup.apk").writeBytes(ByteArray(12_000_000))
        File(root, "Download/notes.txt").writeText("Shopping: oranges, tea, bread")
        File(root, "Documents/Work/plan.docx").writeBytes(ByteArray(40_000))
        File(root, "Music/night-drive.mp3").writeBytes(ByteArray(6_000_000))
        listOf("lake", "forest", "harbour", "dunes", "aurora", "city", "garden", "summit").forEachIndexed { i, n ->
            File(root, "Pictures/$n.jpg").writeBytes(ByteArray(900_000 + i * 70_000))
        }
    }

    fun start(themeId: String, prefs: FilesPrefs = FilesPrefs(), allFiles: Boolean = true, open: String? = null): FilesController {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        host = FakeFilesHost(root, drawThumbnails = true).also { it.access.value = allFiles }
        val store = ConfigStore(tmp.newFolder("config"), scope, defaults = { AuraConfig(theme = theme, files = prefs) })
        controller = FilesController(store, host, scope)
        open?.let { controller.open(File(root, it).path) }
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                CompositionLocalProvider(LocalFilesHost provides host) {
                    AuraBackground(Modifier.fillMaxSize()) { FilesScreen(controller, Modifier.fillMaxSize(), bottomInset = 80.dp) }
                }
            }
        }
        settleIo()
        return controller
    }

    /** Lets real filesystem work on Dispatchers.IO finish while the UI clock advances. */
    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); compose.settle(200) }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class FilesScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun overviewOpensAVolumeAndFoldersNavigate() {
        val h = FilesHarness(compose, tmp, scope)
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("Internal storage").performClick(); h.settleIo()
        assertEquals(h.root.path, h.controller.dir.value)
        compose.onNodeWithText("Download").performClick(); h.settleIo()
        compose.onNodeWithText("boarding-pass.pdf").assertExists()
        compose.onNodeWithContentDescription("Back", useUnmergedTree = true).performClick(); h.settleIo()
        assertEquals(h.root.path, h.controller.dir.value)
    }

    @Test fun longPressSelectsAndDeleteMovesToTrashAfterConfirming() {
        val h = FilesHarness(compose, tmp, scope)
        h.start(BuiltInThemes.OBSIDIAN, open = "Download")
        compose.onNodeWithText("notes.txt").performTouchInput { longClick() }; h.settleIo()
        compose.onNodeWithText("1 selected").assertExists()
        compose.onNodeWithContentDescription("Delete").performClick(); h.settleIo()
        compose.onNodeWithText("Move to trash").performClick(); h.settleIo(10)
        assertFalse(File(h.root, "Download/notes.txt").exists())
        assertTrue(File(h.root, FilesController.TRASH_DIR).isDirectory)
    }

    @Test fun withoutAllFilesAccessExplainsAndStillOffersMedia() {
        val h = FilesHarness(compose, tmp, scope)
        h.start(BuiltInThemes.PEARL, allFiles = false)
        compose.onNodeWithText("Let Aura manage your files").assertExists()
        compose.onNodeWithText("Allow all files access").performClick()
        assertEquals(1, h.host.accessRequests)
        compose.onNodeWithText("Images").assertExists()
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class FilesGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("overview", BuiltInThemes.AURORA),
            arrayOf("list", BuiltInThemes.PEARL),
            arrayOf("grid", BuiltInThemes.OBSIDIAN),
            arrayOf("gallery", BuiltInThemes.CRYSTAL),
            arrayOf("columns", BuiltInThemes.ORGANIC),
            arrayOf("selection", BuiltInThemes.LIVING_WORLD),
            arrayOf("no-access", BuiltInThemes.PEARL),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun render() {
        val h = FilesHarness(compose, tmp, scope)
        when (name) {
            "overview" -> h.start(themeId, FilesPrefs(favorites = listOf(File(h.root, "Documents/Work").path, File(h.root, "Download/boarding-pass.pdf").path)))
            "list" -> h.start(themeId, FilesPrefs(view = FileViewMode.List), open = "Download")
            "grid" -> h.start(themeId, FilesPrefs(view = FileViewMode.Grid), open = "Download")
            "gallery" -> h.start(themeId, FilesPrefs(view = FileViewMode.Gallery), open = "Pictures")
            "columns" -> h.start(themeId, FilesPrefs(view = FileViewMode.Columns), open = "Documents/Work")
            "selection" -> {
                val c = h.start(themeId, FilesPrefs(view = FileViewMode.Grid), open = "Pictures")
                c.toggle(File(h.root, "Pictures/lake.jpg").path); c.toggle(File(h.root, "Pictures/aurora.jpg").path)
                h.settleIo(2)
            }
            "no-access" -> h.start(themeId, allFiles = false)
        }
        compose.settle(800)
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/files-$name-${themeId.substringAfter('.')}.png")
    }
}
