package com.aura.tools.lumaexport

import com.aura.luma.rig.Clips
import com.aura.luma.rig.Expression
import com.aura.luma.rig.LumaController
import com.aura.luma.rig.LumaEvent
import com.aura.luma.rig.LumaPainter
import com.aura.luma.rig.LumaPose
import com.aura.luma.rig.LumaStyle
import java.awt.image.BufferedImage
import java.io.File
import javax.imageio.IIOImage
import javax.imageio.ImageIO
import javax.imageio.ImageTypeSpecifier
import javax.imageio.metadata.IIOMetadataNode
import kotlin.random.Random

/**
 * Exports Luma's complete artwork set: hero renders, expression sheets, vector (SVG) masters and
 * animated previews of every behaviour, all generated from the production rig and state machine.
 */
object ArtworkExport {

    /** A scripted behaviour: events at given times, optional window motion (for drag previews). */
    class Sequence(
        val name: String,
        val seconds: Float,
        val startVisible: Boolean = true,
        val dark: Boolean = true,
        val events: List<Pair<Float, LumaEvent>> = emptyList(),
        /** Window velocity (character units/s) over time, used to show drag secondary motion. */
        val motion: ((Float) -> Pair<Float, Float>)? = null,
    )

    private fun drag(t: Float): Pair<Float, Float> = when {
        t < 0.3f -> 0f to 0f
        t < 1.1f -> 2.6f to -0.4f
        t < 1.9f -> -2.6f to 0.5f
        else -> 0f to 0f
    }

    val sequences = listOf(
        Sequence("idle", 6f, events = listOf(2.2f to LumaEvent.Gesture(Clips.LookAround), 4.8f to LumaEvent.Gesture(Clips.FinTwitch))),
        Sequence("greeting", 3.6f, startVisible = false, events = listOf(0.1f to LumaEvent.Show)),
        Sequence("greeting_light", 3.6f, startVisible = false, dark = false, events = listOf(0.1f to LumaEvent.Show)),
        Sequence("speaking_en", 5.6f, events = listOf(0.2f to LumaEvent.Speak("Hi! I'm Luma. Your battery is at eighty percent and everything looks great.", Expression.Happy, voiced = false))),
        Sequence("speaking_ar", 4.4f, events = listOf(0.2f to LumaEvent.Speak("مرحباً! أنا لوما، كيف أساعدك اليوم؟", Expression.Happy, voiced = false))),
        Sequence("listening", 3f, events = listOf(0.2f to LumaEvent.ListenStart)),
        Sequence("thinking", 3f, events = listOf(0.2f to LumaEvent.ThinkStart)),
        Sequence("working", 3f, events = listOf(0.2f to LumaEvent.TaskStart("Organising files"))),
        Sequence("celebrate", 3.6f, events = listOf(0.1f to LumaEvent.TaskStart(), 0.4f to LumaEvent.TaskEnd(success = true))),
        Sequence("task_failed", 3.6f, events = listOf(0.1f to LumaEvent.TaskStart(), 0.4f to LumaEvent.TaskEnd(success = false))),
        Sequence("notification", 3.2f, events = listOf(0.3f to LumaEvent.Notify(urgent = true), 2.8f to LumaEvent.NotifyDone)),
        Sequence("warning", 3.4f, events = listOf(0.3f to LumaEvent.Warn(critical = true), 3.0f to LumaEvent.WarnDone)),
        Sequence("sleep_wake", 6.4f, events = listOf(0.1f to LumaEvent.Sleep, 3.4f to LumaEvent.Tap())),
        Sequence("drag", 3.2f, events = listOf(0.25f to LumaEvent.DragStart, 2.0f to LumaEvent.DragEnd), motion = ::drag),
        Sequence("pointing", 4.4f, events = listOf(0.3f to LumaEvent.PointAt(-1f, -0.35f, 1.8f), 2.4f to LumaEvent.PointAt(1f, 0.45f, 1.8f))),
        Sequence("tap_reactions", 5f, events = listOf(0.3f to LumaEvent.Tap(0f, 0f), 1.9f to LumaEvent.Tap(0f, -0.55f), 3.3f to LumaEvent.Tap(), 3.45f to LumaEvent.Tap(), 3.6f to LumaEvent.Tap())),
        Sequence("emotions", 7.2f, events = listOf(
            0.1f to LumaEvent.Emote(Expression.Surprised, 1.2f), 1.3f to LumaEvent.Emote(Expression.Curious, 1.2f),
            2.5f to LumaEvent.Emote(Expression.Confused, 1.2f), 3.7f to LumaEvent.Emote(Expression.Sad, 1.2f),
            4.9f to LumaEvent.Emote(Expression.Shy, 1.1f), 6.0f to LumaEvent.Emote(Expression.Love, 1.2f),
        )),
        Sequence("disappear", 1.8f, events = listOf(0.4f to LumaEvent.Hide)),
    )

    fun run(out: File, mode: String) {
        when (mode) {
            "all" -> { stills(out); vectors(File(out, "svg")); animations(File(out, "animations")) }
            "stills" -> stills(out)
            "svg" -> vectors(File(out, "svg"))
            "animations" -> animations(File(out, "animations"))
            else -> error("Unknown mode $mode (all | stills | svg | animations | preview)")
        }
    }

    fun stills(out: File) {
        out.mkdirs()
        ImageIO.write(renderPose(stillPose(Expression.Happy), 1024, dark = true), "png", File(out, "luma_hero_dark.png"))
        ImageIO.write(renderPose(stillPose(Expression.Happy), 1024, dark = false), "png", File(out, "luma_hero_light.png"))
        ImageIO.write(renderPose(stillPose(Expression.Neutral), 512, dark = true, background = false), "png", File(out, "luma_transparent_512.png"))
        ImageIO.write(expressionSheet(dark = true), "png", File(out, "expressions_dark.png"))
        ImageIO.write(expressionSheet(dark = false), "png", File(out, "expressions_light.png"))
    }

    fun vectors(out: File) {
        out.mkdirs()
        fun svg(pose: LumaPose, style: LumaStyle, bg: Pair<Int, Int>?, title: String): String {
            val c = SvgCanvas(LumaPainter.EXTENT, idPrefix = "luma-" + title.substringAfter("— ").lowercase().replace(Regex("[^a-z0-9]+"), "-").trim('-'))
            LumaPainter.paint(c, pose, style)
            return c.toSvg(1024, bg, title)
        }
        val darkBg = 0xFF0B0E22.toInt() to 0xFF14082A.toInt()
        val lightBg = 0xFFFBFAFD.toInt() to 0xFFECE7F7.toInt()
        File(out, "luma_master_dark.svg").writeText(svg(stillPose(Expression.Neutral), styleFor(true), darkBg, "Luma — master (dark)"))
        File(out, "luma_master_light.svg").writeText(svg(stillPose(Expression.Neutral), styleFor(false), lightBg, "Luma — master (light)"))
        for (e in Expression.entries) {
            File(out, "expression_${e.name.lowercase()}.svg").writeText(svg(stillPose(e), styleFor(true), null, "Luma — ${e.name}"))
        }
    }

    fun animations(out: File, size: Int = 300, fps: Int = 20) {
        out.mkdirs()
        for (seq in sequences) {
            val frames = capture(seq, size, fps)
            writeGif(frames, 1000 / fps, File(out, "${seq.name}.gif"))
            writeStrip(frames, 8, File(out, "${seq.name}_strip.png"))
            println("  ${seq.name}: ${frames.size} frames")
        }
    }

    /** Runs the real controller through a sequence and renders each frame. */
    fun capture(seq: Sequence, size: Int, fps: Int): List<BufferedImage> {
        val c = LumaController(random = Random(5))
        c.idleBehaviours = false
        if (seq.startVisible) {
            c.handle(LumaEvent.Show)
            repeat(fps * 2) { c.update(1f / fps) }
        }
        val pending = seq.events.toMutableList()
        val frames = ArrayList<BufferedImage>()
        val style = styleFor(seq.dark)
        var winX = 0f
        var winY = 0f
        val n = (seq.seconds * fps).toInt()
        for (i in 0 until n) {
            val t = i / fps.toFloat()
            while (pending.isNotEmpty() && pending.first().first <= t) c.handle(pending.removeAt(0).second)
            seq.motion?.invoke(t)?.let { (vx, vy) ->
                c.handle(LumaEvent.DragMove(vx, vy))
                winX += vx / fps
                winY += vy / fps
            }
            val pose = c.update(1f / fps)
            val img = BufferedImage(size, size, BufferedImage.TYPE_INT_ARGB_PRE)
            paintBackground(img, seq.dark)
            val unit = size / (2f * LumaPainter.EXTENT) * 0.8f
            val canvas = Java2DCanvas(img, unitScale = unit, originX = size / 2f + winX * unit * 0.35f, originY = size / 2f + winY * unit * 0.35f)
            LumaPainter.paint(canvas, pose, style)
            canvas.dispose()
            frames += img
        }
        return frames
    }

    private fun writeStrip(frames: List<BufferedImage>, count: Int, file: File) {
        val cell = 200
        val strip = BufferedImage(cell * count, cell, BufferedImage.TYPE_INT_RGB)
        val g = strip.createGraphics()
        g.setRenderingHint(java.awt.RenderingHints.KEY_INTERPOLATION, java.awt.RenderingHints.VALUE_INTERPOLATION_BICUBIC)
        for (k in 0 until count) {
            val f = frames[(k * (frames.size - 1)) / (count - 1)]
            g.drawImage(f, k * cell, 0, cell, cell, null)
        }
        g.dispose()
        ImageIO.write(strip, "png", file)
    }

    fun writeGif(frames: List<BufferedImage>, delayMs: Int, file: File) {
        val writer = ImageIO.getImageWritersBySuffix("gif").next()
        file.delete()
        ImageIO.createImageOutputStream(file).use { ios ->
            writer.output = ios
            writer.prepareWriteSequence(null)
            frames.forEachIndexed { index, frame ->
                val rgb = BufferedImage(frame.width, frame.height, BufferedImage.TYPE_INT_RGB)
                rgb.createGraphics().apply { drawImage(frame, 0, 0, null); dispose() }
                val param = writer.defaultWriteParam
                val meta = writer.getDefaultImageMetadata(ImageTypeSpecifier.createFromRenderedImage(rgb), param)
                val format = meta.nativeMetadataFormatName
                val root = meta.getAsTree(format) as IIOMetadataNode
                val gce = child(root, "GraphicControlExtension")
                gce.setAttribute("disposalMethod", "none")
                gce.setAttribute("userInputFlag", "FALSE")
                gce.setAttribute("transparentColorFlag", "FALSE")
                gce.setAttribute("delayTime", (delayMs / 10).toString())
                gce.setAttribute("transparentColorIndex", "0")
                if (index == 0) {
                    val apps = child(root, "ApplicationExtensions")
                    val app = IIOMetadataNode("ApplicationExtension")
                    app.setAttribute("applicationID", "NETSCAPE")
                    app.setAttribute("authenticationCode", "2.0")
                    app.userObject = byteArrayOf(1, 0, 0) // loop forever
                    apps.appendChild(app)
                }
                meta.setFromTree(format, root)
                writer.writeToSequence(IIOImage(rgb, null, meta), param)
            }
            writer.endWriteSequence()
        }
        writer.dispose()
    }

    private fun child(root: IIOMetadataNode, name: String): IIOMetadataNode {
        for (i in 0 until root.length) if (root.item(i).nodeName == name) return root.item(i) as IIOMetadataNode
        return IIOMetadataNode(name).also { root.appendChild(it) }
    }
}
