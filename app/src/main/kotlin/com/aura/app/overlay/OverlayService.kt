package com.aura.app.overlay

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.IBinder
import com.aura.app.auraGraph
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.AuraLinks
import com.aura.launcher.R
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import com.aura.feature.edge.R as EdgeR

/** What Aura shows above other apps as an app overlay ("Display over other apps"). */
enum class OverlayReason { EdgePanel, Luma }

/**
 * Keeps Aura running while it shows windows above other apps as app overlays, with one quiet
 * notification that says what is shown and can turn each off. When Aura's accessibility service
 * hosts the windows instead, Android keeps Aura running for it and this service does not run.
 * The windows belong to their managers; this service only holds the notification.
 */
class OverlayService : Service() {
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_EDGE_OFF -> auraGraph.config.update { it.copy(edgePanel = it.edgePanel.copy(enabled = false)) }
            ACTION_LUMA_OFF -> auraGraph.config.update { it.copy(luma = it.luma.copy(floating = false)) }
        }
        // Started with startForegroundService(): go to the foreground first, even when about to stop.
        val foreground = runCatching {
            startForeground(NOTIFICATION_ID, notification(active.value), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        }.isSuccess
        // After a restart by the system the managers have not decided yet: they hold or release
        // the service once the configuration is loaded.
        if (!foreground || (active.value.isEmpty() && intent != null)) {
            stopSelf()
            return START_NOT_STICKY
        }
        return START_STICKY
    }

    private fun notification(reasons: Set<OverlayReason>): Notification {
        val nm = getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CHANNEL) == null) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL, getString(R.string.overlay_channel), NotificationManager.IMPORTANCE_LOW).apply { setShowBadge(false) },
            )
        }
        val edge = OverlayReason.EdgePanel in reasons
        val luma = OverlayReason.Luma in reasons
        val (title, text) = when {
            edge && luma -> getString(R.string.overlay_both_title) to getString(R.string.overlay_both_text)
            luma -> getString(R.string.overlay_luma_title) to getString(R.string.overlay_luma_text)
            edge -> getString(EdgeR.string.edge_service_title) to getString(EdgeR.string.edge_service_text)
            else -> getString(R.string.overlay_both_title) to getString(R.string.overlay_starting)
        }
        val open = if (edge || !luma) AuraLinks.pending(this, AuraDestination.EdgePanelSettings)
        else AuraLinks.pending(this, AuraDestination.Settings, "luma", requestCode = REQUEST_LUMA_SETTINGS)
        return Notification.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_aura)
            .setContentTitle(title)
            .setContentText(text)
            .setStyle(Notification.BigTextStyle().bigText(text))
            .setContentIntent(open)
            .apply {
                if (edge) addAction(action(ACTION_EDGE_OFF, getString(if (luma) R.string.overlay_edge_off else EdgeR.string.edge_service_off), 1))
                if (luma) addAction(action(ACTION_LUMA_OFF, getString(R.string.overlay_luma_off), 2))
            }
            .setOngoing(true)
            .setCategory(Notification.CATEGORY_SERVICE)
            .setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
            .build()
    }

    private fun action(name: String, label: String, requestCode: Int): Notification.Action {
        val intent = PendingIntent.getService(this, requestCode, Intent(this, OverlayService::class.java).setAction(name), PendingIntent.FLAG_IMMUTABLE)
        return Notification.Action.Builder(null, label, intent).build()
    }

    companion object {
        private const val CHANNEL = "overlays"
        private const val NOTIFICATION_ID = 4107
        private const val REQUEST_LUMA_SETTINGS = 4108
        private const val ACTION_EDGE_OFF = "com.aura.action.EDGE_OFF"
        private const val ACTION_LUMA_OFF = "com.aura.action.LUMA_FLOAT_OFF"

        private val active = MutableStateFlow<Set<OverlayReason>>(emptySet())

        /** What the service currently keeps running for. */
        val reasons: StateFlow<Set<OverlayReason>> = active.asStateFlow()

        /**
         * Holds the service for [reason] or releases it. Any change that leaves a reason (re)starts
         * it, which also brings its notification up to date, so releasing one of two drops it from
         * the text; releasing the last reason stops it. Returns false when Android refused to start
         * it; the overlay windows keep Aura running until then.
         */
        fun hold(context: Context, reason: OverlayReason, on: Boolean): Boolean {
            val next = if (on) active.value + reason else active.value - reason
            active.value = next
            if (next.isEmpty()) {
                runCatching { context.stopService(Intent(context, OverlayService::class.java)) }
                return true
            }
            return runCatching { context.startForegroundService(Intent(context, OverlayService::class.java)) }.isSuccess
        }
    }
}
