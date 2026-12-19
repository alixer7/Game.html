package com.aura.core.widgets

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.composed
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.shape.toShape
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.scene.AppTileStyle
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.ShapeSpec
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.system.apps.AppCategory
import com.aura.core.system.apps.AppEntry
import kotlin.math.cos
import kotlin.math.sin

@Composable
fun categoryLabel(category: AppCategory): String = stringResource(
    when (category) {
        AppCategory.Communication -> R.string.category_communication
        AppCategory.Social -> R.string.category_social
        AppCategory.Media -> R.string.category_media
        AppCategory.Photos -> R.string.category_photos
        AppCategory.Games -> R.string.category_games
        AppCategory.Productivity -> R.string.category_productivity
        AppCategory.Tools -> R.string.category_tools
        AppCategory.Travel -> R.string.category_travel
        AppCategory.News -> R.string.category_news
        AppCategory.Shopping -> R.string.category_shopping
        AppCategory.Finance -> R.string.category_finance
        AppCategory.Health -> R.string.category_health
        AppCategory.Education -> R.string.category_education
        AppCategory.System -> R.string.category_system
        AppCategory.Other -> R.string.category_other
    },
)

fun categoryIcon(category: AppCategory): ImageVector = when (category) {
    AppCategory.Communication -> AuraIcons.Message
    AppCategory.Social -> AuraIcons.People
    AppCategory.Media -> AuraIcons.Music
    AppCategory.Photos -> AuraIcons.Camera
    AppCategory.Games -> AuraIcons.Spark
    AppCategory.Productivity -> AuraIcons.Briefcase
    AppCategory.Tools -> AuraIcons.Tune
    AppCategory.Travel -> AuraIcons.Globe
    AppCategory.News -> AuraIcons.Document
    AppCategory.Shopping -> AuraIcons.Package
    AppCategory.Finance -> AuraIcons.Shield
    AppCategory.Health -> AuraIcons.Heart
    AppCategory.Education -> AuraIcons.Library
    AppCategory.System -> AuraIcons.Settings
    AppCategory.Other -> AuraIcons.Apps
}

@Composable
fun categoryColor(category: AppCategory): Color {
    val c = Aura.colors
    return when (category) {
        AppCategory.Communication, AppCategory.Travel -> c.cyan
        AppCategory.Social, AppCategory.Shopping -> c.rose
        AppCategory.Media, AppCategory.Games -> c.violet
        AppCategory.Photos, AppCategory.Education -> c.blue
        AppCategory.Productivity, AppCategory.Finance -> c.emerald
        AppCategory.Health -> c.warm
        else -> c.primary
    }
}

fun parseCategory(value: String?): AppCategory? = value?.let { v -> AppCategory.entries.firstOrNull { it.name.equals(v, ignoreCase = true) } }

/**
 * Makes an element launch [entry] on tap (with its on-screen bounds, so the app opens from it) and
 * show the app's actions on long press.
 */
fun Modifier.launchesApp(entry: AppEntry, feedback: PressFeedback = PressFeedback.Scale, onLongPress: (() -> Unit)? = null): Modifier = composed {
    val env = LocalWidgetEnvironment.current
    val bounds = remember { arrayOfNulls<Rect>(1) }
    val label = env?.appLabel(entry) ?: entry.label
    this.onGloballyPositioned { bounds[0] = it.boundsInWindow() }
        .semantics(mergeDescendants = true) { contentDescription = label }
        .press(onLongClick = onLongPress ?: { env?.showAppActions(entry); Unit }, feedback = feedback) {
            env?.launch(entry, bounds[0]?.let { android.graphics.Rect(it.left.toInt(), it.top.toInt(), it.right.toInt(), it.bottom.toInt()) })
        }
}

// ---------------------------------------------------------------------------------------------
// App category
// ---------------------------------------------------------------------------------------------

@Composable
fun AppCategoryWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val category = parseCategory(spec.option(WidgetOptions.CATEGORY)) ?: AppCategory.Social
    val all by env.apps.collectAsState()
    val max = spec.int(WidgetOptions.MAX_ITEMS, 6).coerceIn(1, 12)
    val apps = remember(all, category) { all.filter { it.mainProfile && env.category(it) == category }.sortedBy { env.appLabel(it).lowercase() } }
    val color = categoryColor(category)
    val title = categoryLabel(category)
    val openCategory = { env.navigate(AuraDestination.Library, "category:" + category.name.lowercase()) }
    if (apps.isEmpty()) return WidgetMessage(categoryIcon(category), stringResource(R.string.category_empty), ink, modifier, title to openCategory)
    if (spec.variant == "orbs") {
        val time = LocalAmbientTime.current
        BoxWithConstraints(modifier.fillMaxSize().padding(6.dp), contentAlignment = Alignment.Center) {
            val shown = apps.take(minOf(max, 6))
            val side = minOf(maxWidth, maxHeight)
            val orb = side * 0.27f
            val radius = (side - orb) / 2f
            Canvas(Modifier.fillMaxSize()) {
                drawCircle(color.copy(alpha = 0.16f), radius.toPx(), style = Stroke(1.dp.toPx()))
                drawCircle(Brush.radialGradient(listOf(color.copy(alpha = 0.32f), Color.Transparent), radius = side.toPx() * 0.3f), side.toPx() * 0.3f)
            }
            Column(
                Modifier.size(side * 0.42f).clip(CircleShape).press(onClick = openCategory),
                horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
            ) {
                Icon(categoryIcon(category), null, Modifier.size(18.dp), tint = color)
                Text(title, style = Aura.typography.caption, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center)
            }
            shown.forEachIndexed { i, app ->
                Box(
                    Modifier.size(orb)
                        .graphicsLayer {
                            val a = (i.toFloat() / shown.size) * 2f * Math.PI.toFloat() - Math.PI.toFloat() / 2 + time.value * 0.03f
                            translationX = cos(a) * radius.toPx()
                            translationY = sin(a) * radius.toPx()
                        }
                        .drawBehind { drawCircle(Brush.radialGradient(listOf(color.copy(alpha = 0.35f), Color.Transparent)), size.minDimension * 0.62f) }
                        .clip(CircleShape)
                        .launchesApp(app),
                    contentAlignment = Alignment.Center,
                ) { AppIcon(app, orb * 0.86f) }
            }
        }
    } else {
        Column(modifier.fillMaxSize().padding(12.dp)) {
            WidgetHeader(categoryIcon(category), title, ink, Modifier.press(onClick = openCategory))
            Spacer(Modifier.height(8.dp))
            BoxWithConstraints(Modifier.fillMaxWidth().weight(1f)) {
                val cols = 3
                val rows = ((apps.size.coerceAtMost(max) + cols - 1) / cols).coerceAtLeast(1)
                val cell = minOf(maxWidth / cols, maxHeight / rows)
                Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.SpaceEvenly) {
                    apps.take(max).chunked(cols).forEach { row ->
                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                            row.forEach { app -> Box(Modifier.size(cell).clip(RoundedCornerShape(14.dp)).launchesApp(app), contentAlignment = Alignment.Center) { AppIcon(app, cell * 0.72f) } }
                            repeat(cols - row.size) { Spacer(Modifier.size(cell)) }
                        }
                    }
                }
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Dock
// ---------------------------------------------------------------------------------------------

@Composable
fun AppDockWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val dock by env.dockApps.collectAsState()
    val apps = dock.take(spec.int(WidgetOptions.MAX_ITEMS, 5).coerceIn(1, 8))
    if (apps.isEmpty()) return WidgetMessage(AuraIcons.Apps, stringResource(R.string.dock_empty), ink, modifier, stringResource(R.string.widget_open) to { env.navigate(AuraDestination.Library) })
    val time = LocalAmbientTime.current
    BoxWithConstraints(modifier.fillMaxSize().padding(horizontal = 10.dp, vertical = 6.dp)) {
        val cell = minOf(maxWidth / apps.size, maxHeight)
        val icon = (cell * 0.66f).coerceAtMost(60.dp)
        if (spec.variant == "glow") {
            Canvas(Modifier.fillMaxSize()) {
                // A light rail with a slowly travelling highlight under the icons.
                val y = size.height * 0.86f
                drawLine(Brush.horizontalGradient(listOf(Color.Transparent, ink.accent.copy(alpha = 0.55f), Color.Transparent)), Offset(0f, y), Offset(size.width, y), 1.5.dp.toPx())
                val x = (0.5f + 0.5f * sin(time.value * 0.4f)) * size.width
                drawCircle(Brush.radialGradient(listOf(ink.accent.copy(alpha = 0.45f), Color.Transparent), center = Offset(x, y), radius = 40.dp.toPx()), 40.dp.toPx(), Offset(x, y))
            }
        }
        Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.SpaceEvenly, verticalAlignment = Alignment.CenterVertically) {
            apps.forEachIndexed { i, app ->
                when (spec.variant) {
                    "pebbles" -> {
                        // Each pebble a slightly different organic shape and tilt.
                        val shape = remember(i) { ShapeSpec.Blob(seed = 11 + i * 7, lobes = 5 + i % 3, wobble = 0.09f).toShape() }
                        Box(
                            Modifier.size(icon * 1.36f, icon * 1.18f).graphicsLayer { rotationZ = listOf(-6f, 4f, -2f, 6f, -4f, 3f, -5f, 2f)[i % 8] }
                                .clip(shape).background(Aura.colors.surface.copy(alpha = 0.55f)).launchesApp(app, PressFeedback.Tilt),
                            contentAlignment = Alignment.Center,
                        ) { AppIcon(app, icon * 0.86f, Modifier.graphicsLayer { rotationZ = -listOf(-6f, 4f, -2f, 6f, -4f, 3f, -5f, 2f)[i % 8] }) }
                    }
                    "glow" -> Box(
                        Modifier.size(cell).drawBehind {
                            drawCircle(Brush.radialGradient(listOf(ink.accent.copy(alpha = 0.22f), Color.Transparent)), size.minDimension * 0.5f)
                        }.clip(CircleShape).launchesApp(app, PressFeedback.Glow),
                        contentAlignment = Alignment.Center,
                    ) { AppIcon(app, icon) }
                    else -> Box(Modifier.size(cell).clip(RoundedCornerShape(16.dp)).launchesApp(app), contentAlignment = Alignment.Center) { AppIcon(app, icon) }
                }
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Search
// ---------------------------------------------------------------------------------------------

@Composable
fun SearchWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    Row(
        modifier.fillMaxSize().clip(RoundedCornerShape(50)).press { env.navigate(AuraDestination.Search) }.padding(start = 18.dp, end = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(AuraIcons.Search, null, Modifier.size(20.dp), tint = ink.accent)
        Spacer(Modifier.width(10.dp))
        Text(stringResource(R.string.search_hint), style = Aura.typography.body, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        Box(Modifier.size(40.dp).clip(CircleShape).press { env.openLuma() }, contentAlignment = Alignment.Center) {
            Icon(AuraIcons.Luma, stringResource(R.string.luma_ask), Modifier.size(22.dp), tint = ink.accent)
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Single app tiles placed directly on a page
// ---------------------------------------------------------------------------------------------

@Composable
fun AppTile(layer: LayerSpec, content: LayerContent.App, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer)
    val all by env.apps.collectAsState()
    val entry = remember(all, content.packageName, content.activity) {
        all.firstOrNull { it.packageName == content.packageName && (content.activity == null || it.activity == content.activity) && it.mainProfile }
            ?: all.firstOrNull { it.packageName == content.packageName }
    }
    val tileLongPress = LocalAppTileLongPress.current?.let { f -> { f(layer) } }
    val label = content.label?.takeIf { it.isNotBlank() } ?: entry?.let(env::appLabel) ?: content.packageName.substringAfterLast('.')
    if (entry == null) {
        // The app was uninstalled or is not visible: keep the slot, clearly marked, until the user edits the page.
        Box(modifier.fillMaxSize().graphicsLayer { alpha = 0.5f }, contentAlignment = Alignment.Center) {
            Text(label, style = Aura.typography.caption, color = ink.muted, maxLines = 2, textAlign = TextAlign.Center)
        }
        return
    }
    BoxWithConstraints(modifier.fillMaxSize()) {
        val side = minOf(maxWidth, maxHeight)
        val tileHeight = maxHeight
        when (content.style) {
            AppTileStyle.Orb -> Column(Modifier.fillMaxSize().launchesApp(entry, PressFeedback.Glow, tileLongPress), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                val showLabel = tileHeight > 72.dp
                val iconSize = if (showLabel) minOf(side * 0.7f, tileHeight - 22.dp) else side * 0.8f
                Box(Modifier.size(iconSize).drawBehind {
                    drawCircle(Brush.radialGradient(listOf(ink.accent.copy(alpha = 0.3f), Color.Transparent)), size.minDimension * 0.62f)
                }, contentAlignment = Alignment.Center) { AppIcon(entry, iconSize * 0.84f) }
                if (showLabel) Text(label, style = Aura.typography.caption, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            AppTileStyle.Card -> Column(Modifier.fillMaxSize().launchesApp(entry, PressFeedback.Tilt, tileLongPress).padding(12.dp), verticalArrangement = Arrangement.SpaceBetween) {
                AppIcon(entry, minOf(side * 0.42f, 52.dp))
                Text(label, style = Aura.typography.title, color = ink.primary, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
            AppTileStyle.Pill -> Row(Modifier.fillMaxSize().launchesApp(entry, PressFeedback.Scale, tileLongPress).padding(horizontal = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                AppIcon(entry, minOf(tileHeight * 0.7f, 40.dp))
                Spacer(Modifier.width(10.dp))
                Text(label, style = Aura.typography.label, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            AppTileStyle.Glyph -> Box(Modifier.fillMaxSize().launchesApp(entry, PressFeedback.Ripple, tileLongPress), contentAlignment = Alignment.Center) {
                val size = (side.value * 0.5f).coerceIn(14f, 120f)
                Text(firstLetters(label).take(1), style = Aura.typography.display.copy(fontSize = size.sp), color = ink.accent)
            }
        }
    }
}
