package com.aura.feature.home

import androidx.activity.compose.BackHandler
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.wrapContentSize
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.paneTitle
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.action.AuraAction
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MenuStyle
import com.aura.core.model.theme.MenuStyleSpec
import com.aura.core.model.theme.MotionCategory
import com.aura.core.widgets.press
import kotlinx.coroutines.delay
import kotlinx.coroutines.joinAll
import kotlinx.coroutines.launch
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.math.sqrt

data class HomeMenuItem(val id: String, val label: String, val icon: ImageVector, val action: AuraAction)

/**
 * The menu that opens where the user long-pressed an empty part of the home screen. Six
 * presentations share one behaviour: items spring out of the touch point in sequence, every item
 * is a large labelled target, tapping outside or Back closes it, and reduced motion turns the
 * entrance into a fade.
 */
@Composable
fun HomeContextMenu(
    anchor: Offset,
    items: List<HomeMenuItem>,
    style: MenuStyle,
    spec: MenuStyleSpec,
    speed: Float,
    onSelect: (HomeMenuItem) -> Unit,
    onDismissed: () -> Unit,
) {
    val motion = Aura.motion
    val haptics = rememberHaptics()
    val scope = rememberCoroutineScope()
    val anims = remember(items) { items.map { Animatable(0f) } }
    val backdrop = remember { Animatable(0f) }
    var closing by remember { mutableStateOf(false) }
    val stepMs = (34 / speed.coerceIn(0.25f, 4f)).roundToInt()

    LaunchedEffect(items) {
        haptics.perform(HapticKind.LongPress)
        launch { backdrop.animateTo(1f, motion.fade(180)) }
        anims.forEachIndexed { i, a ->
            launch {
                if (motion.enabled(MotionCategory.Menus)) delay(motion.staggerDelay(0) + i.toLong() * stepMs)
                a.animateTo(1f, if (motion.enabled(MotionCategory.Menus)) motion.spring(MotionCategory.Menus) else motion.fade(140))
            }
        }
    }
    fun close(then: (() -> Unit)? = null) {
        if (closing) return
        closing = true
        scope.launch {
            val jobs = anims.map { a -> launch { a.animateTo(0f, tween((120 / speed).roundToInt().coerceAtLeast(60))) } } + launch { backdrop.animateTo(0f, tween(140)) }
            jobs.joinAll()
            onDismissed()
            then?.invoke()
        }
    }
    BackHandler { close() }

    // A spotlight: darker around the menu, lighter toward the edges, never too faint to read over.
    val dim = spec.dimBackdrop.coerceIn(0.18f, 0.8f)
    val menuTitle = androidx.compose.ui.res.stringResource(R.string.home_menu_title)
    BoxWithConstraints(
        Modifier.fillMaxSize()
            .drawBehind {
                val p = backdrop.value
                drawRect(
                    Brush.radialGradient(
                        listOf(Color.Black.copy(alpha = (dim + 0.3f).coerceAtMost(0.75f) * p), Color.Black.copy(alpha = dim * p)),
                        center = anchor, radius = size.maxDimension * 0.55f,
                    ),
                )
            }
            .pointerInput(Unit) { detectTapGestures { close() } }
            .semantics { paneTitle = menuTitle },
    ) {
        val density = LocalDensity.current
        val w = constraints.maxWidth.toFloat()
        val h = constraints.maxHeight.toFloat()
        val scale = spec.scale.coerceIn(0.7f, 1.4f)
        val select: (HomeMenuItem) -> Unit = { item -> haptics.perform(HapticKind.Confirm); close { onSelect(item) } }
        when (style) {
            MenuStyle.List -> ListMenu(anchor, w, h, items, anims, spec, select)
            MenuStyle.Stack -> StackMenu(anchor, w, h, items, anims, spec, select)
            else -> {
                val itemPx = with(density) { (58.dp * scale).toPx() }
                val labelPx = if (spec.showLabels) with(density) { 22.dp.toPx() } else 0f
                val positions = radialLayout(style, anchor, w, h, items.size, itemPx, labelPx, with(density) { 1.dp.toPx() } * scale)
                if (style == MenuStyle.Bloom || style == MenuStyle.Orbit) CenterGlow(positions.center, anims.firstOrNull())
                items.forEachIndexed { i, item ->
                    val target = positions.items[i]
                    val sizeDp = with(density) { (if (style == MenuStyle.Bubbles) itemPx * bubbleScale(i) else itemPx).toDp() }
                    OrbItem(item, positions.center, target, anims[i], sizeDp, style, spec, select)
                }
            }
        }
    }
}

private class RadialPositions(val center: Offset, val items: List<Offset>)

/** Item centres for the radial styles, with the whole figure shifted to stay on screen. */
private fun radialLayout(style: MenuStyle, anchor: Offset, w: Float, h: Float, n: Int, item: Float, label: Float, unit: Float): RadialPositions {
    val margin = 16f * unit + item / 2f
    return when (style) {
        MenuStyle.Arc -> {
            val r = (128f + n * 4f) * unit
            val up = anchor.y > h * 0.42f
            val cx = anchor.x.coerceIn(r + margin, (w - r - margin).coerceAtLeast(r + margin))
            val cy = if (up) anchor.y.coerceIn(r + margin + label, h - margin) else anchor.y.coerceIn(margin, h - r - margin - label)
            val start = if (up) PI.toFloat() * 1.06f else PI.toFloat() * 0.06f
            val sweep = PI.toFloat() * 0.88f
            RadialPositions(Offset(cx, cy), List(n) { i ->
                val a = start + sweep * (if (n == 1) 0.5f else i / (n - 1f))
                Offset(cx + cos(a) * r, cy + sin(a) * r)
            })
        }
        MenuStyle.Bubbles -> {
            // Sunflower spiral: dense, organic and evenly spread.
            val c = item * 1.02f
            val pts = List(n) { i ->
                val rr = c * sqrt(i + 0.8f)
                val a = i * 2.39996f
                Offset(cos(a) * rr, sin(a) * rr)
            }
            val ext = (pts.maxOfOrNull { it.getDistance() } ?: 0f) + item * 0.6f
            val cx = anchor.x.coerceIn(ext + 8f * unit, (w - ext - 8f * unit).coerceAtLeast(ext + 8f * unit))
            val cy = anchor.y.coerceIn(ext + 8f * unit, (h - ext - label - 8f * unit).coerceAtLeast(ext + 8f * unit))
            RadialPositions(Offset(cx, cy), pts.map { Offset(cx + it.x, cy + it.y) })
        }
        else -> {
            val r = (96f + n * 6f) * unit
            val cx = anchor.x.coerceIn(r + margin, (w - r - margin).coerceAtLeast(r + margin))
            val cy = anchor.y.coerceIn(r + margin, (h - r - margin - label).coerceAtLeast(r + margin))
            RadialPositions(Offset(cx, cy), List(n) { i ->
                val a = -PI.toFloat() / 2f + 2f * PI.toFloat() * i / n
                Offset(cx + cos(a) * r, cy + sin(a) * r)
            })
        }
    }
}

private fun bubbleScale(i: Int): Float = floatArrayOf(1.18f, 0.94f, 1.04f, 0.88f, 1.1f, 0.92f, 1f, 0.86f, 1.06f, 0.9f)[i % 10]

@Composable
private fun CenterGlow(center: Offset, progress: Animatable<Float, *>?) {
    val primary = Aura.colors.primary
    val secondary = Aura.colors.secondary
    Canvas(Modifier.fillMaxSize()) {
        val p = progress?.value?.coerceIn(0f, 1.2f) ?: 1f
        val r = 150.dp.toPx() * p
        if (r > 1f) drawCircle(Brush.radialGradient(listOf(primary.copy(alpha = 0.35f), secondary.copy(alpha = 0.12f), Color.Transparent), center = center, radius = r), r, center)
    }
}

@Composable
private fun OrbItem(
    item: HomeMenuItem, center: Offset, target: Offset, anim: Animatable<Float, *>, size: Dp, style: MenuStyle,
    spec: MenuStyleSpec, onSelect: (HomeMenuItem) -> Unit,
) {
    val theme = Aura.theme
    val time = LocalAmbientTime.current
    val density = LocalDensity.current
    val sizePx = with(density) { size.toPx() }
    Column(
        Modifier
            .offset { IntOffset((center.x - sizePx).roundToInt(), (center.y - sizePx / 2f).roundToInt()) }
            .width(size * 2)
            .graphicsLayer {
                val p = anim.value
                var tx = (target.x - center.x) * p
                var ty = (target.y - center.y) * p
                when (style) {
                    // Petals unfurl: a quarter turn as they travel.
                    MenuStyle.Bloom -> { val a = (1f - p) * 0.9f; val x = tx * cos(a) - ty * sin(a); val y = tx * sin(a) + ty * cos(a); tx = x; ty = y }
                    MenuStyle.Bubbles -> ty += sin(time.value * 1.1f + target.x * 0.01f) * 3.dp.toPx() * p
                    MenuStyle.Orbit -> { val a = time.value * 0.05f; val x = tx * cos(a) - ty * sin(a); val y = tx * sin(a) + ty * cos(a); tx = x; ty = y }
                    else -> Unit
                }
                translationX = tx
                translationY = ty
                val s = p.coerceIn(0f, 1.3f)
                scaleX = s; scaleY = s
                alpha = p.coerceIn(0f, 1f)
            },
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(
            Modifier.size(size)
                .auraSurface(theme.material(spec.material), CircleShape)
                .press(feedback = PressFeedback.Glow) { onSelect(item) }
                .semantics(mergeDescendants = true) { contentDescription = item.label },
            contentAlignment = Alignment.Center,
        ) { Icon(item.icon, null, Modifier.size(size * 0.42f), tint = theme.colors.primary) }
        if (spec.showLabels) {
            Spacer(Modifier.height(4.dp))
            Text(
                item.label, style = Aura.typography.caption, color = Color.White, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center,
                modifier = Modifier.clip(RoundedCornerShape(50)).background(Color.Black.copy(alpha = 0.35f)).padding(horizontal = 8.dp, vertical = 2.dp),
            )
        }
    }
}

@Composable
private fun StackMenu(anchor: Offset, w: Float, h: Float, items: List<HomeMenuItem>, anims: List<Animatable<Float, *>>, spec: MenuStyleSpec, onSelect: (HomeMenuItem) -> Unit) {
    val theme = Aura.theme
    val density = LocalDensity.current
    val rowH = with(density) { 54.dp.toPx() }
    val gap = with(density) { 8.dp.toPx() }
    val widthPx = with(density) { 228.dp.toPx() }
    val total = items.size * (rowH + gap)
    val up = anchor.y - total > with(density) { 24.dp.toPx() }
    val left = (anchor.x - widthPx / 2f).coerceIn(with(density) { 16.dp.toPx() }, w - widthPx - with(density) { 16.dp.toPx() })
    items.forEachIndexed { i, item ->
        val y = if (up) anchor.y - (i + 1) * (rowH + gap) else (anchor.y + gap + i * (rowH + gap)).coerceAtMost(h - rowH)
        Row(
            Modifier
                .offset { IntOffset(left.roundToInt(), y.roundToInt()) }
                .width(with(density) { widthPx.toDp() })
                .height(with(density) { rowH.toDp() })
                .graphicsLayer {
                    val p = anims[i].value
                    translationY = (anchor.y - y) * (1f - p) * 0.6f
                    alpha = p.coerceIn(0f, 1f)
                    val s = 0.85f + 0.15f * p.coerceIn(0f, 1.2f)
                    scaleX = s; scaleY = s
                }
                .auraSurface(theme.material(spec.material), RoundedCornerShape(50))
                .press { onSelect(item) }
                .padding(horizontal = 18.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(item.icon, null, Modifier.size(22.dp), tint = theme.colors.primary)
            Spacer(Modifier.width(14.dp))
            Text(item.label, style = Aura.typography.label, color = theme.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun ListMenu(anchor: Offset, w: Float, h: Float, items: List<HomeMenuItem>, anims: List<Animatable<Float, *>>, spec: MenuStyleSpec, onSelect: (HomeMenuItem) -> Unit) {
    val theme = Aura.theme
    val density = LocalDensity.current
    val widthPx = with(density) { 248.dp.toPx() }
    val heightPx = with(density) { (items.size * 52 + 16).dp.toPx() }
    val margin = with(density) { 16.dp.toPx() }
    val left = anchor.x.coerceIn(margin, (w - widthPx - margin).coerceAtLeast(margin))
    val top = (if (anchor.y + heightPx < h - margin) anchor.y else anchor.y - heightPx).coerceIn(margin, (h - heightPx - margin).coerceAtLeast(margin))
    val first = anims.firstOrNull()
    Column(
        Modifier
            .offset { IntOffset(left.roundToInt(), top.roundToInt()) }
            .width(with(density) { widthPx.toDp() })
            .wrapContentSize()
            .graphicsLayer {
                val p = first?.value ?: 1f
                transformOrigin = androidx.compose.ui.graphics.TransformOrigin(((anchor.x - left) / widthPx).coerceIn(0f, 1f), ((anchor.y - top) / heightPx).coerceIn(0f, 1f))
                val s = 0.6f + 0.4f * p.coerceIn(0f, 1.1f)
                scaleX = s; scaleY = s
                alpha = p.coerceIn(0f, 1f)
            }
            .auraSurface(theme.material(spec.material), RoundedCornerShape(22.dp))
            .padding(vertical = 8.dp),
        verticalArrangement = Arrangement.spacedBy(0.dp),
    ) {
        items.forEachIndexed { i, item ->
            Row(
                Modifier.fillMaxWidth().height(52.dp).graphicsLayer { alpha = anims[i].value.coerceIn(0f, 1f); translationX = (1f - anims[i].value) * 24.dp.toPx() }
                    .press(feedback = PressFeedback.Ripple) { onSelect(item) }.padding(horizontal = 18.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Icon(item.icon, null, Modifier.size(20.dp), tint = theme.colors.primary)
                Spacer(Modifier.width(14.dp))
                Text(item.label, style = Aura.typography.body, color = theme.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}
