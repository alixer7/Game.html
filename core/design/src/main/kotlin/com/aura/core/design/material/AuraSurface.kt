package com.aura.core.design.material

import android.graphics.BlurMaskFilter
import android.os.Build
import androidx.compose.runtime.Composable
import androidx.compose.runtime.State
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.addOutline
import androidx.compose.ui.graphics.ShaderBrush
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.asAndroidPath
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.layout.onPlaced
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.scene.Backdrop
import com.aura.core.design.scene.LocalBackdrop
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.GlowSpec
import com.aura.core.model.theme.MaterialKind
import com.aura.core.model.theme.MaterialSpec
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin

private val GLASSY = setOf(MaterialKind.FrostedGlass, MaterialKind.LiquidGlass, MaterialKind.Holographic, MaterialKind.Iridescent, MaterialKind.Transparent)

/**
 * Aura's material renderer. Draws, in order: outer neon glow (light bleeding onto what is behind),
 * soft shadow, frosted backdrop, the material's base, its sheen, grain, reflection band, top
 * highlight, press light and a lit border; then the content, clipped to [shape].
 *
 * Expensive parts follow the render quality: the backdrop needs blur to be allowed, AGSL sheen
 * needs shaders, holographic motion needs ambient animation.
 */
@Composable
fun Modifier.auraSurface(
    material: MaterialSpec,
    shape: Shape = Aura.theme.cardShape,
    glow: GlowSpec? = null,
    pressed: State<Float>? = null,
    clipContent: Boolean = true,
): Modifier {
    val theme = Aura.theme
    val quality = theme.quality
    val colors = theme.colors
    val lighting = theme.lighting
    val backdrop = LocalBackdrop.current
    val time = LocalAmbientTime.current
    val position = remember { mutableStateOf(Offset.Zero) }
    val g = glow ?: material.glow
    val tint = theme.color(material.tint)
    val glowColor = theme.color(g.color)
    val borderColor = theme.color(material.border.color)
    val shadowColor = theme.color(material.shadow.color)
    val dark = colors.isDark
    val useShader = quality.shaders && Build.VERSION.SDK_INT >= 33 &&
        material.kind in setOf(MaterialKind.Holographic, MaterialKind.Iridescent, MaterialKind.LiquidGlass)
    val sheen = remember(useShader) { if (useShader && Build.VERSION.SDK_INT >= 33) SheenShader() else null }
    val animateSheen = sheen != null && material.kind == MaterialKind.Holographic && quality.ambient != com.aura.core.design.quality.AmbientLevel.Off
    val lightAngle = Math.toRadians(lighting.lightAngle.toDouble())

    return this
        .onPlaced { position.value = it.positionInRoot() }
        .drawWithCache {
            val outline = shape.createOutline(size, layoutDirection, this)
            val path = Path().apply { addOutline(outline) }
            val native = path.asAndroidPath()
            val glowOn = g.enabled && lighting.glow > 0.01f && g.intensity > 0.01f
            val glowPaint = if (glowOn) android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply {
                color = glowColor.toArgb()
                alpha = ((g.intensity * lighting.glow * (if (dark) 0.85f else 0.55f)).coerceIn(0f, 1f) * 255).roundToInt()
                val r = (g.radius * (0.6f + lighting.bleed)).dp.toPx().coerceAtLeast(1f)
                maskFilter = BlurMaskFilter(r, BlurMaskFilter.Blur.NORMAL)
            } else null
            val glowSpread = g.spread.dp.toPx()
            val shadowOn = material.shadow.elevation > 0.5f && lighting.shadow > 0.01f
            val shadowPaint = if (shadowOn) android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply {
                color = shadowColor.toArgb()
                alpha = ((shadowColor.alpha * lighting.shadow * (if (dark) 1.1f else 0.7f)).coerceIn(0f, 1f) * 255).roundToInt()
                maskFilter = BlurMaskFilter((material.shadow.elevation * material.shadow.softness).dp.toPx().coerceAtLeast(1f), BlurMaskFilter.Blur.NORMAL)
            } else null
            val shadowDy = material.shadow.offsetY.dp.toPx()
            val op = material.opacity.coerceIn(0f, 1f)
            val glassy = material.kind in GLASSY && material.blur > 1f && quality.blur && backdrop != null
            // Without a live backdrop glass needs a denser tint to keep text readable.
            val tintAlpha = when {
                material.kind == MaterialKind.Transparent -> op * 0.18f
                glassy -> op * material.tintStrength.coerceIn(0f, 1f)
                material.kind in GLASSY -> (op * 0.75f + 0.2f).coerceAtMost(0.96f)
                else -> op
            }
            val base: Brush = baseBrush(material.kind, size, tint, colors.primary, colors.secondary, colors.tertiary, glowColor, lightAngle, dark)
            val reflectionAlpha = material.reflection.coerceIn(0f, 1f) * lighting.reflection.coerceIn(0f, 2f) * (if (dark) 0.16f else 0.3f)
            val reflection = Brush.linearGradient(
                0f to Color.Transparent, 0.42f to Color.White.copy(alpha = reflectionAlpha), 0.5f to Color.White.copy(alpha = reflectionAlpha * 0.4f), 0.58f to Color.Transparent,
                start = Offset(0f, 0f), end = Offset(size.width * 0.9f, size.height * 0.9f),
            )
            val highlight = Brush.verticalGradient(
                0f to Color.White.copy(alpha = material.highlight.coerceIn(0f, 1f) * (if (dark) 0.22f else 0.6f)),
                0.35f to Color.Transparent,
            )
            val bw = material.border.width.dp.toPx()
            val borderAlpha = material.border.opacity.coerceIn(0f, 1f) * lighting.edgeLight.coerceIn(0f, 2f).coerceAtMost(1f)
            val lx = (cos(lightAngle) * 0.5 + 0.5).toFloat(); val ly = (sin(lightAngle) * 0.5 + 0.5).toFloat()
            val litBorder = if (material.border.lit) Brush.linearGradient(
                listOf(lerp(borderColor, Color.White, if (dark) 0.35f else 0.1f).copy(alpha = borderAlpha), borderColor.copy(alpha = borderAlpha * 0.25f), glowColor.copy(alpha = borderAlpha * (if (g.enabled) 0.8f else 0.35f))),
                start = Offset(size.width * lx, size.height * ly), end = Offset(size.width * (1 - lx), size.height * (1 - ly)),
            ) else androidx.compose.ui.graphics.SolidColor(borderColor.copy(alpha = borderAlpha))
            val grainAlpha = material.roughness.coerceIn(0f, 1f) * (if (dark) 0.12f else 0.08f) *
                (if (material.kind == MaterialKind.Matte || material.kind == MaterialKind.Ceramic) 1.6f else 1f)

            onDrawWithContent {
                drawIntoCanvas { c ->
                    val nc = c.nativeCanvas
                    shadowPaint?.let { nc.save(); nc.translate(0f, shadowDy); nc.drawPath(native, it); nc.restore() }
                    glowPaint?.let {
                        if (glowSpread > 0f) { nc.save(); nc.scale(1f + glowSpread / size.width, 1f + glowSpread / size.height, size.width / 2f, size.height / 2f); nc.drawPath(native, it); nc.restore() }
                        else nc.drawPath(native, it)
                    }
                }
                clipPath(path) {
                    if (glassy) drawBackdrop(backdrop!!, position.value, material.refraction)
                    drawRect(base, alpha = tintAlpha)
                    when {
                        sheen != null -> {
                            val t = if (animateSheen) time.value else 0f
                            val mode = when (material.kind) { MaterialKind.Holographic -> 0f; MaterialKind.Iridescent -> 1f; else -> 2f }
                            sheen.update(size.width, size.height, t, 0f, 0f, colors.primary, colors.secondary, colors.tertiary, op * (if (mode == 2f) 0.8f else 0.45f), mode)
                            drawRect(ShaderBrush(sheen.shader))
                        }
                        material.kind == MaterialKind.Holographic || material.kind == MaterialKind.Iridescent -> drawRect(
                            Brush.linearGradient(listOf(colors.primary, colors.secondary, colors.tertiary, colors.primary), Offset.Zero, Offset(size.width, size.height)),
                            alpha = op * 0.22f,
                        )
                        material.kind == MaterialKind.Titanium -> drawRect(Textures.brushedBrush, alpha = 0.35f)
                        else -> Unit
                    }
                    if (grainAlpha > 0.003f) drawRect(Textures.grainBrush, alpha = grainAlpha)
                    if (reflectionAlpha > 0.003f) drawRect(reflection)
                    drawRect(highlight)
                    pressed?.value?.takeIf { it > 0.001f }?.let { p -> drawRect(colors.primary.copy(alpha = 0.1f * p)) }
                    if (clipContent) this@onDrawWithContent.drawContent()
                }
                if (bw > 0f && borderAlpha > 0.003f) drawPath(path, litBorder, style = Stroke(bw))
                if (!clipContent) drawContent()
            }
        }
}

private fun baseBrush(kind: MaterialKind, size: Size, tint: Color, p: Color, s: Color, t: Color, glow: Color, angle: Double, dark: Boolean): Brush {
    val dx = (cos(angle) * size.width).toFloat(); val dy = (sin(angle) * size.height).toFloat()
    val start = Offset(size.width / 2f - dx / 2f, size.height / 2f - dy / 2f)
    val end = Offset(size.width / 2f + dx / 2f, size.height / 2f + dy / 2f)
    return when (kind) {
        MaterialKind.FrostedGlass, MaterialKind.Transparent -> Brush.verticalGradient(listOf(lerp(tint, Color.White, if (dark) 0.06f else 0.25f), tint))
        MaterialKind.LiquidGlass -> Brush.verticalGradient(listOf(lerp(tint, Color.White, if (dark) 0.1f else 0.35f), tint, lerp(tint, p, 0.08f)))
        MaterialKind.Pearl -> Brush.linearGradient(listOf(lerp(tint, Color.White, 0.45f), tint, lerp(tint, s, 0.07f), lerp(tint, Color.White, 0.25f)), start, end)
        MaterialKind.Ceramic -> Brush.radialGradient(listOf(lerp(tint, Color.White, if (dark) 0.08f else 0.3f), tint), Offset(size.width * 0.3f, size.height * 0.2f), max(size.width, size.height))
        MaterialKind.Matte -> androidx.compose.ui.graphics.SolidColor(tint)
        MaterialKind.Metallic -> Brush.linearGradient(
            listOf(lerp(tint, Color.Black, 0.15f), lerp(tint, Color.White, 0.4f), lerp(tint, Color.Black, 0.1f), lerp(tint, Color.White, 0.22f), lerp(tint, Color.Black, 0.2f)), start, end,
        )
        MaterialKind.Titanium -> Brush.linearGradient(listOf(lerp(tint, Color(0xFF8A94A6), 0.35f), lerp(tint, Color.White, 0.18f), lerp(tint, Color(0xFF5B6475), 0.3f)), start, end)
        MaterialKind.Holographic, MaterialKind.Iridescent -> Brush.linearGradient(listOf(lerp(tint, p, 0.12f), tint, lerp(tint, t, 0.12f)), Offset.Zero, Offset(size.width, size.height))
        MaterialKind.Illuminated -> Brush.radialGradient(listOf(lerp(tint, glow, 0.55f), lerp(tint, glow, 0.15f), tint), Offset(size.width / 2f, size.height * 0.35f), max(size.width, size.height) * 0.8f)
    }
}

/** Draws the part of the blurred backdrop that lies behind this surface. */
private fun DrawScope.drawBackdrop(b: Backdrop, pos: Offset, refraction: Float) {
    val img = b.image
    if (b.areaSize.width <= 0 || b.areaSize.height <= 0) return
    val sx = img.width.toFloat() / b.areaSize.width
    val sy = img.height.toFloat() / b.areaSize.height
    // Refraction magnifies the backdrop slightly toward the centre, like a lens.
    val zoom = 1f + refraction.coerceIn(0f, 1f) * 0.08f
    val w = size.width / zoom; val h = size.height / zoom
    val left = (pos.x - b.originInRoot.x) + (size.width - w) / 2f
    val top = (pos.y - b.originInRoot.y) + (size.height - h) / 2f
    var srcL = left * sx; var srcT = top * sy
    var srcR = (left + w) * sx; var srcB = (top + h) * sy
    var dstL = 0f; var dstT = 0f; var dstR = size.width; var dstB = size.height
    val kx = size.width / (srcR - srcL).coerceAtLeast(1e-3f); val ky = size.height / (srcB - srcT).coerceAtLeast(1e-3f)
    if (srcL < 0f) { dstL += -srcL * kx; srcL = 0f }
    if (srcT < 0f) { dstT += -srcT * ky; srcT = 0f }
    if (srcR > img.width) { dstR -= (srcR - img.width) * kx; srcR = img.width.toFloat() }
    if (srcB > img.height) { dstB -= (srcB - img.height) * ky; srcB = img.height.toFloat() }
    if (srcR - srcL < 1f || srcB - srcT < 1f || dstR <= dstL || dstB <= dstT) return
    drawImage(
        img,
        srcOffset = IntOffset(srcL.roundToInt(), srcT.roundToInt()),
        srcSize = IntSize(min((srcR - srcL).roundToInt(), img.width - srcL.roundToInt()).coerceAtLeast(1), min((srcB - srcT).roundToInt(), img.height - srcT.roundToInt()).coerceAtLeast(1)),
        dstOffset = IntOffset(dstL.roundToInt(), dstT.roundToInt()),
        dstSize = IntSize((dstR - dstL).roundToInt().coerceAtLeast(1), (dstB - dstT).roundToInt().coerceAtLeast(1)),
        filterQuality = FilterQuality.Low,
    )
}
