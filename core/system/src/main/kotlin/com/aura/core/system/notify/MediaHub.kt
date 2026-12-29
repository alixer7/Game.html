package com.aura.core.system.notify

import android.content.ComponentName
import android.content.Context
import android.graphics.Bitmap
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

data class MediaNow(
    val packageName: String,
    val title: String,
    val artist: String?,
    val album: String?,
    val art: Bitmap?,
    val durationMs: Long?,
    val positionMs: Long?,
    /** Elapsed-realtime of [positionMs], for extrapolating progress while playing. */
    val positionAtMs: Long,
    val speed: Float,
    val playing: Boolean,
    val canSkipNext: Boolean,
    val canSkipPrevious: Boolean,
    val canSeek: Boolean,
) {
    fun positionNow(nowElapsed: Long = SystemClock.elapsedRealtime()): Long? =
        positionMs?.let { p -> if (playing) p + ((nowElapsed - positionAtMs) * speed).toLong() else p }?.let { v -> durationMs?.let { v.coerceIn(0, it) } ?: v }
}

/** The active media session (music widget, Luma "what's playing"); needs notification access. */
object MediaHub {
    private val _now = MutableStateFlow<MediaNow?>(null)
    val now: StateFlow<MediaNow?> = _now.asStateFlow()
    private var manager: MediaSessionManager? = null
    private var controller: MediaController? = null
    private val main = Handler(Looper.getMainLooper())

    private val sessionsListener = MediaSessionManager.OnActiveSessionsChangedListener { list -> pick(list.orEmpty()) }

    private val controllerCallback = object : MediaController.Callback() {
        override fun onMetadataChanged(metadata: MediaMetadata?) = publish()
        override fun onPlaybackStateChanged(state: PlaybackState?) = publish()
        override fun onSessionDestroyed() { controller = null; _now.value = null }
    }

    internal fun attach(context: Context) {
        val m = context.getSystemService(MediaSessionManager::class.java)
        val component = ComponentName(context, AuraNotificationListener::class.java)
        manager = m
        runCatching {
            m.addOnActiveSessionsChangedListener(sessionsListener, component, main)
            pick(m.getActiveSessions(component))
        }
    }

    internal fun detach() {
        runCatching { manager?.removeOnActiveSessionsChangedListener(sessionsListener) }
        controller?.unregisterCallback(controllerCallback)
        controller = null
        manager = null
        _now.value = null
    }

    private fun pick(list: List<MediaController>) {
        val best = list.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING } ?: list.firstOrNull()
        if (best?.sessionToken == controller?.sessionToken) { publish(); return }
        controller?.unregisterCallback(controllerCallback)
        controller = best
        best?.registerCallback(controllerCallback, main)
        publish()
    }

    private fun publish() {
        val c = controller ?: run { _now.value = null; return }
        val md = c.metadata
        val st = c.playbackState
        val title = md?.getString(MediaMetadata.METADATA_KEY_TITLE) ?: md?.getString(MediaMetadata.METADATA_KEY_DISPLAY_TITLE)
        if (title == null && st == null) { _now.value = null; return }
        val actions = st?.actions ?: 0L
        _now.value = MediaNow(
            packageName = c.packageName,
            title = title.orEmpty(),
            artist = md?.getString(MediaMetadata.METADATA_KEY_ARTIST) ?: md?.getString(MediaMetadata.METADATA_KEY_ALBUM_ARTIST),
            album = md?.getString(MediaMetadata.METADATA_KEY_ALBUM),
            art = md?.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART) ?: md?.getBitmap(MediaMetadata.METADATA_KEY_ART),
            durationMs = md?.getLong(MediaMetadata.METADATA_KEY_DURATION)?.takeIf { it > 0 },
            positionMs = st?.position?.takeIf { it >= 0 },
            positionAtMs = st?.lastPositionUpdateTime ?: SystemClock.elapsedRealtime(),
            speed = st?.playbackSpeed ?: 1f,
            playing = st?.state == PlaybackState.STATE_PLAYING,
            canSkipNext = actions and PlaybackState.ACTION_SKIP_TO_NEXT != 0L,
            canSkipPrevious = actions and PlaybackState.ACTION_SKIP_TO_PREVIOUS != 0L,
            canSeek = actions and PlaybackState.ACTION_SEEK_TO != 0L,
        )
    }

    fun playPause() {
        val c = controller ?: return
        if (c.playbackState?.state == PlaybackState.STATE_PLAYING) c.transportControls.pause() else c.transportControls.play()
    }

    fun play() = controller?.transportControls?.play()
    fun pause() = controller?.transportControls?.pause()
    fun next() = controller?.transportControls?.skipToNext()
    fun previous() = controller?.transportControls?.skipToPrevious()
    fun seekTo(ms: Long) = controller?.transportControls?.seekTo(ms)
    fun openPlayer(context: Context) = controller?.sessionActivity?.let { runCatching { it.send() } }
}
