package com.aura.tools.lumaexport

import com.aura.luma.rig.Expression
import com.aura.luma.rig.LumaAnimator
import com.aura.luma.rig.LumaPainter
import com.aura.luma.rig.LumaPose
import com.aura.luma.rig.LumaStyle
import java.awt.Color
import java.awt.Font
import java.awt.GradientPaint
import java.awt.RenderingHints
import java.awt.image.BufferedImage
import java.io.File
import javax.imageio.ImageIO

fun styleFor(dark: Boolean) = if (dark) LumaStyle(darkBackground = true) else LumaStyle(darkBackground = false, groundShadow = true, glowScale = 0.55f)

fun paintBackground(img: BufferedImage, dark: Boolean, x: Int = 0, y: Int = 0, w: Int = img.width, h: Int = img.height) {
    val g = img.createGraphics()
    g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
    g.paint = if (dark) GradientPaint(0f, y.toFloat(), Color(0x0B, 0x0E, 0x22), 0f, (y + h).toFloat(), Color(0x14, 0x08, 0x2A))
    else GradientPaint(0f, y.toFloat(), Color(0xFB, 0xFA, 0xFD), 0f, (y + h).toFloat(), Color(0xEC, 0xE7, 0xF7))
    g.fillRect(x, y, w, h)
    g.dispose()
}

/** Renders one pose onto a square image (optionally over the standard background). */
fun renderPose(pose: LumaPose, size: Int, dark: Boolean, background: Boolean = true, style: LumaStyle = styleFor(dark)): BufferedImage {
    val img = BufferedImage(size, size, BufferedImage.TYPE_INT_ARGB_PRE)
    if (background) paintBackground(img, dark)
    drawPoseInto(img, pose, 0, 0, size, style)
    return img
}

fun drawPoseInto(img: BufferedImage, pose: LumaPose, x: Int, y: Int, size: Int, style: LumaStyle) {
    val canvas = Java2DCanvas(img, unitScale = size / (2f * LumaPainter.EXTENT), originX = x + size / 2f, originY = y + size / 2f)
    LumaPainter.paint(canvas, pose, style)
    canvas.dispose()
}

/** A settled still pose for an expression. */
fun stillPose(e: Expression, time: Float = 1.3f): LumaPose {
    val a = LumaAnimator()
    a.setMood(e)
    a.snap()
    return a.pose.copy().also { it.time = time; it.haloAngle = 35f }
}

fun expressionSheet(dark: Boolean, cell: Int = 300, cols: Int = 5): BufferedImage {
    val list = Expression.entries
    val rows = (list.size + cols - 1) / cols
    val label = 34
    val img = BufferedImage(cols * cell, rows * (cell + label), BufferedImage.TYPE_INT_ARGB_PRE)
    paintBackground(img, dark)
    list.forEachIndexed { i, e ->
        val cx = (i % cols) * cell
        val cy = (i / cols) * (cell + label)
        drawPoseInto(img, stillPose(e), cx, cy, cell, styleFor(dark))
        val g = img.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_TEXT_ANTIALIASING, RenderingHints.VALUE_TEXT_ANTIALIAS_ON)
        g.font = Font(Font.SANS_SERIF, Font.PLAIN, 18)
        g.color = if (dark) Color(0xC9, 0xC2, 0xEE) else Color(0x4A, 0x40, 0x78)
        val w = g.fontMetrics.stringWidth(e.name)
        g.drawString(e.name, cx + (cell - w) / 2, cy + cell + 22)
        g.dispose()
    }
    return img
}

fun main(args: Array<String>) {
    val out = File(args.getOrNull(0) ?: "build/luma-preview").apply { mkdirs() }
    val mode = args.getOrNull(1) ?: "preview"
    when (mode) {
        "preview" -> {
            ImageIO.write(renderPose(stillPose(Expression.Neutral), 640, dark = true), "png", File(out, "neutral_dark.png"))
            ImageIO.write(renderPose(stillPose(Expression.Neutral), 640, dark = false), "png", File(out, "neutral_light.png"))
            ImageIO.write(expressionSheet(dark = true), "png", File(out, "expressions_dark.png"))
            ImageIO.write(expressionSheet(dark = false), "png", File(out, "expressions_light.png"))
        }
        "themes" -> ThemePreview.run(out)
        else -> ArtworkExport.run(out, mode)
    }
    println("Wrote $mode artwork to ${out.absolutePath}")
}
