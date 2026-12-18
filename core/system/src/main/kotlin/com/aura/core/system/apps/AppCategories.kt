package com.aura.core.system.apps

import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.provider.MediaStore
import android.provider.Telephony

/**
 * Classifies apps using what they declare to the system: the manifest category and the standard
 * "app category" intents they handle (browser, email, gallery, maps …). Package-name hints are the
 * last resort. Users can always move an app to another category.
 */
class AppCategorizer(private val pm: PackageManager) {
    private var handlers: Map<String, AppCategory>? = null

    fun invalidate() { handlers = null }

    fun categorize(packageName: String, info: ApplicationInfo?): AppCategory {
        val byHandler = (handlers ?: buildHandlers().also { handlers = it })[packageName]
        if (byHandler != null) return byHandler
        when (info?.category) {
            ApplicationInfo.CATEGORY_GAME -> return AppCategory.Games
            ApplicationInfo.CATEGORY_AUDIO, ApplicationInfo.CATEGORY_VIDEO -> return AppCategory.Media
            ApplicationInfo.CATEGORY_IMAGE -> return AppCategory.Photos
            ApplicationInfo.CATEGORY_SOCIAL -> return AppCategory.Social
            ApplicationInfo.CATEGORY_NEWS -> return AppCategory.News
            ApplicationInfo.CATEGORY_MAPS -> return AppCategory.Travel
            ApplicationInfo.CATEGORY_PRODUCTIVITY -> return AppCategory.Productivity
            ApplicationInfo.CATEGORY_ACCESSIBILITY -> return AppCategory.Tools
        }
        hint(packageName)?.let { return it }
        if (info != null && info.flags and ApplicationInfo.FLAG_SYSTEM != 0) return AppCategory.System
        return AppCategory.Other
    }

    private fun buildHandlers(): Map<String, AppCategory> {
        val out = HashMap<String, AppCategory>()
        fun mark(intent: Intent, category: AppCategory) {
            runCatching { pm.queryIntentActivities(intent, PackageManager.MATCH_ALL) }.getOrDefault(emptyList())
                .forEach { out.putIfAbsent(it.activityInfo.packageName, category) }
        }
        fun selector(cat: String) = Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, cat)
        mark(Intent(Intent.ACTION_DIAL), AppCategory.Communication)
        mark(Intent(Intent.ACTION_SENDTO, android.net.Uri.parse("smsto:")), AppCategory.Communication)
        mark(selector(Intent.CATEGORY_APP_MESSAGING), AppCategory.Communication)
        mark(selector(Intent.CATEGORY_APP_EMAIL), AppCategory.Communication)
        mark(selector(Intent.CATEGORY_APP_CONTACTS), AppCategory.Communication)
        mark(Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA), AppCategory.Photos)
        mark(selector(Intent.CATEGORY_APP_GALLERY), AppCategory.Photos)
        mark(selector(Intent.CATEGORY_APP_MUSIC), AppCategory.Media)
        mark(selector(Intent.CATEGORY_APP_MAPS), AppCategory.Travel)
        mark(selector(Intent.CATEGORY_APP_CALENDAR), AppCategory.Productivity)
        mark(selector(Intent.CATEGORY_APP_FITNESS), AppCategory.Health)
        mark(selector(Intent.CATEGORY_APP_CALCULATOR), AppCategory.Tools)
        mark(selector(Intent.CATEGORY_APP_FILES), AppCategory.Tools)
        mark(selector(Intent.CATEGORY_APP_WEATHER), AppCategory.Tools)
        mark(selector(Intent.CATEGORY_APP_BROWSER), AppCategory.Tools)
        mark(selector(Intent.CATEGORY_APP_MARKET), AppCategory.System)
        runCatching { Telephony.Sms.getDefaultSmsPackage(null) }
        return out
    }

    private fun hint(p: String): AppCategory? {
        val s = p.lowercase()
        return when {
            listOf("bank", "wallet", "pay", "finance", "money", "invest", "crypto").any { it in s } -> AppCategory.Finance
            listOf("shop", "store.app", "amazon", "ebay", "aliexpress", "noon").any { it in s } -> AppCategory.Shopping
            listOf("news", "reader", "rss").any { it in s } -> AppCategory.News
            listOf("health", "fitness", "fit.", "workout", "medic").any { it in s } -> AppCategory.Health
            listOf("learn", "edu", "school", "duolingo", "quran").any { it in s } -> AppCategory.Education
            listOf("game", "games").any { it in s } -> AppCategory.Games
            listOf("travel", "flight", "booking", "uber", "careem", "taxi", "maps").any { it in s } -> AppCategory.Travel
            listOf("music", "video", "player", "tv", "stream", "podcast", "spotify", "youtube").any { it in s } -> AppCategory.Media
            listOf("whatsapp", "telegram", "messenger", "signal", "mail").any { it in s } -> AppCategory.Communication
            listOf("instagram", "facebook", "twitter", "tiktok", "snapchat", "reddit", "social").any { it in s } -> AppCategory.Social
            listOf("office", "docs", "sheets", "notes", "calendar", "drive", "task", "todo").any { it in s } -> AppCategory.Productivity
            else -> null
        }
    }
}
