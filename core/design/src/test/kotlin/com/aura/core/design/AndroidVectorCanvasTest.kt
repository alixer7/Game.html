package com.aura.core.design

import android.graphics.Bitmap
import android.graphics.Canvas
import com.aura.core.design.canvas.AndroidVectorCanvas
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36])
class AndroidVectorCanvasTest {
    private fun render(block: (AndroidVectorCanvas) -> Unit): Bitmap {
        val bmp = Bitmap.createBitmap(400, 400, Bitmap.Config.ARGB_8888)
        val vc = AndroidVectorCanvas(Canvas(bmp), 400f)
        block(vc)
        vc.finish()
        return bmp
    }

    /** Horizontal extent (in px) of non-transparent pixels on row [y]. */
    private fun spread(b: Bitmap, y: Int): Int {
        var min = -1; var max = -1
        for (x in 0 until b.width) if ((b.getPixel(x, y) ushr 24) > 8) { if (min < 0) min = x; max = x }
        return if (min < 0) 0 else max - min + 1
    }

    @Test
    fun blurRadiusIsInPainterUnits() {
        // A 0.01-wide vertical line blurred by 0.01 units = 4 px at this scale: the glow must stay
        // within a few radii of the line, not spread across the image.
        val b = render { it.drawLine(0.5f, 0.1f, 0.5f, 0.9f, VPaint(VFill.Solid(0xFFFFFFFF.toInt()), VStyle.Stroke, 0.01f, blur = 0.01f)) }
        val w = spread(b, 200)
        assertTrue(w in 6..40, "blurred line should span roughly 4 px + 2x blur on each side, was $w px")
    }

    @Test
    fun sharpShapesFollowTheUnitScale() {
        val b = render { it.drawPath(VPath().addRoundRect(0.25f, 0.25f, 0.75f, 0.75f, 0f), VPaint.solid(0xFF00FF00.toInt())) }
        val w = spread(b, 200)
        assertTrue(w in 199..202, "0.5 units at scale 400 should be 200 px, was $w")
    }

    @Test
    fun blurredShapesHonourTransforms() {
        // Translating and scaling before a blurred draw must move the blurred shape the same way as a sharp one.
        val b = render {
            it.translate(0.5f, 0.5f)
            it.scale(0.5f, 0.5f)
            it.drawOval(0f, 0f, 0.2f, 0.2f, VPaint(VFill.Solid(0xFFFF0000.toInt()), blur = 0.02f))
        }
        val centre = b.getPixel(200, 200) ushr 24
        val corner = b.getPixel(20, 20) ushr 24
        assertTrue(centre > 200, "oval centre should be opaque, alpha=$centre")
        assertEquals(0, corner, "far corner must stay empty")
        val w = spread(b, 200)
        assertTrue(w in 70..110, "oval of radius 40 px plus ~4 px blur, spread was $w")
    }
}
