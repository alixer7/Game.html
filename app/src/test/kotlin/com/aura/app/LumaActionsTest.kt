package com.aura.app

import android.app.AppOpsManager
import android.app.Application
import android.app.NotificationManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.Environment
import android.os.Looper
import android.provider.AlarmClock
import android.provider.Settings
import androidx.test.core.app.ApplicationProvider
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.model.config.AgentPrefs
import com.aura.app.luma.InAppActions
import com.aura.app.luma.AndroidDeviceDirectory
import com.aura.app.luma.AndroidAgentHost
import com.aura.app.luma.AndroidActionHandler
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ModePreference
import com.aura.core.system.AuraLinks
import com.aura.core.system.content.MediaCategory
import com.aura.core.system.content.MediaFilter
import com.aura.feature.files.FilesController
import com.aura.luma.ui.ChatItem
import kotlinx.coroutines.runBlocking
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import java.io.File
import java.io.RandomAccessFile
import java.time.Instant
import java.time.ZoneId
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * Luma's actions on the (Robolectric) device with the real graph: each result has to describe
 * what really happened, including when Android only allowed Aura to open a system screen, when a
 * capability is missing, or when the device has no app for the job.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LumaActionsTest {
    private val context: Context get() = ApplicationProvider.getApplicationContext()
    private val app: Application get() = context as Application
    private val graph get() = context.auraGraph
    private val storage: File get() = Environment.getExternalStorageDirectory()

    private val screen by lazy { ScreenControl(context) }
    private val directory by lazy {
        AndroidDeviceDirectory(context, graph.config, graph.catalog, graph.capabilities, graph.contacts, graph.media, graph.themes, graph.device, graph.monitor)
    }
    private val inApp by lazy { InAppActions(context, graph.opener, screen) }
    private val notebook by lazy { LumaNotebook(context) }
    private val agent by lazy {
        AndroidAgentHost(
            context, screen, inApp, graph.opener, graph.catalog, directory, graph.calendar, notebook,
            prefs = { AgentPrefs() }, lang = { Lang.En }, now = { NOW },
        )
    }

    private fun handler() = AndroidActionHandler(
        context, graph.config, graph.themes, graph.catalog, graph.opener, graph.capabilities, graph.tasks, graph.tools, inApp, agent,
        lang = { Lang.En }, now = { NOW },
    )

    private fun run(action: Action): ActionResult = runBlocking { handler().execute(action) }
    private fun undo(result: ActionResult.Done): Boolean = runBlocking { assertNotNull(result.undo, "the change can be undone").undo() }
    private fun idle() = shadowOf(Looper.getMainLooper()).idle()
    private fun started(): Intent = assertNotNull(shadowOf(app).nextStartedActivity, "an activity was started")

    private fun waitUntil(what: String, condition: () -> Boolean) {
        repeat(3_000) {
            idle()
            if (condition()) return
            Thread.sleep(10)
        }
        throw AssertionError("timed out waiting until $what")
    }

    private fun allFiles(granted: Boolean) {
        shadowOf(context.getSystemService(AppOpsManager::class.java)).setMode(
            "android:manage_external_storage", context.applicationInfo.uid, context.packageName,
            if (granted) AppOpsManager.MODE_ALLOWED else AppOpsManager.MODE_IGNORED,
        )
    }

    private fun file(relative: String, bytes: Long): File = File(storage, relative).apply {
        parentFile!!.mkdirs()
        RandomAccessFile(this, "rw").use { it.setLength(bytes) }
    }

    /**
     * The configuration loads on a background thread and finishes on the main thread, which is
     * the test's thread: wait by running the main looper, not by blocking it.
     */
    @Before fun loaded() {
        waitUntil("the configuration is loaded") { graph.config.isLoaded }
    }

    // ---- Pages, files and system screens ---------------------------------------------------- //

    @Test fun aPageRequestOpensThatAuraPage() {
        assertIs<ActionResult.Done>(run(Action.Navigate(AuraDestination.Settings, "luma")))
        val intent = started()
        assertEquals(AuraDestination.Settings to "luma", AuraLinks.parse(intent))
        assertTrue(intent.flags and Intent.FLAG_ACTIVITY_NEW_TASK != 0, "without a visible Aura screen it starts a new task")
    }

    @Test fun findingFilesOpensFilesOnTheMatchingResults() {
        assertIs<ActionResult.Done>(run(Action.FindFiles("invoice", FileKind.Document, TimeRange.Today)))
        val (destination, argument) = assertNotNull(AuraLinks.parse(started()))
        assertEquals(AuraDestination.Files, destination)
        assertTrue(argument!!.startsWith("find:"), argument)
        val filter = MediaFilter.decode(argument.removePrefix("find:"))
        assertEquals(MediaCategory.Documents, filter.category)
        assertEquals("invoice", filter.nameContains)
        val zone = ZoneId.systemDefault()
        val midnight = Instant.ofEpochMilli(NOW).atZone(zone).toLocalDate().atStartOfDay(zone).toInstant().toEpochMilli()
        assertEquals(midnight, filter.modifiedAfterMs, "\"today\" starts at local midnight")
        assertNull(filter.modifiedBeforeMs)
    }

    @Test fun aSystemPanelOpensTheMostSpecificScreenOrSaysThereIsNone() {
        assertIs<ActionResult.Done>(run(Action.OpenPanel(SystemPanel.Wifi)))
        assertEquals(Settings.Panel.ACTION_WIFI, started().action)

        // With nothing on the device able to show it, Luma says so instead of claiming success.
        shadowOf(app).checkActivities(true)
        val none = assertIs<ActionResult.Failed>(run(Action.OpenPanel(SystemPanel.Developer)))
        assertEquals(FailReason.Unsupported, none.reason)
        assertEquals("panel_unavailable", none.phrase?.key)
    }

    @Test fun timersNeedAClockAppAndLumaSaysWhenThereIsNone() {
        shadowOf(app).checkActivities(true)
        val none = assertIs<ActionResult.Failed>(run(Action.SetTimer(300)))
        assertEquals("no_clock_app", none.phrase?.key)

        val clock = ComponentName("com.example.clock", "com.example.clock.TimerActivity")
        shadowOf(context.packageManager).apply {
            addActivityIfNotPresent(clock)
            addIntentFilterForActivity(clock, IntentFilter(AlarmClock.ACTION_SET_TIMER).apply { addCategory(Intent.CATEGORY_DEFAULT) })
        }
        assertIs<ActionResult.Done>(run(Action.SetTimer(300, "Tea")))
        val intent = started()
        assertEquals(AlarmClock.ACTION_SET_TIMER, intent.action)
        assertEquals(300, intent.getIntExtra(AlarmClock.EXTRA_LENGTH, 0))
        assertTrue(intent.getBooleanExtra(AlarmClock.EXTRA_SKIP_UI, false), "the timer starts without opening the clock")
        assertEquals("Tea", intent.getStringExtra(AlarmClock.EXTRA_MESSAGE))
    }

    // ---- Tools ------------------------------------------------------------------------------ //

    @Test fun aToolTheDeviceLacksIsReportedAsUnavailable() {
        // Robolectric's device has no camera with a flash unit.
        val r = assertIs<ActionResult.Failed>(run(Action.Tool(QuickToolId.Flashlight, on = true)))
        assertEquals(FailReason.CapabilityUnavailable, r.reason)
        assertEquals("capability_unavailable", r.phrase?.key)
    }

    @Test fun aToolAlreadyInTheRequestedStateIsNotToggled() {
        val nm = context.getSystemService(NotificationManager::class.java)
        shadowOf(nm).setNotificationPolicyAccessGranted(false)
        val already = assertIs<ActionResult.Done>(run(Action.Tool(QuickToolId.DoNotDisturb, on = false)))
        assertEquals("tool_already", already.phrase?.key)
        assertEquals("off", already.phrase?.args?.get("state"))

        // Turning it on needs Do Not Disturb access, which Luma asks for by name.
        val needs = assertIs<ActionResult.Failed>(run(Action.Tool(QuickToolId.DoNotDisturb, on = true)))
        assertEquals(FailReason.PermissionMissing, needs.reason)
        assertEquals("notification.policy", needs.capability)
        assertEquals(NotificationManager.INTERRUPTION_FILTER_ALL, nm.currentInterruptionFilter, "nothing was changed")
    }

    // ---- Files ------------------------------------------------------------------------------ //

    @Test fun deletingWithoutAllFilesAccessAsksForItAndTouchesNothing() {
        allFiles(false)
        val f = file("Download/old.apk", 1_000)
        val r = assertIs<ActionResult.Failed>(run(Action.DeleteFiles(listOf(f.path), 1_000, "1 installer")))
        assertEquals(FailReason.PermissionMissing, r.reason)
        assertEquals("storage.all", r.capability)
        assertTrue(f.exists())
    }

    @Test fun deletedFilesGoToTheTrashAndUndoBringsThemBack() {
        allFiles(true)
        graph.config.update { it.copy(files = it.files.copy(useTrash = true)) }
        val a = file("Download/a.apk", 2_048)
        val b = file("Download/b.apk", 4_096)

        val r = assertIs<ActionResult.Done>(run(Action.DeleteFiles(listOf(a.path, b.path), 6_144, "2 installers")))
        assertEquals("trashed", r.phrase?.key)
        assertEquals("2", r.phrase?.args?.get("count"))
        assertFalse(a.exists() || b.exists(), "both files left their folder")
        val trash = File(storage, FilesController.TRASH_DIR)
        assertEquals(2, trash.walk().count { it.isFile && it.length() in setOf(2_048L, 4_096L) }, "both files are in Aura's trash")

        assertTrue(undo(r))
        assertEquals(2_048, a.length())
        assertEquals(4_096, b.length())
    }

    @Test fun withTheTrashOffFilesAreDeletedForGood() {
        allFiles(true)
        graph.config.update { it.copy(files = it.files.copy(useTrash = false)) }
        val f = file("Documents/draft.txt", 10)
        val r = assertIs<ActionResult.Done>(run(Action.DeleteFiles(listOf(f.path), 10, "1 document")))
        assertNull(r.phrase, "the planner's \"deleted\" reply is used")
        assertNull(r.undo, "a permanent delete cannot offer Undo")
        assertFalse(f.exists())
    }

    @Test fun aFolderInTheListIsNeverEmptied() {
        allFiles(true)
        val f = file("Notes/a.txt", 10)
        val folder = f.parentFile!!
        val keep = file("Notes/keep.txt", 10)
        val r = assertIs<ActionResult.Done>(run(Action.DeleteFiles(listOf(f.path, folder.path), 10, "2 items")))
        assertEquals("deleted_partly", r.phrase?.key)
        assertTrue(folder.isDirectory && keep.exists(), "the folder and its other files are untouched")
        assertFalse(f.exists())
    }

    @Test fun aCleanupScanReportsOnlyWhatItMeasuredAndDeletesNothing() {
        allFiles(false)
        assertEquals("storage.all", assertIs<ActionResult.Failed>(run(Action.CleanupScan)).capability)

        allFiles(true)
        assertEquals("cleanup_clean", assertIs<ActionResult.Done>(run(Action.CleanupScan)).phrase?.key)

        val installer = file("Download/big-installer.apk", 25L shl 20)
        val report = assertIs<ActionResult.Done>(run(Action.CleanupScan)).phrase
        assertEquals("cleanup_report", report?.key)
        assertTrue(report!!.args.getValue("details").contains("installer"), report.args.toString())
        assertTrue(installer.exists(), "a scan only measures")
    }

    // ---- Look and feel ---------------------------------------------------------------------- //

    @Test fun darkModeAndThemesChangeTheConfigAndUndoRestoresIt() {
        graph.config.update { it.copy(theme = it.theme.copy(mode = ModePreference.Light)) }
        val dark = assertIs<ActionResult.Done>(run(Action.SetDarkMode(true)))
        assertEquals(ModePreference.Dark, graph.config.current.theme.mode)
        assertTrue(undo(dark))
        assertEquals(ModePreference.Light, graph.config.current.theme.mode)

        val before = graph.config.current.theme
        val target = if (before.id == BuiltInThemes.AURORA) BuiltInThemes.PEARL else BuiltInThemes.AURORA
        val applied = assertIs<ActionResult.Done>(run(Action.ApplyTheme(target, "Aura")))
        assertEquals(target, graph.config.current.theme.id)
        assertTrue(undo(applied))
        assertEquals(before, graph.config.current.theme)
    }

    @Test fun anUnknownThemeListsTheThemesThatExist() {
        val r = assertIs<ActionResult.Failed>(run(Action.ApplyTheme("nope", "Nope")))
        assertEquals(FailReason.NotFound, r.reason)
        assertEquals("theme_not_found", r.phrase?.key)
        assertTrue(r.phrase!!.args.getValue("options").contains("Aura Obsidian"))
    }

    // ---- Tasks ------------------------------------------------------------------------------ //

    @Test fun endingATaskWithoutShizukuOrAccessibilitySaysWhatItNeeds() {
        val r = assertIs<ActionResult.Failed>(run(Action.EndTask("com.example.notes", "Notes")))
        assertEquals(FailReason.PermissionMissing, r.reason)
        assertEquals("end_task_needs", r.phrase?.key)
        assertEquals("accessibility.global_action", r.capability)

        val own = assertIs<ActionResult.Failed>(run(Action.EndTask(context.packageName, "Aura")))
        assertEquals("end_task_protected", own.phrase?.key)
    }

    @Test fun forceStopWithoutShizukuOpensAppInfoAndSaysSo() {
        val r = assertIs<ActionResult.Done>(run(Action.ForceStop("com.example.notes", "Notes")))
        assertEquals("force_stop_unavailable", r.phrase?.key, "the reply must not claim the app was stopped")
        val intent = started()
        assertEquals(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, intent.action)
        assertEquals("package:com.example.notes", intent.dataString)
    }

    // ---- End to end through Luma's engine --------------------------------------------------- //

    @Test fun lumaCarriesOutARequestAndUndoesItFromTheChat() {
        graph.config.update { it.copy(theme = it.theme.copy(mode = ModePreference.Light)) }
        val session = graph.luma.session
        session.send("turn on dark mode")
        waitUntil("dark mode is on") { graph.config.current.theme.mode == ModePreference.Dark }
        waitUntil("Luma offers Undo") { session.items.value.any { it is ChatItem.Luma && it.undo } }
        assertTrue(session.items.value.first() is ChatItem.User)

        session.undo()
        waitUntil("the previous mode is back") { graph.config.current.theme.mode == ModePreference.Light }
    }

    @Test fun lumaAnswersInArabicWhenAskedInArabic() {
        graph.config.update { it.copy(theme = it.theme.copy(mode = ModePreference.Light)) }
        val session = graph.luma.session
        session.send("فعل الوضع الداكن")
        waitUntil("dark mode is on") { graph.config.current.theme.mode == ModePreference.Dark }
        waitUntil("Luma replies") { session.items.value.any { it is ChatItem.Luma } }
        val reply = session.items.value.filterIsInstance<ChatItem.Luma>().last()
        assertEquals(Lang.Ar, reply.lang)
        assertTrue(reply.text.any { it in '\u0600'..'\u06FF' }, reply.text)
    }

    private companion object {
        /** 19 December 2026, 15:30 UTC. */
        const val NOW = 1_797_694_200_000L
    }
}
