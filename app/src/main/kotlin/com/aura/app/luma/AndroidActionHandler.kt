package com.aura.app.luma

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.media.MediaScannerConnection
import android.os.Environment
import android.os.storage.StorageManager
import android.provider.AlarmClock
import android.provider.Settings
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.exec.ActionHandler
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeLibrary
import com.aura.core.files.CleanupCategory
import com.aura.core.files.StorageAnalyzer
import com.aura.core.files.Trash
import com.aura.core.files.TrashItem
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.theme.ModePreference
import com.aura.core.model.theme.ThemeSwitch
import com.aura.core.system.AuraLinks
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.comms.CommsSystem
import com.aura.core.system.comms.MessageSender
import com.aura.core.system.tasks.ControlOutcome
import com.aura.core.system.tasks.TaskController
import com.aura.core.system.tools.QuickTools
import com.aura.core.system.tools.ToolOutcome
import com.aura.feature.files.FilesController
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.nio.file.Files
import java.nio.file.LinkOption
import java.nio.file.Paths
import java.time.ZoneId

/**
 * Carries out Luma's actions with Android's public APIs and the capabilities the user granted. The
 * task runner has already checked the required capability and, for sensitive actions, the user's
 * approval of this exact action. Results describe what really happened: when Android only lets
 * Aura open a system screen, the reply says so instead of claiming the action was done.
 */
class AndroidActionHandler(
    context: Context,
    private val config: ConfigStore,
    private val themes: ThemeLibrary,
    private val catalog: AppCatalog,
    private val opener: AppOpener,
    private val capabilities: CapabilityRegistry,
    private val tasks: TaskController,
    private val tools: QuickTools,
    private val inApp: InAppActions,
    private val agent: AgentHost,
    /** Language of the request being carried out (for sizes and names inside replies). */
    private val lang: () -> Lang,
    /** The visible Aura activity, if any: system panels open on top of it. */
    private val activity: () -> Context? = { null },
    private val now: () -> Long = System::currentTimeMillis,
) : ActionHandler {
    private val app = context.applicationContext
    private val main = Dispatchers.Main.immediate

    override suspend fun execute(action: Action): ActionResult = when (action) {
        is Action.OpenApp -> openApp(action)
        is Action.SearchInApp -> inApp.search(action.packageName, action.label, action.query)
        is Action.SendViaApp -> inApp.send(action)
        is Action.CallInApp -> inApp.call(action)
        is Action.Directions -> inApp.directions(action.place, action.walking, action.packageName, action.packageName?.let { catalog.forPackage(it).firstOrNull()?.label })
        is Action.Agent -> agent.run(AgentCall(action.tool, action.args))
        is Action.Navigate -> navigate(action.destination, action.argument)
        is Action.OpenPanel -> openPanel(action.panel)
        is Action.Tool -> tool(action)
        is Action.PlaceCall -> call(action)
        is Action.SendMessage -> message(action)
        is Action.ShowContact -> navigate(AuraDestination.Comms, "contact:${action.contactId}")
        is Action.FindFiles -> findFiles(action)
        is Action.DeleteFiles -> deleteFiles(action)
        is Action.SetTimer -> clock(
            Intent(AlarmClock.ACTION_SET_TIMER)
                .putExtra(AlarmClock.EXTRA_LENGTH, action.seconds)
                .putExtra(AlarmClock.EXTRA_SKIP_UI, true)
                .apply { action.label?.let { putExtra(AlarmClock.EXTRA_MESSAGE, it) } },
        )
        is Action.SetAlarm -> clock(
            Intent(AlarmClock.ACTION_SET_ALARM)
                .putExtra(AlarmClock.EXTRA_HOUR, action.hour)
                .putExtra(AlarmClock.EXTRA_MINUTES, action.minute)
                .putExtra(AlarmClock.EXTRA_SKIP_UI, true)
                .apply { action.label?.let { putExtra(AlarmClock.EXTRA_MESSAGE, it) } }
                .apply { action.days?.let(::alarmDays)?.let { putIntegerArrayListExtra(AlarmClock.EXTRA_DAYS, it) } },
        )
        is Action.ApplyTheme -> applyTheme(action)
        is Action.SetDarkMode -> setDarkMode(action.dark)
        is Action.SetPerformance -> {
            val previous = config.current.performance.profile
            config.update { it.copy(performance = it.performance.copy(profile = action.profile)) }
            ActionResult.Done(undo = UndoHandle { config.update { it.copy(performance = it.performance.copy(profile = previous)) }; true })
        }
        is Action.EndTask -> endTask(action)
        is Action.ForceStop -> forceStop(action)
        Action.CleanupScan -> cleanup()
    }

    // ---- Apps, pages and system screens ---------------------------------------------------- //

    /**
     * Opens the app and checks it came up. When Android silently refuses to start it from the
     * background, Luma says so (and a notification offers to open it) instead of claiming success.
     */
    private suspend fun openApp(a: Action.OpenApp): ActionResult {
        val entries = catalog.forPackage(a.packageName)
        val entry = entries.firstOrNull { it.mainProfile && (a.activity == null || it.activity == a.activity) }
            ?: entries.firstOrNull { it.mainProfile } ?: entries.firstOrNull()
            ?: return ActionResult.Failed(FailReason.NotFound, Phrase("app_not_found", "query" to a.label))
        return when (opener.open(entry)) {
            AppOpener.Outcome.Opened -> ActionResult.Done(output = "${a.label} is now on screen")
            AppOpener.Outcome.Unconfirmed -> ActionResult.Done(output = "asked Android to open ${a.label}")
            AppOpener.Outcome.Blocked -> ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to a.label))
            AppOpener.Outcome.Failed -> ActionResult.Failed(FailReason.Error, Phrase("app_unavailable", "name" to a.label))
        }
    }

    private suspend fun navigate(destination: AuraDestination, argument: String?): ActionResult =
        if (start(AuraLinks.intent(app, destination, argument))) ActionResult.Done()
        else ActionResult.Failed(FailReason.Error)

    private suspend fun openPanel(panel: SystemPanel): ActionResult {
        for (intent in panelIntents(panel)) if (start(intent)) return ActionResult.Done()
        return ActionResult.Failed(FailReason.Unsupported, Phrase("panel_unavailable"))
    }

    /** Most specific screen first; Android skins leave some of these out. */
    private fun panelIntents(panel: SystemPanel): List<Intent> = when (panel) {
        SystemPanel.Settings -> listOf(Settings.ACTION_SETTINGS)
        SystemPanel.Wifi -> listOf(Settings.Panel.ACTION_WIFI, Settings.ACTION_WIFI_SETTINGS)
        SystemPanel.Bluetooth -> listOf(Settings.ACTION_BLUETOOTH_SETTINGS)
        SystemPanel.Internet -> listOf(Settings.Panel.ACTION_INTERNET_CONNECTIVITY, Settings.ACTION_WIRELESS_SETTINGS)
        SystemPanel.MobileData -> listOf(Settings.ACTION_NETWORK_OPERATOR_SETTINGS, Settings.ACTION_DATA_ROAMING_SETTINGS, Settings.ACTION_WIRELESS_SETTINGS)
        SystemPanel.Display -> listOf(Settings.ACTION_DISPLAY_SETTINGS)
        SystemPanel.Sound -> listOf(Settings.ACTION_SOUND_SETTINGS)
        SystemPanel.Battery -> listOf(Intent.ACTION_POWER_USAGE_SUMMARY, Settings.ACTION_BATTERY_SAVER_SETTINGS)
        SystemPanel.Storage -> listOf(Settings.ACTION_INTERNAL_STORAGE_SETTINGS)
        SystemPanel.Apps -> listOf(Settings.ACTION_APPLICATION_SETTINGS, Settings.ACTION_MANAGE_APPLICATIONS_SETTINGS)
        SystemPanel.Notifications -> listOf(Settings.ACTION_ALL_APPS_NOTIFICATION_SETTINGS, "android.settings.NOTIFICATION_SETTINGS")
        SystemPanel.Location -> listOf(Settings.ACTION_LOCATION_SOURCE_SETTINGS)
        SystemPanel.Security -> listOf(Settings.ACTION_SECURITY_SETTINGS)
        SystemPanel.Accessibility -> listOf(Settings.ACTION_ACCESSIBILITY_SETTINGS)
        SystemPanel.DateTime -> listOf(Settings.ACTION_DATE_SETTINGS)
        SystemPanel.Language -> listOf(Settings.ACTION_LOCALE_SETTINGS)
        SystemPanel.Nfc -> listOf(Settings.Panel.ACTION_NFC, Settings.ACTION_NFC_SETTINGS)
        SystemPanel.Developer -> listOf(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS)
        SystemPanel.About -> listOf(Settings.ACTION_DEVICE_INFO_SETTINGS)
        SystemPanel.DefaultApps -> listOf(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)
    }.map { Intent(it) }

    private suspend fun tool(a: Action.Tool): ActionResult {
        val name = Names.tool(a.tool, lang())
        if (a.on != null && tools.state(a.tool) == a.on) {
            return ActionResult.Done(Phrase("tool_already", "name" to name, "state" to Names.onOff(a.on, lang())))
        }
        val outcome = withContext(main) { tools.run(a.tool, activity() ?: app) }
        return when (outcome) {
            ToolOutcome.Done -> ActionResult.Done()
            ToolOutcome.OpenedSystemUi -> ActionResult.Done(Phrase("tool_finish_there", "name" to name))
            is ToolOutcome.Navigate -> navigate(outcome.destination, outcome.argument)
            is ToolOutcome.NeedsCapability -> missing(outcome.capability)
            is ToolOutcome.Unavailable -> ActionResult.Failed(
                if (outcome.reason == "failed") FailReason.Error else FailReason.CapabilityUnavailable,
                if (outcome.reason == "failed") null else Phrase("capability_unavailable", "feature" to name),
            )
        }
    }

    /** The weekdays in [code] ("mon,wed", "daily") as the clock app counts them, from Sunday as 1. */
    private fun alarmDays(code: String): ArrayList<Int>? = Repeat.parse(code)?.weekdays()?.let { days -> ArrayList(days.map { it.value % 7 + 1 }.sorted()) }

    private suspend fun clock(intent: Intent): ActionResult =
        if (start(intent)) ActionResult.Done() else ActionResult.Failed(FailReason.Unsupported, Phrase("no_clock_app"))

    // ---- Calls and messages (approved by the user before they reach here) ------------------- //

    private suspend fun call(a: Action.PlaceCall): ActionResult {
        val placed = withContext(main) { CommsSystem.get(app).phone.placeCall(a.number, speaker = a.speaker) }
        return if (placed) ActionResult.Done() else ActionResult.Failed(FailReason.Error, Phrase("call_failed", "name" to a.displayName))
    }

    private suspend fun message(a: Action.SendMessage): ActionResult =
        when (val r = CommsSystem.get(app).sender.send(listOf(a.number), a.body)) {
            is MessageSender.Outcome.Queued -> ActionResult.Done()
            is MessageSender.Outcome.Rejected ->
                if (r.reason == MessageSender.Reason.NoPermission) ActionResult.Failed(FailReason.PermissionMissing, capability = "sms.send")
                else ActionResult.Failed(FailReason.Error, Phrase("message_failed", "name" to a.displayName))
        }

    // ---- Files ------------------------------------------------------------------------------ //

    private suspend fun findFiles(a: Action.FindFiles): ActionResult {
        val window = a.range?.let { Resolvers.window(it, now(), ZoneId.systemDefault()) }
        val filter = AndroidDeviceDirectory.filterOf(a.query, a.kind, window?.first, window?.second)
        return navigate(AuraDestination.Files, "find:" + filter.encode())
    }

    /**
     * Deletes the files the user approved. With Aura's trash on they are moved into the trash of
     * their volume and can be restored with Undo; otherwise they are deleted for good, which the
     * approval card said. Needs All files access: media access alone cannot delete by path.
     */
    private suspend fun deleteFiles(a: Action.DeleteFiles): ActionResult {
        if (!capabilities.has(Capability.AllFiles)) return ActionResult.Failed(FailReason.PermissionMissing, capability = "storage.all")
        val useTrash = config.current.files.useTrash
        val result = withContext(Dispatchers.IO) {
            val trashed = ArrayList<Pair<Trash, TrashItem>>()
            val deleted = ArrayList<String>()
            var failed = 0
            for (path in a.paths) {
                val p = Paths.get(path)
                // Only regular files: the planner never lists folders, and a folder must not be
                // emptied by a request that described files.
                if (!Files.isRegularFile(p, LinkOption.NOFOLLOW_LINKS)) { failed++; continue }
                val trash = if (useTrash) trashFor(path) else null
                runCatching {
                    if (trash != null) trashed += trash to trash.put(p) else { Files.delete(p); deleted += path }
                }.onFailure { failed++ }
            }
            DeleteOutcome(trashed, deleted, failed)
        }
        scan(result.trashed.map { it.second.originalPath } + result.deleted)
        val done = result.trashed.size + result.deleted.size
        val undo = result.trashed.takeIf { it.isNotEmpty() }?.let { items ->
            UndoHandle {
                val restored = withContext(Dispatchers.IO) { items.mapNotNull { (t, item) -> runCatching { t.restore(item.id).toString() }.getOrNull() } }
                scan(restored)
                restored.size == items.size
            }
        }
        return when {
            done == 0 -> ActionResult.Failed(FailReason.Error, Phrase("delete_failed"))
            result.failed > 0 -> ActionResult.Done(Phrase("deleted_partly", "done" to done, "count" to a.paths.size, "what" to a.description), undo)
            result.trashed.isNotEmpty() -> ActionResult.Done(
                Phrase("trashed", "count" to done, "what" to a.description, "size" to Phrases.bytes(result.trashed.sumOf { it.second.sizeBytes }, lang())),
                undo,
            )
            else -> ActionResult.Done()
        }
    }

    private class DeleteOutcome(val trashed: List<Pair<Trash, TrashItem>>, val deleted: List<String>, val failed: Int)

    /** The trash on the same volume as [path] (moving there is a rename), as Files uses it. */
    private fun trashFor(path: String): Trash? {
        val root = volumeRoots().filter { path.startsWith("$it/") }.maxByOrNull { it.length } ?: return null
        if (path.contains("/${FilesController.TRASH_DIR}/")) return null
        return Trash(Paths.get(root, FilesController.TRASH_DIR))
    }

    private fun volumeRoots(): List<String> =
        runCatching { app.getSystemService(StorageManager::class.java).storageVolumes.mapNotNull { it.directory?.path } }.getOrDefault(emptyList())
            .ifEmpty { listOf(Environment.getExternalStorageDirectory().path) }

    /** Tells the media index about changed paths so galleries stop showing deleted files. */
    private fun scan(paths: List<String>) {
        if (paths.isNotEmpty()) runCatching { MediaScannerConnection.scanFile(app, paths.toTypedArray(), null, null) }
    }

    /**
     * Measures what could be cleaned on the main storage. Nothing is deleted here: the report
     * points to Files › Storage, where each group can be reviewed and removed.
     */
    private suspend fun cleanup(): ActionResult {
        if (!capabilities.has(Capability.AllFiles)) return ActionResult.Failed(FailReason.PermissionMissing, capability = "storage.all")
        val l = lang()
        val analyzer = StorageAnalyzer()
        val items = withContext(Dispatchers.IO) {
            analyzer.cleanup(analyzer.analyze(Environment.getExternalStorageDirectory().toPath()))
        }
        val total = items.sumOf { it.bytes }
        if (total < CLEAN_ENOUGH_BYTES) return ActionResult.Done(Phrase("cleanup_clean"))
        val details = items.sortedByDescending { it.bytes }.map { item ->
            val kind = when (item.category) {
                CleanupCategory.Duplicates -> "duplicates"
                CleanupCategory.Installers -> "installers"
                CleanupCategory.OldDownloads -> "old_downloads"
                CleanupCategory.ThumbnailCaches -> "thumbnails"
                CleanupCategory.EmptyFolders -> "empty_folders"
            }
            Names.cleanup(kind, item.paths.size, Phrases.bytes(item.bytes, l), l)
        }
        return ActionResult.Done(Phrase("cleanup_report", "size" to Phrases.bytes(total, l), "details" to Names.list(details, l)))
    }

    // ---- Look and performance (undoable) ---------------------------------------------------- //

    private suspend fun applyTheme(a: Action.ApplyTheme): ActionResult {
        val entry = themes.find(a.themeId) ?: return ActionResult.Failed(FailReason.NotFound, Phrase("theme_not_found", "query" to a.name, "options" to themes.entries.value.joinToString { it.theme.name }))
        val previous = config.current.theme
        val keep = config.current.general.keepLayoutOnThemeChange
        // Replacing the layout as well keeps a backup first, as applying from the library does.
        if (!keep) config.createBackup("before-theme")
        config.update { it.copy(theme = ThemeSwitch.apply(it.theme, entry.theme, keep)) }
        return ActionResult.Done(undo = UndoHandle { config.update { it.copy(theme = previous) }; true })
    }

    private fun setDarkMode(dark: Boolean?): ActionResult {
        val previous = config.current.theme.mode
        val mode = when (dark) { true -> ModePreference.Dark; false -> ModePreference.Light; null -> ModePreference.System }
        config.update { it.copy(theme = it.theme.copy(mode = mode)) }
        return ActionResult.Done(undo = UndoHandle { config.update { it.copy(theme = it.theme.copy(mode = previous)) }; true })
    }

    // ---- Tasks ------------------------------------------------------------------------------ //

    private suspend fun endTask(a: Action.EndTask): ActionResult = when (val o = tasks.closeTask(a.packageName)) {
        is ControlOutcome.Done -> ActionResult.Done()
        is ControlOutcome.OpenedSystemScreen -> ActionResult.Done(Phrase("end_task_recents", "name" to a.label))
        // Without Shizuku/root and the accessibility service there is no way to close another app.
        is ControlOutcome.NeedsCapability -> ActionResult.Failed(FailReason.PermissionMissing, Phrase("end_task_needs"), "accessibility.global_action")
        is ControlOutcome.Refused -> ActionResult.Failed(FailReason.Denied, Phrase("end_task_protected", "name" to a.label))
        // End task is not an approved action: a warning (system or default app) is left to the Task Manager.
        is ControlOutcome.NeedsConfirmation -> ActionResult.Failed(FailReason.Denied, Phrase("end_task_confirm", "name" to a.label))
        is ControlOutcome.Failed -> ActionResult.Failed(FailReason.Error)
    }

    /** Approved by the user on its card; Android allows a real force stop only with Shizuku or root. */
    private suspend fun forceStop(a: Action.ForceStop): ActionResult = when (val o = tasks.forceStop(a.packageName, confirmed = true)) {
        is ControlOutcome.Done -> ActionResult.Done()
        is ControlOutcome.OpenedSystemScreen -> ActionResult.Done(Phrase("force_stop_unavailable", "name" to a.label))
        is ControlOutcome.NeedsCapability -> missing(o.capability)
        is ControlOutcome.Refused -> ActionResult.Failed(FailReason.Denied, Phrase("end_task_protected", "name" to a.label))
        is ControlOutcome.NeedsConfirmation -> ActionResult.Failed(FailReason.Denied)
        is ControlOutcome.Failed -> ActionResult.Failed(FailReason.Error)
    }

    // ---- Helpers ---------------------------------------------------------------------------- //

    private fun missing(c: Capability): ActionResult.Failed =
        ActionResult.Failed(FailReason.PermissionMissing, capability = LumaCapabilities.keyFor(c) ?: c.key)

    /** Starts an activity from Aura's visible screen when there is one, else as a new task. */
    private suspend fun start(intent: Intent): Boolean = withContext(main) {
        val ui = activity()
        val launch = if (ui == null) Intent(intent).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK) else intent
        try {
            (ui ?: app).startActivity(launch)
            true
        } catch (_: ActivityNotFoundException) {
            false
        } catch (_: SecurityException) {
            false
        }
    }

    private companion object {
        /** Below this, a cleanup is not worth the user's attention. */
        const val CLEAN_ENOUGH_BYTES = 20L shl 20
    }
}
