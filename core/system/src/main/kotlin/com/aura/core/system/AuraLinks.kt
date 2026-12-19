package com.aura.core.system

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import com.aura.core.model.action.AuraDestination

/**
 * Opens a page of Aura from outside the launcher's own screens: notifications, the Quick Settings
 * tile and the edge panel. The launcher activity handles [ACTION_OPEN]; only navigation happens,
 * never an action, so a link from another app cannot do anything the user did not choose.
 */
object AuraLinks {
    const val ACTION_OPEN = "com.aura.action.OPEN"
    const val EXTRA_DESTINATION = "com.aura.extra.DESTINATION"
    const val EXTRA_ARGUMENT = "com.aura.extra.ARGUMENT"

    fun intent(context: Context, destination: AuraDestination, argument: String? = null): Intent =
        Intent(ACTION_OPEN)
            .setPackage(context.packageName)
            .putExtra(EXTRA_DESTINATION, destination.name)
            .apply { if (argument != null) putExtra(EXTRA_ARGUMENT, argument) }
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP)

    fun pending(context: Context, destination: AuraDestination, argument: String? = null, requestCode: Int = destination.ordinal): PendingIntent =
        PendingIntent.getActivity(context, requestCode, intent(context, destination, argument), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    /** The destination and argument of an [ACTION_OPEN] intent, or null for anything else. */
    fun parse(intent: Intent?): Pair<AuraDestination, String?>? {
        if (intent?.action != ACTION_OPEN) return null
        val name = intent.getStringExtra(EXTRA_DESTINATION) ?: return null
        val destination = AuraDestination.entries.firstOrNull { it.name == name } ?: return null
        return destination to intent.getStringExtra(EXTRA_ARGUMENT)?.take(512)
    }
}
