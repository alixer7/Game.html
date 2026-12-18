package com.aura.core.widgets

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.WidgetOptions
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.system.capability.Capability
import com.aura.core.system.content.ContactCard
import com.aura.core.system.notify.NotificationItem
import kotlin.math.cos
import kotlin.math.sin

// ---------------------------------------------------------------------------------------------
// Notifications
// ---------------------------------------------------------------------------------------------

@Composable
fun NotificationsWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val access by env.notificationAccess.collectAsState()
    if (!access) return CapabilityPrompt(Capability.NotificationAccess, R.string.notifications_access, ink, modifier, AuraIcons.Bell)
    val all by env.notifications.collectAsState()
    val items = remember(all) { all.filter { !it.groupSummary && (it.title.isNotBlank() || it.text.isNotBlank()) }.sortedByDescending { it.postedMs } }
    val max = spec.int(WidgetOptions.MAX_ITEMS, 4).coerceIn(1, 12)
    if (items.isEmpty()) return WidgetMessage(AuraIcons.Bell, stringResource(R.string.notifications_empty), ink, modifier)
    if (spec.variant == "stack") NotificationStack(items, max, ink, modifier) else NotificationList(items, max, ink, modifier)
}

@Composable
private fun NotificationList(items: List<NotificationItem>, max: Int, ink: WidgetInk, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    Column(modifier.fillMaxSize().padding(horizontal = 12.dp, vertical = 10.dp)) {
        WidgetHeader(AuraIcons.Bell, stringResource(R.string.notifications_title), ink, trailing = {
            if (items.size > max) Text(stringResource(R.string.notifications_more, items.size - max), style = Aura.typography.caption, color = ink.muted)
        })
        Spacer(Modifier.height(6.dp))
        LazyColumn(Modifier.fillMaxWidth().weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            items(items.take(max), key = { it.key }) { item -> NotificationRow(item, ink, Modifier.animateItem()) { env.openNotification(item) } }
        }
    }
}

@Composable
private fun NotificationRow(item: NotificationItem, ink: WidgetInk, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val env = LocalWidgetEnvironment.current ?: return
    Row(
        modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).press(onClick = onClick).padding(vertical = 6.dp, horizontal = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        NotificationAppIcon(item, 30.dp)
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(item.title.ifBlank { appName(item) }, style = Aura.typography.label, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false))
                Spacer(Modifier.width(6.dp))
                Text(relativeTime(item.postedMs), style = Aura.typography.caption, color = ink.muted, maxLines = 1)
            }
            if (item.text.isNotBlank()) Text(item.text, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (item.clearable) {
            Box(Modifier.size(32.dp).clip(CircleShape).press { env.dismissNotification(item) }, contentAlignment = Alignment.Center) {
                Icon(AuraIcons.Close, stringResource(R.string.notifications_clear), Modifier.size(16.dp), tint = ink.muted)
            }
        }
    }
}

/**
 * Notifications as a stack of cards. Tapping the stack expands it into a list; tapping a card opens
 * the notification. Contents never leave the device.
 */
@Composable
private fun NotificationStack(items: List<NotificationItem>, max: Int, ink: WidgetInk, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    var expanded by rememberSaveable { mutableStateOf(false) }
    AnimatedContent(expanded, modifier.fillMaxSize(), label = "notification-stack") { open ->
        if (open) {
            Column(Modifier.fillMaxSize().padding(horizontal = 12.dp, vertical = 10.dp)) {
                WidgetHeader(AuraIcons.Bell, stringResource(R.string.notifications_title), ink, Modifier.press { expanded = false })
                Spacer(Modifier.height(6.dp))
                LazyColumn(Modifier.fillMaxWidth().weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    items(items.take(max * 2), key = { it.key }) { item -> NotificationRow(item, ink, Modifier.animateItem()) { env.openNotification(item) } }
                }
            }
        } else {
            val shown = items.take(3)
            Box(Modifier.fillMaxSize().padding(12.dp).press(feedback = PressFeedback.Tilt) { expanded = true }) {
                // Back cards first: each one smaller, lower and dimmer, giving physical depth.
                for (i in shown.indices.reversed()) {
                    val depth = i.toFloat()
                    val item = shown[i]
                    Box(
                        Modifier.fillMaxWidth().align(Alignment.TopCenter)
                            .graphicsLayer {
                                translationY = depth * 12.dp.toPx()
                                scaleX = 1f - depth * 0.06f
                                scaleY = 1f - depth * 0.06f
                                alpha = 1f - depth * 0.28f
                            }
                            .clip(RoundedCornerShape(18.dp))
                            // Cards are tinted with the content colour, so they stand out on any surface.
                            .background(ink.primary.copy(alpha = if (i == 0) 0.08f else 0.05f))
                            .border(1.dp, ink.accent.copy(alpha = if (i == 0) 0.32f else 0.16f), RoundedCornerShape(18.dp))
                            .padding(12.dp),
                    ) {
                        if (i == 0) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                NotificationAppIcon(item, 34.dp)
                                Spacer(Modifier.width(10.dp))
                                Column(Modifier.weight(1f)) {
                                    Text(item.title.ifBlank { appName(item) }, style = Aura.typography.title, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                    if (item.text.isNotBlank()) Text(item.text, style = Aura.typography.bodySmall, color = ink.muted, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                }
                            }
                        } else Spacer(Modifier.height(46.dp))
                    }
                }
                if (items.size > 1) {
                    Text(
                        stringResource(R.string.notifications_more, items.size - 1),
                        style = Aura.typography.caption, color = ink.muted,
                        modifier = Modifier.align(Alignment.BottomCenter),
                    )
                }
            }
        }
    }
}

@Composable
private fun appName(item: NotificationItem): String {
    val env = LocalWidgetEnvironment.current ?: return item.packageName
    val apps by env.apps.collectAsState()
    return remember(apps, item.packageName) { apps.firstOrNull { it.packageName == item.packageName }?.let(env::appLabel) ?: item.packageName }
}

@Composable
private fun NotificationAppIcon(item: NotificationItem, size: Dp) {
    val env = LocalWidgetEnvironment.current ?: return
    val apps by env.apps.collectAsState()
    val entry = remember(apps, item.packageName) { apps.firstOrNull { it.packageName == item.packageName && it.mainProfile } ?: apps.firstOrNull { it.packageName == item.packageName } }
    if (entry != null) AppIcon(entry, size)
    else Box(Modifier.size(size).clip(CircleShape).background(accentFor(item.packageName).copy(alpha = 0.25f)), contentAlignment = Alignment.Center) {
        Icon(AuraIcons.Bell, null, Modifier.size(size * 0.5f), tint = accentFor(item.packageName))
    }
}

// ---------------------------------------------------------------------------------------------
// Favorite contacts
// ---------------------------------------------------------------------------------------------

@Composable
fun ContactsWidget(spec: WidgetSpec, layer: LayerSpec?, modifier: Modifier = Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val ink = widgetInk(layer, spec.accent?.let { Aura.theme.color(it) })
    val flow = remember(env) { env.favoriteContacts() }
    val data by flow.collectAsState(WidgetData.Loading)
    when (val d = data) {
        WidgetData.Loading -> Box(modifier.fillMaxSize())
        is WidgetData.NeedsCapability -> CapabilityPrompt(d.capability, R.string.contacts_access, ink, modifier, AuraIcons.People)
        is WidgetData.Unavailable -> WidgetMessage(AuraIcons.People, stringResource(R.string.widget_unavailable), ink, modifier)
        is WidgetData.Ready -> {
            val people = d.value.take(spec.int(WidgetOptions.MAX_ITEMS, 6).coerceIn(1, 10))
            if (people.isEmpty()) return WidgetMessage(AuraIcons.Star, stringResource(R.string.contacts_empty), ink, modifier, stringResource(R.string.widget_open) to { env.navigate(AuraDestination.Contacts) })
            when (spec.variant) {
                "orbs" -> ContactOrbs(people, ink, modifier)
                "pebbles" -> ContactRow(people, ink, modifier, pebble = true)
                else -> ContactRow(people, ink, modifier, pebble = false)
            }
        }
    }
}

@Composable
private fun ContactRow(people: List<ContactCard>, ink: WidgetInk, modifier: Modifier, pebble: Boolean) {
    val env = LocalWidgetEnvironment.current ?: return
    BoxWithConstraints(modifier.fillMaxSize().padding(horizontal = 10.dp, vertical = 8.dp)) {
        val count = people.size.coerceAtMost(((maxWidth / 64.dp).toInt()).coerceAtLeast(1))
        val avatar = (minOf(maxWidth / count - 12.dp, maxHeight - 24.dp)).coerceIn(32.dp, 64.dp)
        Row(Modifier.fillMaxSize(), horizontalArrangement = Arrangement.SpaceEvenly, verticalAlignment = Alignment.CenterVertically) {
            people.take(count).forEach { p ->
                Column(
                    Modifier.weight(1f).clip(RoundedCornerShape(16.dp))
                        .press(onLongClick = { p.primaryNumber?.let(env::dial) }) { env.openContact(p) }
                        .semantics(mergeDescendants = true) {}
                        .padding(vertical = 4.dp),
                    horizontalAlignment = Alignment.CenterHorizontally,
                ) {
                    if (pebble) {
                        Box(Modifier.size(avatar * 1.25f, avatar).clip(RoundedCornerShape(50)).background(accentFor(p.name).copy(alpha = 0.18f)), contentAlignment = Alignment.Center) {
                            ContactAvatar(p, avatar * 0.82f)
                        }
                    } else ContactAvatar(p, avatar)
                    Spacer(Modifier.height(4.dp))
                    Text(p.name.substringBefore(' '), style = Aura.typography.caption, color = ink.primary, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center)
                }
            }
        }
    }
}

/** Contacts as glowing orbs on a slow orbit around the first favorite. */
@Composable
private fun ContactOrbs(people: List<ContactCard>, ink: WidgetInk, modifier: Modifier) {
    val env = LocalWidgetEnvironment.current ?: return
    val time = LocalAmbientTime.current
    BoxWithConstraints(modifier.fillMaxSize().padding(8.dp), contentAlignment = Alignment.Center) {
        val shown = people.take(6)
        val center = minOf(maxWidth, maxHeight) * 0.42f
        val small = center * 0.62f
        val ring = (minOf(maxWidth, maxHeight) - small) / 2
        Canvas(Modifier.fillMaxSize()) {
            drawCircle(ink.accent.copy(alpha = 0.12f), ring.toPx(), style = Stroke(1.dp.toPx()))
        }
        shown.drop(1).forEachIndexed { i, p ->
            val n = (shown.size - 1).coerceAtLeast(1)
            Box(
                Modifier.size(small).graphicsLayer {
                    val a = (i.toFloat() / n) * 2f * Math.PI.toFloat() + time.value * 0.05f
                    translationX = cos(a) * ring.toPx()
                    translationY = sin(a) * ring.toPx() * 0.82f
                }.clip(CircleShape).press(onLongClick = { p.primaryNumber?.let(env::dial) }) { env.openContact(p) },
                contentAlignment = Alignment.Center,
            ) { ContactAvatar(p, small, glow = true) }
        }
        val first = shown.first()
        Box(Modifier.size(center).clip(CircleShape).press(onLongClick = { first.primaryNumber?.let(env::dial) }) { env.openContact(first) }, contentAlignment = Alignment.Center) {
            ContactAvatar(first, center, glow = true)
        }
    }
}

@Composable
fun ContactAvatar(contact: ContactCard, size: Dp, modifier: Modifier = Modifier, glow: Boolean = false) {
    val env = LocalWidgetEnvironment.current
    val px = with(LocalDensity.current) { size.roundToPx() }
    val photo by produceState<ImageBitmap?>(null, contact.id, contact.photoUri, px) {
        value = if (contact.photoUri != null) env?.contactPhoto(contact, px) else null
    }
    val accent = accentFor(contact.name)
    Box(
        modifier.size(size).drawBehind {
            if (glow) drawCircle(Brush.radialGradient(listOf(accent.copy(alpha = 0.45f), Color.Transparent), radius = this.size.minDimension * 0.75f), radius = this.size.minDimension * 0.75f)
        }.semantics { contentDescription = contact.name },
        contentAlignment = Alignment.Center,
    ) {
        val p = photo
        if (p != null) Image(p, null, Modifier.fillMaxSize().clip(CircleShape), contentScale = ContentScale.Crop)
        else Box(
            Modifier.fillMaxSize().clip(CircleShape).background(Brush.linearGradient(listOf(accent.copy(alpha = 0.85f), accent.copy(alpha = 0.45f)))),
            contentAlignment = Alignment.Center,
        ) { Text(firstLetters(contact.name), style = if (size >= 48.dp) Aura.typography.title else Aura.typography.label, color = Color.White) }
    }
}
