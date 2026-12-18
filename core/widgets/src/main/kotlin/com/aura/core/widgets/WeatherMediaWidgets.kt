package com.aura.core.widgets

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.system.capability.Capability
import com.aura.core.system.weather.WeatherCondition
import com.aura.core.system.weather.WeatherReport
import kotlinx.coroutines.flow.flowOf
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.sin

// ---------------------------------------------------------------------------------------------
// Weather
// ---------------------------------------------------------------------------------------------

@Composable
fun conditionLabel(c: WeatherCondition): String = stringResource(
    when (c) {
        WeatherCondition.Clear -> R.string.weather_clear
        WeatherCondition.PartlyCloudy -> R.string.weather_partly_cloudy
        WeatherCondition.Cloudy -> R.string.weather_cloudy
        WeatherCondition.Fog -> R.string.weather_fog
        WeatherCondition.Drizzle -> R.string.weather_drizzle
        WeatherCondition.Rain -> R.string.weather_rain
        WeatherCondition.Snow -> R.string.weather_snow
        WeatherCondition.Thunder -> R.string.weather_thunder
    },
)

fun conditionIcon(c: WeatherCondition, day: Boolean) = when (c) {
    WeatherCondition.Clear -> if (day) AuraIcons.Sun else AuraIcons.Moon
    WeatherCondition.PartlyCloudy, WeatherCondition.Cloudy -> AuraIcons.Cloud
    WeatherCondition.Fog -> AuraIcons.Fog
    WeatherCondition.Drizzle, WeatherCondition.Rain -> AuraIcons.Rain
    WeatherCondition.Snow -> AuraIcons.Snow
    WeatherCondition.Thunder -> AuraIcons.Storm
}

@Composable
fun WeatherWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val data by remember(env) { env?.weather() ?: flowOf(WidgetData.Loading) }.collectAsState(WidgetData.Loading)
    val metric = env?.weatherMetric ?: true
    Box(modifier.fillMaxSize()) {
        when (val d = data) {
            is WidgetData.Ready -> when (spec.variant) {
                "chip" -> WeatherChip(d.value, metric, ink)
                "pebble" -> WeatherPebble(d.value, metric, ink)
                else -> WeatherScene(d.value, metric, ink, animated = spec.variant == "animated" || spec.variant == "soft")
            }
            is WidgetData.NeedsCapability -> CapabilityPrompt(d.capability, R.string.weather_no_location, ink, icon = AuraIcons.Cloud)
            is WidgetData.Unavailable -> {
                val (text, action) = when (d.reason) {
                    "weather_setup" -> stringResource(R.string.weather_setup) to (stringResource(R.string.widget_set_up) to { env?.navigate(com.aura.core.model.action.AuraDestination.Weather); Unit })
                    "no_location" -> stringResource(R.string.weather_no_location) to (stringResource(R.string.widget_set_up) to { env?.navigate(com.aura.core.model.action.AuraDestination.Weather); Unit })
                    else -> stringResource(R.string.weather_error) to null
                }
                WidgetMessage(AuraIcons.Cloud, text, ink, action = action)
            }
            WidgetData.Loading -> Unit
        }
    }
}

@Composable
private fun WeatherScene(r: WeatherReport, metric: Boolean, ink: WidgetInk, animated: Boolean) {
    val label = conditionLabel(r.condition)
    val temp = WidgetFormat.temperature(r.temperatureC, metric)
    Box(Modifier.fillMaxSize().semantics { contentDescription = "$temp, $label" }) {
        WeatherArt(r.condition, r.isDay, animated, Modifier.fillMaxSize())
        Column(Modifier.fillMaxSize().padding(14.dp), verticalArrangement = Arrangement.SpaceBetween) {
            Text(r.place ?: "", style = Aura.typography.label, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Column {
                Text(temp, style = Aura.typography.display.copy(fontSize = 40.sp), color = ink.primary)
                Text(label, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 1)
                r.days.firstOrNull()?.let { d ->
                    Text("↑ ${WidgetFormat.temperature(d.maxC, metric)}  ↓ ${WidgetFormat.temperature(d.minC, metric)}", style = Aura.typography.caption, color = ink.muted)
                }
            }
        }
    }
}

@Composable
private fun WeatherPebble(r: WeatherReport, metric: Boolean, ink: WidgetInk) {
    Column(Modifier.fillMaxSize().padding(10.dp), verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally) {
        Icon(conditionIcon(r.condition, r.isDay), conditionLabel(r.condition), Modifier.size(34.dp), tint = ink.accent)
        Text(WidgetFormat.temperature(r.temperatureC, metric), style = Aura.typography.headline, color = ink.primary)
        Text(conditionLabel(r.condition), style = Aura.typography.caption, color = ink.muted, maxLines = 1)
    }
}

@Composable
private fun WeatherChip(r: WeatherReport, metric: Boolean, ink: WidgetInk) {
    Row(Modifier.fillMaxSize().padding(horizontal = 16.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(conditionIcon(r.condition, r.isDay), null, Modifier.size(28.dp), tint = ink.accent)
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text(WidgetFormat.temperature(r.temperatureC, metric), style = Aura.typography.title, color = ink.primary, maxLines = 1)
            Text(listOfNotNull(conditionLabel(r.condition), r.place).joinToString(" · "), style = Aura.typography.caption, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

/**
 * Procedural weather illustration: sun rays or moon and stars, drifting clouds, rain, snow, fog
 * bands and lightning. Motion comes from the ambient clock inside the draw block.
 */
@Composable
fun WeatherArt(condition: WeatherCondition, day: Boolean, animated: Boolean, modifier: Modifier = Modifier) {
    val time = LocalAmbientTime.current
    val c = Aura.colors
    Canvas(modifier) {
        val t = if (animated) time.value else 0f
        val w = size.width
        val h = size.height
        val sunC = Offset(w * 0.78f, h * 0.26f)
        val sunR = minOf(w, h) * 0.13f
        when (condition) {
            WeatherCondition.Clear, WeatherCondition.PartlyCloudy -> if (day) sun(sunC, sunR, t, c.warm) else moon(sunC, sunR, t, c.onBackground)
            else -> Unit
        }
        if (condition == WeatherCondition.PartlyCloudy) cloud(Offset(w * (0.56f + 0.03f * sin(t * 0.2f)), h * 0.36f), sunR * 1.25f, Color.White.copy(alpha = 0.85f))
        if (condition in setOf(WeatherCondition.Cloudy, WeatherCondition.Rain, WeatherCondition.Drizzle, WeatherCondition.Snow, WeatherCondition.Thunder, WeatherCondition.Fog)) {
            val grey = if (condition == WeatherCondition.Thunder) Color(0xFF8A90A8) else Color(0xFFDDE3F0)
            cloud(Offset(w * (0.62f + 0.04f * sin(t * 0.15f)), h * 0.27f), sunR * 1.35f, grey.copy(alpha = 0.92f))
            cloud(Offset(w * (0.82f + 0.03f * sin(t * 0.21f + 1f)), h * 0.34f), sunR * 1.05f, grey.copy(alpha = 0.7f))
        }
        when (condition) {
            WeatherCondition.Rain, WeatherCondition.Drizzle, WeatherCondition.Thunder -> rain(t, if (condition == WeatherCondition.Drizzle) 14 else 26, c.cyan)
            WeatherCondition.Snow -> snow(t, 22)
            WeatherCondition.Fog -> fog(t, c.onBackground)
            else -> Unit
        }
        if (condition == WeatherCondition.Thunder) {
            val flash = ((t % 5f) / 5f).let { if (it < 0.04f) 1f - it / 0.04f else 0f }
            if (flash > 0f) drawRect(Color.White.copy(alpha = 0.25f * flash))
            bolt(Offset(w * 0.7f, h * 0.38f), sunR, c.warm.copy(alpha = 0.6f + 0.4f * flash))
        }
    }
}

private fun DrawScope.sun(center: Offset, r: Float, t: Float, color: Color) {
    drawCircle(Brush.radialGradient(listOf(color.copy(alpha = 0.45f), color.copy(alpha = 0f)), center, r * 3.2f), r * 3.2f, center)
    rotate(t * 8f, center) {
        for (i in 0 until 10) {
            val a = (i / 10f) * 2 * PI.toFloat()
            val len = r * (1.55f + 0.12f * sin(t * 1.3f + i))
            drawLine(color.copy(alpha = 0.6f), Offset(center.x + kotlin.math.cos(a) * r * 1.25f, center.y + sin(a) * r * 1.25f), Offset(center.x + kotlin.math.cos(a) * len, center.y + sin(a) * len), r * 0.12f, StrokeCap.Round)
        }
    }
    drawCircle(Brush.radialGradient(listOf(Color.White, color), center, r), r, center)
}

private fun DrawScope.moon(center: Offset, r: Float, t: Float, color: Color) {
    for (i in 0 until 14) {
        val x = (i * 0.137f + 0.05f) % 1f * size.width
        val y = (i * 0.291f + 0.08f) % 0.6f * size.height
        val tw = 0.35f + 0.35f * (0.5f + 0.5f * sin(t * (0.8f + i % 3) + i))
        drawCircle(color.copy(alpha = tw), 1.2f + (i % 3) * 0.5f, Offset(x, y))
    }
    drawCircle(Brush.radialGradient(listOf(color.copy(alpha = 0.25f), Color.Transparent), center, r * 2.6f), r * 2.6f, center)
    val p = Path().apply {
        addOval(androidx.compose.ui.geometry.Rect(center.x - r, center.y - r, center.x + r, center.y + r))
    }
    val bite = Path().apply { addOval(androidx.compose.ui.geometry.Rect(center.x - r * 0.45f, center.y - r * 1.15f, center.x + r * 1.55f, center.y + r * 0.85f)) }
    val crescent = Path().apply { op(p, bite, androidx.compose.ui.graphics.PathOperation.Difference) }
    drawPath(crescent, Color(0xFFF4F1E6))
}

private fun DrawScope.cloud(center: Offset, r: Float, color: Color) {
    val shadow = color.copy(alpha = color.alpha * 0.25f)
    drawOval(shadow, Offset(center.x - r * 1.5f, center.y + r * 0.35f), androidx.compose.ui.geometry.Size(r * 3f, r * 0.5f))
    drawCircle(color, r * 0.62f, Offset(center.x - r * 0.7f, center.y + r * 0.1f))
    drawCircle(color, r * 0.85f, Offset(center.x, center.y - r * 0.15f))
    drawCircle(color, r * 0.6f, Offset(center.x + r * 0.75f, center.y + r * 0.12f))
    drawRoundRect(color, Offset(center.x - r * 1.3f, center.y), androidx.compose.ui.geometry.Size(r * 2.6f, r * 0.72f), androidx.compose.ui.geometry.CornerRadius(r * 0.36f))
}

private fun DrawScope.rain(t: Float, drops: Int, color: Color) {
    val w = size.width
    val h = size.height
    for (i in 0 until drops) {
        val x = ((i * 0.618f) % 1f) * w * 0.7f + w * 0.3f
        val speed = 0.9f + (i % 5) * 0.12f
        val y = ((t * speed * 0.9f + i * 0.37f) % 1f) * h * 0.65f + h * 0.4f
        drawLine(color.copy(alpha = 0.55f), Offset(x, y), Offset(x - 3f, y + h * 0.05f), 2.2f, StrokeCap.Round)
    }
}

private fun DrawScope.snow(t: Float, flakes: Int) {
    val w = size.width
    val h = size.height
    for (i in 0 until flakes) {
        val baseX = ((i * 0.618f) % 1f) * w * 0.75f + w * 0.25f
        val y = ((t * (0.12f + (i % 4) * 0.03f) + i * 0.29f) % 1f) * h * 0.6f + h * 0.4f
        val x = baseX + sin(t * 0.8f + i) * 6f
        drawCircle(Color.White.copy(alpha = 0.85f), 2f + (i % 3), Offset(x, y))
    }
}

private fun DrawScope.fog(t: Float, color: Color) {
    for (i in 0 until 4) {
        val y = size.height * (0.45f + i * 0.12f)
        val dx = sin(t * 0.12f + i) * size.width * 0.06f
        drawRoundRect(color.copy(alpha = 0.12f), Offset(size.width * 0.25f + dx, y), androidx.compose.ui.geometry.Size(size.width * 0.72f, size.height * 0.05f), androidx.compose.ui.geometry.CornerRadius(20f))
    }
}

private fun DrawScope.bolt(at: Offset, r: Float, color: Color) {
    val p = Path().apply {
        moveTo(at.x, at.y); lineTo(at.x - r * 0.35f, at.y + r * 0.8f); lineTo(at.x - r * 0.05f, at.y + r * 0.8f)
        lineTo(at.x - r * 0.3f, at.y + r * 1.6f); lineTo(at.x + r * 0.35f, at.y + r * 0.6f); lineTo(at.x + r * 0.05f, at.y + r * 0.6f); close()
    }
    drawPath(p, color)
}

// ---------------------------------------------------------------------------------------------
// Media
// ---------------------------------------------------------------------------------------------

@Composable
fun MediaWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val access by env.notificationAccess.collectAsState()
    val now by env.media.collectAsState()
    if (!access) { CapabilityPrompt(Capability.NotificationAccess, R.string.media_access, ink, modifier, AuraIcons.Music); return }
    val m = now
    if (m == null || (m.title.isBlank() && !m.playing)) {
        WidgetMessage(AuraIcons.Music, stringResource(R.string.media_nothing), ink, modifier)
        return
    }
    val compact = spec.variant == "chip"
    Row(modifier.fillMaxSize().padding(horizontal = 14.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        val art = remember(m.art) { m.art?.asImageBitmap() }
        Box(Modifier.size(if (compact) 40.dp else 64.dp).clip(RoundedCornerShape(16.dp)).background(ink.accent.copy(alpha = 0.18f)), contentAlignment = Alignment.Center) {
            if (art != null) Image(art, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
            else Icon(AuraIcons.Music, null, Modifier.size(24.dp), tint = ink.accent)
        }
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(m.title, style = Aura.typography.title, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            m.artist?.let { Text(it, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis) }
            if (!compact) {
                Spacer(Modifier.height(6.dp))
                if (spec.variant == "waveform") PlaybackBars(m.playing, ink, Modifier.fillMaxWidth().height(18.dp))
                else MediaProgress(m, ink)
            }
        }
        Spacer(Modifier.width(8.dp))
        if (!compact && m.canSkipPrevious) MediaButton(AuraIcons.Previous, stringResource(R.string.media_previous), ink) { env.media(MediaCommand.Previous) }
        MediaButton(if (m.playing) AuraIcons.Pause else AuraIcons.Play, stringResource(if (m.playing) R.string.media_pause else R.string.media_play), ink, primary = true) { env.media(MediaCommand.PlayPause) }
        if (m.canSkipNext) MediaButton(AuraIcons.Next, stringResource(R.string.media_next), ink) { env.media(MediaCommand.Next) }
    }
}

@Composable
private fun MediaProgress(m: com.aura.core.system.notify.MediaNow, ink: WidgetInk) {
    val time = LocalAmbientTime.current
    val dur = m.durationMs ?: return
    Canvas(Modifier.fillMaxWidth().height(4.dp)) {
        time.value
        val p = (m.positionNow() ?: 0L).toFloat() / dur
        drawRoundRect(ink.muted.copy(alpha = 0.2f), cornerRadius = androidx.compose.ui.geometry.CornerRadius(size.height))
        drawRoundRect(ink.accent, size = size.copy(width = size.width * p.coerceIn(0f, 1f)), cornerRadius = androidx.compose.ui.geometry.CornerRadius(size.height))
    }
}

/**
 * Decorative level bars that move while music plays and rest when paused. They do not represent
 * the audio signal (reading it would need microphone access); they are a playback indicator.
 */
@Composable
fun PlaybackBars(playing: Boolean, ink: WidgetInk, modifier: Modifier = Modifier, bars: Int = 28) {
    val time = LocalAmbientTime.current
    Canvas(modifier) {
        val t = if (playing) time.value else 0f
        val gap = size.width / bars
        val bw = gap * 0.5f
        for (i in 0 until bars) {
            val level = if (playing) 0.25f + 0.75f * abs(sin(t * (2.1f + (i % 5) * 0.37f) + i * 0.9f) * sin(t * 0.7f + i * 0.31f)) else 0.18f
            val bh = size.height * level
            val x = i * gap + (gap - bw) / 2
            drawRoundRect(
                Brush.verticalGradient(listOf(ink.accent, ink.accent.copy(alpha = 0.35f))),
                Offset(x, (size.height - bh) / 2), androidx.compose.ui.geometry.Size(bw, bh), androidx.compose.ui.geometry.CornerRadius(bw / 2),
            )
        }
    }
}

@Composable
private fun MediaButton(icon: androidx.compose.ui.graphics.vector.ImageVector, description: String, ink: WidgetInk, primary: Boolean = false, onClick: () -> Unit) {
    Box(
        Modifier.size(if (primary) 44.dp else 36.dp).clip(CircleShape).background(if (primary) ink.accent.copy(alpha = 0.22f) else Color.Transparent)
            .press(onClick = onClick).semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) { Icon(icon, null, Modifier.size(if (primary) 22.dp else 18.dp), tint = if (primary) ink.accent else ink.primary) }
}
