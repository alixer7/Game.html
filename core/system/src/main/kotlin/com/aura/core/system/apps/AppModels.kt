package com.aura.core.system.apps

import android.content.ComponentName
import android.os.UserHandle

/** Aura's own app categories (Library "Categories" presentation and spaces). */
enum class AppCategory { Communication, Social, Media, Photos, Games, Productivity, Tools, Travel, News, Shopping, Finance, Health, Education, System, Other }

/**
 * A launchable activity in a user profile. [key] identifies it in configuration: `package/activity`
 * in the main profile and `package/activity@serial` in work or private profiles.
 */
data class AppEntry(
    val packageName: String,
    val activity: String,
    val label: String,
    val user: UserHandle,
    val userSerial: Long,
    val mainProfile: Boolean,
    val category: AppCategory,
    val installedMs: Long,
    val updatedMs: Long,
    val system: Boolean,
    /** Paused by the user (Digital Wellbeing) or the profile is turned off. */
    val suspended: Boolean,
) {
    val component: ComponentName get() = ComponentName(packageName, activity)
    val key: String get() = if (mainProfile) "$packageName/$activity" else "$packageName/$activity@$userSerial"

    /** Config entries may name just the package or the package and activity. */
    fun matches(configKey: String): Boolean =
        configKey == key || configKey == packageName || (mainProfile && configKey == "$packageName/$activity")
}

data class AppUsage(val packageName: String, val foregroundMs: Long, val lastUsedMs: Long, val launches: Int)
