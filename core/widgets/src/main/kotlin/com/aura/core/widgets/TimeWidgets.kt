package com.aura.core.widgets

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shadow
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.AgendaEvent
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.flowOf
import java.time.Instant
import java.time.ZoneId
import java.time.temporal.ChronoUnit
import java.util.Calendar
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.sin

// ---------------------------------------------------------------------------------------------
// Clock
// ---------------------------------------------------------------------------------------------

@Composable
fun ClockWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val seconds = spec.bool(WidgetOptions.CLOCK_SECONDS, false)
    val now by rememberClock(seconds || spec.option(WidgetOptions.CLOCK_STYLE) == "orbit")
    val h24 = spec.option(WidgetOptions.CLOCK_24H)?.toBooleanStrictOrNull() ?: use24Hour()
    val showDate = spec.bool(WidgetOptions.SHOW_DATE, true)
    val label = WidgetFormat.time(now, h24) + if (showDate) ", " + WidgetFormat.date(now) else ""
    Box(modifier.fillMaxSize().semantics { contentDescription = label }) {
        when (spec.option(WidgetOptions.CLOCK_STYLE) ?: "digital") {
            "stacked" -> StackedClock(now, h24, showDate, spec.variant, ink)
            "orbit" -> OrbitClock(now, h24, showDate, ink)
            "analog" -> AnalogClock(now, showDate, ink)
            else -> DigitalClock(now, h24, showDate, seconds, spec.variant, ink)
        }
    }
}

@Composable
private fun clockStyle(variant: String, ink: WidgetInk, sizeSp: Float): TextStyle {
    val c = Aura.colors
    val base = Aura.typography.clock.copy(fontSize = sizeSp.sp, lineHeight = (sizeSp * 1.02f).sp, color = ink.primary)
    return when (variant) {
        "neon-thin" -> base.copy(fontWeight = FontWeight.ExtraLight, shadow = Shadow(ink.accent.copy(alpha = 0.85f), Offset.Zero, 28f))
        "aurora" -> base.copy(fontWeight = FontWeight.Light, brush = Brush.linearGradient(listOf(c.cyan, c.emerald, c.violet)), shadow = Shadow(c.emerald.copy(alpha = 0.45f), Offset.Zero, 36f))
        "crystal" -> base.copy(fontWeight = FontWeight.Normal, shadow = Shadow(Color.White.copy(alpha = if (c.isDark) 0.35f else 0.8f), Offset(0f, 2f), 10f))
        "pearl" -> base.copy(fontWeight = FontWeight.Light, shadow = Shadow(c.violet.copy(alpha = 0.18f), Offset(0f, 6f), 24f))
        "world" -> base.copy(fontWeight = FontWeight.Medium, shadow = Shadow(Color.Black.copy(alpha = 0.35f), Offset(0f, 3f), 14f))
        else -> base
    }
}

@Composable
private fun DigitalClock(now: Long, h24: Boolean, showDate: Boolean, seconds: Boolean, variant: String, ink: WidgetInk) {
    BoxWithConstraints(Modifier.fillMaxSize().padding(horizontal = 12.dp), contentAlignment = Alignment.Center) {
        val density = LocalDensity.current
        val hPx = with(density) { maxHeight.toPx() }
        val wPx = with(density) { maxWidth.toPx() }
        val sizePx = min(hPx * if (showDate) 0.52f else 0.7f, wPx * 0.27f)
        val sizeSp = with(density) { sizePx.toSp().value }
        val time = WidgetFormat.time(now, h24)
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Row(verticalAlignment = Alignment.Bottom) {
                Text(time, style = clockStyle(variant, ink, sizeSp), maxLines = 1)
                if (seconds) {
                    val s = Calendar.getInstance().apply { timeInMillis = now }.get(Calendar.SECOND)
                    Text(WidgetFormat.number(s).padStart(2, '0'), style = Aura.typography.title.copy(fontSize = (sizeSp * 0.3f).sp), color = ink.muted, modifier = Modifier.padding(start = 6.dp, bottom = (sizeSp * 0.18f).dp))
                }
            }
            if (showDate) Text(
                WidgetFormat.date(now), style = Aura.typography.title.copy(fontSize = (sizeSp * 0.2f).coerceIn(13f, 22f).sp, letterSpacing = 0.6.sp),
                color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
        }
    }
}

@Composable
private fun StackedClock(now: Long, h24: Boolean, showDate: Boolean, variant: String, ink: WidgetInk) {
    BoxWithConstraints(Modifier.fillMaxSize().padding(horizontal = 18.dp, vertical = 8.dp)) {
        val density = LocalDensity.current
        val sizeSp = with(density) { (maxHeight.toPx() * 0.4f).coerceAtMost(maxWidth.toPx() * 0.32f).toSp().value }
        val (h, m) = WidgetFormat.timeParts(now, h24)
        Row(Modifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically) {
            Column(verticalArrangement = Arrangement.spacedBy((-sizeSp * 0.22f).dp)) {
                Text(h, style = clockStyle(variant, ink, sizeSp).copy(fontWeight = FontWeight.SemiBold))
                Text(m, style = clockStyle(variant, ink, sizeSp).copy(brush = androidx.compose.ui.graphics.SolidColor(ink.accent)))
            }
            if (showDate) {
                Spacer(Modifier.width(18.dp))
                Column(Modifier.weight(1f)) {
                    Text(WidgetFormat.date(now, "EEEE"), style = Aura.typography.headline, color = ink.primary, maxLines = 1)
                    Text(WidgetFormat.date(now, "dMMMM"), style = Aura.typography.title, color = ink.muted, maxLines = 1)
                    if (!h24) Text(WidgetFormat.dayPeriod(now), style = Aura.typography.label, color = ink.accent)
                }
            }
        }
    }
}

@Composable
private fun OrbitClock(now: Long, h24: Boolean, showDate: Boolean, ink: WidgetInk) {
    val time = LocalAmbientTime.current
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    val minuteFrac = (cal.get(Calendar.MINUTE) + cal.get(Calendar.SECOND) / 60f) / 60f
    val hourFrac = ((cal.get(Calendar.HOUR) + minuteFrac) / 12f)
    val c = Aura.colors
    Box(Modifier.fillMaxSize().padding(10.dp), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxHeight().aspectRatio(1f)) {
            val r = size.minDimension / 2f
            val center = Offset(size.width / 2, size.height / 2)
            val stroke = r * 0.07f
            drawCircle(ink.muted.copy(alpha = 0.18f), r - stroke, center, style = Stroke(stroke * 0.5f))
            drawArc(
                Brush.sweepGradient(listOf(ink.accent.copy(alpha = 0.1f), ink.accent, c.secondary), center),
                -90f, 360f * minuteFrac, false, Offset(center.x - r + stroke, center.y - r + stroke), Size((r - stroke) * 2, (r - stroke) * 2),
                style = Stroke(stroke, cap = StrokeCap.Round),
            )
            val inner = r * 0.72f
            drawArc(c.secondary.copy(alpha = 0.55f), -90f, 360f * hourFrac, false, Offset(center.x - inner, center.y - inner), Size(inner * 2, inner * 2), style = Stroke(stroke * 0.55f, cap = StrokeCap.Round))
            // A satellite that orbits once per minute, driven by the ambient clock (drawn, not recomposed).
            time.value // redraw every ambient frame for a smooth orbit; falls back to the per-second tick
            val sec = (System.currentTimeMillis().coerceAtLeast(now) % 60_000L) / 60_000f
            val a = (sec * 2 * PI - PI / 2).toFloat()
            val p = Offset(center.x + cos(a) * (r - stroke), center.y + sin(a) * (r - stroke))
            drawCircle(ink.accent.copy(alpha = 0.35f), stroke * 1.6f, p)
            drawCircle(Color.White, stroke * 0.55f, p)
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(WidgetFormat.time(now, h24), style = Aura.typography.clock.copy(fontSize = 30.sp, fontWeight = FontWeight.Light), color = ink.primary)
            if (showDate) Text(WidgetFormat.date(now, "EEEd"), style = Aura.typography.label, color = ink.muted)
        }
    }
}

@Composable
private fun AnalogClock(now: Long, showDate: Boolean, ink: WidgetInk) {
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    val m = cal.get(Calendar.MINUTE) + cal.get(Calendar.SECOND) / 60f
    val h = cal.get(Calendar.HOUR) + m / 60f
    Box(Modifier.fillMaxSize().padding(10.dp), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxHeight().aspectRatio(1f)) {
            val r = size.minDimension / 2f
            val c = Offset(size.width / 2, size.height / 2)
            for (i in 0 until 12) {
                rotate(i * 30f, c) { drawLine(ink.muted.copy(alpha = if (i % 3 == 0) 0.9f else 0.4f), Offset(c.x, c.y - r * 0.92f), Offset(c.x, c.y - r * (if (i % 3 == 0) 0.78f else 0.84f)), r * 0.03f, StrokeCap.Round) }
            }
            rotate(h * 30f, c) { drawLine(ink.primary, c, Offset(c.x, c.y - r * 0.5f), r * 0.06f, StrokeCap.Round) }
            rotate(m * 6f, c) { drawLine(ink.accent, c, Offset(c.x, c.y - r * 0.74f), r * 0.04f, StrokeCap.Round) }
            drawCircle(ink.accent, r * 0.05f, c)
        }
        if (showDate) Text(WidgetFormat.date(now, "d"), style = Aura.typography.label, color = ink.muted, modifier = Modifier.align(Alignment.BottomCenter))
    }
}

// ---------------------------------------------------------------------------------------------
// Greeting
// ---------------------------------------------------------------------------------------------

@Composable
fun GreetingWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val now by rememberClock()
    val hour = Calendar.getInstance().apply { timeInMillis = now }.get(Calendar.HOUR_OF_DAY)
    val greeting = stringResource(
        when (hour) { in 5..11 -> R.string.greeting_morning; in 12..16 -> R.string.greeting_afternoon; in 17..21 -> R.string.greeting_evening; else -> R.string.greeting_night },
    )
    val agenda by remember(env) { env?.agenda(1) ?: flowOf(WidgetData.Loading) }.collectAsState(WidgetData.Loading)
    val h24 = use24Hour()
    val next = (agenda as? WidgetData.Ready)?.value?.firstOrNull { !it.allDay && it.beginMs > now }
    Column(modifier.fillMaxSize().padding(horizontal = 20.dp, vertical = 10.dp), verticalArrangement = Arrangement.Center) {
        Text(
            greeting, style = Aura.typography.headline.copy(shadow = if (layer?.material == null) Shadow(Color.Black.copy(alpha = 0.35f), Offset(0f, 2f), 10f) else null),
            color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis,
        )
        val line = when {
            next != null -> stringResource(R.string.greeting_next_event, next.title, WidgetFormat.time(next.beginMs, h24))
            agenda is WidgetData.Ready -> stringResource(R.string.greeting_free_day)
            else -> WidgetFormat.date(now)
        }
        Text(line, style = Aura.typography.body, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

// ---------------------------------------------------------------------------------------------
// Calendar (month) and Agenda
// ---------------------------------------------------------------------------------------------

@Composable
fun CalendarWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val now by rememberClock()
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    val year = cal.get(Calendar.YEAR)
    val month = cal.get(Calendar.MONTH) + 1
    val today = cal.get(Calendar.DAY_OF_MONTH)
    val busy by remember(env, year, month) { env?.busyDays(year, month) ?: flowOf(WidgetData.Loading) }.collectAsState(WidgetData.Loading)
    val busyDays = (busy as? WidgetData.Ready)?.value.orEmpty()
    val first = Calendar.getInstance().apply { clear(); set(year, month - 1, 1) }
    val firstDow = first.firstDayOfWeek
    val offset = (first.get(Calendar.DAY_OF_WEEK) - firstDow + 7) % 7
    val days = first.getActualMaximum(Calendar.DAY_OF_MONTH)
    Column(modifier.fillMaxSize().padding(12.dp)) {
        Text(WidgetFormat.date(now, "MMMM"), style = Aura.typography.title, color = ink.accent, maxLines = 1)
        Spacer(Modifier.height(4.dp))
        val cells = offset + days
        val rows = (cells + 6) / 7
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.SpaceEvenly) {
            for (r in 0 until rows) {
                Row(Modifier.fillMaxWidth()) {
                    for (col in 0 until 7) {
                        val d = r * 7 + col - offset + 1
                        Box(Modifier.weight(1f), contentAlignment = Alignment.Center) {
                            if (d in 1..days) {
                                val isToday = d == today
                                Box(
                                    Modifier.size(20.dp).clip(CircleShape).background(if (isToday) ink.accent else Color.Transparent),
                                    contentAlignment = Alignment.Center,
                                ) {
                                    Text(WidgetFormat.number(d), style = Aura.typography.caption.copy(fontSize = 10.sp), color = if (isToday) Aura.colors.contentOn(ink.accent) else ink.primary)
                                }
                                if (d in busyDays && !isToday) Box(Modifier.align(Alignment.BottomCenter).size(3.dp).clip(CircleShape).background(ink.accent))
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun AgendaWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val data by remember(env) { env?.agenda(7) ?: flowOf(WidgetData.Loading) }.collectAsState(WidgetData.Loading)
    val now by rememberClock()
    val h24 = use24Hour()
    Column(modifier.fillMaxSize().padding(16.dp)) {
        WidgetHeader(AuraIcons.Calendar, WidgetFormat.date(now, "EEEEdMMMM"), ink)
        Spacer(Modifier.height(8.dp))
        when (val d = data) {
            is WidgetData.NeedsCapability -> CapabilityPrompt(d.capability, R.string.calendar_access, ink, icon = AuraIcons.Calendar)
            is WidgetData.Ready -> if (d.value.isEmpty()) WidgetMessage(AuraIcons.Calendar, stringResource(R.string.agenda_empty), ink) else {
                val max = spec.int(WidgetOptions.MAX_ITEMS, 4)
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    d.value.take(max).forEach { e -> AgendaRow(e, now, h24, ink) { env?.openCalendarEvent(e) } }
                }
            }
            is WidgetData.Unavailable -> WidgetMessage(AuraIcons.Calendar, stringResource(R.string.widget_unavailable), ink)
            WidgetData.Loading -> Unit
        }
    }
}

@Composable
private fun AgendaRow(e: AgendaEvent, now: Long, h24: Boolean, ink: WidgetInk, onClick: () -> Unit) {
    val zone = ZoneId.systemDefault()
    val day = e.firstDay(zone)
    val ahead = ChronoUnit.DAYS.between(Instant.ofEpochMilli(now).atZone(zone).toLocalDate(), day)
    val dayLabel = when {
        // Today, or several days long and begun already.
        ahead <= 0 -> null
        ahead == 1L -> stringResource(R.string.widget_tomorrow)
        else -> WidgetFormat.date(day.atStartOfDay(zone).toInstant().toEpochMilli(), "EEEd")
    }
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).press(onClick = onClick),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.width(4.dp).height(30.dp).clip(RoundedCornerShape(2.dp)).background(e.color?.let { Color(it) } ?: ink.accent))
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text(e.title, style = Aura.typography.body, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            val time = if (e.allDay) stringResource(R.string.widget_all_day) else WidgetFormat.time(e.beginMs, h24) + " – " + WidgetFormat.time(e.endMs, h24)
            Text(listOfNotNull(dayLabel, time, e.location).joinToString(" · "), style = Aura.typography.caption, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Timer — state lives in the widget's options, so it survives restarts.
// ---------------------------------------------------------------------------------------------

@Composable
fun TimerWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val total = spec.int(WidgetOptions.TIMER_SECONDS, 300).coerceIn(10, 24 * 3600)
    val endsAt = spec.option("endsAt")?.toLongOrNull()
    val pausedLeft = spec.option("pausedLeft")?.toLongOrNull()
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(endsAt) {
        while (endsAt != null) {
            now = System.currentTimeMillis()
            if (now >= endsAt) {
                env?.notify("timer", WidgetFormat.duration(total / 60).ifBlank { "${total}s" })
                layer?.let { env?.updateWidgetOptions(it.id, spec.options - "endsAt" - "pausedLeft") }
                break
            }
            delay(250)
        }
    }
    val leftMs = when {
        endsAt != null -> (endsAt - now).coerceAtLeast(0)
        pausedLeft != null -> pausedLeft
        else -> total * 1000L
    }
    val running = endsAt != null
    fun save(options: Map<String, String>) { layer?.let { env?.updateWidgetOptions(it.id, options) } }
    Box(modifier.fillMaxSize().padding(10.dp), contentAlignment = Alignment.Center) {
        val frac = leftMs / (total * 1000f)
        Canvas(Modifier.fillMaxSize()) {
            val r = size.minDimension / 2f - 6.dp.toPx()
            val c = Offset(size.width / 2, size.height / 2)
            drawCircle(ink.muted.copy(alpha = 0.16f), r, c, style = Stroke(5.dp.toPx()))
            drawArc(ink.accent, -90f, 360f * frac, false, Offset(c.x - r, c.y - r), Size(r * 2, r * 2), style = Stroke(5.dp.toPx(), cap = StrokeCap.Round))
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            val s = (leftMs + 999) / 1000
            Text("%d:%02d".format(s / 60, s % 60), style = Aura.typography.clock.copy(fontSize = 26.sp), color = ink.primary)
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                val startLabel = stringResource(if (running) R.string.timer_pause else if (pausedLeft != null) R.string.timer_resume else R.string.timer_start)
                SmallAction(startLabel, ink) {
                    if (running) save(spec.options - "endsAt" + ("pausedLeft" to leftMs.toString()))
                    else save(spec.options - "pausedLeft" + ("endsAt" to (System.currentTimeMillis() + leftMs).toString()))
                }
                if (running || pausedLeft != null) SmallAction("↺", ink) { save(spec.options - "endsAt" - "pausedLeft") }
            }
        }
    }
}

/** Plain click for rows and chips inside a widget (the widget layer has its own press feedback). */
