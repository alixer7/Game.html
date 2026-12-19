package com.aura.feature.library

import android.util.LruCache
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.asAndroidBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.CardArtStyle
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.widgets.AppIcon
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.WidgetFormat
import com.aura.core.widgets.categoryColor
import com.aura.core.widgets.categoryIcon
import com.aura.core.widgets.categoryLabel
import com.aura.core.widgets.press
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlin.math.abs

private val paletteCache = LruCache<String, IntArray>(512)

/** The two strongest colours of an app's icon (cached), used to paint its card artwork. */
@Composable
internal fun rememberIconColors(app: LibraryApp): Pair<Color, Color>? {
    val env = LocalWidgetEnvironment.current
    val cached = remember(app.key) { paletteCache.get(app.key)?.let { Color(it[0]) to Color(it[1]) } }
    val colors by produceState(cached, app.key) {
        if (value != null) return@produceState
        val bmp = env?.appIcon(app.entry, 64) ?: return@produceState
        val c = withContext(Dispatchers.Default) { dominantColors(bmp) }
        paletteCache.put(app.key, intArrayOf(c.first.toArgb(), c.second.toArgb()))
        value = c
    }
    return colors
}

/**
 * Picks the two most prominent saturated hues of [bmp] (12 hue buckets weighted by saturation and
 * value). Grey icons get a neutral pair; single-hue icons get a shifted companion.
 */
internal fun dominantColors(bmp: ImageBitmap): Pair<Color, Color> {
    val w = bmp.width; val h = bmp.height
    if (w <= 0 || h <= 0) return NEUTRAL
    val px = IntArray(w * h)
    bmp.readPixels(px)
    val weight = FloatArray(12); val rs = FloatArray(12); val gs = FloatArray(12); val bs = FloatArray(12)
    val hsv = FloatArray(3)
    for (c in px) {
        if ((c ushr 24) < 128) continue
        val r = (c shr 16) and 0xFF; val g = (c shr 8) and 0xFF; val b = c and 0xFF
        android.graphics.Color.RGBToHSV(r, g, b, hsv)
        if (hsv[1] < 0.22f || hsv[2] < 0.18f) continue
        val k = (hsv[0] / 30f).toInt().coerceIn(0, 11)
        val wt = hsv[1] * hsv[2]
        weight[k] += wt; rs[k] += r * wt; gs[k] += g * wt; bs[k] += b * wt
    }
    val order = (0 until 12).sortedByDescending { weight[it] }
    val first = order[0]
    if (weight[first] <= 0f) return NEUTRAL
    fun avg(k: Int) = Color(rs[k] / weight[k] / 255f, gs[k] / weight[k] / 255f, bs[k] / weight[k] / 255f)
    val c1 = avg(first)
    // A second hue that is not a neighbour of the first, if it carries real weight.
    val second = order.drop(1).firstOrNull { k -> weight[k] > weight[first] * 0.12f && minOf(abs(k - first), 12 - abs(k - first)) >= 2 }
    val c2 = second?.let(::avg) ?: run {
        android.graphics.Color.colorToHSV(c1.toArgb(), hsv)
        hsv[0] = (hsv[0] + 38f) % 360f
        hsv[2] = (hsv[2] * 0.8f).coerceIn(0.2f, 1f)
        Color(android.graphics.Color.HSVToColor(hsv))
    }
    return c1 to c2
}

private val NEUTRAL = Color(0xFF8A8F98) to Color(0xFF5A5F68)

/** Weekly usage as "2 h 10 min this week", or null when unknown or zero. */
@Composable
internal fun usageText(app: LibraryApp): String? {
    val ms = app.usage?.foregroundMs ?: return null
    if (ms < 60_000L) return null
    return stringResource(R.string.library_usage_week, WidgetFormat.duration((ms / 60_000L).toInt()))
}

/** Opens the app from its card, passing the card's bounds so the launch animates out of it. */
@Composable
internal fun Modifier.launches(app: LibraryApp, feedback: PressFeedback, onLongPress: () -> Unit): Modifier {
    val env = LocalWidgetEnvironment.current
    val bounds = remember { arrayOfNulls<androidx.compose.ui.geometry.Rect>(1) }
    return this.onGloballyPositioned { bounds[0] = it.boundsInWindow() }
        .semantics(mergeDescendants = true) { contentDescription = app.label }
        .press(onLongClick = onLongPress, feedback = feedback, enabled = !app.entry.suspended) {
            env?.launch(app.entry, bounds[0]?.let { android.graphics.Rect(it.left.toInt(), it.top.toInt(), it.right.toInt(), it.bottom.toInt()) })
        }
}

/** A large app card in the chosen art style. */
@Composable
internal fun AppCard(app: LibraryApp, style: CardArtStyle, showUsage: Boolean, modifier: Modifier = Modifier, onLongPress: () -> Unit) {
    val theme = Aura.theme
    val c = theme.colors
    val shape: Shape = theme.cardShape
    val colors = rememberIconColors(app)
    val (c1, c2) = colors ?: (categoryColor(app.category) to c.secondary)
    val usage = if (showUsage) usageText(app) else null
    val dim = if (app.entry.suspended) 0.45f else 1f
    when (style) {
        CardArtStyle.Artwork -> Box(
            modifier.clip(shape)
                .drawBehind {
                    drawRect(Brush.linearGradient(listOf(c1.copy(alpha = if (c.isDark) 0.55f else 0.42f), c2.copy(alpha = if (c.isDark) 0.35f else 0.22f)), Offset.Zero, Offset(size.width, size.height)))
                    drawRect(Brush.verticalGradient(listOf(Color.Transparent, c.surface.copy(alpha = if (c.isDark) 0.65f else 0.55f))))
                }
                .auraSurface(theme.material(MaterialRoles.CARD).let { it.copy(opacity = it.opacity * 0.35f) }, shape)
                .launches(app, PressFeedback.Tilt, onLongPress)
                .alpha(dim),
        ) {
            BlurredIcon(app, 210.dp, Modifier.align(Alignment.TopEnd).offset(x = 80.dp, y = (-84).dp))
            CardBody(app, usage, iconSize = 52.dp)
        }
        CardArtStyle.Poster -> Box(
            modifier.clip(shape)
                .drawBehind {
                    drawRect(Brush.radialGradient(listOf(c1, c2, c2.copy(alpha = 0.9f)), center = Offset(size.width * 0.5f, size.height * 0.35f), radius = size.maxDimension * 0.9f))
                }
                .launches(app, PressFeedback.Tilt, onLongPress)
                .alpha(dim),
        ) {
            Box(Modifier.align(Alignment.Center).offset(y = (-14).dp)) { AppIcon(app.entry, 64.dp) }
            Column(
                Modifier.align(Alignment.BottomStart).fillMaxWidth()
                    .background(Brush.verticalGradient(listOf(Color.Transparent, Color.Black.copy(alpha = 0.45f))))
                    .padding(horizontal = 14.dp, vertical = 10.dp),
            ) {
                Text(app.label, style = Aura.typography.title, color = Color.White, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (usage != null) Text(usage, style = Aura.typography.caption, color = Color.White.copy(alpha = 0.8f), maxLines = 1)
            }
        }
        CardArtStyle.Glass -> Box(modifier.auraSurface(theme.material(MaterialRoles.CARD), shape).launches(app, PressFeedback.Glow, onLongPress).alpha(dim)) {
            Box(Modifier.align(Alignment.TopEnd).padding(14.dp).size(46.dp).background(Brush.radialGradient(listOf(c1.copy(alpha = 0.45f), Color.Transparent)), CircleShape))
            CardBody(app, usage, iconSize = 48.dp)
        }
        CardArtStyle.Minimal -> Box(
            modifier.clip(shape)
                .background(c.surface.copy(alpha = if (c.isDark) 0.4f else 0.7f))
                .border(1.dp, c.outline.copy(alpha = 0.45f), shape)
                .launches(app, PressFeedback.Scale, onLongPress)
                .alpha(dim),
        ) {
            CardBody(app, usage, iconSize = 48.dp)
        }
    }
}

@Composable
private fun CardBody(app: LibraryApp, usage: String?, iconSize: Dp) {
    val c = Aura.colors
    Column(Modifier.fillMaxSize().padding(14.dp), verticalArrangement = Arrangement.SpaceBetween) {
        Row(verticalAlignment = Alignment.Top) {
            AppIcon(app.entry, iconSize)
            Spacer(Modifier.weight(1f))
            if (app.favorite) Icon(AuraIcons.StarFilled, null, Modifier.size(16.dp), tint = c.warm)
            if (!app.entry.mainProfile) Icon(AuraIcons.Briefcase, null, Modifier.padding(start = 4.dp).size(16.dp), tint = c.onSurfaceMuted)
        }
        Column {
            Text(app.label, style = Aura.typography.title, color = c.onSurface, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Spacer(Modifier.height(2.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(categoryIcon(app.category), null, Modifier.size(13.dp), tint = categoryColor(app.category))
                Spacer(Modifier.width(4.dp))
                Text(usage ?: categoryLabel(app.category), style = Aura.typography.caption, color = c.onSurfaceMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

private val diffusedIcons = LruCache<String, ImageBitmap>(256)

/**
 * The icon enlarged and diffused into light behind artwork cards. Rather than a per-card blur
 * pass, the icon is shrunk to a few pixels once and drawn back up with bilinear filtering: the
 * same soft glow on every device and quality profile, for the cost of one tiny texture.
 */
@Composable
private fun BlurredIcon(app: LibraryApp, size: Dp, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current
    val bmp by produceState(diffusedIcons.get(app.key), app.key) {
        if (value == null) {
            value = env?.appIcon(app.entry, 48)?.let { icon -> withContext(Dispatchers.Default) { diffuse(icon) } }?.also { diffusedIcons.put(app.key, it) }
        }
    }
    bmp?.let {
        Image(
            it, null, modifier.size(size), contentScale = ContentScale.FillBounds,
            alpha = if (Aura.colors.isDark) 0.7f else 0.5f, filterQuality = FilterQuality.High,
        )
    }
}

/**
 * The icon at 24 px inside a transparent margin, blurred three times with a box filter (close to
 * a Gaussian) in premultiplied colour so the edges fade to clear instead of grey. Enlarged with
 * bilinear filtering it reads as the icon's own light.
 */
internal fun diffuse(icon: ImageBitmap): ImageBitmap {
    val inner = 24
    val pad = 8
    val n = inner + pad * 2
    val out = android.graphics.Bitmap.createBitmap(n, n, android.graphics.Bitmap.Config.ARGB_8888)
    android.graphics.Canvas(out).drawBitmap(
        icon.asAndroidBitmap(), null, android.graphics.Rect(pad, pad, pad + inner, pad + inner),
        android.graphics.Paint(android.graphics.Paint.FILTER_BITMAP_FLAG),
    )
    val px = IntArray(n * n)
    out.getPixels(px, 0, n, 0, 0, n, n)
    val ch = Array(4) { FloatArray(n * n) }
    for (i in px.indices) {
        val c = px[i]
        val al = (c ushr 24) / 255f
        ch[0][i] = al
        ch[1][i] = ((c shr 16) and 0xFF) * al
        ch[2][i] = ((c shr 8) and 0xFF) * al
        ch[3][i] = (c and 0xFF) * al
    }
    val tmp = FloatArray(n * n)
    for (channel in ch) repeat(3) { boxBlur(channel, tmp, n, radius = 4) }
    for (i in px.indices) {
        val al = ch[0][i]
        px[i] = if (al < 0.004f) 0 else {
            fun c(v: Float) = (v / al).toInt().coerceIn(0, 255)
            ((al * 255f).toInt().coerceIn(0, 255) shl 24) or (c(ch[1][i]) shl 16) or (c(ch[2][i]) shl 8) or c(ch[3][i])
        }
    }
    out.setPixels(px, 0, n, 0, 0, n, n)
    return out.asImageBitmap()
}

/** One horizontal and one vertical box-filter pass over a square [n]×[n] channel; outside is clear. */
private fun boxBlur(data: FloatArray, tmp: FloatArray, n: Int, radius: Int) {
    val norm = 1f / (2 * radius + 1)
    for (y in 0 until n) {
        var sum = 0f
        for (x in -radius..radius) if (x in 0 until n) sum += data[y * n + x]
        for (x in 0 until n) {
            tmp[y * n + x] = sum * norm
            val add = x + radius + 1
            val drop = x - radius
            if (add < n) sum += data[y * n + add]
            if (drop >= 0) sum -= data[y * n + drop]
        }
    }
    for (x in 0 until n) {
        var sum = 0f
        for (y in -radius..radius) if (y in 0 until n) sum += tmp[y * n + x]
        for (y in 0 until n) {
            data[y * n + x] = sum * norm
            val add = y + radius + 1
            val drop = y - radius
            if (add < n) sum += tmp[add * n + x]
            if (drop >= 0) sum -= tmp[drop * n + x]
        }
    }
}

/** A medium card for category carousels. */
@Composable
internal fun AppTileCard(app: LibraryApp, modifier: Modifier = Modifier, onLongPress: () -> Unit) {
    val theme = Aura.theme
    val colors = rememberIconColors(app)
    val glow = colors?.first ?: categoryColor(app.category)
    Column(
        modifier.auraSurface(theme.material(MaterialRoles.CARD), RoundedCornerShape(22.dp)).launches(app, PressFeedback.Scale, onLongPress).padding(12.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(Modifier.size(60.dp).drawBehind { drawCircle(Brush.radialGradient(listOf(glow.copy(alpha = 0.4f), Color.Transparent)), size.minDimension * 0.7f) }, contentAlignment = Alignment.Center) {
            AppIcon(app.entry, 48.dp)
        }
        Spacer(Modifier.height(8.dp))
        Text(app.label, style = Aura.typography.label, color = theme.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** A round app orb with its name: favourites, spaces and the compact grid. */
@Composable
internal fun AppOrb(app: LibraryApp, size: Dp = 52.dp, modifier: Modifier = Modifier, onLongPress: () -> Unit) {
    Column(modifier.launches(app, PressFeedback.Glow, onLongPress).padding(vertical = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        AppIcon(app.entry, size, Modifier.alpha(if (app.entry.suspended) 0.45f else 1f))
        Spacer(Modifier.height(4.dp))
        Text(app.label, style = Aura.typography.caption, color = Aura.colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.width(size + 24.dp), textAlign = androidx.compose.ui.text.style.TextAlign.Center)
    }
}
