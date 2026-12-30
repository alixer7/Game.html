package com.aura.core.system.capability

import android.Manifest
import android.app.AppOpsManager
import android.app.NotificationManager
import android.app.role.RoleManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.content.pm.PackageManager
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.PowerManager
import android.os.Process
import android.provider.Settings
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import com.aura.core.assistant.exec.CapabilityChecker
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.system.privileged.RootShell
import com.aura.core.system.privileged.ShizukuManager
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** Groups shown in the permission center and onboarding. */
enum class CapabilityGroup { Launcher, Communication, Assistant, System, Storage, Advanced }

/**
 * Every optional ability Aura can be given. Aura works without any of them; each one unlocks the
 * features listed in its description (strings `cap_<key>_title|why|enables`).
 */
enum class Capability(val key: String, val group: CapabilityGroup) {
    HomeRole("home", CapabilityGroup.Launcher),
    PostNotifications("post_notifications", CapabilityGroup.Launcher),
    DialerRole("dialer", CapabilityGroup.Communication),
    SmsRole("sms", CapabilityGroup.Communication),
    Contacts("contacts", CapabilityGroup.Communication),
    CallLog("call_log", CapabilityGroup.Communication),
    Phone("phone", CapabilityGroup.Communication),
    Sms("sms_permission", CapabilityGroup.Communication),
    Microphone("microphone", CapabilityGroup.Assistant),
    Overlay("overlay", CapabilityGroup.Assistant),
    AssistantRole("assistant", CapabilityGroup.Assistant),
    NotificationAccess("notification_access", CapabilityGroup.Assistant),
    Calendar("calendar", CapabilityGroup.Assistant),
    Location("location", CapabilityGroup.Assistant),
    UsageAccess("usage_access", CapabilityGroup.System),
    Accessibility("accessibility", CapabilityGroup.System),
    NotificationPolicy("notification_policy", CapabilityGroup.System),
    WriteSettings("write_settings", CapabilityGroup.System),
    BatteryUnrestricted("battery_unrestricted", CapabilityGroup.System),
    AllFiles("all_files", CapabilityGroup.Storage),
    Media("media", CapabilityGroup.Storage),
    Shizuku("shizuku", CapabilityGroup.Advanced),
    Root("root", CapabilityGroup.Advanced),
}

sealed interface CapStatus {
    data object Granted : CapStatus
    /** Can be granted; [canAsk] is false when the system will no longer show a prompt. */
    data class Missing(val canAsk: Boolean = true) : CapStatus
    /** Not possible on this device (feature absent, app missing, Android version). */
    data class Unavailable(val reason: String) : CapStatus
}

/** How the user grants a capability. */
sealed interface GrantRoute {
    data class Runtime(val permissions: List<String>) : GrantRoute
    data class Role(val role: String) : GrantRoute
    data class SystemSettings(val intent: Intent, val fallback: Intent? = null, val restrictedSettingHint: Boolean = false) : GrantRoute
    data object ShizukuPrompt : GrantRoute
    data object RootPrompt : GrantRoute
}

data class CapabilityInfo(val capability: Capability, val status: CapStatus, val route: GrantRoute?) {
    val granted: Boolean get() = status == CapStatus.Granted
}

/**
 * Reports the real state of every capability. States are re-read on [refresh] (call it when Aura
 * returns to the foreground, since most are changed in system screens).
 */
class CapabilityRegistry(
    context: Context,
    private val shizuku: ShizukuManager,
    private val rootEnabled: () -> Boolean,
    private val rootGranted: () -> Boolean,
    private val accessibilityService: ComponentName,
    private val notificationListener: ComponentName,
) : CapabilityChecker {
    private val app = context.applicationContext
    private val pkg = app.packageName
    private val roles = app.getSystemService(RoleManager::class.java)
    private val _state = MutableStateFlow<Map<Capability, CapabilityInfo>>(emptyMap())
    val state: StateFlow<Map<Capability, CapabilityInfo>> = _state.asStateFlow()

    init { refresh() }

    fun refresh(): Map<Capability, CapabilityInfo> =
        Capability.entries.associateWith { evaluate(it) }.also { _state.value = it }

    fun info(c: Capability): CapabilityInfo = _state.value[c] ?: evaluate(c)

    fun has(c: Capability): Boolean = evaluate(c).granted

    /**
     * Whether Aura came from a file rather than a store. Android 13 and later then keep some switches
     * ("restricted settings") closed until the user opens them on Aura's App info page.
     */
    private val sideloaded: Boolean by lazy {
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && runCatching {
            app.packageManager.getInstallSourceInfo(pkg).packageSource in listOf(PackageInstaller.PACKAGE_SOURCE_LOCAL_FILE, PackageInstaller.PACKAGE_SOURCE_DOWNLOADED_FILE)
        }.getOrDefault(false)
    }

    /** Runtime permissions declared for [c] that are still denied. */
    fun missingPermissions(c: Capability): List<String> =
        (evaluate(c).route as? GrantRoute.Runtime)?.permissions?.filter { !granted(it) } ?: emptyList()

    private fun evaluate(c: Capability): CapabilityInfo =
        runCatching { evaluateUnsafe(c) }.getOrElse { CapabilityInfo(c, CapStatus.Unavailable("error"), null) }

    private fun evaluateUnsafe(c: Capability): CapabilityInfo = when (c) {
        Capability.HomeRole -> role(c, RoleManager.ROLE_HOME)
        Capability.DialerRole -> role(c, RoleManager.ROLE_DIALER)
        Capability.SmsRole -> role(c, RoleManager.ROLE_SMS)
        // An app may not ask for this role with a dialog; Android's own screen for it does.
        Capability.AssistantRole -> if (!roles.isRoleAvailable(RoleManager.ROLE_ASSISTANT)) {
            CapabilityInfo(c, CapStatus.Unavailable("role_unavailable"), null)
        } else {
            settings(c, roles.isRoleHeld(RoleManager.ROLE_ASSISTANT), Intent(Settings.ACTION_VOICE_INPUT_SETTINGS), Intent(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS))
        }
        Capability.PostNotifications -> runtime(c, listOf(Manifest.permission.POST_NOTIFICATIONS))
        Capability.Contacts -> runtime(c, listOf(Manifest.permission.READ_CONTACTS, Manifest.permission.WRITE_CONTACTS))
        Capability.CallLog -> runtime(c, listOf(Manifest.permission.READ_CALL_LOG, Manifest.permission.WRITE_CALL_LOG))
        Capability.Phone -> runtime(c, listOf(Manifest.permission.CALL_PHONE, Manifest.permission.READ_PHONE_STATE))
        Capability.Sms -> runtime(c, listOf(Manifest.permission.SEND_SMS, Manifest.permission.READ_SMS, Manifest.permission.RECEIVE_SMS, Manifest.permission.RECEIVE_MMS))
        Capability.Microphone -> runtime(c, listOf(Manifest.permission.RECORD_AUDIO))
        Capability.Calendar -> runtime(c, listOf(Manifest.permission.READ_CALENDAR, Manifest.permission.WRITE_CALENDAR))
        Capability.Location -> runtime(c, listOf(Manifest.permission.ACCESS_COARSE_LOCATION))
        Capability.Media -> runtime(c, buildList {
            add(Manifest.permission.READ_MEDIA_IMAGES); add(Manifest.permission.READ_MEDIA_VIDEO); add(Manifest.permission.READ_MEDIA_AUDIO)
        })
        Capability.Overlay -> settings(c, Settings.canDrawOverlays(app), packageIntent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION))
        Capability.NotificationAccess -> settings(
            c, NotificationManagerCompat.getEnabledListenerPackages(app).contains(pkg),
            Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS)
                .putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, notificationListener.flattenToString()),
            fallback = Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS), restricted = sideloaded,
        )
        Capability.UsageAccess -> settings(c, usageAccess(), packageIntent(Settings.ACTION_USAGE_ACCESS_SETTINGS), Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))
        Capability.Accessibility -> settings(c, accessibilityEnabled(), Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS), restricted = sideloaded)
        Capability.NotificationPolicy -> settings(
            c, app.getSystemService(NotificationManager::class.java).isNotificationPolicyAccessGranted,
            Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS),
        )
        Capability.WriteSettings -> settings(c, Settings.System.canWrite(app), packageIntent(Settings.ACTION_MANAGE_WRITE_SETTINGS))
        Capability.BatteryUnrestricted -> settings(
            c, app.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(pkg),
            packageIntent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS), Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS),
        )
        // The overload with a path reads the same app-op without looking up the user's storage
        // volumes first (which can fail before external storage is mounted).
        Capability.AllFiles -> settings(
            c, runCatching { Environment.isExternalStorageManager(Environment.getExternalStorageDirectory()) }.getOrDefault(false),
            packageIntent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION), Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION),
        )
        Capability.Shizuku -> CapabilityInfo(c, when (val s = shizuku.status.value) {
            is ShizukuManager.Status.Ready -> CapStatus.Granted
            is ShizukuManager.Status.PermissionRequired -> CapStatus.Missing(s.canAsk)
            ShizukuManager.Status.NotRunning -> CapStatus.Missing(canAsk = false)
            ShizukuManager.Status.NotInstalled -> CapStatus.Unavailable("shizuku_not_installed")
            is ShizukuManager.Status.Unsupported -> CapStatus.Unavailable("shizuku_too_old")
        }, GrantRoute.ShizukuPrompt)
        Capability.Root -> CapabilityInfo(c, when {
            rootEnabled() && rootGranted() -> CapStatus.Granted
            RootShell.suPresent() -> CapStatus.Missing()
            else -> CapStatus.Unavailable("no_root")
        }, GrantRoute.RootPrompt)
    }

    private fun role(c: Capability, role: String): CapabilityInfo {
        if (!roles.isRoleAvailable(role)) return CapabilityInfo(c, CapStatus.Unavailable("role_unavailable"), null)
        return CapabilityInfo(c, if (roles.isRoleHeld(role)) CapStatus.Granted else CapStatus.Missing(), GrantRoute.Role(role))
    }

    private fun runtime(c: Capability, permissions: List<String>): CapabilityInfo {
        val missing = permissions.filter { !granted(it) }
        return CapabilityInfo(c, if (missing.isEmpty()) CapStatus.Granted else CapStatus.Missing(), GrantRoute.Runtime(permissions))
    }

    private fun settings(c: Capability, granted: Boolean, intent: Intent, fallback: Intent? = null, restricted: Boolean = false) =
        CapabilityInfo(c, if (granted) CapStatus.Granted else CapStatus.Missing(), GrantRoute.SystemSettings(intent, fallback, restricted))

    private fun packageIntent(action: String) = Intent(action, Uri.parse("package:$pkg"))

    private fun granted(permission: String) = ContextCompat.checkSelfPermission(app, permission) == PackageManager.PERMISSION_GRANTED

    private fun usageAccess(): Boolean {
        val ops = app.getSystemService(AppOpsManager::class.java)
        val mode = ops.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), pkg)
        return if (mode == AppOpsManager.MODE_DEFAULT) granted(Manifest.permission.PACKAGE_USAGE_STATS) else mode == AppOpsManager.MODE_ALLOWED
    }

    private fun accessibilityEnabled(): Boolean {
        val enabled = Settings.Secure.getString(app.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES) ?: return false
        return enabled.split(':').any { ComponentName.unflattenFromString(it) == accessibilityService }
    }

    private val hasTorch: Boolean by lazy {
        runCatching {
            val cm = app.getSystemService(CameraManager::class.java)
            cm.cameraIdList.any { cm.getCameraCharacteristics(it).get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true }
        }.getOrDefault(false)
    }

    /** Maps the assistant's capability names to device state. */
    override fun check(capability: String): CapabilityState = when (capability) {
        "phone.call" -> state(Capability.Phone)
        "sms.send" -> state(Capability.Sms)
        "contacts.read" -> state(Capability.Contacts)
        "storage.read" -> if (has(Capability.AllFiles) || has(Capability.Media)) CapabilityState.Available else CapabilityState.NeedsPermission
        "storage.all" -> state(Capability.AllFiles)
        "shizuku" -> state(Capability.Shizuku)
        "camera.torch" -> if (hasTorch) CapabilityState.Available else CapabilityState.Unavailable
        "notification.policy" -> state(Capability.NotificationPolicy)
        "accessibility.global_action", "accessibility.screen" -> state(Capability.Accessibility)
        "notifications.read" -> state(Capability.NotificationAccess)
        "sms.read" -> state(Capability.Sms)
        "calllog.read" -> state(Capability.CallLog)
        "calendar.read", "calendar.write" -> state(Capability.Calendar)
        "settings.write" -> state(Capability.WriteSettings)
        "usage.access" -> state(Capability.UsageAccess)
        "location" -> state(Capability.Location)
        "overlay" -> state(Capability.Overlay)
        else -> CapabilityState.Available
    }

    private fun state(c: Capability): CapabilityState = when (evaluate(c).status) {
        CapStatus.Granted -> CapabilityState.Available
        is CapStatus.Missing -> CapabilityState.NeedsPermission
        is CapStatus.Unavailable -> CapabilityState.Unavailable
    }

    companion object {
        val isSdk34 get() = Build.VERSION.SDK_INT >= 34
    }
}
