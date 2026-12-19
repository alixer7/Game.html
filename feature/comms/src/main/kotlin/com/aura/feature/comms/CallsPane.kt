package com.aura.feature.comms

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.comms.CallDirection
import com.aura.core.comms.CallGroup
import com.aura.core.comms.CallGrouping
import com.aura.core.comms.CallRecord
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura

@Composable
internal fun CallsPane(controller: CommsController, contentPadding: PaddingValues) {
    val access by controller.access.collectAsState()
    val groups by controller.callGroups.collectAsState()
    val filter by controller.callFilter.collectAsState()
    val host = LocalCommsHost.current
    LaunchedEffect(groups) { controller.callsSeen() }

    if (!access.callLog) {
        Column(Modifier.fillMaxSize().padding(contentPadding).padding(16.dp)) {
            AccessCard(
                AuraIcons.History, stringResource(R.string.comms_access_calls_title), stringResource(R.string.comms_access_calls_msg),
                stringResource(R.string.comms_allow), { host?.request(CommsNeed.CallLog) },
            )
        }
        return
    }
    val now = remember { System.currentTimeMillis() }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = contentPadding) {
        item(key = "filters") {
            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 4.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                AuraChip(stringResource(R.string.comms_all), filter == CallFilter.All, { controller.setFilter(CallFilter.All) })
                AuraChip(stringResource(R.string.comms_missed), filter == CallFilter.Missed, { controller.setFilter(CallFilter.Missed) }, icon = AuraIcons.CallMissed, accent = Aura.colors.danger)
            }
        }
        if (!access.defaultDialer) {
            item(key = "default") {
                AccessCard(
                    AuraIcons.Phone, stringResource(R.string.comms_default_dialer_title), stringResource(R.string.comms_default_dialer_msg),
                    stringResource(R.string.comms_set_default), { host?.request(CommsNeed.DialerRole) },
                    Modifier.padding(horizontal = 16.dp, vertical = 8.dp), color = Aura.colors.emerald,
                )
            }
        }
        val list = groups
        when {
            list == null -> Unit
            list.isEmpty() -> item(key = "empty") {
                EmptyState(
                    if (filter == CallFilter.Missed) AuraIcons.CallMissed else AuraIcons.Phone,
                    stringResource(if (filter == CallFilter.Missed) R.string.comms_no_missed else R.string.comms_no_calls),
                    Modifier.fillMaxWidth().padding(top = 48.dp),
                )
            }
            else -> {
                var last: com.aura.core.comms.DaySection? = null
                list.forEach { group ->
                    val section = CallGrouping.section(group.latest.timestamp, now)
                    if (section != last) {
                        last = section
                        item(key = "section-${section.name}") { SectionHeader(sectionLabel(section), Modifier.padding(top = 8.dp)) }
                    }
                    item(key = group.key) { CallGroupRow(group, controller) }
                }
            }
        }
    }
}

@Composable
private fun CallGroupRow(group: CallGroup, controller: CommsController) {
    val r = group.latest
    val c = Aura.colors
    val title = when {
        r.isPrivate -> stringResource(R.string.comms_private)
        r.name != null -> r.name!!
        else -> ltr(formatNumber(r.number))
    }
    CommsRow(
        title = title,
        titleColor = if (r.direction == CallDirection.Missed) c.danger else null,
        emphasized = group.unseen > 0,
        leading = { ContactAvatar(r.name, r.photoUri) },
        subtitle = {
            Icon(directionIcon(r.direction), null, Modifier.size(15.dp), tint = directionColor(r.direction))
            val parts = buildList {
                if (group.count > 1) add("(${group.count})")
                if (r.name != null) kindLabel(r.numberKind, r.numberLabel)?.let(::add) else r.location?.let(::add)
                add(formatTime(r.timestamp))
            }
            Subtitle(parts.joinToString(" · "))
        },
        trailing = if (r.isPrivate) null else ({
            AuraIconButton(AuraIcons.Phone, stringResource(R.string.comms_call_number, title), { controller.call(r.number) }, tint = c.emerald)
        }),
        onClick = if (r.isPrivate) null else ({ controller.openCallDetail(r.number) }),
    )
}

/** Everything about one number: who it is, every call with it, and what to do next. */
@Composable
internal fun CallDetailPage(controller: CommsController, number: String, bottomInset: androidx.compose.ui.unit.Dp) {
    val calls = remember(number, controller.callRecords.collectAsState().value) { controller.callsWith(number) }
    val index by controller.index.collectAsState()
    val contact = remember(index, number) { index.contact(number) }
    val blockedSet by controller.blocked.collectAsState()
    val blocked = remember(blockedSet, number) { controller.isBlocked(number) }
    val host = LocalCommsHost.current
    var confirmDelete by remember { mutableStateOf(false) }
    var confirmBlock by remember { mutableStateOf(false) }
    val title = contact?.name ?: ltr(formatNumber(number))

    Column(Modifier.fillMaxSize()) {
        AuraTopBar(title, subtitle = if (contact != null) ltr(formatNumber(number)) else null, onBack = { controller.pop() }) {
            OverflowMenu(
                buildList {
                    if (host?.canBlock == true) add(MenuEntry(stringResource(if (blocked) R.string.comms_unblock else R.string.comms_block), AuraIcons.Block, onClick = { if (blocked) controller.setBlocked(number, false) else confirmBlock = true }))
                    if (calls.isNotEmpty()) add(MenuEntry(stringResource(R.string.comms_delete_history), AuraIcons.Trash, danger = true, onClick = { confirmDelete = true }))
                },
            )
        }
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = bottomInset + 24.dp)) {
            item {
                AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(20.dp)) {
                    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                        ContactAvatar(contact?.name, contact?.photoUri, size = 88.dp, glow = true)
                        Spacer(Modifier.height(12.dp))
                        Text(title, style = Aura.typography.headline.copy(color = Aura.colors.onSurface))
                        calls.firstOrNull()?.location?.takeIf { contact == null }?.let { Subtitle(it) }
                        Spacer(Modifier.height(16.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            QuickAction(AuraIcons.Phone, stringResource(R.string.comms_call), Aura.colors.emerald, { controller.call(number) })
                            QuickAction(AuraIcons.Message, stringResource(R.string.comms_message), Aura.colors.violet, { controller.messageTo(listOf(number)) })
                            if (contact != null) {
                                QuickAction(AuraIcons.Person, stringResource(R.string.comms_contact_info), Aura.colors.cyan, { controller.openContact(contact.id) })
                            } else {
                                QuickAction(AuraIcons.PersonAdd, stringResource(R.string.comms_add_to_contacts), Aura.colors.cyan, { controller.newContactWith(number) })
                            }
                        }
                    }
                }
            }
            item { SectionHeader(stringResource(R.string.comms_call_history), Modifier.padding(top = 12.dp)) }
            items(calls, key = { it.id }) { r -> CallHistoryLine(r) }
        }
    }
    if (confirmDelete) {
        AuraDialog(
            onDismissRequest = { confirmDelete = false },
            title = stringResource(R.string.comms_delete_history_title),
            icon = AuraIcons.Trash,
            message = stringResource(R.string.comms_delete_history_msg),
            confirmText = stringResource(R.string.comms_delete),
            onConfirm = { confirmDelete = false; controller.deleteCalls(calls.map { it.id }); controller.pop() },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
    if (confirmBlock) {
        AuraDialog(
            onDismissRequest = { confirmBlock = false },
            title = stringResource(R.string.comms_block_title, title),
            icon = AuraIcons.Block,
            message = stringResource(R.string.comms_block_msg),
            confirmText = stringResource(R.string.comms_block),
            onConfirm = { confirmBlock = false; controller.setBlocked(number, true) },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
}

@Composable
private fun CallHistoryLine(r: CallRecord) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 4.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(36.dp), contentAlignment = Alignment.Center) {
            Icon(directionIcon(r.direction), null, Modifier.size(20.dp), tint = directionColor(r.direction))
        }
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(directionLabel(r.direction) + if (r.video) " · ${stringResource(R.string.comms_video_call)}" else "", style = Aura.typography.body.copy(color = Aura.colors.onSurface))
            Subtitle(formatDay(r.timestamp) + " · " + formatTime(r.timestamp))
        }
        if (r.durationSec > 0) Subtitle(formatDuration(r.durationSec))
    }
}
