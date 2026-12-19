package com.aura.app.env

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.MediaStore
import com.aura.core.system.apps.AppEntry

/** The user's default phone, messaging, browser and camera apps, as Android resolves them. */
object DefaultApps {
    fun dock(context: Context, apps: List<AppEntry>): List<AppEntry> {
        val pm = context.packageManager
        val intents = listOf(
            Intent(Intent.ACTION_DIAL),
            Intent(Intent.ACTION_SENDTO, Uri.parse("smsto:")),
            Intent(Intent.ACTION_VIEW, Uri.parse("https://")),
            Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA),
        )
        return intents.mapNotNull { intent ->
            val pkg = runCatching { pm.resolveActivity(intent, PackageManager.MATCH_DEFAULT_ONLY)?.activityInfo?.packageName }.getOrNull()
                ?.takeIf { it != "android" } ?: return@mapNotNull null
            apps.firstOrNull { it.packageName == pkg && it.mainProfile }
        }.distinctBy { it.key }
    }
}
