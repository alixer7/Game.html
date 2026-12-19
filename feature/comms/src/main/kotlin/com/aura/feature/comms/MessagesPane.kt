package com.aura.feature.comms

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import com.aura.core.comms.ContactSearch
import com.aura.core.comms.Conversation
import com.aura.core.comms.Message
import com.aura.core.design.components.AuraBadge
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura

/** The conversation list, with message search and multi-select delete. */
@Composable
internal fun MessagesPane(controller: CommsController, contentPadding: PaddingValues) {
    val access by controller.access.collectAsState()
    val host = LocalCommsHost.current
    if (!access.sms) {
        Column(Modifier.fillMaxSize().padding(contentPadding).padding(16.dp)) {
            AccessCard(
                AuraIcons.Message, stringResource(R.string.comms_access_sms_title), stringResource(R.string.comms_access_sms_msg),
                stringResource(R.string.comms_allow), { host?.request(CommsNeed.Sms) }, color = Aura.colors.violet,
            )
            if (!access.defaultSms) {
                Spacer(Modifier.size(12.dp))
                DefaultSmsCard { host?.request(CommsNeed.SmsRole) }
            }
        }
        return
    }
    val conversations by controller.conversations.collectAsState()
    val query by controller.messageQuery.collectAsState()
    val results by controller.messageResults.collectAsState()
    val selected by controller.selectedThreads.collectAsState()
    var confirmDelete by remember { mutableStateOf(false) }

    LazyColumn(Modifier.fillMaxSize(), contentPadding = contentPadding) {
        item(key = "search") {
            AuraSearchBar(query, controller::searchMessages, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 4.dp), placeholder = stringResource(R.string.comms_search_messages))
        }
        if (selected.isNotEmpty()) {
            item(key = "selection") {
                AuraCard(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 6.dp), contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        AuraIconButton(AuraIcons.Close, stringResource(R.string.comms_clear_selection), controller::clearThreadSelection)
                        Text(pluralStringResource(R.plurals.comms_selected, selected.size, selected.size), Modifier.weight(1f), style = Aura.typography.title.copy(color = Aura.colors.onSurface))
                        AuraIconButton(AuraIcons.Trash, stringResource(R.string.comms_delete), { confirmDelete = true }, tint = Aura.colors.danger)
                    }
                }
            }
        }
        if (!access.defaultSms) {
            item(key = "default") { DefaultSmsCard(Modifier.padding(horizontal = 16.dp, vertical = 8.dp)) { host?.request(CommsNeed.SmsRole) } }
        }
        val found = results
        if (query.trim().length >= 2 && found != null) {
            item(key = "results-h") { SectionHeader(stringResource(R.string.comms_search_results)) }
            if (found.isEmpty()) {
                item(key = "results-empty") { EmptyState(AuraIcons.Search, stringResource(R.string.comms_no_results), Modifier.fillMaxWidth().padding(top = 32.dp)) }
            }
            items(found, key = { "r" + it.kind + it.id }) { m -> SearchResultRow(m, query.trim(), conversations, controller) }
            return@LazyColumn
        }
        val list = conversations
        when {
            list == null -> Unit
            list.isEmpty() -> item(key = "empty") {
                EmptyState(AuraIcons.Message, stringResource(R.string.comms_no_messages), Modifier.fillMaxWidth().padding(top = 48.dp), message = stringResource(R.string.comms_no_messages_msg))
            }
            else -> items(list, key = { it.threadId }) { conv ->
                ConversationRow(
                    conv, selected = conv.threadId in selected,
                    onClick = { if (selected.isNotEmpty()) controller.toggleThread(conv.threadId) else controller.openThread(conv) },
                    onLongClick = { controller.toggleThread(conv.threadId) },
                )
            }
        }
    }
    if (confirmDelete) {
        AuraDialog(
            onDismissRequest = { confirmDelete = false },
            title = pluralStringResource(R.plurals.comms_delete_conversations_title, selected.size, selected.size),
            icon = AuraIcons.Trash,
            message = stringResource(R.string.comms_delete_conversations_msg),
            confirmText = stringResource(R.string.comms_delete),
            onConfirm = { confirmDelete = false; controller.deleteConversations(selected) },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
}

@Composable
internal fun DefaultSmsCard(modifier: Modifier = Modifier, onSet: () -> Unit) {
    AccessCard(
        AuraIcons.Message, stringResource(R.string.comms_default_sms_title), stringResource(R.string.comms_default_sms_msg),
        stringResource(R.string.comms_set_default), onSet, modifier, color = Aura.colors.violet,
    )
}

@Composable
private fun ConversationRow(conv: Conversation, selected: Boolean, onClick: () -> Unit, onLongClick: () -> Unit) {
    val c = Aura.colors
    val unread = conv.unreadCount > 0
    val title = conv.recipients.indices.joinToString(", ") { i -> conv.names.getOrNull(i) ?: ltr(formatNumber(conv.recipients[i])) }
    CommsRow(
        title = title.ifEmpty { stringResource(R.string.comms_unknown) },
        selected = selected,
        emphasized = unread,
        leading = {
            if (selected) {
                IconBadge(AuraIcons.Check, c.primary)
            } else {
                ContactAvatar(conv.names.firstOrNull(), conv.photoUri.takeIf { !conv.isGroup }, group = conv.isGroup)
            }
        },
        subtitle = {
            if (conv.error) Icon(AuraIcons.Info, null, Modifier.size(15.dp), tint = c.danger)
            if (conv.hasAttachment) Icon(AuraIcons.Attach, null, Modifier.size(15.dp), tint = c.onSurfaceMuted)
            Subtitle(conv.snippet.ifBlank { if (conv.hasAttachment) stringResource(R.string.comms_att_file) else "" }, emphasized = unread, direction = TextDirection.Content)
        },
        trailing = {
            Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Text(formatTime(conv.timestamp), style = Aura.typography.caption.copy(color = if (unread) c.primary else c.onSurfaceMuted))
                if (unread) AuraBadge(conv.unreadCount, color = c.primary)
            }
        },
        onClick = onClick,
        onLongClick = onLongClick,
    )
}

@Composable
private fun IconBadge(icon: androidx.compose.ui.graphics.vector.ImageVector, color: androidx.compose.ui.graphics.Color) =
    com.aura.core.design.components.IconBadge(icon, color, size = 44.dp)

@Composable
private fun SearchResultRow(m: Message, query: String, conversations: List<Conversation>?, controller: CommsController) {
    val index by controller.index.collectAsState()
    val conv = conversations?.firstOrNull { it.threadId == m.threadId }
    val name = index.name(m.address) ?: ltr(formatNumber(m.address))
    val c = Aura.colors
    val snippet = remember(m.body, query) {
        val folded = ContactSearch.fold(m.body)
        val at = folded.indexOf(ContactSearch.fold(query))
        val start = (at - 24).coerceAtLeast(0)
        val text = (if (start > 0) "…" else "") + m.body.substring(start)
        val hl = if (at >= 0) at - start + (if (start > 0) 1 else 0) else -1
        text to hl
    }
    CommsRow(
        title = name,
        leading = { ContactAvatar(index.name(m.address), index.contact(m.address)?.photoUri) },
        subtitle = {
            val (text, hl) = snippet
            Text(
                buildAnnotatedString {
                    if (hl < 0 || hl + query.length > text.length) append(text) else {
                        append(text.substring(0, hl))
                        withStyle(SpanStyle(color = c.primary, fontWeight = FontWeight.SemiBold)) { append(text.substring(hl, hl + query.length)) }
                        append(text.substring(hl + query.length))
                    }
                },
                style = Aura.typography.bodySmall.copy(color = c.onSurfaceMuted, textDirection = TextDirection.Content), maxLines = 2, overflow = TextOverflow.Ellipsis,
            )
        },
        trailing = { Text(formatDay(m.timestamp), style = Aura.typography.caption.copy(color = c.onSurfaceMuted)) },
        onClick = {
            if (conv != null) controller.openThread(conv) else controller.push(CommsPage.Thread(m.threadId, listOf(m.address)))
        },
    )
}

@Composable
internal fun ConversationTitle(recipients: List<String>, controller: CommsController): Pair<String, String?> {
    val index by controller.index.collectAsState()
    return remember(recipients, index) {
        val names = recipients.map { index.name(it) }
        val title = recipients.indices.joinToString(", ") { i -> names[i] ?: ltr(formatNumber(recipients[i])) }
        val subtitle = if (recipients.size == 1 && names[0] != null) ltr(formatNumber(recipients[0])) else null
        title to subtitle
    }
}

