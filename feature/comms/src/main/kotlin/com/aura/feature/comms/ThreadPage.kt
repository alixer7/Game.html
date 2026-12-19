package com.aura.feature.comms

import android.content.Context
import android.net.Uri
import android.provider.OpenableColumns
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.sizeIn
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.comms.Message
import com.aura.core.comms.MessageAttachment
import com.aura.core.comms.MessageStatus
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.comms.PhoneNumbers
import com.aura.core.comms.SmsCounter
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraDropdown
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.components.auraClickable
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.theme.Aura
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.MaterialRoles
import java.time.Instant
import java.time.ZoneId

/** One conversation: bubbles grouped by day, statuses, attachments and the composer. */
@Composable
internal fun ThreadPage(controller: CommsController, page: CommsPage.Thread, bottomInset: Dp) {
    val view by controller.thread.collectAsState()
    val (title, subtitle) = ConversationTitle(page.recipients, controller)
    val index by controller.index.collectAsState()
    val host = LocalCommsHost.current
    val single = page.recipients.singleOrNull()
    val contact = single?.let { index.contact(it) }
    var confirmDelete by remember { mutableStateOf(false) }
    var deleting by remember { mutableStateOf<Message?>(null) }
    val blockedSet by controller.blocked.collectAsState()
    val blocked = remember(blockedSet, single) { single != null && controller.isBlocked(single) }

    Column(Modifier.fillMaxSize().imePadding()) {
        AuraTopBar(title, subtitle = subtitle, onBack = { controller.pop() }) {
            if (single != null && PhoneNumbers.isDialable(single)) {
                AuraIconButton(AuraIcons.Phone, stringResource(R.string.comms_call_number, title), { controller.call(single) }, tint = Aura.colors.emerald)
            }
            OverflowMenu(
                buildList {
                    if (contact != null) add(MenuEntry(stringResource(R.string.comms_contact_info), AuraIcons.Person, onClick = { controller.openContact(contact.id) }))
                    else if (single != null && PhoneNumbers.isDialable(single)) add(MenuEntry(stringResource(R.string.comms_add_to_contacts), AuraIcons.PersonAdd, onClick = { controller.newContactWith(single) }))
                    if (single != null && host?.canBlock == true && PhoneNumbers.isDialable(single)) {
                        add(MenuEntry(stringResource(if (blocked) R.string.comms_unblock else R.string.comms_block), AuraIcons.Block, onClick = { controller.setBlocked(single, !blocked) }))
                    }
                    if (page.threadId != null) add(MenuEntry(stringResource(R.string.comms_delete_conversation), AuraIcons.Trash, danger = true, onClick = { confirmDelete = true }))
                },
            )
        }
        val messages = view?.messages
        val state = rememberLazyListState()
        val reversed = remember(messages) { messages.orEmpty().asReversed() }
        LaunchedEffect(messages?.lastOrNull()?.id) { if (reversed.isNotEmpty()) state.scrollToItem(0) }
        LazyColumn(
            Modifier.weight(1f).fillMaxWidth(),
            state = state,
            reverseLayout = true,
            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(4.dp),
        ) {
            val zone = ZoneId.systemDefault()
            reversed.forEachIndexed { i, m ->
                val lastOfRun = i == 0 || reversed[i - 1].outgoing != m.outgoing || reversed[i - 1].timestamp - m.timestamp > 5 * 60_000
                item(key = "${m.kind}${m.id}") {
                    Bubble(m, controller, showStatus = lastOfRun || m.status == MessageStatus.Failed, group = page.recipients.size > 1, onDelete = { deleting = m })
                }
                val day = Instant.ofEpochMilli(m.timestamp).atZone(zone).toLocalDate()
                val next = reversed.getOrNull(i + 1)?.let { Instant.ofEpochMilli(it.timestamp).atZone(zone).toLocalDate() }
                if (next != day) item(key = "day$day") { DaySeparator(m.timestamp) }
            }
            if (view?.hasOlder == true) {
                item(key = "older") {
                    Box(Modifier.fillMaxWidth().padding(8.dp), contentAlignment = Alignment.Center) {
                        AuraButton(stringResource(R.string.comms_older_messages), controller::loadOlder, style = AuraButtonStyle.Ghost, compact = true)
                    }
                }
            }
        }
        if (blocked) {
            Text(stringResource(R.string.comms_blocked_note), Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 4.dp), style = Aura.typography.caption.copy(color = Aura.colors.warning))
        }
        ComposerBar(controller, Modifier.padding(bottom = bottomInset))
    }
    if (confirmDelete) {
        AuraDialog(
            onDismissRequest = { confirmDelete = false },
            title = stringResource(R.string.comms_delete_conversation),
            icon = AuraIcons.Trash,
            message = stringResource(R.string.comms_delete_conversations_msg),
            confirmText = stringResource(R.string.comms_delete),
            onConfirm = { confirmDelete = false; page.threadId?.let { controller.deleteConversations(listOf(it)) } },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
    deleting?.let { m ->
        AuraDialog(
            onDismissRequest = { deleting = null },
            title = stringResource(R.string.comms_delete_message),
            icon = AuraIcons.Trash,
            message = stringResource(R.string.comms_delete_message_msg),
            confirmText = stringResource(R.string.comms_delete),
            onConfirm = { deleting = null; controller.deleteMessage(m) },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
}

@Composable
private fun DaySeparator(timestamp: Long) {
    Box(Modifier.fillMaxWidth().padding(vertical = 10.dp), contentAlignment = Alignment.Center) {
        Text(
            formatDay(timestamp),
            Modifier.auraSurface(Aura.theme.material(MaterialRoles.CHIP), CircleShape).padding(horizontal = 12.dp, vertical = 4.dp),
            style = Aura.typography.caption.copy(color = Aura.colors.onSurfaceMuted),
        )
    }
}

@Composable
private fun Bubble(m: Message, controller: CommsController, showStatus: Boolean, group: Boolean, onDelete: () -> Unit) {
    val c = Aura.colors
    val host = LocalCommsHost.current
    val index by controller.index.collectAsState()
    val clipboard = LocalClipboardManager.current
    var menu by remember { mutableStateOf(false) }
    val source = remember { MutableInteractionSource() }
    val outgoing = m.outgoing
    val shape = if (outgoing) RoundedCornerShape(22.dp, 22.dp, 6.dp, 22.dp) else RoundedCornerShape(22.dp, 22.dp, 22.dp, 6.dp)
    val material = Aura.theme.material(MaterialRoles.BUBBLE).let {
        if (outgoing) it.copy(tint = ColorRef.Primary, tintStrength = (it.tintStrength + 0.25f).coerceAtMost(0.85f)) else it
    }
    Column(Modifier.fillMaxWidth(), horizontalAlignment = if (outgoing) Alignment.End else Alignment.Start) {
        if (group && !outgoing) {
            Text(index.name(m.address) ?: ltr(formatNumber(m.address)), Modifier.padding(start = 12.dp, bottom = 2.dp), style = Aura.typography.caption.copy(color = avatarColor(index.name(m.address) ?: m.address)))
        }
        Box {
            Column(
                Modifier.widthIn(max = 300.dp)
                    .pressFeedback(source, PressFeedback.Scale)
                    .auraSurface(material, shape)
                    .auraClickable(source, onClick = { if (m.status == MessageStatus.Failed) controller.resend(m) }, onLongClick = { menu = true })
                    .padding(horizontal = 14.dp, vertical = 10.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                m.subject?.takeIf { it.isNotBlank() }?.let { Text(it, style = Aura.typography.title.copy(color = c.onSurface, textDirection = TextDirection.Content)) }
                m.attachments.forEach { a -> AttachmentView(a) { host?.openAttachment(a) } }
                when (m.status) {
                    MessageStatus.Downloadable, MessageStatus.Downloading -> MmsWaiting(m) { controller.download(m) }
                    else -> Unit
                }
                if (m.body.isNotEmpty()) Text(m.body, style = Aura.typography.body.copy(color = c.onSurface, textDirection = TextDirection.Content))
            }
            AuraDropdown(
                expanded = menu,
                onDismissRequest = { menu = false },
                items = buildList {
                    if (m.body.isNotEmpty()) add(MenuEntry(stringResource(R.string.comms_copy), AuraIcons.Copy, onClick = { menu = false; clipboard.setText(AnnotatedString(m.body)) }))
                    if (m.status == MessageStatus.Failed) add(MenuEntry(stringResource(R.string.comms_resend), AuraIcons.Send, onClick = { menu = false; controller.resend(m) }))
                    add(MenuEntry(stringResource(R.string.comms_delete), AuraIcons.Trash, danger = true, onClick = { menu = false; onDelete() }))
                },
            )
        }
        if (showStatus) {
            val status = when (m.status) {
                MessageStatus.Sending -> stringResource(R.string.comms_sending)
                MessageStatus.Sent -> stringResource(R.string.comms_sent)
                MessageStatus.Delivered -> stringResource(R.string.comms_delivered)
                MessageStatus.Failed -> stringResource(R.string.comms_failed_tap)
                MessageStatus.Draft -> stringResource(R.string.comms_draft)
                else -> null
            }
            val time = formatTime(m.timestamp)
            Text(
                listOfNotNull(time, status).joinToString(" · "),
                Modifier.padding(horizontal = 8.dp, vertical = 2.dp),
                style = Aura.typography.caption.copy(color = if (m.status == MessageStatus.Failed) c.danger else c.onSurfaceMuted),
            )
        }
    }
}

@Composable
private fun AttachmentView(a: MessageAttachment, onOpen: () -> Unit) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    if (a.isImage) {
        val bitmap = rememberPhoto(a.uri, 260.dp)
        Box(
            Modifier.sizeIn(minWidth = 120.dp, minHeight = 90.dp, maxWidth = 260.dp, maxHeight = 320.dp).clip(RoundedCornerShape(16.dp))
                .background(c.onSurface.copy(alpha = 0.06f))
                .auraClickable(source, onClick = onOpen)
                .semantics { contentDescription = a.name ?: "" },
            contentAlignment = Alignment.Center,
        ) {
            if (bitmap != null) Image(bitmap, null, contentScale = ContentScale.Fit) else Icon(AuraIcons.Image, null, Modifier.size(28.dp), tint = c.onSurfaceMuted)
        }
        return
    }
    val icon = when {
        a.isVideo -> AuraIcons.Video
        a.isAudio -> AuraIcons.Music
        a.isContactCard -> AuraIcons.Person
        else -> AuraIcons.Document
    }
    val label = a.name ?: when {
        a.isVideo -> stringResource(R.string.comms_att_video)
        a.isAudio -> stringResource(R.string.comms_att_audio)
        a.isContactCard -> stringResource(R.string.comms_contact_card)
        else -> stringResource(R.string.comms_att_file)
    }
    Row(
        Modifier.clip(RoundedCornerShape(14.dp)).background(c.onSurface.copy(alpha = 0.06f)).auraClickable(source, onClick = onOpen).padding(horizontal = 10.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, null, Modifier.size(22.dp), tint = c.primary)
        Spacer(Modifier.width(8.dp))
        Column {
            Text(label, style = Aura.typography.bodySmall.copy(color = c.onSurface), maxLines = 1)
            a.size?.let { Text(android.text.format.Formatter.formatShortFileSize(LocalContext.current, it), style = Aura.typography.caption.copy(color = c.onSurfaceMuted)) }
        }
    }
}

@Composable
private fun MmsWaiting(m: Message, onDownload: () -> Unit) {
    val c = Aura.colors
    val context = LocalContext.current
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(AuraIcons.Download, null, Modifier.size(18.dp), tint = c.primary)
            Spacer(Modifier.width(6.dp))
            Text(
                stringResource(R.string.comms_mms_size, m.pendingSize?.let { android.text.format.Formatter.formatShortFileSize(context, it) } ?: "—"),
                style = Aura.typography.bodySmall.copy(color = c.onSurface),
            )
        }
        if (m.status == MessageStatus.Downloading) {
            Text(stringResource(R.string.comms_downloading), style = Aura.typography.caption.copy(color = c.onSurfaceMuted))
        } else {
            AuraButton(stringResource(R.string.comms_download), onDownload, icon = AuraIcons.Download, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}

/** Reads the display name, size and type of a picked file. */
fun describeAttachment(context: Context, uri: Uri): OutgoingAttachment {
    var name: String? = null
    var size: Long? = null
    runCatching {
        context.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
            if (c.moveToFirst()) {
                name = c.getString(0)
                size = if (c.isNull(1)) null else c.getLong(1)
            }
        }
    }
    val mime = context.contentResolver.getType(uri) ?: "application/octet-stream"
    return OutgoingAttachment(uri.toString(), mime, name, size)
}

/** Text field, attachments, subject, SMS length counter and send button. */
@Composable
internal fun ComposerBar(controller: CommsController, modifier: Modifier = Modifier) {
    val composer by controller.composer.collectAsState()
    val access by controller.access.collectAsState()
    val context = LocalContext.current
    val c = Aura.colors
    var attachMenu by remember { mutableStateOf(false) }
    val pickMedia = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(CommsController.MAX_ATTACHMENTS)) { uris ->
        uris.forEach { controller.addAttachment(describeAttachment(context, it)) }
    }
    val pickFile = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        uris.forEach { controller.addAttachment(describeAttachment(context, it)) }
    }

    Column(modifier.fillMaxWidth().padding(horizontal = 10.dp, vertical = 8.dp)) {
        if (composer.attachments.isNotEmpty()) {
            LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp), contentPadding = PaddingValues(bottom = 8.dp)) {
                items(composer.attachments, key = { it.uri }) { a -> AttachmentChip(a) { controller.removeAttachment(a) } }
            }
        }
        if (composer.subject != null) {
            AuraTextField(
                composer.subject.orEmpty(), { controller.setSubject(it) }, Modifier.fillMaxWidth().padding(bottom = 6.dp),
                placeholder = stringResource(R.string.comms_subject),
                trailing = { AuraIconButton(AuraIcons.Close, stringResource(R.string.comms_remove_subject), { controller.setSubject(null) }, size = 36.dp, iconSize = 16.dp, tint = c.onSurfaceMuted) },
            )
        }
        Row(verticalAlignment = Alignment.Bottom) {
            Box {
                AuraIconButton(AuraIcons.Plus, stringResource(R.string.comms_attach), { attachMenu = true }, tint = c.primary)
                AuraDropdown(
                    expanded = attachMenu,
                    onDismissRequest = { attachMenu = false },
                    items = listOf(
                        MenuEntry(stringResource(R.string.comms_attach_photo), AuraIcons.Image, onClick = {
                            attachMenu = false
                            pickMedia.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageAndVideo))
                        }),
                        MenuEntry(stringResource(R.string.comms_attach_file), AuraIcons.Document, onClick = { attachMenu = false; pickFile.launch(arrayOf("*/*")) }),
                        MenuEntry(stringResource(R.string.comms_add_subject), AuraIcons.Edit, enabled = composer.subject == null, onClick = { attachMenu = false; controller.setSubject("") }),
                    ),
                )
            }
            AuraTextField(
                composer.text, controller::setText, Modifier.weight(1f),
                placeholder = stringResource(if (composer.isMms) R.string.comms_type_mms else R.string.comms_type_message),
                singleLine = false, maxLines = 6, keyboardType = KeyboardType.Text, imeAction = ImeAction.Default,
                enabled = access.sms,
            )
            Spacer(Modifier.width(6.dp))
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                if (!composer.isMms && composer.text.length >= 100) {
                    val count = remember(composer.text) { SmsCounter.count(composer.text) }
                    Text(stringResource(R.string.comms_sms_counter, count.remaining, count.parts), style = Aura.typography.caption.copy(color = c.onSurfaceMuted))
                }
                SendButton(enabled = composer.canSend, mms = composer.isMms, onClick = controller::send)
            }
        }
    }
}

@Composable
private fun SendButton(enabled: Boolean, mms: Boolean, onClick: () -> Unit) {
    val c = Aura.colors
    val source = remember { MutableInteractionSource() }
    val description = stringResource(R.string.comms_send)
    Box(
        Modifier.size(48.dp)
            .pressFeedback(source, PressFeedback.Scale)
            .clip(CircleShape)
            .background(if (enabled) androidx.compose.ui.graphics.Brush.linearGradient(listOf(c.primary, c.violet)) else androidx.compose.ui.graphics.SolidColor(c.onSurface.copy(alpha = 0.08f)))
            .auraClickable(source, onClick = onClick, enabled = enabled)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Icon(AuraIcons.Send, null, Modifier.size(20.dp), tint = if (enabled) androidx.compose.ui.graphics.Color.White else c.onSurfaceMuted)
            if (mms) Text("MMS", style = Aura.typography.caption.copy(color = if (enabled) androidx.compose.ui.graphics.Color.White else c.onSurfaceMuted, fontSize = androidx.compose.ui.unit.TextUnit(8f, androidx.compose.ui.unit.TextUnitType.Sp)))
        }
    }
}

@Composable
private fun AttachmentChip(a: OutgoingAttachment, onRemove: () -> Unit) {
    val c = Aura.colors
    Box {
        if (a.mime.startsWith("image/")) {
            val bmp = rememberPhoto(a.uri, 72.dp)
            Box(Modifier.size(72.dp).clip(RoundedCornerShape(14.dp)).background(c.onSurface.copy(alpha = 0.08f)), contentAlignment = Alignment.Center) {
                if (bmp != null) Image(bmp, a.name, Modifier.size(72.dp), contentScale = ContentScale.Crop) else Icon(AuraIcons.Image, null, tint = c.onSurfaceMuted)
            }
        } else {
            Column(
                Modifier.size(width = 120.dp, height = 72.dp).clip(RoundedCornerShape(14.dp)).background(c.onSurface.copy(alpha = 0.08f)).padding(8.dp),
                verticalArrangement = Arrangement.SpaceBetween,
            ) {
                Icon(if (a.mime.startsWith("video/")) AuraIcons.Video else if (a.mime.startsWith("audio/")) AuraIcons.Music else AuraIcons.Document, null, Modifier.size(20.dp), tint = c.primary)
                Text(a.name ?: a.mime, style = Aura.typography.caption.copy(color = c.onSurface), maxLines = 2)
            }
        }
        AuraIconButton(
            AuraIcons.Close, stringResource(R.string.comms_remove_attachment), onRemove,
            Modifier.align(Alignment.TopEnd), size = 28.dp, iconSize = 14.dp, background = c.surface.copy(alpha = 0.85f), tint = c.onSurface,
        )
    }
}

/** A new conversation: pick recipients (contacts or typed numbers), then write. */
@Composable
internal fun NewMessagePage(controller: CommsController, bottomInset: Dp) {
    val recipients by controller.newRecipients.collectAsState()
    val contacts by controller.contacts.collectAsState()
    val index by controller.index.collectAsState()
    var query by remember { mutableStateOf("") }
    val suggestions = remember(query, contacts, recipients) {
        val all = if (query.isBlank()) contacts.orEmpty().filter { it.starred }.flatMap { c -> c.phones.take(1).map { c to it.number } }.take(8)
        else controller.recipientSuggestions(query)
        // People already added are not offered again.
        all.filter { (_, n) -> recipients.none { r -> com.aura.core.comms.PhoneNumbers.same(r, n) || r.equals(n, true) } }
    }
    fun add(address: String) { controller.addRecipient(address); query = "" }

    Column(Modifier.fillMaxSize().imePadding()) {
        AuraTopBar(stringResource(R.string.comms_new_message), onBack = { controller.pop() })
        Column(Modifier.padding(horizontal = 16.dp)) {
            if (recipients.isNotEmpty()) {
                LazyRow(horizontalArrangement = Arrangement.spacedBy(6.dp), contentPadding = PaddingValues(bottom = 8.dp)) {
                    items(recipients, key = { it }) { r ->
                        AuraChip(index.name(r) ?: ltr(formatNumber(r)), selected = true, onClick = { controller.removeRecipient(r) }, icon = AuraIcons.Close)
                    }
                }
            }
            AuraTextField(
                query, { query = it }, Modifier.fillMaxWidth(),
                placeholder = stringResource(R.string.comms_recipient_hint),
                leadingIcon = AuraIcons.Person,
                imeAction = ImeAction.Done,
                onImeAction = { if (PhoneNumbers.isDialable(query) || query.contains('@')) add(query) },
            )
        }
        LazyColumn(Modifier.weight(1f).fillMaxWidth(), contentPadding = PaddingValues(vertical = 8.dp)) {
            items(suggestions, key = { (c, n) -> "${c?.id}:$n" }) { (contact, number) ->
                CommsRow(
                    title = contact?.name ?: ltr(formatNumber(number)),
                    leading = { ContactAvatar(contact?.name, contact?.photoUri, size = 40.dp) },
                    subtitle = { if (contact != null) Subtitle(ltr(formatNumber(number))) else Subtitle(stringResource(R.string.comms_send_to_number)) },
                    onClick = { add(number) },
                )
            }
        }
        if (recipients.isNotEmpty()) ComposerBar(controller, Modifier.padding(bottom = bottomInset)) else Spacer(Modifier.height(bottomInset))
    }
}

