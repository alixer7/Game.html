package com.aura.core.widgets

import androidx.compose.animation.core.Animatable
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.util.lerp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.theme.MotionCategory
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.system.content.MediaItem
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.absoluteValue

fun mimeIcon(mime: String?): ImageVector = when {
    mime == null -> AuraIcons.Document
    mime.startsWith("image/") -> AuraIcons.Image
    mime.startsWith("video/") -> AuraIcons.Video
    mime.startsWith("audio/") -> AuraIcons.Music
    mime == "application/vnd.android.package-archive" -> AuraIcons.Package
    mime.contains("zip") || mime.contains("rar") || mime.contains("7z") || mime.contains("tar") || mime.contains("gzip") -> AuraIcons.Archive
    else -> AuraIcons.Document
}

@Composable
fun mimeColor(mime: String?): Color {
    val c = Aura.colors
    return when {
        mime == null -> c.blue
        mime.startsWith("image/") -> c.violet
        mime.startsWith("video/") -> c.rose
        mime.startsWith("audio/") -> c.emerald
        mime.contains("zip") || mime.contains("rar") || mime.contains("7z") -> c.warm
        else -> c.cyan
    }
}

// ---------------------------------------------------------------------------------------------
// Recent files
// ---------------------------------------------------------------------------------------------

@Composable
fun RecentFilesWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val max = spec.int(WidgetOptions.MAX_ITEMS, 4).coerceIn(1, 12)
    val flow = remember(env, max) { env.recentFiles(max) }
    val data by flow.collectAsState(WidgetData.Loading)
    val context = LocalContext.current
    when (val d = data) {
        WidgetData.Loading -> Box(modifier.fillMaxSize())
        is WidgetData.NeedsCapability -> CapabilityPrompt(d.capability, R.string.files_access, ink, modifier, AuraIcons.Folder)
        is WidgetData.Unavailable -> WidgetMessage(AuraIcons.Folder, stringResource(R.string.widget_unavailable), ink, modifier)
        is WidgetData.Ready -> Column(modifier.fillMaxSize().padding(horizontal = 12.dp, vertical = 10.dp)) {
            WidgetHeader(AuraIcons.History, stringResource(R.string.files_title), ink, trailing = {
                Text(stringResource(R.string.widget_see_all), style = Aura.typography.caption, color = ink.accent,
                    modifier = Modifier.clip(RoundedCornerShape(50)).press { env.navigate(AuraDestination.Files, "recent") }.padding(horizontal = 8.dp, vertical = 4.dp))
            })
            if (d.value.isEmpty()) {
                Box(Modifier.fillMaxWidth().weight(1f), contentAlignment = Alignment.Center) { Text(stringResource(R.string.files_empty), style = Aura.typography.bodySmall, color = ink.muted) }
            } else {
                Spacer(Modifier.height(4.dp))
                LazyColumn(Modifier.fillMaxWidth().weight(1f)) {
                    items(d.value, key = { it.uri.toString() }) { item ->
                        Row(
                            Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).press { env.openFile(item) }.padding(vertical = 5.dp, horizontal = 4.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            FileThumb(item, 34.dp)
                            Spacer(Modifier.width(10.dp))
                            Column(Modifier.weight(1f)) {
                                Text(item.name, style = Aura.typography.label, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                Text(WidgetFormat.bytes(context, item.sizeBytes) + " · " + relativeTime(item.modifiedMs), style = Aura.typography.caption, color = ink.muted, maxLines = 1)
                            }
                        }
                    }
                }
            }
        }
    }
}

/** An image thumbnail for pictures and videos, otherwise a tinted type icon. */
@Composable
fun FileThumb(item: MediaItem, size: Dp, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val visual = item.mime?.let { it.startsWith("image/") || it.startsWith("video/") } == true
    val px = with(LocalDensity.current) { size.roundToPx() }
    val bmp by produceState<ImageBitmap?>(null, item.uri, px, visual) { value = if (visual) env?.thumbnail(item, px) else null }
    val color = mimeColor(item.mime)
    Box(modifier.size(size).clip(RoundedCornerShape(10.dp)).background(color.copy(alpha = 0.16f)), contentAlignment = Alignment.Center) {
        val b = bmp
        if (b != null) Image(b, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
        else Icon(mimeIcon(item.mime), null, Modifier.size(size * 0.52f), tint = color)
    }
}

// ---------------------------------------------------------------------------------------------
// Photos
// ---------------------------------------------------------------------------------------------

@Composable
fun PhotosWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val max = spec.int(WidgetOptions.MAX_ITEMS, 12).coerceIn(3, 30)
    val flow = remember(env, max) { env.recentPhotos(max) }
    val data by flow.collectAsState(WidgetData.Loading)
    when (val d = data) {
        WidgetData.Loading -> Box(modifier.fillMaxSize())
        is WidgetData.NeedsCapability -> CapabilityPrompt(d.capability, R.string.photos_access, ink, modifier, AuraIcons.Image)
        is WidgetData.Unavailable -> WidgetMessage(AuraIcons.Image, stringResource(R.string.widget_unavailable), ink, modifier)
        is WidgetData.Ready -> when {
            d.value.isEmpty() -> WidgetMessage(AuraIcons.Image, stringResource(R.string.photos_empty), ink, modifier)
            spec.variant == "carousel" -> PhotoCarousel(d.value, modifier)
            spec.variant == "stack" -> PhotoStack(d.value, modifier)
            else -> PhotoGrid(d.value, modifier)
        }
    }
}

@Composable
private fun Photo(item: MediaItem, modifier: Modifier, sizePx: Int) {
    val env = LocalWidgetEnvironment.current
    val bmp by produceState<ImageBitmap?>(null, item.uri, sizePx) { value = env?.thumbnail(item, sizePx) }
    Box(modifier.background(Aura.colors.outline.copy(alpha = 0.2f)).semantics { contentDescription = item.name }) {
        bmp?.let { Image(it, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) }
    }
}

/** Photos on a pager whose neighbours shrink and turn away; advances slowly while visible. */
@Composable
private fun PhotoCarousel(items: List<MediaItem>, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val pager = rememberPagerState { items.size }
    val motion = Aura.motion
    val px = with(LocalDensity.current) { 360.dp.roundToPx() }
    // Gentle auto-advance; it pauses while the user is touching the pager, and Compose suspends it
    // whenever the home screen is not visible (the frame clock stops).
    LaunchedEffect(items.size, motion.enabled(MotionCategory.Ambient)) {
        if (!motion.enabled(MotionCategory.Ambient) || items.size < 2) return@LaunchedEffect
        while (true) {
            delay(7_000)
            if (!pager.isScrollInProgress) pager.animateScrollToPage((pager.currentPage + 1) % items.size)
        }
    }
    HorizontalPager(
        pager, modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 36.dp, vertical = 12.dp),
        pageSpacing = 10.dp,
        key = { items[it].uri.toString() },
    ) { page ->
        Photo(
            items[page],
            Modifier.fillMaxSize()
                .graphicsLayer {
                    val offset = ((pager.currentPage - page) + pager.currentPageOffsetFraction).absoluteValue.coerceIn(0f, 1f)
                    val s = lerp(1f, 0.86f, offset)
                    scaleX = s; scaleY = s
                    alpha = lerp(1f, 0.6f, offset)
                    rotationY = ((pager.currentPage - page) + pager.currentPageOffsetFraction).coerceIn(-1f, 1f) * -12f
                    cameraDistance = 12f * density
                    shape = RoundedCornerShape(22.dp); clip = true
                }
                .press(feedback = PressFeedback.None) { env.openFile(items[page]) },
            px,
        )
    }
}

/** A loose stack of prints; tapping sends the top one to the back. */
@Composable
private fun PhotoStack(items: List<MediaItem>, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    var top by remember { mutableIntStateOf(0) }
    val scope = rememberCoroutineScope()
    val fling = remember { Animatable(0f) }
    val motion = Aura.motion
    val px = with(LocalDensity.current) { 300.dp.roundToPx() }
    Box(modifier.fillMaxSize().padding(18.dp), contentAlignment = Alignment.Center) {
        val n = minOf(4, items.size)
        for (k in (n - 1) downTo 0) {
            val idx = (top + k) % items.size
            val angle = listOf(0f, -6f, 5f, -3f)[k]
            Box(
                Modifier.fillMaxHeight().aspectRatio(0.8f, matchHeightConstraintsFirst = true)
                    .graphicsLayer {
                        rotationZ = angle + if (k == 0) fling.value * 18f else 0f
                        translationX = if (k == 0) fling.value * size.width * 0.9f else k * 4.dp.toPx()
                        alpha = if (k == 0) 1f - fling.value * 0.5f else 1f
                    }
                    .clip(RoundedCornerShape(14.dp))
                    .background(Color.White)
                    .border(1.dp, Aura.colors.outline.copy(alpha = 0.3f), RoundedCornerShape(14.dp))
                    .padding(6.dp)
                    .then(if (k == 0) Modifier.press(onLongClick = { env.openFile(items[idx]) }, feedback = PressFeedback.Tilt) {
                        scope.launch {
                            if (motion.enabled(MotionCategory.Cards)) fling.animateTo(1f, motion.spring(MotionCategory.Cards))
                            top = (top + 1) % items.size
                            fling.snapTo(0f)
                        }
                    } else Modifier),
            ) { Photo(items[idx], Modifier.fillMaxSize().clip(RoundedCornerShape(9.dp)), px) }
        }
    }
}

@Composable
private fun PhotoGrid(items: List<MediaItem>, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val px = with(LocalDensity.current) { 140.dp.roundToPx() }
    LazyVerticalGrid(GridCells.Adaptive(88.dp), modifier.fillMaxSize().padding(8.dp), horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        items(items, key = { it.uri.toString() }) { item ->
            Photo(item, Modifier.aspectRatio(1f).clip(RoundedCornerShape(12.dp)).press { env.openFile(item) }, px)
        }
    }
}
