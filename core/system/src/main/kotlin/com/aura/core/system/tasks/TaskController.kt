package com.aura.core.system.tasks

import android.accessibilityservice.AccessibilityService
import android.app.ActivityManager
import android.app.ActivityOptions
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.graphics.Rect
import android.net.Uri
import android.provider.Settings
import com.aura.core.monitor.ControlAction
import com.aura.core.monitor.ControlPolicy
import com.aura.core.monitor.ControlVerdict
import com.aura.core.monitor.Shell
import com.aura.core.monitor.StackList
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import com.aura.core.system.privileged.PrivilegedShell
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.withContext

/** What actually happened, so the interface never claims more than the system allowed. */
sealed interface ControlOutcome {
    /** Done by Aura directly. [via] names the mechanism (for the details line). */
    data class Done(val via: Via) : ControlOutcome
    /** Aura opened the system screen where the user finishes the action (e.g. App info › Force stop). */
    data class OpenedSystemScreen(val screen: SystemScreen) : ControlOutcome
    data class NeedsCapability(val capability: Capability) : ControlOutcome
    /** Refused by policy; [reason] is a key such as "self", "critical". */
    data class Refused(val reason: String) : ControlOutcome
    /** Allowed only after the user confirms a warning ("system_app", "force_stop", "default_app"). */
    data class NeedsConfirmation(val reason: String) : ControlOutcome
    data class Failed(val message: String) : ControlOutcome
}

enum class Via { PublicApi, Accessibility, Shizuku, Root }

enum class SystemScreen { AppInfo, Recents, BatterySettings }

enum class GlobalAction(val id: Int) {
    Back(AccessibilityService.GLOBAL_ACTION_BACK),
    Home(AccessibilityService.GLOBAL_ACTION_HOME),
    Recents(AccessibilityService.GLOBAL_ACTION_RECENTS),
    Notifications(AccessibilityService.GLOBAL_ACTION_NOTIFICATIONS),
    QuickSettings(AccessibilityService.GLOBAL_ACTION_QUICK_SETTINGS),
    PowerDialog(AccessibilityService.GLOBAL_ACTION_POWER_DIALOG),
    SplitScreen(AccessibilityService.GLOBAL_ACTION_TOGGLE_SPLIT_SCREEN),
    LockScreen(AccessibilityService.GLOBAL_ACTION_LOCK_SCREEN),
    Screenshot(AccessibilityService.GLOBAL_ACTION_TAKE_SCREENSHOT),
}

/**
 * Task and process control with the strongest mechanism available:
 *
 *  - **Close task (X)**: removes the app's task through Shizuku/root (`am stack remove`); otherwise
 *    opens Recents (accessibility) so the user swipes it away.
 *  - **Floating window (□)**: launches into freeform through Shizuku/root where the device supports
 *    it; otherwise asks the system for launch bounds (honoured only on freeform-capable displays).
 *  - **Minimize (_)**: returns to Aura's home, which moves the app to the background.
 *  - **Stop background**: `am kill` (only cached processes) through Shizuku/root.
 *  - **Force stop**: `am force-stop` through Shizuku/root; otherwise App info, where the user taps
 *    Force stop. Android 14+ no longer lets apps stop other apps' processes without these.
 */
class TaskController(
    context: Context,
    private val catalog: AppCatalog,
    private val shell: StateFlow<PrivilegedShell?>,
    private val accessibilityOn: () -> Boolean,
) {
    private val app = context.applicationContext
    private val pm = app.packageManager

    private fun privileged(): PrivilegedShell? = shell.value?.takeIf { it.alive }
    private fun via(s: PrivilegedShell) = if (s.uid == 0) Via.Root else Via.Shizuku

    fun verdict(action: ControlAction, packageName: String, defaultApps: Set<String> = emptySet()): ControlVerdict =
        ControlPolicy.check(action, packageName, app.packageName, isSystem(packageName), defaultApps)

    private fun isSystem(packageName: String): Boolean = runCatching {
        pm.getApplicationInfo(packageName, 0).flags and ApplicationInfo.FLAG_SYSTEM != 0
    }.getOrDefault(false)

    /** The app the user was in, from accessibility events or usage history. */
    suspend fun currentApp(): String? =
        AuraAccessibilityService.foreground.value?.takeIf { accessibilityOn() } ?: catalog.recentForeground(windowMs = 30 * 60_000L, limit = 1).firstOrNull()

    private fun gate(action: ControlAction, packageName: String, confirmed: Boolean): ControlOutcome? =
        when (val v = verdict(action, packageName)) {
            ControlVerdict.Allowed -> null
            is ControlVerdict.Refused -> ControlOutcome.Refused(v.reason)
            is ControlVerdict.Warn -> if (confirmed) null else ControlOutcome.NeedsConfirmation(v.reason)
        }

    suspend fun closeTask(packageName: String, confirmed: Boolean = false): ControlOutcome {
        gate(ControlAction.EndTask, packageName, confirmed)?.let { return it }
        val s = privileged()
        if (s != null) return withContext(Dispatchers.IO) {
            val list = s.run(Shell.listTasks())?.out?.let { StackList.parse(it) } ?: return@withContext ControlOutcome.Failed("task list unavailable")
            val root = StackList.removableRoot(list, packageName) ?: return@withContext ControlOutcome.Failed("no task")
            val r = s.run(Shell.removeRootTask(root))
            if (r?.ok == true) ControlOutcome.Done(via(s)) else ControlOutcome.Failed(r?.err?.ifBlank { r.out } ?: "shell error")
        }
        if (accessibilityOn() && global(GlobalAction.Recents)) return ControlOutcome.OpenedSystemScreen(SystemScreen.Recents)
        return ControlOutcome.NeedsCapability(Capability.Shizuku)
    }

    /** Sends the current app to the background by bringing Aura's home to the front. */
    fun minimize(): ControlOutcome {
        val home = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).setPackage(app.packageName)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_RESET_TASK_IF_NEEDED)
        val started = runCatching { app.startActivity(home); true }.getOrDefault(false)
        if (started) return ControlOutcome.Done(Via.PublicApi)
        return if (global(GlobalAction.Home)) ControlOutcome.Done(Via.Accessibility) else ControlOutcome.Failed("home unavailable")
    }

    val freeformSupported: Boolean
        get() = pm.hasSystemFeature(PackageManager.FEATURE_FREEFORM_WINDOW_MANAGEMENT) ||
            Settings.Global.getInt(app.contentResolver, "enable_freeform_support", 0) != 0

    suspend fun openFloating(entry: AppEntry, bounds: Rect): ControlOutcome {
        val s = privileged()
        if (s != null && entry.mainProfile) {
            val r = withContext(Dispatchers.IO) {
                s.run("am start --windowingMode 5 --user ${userId(entry)} -n ${Shell.quote(entry.packageName + "/" + entry.activity)}")
            }
            if (r?.ok == true && r.out.contains("Error").not()) return ControlOutcome.Done(via(s))
        }
        val opts = ActivityOptions.makeBasic().setLaunchBounds(bounds)
        val ok = catalog.launch(entry, bounds, opts.toBundle())
        return if (ok) ControlOutcome.Done(Via.PublicApi) else ControlOutcome.Failed("launch failed")
    }

    /** Opens [entry] next to the current app (split screen) where the device supports it. */
    fun openSplit(entry: AppEntry): ControlOutcome {
        if (accessibilityOn()) global(GlobalAction.SplitScreen)
        val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER).setComponent(entry.component)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_LAUNCH_ADJACENT or Intent.FLAG_ACTIVITY_MULTIPLE_TASK)
        return if (entry.mainProfile && runCatching { app.startActivity(intent); true }.getOrDefault(false)) ControlOutcome.Done(Via.PublicApi)
        else if (catalog.launch(entry)) ControlOutcome.Done(Via.PublicApi) else ControlOutcome.Failed("launch failed")
    }

    suspend fun stopBackground(packageName: String, userId: Int = 0, confirmed: Boolean = false): ControlOutcome {
        gate(ControlAction.StopBackground, packageName, confirmed)?.let { return it }
        val s = privileged() ?: return openAppInfo(packageName)
        val r = withContext(Dispatchers.IO) { s.run(Shell.stopBackground(packageName, userId)) }
        return if (r?.ok == true) ControlOutcome.Done(via(s)) else ControlOutcome.Failed(r?.err ?: "shell error")
    }

    suspend fun forceStop(packageName: String, userId: Int = 0, confirmed: Boolean = false): ControlOutcome {
        gate(ControlAction.ForceStop, packageName, confirmed)?.let { return it }
        val s = privileged() ?: return openAppInfo(packageName)
        val r = withContext(Dispatchers.IO) { s.run(Shell.forceStop(packageName, userId)) }
        return if (r?.ok == true) ControlOutcome.Done(via(s)) else ControlOutcome.Failed(r?.err ?: "shell error")
    }

    /** Background execution (Settings › Battery › Restricted) — the closest public notion of "startup". */
    suspend fun setBackgroundAllowed(packageName: String, allowed: Boolean, userId: Int = 0, confirmed: Boolean = false): ControlOutcome {
        if (!allowed) gate(ControlAction.RestrictBackground, packageName, confirmed)?.let { return it }
        val s = privileged() ?: return openAppInfo(packageName)
        val r = withContext(Dispatchers.IO) { s.run(Shell.setBackgroundAllowed(packageName, allowed, userId)) }
        return if (r?.ok == true) ControlOutcome.Done(via(s)) else ControlOutcome.Failed(r?.err ?: "shell error")
    }

    suspend fun backgroundAllowed(packageName: String, userId: Int = 0): Boolean? {
        val s = privileged() ?: return null
        return withContext(Dispatchers.IO) { Shell.parseBackgroundMode(s.run(Shell.backgroundMode(packageName, userId))?.out) }
    }

    /** Tasks the system reports (privileged only); null without Shizuku/root. */
    suspend fun tasks(): List<StackList.TaskEntry>? {
        val s = privileged() ?: return null
        return withContext(Dispatchers.IO) { s.run(Shell.listTasks())?.out?.let { StackList.parse(it) } }
    }

    /** Stops Aura's own background work (the only app processes Android 14+ lets an app stop). */
    fun trimOwnProcesses() {
        app.getSystemService(ActivityManager::class.java).killBackgroundProcesses(app.packageName)
    }

    fun openAppInfo(packageName: String): ControlOutcome {
        val intent = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        return if (runCatching { app.startActivity(intent); true }.getOrDefault(false)) ControlOutcome.OpenedSystemScreen(SystemScreen.AppInfo)
        else ControlOutcome.Failed("app info unavailable")
    }

    fun global(action: GlobalAction): Boolean = AuraAccessibilityService.perform(action.id)

    private fun userId(entry: AppEntry): Int = entry.user.hashCode()
}
