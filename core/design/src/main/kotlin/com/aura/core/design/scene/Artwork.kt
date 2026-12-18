package com.aura.core.design.scene

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Picture
import android.os.Build
import android.util.LruCache
import androidx.compose.animation.core.Animatable
import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import com.aura.core.artwork.ArtContext
import com.aura.core.artwork.ArtPainters
import com.aura.core.artwork.ArtPalette
import com.aura.core.artwork.ArtQuality
import com.aura.core.design.canvas.AndroidVectorCanvas
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlin.math.roundToInt

/** What a procedural artwork layer needs to be drawn. */
data class ArtworkRequest(
    val painter: String,
    val params: Map<String, Float>,
    val colors: List<Int>,
    val seed: Int,
    val palette: ArtPalette,
    val dayPhase: Float,
    val quality: ArtQuality,
) {
    val followsTime: Boolean get() = ArtPainters[painter]?.followsTimeOfDay == true

    /** Painters that do not follow the time of day render identically whatever the phase. */
    fun normalized(): ArtworkRequest = if (followsTime) copy(dayPhase = (dayPhase * 288f).roundToInt() / 288f) else copy(dayPhase = 0.5f)
}

/**
 * Rasterises procedural artwork once per size and parameters. Rendering runs off the main thread,
 * into a GPU-backed bitmap where available; the result is kept in a size-bounded LRU cache, so
 * scrolling pages or reopening the launcher never repaints the vectors.
 */
object ArtworkCache {
    private val cache = object : LruCache<String, Bitmap>(64 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.allocationByteCount
    }

    fun resize(maxBytes: Int) = cache.resize(maxBytes.coerceAtLeast(8 * 1024 * 1024))
    fun clear() = cache.evictAll()

    fun key(r: ArtworkRequest, w: Int, h: Int): String =
        "${r.painter}|${r.params.toSortedMap()}|${r.colors}|${r.seed}|${r.palette.hashCode()}|${r.dayPhase}|${r.quality}|$w|$h"

    fun cached(r: ArtworkRequest, w: Int, h: Int): Bitmap? = cache.get(key(r, w, h))

    fun render(r: ArtworkRequest, w: Int, h: Int, hardware: Boolean = true): Bitmap? {
        val painter = ArtPainters[r.painter] ?: return null
        if (w <= 0 || h <= 0) return null
        cache.get(key(r, w, h))?.let { return it }
        val picture = Picture()
        val canvas = picture.beginRecording(w, h)
        val vc = AndroidVectorCanvas(canvas, w.toFloat())
        try {
            painter.paint(vc, ArtContext(h.toFloat() / w, r.colors, r.params, r.seed, r.palette, r.dayPhase, r.quality))
        } finally {
            vc.finish()
            picture.endRecording()
        }
        val bitmap = (if (hardware && Build.VERSION.SDK_INT >= 28) runCatching { Bitmap.createBitmap(picture) }.getOrNull() else null)
            ?: Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888).also { Canvas(it).drawPicture(picture) }
        cache.put(key(r, w, h), bitmap)
        return bitmap
    }
}

/**
 * Draws an artwork layer filling its bounds. Pixel resolution follows [resolution] (fraction of the
 * layer's size) so soft artwork can be stored smaller. A new rendering (size change, a new time of
 * day) cross-fades over the previous one.
 */
@Composable
fun ArtworkImage(request: ArtworkRequest, modifier: Modifier = Modifier, resolution: Float = 0.75f) {
    var size by remember { mutableStateOf(IntSize.Zero) }
    val req = request.normalized()
    var current by remember { mutableStateOf<ImageBitmap?>(null) }
    var previous by remember { mutableStateOf<ImageBitmap?>(null) }
    val fade = remember { Animatable(1f) }
    LaunchedEffect(req, size, resolution) {
        if (size.width <= 0 || size.height <= 0) return@LaunchedEffect
        val w = (size.width * resolution).roundToInt().coerceAtLeast(16)
        val h = (size.height * resolution).roundToInt().coerceAtLeast(16)
        val ready = ArtworkCache.cached(req, w, h)
        val bmp = ready ?: withContext(Dispatchers.Default) { runCatching { ArtworkCache.render(req, w, h) }.getOrNull() }
        if (bmp != null) {
            val image = bmp.asImageBitmap()
            if (current != null && ready == null) {
                previous = current
                current = image
                fade.snapTo(0f)
                fade.animateTo(1f, androidx.compose.animation.core.tween(700))
                previous = null
            } else {
                current = image
                fade.snapTo(1f)
            }
        }
    }
    Box(
        modifier
            .onSizeChanged { size = it }
            .drawBehind {
                val dst = IntSize(this.size.width.roundToInt(), this.size.height.roundToInt())
                previous?.let { drawImage(it, srcOffset = IntOffset.Zero, srcSize = IntSize(it.width, it.height), dstSize = dst, filterQuality = FilterQuality.Low) }
                current?.let { drawImage(it, srcOffset = IntOffset.Zero, srcSize = IntSize(it.width, it.height), dstSize = dst, alpha = fade.value, filterQuality = FilterQuality.Low) }
            },
    )
}
