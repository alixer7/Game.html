package com.aura.tools.lumaexport

import com.aura.core.artwork.ArtContext
import com.aura.core.artwork.ArtPainters
import com.aura.core.artwork.ArtPalette
import com.aura.core.artwork.ArtQuality
import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VStyle
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.Rect
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.GradientKind
import com.aura.core.model.theme.GradientSpec
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.Palette
import com.aura.core.model.theme.ThemeMode
import com.aura.core.model.theme.ThemeSpec
import java.awt.Color
import java.awt.Font
import java.awt.RenderingHints
import java.awt.image.BufferedImage
import java.awt.image.DataBufferInt
import java.io.File
import javax.imageio.ImageIO
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin

/**
 * Renders the home page of every built-in theme the way the layered compositor stacks it: layers
 * sorted by depth, each drawn into its own buffer and composited with its opacity and blend mode.
 * Widgets are drawn as material placeholders (the real widgets are Compose UI on the device).
 */
object ThemePreview {
    private const val W = 540
    private const val H = 1170 // Galaxy S24 Ultra aspect ratio (1440 × 3120)

    fun run(out: File) {
        val dir = File(out, "themes").apply { mkdirs() }
        val tiles = ArrayList<Pair<String, BufferedImage>>()
        for (theme in BuiltInThemes.all()) {
            val page = theme.scene.pages[theme.scene.homePage]
            val variants = if (theme.lighting.timeOfDay) listOf("night" to 0.04f, "dawn" to 0.255f, "day" to 0.5f, "dusk" to 0.755f).map { (n, p) -> Triple(n, if (p in 0.3f..0.7f) ThemeMode.Light else ThemeMode.Dark, p) }
            else listOf(Triple("dark", ThemeMode.Dark, 0.5f), Triple("light", ThemeMode.Light, 0.5f))
            for ((name, mode, phase) in variants) {
                val img = renderPage(theme, page, mode, phase, W, H)
                val file = File(dir, "${theme.id.removePrefix("aura.").replace('_', '-')}-$name.jpg")
                writeJpeg(toRgb(img), file)
                tiles += "${theme.name.removePrefix("Aura ")} · $name" to img
            }
        }
        writeJpeg(contactSheet(tiles), File(dir, "overview.jpg"))
    }

    private fun writeJpeg(img: BufferedImage, file: File, quality: Float = 0.9f) {
        val writer = ImageIO.getImageWritersByFormatName("jpg").next()
        val param = writer.defaultWriteParam.apply {
            compressionMode = javax.imageio.ImageWriteParam.MODE_EXPLICIT
            compressionQuality = quality
        }
        ImageIO.createImageOutputStream(file).use { stream ->
            writer.output = stream
            writer.write(null, javax.imageio.IIOImage(img, null, null), param)
        }
        writer.dispose()
    }

    fun renderPage(theme: ThemeSpec, page: PageSpec, mode: ThemeMode, dayPhase: Float, w: Int, h: Int): BufferedImage {
        val palette = theme.palette(mode)
        val pageH = h.toFloat() / w
        val out = BufferedImage(w, h, BufferedImage.TYPE_INT_ARGB_PRE)
        out.createGraphics().apply { color = Color(palette.background.argb, true); fillRect(0, 0, w, h); dispose() }
        val art = ArtPalette(
            palette.background.argb, palette.surface.argb, palette.onBackground.argb,
            palette.neon.all().map { it.argb }, palette.isDark,
        )
        for (layer in page.layers.filter { it.visible }.sortedBy { it.depth }) {
            val rect = if (layer.frame.coversPage) Rect(0f, 0f, 1f, pageH) else layer.frame.toRect(pageH)
            if (rect.width <= 0f || rect.height <= 0f) continue
            val buffer = BufferedImage(w, h, BufferedImage.TYPE_INT_ARGB_PRE)
            val canvas = Java2DCanvas(buffer, rect.width * w, rect.left * w, rect.top * w)
            val aspect = rect.height / rect.width
            if (layer.rotation != 0f) {
                canvas.translate(0.5f, aspect / 2f); canvas.rotate(layer.rotation); canvas.translate(-0.5f, -aspect / 2f)
            }
            when (val c = layer.content) {
                is LayerContent.Gradient -> gradient(canvas, c.gradient, palette, theme, aspect)
                is LayerContent.Solid -> canvas.drawPath(VPath().addRoundRect(0f, 0f, 1f, aspect, 0f), VPaint.solid(palette.resolve(c.color, theme.lighting).argb))
                is LayerContent.Artwork -> ArtPainters[c.painter]?.paint(canvas, ArtContext(
                    height = aspect, colors = c.colors.map { palette.resolve(it, theme.lighting).argb }, params = c.params, seed = c.seed,
                    palette = art, dayPhase = dayPhase, quality = ArtQuality.High,
                ))
                is LayerContent.Light -> {
                    val col = palette.resolve(c.color, theme.lighting).argb
                    val r = max(1f, aspect) * 0.5f * c.falloff
                    canvas.drawOval(0.5f, aspect / 2f, 0.5f, aspect / 2f, VPaint(VFill.Radial(0.5f, aspect / 2f, r, intArrayOf(alpha(col, 0.6f * c.intensity), col and 0xFFFFFF), floatArrayOf(0f, 1f))))
                }
                is LayerContent.Effect -> effect(canvas, c, palette.resolve(c.color, theme.lighting).argb, aspect, layer)
                is LayerContent.Widget -> widget(buffer, canvas, layer, c.widget.type, theme, palette, rect, w)
                else -> Unit
            }
            canvas.dispose()
            composite(out, buffer, layer.opacity.coerceIn(0f, 1f), layer.blend.adaptedTo(palette.isDark))
        }
        navBar(out, theme, palette)
        return out
    }

    private fun alpha(c: Int, a: Float) = (((c ushr 24) * a.coerceIn(0f, 1f)).toInt() shl 24) or (c and 0xFFFFFF)

    private fun gradient(canvas: Java2DCanvas, g: GradientSpec, palette: Palette, theme: ThemeSpec, aspect: Float) {
        val colors = g.stops.map { palette.resolve(it.color, theme.lighting).argb }.toIntArray()
        val stops = g.stops.map { it.offset }.toFloatArray()
        val fill = when (g.kind) {
            GradientKind.Radial -> VFill.Radial(g.centerX, g.centerY * aspect, g.radius * max(1f, aspect), colors, stops)
            else -> {
                val a = Math.toRadians(g.angle.toDouble())
                val dx = cos(a).toFloat() * 0.5f
                val dy = sin(a).toFloat() * 0.5f * aspect
                VFill.Linear(0.5f - dx, aspect / 2f - dy, 0.5f + dx, aspect / 2f + dy, colors, stops)
            }
        }
        canvas.drawPath(VPath().addRoundRect(0f, 0f, 1f, aspect, 0f), VPaint(fill))
    }

    private fun effect(canvas: Java2DCanvas, e: LayerContent.Effect, color: Int, aspect: Float, layer: LayerSpec) {
        val rnd = java.util.Random(layer.id.hashCode().toLong())
        val n = (40 * e.density * aspect).toInt()
        repeat(n) {
            val x = rnd.nextFloat()
            val y = rnd.nextFloat() * aspect
            val r = when (e.effect) {
                EffectKind.Fireflies -> 0.004f
                EffectKind.Bubbles -> 0.01f
                else -> 0.0025f
            } * (0.6f + rnd.nextFloat())
            canvas.drawCircle(x, y, r * 4f, VPaint.glow(color, r * 3f, 0.5f))
            canvas.drawCircle(x, y, r, VPaint.solid(color, 0.9f))
        }
    }

    private fun widget(buffer: BufferedImage, canvas: Java2DCanvas, layer: LayerSpec, type: WidgetType, theme: ThemeSpec, palette: Palette, rect: Rect, w: Int) {
        val aspect = rect.height / rect.width
        val onBg = palette.onBackground.argb
        val material: MaterialSpec? = layer.material?.let { theme.materials[it] ?: theme.materials[MaterialRoles.WIDGET] }
        val cornerDp = 26f
        val radius = cornerDp / 360f / rect.width // dp → page units on a 360 dp wide screen
        if (material != null) {
            val tint = palette.resolve(material.tint, theme.lighting).argb
            val body = VPath().addRoundRect(0f, 0f, 1f, aspect, radius)
            val shadow = palette.resolve(material.shadow.color, theme.lighting).argb
            canvas.drawPath(VPath().addRoundRect(0.01f, 0.03f, 0.99f, aspect + 0.03f, radius), VPaint(VFill.Solid(shadow), alpha = 0.6f, blur = 0.04f))
            canvas.drawPath(body, VPaint(VFill.Solid(tint), alpha = (material.opacity * (0.5f + 0.5f * material.tintStrength)).coerceIn(0.05f, 1f)))
            canvas.drawPath(body, VPaint(VFill.Linear(0f, 0f, 0.6f, aspect, intArrayOf(alpha(-1, 0.35f * material.highlight), 0x00FFFFFF), floatArrayOf(0f, 1f))))
            if (material.glow.enabled) {
                val gc = palette.resolve(material.glow.color, theme.lighting).argb
                canvas.drawPath(body, VPaint(VFill.Solid(gc), VStyle.Stroke, 0.02f, alpha = material.glow.intensity * 0.6f, blur = 0.02f))
            }
            val border = palette.resolve(material.border.color, theme.lighting).argb
            canvas.drawPath(body, VPaint(VFill.Linear(0f, 0f, 1f, aspect, intArrayOf(alpha(border, material.border.opacity), alpha(border, material.border.opacity * 0.25f)), floatArrayOf(0f, 1f)), VStyle.Stroke, 0.004f / rect.width))
        }
        // Content placeholders drawn with Java2D text so the preview reads like a home screen.
        val g = buffer.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_TEXT_ANTIALIASING, RenderingHints.VALUE_TEXT_ANTIALIAS_ON)
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        val x = (rect.left * w).toInt()
        val y = (rect.top * w).toInt()
        val pw = (rect.width * w).toInt()
        val ph = (rect.height * w).toInt()
        g.color = Color(onBg, true)
        val accent = Color(palette.resolve(com.aura.core.model.theme.ColorRef.Primary, theme.lighting).argb, true)
        when (type) {
            WidgetType.Clock -> {
                g.font = Font(Font.SANS_SERIF, Font.PLAIN, (ph * 0.48f).toInt().coerceAtMost(120))
                g.drawString("09:41", x + (pw - g.fontMetrics.stringWidth("09:41")) / 2, y + (ph * 0.62f).toInt())
                g.font = Font(Font.SANS_SERIF, Font.PLAIN, (ph * 0.09f).toInt().coerceIn(10, 22))
                val d = "Friday, 18 December"
                g.drawString(d, x + (pw - g.fontMetrics.stringWidth(d)) / 2, y + (ph * 0.82f).toInt())
            }
            WidgetType.Greeting -> {
                g.font = Font(Font.SERIF, Font.PLAIN, (ph * 0.3f).toInt().coerceAtMost(40))
                g.drawString("Good evening", x + pw / 14, y + (ph * 0.55f).toInt())
            }
            else -> {
                val pad = pw / 12
                g.color = accent
                g.fillOval(x + pad, y + pad, pw / 9, pw / 9)
                g.color = Color(onBg and 0xFFFFFF or (0xAA shl 24), true)
                g.font = Font(Font.SANS_SERIF, Font.BOLD, (pw / 14).coerceIn(10, 18))
                g.drawString(type.name, x + pad, y + pad + pw / 9 + g.font.size + 6)
                g.color = Color(onBg and 0xFFFFFF or (0x33 shl 24), true)
                for (i in 0 until 2) g.fillRoundRect(x + pad, y + pad + pw / 9 + g.font.size + 16 + i * 14, (pw - 2 * pad) * (3 - i) / 3, 7, 7, 7)
            }
        }
        g.dispose()
    }

    private fun navBar(out: BufferedImage, theme: ThemeSpec, palette: Palette) {
        val g = out.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        val m = theme.materials[MaterialRoles.NAV]
        val tint = palette.resolve(m?.tint ?: com.aura.core.model.theme.ColorRef.Surface, theme.lighting).argb
        val bw = (W * 0.86f).toInt()
        val bh = 62
        val bx = (W - bw) / 2
        val by = H - bh - 26
        g.color = Color(tint and 0xFFFFFF or ((0.72f * 255).toInt() shl 24), true)
        g.fillRoundRect(bx, by, bw, bh, bh, bh)
        g.color = Color(palette.outline.argb, true)
        g.drawRoundRect(bx, by, bw, bh, bh, bh)
        val accent = palette.resolve(com.aura.core.model.theme.ColorRef.Primary, theme.lighting).argb
        for (i in 0 until 5) {
            val cx = bx + bw * (i + 0.5f) / 5f
            val selected = i == 2
            g.color = Color(if (selected) accent else palette.onSurfaceMuted.argb, true)
            val r = if (selected) 11 else 8
            g.fillOval((cx - r).toInt(), by + bh / 2 - r, 2 * r, 2 * r)
        }
        g.dispose()
    }

    /** Composites a premultiplied layer onto the page with opacity and blend mode. */
    private fun composite(dst: BufferedImage, src: BufferedImage, opacity: Float, blend: LayerBlend) {
        val d = (dst.raster.dataBuffer as DataBufferInt).data
        val s = (src.raster.dataBuffer as DataBufferInt).data
        val o = (opacity * 256).toInt()
        for (i in d.indices) {
            val sp = s[i]
            if (sp == 0) continue
            val sa = ((sp ushr 24) * o) shr 8
            if (sa == 0) continue
            fun sc(shift: Int) = ((((sp ushr shift) and 0xFF) * o) shr 8)
            val sr = sc(16); val sg = sc(8); val sb = sc(0)
            val dp = d[i]
            val da = dp ushr 24; val dr = (dp ushr 16) and 0xFF; val dg = (dp ushr 8) and 0xFF; val db = dp and 0xFF
            val ia = 255 - sa
            val (r, g, b) = when (blend) {
                LayerBlend.Plus -> Triple(min(255, dr + sr), min(255, dg + sg), min(255, db + sb))
                LayerBlend.Screen -> Triple(dr + sr - dr * sr / 255, dg + sg - dg * sg / 255, db + sb - db * sb / 255)
                LayerBlend.Multiply -> Triple((sr * dr + sr * (255 - da) + dr * ia) / 255, (sg * dg + sg * (255 - da) + dg * ia) / 255, (sb * db + sb * (255 - da) + db * ia) / 255)
                else -> Triple(sr + dr * ia / 255, sg + dg * ia / 255, sb + db * ia / 255)
            }
            val a = min(255, sa + da * ia / 255)
            d[i] = (a shl 24) or (min(255, r) shl 16) or (min(255, g) shl 8) or min(255, b)
        }
    }

    private fun toRgb(img: BufferedImage): BufferedImage {
        val out = BufferedImage(img.width, img.height, BufferedImage.TYPE_INT_RGB)
        out.createGraphics().apply { drawImage(img, 0, 0, null); dispose() }
        return out
    }

    private fun contactSheet(tiles: List<Pair<String, BufferedImage>>): BufferedImage {
        val cols = 7
        val tw = 216
        val th = 468
        val label = 34
        val rows = (tiles.size + cols - 1) / cols
        val sheet = BufferedImage(cols * (tw + 16) + 16, rows * (th + label + 16) + 16, BufferedImage.TYPE_INT_RGB)
        val g = sheet.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_INTERPOLATION, RenderingHints.VALUE_INTERPOLATION_BICUBIC)
        g.setRenderingHint(RenderingHints.KEY_TEXT_ANTIALIASING, RenderingHints.VALUE_TEXT_ANTIALIAS_ON)
        g.color = Color(0x16, 0x16, 0x1C)
        g.fillRect(0, 0, sheet.width, sheet.height)
        g.font = Font(Font.SANS_SERIF, Font.PLAIN, 14)
        tiles.forEachIndexed { i, (name, img) ->
            val x = 16 + (i % cols) * (tw + 16)
            val y = 16 + (i / cols) * (th + label + 16)
            g.drawImage(img, x, y, tw, th, null)
            g.color = Color(0xE8, 0xE8, 0xF0)
            g.drawString(name, x, y + th + 22)
        }
        g.dispose()
        return sheet
    }
}
