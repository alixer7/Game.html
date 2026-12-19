package com.aura.core.system.monitor

import android.app.usage.StorageStatsManager
import android.content.Context
import android.os.StatFs
import android.os.storage.StorageManager
import com.aura.core.monitor.VolumeSample

/** Capacity and free space of every mounted volume (internal storage, SD cards, USB drives). */
object StorageVolumes {
    fun read(context: Context): List<VolumeSample> = runCatching {
        val app = context.applicationContext
        val sm = app.getSystemService(StorageManager::class.java)
        val stats = app.getSystemService(StorageStatsManager::class.java)
        sm.storageVolumes.mapNotNull { v ->
            val label = v.getDescription(app) ?: "Storage"
            if (v.isPrimary) {
                VolumeSample("primary", label, stats.getTotalBytes(StorageManager.UUID_DEFAULT), stats.getFreeBytes(StorageManager.UUID_DEFAULT), removable = false)
            } else {
                val dir = v.directory ?: return@mapNotNull null
                val fs = runCatching { StatFs(dir.path) }.getOrNull() ?: return@mapNotNull null
                VolumeSample(v.uuid ?: dir.name, label, fs.totalBytes, fs.availableBytes, removable = v.isRemovable)
            }
        }
    }.getOrDefault(emptyList())
}
