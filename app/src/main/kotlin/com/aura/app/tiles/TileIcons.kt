package com.aura.app.tiles

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.drawable.Icon
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.asAndroidPath
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.graphics.vector.VectorGroup
import androidx.compose.ui.graphics.vector.VectorPath

/**
 * Quick Settings tiles take platform icons. Aura's line icons are drawn into white alpha masks,
 * which the system tints like its own tiles; the result is cached per icon and size.
 */
internal object TileIcons {
    private val cache = HashMap<String, Icon>()

    fun icon(vector: ImageVector, sizePx: Int): Icon = synchronized(cache) {
        cache.getOrPut("${vector.name}@$sizePx") { Icon.createWithBitmap(render(vector, sizePx)) }
    }

    fun render(vector: ImageVector, sizePx: Int): Bitmap {
        val bitmap = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bitmap)
        canvas.scale(sizePx / vector.viewportWidth, sizePx / vector.viewportHeight)
        draw(canvas, vector.root)
        return bitmap
    }

    private fun draw(canvas: Canvas, group: VectorGroup) {
        canvas.save()
        canvas.translate(group.translationX, group.translationY)
        canvas.rotate(group.rotation, group.pivotX, group.pivotY)
        canvas.scale(group.scaleX, group.scaleY, group.pivotX, group.pivotY)
        for (node in group) {
            when (node) {
                is VectorGroup -> draw(canvas, node)
                is VectorPath -> {
                    val path = PathParser().addPathNodes(node.pathData).toPath().asAndroidPath()
                    if (node.fill != null) {
                        canvas.drawPath(path, paint(Paint.Style.FILL, node.fillAlpha))
                    }
                    if (node.stroke != null) {
                        canvas.drawPath(
                            path,
                            paint(Paint.Style.STROKE, node.strokeAlpha).apply {
                                strokeWidth = node.strokeLineWidth
                                strokeMiter = node.strokeLineMiter
                                strokeCap = when (node.strokeLineCap) {
                                    StrokeCap.Round -> Paint.Cap.ROUND
                                    StrokeCap.Square -> Paint.Cap.SQUARE
                                    else -> Paint.Cap.BUTT
                                }
                                strokeJoin = when (node.strokeLineJoin) {
                                    StrokeJoin.Round -> Paint.Join.ROUND
                                    StrokeJoin.Bevel -> Paint.Join.BEVEL
                                    else -> Paint.Join.MITER
                                }
                            },
                        )
                    }
                }
            }
        }
        canvas.restore()
    }

    private fun paint(style: Paint.Style, alpha: Float) = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        this.style = style
        color = Color.WHITE
        this.alpha = (alpha.coerceIn(0f, 1f) * 255).toInt()
    }
}
