package com.aura.core.design.charts

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.background
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextMeasurer
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.dp
import com.aura.core.design.theme.Aura
import kotlin.math.max

/** One line of a chart. `NaN` values are gaps (no measurement), drawn as breaks, never interpolated. */
@Immutable
class ChartSeries(val values: FloatArray, val color: Color, val label: String = "", val fill: Boolean = true)

/** Upper bound rounded to a readable step. */
fun niceMax(v: Float): Float {
    if (v <= 0f || v.isNaN()) return 1f
    val exp = kotlin.math.floor(kotlin.math.log10(v.toDouble())).toFloat()
    val base = Math.pow(10.0, exp.toDouble()).toFloat()
    val f = v / base
    val nice = when { f <= 1f -> 1f; f <= 2f -> 2f; f <= 2.5f -> 2.5f; f <= 5f -> 5f; else -> 10f }
    return nice * base
}

/**
 * Time-series chart for the Task Manager and widgets: soft grid, smoothed lines with luminous area
 * fills, gaps for missing samples and a glowing head on the newest value.
 */
@Composable
fun LineChart(
    series: List<ChartSeries>,
    modifier: Modifier = Modifier,
    yMin: Float = 0f,
    yMax: Float? = null,
    gridLines: Int = 4,
    yLabel: ((Float) -> String)? = null,
    smooth: Boolean = true,
    capacity: Int? = null,
    description: String? = null,
) {
    val theme = Aura.theme
    val grid = theme.colors.outline.copy(alpha = 0.16f)
    val labelColor = theme.colors.onSurfaceMuted
    val measurer = rememberTextMeasurer()
    val labelStyle = theme.typography.caption.copy(color = labelColor)
    val glow = theme.lighting.glow.coerceIn(0f, 2f)
    Canvas(modifier.semantics { if (description != null) contentDescription = description }) {
        val all = series.flatMap { s -> s.values.filter { !it.isNaN() } }
        val top = yMax ?: niceMax((all.maxOrNull() ?: 1f) * 1.08f)
        val span = (top - yMin).takeIf { it > 0f } ?: 1f
        val labelW = if (yLabel != null) 36.dp.toPx() else 0f
        val plotW = size.width - labelW
        val plotH = size.height
        for (i in 0..gridLines) {
            val y = plotH * i / gridLines
            drawLine(grid, Offset(labelW, y), Offset(size.width, y), 1.dp.toPx(), pathEffect = PathEffect.dashPathEffect(floatArrayOf(6f, 8f)))
            if (yLabel != null && i < gridLines) drawLabel(measurer, yLabel(top - span * i / gridLines), Offset(0f, y + 2.dp.toPx()), labelStyle)
        }
        for (s in series) {
            val n = capacity ?: s.values.size
            if (n < 2) continue
            val stepX = plotW / (n - 1)
            val offsetIdx = n - s.values.size
            fun pt(i: Int) = Offset(labelW + (i + offsetIdx) * stepX, plotH - ((s.values[i] - yMin) / span).coerceIn(0f, 1f) * plotH)
            var i = 0
            while (i < s.values.size) {
                if (s.values[i].isNaN()) { i++; continue }
                val start = i
                while (i < s.values.size && !s.values[i].isNaN()) i++
                val end = i - 1
                val line = Path()
                val p0 = pt(start)
                line.moveTo(p0.x, p0.y)
                for (k in start + 1..end) {
                    val a = pt(k - 1); val b = pt(k)
                    if (smooth) { val mx = (a.x + b.x) / 2f; line.cubicTo(mx, a.y, mx, b.y, b.x, b.y) } else line.lineTo(b.x, b.y)
                }
                if (s.fill && end > start) {
                    val area = Path().apply { addPath(line); lineTo(pt(end).x, plotH); lineTo(p0.x, plotH); close() }
                    drawPath(area, Brush.verticalGradient(listOf(s.color.copy(alpha = 0.32f), s.color.copy(alpha = 0.02f)), startY = 0f, endY = plotH))
                }
                if (glow > 0.05f) drawPath(line, s.color.copy(alpha = 0.18f * glow.coerceAtMost(1f)), style = Stroke(6.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
                drawPath(line, s.color, style = Stroke(2.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
                if (end == s.values.size - 1) {
                    val head = pt(end)
                    drawCircle(s.color.copy(alpha = 0.25f), 7.dp.toPx(), head)
                    drawCircle(s.color, 3.5.dp.toPx(), head)
                }
            }
        }
    }
}

private fun DrawScope.drawLabel(m: TextMeasurer, text: String, at: Offset, style: androidx.compose.ui.text.TextStyle) {
    drawText(m, text, at, style)
}

/** Compact trend line without axes. */
@Composable
fun Sparkline(values: FloatArray, color: Color, modifier: Modifier = Modifier, yMax: Float? = null, capacity: Int? = null) {
    LineChart(listOf(ChartSeries(values, color)), modifier, yMax = yMax, gridLines = 0, capacity = capacity)
}

/** Vertical bars (per-core CPU load, hourly usage). Values in 0..[max]. */
@Composable
fun BarChart(values: FloatArray, modifier: Modifier = Modifier, max: Float = 1f, color: Color = Aura.colors.primary, labels: List<String>? = null, description: String? = null) {
    val theme = Aura.theme
    val track = theme.colors.outline.copy(alpha = 0.14f)
    val second = theme.colors.secondary
    val measurer = rememberTextMeasurer()
    val style = theme.typography.caption.copy(color = theme.colors.onSurfaceMuted)
    Canvas(modifier.semantics { if (description != null) contentDescription = description }) {
        if (values.isEmpty()) return@Canvas
        val labelH = if (labels != null) 16.dp.toPx() else 0f
        val gap = 6.dp.toPx()
        val bw = (size.width - gap * (values.size - 1)) / values.size
        val h = size.height - labelH
        values.forEachIndexed { i, v ->
            val x = i * (bw + gap)
            val r = CornerRadius(minOf(bw / 2f, 6.dp.toPx()))
            drawRoundRect(track, Offset(x, 0f), Size(bw, h), r)
            if (!v.isNaN()) {
                val bh = (v / max).coerceIn(0f, 1f) * h
                drawRoundRect(Brush.verticalGradient(listOf(second, color), startY = h - bh, endY = h), Offset(x, h - bh), Size(bw, bh), r)
            }
            labels?.getOrNull(i)?.let { l ->
                val layout = measurer.measure(l, style)
                drawText(layout, topLeft = Offset(x + (bw - layout.size.width) / 2f, h + 2.dp.toPx()))
            }
        }
    }
}

@Immutable
data class BarSegment(val value: Float, val color: Color, val label: String)

/** Horizontal stacked bar with legend (storage categories, memory composition). */
@Composable
fun StackedBar(segments: List<BarSegment>, total: Float, modifier: Modifier = Modifier, legend: Boolean = true, valueLabel: (Float) -> String = { "" }) {
    val theme = Aura.theme
    val track = theme.colors.outline.copy(alpha = 0.18f)
    Column(modifier) {
        Canvas(Modifier.fillMaxWidth().height(14.dp).clip(CircleShape)) {
            drawRect(track)
            var x = 0f
            val rtl = layoutDirection == androidx.compose.ui.unit.LayoutDirection.Rtl
            for (s in segments) {
                val w = (s.value / max(total, 1e-6f)).coerceIn(0f, 1f) * size.width
                drawRect(s.color, Offset(if (rtl) size.width - x - w else x, 0f), Size(w, size.height))
                x += w
            }
        }
        if (legend) {
            Spacer(Modifier.height(10.dp))
            segments.chunked(2).forEach { row ->
                Row(Modifier.fillMaxWidth().padding(vertical = 3.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    row.forEach { s ->
                        Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) {
                            Box(Modifier.size(10.dp).clip(CircleShape).background(s.color))
                            Spacer(Modifier.width(8.dp))
                            Text(s.label, style = theme.typography.bodySmall.copy(color = theme.colors.onSurface), modifier = Modifier.weight(1f), maxLines = 1)
                            Text(valueLabel(s.value), style = theme.typography.caption.copy(color = theme.colors.onSurfaceMuted))
                        }
                    }
                    if (row.size == 1) Spacer(Modifier.weight(1f))
                }
            }
        }
    }
}

/** Rolling buffer for live charts; [push] adds the newest sample. */
class RollingSeries(val capacity: Int) {
    private val data = FloatArray(capacity) { Float.NaN }
    private var count = 0

    fun push(v: Float) {
        System.arraycopy(data, 1, data, 0, capacity - 1)
        data[capacity - 1] = v
        count = (count + 1).coerceAtMost(capacity)
    }

    fun snapshot(): FloatArray = data.copyOf()
    val latest: Float get() = data[capacity - 1]
    val size: Int get() = count
}

@Composable
fun rememberRollingSeries(capacity: Int): RollingSeries = remember(capacity) { RollingSeries(capacity) }
