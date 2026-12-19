package com.aura.core.system.monitor

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import android.content.pm.PackageManager
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import com.aura.core.model.action.AuraDestination
import com.aura.core.monitor.AlertEvent
import com.aura.core.monitor.AlertRules
import com.aura.core.system.AuraLinks
import com.aura.core.system.R
import kotlin.math.roundToInt

/**
 * Posts a notification when a performance alert is raised and removes it when the condition
 * clears. Tapping it opens the matching Task Manager page. Nothing is posted without the
 * notification permission.
 */
class AlertNotifier(context: Context) {
    private val app = context.applicationContext
    private val manager = NotificationManagerCompat.from(app)

    fun handle(event: AlertEvent) {
        when (event) {
            is AlertEvent.Raised -> post(event)
            is AlertEvent.Cleared -> manager.cancel(TAG, id(event.rule.id))
        }
    }

    private fun post(event: AlertEvent.Raised) {
        if (ContextCompat.checkSelfPermission(app, android.Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) return
        ensureChannel()
        val (title, body, page) = text(event)
        val n = NotificationCompat.Builder(app, CHANNEL)
            .setSmallIcon(R.drawable.aura_ic_stat_alert)
            .setContentTitle(title)
            .setContentText(body)
            .setStyle(NotificationCompat.BigTextStyle().bigText(body))
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setPriority(NotificationCompat.PRIORITY_DEFAULT)
            .setOnlyAlertOnce(true)
            .setAutoCancel(true)
            .setWhen(event.atMs)
            .setContentIntent(AuraLinks.pending(app, AuraDestination.TaskManager, page, requestCode = 7300 + id(event.rule.id)))
            .build()
        runCatching { manager.notify(TAG, id(event.rule.id), n) }
    }

    private fun text(e: AlertEvent.Raised): Triple<String, String, String> = when (e.rule.id) {
        AlertRules.CPU -> Triple(app.getString(R.string.alert_cpu_title), app.getString(R.string.alert_cpu_body, e.value.roundToInt()), "performance:cpu")
        AlertRules.MEMORY -> Triple(app.getString(R.string.alert_memory_title), app.getString(R.string.alert_memory_body, e.value.roundToInt()), "performance:memory")
        AlertRules.BATTERY_TEMP -> Triple(app.getString(R.string.alert_battery_temp_title), app.getString(R.string.alert_battery_temp_body, e.value), "performance:battery")
        else -> Triple(app.getString(R.string.alert_thermal_title), app.getString(R.string.alert_thermal_body), "performance:thermal")
    }

    private fun ensureChannel() {
        val nm = app.getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CHANNEL) != null) return
        nm.createNotificationChannel(
            NotificationChannel(CHANNEL, app.getString(R.string.alert_channel_name), NotificationManager.IMPORTANCE_DEFAULT).apply {
                description = app.getString(R.string.alert_channel_description)
            },
        )
    }

    private fun id(ruleId: String) = when (ruleId) {
        AlertRules.CPU -> 1
        AlertRules.MEMORY -> 2
        AlertRules.BATTERY_TEMP -> 3
        else -> 4
    }

    private companion object {
        const val CHANNEL = "aura_performance_alerts"
        const val TAG = "aura.alert"
    }
}
