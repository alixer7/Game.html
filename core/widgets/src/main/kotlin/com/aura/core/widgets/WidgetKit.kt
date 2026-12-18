package com.aura.core.widgets

import android.icu.text.DateFormat
import android.icu.text.MeasureFormat
import android.icu.util.Measure
import android.icu.util.MeasureUnit
import android.text.format.Formatter
import androidx.annotation.StringRes
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.composed
import com.aura.core.design.components.auraClickable
import com.aura.core.design.motion.pressFeedback
import com.aura.core.model.scene.PressFeedback
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.LayerSpec
import com.aura.core.system.apps.AppEntry
import com.aura.core.system.capability.Capability
import kotlinx.coroutines.delay
import java.util.Calendar
import java.util.Locale

/** Colours for content drawn directly on artwork (no material) versus on a widget surface. */
data class WidgetInk(val primary: Color, val muted: Color, val accent: Color)

@Composable
fun widgetInk(layer: LayerSpec?, accent: Color? = null): WidgetInk {
    val c = Aura.colors
    val onArt = layer != null && layer.material == null && layer.materialOverride == null
    return if (onArt) WidgetInk(c.onBackground, c.onBackground.copy(alpha = 0.72f), accent ?: c.primary)
    else WidgetInk(c.onSurface, c.onSurfaceMuted, accent ?: c.primary)
}

/** Current time, refreshed at each minute (or second) boundary while the widget is composed. */
@Composable
fun rememberClock(seconds: Boolean = false): State<Long> {
    val state = remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(seconds) {
        while (true) {
            val now = System.currentTimeMillis()
            state.longValue = now
            val period = if (seconds) 1_000L else 60_000L
            delay(period - now % period + 5)
        }
    }
    return state
}

object WidgetFormat {
    fun time(ms: Long, use24h: Boolean, locale: Locale = Locale.getDefault()): String =
        DateFormat.getInstanceForSkeleton(if (use24h) "Hm" else "hm", locale).format(ms)

    /** Hour and minute parts separately (for stacked clocks), without the day period. */
    fun timeParts(ms: Long, use24h: Boolean, locale: Locale = Locale.getDefault()): Pair<String, String> {
        val cal = Calendar.getInstance().apply { timeInMillis = ms }
        val hour = cal.get(Calendar.HOUR_OF_DAY).let { if (use24h) it else (if (it % 12 == 0) 12 else it % 12) }
        val nf = android.icu.text.NumberFormat.getInstance(locale).apply { isGroupingUsed = false; minimumIntegerDigits = 2 }
        val hf = android.icu.text.NumberFormat.getInstance(locale).apply { isGroupingUsed = false; minimumIntegerDigits = if (use24h) 2 else 1 }
        return hf.format(hour.toLong()) to nf.format(cal.get(Calendar.MINUTE).toLong())
    }

    fun dayPeriod(ms: Long, locale: Locale = Locale.getDefault()): String = DateFormat.getInstanceForSkeleton("a", locale).format(ms)

    fun date(ms: Long, skeleton: String = "EEEEdMMMM", locale: Locale = Locale.getDefault()): String =
        DateFormat.getInstanceForSkeleton(skeleton, locale).format(ms)

    fun bytes(context: android.content.Context, bytes: Long): String = Formatter.formatShortFileSize(context, bytes)

    fun temperature(celsius: Double, metric: Boolean, locale: Locale = Locale.getDefault()): String {
        val v = if (metric) celsius else celsius * 9 / 5 + 32
        val nf = android.icu.text.NumberFormat.getInstance(locale).apply { maximumFractionDigits = 0 }
        return nf.format(Math.round(v)) + "°"
    }

    fun duration(minutes: Int, locale: Locale = Locale.getDefault()): String {
        val f = MeasureFormat.getInstance(locale, MeasureFormat.FormatWidth.SHORT)
        val h = minutes / 60
        val m = minutes % 60
        return when {
            h > 0 && m > 0 -> f.formatMeasures(Measure(h, MeasureUnit.HOUR), Measure(m, MeasureUnit.MINUTE))
            h > 0 -> f.format(Measure(h, MeasureUnit.HOUR))
            else -> f.format(Measure(m, MeasureUnit.MINUTE))
        }
    }

    fun percent(value: Float, locale: Locale = Locale.getDefault()): String =
        android.icu.text.NumberFormat.getPercentInstance(locale).format((value / 100f).toDouble())

    fun number(value: Number, locale: Locale = Locale.getDefault()): String = android.icu.text.NumberFormat.getInstance(locale).format(value)
}

@Composable
fun use24Hour(): Boolean {
    val env = LocalWidgetEnvironment.current
    val context = LocalContext.current
    return env?.use24Hour ?: android.text.format.DateFormat.is24HourFormat(context)
}

@Composable
fun WidgetHeader(icon: ImageVector, title: String, ink: WidgetInk, modifier: Modifier = Modifier, trailing: (@Composable () -> Unit)? = null) {
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, Modifier.size(16.dp), tint = ink.accent)
        Spacer(Modifier.width(6.dp))
        Text(title, style = Aura.typography.label, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        trailing?.invoke()
    }
}

/** Shown instead of data when a capability is missing: what it is for, and a button to grant it. */
@Composable
fun CapabilityPrompt(capability: Capability, @StringRes message: Int, ink: WidgetInk, modifier: Modifier = Modifier, icon: ImageVector = AuraIcons.Lock) {
    val env = LocalWidgetEnvironment.current
    Column(modifier.fillMaxSize().padding(14.dp), verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally) {
        Icon(icon, null, Modifier.size(22.dp), tint = ink.accent)
        Spacer(Modifier.height(6.dp))
        Text(stringResource(message), style = Aura.typography.bodySmall, color = ink.muted, maxLines = 3, overflow = TextOverflow.Ellipsis, textAlign = androidx.compose.ui.text.style.TextAlign.Center)
        Spacer(Modifier.height(8.dp))
        SmallAction(stringResource(R.string.widget_allow), ink) { env?.requestCapability(capability) }
    }
}

@Composable
fun WidgetMessage(icon: ImageVector, text: String, ink: WidgetInk, modifier: Modifier = Modifier, action: Pair<String, () -> Unit>? = null) {
    Column(modifier.fillMaxSize().padding(14.dp), verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally) {
        Icon(icon, null, Modifier.size(22.dp), tint = ink.muted)
        Spacer(Modifier.height(6.dp))
        Text(text, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 3, overflow = TextOverflow.Ellipsis, textAlign = androidx.compose.ui.text.style.TextAlign.Center)
        if (action != null) {
            Spacer(Modifier.height(8.dp))
            SmallAction(action.first, ink, action.second)
        }
    }
}

@Composable
fun SmallAction(text: String, ink: WidgetInk, onClick: () -> Unit) {
    val source = remember { MutableInteractionSource() }
    Box(
        Modifier.clip(RoundedCornerShape(50)).background(ink.accent.copy(alpha = 0.16f))
            .auraClickable(source, onClick, role = Role.Button).padding(horizontal = 14.dp, vertical = 7.dp),
    ) { Text(text, style = Aura.typography.label, color = ink.accent) }
}

/** An app's badged icon, loaded off the main thread and cached by the catalog. */
@Composable
fun AppIcon(entry: AppEntry, size: Dp, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current
    val px = with(LocalDensity.current) { size.roundToPx() }
    val bmp by produceState<ImageBitmap?>(null, entry.key, px) { value = env?.appIcon(entry, px) }
    Box(modifier.size(size), contentAlignment = Alignment.Center) {
        val b = bmp
        if (b != null) Image(b, contentDescription = null, Modifier.fillMaxSize())
        else Box(Modifier.size(size * 0.8f).clip(CircleShape).background(Aura.colors.outline.copy(alpha = 0.25f)))
    }
}

fun firstLetters(name: String): String =
    name.trim().split(Regex("\\s+")).filter { it.isNotEmpty() }.take(2).joinToString("") { it.take(1) }.uppercase()

/** Tap (and optional long press) with Aura's spring press feedback; used by every widget item. */
fun Modifier.press(
    onLongClick: (() -> Unit)? = null,
    feedback: PressFeedback = PressFeedback.Scale,
    role: Role = Role.Button,
    enabled: Boolean = true,
    onClick: () -> Unit,
): Modifier = composed {
    val source = remember { MutableInteractionSource() }
    this.pressFeedback(source, feedback, enabled).auraClickable(source, onClick, onLongClick, enabled, role)
}

/** "5 min ago" style label, localized by the platform. */
fun relativeTime(ms: Long, now: Long = System.currentTimeMillis()): String =
    android.text.format.DateUtils.getRelativeTimeSpanString(ms, now, android.text.format.DateUtils.MINUTE_IN_MILLIS, android.text.format.DateUtils.FORMAT_ABBREV_RELATIVE).toString()

/** A stable accent for a name (contact avatars, notification fallbacks). */
@Composable
fun accentFor(seed: String): Color {
    val c = Aura.colors
    val options = listOf(c.cyan, c.violet, c.emerald, c.rose, c.blue, c.warm)
    return options[(seed.hashCode() and 0x7fffffff) % options.size]
}
