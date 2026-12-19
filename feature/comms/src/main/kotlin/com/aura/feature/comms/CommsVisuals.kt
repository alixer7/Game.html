package com.aura.feature.comms

import android.telephony.PhoneNumberUtils
import android.text.format.DateUtils
import android.util.LruCache
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.aura.core.comms.CallDirection
import com.aura.core.comms.DaySection
import com.aura.core.comms.PhoneKind
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.components.auraClickable
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.MaterialRoles
import java.util.Locale

/** Keeps phone numbers left-to-right inside Arabic text. */
internal fun ltr(text: String): String = "\u2066$text\u2069"

/** A number grouped the way the device's region writes it. */
internal fun formatNumber(number: String): String {
    if (number.isBlank()) return number
    val formatted = runCatching { PhoneNumberUtils.formatNumber(number, Locale.getDefault().country.ifEmpty { "US" }) }.getOrNull()
    return formatted ?: number
}

internal fun formatDuration(seconds: Long): String {
    val h = seconds / 3600
    val m = (seconds % 3600) / 60
    val s = seconds % 60
    return if (h > 0) String.format(Locale.getDefault(), "%d:%02d:%02d", h, m, s) else String.format(Locale.getDefault(), "%d:%02d", m, s)
}

/** Clock time today, weekday this week, date before that. */
@Composable
internal fun formatTime(timestamp: Long, now: Long = System.currentTimeMillis()): String {
    val context = androidx.compose.ui.platform.LocalContext.current
    val days = daysBetween(timestamp, now)
    return when {
        days == 0L -> DateUtils.formatDateTime(context, timestamp, DateUtils.FORMAT_SHOW_TIME)
        days in 1..5 -> DateUtils.formatDateTime(context, timestamp, DateUtils.FORMAT_SHOW_WEEKDAY or DateUtils.FORMAT_ABBREV_WEEKDAY)
        else -> DateUtils.formatDateTime(context, timestamp, DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_ABBREV_MONTH)
    }
}

/** "Today", "Yesterday" or the full date, for day separators and call details. */
@Composable
internal fun formatDay(timestamp: Long, now: Long = System.currentTimeMillis()): String {
    val context = androidx.compose.ui.platform.LocalContext.current
    return when (daysBetween(timestamp, now)) {
        0L -> stringResource(R.string.comms_today)
        1L -> stringResource(R.string.comms_yesterday)
        else -> DateUtils.formatDateTime(context, timestamp, DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_SHOW_WEEKDAY or DateUtils.FORMAT_ABBREV_MONTH)
    }
}

/** Calendar days from [timestamp] to [now] in the device's zone (0 = same day). */
internal fun daysBetween(timestamp: Long, now: Long, zone: java.time.ZoneId = java.time.ZoneId.systemDefault()): Long {
    val a = java.time.Instant.ofEpochMilli(timestamp).atZone(zone).toLocalDate()
    val b = java.time.Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
    return java.time.temporal.ChronoUnit.DAYS.between(a, b)
}

@Composable
internal fun sectionLabel(section: DaySection): String = stringResource(
    when (section) {
        DaySection.Today -> R.string.comms_today
        DaySection.Yesterday -> R.string.comms_yesterday
        DaySection.ThisWeek -> R.string.comms_this_week
        DaySection.Older -> R.string.comms_older
    },
)

@Composable
internal fun kindLabel(kind: PhoneKind?, label: String?): String? {
    if (!label.isNullOrBlank()) return label
    return when (kind) {
        PhoneKind.Mobile -> stringResource(R.string.comms_kind_mobile)
        PhoneKind.Home -> stringResource(R.string.comms_kind_home)
        PhoneKind.Work -> stringResource(R.string.comms_kind_work)
        PhoneKind.Main -> stringResource(R.string.comms_kind_main)
        PhoneKind.Other -> stringResource(R.string.comms_kind_other)
        null -> null
    }
}

@Composable
internal fun directionLabel(direction: CallDirection): String = stringResource(
    when (direction) {
        CallDirection.Incoming -> R.string.comms_incoming
        CallDirection.Outgoing -> R.string.comms_outgoing
        CallDirection.Missed -> R.string.comms_missed_call
        CallDirection.Rejected -> R.string.comms_rejected
        CallDirection.Blocked -> R.string.comms_blocked_call
        CallDirection.Voicemail -> R.string.comms_voicemail
    },
)

internal fun directionIcon(direction: CallDirection): ImageVector = when (direction) {
    CallDirection.Incoming -> AuraIcons.CallIncoming
    CallDirection.Outgoing -> AuraIcons.CallOutgoing
    CallDirection.Missed, CallDirection.Rejected -> AuraIcons.CallMissed
    CallDirection.Blocked -> AuraIcons.Block
    CallDirection.Voicemail -> AuraIcons.Voicemail
}

@Composable
internal fun directionColor(direction: CallDirection): Color = when (direction) {
    CallDirection.Missed, CallDirection.Rejected, CallDirection.Blocked -> Aura.colors.danger
    CallDirection.Outgoing -> Aura.colors.primary
    else -> Aura.colors.emerald
}

/** A stable neon tint for a person, so the same contact always gets the same color. */
@Composable
internal fun avatarColor(seed: String): Color {
    val palette = Aura.colors.neon
    val h = seed.fold(7) { acc, ch -> acc * 31 + ch.code }
    return palette[Math.floorMod(h, palette.size)]
}

private val photoCache = LruCache<String, ImageBitmap>(96)

/** A contact photo loaded through the host (cached), or null while loading / when absent. */
@Composable
internal fun rememberPhoto(uri: String?, size: Dp): ImageBitmap? {
    val host = LocalCommsHost.current
    val px = with(LocalDensity.current) { size.roundToPx() }.coerceAtMost(512)
    val key = uri?.let { "$it@$px" }
    var bitmap by remember(key) { mutableStateOf(key?.let { photoCache.get(it) }) }
    LaunchedEffect(key) {
        if (key == null || bitmap != null || host == null) return@LaunchedEffect
        host.photo(uri!!, px)?.let { photoCache.put(key, it); bitmap = it }
    }
    return bitmap
}

/** Round avatar: the contact photo, or a softly lit initial in the contact's color. */
@Composable
internal fun ContactAvatar(name: String?, photoUri: String?, modifier: Modifier = Modifier, size: Dp = 44.dp, glow: Boolean = false, group: Boolean = false) {
    val photo = rememberPhoto(photoUri, size)
    val seed = name ?: "?"
    val color = avatarColor(seed)
    val c = Aura.colors
    Box(
        modifier.size(size).neonGlow(color, CircleShape, radius = size / 3, intensity = 0.45f, enabled = glow).clip(CircleShape)
            .background(Brush.linearGradient(listOf(color.copy(alpha = if (c.isDark) 0.55f else 0.35f), color.copy(alpha = if (c.isDark) 0.22f else 0.14f)))),
        contentAlignment = Alignment.Center,
    ) {
        when {
            photo != null -> Image(photo, null, Modifier.size(size), contentScale = ContentScale.Crop)
            group -> androidx.compose.material3.Icon(AuraIcons.People, null, Modifier.size(size * 0.5f), tint = c.onSurface)
            name != null && name.firstOrNull()?.isLetter() == true -> BasicText(
                name.trim().take(1).uppercase(),
                style = Aura.typography.title.copy(color = c.onSurface, fontSize = (size.value * 0.42f).sp),
            )
            else -> androidx.compose.material3.Icon(AuraIcons.Person, null, Modifier.size(size * 0.5f), tint = c.onSurface)
        }
    }
}

/** A list row with a rich subtitle (icons and several parts), in the Aura list style. */
@Composable
internal fun CommsRow(
    title: String,
    modifier: Modifier = Modifier,
    leading: @Composable () -> Unit,
    subtitle: @Composable () -> Unit = {},
    trailing: (@Composable () -> Unit)? = null,
    onClick: (() -> Unit)? = null,
    onLongClick: (() -> Unit)? = null,
    selected: Boolean = false,
    emphasized: Boolean = false,
    titleColor: Color? = null,
) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    var m = modifier.fillMaxWidth().heightIn(min = 68.dp)
    if (onClick != null || onLongClick != null) {
        m = m.pressFeedback(source, PressFeedback.Ripple).auraClickable(source, { onClick?.invoke() }, onLongClick?.let { lc -> { haptics.perform(HapticKind.LongPress); lc() } })
    }
    if (selected) m = m.background(c.primary.copy(alpha = if (c.isDark) 0.16f else 0.1f))
    Row(m.padding(horizontal = 20.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(44.dp), contentAlignment = Alignment.Center) { leading() }
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            androidx.compose.material3.Text(
                title,
                style = Aura.typography.title.copy(color = titleColor ?: c.onSurface, fontWeight = if (emphasized) androidx.compose.ui.text.font.FontWeight.Bold else null),
                maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) { subtitle() }
        }
        if (trailing != null) {
            Spacer(Modifier.width(10.dp))
            trailing()
        }
    }
}

@Composable
internal fun Subtitle(
    text: String,
    modifier: Modifier = Modifier,
    color: Color? = null,
    emphasized: Boolean = false,
    /** Content for text people wrote (message snippets), which may run in either direction. */
    direction: androidx.compose.ui.text.style.TextDirection = androidx.compose.ui.text.style.TextDirection.Unspecified,
) {
    androidx.compose.material3.Text(
        text,
        modifier = modifier,
        style = Aura.typography.bodySmall.copy(
            color = color ?: if (emphasized) Aura.colors.onSurface else Aura.colors.onSurfaceMuted,
            fontWeight = if (emphasized) androidx.compose.ui.text.font.FontWeight.SemiBold else null,
            textDirection = direction,
        ),
        maxLines = 1, overflow = TextOverflow.Ellipsis,
    )
}

/** Explains a missing permission or role, with the one button that fixes it. */
@Composable
internal fun AccessCard(icon: ImageVector, title: String, message: String, action: String, onAction: () -> Unit, modifier: Modifier = Modifier, color: Color = Aura.colors.primary) {
    AuraCard(modifier.fillMaxWidth(), contentPadding = PaddingValues(18.dp)) {
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                IconBadge(icon, color)
                Spacer(Modifier.width(12.dp))
                androidx.compose.material3.Text(title, style = Aura.typography.title.copy(color = Aura.colors.onSurface), modifier = Modifier.weight(1f))
            }
            androidx.compose.material3.Text(message, style = Aura.typography.bodySmall.copy(color = Aura.colors.onSurfaceMuted))
            AuraButton(action, onAction, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}

/** A round tinted action with its caption below, for the head of detail pages. */
@Composable
internal fun QuickAction(icon: ImageVector, label: String, color: Color, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    androidx.compose.foundation.layout.Column(
        modifier.width(76.dp).pressFeedback(source, PressFeedback.Scale)
            .auraClickable(source, { haptics.perform(HapticKind.Tap); onClick() })
            .semantics(mergeDescendants = true) { contentDescription = label },
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(Modifier.size(52.dp).clip(CircleShape).background(color.copy(alpha = 0.16f)), contentAlignment = Alignment.Center) {
            androidx.compose.material3.Icon(icon, null, Modifier.size(24.dp), tint = color)
        }
        androidx.compose.foundation.layout.Spacer(Modifier.size(6.dp))
        androidx.compose.material3.Text(label, style = Aura.typography.caption.copy(color = Aura.colors.onSurface), maxLines = 1, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis)
    }
}

/** The round, softly glowing action button of a tab (new message, dial pad, new contact). */
@Composable
internal fun CommsFab(icon: ImageVector, description: String, onClick: () -> Unit, modifier: Modifier = Modifier, color: Color = Aura.colors.primary) {
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    Box(
        modifier.size(60.dp)
            .neonGlow(color, CircleShape, radius = 22.dp, intensity = 0.55f)
            .pressFeedback(source, PressFeedback.Scale)
            .auraSurface(Aura.theme.material(MaterialRoles.ACCENT), CircleShape)
            .auraClickable(source, { haptics.perform(HapticKind.Tap); onClick() })
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) {
        androidx.compose.material3.Icon(icon, null, Modifier.size(26.dp), tint = Aura.colors.onBackground)
    }
}
