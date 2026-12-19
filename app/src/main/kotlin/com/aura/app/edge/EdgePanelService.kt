package com.aura.app.edge

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.IBinder
import com.aura.launcher.R
import com.aura.app.auraGraph
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.AuraLinks
import com.aura.feature.edge.R as EdgeR

/**
 * Keeps Aura running while the edge panel is shown as an app overlay, with a quiet notification
 * that says so and can turn the panel off. When Aura's accessibility service hosts the panel
 * instead, Android keeps Aura running for it and neither this service nor the notification exists.
 * The windows themselves belong to [EdgePanelManager]; this service only holds the notification.
 */
class EdgePanelService : Service() {
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_TURN_OFF) {
            auraGraph.config.update { it.copy(edgePanel = it.edgePanel.copy(enabled = false)) }
            stopSelf()
            return START_NOT_STICKY
        }
        startForeground(NOTIFICATION_ID, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        return START_STICKY
    }

    private fun notification(): Notification {
        val nm = getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CHANNEL) == null) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL, getString(EdgeR.string.edge_service_channel), NotificationManager.IMPORTANCE_LOW).apply { setShowBadge(false) },
            )
        }
        val off = PendingIntent.getService(this, 1, Intent(this, EdgePanelService::class.java).setAction(ACTION_TURN_OFF), PendingIntent.FLAG_IMMUTABLE)
        val text = getString(EdgeR.string.edge_service_text)
        return Notification.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_aura)
            .setContentTitle(getString(EdgeR.string.edge_service_title))
            .setContentText(text)
            .setStyle(Notification.BigTextStyle().bigText(text))
            .setContentIntent(AuraLinks.pending(this, AuraDestination.EdgePanelSettings))
            .addAction(Notification.Action.Builder(null, getString(EdgeR.string.edge_service_off), off).build())
            .setOngoing(true)
            .setCategory(Notification.CATEGORY_SERVICE)
            .setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
            .build()
    }

    companion object {
        private const val CHANNEL = "edge_panel"
        private const val NOTIFICATION_ID = 4107
        private const val ACTION_TURN_OFF = "com.aura.action.EDGE_OFF"

        fun start(context: Context): Boolean =
            runCatching { context.startForegroundService(Intent(context, EdgePanelService::class.java)) }.isSuccess

        fun stop(context: Context) {
            runCatching { context.stopService(Intent(context, EdgePanelService::class.java)) }
        }
    }
}
