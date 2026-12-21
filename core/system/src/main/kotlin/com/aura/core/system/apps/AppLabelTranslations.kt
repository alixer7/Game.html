package com.aura.core.system.apps

import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.util.AtomicFile
import java.io.File
import java.util.Locale

/**
 * Every app's name in English and in Arabic, read from the app's own resources, besides the name
 * in the phone's language. Luma matches requests against all of them, so "open the gallery" finds
 * "المعرض" on a phone set to Arabic and "افتح الكاميرا" finds "Camera" on one set to English.
 *
 * Reading another app's resources costs a few milliseconds per app, so the names are kept in a
 * small file keyed by each app's last update time and only re-read for new or updated apps.
 * Call [labelsFor] off the main thread.
 */
class AppLabelTranslations(context: Context) {
    private val app = context.applicationContext
    private val pm = app.packageManager
    private val file = AtomicFile(File(app.noBackupFilesDir, "apps/labels-v1.tsv"))
    private val cache = HashMap<String, Cached>()
    private var loaded = false

    private data class Cached(val stamp: Long, val names: List<String>)

    /** Other-language names per [AppEntry.key]; apps without any are left out. */
    @Synchronized
    fun labelsFor(entries: List<AppEntry>): Map<String, List<String>> {
        if (!loaded) { read(); loaded = true }
        var changed = false
        val out = HashMap<String, List<String>>()
        val live = HashSet<String>()
        for (e in entries) {
            if (!e.mainProfile) continue
            live += e.key
            val hit = cache[e.key]?.takeIf { it.stamp == e.updatedMs }
            val names = hit?.names ?: translate(e).also { cache[e.key] = Cached(e.updatedMs, it); changed = true }
            val others = names.filter { !it.equals(e.label, ignoreCase = true) }
            if (others.isNotEmpty()) out[e.key] = others
        }
        if (cache.keys.retainAll(live)) changed = true
        if (changed) write()
        return out
    }

    private fun translate(e: AppEntry): List<String> = runCatching {
        val info = pm.getActivityInfo(ComponentName(e.packageName, e.activity), PackageManager.MATCH_DISABLED_COMPONENTS)
        val res = info.labelRes.takeIf { it != 0 } ?: info.applicationInfo.labelRes.takeIf { it != 0 } ?: return emptyList()
        val pkgContext = app.createPackageContext(e.packageName, 0)
        LOCALES.mapNotNull { locale ->
            val conf = Configuration(pkgContext.resources.configuration).apply { setLocale(locale) }
            runCatching { pkgContext.createConfigurationContext(conf).resources.getString(res).trim() }.getOrNull()?.takeIf { it.isNotEmpty() }
        }.distinct()
    }.getOrDefault(emptyList())

    private fun read() {
        val text = runCatching { file.readFully().toString(Charsets.UTF_8) }.getOrNull() ?: return
        for (line in text.lineSequence()) {
            val parts = line.split('\t')
            if (parts.size < 2) continue
            val stamp = parts[1].toLongOrNull() ?: continue
            cache[parts[0]] = Cached(stamp, parts.drop(2).filter { it.isNotEmpty() })
        }
    }

    private fun write() {
        val body = cache.entries.joinToString("\n") { (k, v) -> (listOf(k, v.stamp.toString()) + v.names.map { it.replace('\t', ' ').replace('\n', ' ') }).joinToString("\t") }
        file.baseFile.parentFile?.mkdirs()
        val out = runCatching { file.startWrite() }.getOrNull() ?: return
        runCatching {
            out.write(body.toByteArray(Charsets.UTF_8))
            file.finishWrite(out)
        }.onFailure { file.failWrite(out) }
    }

    private companion object {
        val LOCALES: List<Locale> = listOf(Locale.ENGLISH, Locale.forLanguageTag("ar"))
    }
}
