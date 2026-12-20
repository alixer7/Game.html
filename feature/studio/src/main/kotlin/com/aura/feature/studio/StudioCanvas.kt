package com.aura.feature.studio

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.min
import com.aura.core.design.nav.navBarHeight
import com.aura.core.design.scene.SceneGeometry
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.theme.ModePreference
import com.aura.core.model.theme.NavBarStyle
import com.aura.core.model.theme.ThemeSpec
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin

/** How the canvas shows the theme's light and dark looks. */
enum class CanvasMode { Theme, Light, Dark }

/**
 * The page being designed, drawn at the size of the real screen and scaled down to fit, with the
 * selection, handles and alignment guides on top. Taps select (a tap on a group member selects
 * the group first), drags move the selection, handles resize it and the round handle above it
 * rotates it. Nothing here is a new gesture system: these are the ordinary editor interactions.
 */
@Composable
internal fun StudioCanvas(
    controller: StudioController,
    theme: ThemeSpec,
    page: PageSpec,
    selection: Set<String>,
    guides: List<SceneOps.Guide>,
    modifier: Modifier = Modifier,
    interactive: Boolean = true,
    mode: CanvasMode = CanvasMode.Theme,
    dayPhase: Float = 0.5f,
    showInterface: Boolean = true,
    showOutlines: Boolean = true,
    snap: Boolean = true,
) {
    val density = LocalDensity.current
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val window = LocalWindowInfo.current.containerSize
    val config by controller.config.collectAsState()
    val outerQuality = Aura.theme.quality
    val statusTop = WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
    val systemNav = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    val navHeight = navBarHeight(theme.nav)
    val safeTop = statusTop + if (config.home.showSearchBar) 68.dp else 12.dp
    val safeBottom = navHeight + if (config.home.showPageIndicator && theme.scene.pages.size > 1) 30.dp else 12.dp
    val shown = when (mode) {
        CanvasMode.Theme -> theme
        CanvasMode.Light -> theme.copy(mode = ModePreference.Light)
        CanvasMode.Dark -> theme.copy(mode = ModePreference.Dark)
    }

    BoxWithConstraints(modifier, contentAlignment = Alignment.Center) {
        val pageW: Dp = with(density) { (if (window.width > 0) window.width else 1080).toDp() }
        val pageH: Dp = with(density) { (if (window.height > 0) window.height else 2340).toDp() }
        val scale = (minOf(maxWidth / pageW, maxHeight / pageH) * 0.94f).coerceAtLeast(0.05f)
        val frameShape = RoundedCornerShape(34.dp * scale)
        Box(
            Modifier
                .size(pageW * scale, pageH * scale)
                .border(1.5.dp, Aura.colors.outline.copy(alpha = 0.9f), frameShape),
            contentAlignment = Alignment.Center,
        ) {
            Box(
                Modifier
                    .requiredSize(pageW, pageH)
                    .graphicsLayer { scaleX = scale; scaleY = scale }
                    .clip(RoundedCornerShape(34.dp))
                    .onSizeChanged { size ->
                        controller.metrics = CanvasMetrics(
                            size = size,
                            safeTop = with(density) { safeTop.toPx() },
                            safeBottom = with(density) { safeBottom.toPx() },
                            rtl = rtl,
                            snapPx = with(density) { 9.dp.toPx() } / scale,
                        )
                    },
            ) {
                AuraTheme(shown, quality = outerQuality) {
                    SceneRenderer(
                        page = page,
                        modifier = Modifier.fillMaxSize(),
                        content = controller.studioHost.content,
                        parallax = null,
                        dayPhase = dayPhase,
                        editing = true,
                        safeArea = PaddingValues(top = safeTop, bottom = safeBottom),
                    )
                    if (showInterface) InterfaceGhost(shown, statusTop, systemNav, navHeight, config.home.showSearchBar, config.home.showPageIndicator && theme.scene.pages.size > 1)
                }
                if (interactive) SelectionLayer(controller, page, selection, guides, scale, rtl, showOutlines, snap)
            }
        }
    }
}

/** Faint outlines of Aura's own interface (search pill, page dots, bottom bar) so layouts can avoid them. */
@Composable
private fun InterfaceGhost(theme: ThemeSpec, statusTop: Dp, systemNav: Dp, navHeight: Dp, search: Boolean, dots: Boolean) {
    val color = Aura.colors.onBackground
    val density = LocalDensity.current
    Canvas(Modifier.fillMaxSize()) {
        val stroke = Stroke(width = 1.dp.toPx(), pathEffect = PathEffect.dashPathEffect(floatArrayOf(8.dp.toPx(), 6.dp.toPx())))
        if (search) {
            val top = statusTop.toPx() + 10.dp.toPx()
            val h = 48.dp.toPx()
            drawRoundRect(color.copy(alpha = 0.05f), Offset(18.dp.toPx(), top), Size(size.width - 36.dp.toPx(), h), CornerRadius(h / 2))
            drawRoundRect(color.copy(alpha = 0.28f), Offset(18.dp.toPx(), top), Size(size.width - 36.dp.toPx(), h), CornerRadius(h / 2), style = stroke)
        }
        val barH = theme.nav.height.dp.toPx()
        val floating = theme.nav.style == NavBarStyle.FloatingPill || theme.nav.style == NavBarStyle.Orbital
        val inset = if (floating) 16.dp.toPx() else 0f
        val bottom = size.height - systemNav.toPx() - if (floating) 14.dp.toPx() else 0f
        val radius = if (floating) with(density) { theme.nav.cornerRadius.dp.toPx() } else 0f
        drawRoundRect(color.copy(alpha = 0.06f), Offset(inset, bottom - barH), Size(size.width - 2 * inset, barH), CornerRadius(radius))
        drawRoundRect(color.copy(alpha = 0.3f), Offset(inset, bottom - barH), Size(size.width - 2 * inset, barH), CornerRadius(radius), style = stroke)
        if (dots) {
            val y = size.height - navHeight.toPx() - 16.dp.toPx()
            for (i in -1..1) drawCircle(color.copy(alpha = if (i == 0) 0.6f else 0.25f), 3.dp.toPx(), Offset(size.width / 2 + i * 14.dp.toPx(), y))
        }
    }
}

private enum class DragTarget { None, Move, Resize, Rotate }

private val Handles = SceneOps.Handle.entries

/** Where each handle sits on a rectangle, as fractions of its width and height (left-to-right). */
private fun SceneOps.Handle.fraction(): Offset = when (this) {
    SceneOps.Handle.TopStart -> Offset(0f, 0f)
    SceneOps.Handle.Top -> Offset(0.5f, 0f)
    SceneOps.Handle.TopEnd -> Offset(1f, 0f)
    SceneOps.Handle.End -> Offset(1f, 0.5f)
    SceneOps.Handle.BottomEnd -> Offset(1f, 1f)
    SceneOps.Handle.Bottom -> Offset(0.5f, 1f)
    SceneOps.Handle.BottomStart -> Offset(0f, 1f)
    SceneOps.Handle.Start -> Offset(0f, 0.5f)
}

/** The model handle for a handle seen on screen; mirrored layers swap their start and end sides. */
private fun SceneOps.Handle.mirrored(): SceneOps.Handle = when (this) {
    SceneOps.Handle.TopStart -> SceneOps.Handle.TopEnd
    SceneOps.Handle.TopEnd -> SceneOps.Handle.TopStart
    SceneOps.Handle.End -> SceneOps.Handle.Start
    SceneOps.Handle.Start -> SceneOps.Handle.End
    SceneOps.Handle.BottomEnd -> SceneOps.Handle.BottomStart
    SceneOps.Handle.BottomStart -> SceneOps.Handle.BottomEnd
    else -> this
}

private fun rotatePoint(p: Offset, center: Offset, degrees: Float): Offset {
    if (degrees == 0f) return p
    val r = Math.toRadians(degrees.toDouble())
    val c = cos(r).toFloat(); val s = sin(r).toFloat()
    val d = p - center
    return Offset(center.x + d.x * c - d.y * s, center.y + d.x * s + d.y * c)
}

@Composable
private fun SelectionLayer(
    controller: StudioController,
    page: PageSpec,
    selection: Set<String>,
    guides: List<SceneOps.Guide>,
    scale: Float,
    rtl: Boolean,
    showOutlines: Boolean,
    snap: Boolean,
) {
    val colors = Aura.colors
    val accent = colors.primary
    val density = LocalDensity.current
    var size by remember { mutableStateOf(IntSize.Zero) }
    val currentPage by rememberUpdatedState(page)
    val currentSelection by rememberUpdatedState(selection)
    val currentSnap by rememberUpdatedState(snap)
    val handleRadius = with(density) { 7.dp.toPx() } / scale
    val touchRadius = with(density) { 22.dp.toPx() } / scale
    val rotateOffset = with(density) { 30.dp.toPx() } / scale

    fun visualRotation(l: LayerSpec) = if (rtl && l.mirrorInRtl) -l.rotation else l.rotation
    fun rectOf(l: LayerSpec): Rect {
        val m = controller.metrics
        return SceneGeometry.rect(l, m.size, m.rtl, m.safeTop, m.safeBottom, currentPage.designHeight)
    }

    val label = selection.mapNotNull { page.layer(it)?.name?.ifBlank { null } }.joinToString()
    Box(
        Modifier
            .fillMaxSize()
            .onSizeChanged { size = it }
            .semantics { if (label.isNotEmpty()) contentDescription = label }
            .pointerInput(controller) {
                detectTapGestures(
                    onTap = { p -> controller.tapCanvas(p.x, p.y) },
                    onLongPress = { p -> controller.tapCanvas(p.x, p.y, additive = true) },
                )
            }
            .pointerInput(controller) {
                var target = DragTarget.None
                var handle = SceneOps.Handle.End
                var total = Offset.Zero
                var rotating: LayerSpec? = null
                var center = Offset.Zero
                var startAngle = 0f
                detectDragGestures(
                    onDragStart = { p ->
                        total = Offset.Zero
                        target = DragTarget.None
                        val p0 = currentPage
                        val selected = currentSelection.mapNotNull { p0.layer(it) }
                        val single = selected.singleOrNull()?.takeIf { !it.frame.coversPage }
                        if (single != null) {
                            val r = rectOf(single)
                            val rot = visualRotation(single)
                            val c = r.center
                            val rotHandle = rotatePoint(Offset(c.x, r.top - rotateOffset), c, rot)
                            if ((p - rotHandle).getDistance() <= touchRadius) {
                                target = DragTarget.Rotate
                                rotating = single
                                center = c
                                startAngle = Math.toDegrees(atan2((p.y - c.y).toDouble(), (p.x - c.x).toDouble())).toFloat()
                                controller.beginRotate(single.id)
                            } else {
                                val hit = Handles.minByOrNull { h ->
                                    val f = h.fraction()
                                    (rotatePoint(Offset(r.left + r.width * f.x, r.top + r.height * f.y), c, rot) - p).getDistance()
                                }
                                if (hit != null) {
                                    val f = hit.fraction()
                                    val hp = rotatePoint(Offset(r.left + r.width * f.x, r.top + r.height * f.y), c, rot)
                                    if ((hp - p).getDistance() <= touchRadius) {
                                        target = DragTarget.Resize
                                        handle = if (rtl && single.mirrorInRtl) hit.mirrored() else hit
                                        rotating = single
                                        controller.beginResize(single.id)
                                    }
                                }
                            }
                        }
                        if (target == DragTarget.None) {
                            val onSelected = selected.any { !it.frame.coversPage && rectOf(it).contains(p) }
                            if (!onSelected) {
                                controller.tapCanvas(p.x, p.y)
                            }
                            if (controller.selection.value.isNotEmpty()) {
                                target = DragTarget.Move
                                controller.beginMove()
                            }
                        }
                    },
                    onDrag = { change, amount ->
                        change.consume()
                        total += amount
                        when (target) {
                            DragTarget.Move -> controller.dragMove(total.x, total.y, currentSnap)
                            DragTarget.Resize -> {
                                // Turn the drag into the layer's own axes when it is rotated.
                                val l = rotating
                                val local = if (l == null) total else rotatePoint(total, Offset.Zero, -visualRotation(l))
                                controller.dragResize(handle, local.x, local.y)
                            }
                            DragTarget.Rotate -> {
                                val l = rotating ?: return@detectDragGestures
                                val p = change.position
                                val angle = Math.toDegrees(atan2((p.y - center.y).toDouble(), (p.x - center.x).toDouble())).toFloat()
                                var delta = angle - startAngle
                                if (rtl && l.mirrorInRtl) delta = -delta
                                controller.dragRotate(l.id, delta, currentSnap)
                            }
                            DragTarget.None -> Unit
                        }
                    },
                    onDragEnd = { controller.endGesture() },
                    onDragCancel = { controller.endGesture() },
                )
            },
    ) {
        Canvas(Modifier.fillMaxSize()) {
            if (size.width == 0) return@Canvas
            val px = 1f / scale
            if (showOutlines) {
                val dash = PathEffect.dashPathEffect(floatArrayOf(6.dp.toPx() * px, 5.dp.toPx() * px))
                page.layers.filter { it.visible && !it.frame.coversPage && it.id !in selection && it.kind != LayerKind.Group }.forEach { l ->
                    val r = rectOf(l)
                    rotate(visualRotation(l), r.center) {
                        drawRect(colors.onBackground.copy(alpha = 0.22f), r.topLeft, r.size, style = Stroke(1.dp.toPx() * px, pathEffect = dash))
                    }
                }
            }
            guides.forEach { g ->
                val pos = g.position * size.width
                val stroke = 1.dp.toPx() * px
                if (g.vertical) drawLine(colors.secondary, Offset(pos, 0f), Offset(pos, size.height.toFloat()), stroke)
                else drawLine(colors.secondary, Offset(0f, pos), Offset(size.width.toFloat(), pos), stroke)
            }
            val selected = selection.mapNotNull { page.layer(it) }
            val single = selected.singleOrNull()
            selected.forEach { l ->
                if (l.frame.coversPage) {
                    drawRect(accent, Offset.Zero, Size(size.width.toFloat(), size.height.toFloat()), style = Stroke(3.dp.toPx() * px))
                    return@forEach
                }
                val r = rectOf(l)
                rotate(visualRotation(l), r.center) {
                    drawRect(accent.copy(alpha = 0.08f), r.topLeft, r.size)
                    drawRect(accent, r.topLeft, r.size, style = Stroke(2.dp.toPx() * px))
                    if (l == single && !l.locked) {
                        drawLine(accent, Offset(r.center.x, r.top), Offset(r.center.x, r.top - rotateOffset), 1.5.dp.toPx() * px)
                        handleDot(Offset(r.center.x, r.top - rotateOffset), handleRadius, accent, colors.surface)
                        Handles.forEach { h ->
                            val f = h.fraction()
                            handleDot(Offset(r.left + r.width * f.x, r.top + r.height * f.y), handleRadius * if (f.x == 0.5f || f.y == 0.5f) 0.8f else 1f, accent, colors.surface)
                        }
                    }
                    if (l.locked) lockBadge(Offset(r.left, r.top), handleRadius * 1.6f, accent, colors.surface)
                }
            }
        }
    }
}

private fun DrawScope.handleDot(at: Offset, radius: Float, ring: Color, fill: Color) {
    drawCircle(fill, radius, at)
    drawCircle(ring, radius, at, style = Stroke(radius * 0.4f))
}

/** A small padlock drawn at a locked layer's corner. */
private fun DrawScope.lockBadge(at: Offset, radius: Float, ring: Color, fill: Color) {
    val c = Offset(at.x + radius, at.y + radius)
    drawCircle(ring, radius, c)
    val w = radius * 0.9f; val h = radius * 0.7f
    drawRoundRect(fill, Offset(c.x - w / 2, c.y - h * 0.2f), Size(w, h), CornerRadius(radius * 0.15f))
    val path = Path().apply {
        moveTo(c.x - w * 0.3f, c.y - h * 0.2f)
        lineTo(c.x - w * 0.3f, c.y - h * 0.55f)
        cubicTo(c.x - w * 0.3f, c.y - h * 1.05f, c.x + w * 0.3f, c.y - h * 1.05f, c.x + w * 0.3f, c.y - h * 0.55f)
        lineTo(c.x + w * 0.3f, c.y - h * 0.2f)
    }
    drawPath(path, fill, style = Stroke(radius * 0.18f))
}
