package com.aura.core.system.apps

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.ActivityNotFoundException
import androidx.core.app.NotificationCompat
import com.aura.core.system.R
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/**
 * Opens apps for Luma and checks they really came to the front.
 *
 * Android lets Aura start another app from the background only in some situations (Aura is the
 * home app, its accessibility service is on, one of its windows is on screen); otherwise the
 * request is silently dropped. So after asking, [open] waits for the app to appear. If Android
 * dropped it, Aura posts a notification the user can tap to open the app (a tap is always
 * allowed) and reports [Outcome.Blocked], so Luma can say what happened.
 */
class AppOpener(context: Context, private val catalog: AppCatalog, private val watcher: ForegroundWatcher) {
    private val app = context.applicationContext
    private val nm = app.getSystemService(NotificationManager::class.java)

    enum class Outcome {
        /** The app is in front. */
        Opened,
        /** Android accepted the request; Aura has no way to see the screen to confirm. */
        Unconfirmed,
        /** Android dropped the request; a tap-to-open notification was posted. */
        Blocked,
        /** The app could not be started at all (removed, disabled). */
        Failed,
    }

    suspend fun open(entry: AppEntry): Outcome {
        val since = System.currentTimeMillis()
        val started = withContext(Dispatchers.Main.immediate) { catalog.launch(entry) }
        if (!started) return Outcome.Failed
        return when (watcher.awaitFront(entry.packageName, since)) {
            true -> Outcome.Opened
            null -> Outcome.Unconfirmed
            false -> {
                postTapToOpen(entry)
                Outcome.Blocked
            }
        }
    }

    /**
     * Starts [intent] (a deep link, a search, a share) in another app with the same checks as
     * [open]: [Outcome.Blocked] with a tap-to-continue notification when Android dropped it.
     * [label] names the app in that notification.
     */
    suspend fun start(intent: Intent, label: String): Outcome {
        val target = Intent(intent).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        val pkg = target.`package` ?: target.component?.packageName
            ?: app.packageManager.resolveActivity(target, PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_DEFAULT_ONLY.toLong()))?.activityInfo?.packageName
        val since = System.currentTimeMillis()
        val started = withContext(Dispatchers.Main.immediate) {
            try { app.startActivity(target); true } catch (_: ActivityNotFoundException) { false } catch (_: SecurityException) { false }
        }
        if (!started) return Outcome.Failed
        // The chooser and the resolver belong to Android: nothing to wait for.
        if (pkg == null || pkg == "android") return Outcome.Unconfirmed
        return when (watcher.awaitFront(pkg, since)) {
            true -> Outcome.Opened
            null -> Outcome.Unconfirmed
            false -> {
                postTapToOpen(target, pkg.hashCode() xor target.dataString.hashCode(), label)
                Outcome.Blocked
            }
        }
    }

    private fun postTapToOpen(entry: AppEntry) {
        if (!entry.mainProfile) return
        val launch = Intent(Intent.ACTION_MAIN)
            .addCategory(Intent.CATEGORY_LAUNCHER)
            .setComponent(entry.component)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_RESET_TASK_IF_NEEDED)
        postTapToOpen(launch, entry.key.hashCode(), entry.label)
    }

    private fun postTapToOpen(launch: Intent, id: Int, label: String) {
        if (nm.getNotificationChannel(CHANNEL) == null) {
            nm.createNotificationChannel(NotificationChannel(CHANNEL, app.getString(R.string.luma_channel), NotificationManager.IMPORTANCE_HIGH))
        }
        val pi = PendingIntent.getActivity(app, id, launch, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val n = NotificationCompat.Builder(app, CHANNEL)
            .setSmallIcon(R.drawable.aura_ic_stat_luma)
            .setContentTitle(app.getString(R.string.luma_tap_to_open, label))
            .setContentText(app.getString(R.string.luma_tap_to_open_body))
            .setContentIntent(pi)
            .setAutoCancel(true)
            .setTimeoutAfter(60_000)
            .setCategory(NotificationCompat.CATEGORY_RECOMMENDATION)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .build()
        runCatching { nm.notify(NOTIFY_TAG, id, n) }
    }

    companion object {
        const val CHANNEL = "aura.luma"
        private const val NOTIFY_TAG = "luma.open"
    }
}
