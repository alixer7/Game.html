package com.aura.app.luma

import android.app.DownloadManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.aura.app.auraGraph
import kotlinx.coroutines.launch

/** Android has finished a download: if it is a model for Luma's brain, it is checked and taken in. */
class ModelDownloadReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != DownloadManager.ACTION_DOWNLOAD_COMPLETE) return
        val id = intent.getLongExtra(DownloadManager.EXTRA_DOWNLOAD_ID, -1)
        val graph = context.auraGraph
        // Comparing the checksum of a large file takes some seconds.
        val pending = goAsync()
        graph.scope.launch {
            try {
                graph.config.awaitLoaded()
                graph.brain.downloadEnded(id)
            } finally {
                pending.finish()
            }
        }
    }
}
