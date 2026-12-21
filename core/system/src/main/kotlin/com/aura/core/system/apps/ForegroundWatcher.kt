package com.aura.core.system.apps

import android.app.AppOpsManager
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.Context
import android.os.Process
import com.aura.core.system.tasks.AuraAccessibilityService
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

/**
 * Tells whether an app actually came to the front after Aura asked Android to open it. Android
 * may refuse to start another app's screen from the background without saying so; this lets
 * Luma report that honestly instead of claiming the app opened.
 *
 * Two sources, best first: window changes from Aura's accessibility service, then "app resumed"
 * events from usage access. With neither, [canTell] is false and [awaitFront] answers null.
 */
class ForegroundWatcher(context: Context) {
    private val app = context.applicationContext
    private val usage = app.getSystemService(UsageStatsManager::class.java)
    private val appOps = app.getSystemService(AppOpsManager::class.java)

    fun canTell(): Boolean = AuraAccessibilityService.connected.value || usageAccess()

    /**
     * Waits until [packageName] is in front, at most [timeoutMs]. True when it came up after
     * [sinceMs], false when it did not, null when Aura cannot tell.
     */
    suspend fun awaitFront(packageName: String, sinceMs: Long, timeoutMs: Long = 3_000): Boolean? {
        if (AuraAccessibilityService.connected.value) {
            return withTimeoutOrNull(timeoutMs) { AuraAccessibilityService.front.first { it == packageName } } != null
        }
        if (!usageAccess()) return null
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) {
            if (resumedSince(packageName, sinceMs)) return true
            delay(250)
        }
        return resumedSince(packageName, sinceMs)
    }

    private suspend fun resumedSince(packageName: String, sinceMs: Long): Boolean = withContext(Dispatchers.IO) {
        val events = runCatching { usage.queryEvents(sinceMs - 500, System.currentTimeMillis() + 1_000) }.getOrNull() ?: return@withContext false
        val e = UsageEvents.Event()
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            if (e.eventType == UsageEvents.Event.ACTIVITY_RESUMED && e.packageName == packageName) return@withContext true
        }
        false
    }

    private fun usageAccess(): Boolean = runCatching {
        appOps.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), app.packageName) == AppOpsManager.MODE_ALLOWED
    }.getOrDefault(false)
}
