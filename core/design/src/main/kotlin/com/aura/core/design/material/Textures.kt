package com.aura.core.design.material

import android.graphics.Bitmap
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.ImageShader
import androidx.compose.ui.graphics.ShaderBrush
import androidx.compose.ui.graphics.TileMode
import androidx.compose.ui.graphics.asImageBitmap

/** Small tiling textures generated once (no image assets). */
object Textures {
    /** Fine film grain used for roughness on matte, ceramic and glass surfaces. */
    val grain: ImageBitmap by lazy {
        val n = 128
        val px = IntArray(n * n)
        var s = 0x2545F491L
        for (i in px.indices) {
            s = s xor (s shl 13); s = s xor (s ushr 7); s = s xor (s shl 17)
            val v = ((s ushr 8) and 0xFF).toInt()
            val white = v > 127
            val a = (kotlin.math.abs(v - 128) * 2).coerceAtMost(255)
            px[i] = (a shl 24) or (if (white) 0xFFFFFF else 0x000000)
        }
        Bitmap.createBitmap(px, n, n, Bitmap.Config.ARGB_8888).asImageBitmap()
    }

    /** Brushed-metal streaks for titanium. */
    val brushed: ImageBitmap by lazy {
        val w = 256; val h = 64
        val px = IntArray(w * h)
        var s = 0x9E3779B9L
        val rows = IntArray(h) { s = s * 6364136223846793005L + 1442695040888963407L; ((s ushr 40) and 0x3F).toInt() }
        for (y in 0 until h) for (x in 0 until w) {
            s = s * 6364136223846793005L + 1442695040888963407L
            val jitter = ((s ushr 58) and 0x7).toInt()
            val a = (rows[y] + jitter).coerceAtMost(90)
            px[y * w + x] = (a shl 24) or (if (rows[y] % 3 == 0) 0x000000 else 0xFFFFFF)
        }
        Bitmap.createBitmap(px, w, h, Bitmap.Config.ARGB_8888).asImageBitmap()
    }

    val grainBrush: ShaderBrush by lazy { ShaderBrush(ImageShader(grain, TileMode.Repeated, TileMode.Repeated)) }
    val brushedBrush: ShaderBrush by lazy { ShaderBrush(ImageShader(brushed, TileMode.Repeated, TileMode.Repeated)) }
}
