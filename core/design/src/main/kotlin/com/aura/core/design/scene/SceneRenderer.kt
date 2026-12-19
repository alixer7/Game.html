package com.aura.core.design.scene

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.text.BasicText
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.VectorConverter
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.Stable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.layout.layoutId
import androidx.compose.ui.layout.onPlaced
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.artwork.ArtQuality
import com.aura.core.design.canvas.AndroidVectorCanvas
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.quality.AmbientLevel
import com.aura.core.design.shape.toShape
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraThemeState
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.action.AuraAction
import com.aura.core.model.scene.AnimationKind
import com.aura.core.model.scene.DragBehavior
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.scene.TextAlign
import com.aura.core.model.scene.TextRole
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.MaterialKind
import com.aura.core.model.theme.MotionCategory
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin

/**
 * Renders the live, interactive kinds of layer content that belong to feature modules (Aura
 * widgets, app tiles, hosted Android widgets). The scene renderer positions, transforms, lights
 * and clips them; providers only draw their content.
 */
@Stable
interface SceneContentProvider {
    @Composable fun Widget(layer: LayerSpec, content: LayerContent.Widget, modifier: Modifier)
    @Composable fun App(layer: LayerSpec, content: LayerContent.App, modifier: Modifier)
    @Composable fun AppWidget(layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier)
}

/**
 * A temporary move and scale applied to one layer while the user drags or resizes it. It is read
 * at draw time, so a drag redraws only that layer and recomposes nothing.
 */
@androidx.compose.runtime.Immutable
data class LayerNudge(
    val offset: Offset = Offset.Zero,
    val scale: Float = 1f,
    val origin: TransformOrigin = TransformOrigin.Center,
)

/** Draws nothing for live content; used by previews and thumbnails. */
object StaticSceneContent : SceneContentProvider {
    @Composable override fun Widget(layer: LayerSpec, content: LayerContent.Widget, modifier: Modifier) = Unit
    @Composable override fun App(layer: LayerSpec, content: LayerContent.App, modifier: Modifier) = Unit
    @Composable override fun AppWidget(layer: LayerSpec, content: LayerContent.AppWidget, modifier: Modifier) = Unit
}

/** Page geometry shared by the renderer and the Design Studio's selection overlay. */
object SceneGeometry {
    /** Smallest uniform scale a composition is shrunk to before it is allowed to overflow. */
    const val MIN_FIT = 0.6f

    /**
     * Height of the area layers are laid out in, in page-width units. [top] and [bottom] are the
     * safe-area insets in pixels (status bar, search bar, navigation bar).
     */
    fun pageHeight(size: IntSize, top: Float = 0f, bottom: Float = 0f): Float =
        if (size.width <= 0) 1f else (size.height - top - bottom).coerceAtLeast(1f) / size.width

    /**
     * Where live layers (widgets, apps, groups) go: a page [height] units tall drawn at [unit]
     * pixels per unit from ([left], [top]). A composition authored for a design height that does
     * not fit the safe area is scaled down uniformly and centred, so nothing overlaps on shorter
     * screens; taller screens keep scale 1 and spread out through the frames' anchors.
     */
    data class Fit(val left: Float, val top: Float, val unit: Float, val height: Float, val scale: Float)

    fun fit(size: IntSize, designHeight: Float, top: Float = 0f, bottom: Float = 0f): Fit {
        val w = size.width.toFloat().coerceAtLeast(1f)
        val available = pageHeight(size, top, bottom)
        val scale = if (designHeight <= 0f || available >= designHeight) 1f else (available / designHeight).coerceAtLeast(MIN_FIT)
        return Fit(left = (1f - scale) * w / 2f, top = top, unit = w * scale, height = available / scale, scale = scale)
    }

    /** Layout height in page units for model edits (moves, resizes, free spots). */
    fun layoutHeight(size: IntSize, designHeight: Float, top: Float = 0f, bottom: Float = 0f): Float = fit(size, designHeight, top, bottom).height

    /**
     * Decorative layers (artwork, light, effects) bleed to the page edges: they are positioned in
     * the whole page, ignoring the safe area and the fit scale, so landscapes reach behind the
     * navigation bar instead of stopping above it.
     */
    val LayerSpec.decorative: Boolean get() = kind == LayerKind.Artwork || kind == LayerKind.Light || kind == LayerKind.Effect || kind == LayerKind.Background

    /** The layer's rectangle in pixels, mirrored in right-to-left layouts when the layer asks for it. */
    fun rect(layer: LayerSpec, size: IntSize, rtl: Boolean, top: Float = 0f, bottom: Float = 0f, designHeight: Float = 0f): Rect {
        val w = size.width.toFloat()
        if (layer.frame.coversPage) return Rect(0f, 0f, w, size.height.toFloat())
        val f = if (layer.decorative) Fit(0f, 0f, w, pageHeight(size), 1f) else fit(size, designHeight, top, bottom)
        val r = layer.frame.toRect(f.height)
        var left = f.left + r.left * f.unit; var right = f.left + r.right * f.unit
        if (rtl && layer.mirrorInRtl) { val l = w - right; right = w - left; left = l }
        return Rect(left, f.top + r.top * f.unit, right, f.top + r.bottom * f.unit)
    }

    /** A drag of (dx, dy) pixels as a move in page units for [layer]. */
    fun deltaUnits(layer: LayerSpec, dx: Float, dy: Float, size: IntSize, rtl: Boolean, top: Float = 0f, bottom: Float = 0f, designHeight: Float = 0f): Offset {
        val unit = (if (layer.decorative) size.width.toFloat() else fit(size, designHeight, top, bottom).unit).coerceAtLeast(1f)
        return Offset((if (rtl && layer.mirrorInRtl) -dx else dx) / unit, dy / unit)
    }

    /** Layers under a point, topmost first (page-covering backgrounds excluded). */
    fun hitTest(page: PageSpec, x: Float, y: Float, size: IntSize, rtl: Boolean, top: Float = 0f, bottom: Float = 0f): List<LayerSpec> {
        return page.drawOrder().asReversed().filter { l ->
            l.visible && !l.frame.coversPage && l.kind != LayerKind.Group && rect(l, size, rtl, top, bottom, page.designHeight).contains(Offset(x, y))
        }.ifEmpty {
            if (rtl) return@ifEmpty emptyList()
            val f = fit(size, page.designHeight, top, bottom)
            SceneOps.hitTest(page, (x - f.left) / f.unit, (y - f.top) / f.unit, f.height)
        }
    }
}

private fun isStatic(c: LayerContent) = c is LayerContent.Gradient || c is LayerContent.Solid || c is LayerContent.Artwork || c is LayerContent.Light

/** Pixels of parallax travel at factor 1 and full tilt. */
private val PARALLAX_TRAVEL = 26.dp

/**
 * Aura's layered compositor. Each [LayerSpec] of [page] becomes one hardware layer, positioned in
 * page-width units, transformed (rotation, parallax, ambient animation), clipped, blended, lit
 * and given its material. Artwork is rasterised once and cached; the ambient clock and device
 * tilt are read only inside layer property blocks, so animation never recomposes the page.
 *
 * Widgets and other live content sit between artwork layers by depth like everything else, and
 * receive a blurred [Backdrop] of the static layers below them for frosted materials.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun SceneRenderer(
    page: PageSpec,
    modifier: Modifier = Modifier,
    content: SceneContentProvider = StaticSceneContent,
    parallax: ParallaxState? = null,
    dayPhase: Float = 0.5f,
    editing: Boolean = false,
    filter: (LayerSpec) -> Boolean = { true },
    onAction: (AuraAction, LayerSpec) -> Unit = { _, _ -> },
    onLayerMoved: ((LayerSpec, Offset) -> Unit)? = null,
    provideBackdrop: Boolean = true,
    safeArea: PaddingValues = PaddingValues(0.dp),
    nudges: Map<String, LayerNudge> = emptyMap(),
) {
    val theme = Aura.theme
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val density = LocalDensity.current
    var size by remember { mutableStateOf(IntSize.Zero) }
    val origin = remember { mutableStateOf(Offset.Zero) }
    val layers = remember(page, filter) { page.drawOrder().filter { it.visible && it.opacity > 0.005f && it.content !is LayerContent.Group && filter(it) } }

    // Blurred snapshot of the static layers for frosted surfaces above them.
    var backdrop by remember { mutableStateOf<Backdrop?>(null) }
    val wantsBackdrop = provideBackdrop && theme.quality.blur && size.width > 0
    val staticLayers = remember(layers) { layers.filter { isStatic(it.content) } }
    val followsTime = staticLayers.any { (it.content as? LayerContent.Artwork)?.let { a -> com.aura.core.artwork.ArtPainters[a.painter]?.followsTimeOfDay } == true }
    val backdropPhase = if (followsTime) (dayPhase * 96f).roundToInt() / 96f else 0.5f
    val blurPx = with(density) { (theme.spec.materials.values.filter { it.kind.glassy }.maxOfOrNull { it.blur } ?: 24f).coerceIn(6f, 60f).dp.toPx() }
    LaunchedEffect(wantsBackdrop, staticLayers, theme.palette, theme.lighting, size, backdropPhase, blurPx) {
        if (!wantsBackdrop) { backdrop = null; return@LaunchedEffect }
        val staticPage = page.copy(layers = staticLayers)
        val bmp = withContext(RenderWork.dispatcher) {
            RenderWork.track {
                runCatching { BackdropRenderer.render(staticPage, size.width, size.height, theme.palette, theme.lighting, theme.artPalette, backdropPhase, blurPx) }.getOrNull()
            }
        }
        backdrop = bmp?.let { Backdrop(it.asImageBitmap(), size, origin) }
    }

    val safeTop = with(density) { safeArea.calculateTopPadding().toPx() }
    val safeBottom = with(density) { safeArea.calculateBottomPadding().toPx() }
    CompositionLocalProvider(LocalBackdrop provides backdrop) {
        Layout(
            modifier = modifier
                .onPlaced { origin.value = it.positionInRoot(); size = it.size },
            content = {
                for (layer in layers) key(layer.id) {
                    LayerBox(layer, theme, content, parallax, dayPhase, editing, rtl, size, safeTop, safeBottom, page.designHeight, onAction, onLayerMoved, { nudges[layer.id] }, Modifier.layoutId(layer.id))
                }
            },
        ) { measurables, constraints ->
            val w = if (constraints.hasBoundedWidth) constraints.maxWidth else 1080
            val h = if (constraints.hasBoundedHeight) constraints.maxHeight else (w * page.designHeight).roundToInt()
            val pageSize = IntSize(w, h)
            val byId = layers.associateBy { it.id }
            val placeables = measurables.map { m ->
                val layer = byId[m.layoutId]
                val r = layer?.let { SceneGeometry.rect(it, pageSize, rtl, safeTop, safeBottom, page.designHeight) } ?: Rect(0f, 0f, w.toFloat(), h.toFloat())
                val pw = r.width.roundToInt().coerceAtLeast(0); val ph = r.height.roundToInt().coerceAtLeast(0)
                Triple(m.measure(Constraints.fixed(pw, ph)), r.left.roundToInt(), r.top.roundToInt())
            }
            layout(w, h) {
                // Rect already includes mirroring, so place without automatic RTL mirroring.
                placeables.forEach { (p, x, y) -> p.place(x, y) }
            }
        }
    }
}

private val MaterialKind.glassy: Boolean
    get() = this == MaterialKind.FrostedGlass || this == MaterialKind.LiquidGlass || this == MaterialKind.Holographic || this == MaterialKind.Iridescent || this == MaterialKind.Transparent

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun LayerBox(
    layer: LayerSpec,
    theme: AuraThemeState,
    content: SceneContentProvider,
    parallax: ParallaxState?,
    dayPhase: Float,
    editing: Boolean,
    rtl: Boolean,
    pageSize: IntSize,
    unitTop: Float,
    unitBottom: Float,
    designHeight: Float,
    onAction: (AuraAction, LayerSpec) -> Unit,
    onLayerMoved: ((LayerSpec, Offset) -> Unit)?,
    nudge: () -> LayerNudge?,
    modifier: Modifier,
) {
    val time = LocalAmbientTime.current
    val density = LocalDensity.current
    val haptics = rememberHaptics()
    val scope = rememberCoroutineScope()
    val quality = theme.quality
    val animate = layer.animation.kind != AnimationKind.None && quality.ambient != AmbientLevel.Off && theme.motion.enabled(MotionCategory.Ambient)
    val travel = with(density) { PARALLAX_TRAVEL.toPx() } * theme.motion.intensity.coerceIn(0f, 1.5f).coerceAtLeast(0.4f)
    val tilt = if (quality.parallax && layer.parallax != 0f) parallax else null
    val blend = layer.blend.adaptedTo(theme.isDark)
    val material = layer.materialOverride ?: layer.material?.let { theme.material(it) }
    val clipShape = layer.clip?.toShape()
    val shape = clipShape ?: theme.widgetShape
    val unit = with(density) { 1.dp.toPx() }
    val drag = remember { Animatable(Offset.Zero, Offset.VectorConverter) }
    val anim = layer.animation
    val mirror = if (rtl && layer.mirrorInRtl) -1f else 1f
    // Page-covering layers that move (tilt or ambient drift) are scaled just enough to never
    // reveal their edges.
    val animShift = if (!animate) 0f else unit * abs(anim.amplitude) * when (anim.kind) {
        AnimationKind.Drift -> 10f; AnimationKind.Orbit -> 8f; AnimationKind.Float -> 6f; else -> 0f
    }
    val moveShift = (if (tilt != null) abs(layer.parallax) * travel else 0f) + animShift
    val overscan = if (layer.frame.coversPage && moveShift > 0f && pageSize.width > 0) 1f + 2.2f * moveShift / min(pageSize.width, pageSize.height).coerceAtLeast(1) else 1f

    var m = modifier.graphicsLayer {
        var tx = drag.value.x
        var ty = drag.value.y
        var rot = layer.rotation * mirror
        var scale = overscan
        var a = layer.opacity.coerceIn(0f, 1f)
        if (tilt != null) {
            tx += -tilt.x * layer.parallax * travel
            ty += -tilt.y * layer.parallax * travel * 0.6f
        }
        if (animate) {
            val t = time.value
            val period = anim.periodSec.coerceAtLeast(0.5f)
            val th = (2 * PI * (t / period + anim.phase)).toFloat()
            val amp = anim.amplitude
            when (anim.kind) {
                AnimationKind.Float -> ty += sin(th) * 6f * unit * amp
                AnimationKind.Pulse -> { scale *= 1f + 0.035f * amp * sin(th); a *= 0.88f + 0.12f * sin(th) }
                AnimationKind.Rotate -> rot += 360f * ((t / period + anim.phase) % 1f) * (if (amp < 0) -1f else 1f) * mirror
                AnimationKind.Drift -> { tx += sin(th) * 10f * unit * amp; ty += cos(th * 0.7f) * 6f * unit * amp }
                AnimationKind.Shimmer -> a *= 0.72f + 0.28f * (0.5f + 0.5f * sin(th))
                AnimationKind.Breathe -> scale *= 1f + 0.025f * amp * (0.5f + 0.5f * sin(th))
                AnimationKind.Sway -> rot += sin(th) * 3f * amp
                AnimationKind.Orbit -> { tx += cos(th) * 8f * unit * amp; ty += sin(th) * 8f * unit * amp }
                AnimationKind.None -> Unit
            }
        }
        val n = nudge()
        if (n != null) { tx += n.offset.x; ty += n.offset.y; scale *= n.scale; if (n.scale != 1f) transformOrigin = n.origin }
        translationX = tx
        translationY = ty
        rotationZ = rot
        scaleX = scale
        scaleY = scale
        alpha = a
        if (anim.kind == AnimationKind.Sway) transformOrigin = TransformOrigin(0.5f, 1f)
        if (material == null && clipShape != null) { this.shape = clipShape; clip = true }
        when (blend) {
            LayerBlend.Normal -> Unit
            LayerBlend.Plus -> { compositingStrategy = CompositingStrategy.Offscreen; blendMode = BlendMode.Plus }
            LayerBlend.Screen -> { compositingStrategy = CompositingStrategy.Offscreen; blendMode = BlendMode.Screen }
            LayerBlend.Multiply -> { compositingStrategy = CompositingStrategy.Offscreen; blendMode = BlendMode.Multiply }
            LayerBlend.Overlay -> { compositingStrategy = CompositingStrategy.Offscreen; blendMode = BlendMode.Overlay }
        }
    }

    val lighting = layer.lighting
    if (material != null) {
        val glowOn = lighting.glow
        val g = material.glow.let { base ->
            if (glowOn == null) base
            else base.copy(enabled = glowOn, color = lighting.glowColor ?: base.color, intensity = base.intensity * lighting.glowIntensity)
        }
        val edge = lighting.edgeLight
        val mat = if (edge == null) material else material.copy(border = material.border.copy(lit = edge, opacity = if (edge) material.border.opacity.coerceAtLeast(0.4f) else material.border.opacity))
        m = m.auraSurface(mat, shape, g)
    } else if (lighting.glow == true) {
        m = m.neonGlow(theme.color(lighting.glowColor ?: ColorRef.Primary), shape, intensity = 0.6f * lighting.glowIntensity * theme.lighting.glow)
    }

    val interaction = layer.interaction
    if (!editing && (interaction.tap != null || interaction.longPress != null)) {
        val source = remember { MutableInteractionSource() }
        val label = when (val c = layer.content) { is LayerContent.App -> c.label; is LayerContent.Text -> c.text; else -> layer.name }.orEmpty()
        m = m
            .pressFeedback(source, interaction.feedback)
            .semantics { if (label.isNotBlank()) contentDescription = label; role = Role.Button }
            .combinedClickable(
                interactionSource = source, indication = null,
                onClick = { interaction.tap?.let { if (interaction.haptic) haptics.perform(HapticKind.Tap); onAction(it, layer) } },
                onLongClick = interaction.longPress?.let { lp -> { if (interaction.haptic) haptics.perform(HapticKind.LongPress); onAction(lp, layer) } },
            )
    }
    if (!editing && interaction.drag != DragBehavior.None && !(interaction.drag == DragBehavior.Move && layer.locked)) {
        m = m.pointerInput(layer.id, interaction.drag) {
            detectDragGestures(
                onDragStart = { if (interaction.haptic) haptics.perform(HapticKind.Drag) },
                onDragEnd = {
                    val moved = drag.value
                    if (interaction.drag == DragBehavior.Move && onLayerMoved != null) {
                        onLayerMoved(layer, SceneGeometry.deltaUnits(layer, moved.x, moved.y, pageSize, rtl, unitTop, unitBottom, designHeight))
                        scope.launch { drag.snapTo(Offset.Zero) }
                    } else scope.launch { drag.animateTo(Offset.Zero, theme.motion.spring(MotionCategory.Cards)) }
                },
                onDragCancel = { scope.launch { drag.animateTo(Offset.Zero, theme.motion.spring(MotionCategory.Cards)) } },
            ) { change, amount ->
                change.consume()
                // Elastic layers resist with distance, like a rubber band.
                val k = if (interaction.drag == DragBehavior.Elastic) 1f / (1f + drag.value.getDistance() / (160f * unit)) else 1f
                scope.launch { drag.snapTo(drag.value + amount * k) }
            }
        }
    }

    Box(m) { LayerContentView(layer, theme, content, dayPhase, editing, onAction) }
}

@Composable
private fun LayerContentView(
    layer: LayerSpec,
    theme: AuraThemeState,
    provider: SceneContentProvider,
    dayPhase: Float,
    editing: Boolean,
    onAction: (AuraAction, LayerSpec) -> Unit,
) {
    val full = Modifier.fillMaxSize()
    when (val c = layer.content) {
        is LayerContent.Artwork -> {
            val request = ArtworkRequest(c.painter, c.params, c.colors.map { theme.argb(it) }, c.seed, theme.artPalette, dayPhase, theme.quality.art)
            val resolution = when (theme.quality.art) { ArtQuality.High -> 0.85f; ArtQuality.Medium -> 0.66f; ArtQuality.Low -> 0.5f }
            ArtworkImage(request, full, resolution)
            if (!editing && c.regions.isNotEmpty()) ArtworkRegions(layer, c, onAction)
        }
        is LayerContent.Gradient -> Box(full.drawBehind {
            drawIntoCanvas { cv ->
                val vc = AndroidVectorCanvas(cv.nativeCanvas, size.width)
                ScenePaint.gradient(vc, c.gradient, theme.palette, theme.lighting, size.height / size.width.coerceAtLeast(1f))
                vc.finish()
            }
        })
        is LayerContent.Solid -> Box(full.drawBehind { drawRect(theme.color(c.color)) })
        is LayerContent.Light -> Box(full.drawBehind {
            drawIntoCanvas { cv ->
                val vc = AndroidVectorCanvas(cv.nativeCanvas, size.width)
                ScenePaint.light(vc, theme.argb(c.color), c.intensity * theme.lighting.ambient.coerceIn(0f, 2f), c.falloff, size.height / size.width.coerceAtLeast(1f))
                vc.finish()
            }
        })
        is LayerContent.Image -> {
            val blurPx = with(LocalDensity.current) { c.blur.dp.toPx() }
            SceneImage(c.uri, c.scale, blurPx, c.dim, c.tint?.let { theme.color(it) }, full)
        }
        is LayerContent.Text -> {
            val t = theme.typography
            val style = when (c.role) { TextRole.Display -> t.display; TextRole.Headline -> t.headline; TextRole.Title -> t.title; TextRole.Body -> t.body; TextRole.Label -> t.label }
            val align = when (c.align) { TextAlign.Start -> androidx.compose.ui.text.style.TextAlign.Start; TextAlign.Center -> androidx.compose.ui.text.style.TextAlign.Center; TextAlign.End -> androidx.compose.ui.text.style.TextAlign.End }
            BasicText(c.text, full, style = style.copy(color = theme.color(c.color), textAlign = align))
        }
        is LayerContent.Effect -> ParticleField(c.effect, theme.color(c.color), c.density, c.speed, full)
        is LayerContent.Widget -> provider.Widget(layer, c, full)
        is LayerContent.App -> provider.App(layer, c, full)
        is LayerContent.AppWidget -> provider.AppWidget(layer, c, full)
        LayerContent.Group -> Unit
    }
}

/** Tappable areas painted into artwork (a window, a moon, a plant...). */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ArtworkRegions(layer: LayerSpec, art: LayerContent.Artwork, onAction: (AuraAction, LayerSpec) -> Unit) {
    val haptics = rememberHaptics()
    Layout(content = {
        art.regions.forEach { region ->
            val source = remember { MutableInteractionSource() }
            Box(
                Modifier
                    .clip(androidx.compose.foundation.shape.RoundedCornerShape(50))
                    .pressFeedback(source, com.aura.core.model.scene.PressFeedback.Ripple)
                    .semantics { contentDescription = region.label.ifBlank { region.id }; role = Role.Button }
                    .combinedClickable(interactionSource = source, indication = null, onClick = { haptics.perform(HapticKind.Tap); onAction(region.action, layer) }),
            )
        }
    }) { measurables, constraints ->
        val w = constraints.maxWidth; val h = constraints.maxHeight
        val placed = measurables.mapIndexed { i, m ->
            val r = art.regions[i]
            m.measure(Constraints.fixed((r.width * w).roundToInt().coerceAtLeast(1), (r.height * h).roundToInt().coerceAtLeast(1))) to r
        }
        layout(w, h) { placed.forEach { (p, r) -> p.placeRelative((r.x * w).roundToInt(), (r.y * h).roundToInt()) } }
    }
}

/** A static, non-interactive miniature of a page (theme library cards, page switcher). */
@Composable
fun ScenePreview(page: PageSpec, modifier: Modifier = Modifier, dayPhase: Float = 0.5f) {
    Box(modifier.drawBehind { drawRect(Color.Transparent) }) {
        SceneRenderer(page, Modifier.fillMaxSize(), StaticSceneContent, parallax = null, dayPhase = dayPhase, editing = true, provideBackdrop = false)
    }
}
