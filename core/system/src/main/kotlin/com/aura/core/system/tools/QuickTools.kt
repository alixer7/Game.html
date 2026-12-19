package com.aura.core.system.tools

import android.app.NotificationManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.media.AudioManager
import android.os.Handler
import android.os.Looper
import android.provider.AlarmClock
import android.provider.Settings
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.system.capability.Capability
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.core.system.tasks.GlobalAction
import com.aura.core.system.tasks.TaskController
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** What happened when a tool ran; callers show the matching feedback or follow-up. */
sealed interface ToolOutcome {
    data object Done : ToolOutcome
    /** A system panel or screen was opened for the user to finish there. */
    data object OpenedSystemUi : ToolOutcome
    /** The tool lives inside Aura: the caller navigates. */
    data class Navigate(val destination: AuraDestination, val argument: String? = null) : ToolOutcome
    data class NeedsCapability(val capability: Capability) : ToolOutcome
    /** [reason]: "no_flash", "no_app", "failed". */
    data class Unavailable(val reason: String) : ToolOutcome
}

/**
 * Runs Aura's quick tools with public APIs only. Tools that need the accessibility service (lock,
 * screenshot, recents, split screen, shades) report [ToolOutcome.NeedsCapability] when it is off;
 * Do Not Disturb needs notification-policy access. Shared by the Quick Settings tile, the edge
 * panel, the home menu, widgets and Luma.
 */
class QuickTools(context: Context, private val tasks: TaskController) {
    private val app = context.applicationContext
    private val camera = app.getSystemService(CameraManager::class.java)
    private val notifications = app.getSystemService(NotificationManager::class.java)
    private val audio = app.getSystemService(AudioManager::class.java)
    private val torchCamera: String? = runCatching {
        camera.cameraIdList.firstOrNull { id ->
            val c = camera.getCameraCharacteristics(id)
            c.get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true && c.get(CameraCharacteristics.LENS_FACING) == CameraCharacteristics.LENS_FACING_BACK
        } ?: camera.cameraIdList.firstOrNull { camera.getCameraCharacteristics(it).get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true }
    }.getOrNull()

    private val _torch = MutableStateFlow<Boolean?>(if (torchCamera == null) null else false)
    /** Torch state as reported by the camera service; null when the device has no flash. */
    val torchOn: StateFlow<Boolean?> = _torch.asStateFlow()

    private val _dnd = MutableStateFlow(dndActive())
    val dndOn: StateFlow<Boolean> = _dnd.asStateFlow()

    private val torchCallback = object : CameraManager.TorchCallback() {
        override fun onTorchModeChanged(cameraId: String, enabled: Boolean) {
            if (cameraId == torchCamera) _torch.value = enabled
        }
        override fun onTorchModeUnavailable(cameraId: String) {
            if (cameraId == torchCamera) _torch.value = false
        }
    }
    private val dndReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) { _dnd.value = dndActive() }
    }
    private var started = false

    fun start() {
        if (started) return
        started = true
        if (torchCamera != null) runCatching { camera.registerTorchCallback(torchCallback, Handler(Looper.getMainLooper())) }
        app.registerReceiver(dndReceiver, IntentFilter(NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED), Context.RECEIVER_NOT_EXPORTED)
        _dnd.value = dndActive()
    }

    fun stop() {
        if (!started) return
        started = false
        runCatching { camera.unregisterTorchCallback(torchCallback) }
        runCatching { app.unregisterReceiver(dndReceiver) }
    }

    private fun dndActive(): Boolean = runCatching { notifications.currentInterruptionFilter > NotificationManager.INTERRUPTION_FILTER_ALL }.getOrDefault(false)

    /** Whether the tool can run right now without asking for anything first. */
    fun ready(tool: QuickToolId): Boolean = when (tool) {
        QuickToolId.Flashlight -> torchCamera != null
        QuickToolId.LockScreen, QuickToolId.Screenshot, QuickToolId.Recents, QuickToolId.SplitScreen,
        QuickToolId.NotificationShade, QuickToolId.QuickSettingsShade -> AuraAccessibilityService.connected.value
        QuickToolId.DoNotDisturb -> notifications.isNotificationPolicyAccessGranted
        QuickToolId.NfcPanel -> app.packageManager.hasSystemFeature(PackageManager.FEATURE_NFC)
        else -> true
    }

    /** On/off state for tools that have one; null for one-shot tools. */
    fun state(tool: QuickToolId): Boolean? = when (tool) {
        QuickToolId.Flashlight -> _torch.value
        QuickToolId.DoNotDisturb -> _dnd.value
        else -> null
    }

    /** Runs [tool]. [ui] should be an Activity when one is available (panels open on top of it). */
    suspend fun run(tool: QuickToolId, ui: Context = app): ToolOutcome = when (tool) {
        QuickToolId.Flashlight -> {
            val id = torchCamera
            if (id == null) ToolOutcome.Unavailable("no_flash")
            else runCatching { camera.setTorchMode(id, _torch.value != true) }.fold({ ToolOutcome.Done }, { ToolOutcome.Unavailable("failed") })
        }
        QuickToolId.LockScreen -> global(GlobalAction.LockScreen)
        QuickToolId.Screenshot -> global(GlobalAction.Screenshot)
        QuickToolId.Recents -> global(GlobalAction.Recents)
        QuickToolId.SplitScreen -> global(GlobalAction.SplitScreen)
        QuickToolId.NotificationShade -> global(GlobalAction.Notifications)
        QuickToolId.QuickSettingsShade -> global(GlobalAction.QuickSettings)
        QuickToolId.InternetPanel -> open(ui, Intent(Settings.Panel.ACTION_INTERNET_CONNECTIVITY))
        QuickToolId.NfcPanel -> if (!ready(tool)) ToolOutcome.Unavailable("no_nfc") else open(ui, Intent(Settings.Panel.ACTION_NFC))
        QuickToolId.VolumePanel -> runCatching {
            // Shows the system volume slider without changing the level.
            audio.adjustStreamVolume(AudioManager.STREAM_MUSIC, AudioManager.ADJUST_SAME, AudioManager.FLAG_SHOW_UI)
        }.fold({ ToolOutcome.Done }, { open(ui, Intent(Settings.Panel.ACTION_VOLUME)) })
        QuickToolId.Timer -> open(ui, Intent(AlarmClock.ACTION_SHOW_TIMERS))
        QuickToolId.DoNotDisturb -> if (!notifications.isNotificationPolicyAccessGranted) ToolOutcome.NeedsCapability(Capability.NotificationPolicy) else runCatching {
            notifications.setInterruptionFilter(if (dndActive()) NotificationManager.INTERRUPTION_FILTER_ALL else NotificationManager.INTERRUPTION_FILTER_PRIORITY)
            _dnd.value = dndActive()
        }.fold({ ToolOutcome.Done }, { ToolOutcome.Unavailable("failed") })
        QuickToolId.AppInfo -> {
            val pkg = tasks.currentApp()?.takeIf { it != app.packageName }
            if (pkg == null) ToolOutcome.NeedsCapability(Capability.UsageAccess)
            else { tasks.openAppInfo(pkg); ToolOutcome.OpenedSystemUi }
        }
        QuickToolId.Notes -> ToolOutcome.Navigate(AuraDestination.QuickTools, "note")
        QuickToolId.Brightness -> ToolOutcome.Navigate(AuraDestination.QuickTools, "brightness")
        QuickToolId.TaskManager -> ToolOutcome.Navigate(AuraDestination.TaskManager)
        QuickToolId.Luma -> ToolOutcome.Navigate(AuraDestination.Luma)
        // Callers that host the panel open it directly; otherwise its settings page shows how to turn it on.
        QuickToolId.EdgePanel -> ToolOutcome.Navigate(AuraDestination.EdgePanelSettings)
    }

    private fun global(action: GlobalAction): ToolOutcome =
        if (!AuraAccessibilityService.connected.value) ToolOutcome.NeedsCapability(Capability.Accessibility)
        else if (tasks.global(action)) ToolOutcome.Done else ToolOutcome.Unavailable("failed")

    private fun open(ui: Context, intent: Intent): ToolOutcome {
        if (ui === app || ui !is android.app.Activity) intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        return runCatching { ui.startActivity(intent) }.fold({ ToolOutcome.OpenedSystemUi }, { ToolOutcome.Unavailable("no_app") })
    }

    /** Screen brightness 0..1 from system settings (readable without permission). */
    fun brightness(): Float? = runCatching { Settings.System.getInt(app.contentResolver, Settings.System.SCREEN_BRIGHTNESS) / 255f }.getOrNull()

    /** Writes system brightness; needs "Modify system settings". Returns false when not allowed. */
    fun setBrightness(level: Float): Boolean {
        if (!Settings.System.canWrite(app)) return false
        return runCatching {
            Settings.System.putInt(app.contentResolver, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_MANUAL)
            Settings.System.putInt(app.contentResolver, Settings.System.SCREEN_BRIGHTNESS, (level.coerceIn(0.01f, 1f) * 255).toInt())
        }.isSuccess
    }
}
