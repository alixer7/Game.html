package com.aura.core.design.scene

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import androidx.compose.runtime.Stable
import androidx.compose.runtime.State
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.unit.IntSize
import com.aura.core.artwork.ArtContext
import com.aura.core.artwork.ArtPainters
import com.aura.core.artwork.ArtPalette
import com.aura.core.artwork.ArtQuality
import com.aura.core.design.canvas.AndroidVectorCanvas
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.Rect
import com.aura.core.model.theme.LightingSpec
import com.aura.core.model.theme.Palette
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/**
 * A blurred, low-resolution snapshot of the page behind Aura's glass surfaces. Computed once per
 * page/theme/size on a background thread; every frosted surface then draws its own region of it,
 * which costs one bitmap draw per frame instead of a live blur.
 */
@Stable
class Backdrop(val image: ImageBitmap, val areaSize: IntSize, private val origin: State<Offset> = mutableStateOf(Offset.Zero)) {
    /** Where the backdrop's area currently sits in the root (moves while pages scroll; read during draw). */
    val originInRoot: Offset get() = origin.value
}

val LocalBackdrop = compositionLocalOf<Backdrop?> { null }

object BackdropRenderer {
    /** Static layer contents that belong in the backdrop (no widgets, apps or particles). */
    private fun static(c: LayerContent) = c is LayerContent.Gradient || c is LayerContent.Solid || c is LayerContent.Artwork || c is LayerContent.Light

    fun render(
        page: PageSpec,
        widthPx: Int,
        heightPx: Int,
        palette: Palette,
        lighting: LightingSpec,
        art: ArtPalette,
        dayPhase: Float,
        blurRadiusPx: Float,
        downscale: Int = 6,
    ): Bitmap {
        val w = max(8, widthPx / downscale)
        val h = max(8, heightPx / downscale)
        val bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        canvas.drawColor(palette.background.argb)
        val pageH = h.toFloat() / w
        val dark = palette.isDark
        for (layer in page.drawOrder()) {
            if (!layer.visible || !static(layer.content) || layer.opacity <= 0.01f) continue
            val r = if (layer.frame.coversPage) Rect(0f, 0f, 1f, pageH) else layer.frame.toRect(pageH)
            if (r.width <= 0f || r.height <= 0f) continue
            val blend = layer.blend.adaptedTo(dark)
            val layerPaint = Paint().apply {
                alpha = (layer.opacity.coerceIn(0f, 1f) * 255).roundToInt()
                when (blend) {
                    LayerBlend.Plus -> blendMode = android.graphics.BlendMode.PLUS
                    LayerBlend.Screen -> blendMode = android.graphics.BlendMode.SCREEN
                    LayerBlend.Multiply -> blendMode = android.graphics.BlendMode.MULTIPLY
                    LayerBlend.Overlay -> blendMode = android.graphics.BlendMode.OVERLAY
                    LayerBlend.Normal -> Unit
                }
            }
            val save = canvas.saveLayer(null, layerPaint)
            val vc = AndroidVectorCanvas(canvas, r.width * w, r.left * w, r.top * w)
            val aspect = r.height / r.width
            if (layer.rotation != 0f) { vc.translate(0.5f, aspect / 2f); vc.rotate(layer.rotation); vc.translate(-0.5f, -aspect / 2f) }
            when (val c = layer.content) {
                is LayerContent.Gradient -> ScenePaint.gradient(vc, c.gradient, palette, lighting, aspect)
                is LayerContent.Solid -> ScenePaint.solid(vc, palette.resolve(c.color, lighting).argb, aspect)
                is LayerContent.Light -> ScenePaint.light(vc, palette.resolve(c.color, lighting).argb, c.intensity, c.falloff, aspect)
                is LayerContent.Artwork -> ArtPainters[c.painter]?.let { p ->
                    runCatching {
                        p.paint(vc, ArtContext(aspect, c.colors.map { palette.resolve(it, lighting).argb }, c.params, c.seed, art, dayPhase, ArtQuality.Low))
                    }
                }
                else -> Unit
            }
            vc.finish()
            canvas.restoreToCount(save)
        }
        StackBlur.blur(bmp, (blurRadiusPx / downscale).roundToInt().coerceIn(1, 40))
        return bmp
    }
}

/** Two-pass box-approximated Gaussian ("stack blur") on an ARGB bitmap, in place. */
object StackBlur {
    fun blur(bitmap: Bitmap, radius: Int) {
        val w = bitmap.width; val h = bitmap.height
        val px = IntArray(w * h)
        bitmap.getPixels(px, 0, w, 0, 0, w, h)
        blur(px, w, h, radius)
        bitmap.setPixels(px, 0, w, 0, 0, w, h)
    }

    fun blur(px: IntArray, w: Int, h: Int, radius: Int) {
        if (radius < 1) return
        val tmp = IntArray(px.size)
        repeat(2) {
            pass(px, tmp, w, h, radius, horizontal = true)
            pass(tmp, px, w, h, radius, horizontal = false)
        }
    }

    /** Sliding-window box blur along rows or columns (two passes of each approximate a Gaussian). */
    private fun pass(src: IntArray, dst: IntArray, w: Int, h: Int, r: Int, horizontal: Boolean) {
        val len = if (horizontal) w else h
        val lines = if (horizontal) h else w
        val div = 2 * r + 1
        for (line in 0 until lines) {
            var sa = 0; var sr = 0; var sg = 0; var sb = 0
            fun idx(i: Int): Int { val k = min(len - 1, max(0, i)); return if (horizontal) line * w + k else k * w + line }
            for (i in -r..r) { val c = src[idx(i)]; sa += c ushr 24; sr += (c shr 16) and 0xFF; sg += (c shr 8) and 0xFF; sb += c and 0xFF }
            for (i in 0 until len) {
                dst[idx(i)] = ((sa / div) shl 24) or ((sr / div) shl 16) or ((sg / div) shl 8) or (sb / div)
                val add = src[idx(i + r + 1)]; val rem = src[idx(i - r)]
                sa += (add ushr 24) - (rem ushr 24)
                sr += ((add shr 16) and 0xFF) - ((rem shr 16) and 0xFF)
                sg += ((add shr 8) and 0xFF) - ((rem shr 8) and 0xFF)
                sb += (add and 0xFF) - (rem and 0xFF)
            }
        }
    }
}
