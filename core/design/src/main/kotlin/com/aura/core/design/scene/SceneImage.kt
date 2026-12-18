package com.aura.core.design.scene

import android.content.Context
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.net.Uri
import android.util.LruCache
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import com.aura.core.model.scene.ImageScale
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/**
 * Decodes user pictures (content:// or file:// URIs the user picked) at the size they are shown,
 * never at full camera resolution. Blurred pictures are decoded at a quarter of that size and
 * blurred once, because the blur hides the lower resolution.
 */
object UserImages {
    private val cache = object : LruCache<String, Bitmap>(48 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap) = value.allocationByteCount
    }

    fun clear() = cache.evictAll()

    fun load(context: Context, uri: String, targetW: Int, targetH: Int, blurPx: Float): Bitmap? {
        val reduce = if (blurPx > 0.5f) 4 else 1
        val w = max(1, targetW / reduce); val h = max(1, targetH / reduce)
        val key = "$uri|$w|$h|${blurPx.roundToInt()}"
        cache.get(key)?.let { return it }
        val source = runCatching {
            val u = Uri.parse(uri)
            if (u.scheme == "file") ImageDecoder.createSource(java.io.File(requireNotNull(u.path))) else ImageDecoder.createSource(context.contentResolver, u)
        }.getOrNull() ?: return null
        val bmp = runCatching {
            ImageDecoder.decodeBitmap(source) { decoder, info, _ ->
                // Decode no larger than needed to cover the target (crop keeps the cover size).
                val scale = max(w.toFloat() / info.size.width, h.toFloat() / info.size.height).coerceAtMost(1f)
                decoder.setTargetSize(max(1, (info.size.width * scale).roundToInt()), max(1, (info.size.height * scale).roundToInt()))
                decoder.allocator = if (blurPx > 0.5f) ImageDecoder.ALLOCATOR_SOFTWARE else ImageDecoder.ALLOCATOR_DEFAULT
                decoder.isMutableRequired = blurPx > 0.5f
            }
        }.getOrNull() ?: return null
        val result = if (blurPx > 0.5f) {
            val soft = if (bmp.config == Bitmap.Config.ARGB_8888 && bmp.isMutable) bmp else bmp.copy(Bitmap.Config.ARGB_8888, true)
            StackBlur.blur(soft, (blurPx / reduce).roundToInt().coerceIn(1, 60))
            soft
        } else bmp
        cache.put(key, result)
        return result
    }
}

/** A user picture layer with crop/fit/fill scaling, blur, dimming and tint. */
@Composable
fun SceneImage(uri: String, scale: ImageScale, blurPx: Float, dim: Float, tint: Color?, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    var size by remember { mutableStateOf(IntSize.Zero) }
    var image by remember(uri) { mutableStateOf<ImageBitmap?>(null) }
    val alpha = remember(uri) { Animatable(0f) }
    LaunchedEffect(uri, size, blurPx) {
        if (size.width <= 0 || size.height <= 0) return@LaunchedEffect
        val bmp = withContext(Dispatchers.IO) { UserImages.load(context, uri, size.width, size.height, blurPx) }
        image = bmp?.asImageBitmap()
        if (image != null) alpha.animateTo(1f, tween(320))
    }
    Box(
        modifier.onSizeChanged { size = it }.drawBehind {
            val img = image ?: return@drawBehind
            val iw = img.width.toFloat(); val ih = img.height.toFloat()
            val (src, dst) = when (scale) {
                ImageScale.Fill -> IntRect(0, 0, img.width, img.height) to IntRect(0, 0, this.size.width.roundToInt(), this.size.height.roundToInt())
                ImageScale.Crop -> {
                    val k = max(this.size.width / iw, this.size.height / ih)
                    val sw = this.size.width / k; val sh = this.size.height / k
                    IntRect(((iw - sw) / 2f).roundToInt(), ((ih - sh) / 2f).roundToInt(), ((iw + sw) / 2f).roundToInt(), ((ih + sh) / 2f).roundToInt()) to
                        IntRect(0, 0, this.size.width.roundToInt(), this.size.height.roundToInt())
                }
                ImageScale.Fit -> {
                    val k = min(this.size.width / iw, this.size.height / ih)
                    val dw = iw * k; val dh = ih * k
                    IntRect(0, 0, img.width, img.height) to
                        IntRect(((this.size.width - dw) / 2f).roundToInt(), ((this.size.height - dh) / 2f).roundToInt(), ((this.size.width + dw) / 2f).roundToInt(), ((this.size.height + dh) / 2f).roundToInt())
                }
            }
            drawImage(
                img, srcOffset = IntOffset(src.l, src.t), srcSize = IntSize((src.r - src.l).coerceIn(1, img.width), (src.b - src.t).coerceIn(1, img.height)),
                dstOffset = IntOffset(dst.l, dst.t), dstSize = IntSize((dst.r - dst.l).coerceAtLeast(1), (dst.b - dst.t).coerceAtLeast(1)),
                alpha = alpha.value, filterQuality = FilterQuality.Low,
            )
            tint?.let { drawRect(it, alpha = alpha.value) }
            if (dim > 0.01f) drawRect(Color.Black, alpha = dim.coerceIn(0f, 0.95f) * alpha.value)
        },
    )
}

private data class IntRect(val l: Int, val t: Int, val r: Int, val b: Int)
