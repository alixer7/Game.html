package com.aura.app.env

import android.app.role.RoleManager
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import com.aura.app.shell.Explanation
import com.aura.app.shell.ShellState
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityRegistry
import com.aura.core.system.capability.CapabilityText
import com.aura.core.system.capability.GrantRoute
import com.aura.core.system.privileged.ShizukuManager

/**
 * Asks Android for a capability the way Android allows it: the runtime permission dialog, the
 * role request, or (after Aura explains why) the system settings screen where the user turns it
 * on. Permissions the user has refused for good are sent to Aura's App info page instead of a
 * prompt Android would no longer show. Root is never requested from here: it is turned on in
 * Settings by the user.
 */
class CapabilityRequester(
    private val activity: ComponentActivity,
    private val registry: CapabilityRegistry,
    private val shizuku: ShizukuManager,
    private val shell: ShellState,
) {
    private val asked = activity.getSharedPreferences("aura.permissions", 0)
    private val permissionLauncher = activity.registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { registry.refresh() }
    private val activityLauncher = activity.registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { registry.refresh() }

    /** [explained]: the user has just read what it is for, so no explanation comes in between. */
    fun request(capability: Capability, explained: Boolean = false) {
        val info = registry.info(capability)
        if (info.granted) return
        val status = info.status
        if (status is CapStatus.Unavailable) {
            shell.message = activity.getString(CapabilityText.unavailable(status.reason))
            return
        }
        when (val route = info.route) {
            is GrantRoute.Runtime -> {
                val missing = registry.missingPermissions(capability)
                val refusedForGood = missing.any { p -> asked.getBoolean(p, false) && !activity.shouldShowRequestPermissionRationale(p) }
                if (refusedForGood) {
                    explain(capability, restricted = false) { openAppDetails() }
                } else {
                    asked.edit().apply { missing.forEach { putBoolean(it, true) } }.apply()
                    permissionLauncher.launch(missing.toTypedArray())
                }
            }
            is GrantRoute.Role -> {
                val roles = activity.getSystemService(RoleManager::class.java)
                runCatching { activityLauncher.launch(roles.createRequestRoleIntent(route.role)) }
                    .onFailure { openSystemDefaults() }
            }
            is GrantRoute.SystemSettings -> {
                val open = { openSettings(route) }
                if (explained) open() else explain(capability, route.restrictedSettingHint, open)
            }
            GrantRoute.ShizukuPrompt -> {
                // Shizuku shows its own permission dialog when it is running; otherwise the
                // permissions page explains how to start it.
                if (!shizuku.requestPermission()) shell.navigate(AuraDestination.Permissions, capability.key)
            }
            GrantRoute.RootPrompt -> shell.navigate(AuraDestination.Permissions, capability.key)
            null -> shell.navigate(AuraDestination.Permissions, capability.key)
        }
    }

    private fun openSettings(route: GrantRoute.SystemSettings) {
        val ok = runCatching { activityLauncher.launch(route.intent) }.isSuccess ||
            route.fallback?.let { runCatching { activityLauncher.launch(it) }.isSuccess } == true
        if (!ok) openAppDetails()
    }

    private fun explain(capability: Capability, restricted: Boolean, proceed: () -> Unit) {
        shell.explanation = Explanation(capability, restricted, appInfo = ::openAppDetails) { shell.explanation = null; proceed() }
    }

    private fun openAppDetails() {
        runCatching { activityLauncher.launch(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${activity.packageName}"))) }
    }

    private fun openSystemDefaults() {
        runCatching { activityLauncher.launch(Intent(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)) }
    }
}
