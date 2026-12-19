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
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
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
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.comms.Contact
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactEmail
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.PhoneKind
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.components.MenuEntry
import com.aura.core.design.components.OverflowMenu
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura

/** All contacts, sectioned by first letter, with search. */
@Composable
internal fun ContactsPane(controller: CommsController, contentPadding: PaddingValues) {
    val access by controller.access.collectAsState()
    val host = LocalCommsHost.current
    if (!access.contacts) {
        Column(Modifier.fillMaxSize().padding(contentPadding).padding(16.dp)) {
            AccessCard(
                AuraIcons.Contacts, stringResource(R.string.comms_access_contacts_title), stringResource(R.string.comms_access_contacts_msg),
                stringResource(R.string.comms_allow), { host?.request(CommsNeed.Contacts) }, color = Aura.colors.cyan,
            )
        }
        return
    }
    val query by controller.contactQuery.collectAsState()
    val contacts by controller.filteredContacts.collectAsState()
    LazyColumn(Modifier.fillMaxSize(), contentPadding = contentPadding) {
        item(key = "search") {
            AuraSearchBar(query, controller::searchContacts, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 4.dp), placeholder = stringResource(R.string.comms_search_contacts))
        }
        val list = contacts
        when {
            list == null -> Unit
            list.isEmpty() -> item(key = "empty") {
                EmptyState(
                    if (query.isBlank()) AuraIcons.Contacts else AuraIcons.Search,
                    stringResource(if (query.isBlank()) R.string.comms_no_contacts else R.string.comms_no_results),
                    Modifier.fillMaxWidth().padding(top = 48.dp),
                )
            }
            else -> {
                var letter: String? = null
                list.forEach { contact ->
                    val l = if (query.isBlank()) contact.indexLetter else null
                    if (l != null && l != letter) {
                        letter = l
                        item(key = "letter-$l") { SectionHeader(l, Modifier.padding(top = 6.dp)) }
                    }
                    item(key = contact.id) { ContactRow(contact, controller) }
                }
            }
        }
    }
}

@Composable
private fun ContactRow(contact: Contact, controller: CommsController) {
    val phone = contact.primaryPhone
    CommsRow(
        title = contact.name.ifBlank { phone?.number?.let { ltr(formatNumber(it)) } ?: stringResource(R.string.comms_unknown) },
        leading = { ContactAvatar(contact.name, contact.photoUri) },
        subtitle = {
            val sub = contact.organization ?: phone?.let { listOfNotNull(kindLabel(it.kind, it.label), ltr(formatNumber(it.number))).joinToString(" · ") }
            if (sub != null) Subtitle(sub)
        },
        trailing = phone?.let { p ->
            {
                AuraIconButton(AuraIcons.Phone, stringResource(R.string.comms_call_number, contact.name), { controller.call(p.number) }, tint = Aura.colors.emerald)
            }
        },
        onClick = { controller.openContact(contact.id) },
    )
}

/** Starred contacts as large cards with call and message actions. */
@Composable
internal fun FavoritesPane(controller: CommsController, contentPadding: PaddingValues) {
    val access by controller.access.collectAsState()
    val favorites by controller.favorites.collectAsState()
    val host = LocalCommsHost.current
    if (!access.contacts) {
        Column(Modifier.fillMaxSize().padding(contentPadding).padding(16.dp)) {
            AccessCard(
                AuraIcons.StarFilled, stringResource(R.string.comms_access_contacts_title), stringResource(R.string.comms_access_contacts_msg),
                stringResource(R.string.comms_allow), { host?.request(CommsNeed.Contacts) }, color = Aura.colors.warm,
            )
        }
        return
    }
    val list = favorites
    if (list != null && list.isEmpty()) {
        EmptyState(
            AuraIcons.Star, stringResource(R.string.comms_no_favorites),
            Modifier.fillMaxSize().padding(contentPadding).padding(top = 48.dp),
            message = stringResource(R.string.comms_no_favorites_msg),
        )
        return
    }
    LazyVerticalGrid(
        GridCells.Adaptive(150.dp), Modifier.fillMaxSize(),
        contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = contentPadding.calculateTopPadding() + 4.dp, bottom = contentPadding.calculateBottomPadding()),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        list.orEmpty().forEachIndexed { i, contact ->
            // The first favourite gets a wide card: a bento rhythm rather than a uniform grid.
            if (i == 0 && list.orEmpty().size > 2) {
                item(key = contact.id, span = { GridItemSpan(maxLineSpan) }) { FavoriteCard(contact, controller, wide = true) }
            } else {
                item(key = contact.id) { FavoriteCard(contact, controller, wide = false) }
            }
        }
    }
}

@Composable
private fun FavoriteCard(contact: Contact, controller: CommsController, wide: Boolean) {
    val c = Aura.colors
    val phone = contact.primaryPhone
    val accent = avatarColor(contact.name)
    AuraCard(
        Modifier.fillMaxWidth(),
        onClick = { controller.openContact(contact.id) },
        onClickLabel = contact.name,
        glow = com.aura.core.model.theme.GlowSpec(enabled = true, color = com.aura.core.model.theme.ColorRef.Primary, radius = 18f, intensity = 0.25f),
        contentPadding = PaddingValues(16.dp),
    ) {
        if (wide) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                ContactAvatar(contact.name, contact.photoUri, size = 72.dp, glow = true)
                Spacer(Modifier.width(16.dp))
                Column(Modifier.weight(1f)) {
                    Text(contact.name, style = Aura.typography.title.copy(color = c.onSurface), maxLines = 1, overflow = TextOverflow.Ellipsis)
                    phone?.let { Subtitle(listOfNotNull(kindLabel(it.kind, it.label), ltr(formatNumber(it.number))).joinToString(" · ")) }
                    Spacer(Modifier.height(10.dp))
                    FavoriteActions(contact, controller)
                }
            }
        } else {
            Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                ContactAvatar(contact.name, contact.photoUri, size = 64.dp, glow = true)
                Spacer(Modifier.height(10.dp))
                Text(contact.name, style = Aura.typography.title.copy(color = c.onSurface, textAlign = TextAlign.Center), maxLines = 1, overflow = TextOverflow.Ellipsis)
                phone?.let { Subtitle(kindLabel(it.kind, it.label) ?: ltr(formatNumber(it.number)), color = accent) }
                Spacer(Modifier.height(10.dp))
                FavoriteActions(contact, controller)
            }
        }
    }
}

@Composable
private fun FavoriteActions(contact: Contact, controller: CommsController) {
    val phone = contact.primaryPhone ?: return
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        AuraIconButton(AuraIcons.Phone, stringResource(R.string.comms_call_number, contact.name), { controller.call(phone.number) }, tint = Aura.colors.emerald, background = Aura.colors.emerald.copy(alpha = 0.14f), size = 44.dp)
        AuraIconButton(AuraIcons.Message, stringResource(R.string.comms_message_number, contact.name), { controller.messageTo(listOf(phone.number)) }, tint = Aura.colors.violet, background = Aura.colors.violet.copy(alpha = 0.14f), size = 44.dp)
    }
}

/** A contact's numbers, addresses and notes, with call, message, star, share, edit, delete. */
@Composable
internal fun ContactDetailPage(controller: CommsController, contactId: Long, bottomInset: Dp) {
    val detail by controller.contactDetail.collectAsState()
    val contacts by controller.contacts.collectAsState()
    val contact = detail?.takeIf { it.id == contactId } ?: contacts?.firstOrNull { it.id == contactId }
    val host = LocalCommsHost.current
    var confirmDelete by remember { mutableStateOf(false) }
    val c = Aura.colors
    if (contact == null) {
        Column(Modifier.fillMaxSize()) {
            AuraTopBar("", onBack = { controller.pop() })
            if (contacts != null) EmptyState(AuraIcons.Person, stringResource(R.string.comms_contact_missing), Modifier.fillMaxWidth().padding(top = 48.dp))
        }
        return
    }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(contact.name, onBack = { controller.pop() }) {
            AuraIconButton(
                if (contact.starred) AuraIcons.StarFilled else AuraIcons.Star,
                stringResource(if (contact.starred) R.string.comms_unfavorite else R.string.comms_favorite),
                { controller.toggleStar(contact) }, tint = if (contact.starred) c.warm else c.onSurfaceMuted,
            )
            OverflowMenu(
                buildList {
                    if (!contact.readOnly) add(MenuEntry(stringResource(R.string.comms_edit), AuraIcons.Edit, onClick = { controller.editContact(contact) }))
                    if (!contact.readOnly) add(MenuEntry(stringResource(R.string.comms_delete_contact), AuraIcons.Trash, danger = true, onClick = { confirmDelete = true }))
                },
            )
        }
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = bottomInset + 24.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            item {
                AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(20.dp)) {
                    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                        ContactAvatar(contact.name, contact.photoUri, size = 104.dp, glow = true)
                        Spacer(Modifier.height(12.dp))
                        Text(contact.name, style = Aura.typography.headline.copy(color = c.onSurface, textAlign = TextAlign.Center))
                        contact.organization?.let { Subtitle(it) }
                        val phone = contact.primaryPhone
                        val email = contact.emails.firstOrNull()
                        if (phone != null || email != null) {
                            Spacer(Modifier.height(16.dp))
                            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                if (phone != null) {
                                    QuickAction(AuraIcons.Phone, stringResource(R.string.comms_call), c.emerald, { controller.call(phone.number) })
                                    QuickAction(AuraIcons.Message, stringResource(R.string.comms_message), c.violet, { controller.messageTo(listOf(phone.number)) })
                                }
                                if (email != null) QuickAction(AuraIcons.Mail, stringResource(R.string.comms_email), c.blue, { host?.email(email.address) })
                                QuickAction(AuraIcons.Share, stringResource(R.string.comms_share), c.cyan, { host?.shareContact(contact) })
                            }
                        }
                    }
                }
            }
            if (contact.phones.isNotEmpty()) {
                item {
                    DetailSection(stringResource(R.string.comms_phone_numbers)) {
                        contact.phones.forEach { p ->
                            CommsRow(
                                title = ltr(formatNumber(p.number)),
                                leading = { com.aura.core.design.components.IconBadge(AuraIcons.Phone, c.emerald) },
                                subtitle = { kindLabel(p.kind, p.label)?.let { Subtitle(it) } },
                                trailing = { AuraIconButton(AuraIcons.Message, stringResource(R.string.comms_message_number, p.number), { controller.messageTo(listOf(p.number)) }, tint = c.violet) },
                                onClick = { controller.call(p.number) },
                                onLongClick = { controller.openCallDetail(p.number) },
                            )
                        }
                    }
                }
            }
            if (contact.emails.isNotEmpty()) {
                item {
                    DetailSection(stringResource(R.string.comms_emails)) {
                        contact.emails.forEach { e ->
                            CommsRow(
                                title = e.address,
                                leading = { com.aura.core.design.components.IconBadge(AuraIcons.Mail, c.blue) },
                                subtitle = { e.label?.let { Subtitle(it) } },
                                onClick = { host?.email(e.address) },
                            )
                        }
                    }
                }
            }
            contact.note?.takeIf { it.isNotBlank() }?.let { note ->
                item {
                    DetailSection(stringResource(R.string.comms_note)) {
                        Text(note, Modifier.padding(horizontal = 16.dp, vertical = 8.dp), style = Aura.typography.body.copy(color = c.onSurface))
                    }
                }
            }
            if (contact.phones.isNotEmpty()) {
                item {
                    val calls = remember(contact, controller.callRecords.collectAsState().value) { contact.phones.flatMap { controller.callsWith(it.number) }.distinctBy { it.id }.sortedByDescending { it.timestamp }.take(5) }
                    if (calls.isNotEmpty()) {
                        DetailSection(stringResource(R.string.comms_recent_calls)) {
                            calls.forEach { r ->
                                CommsRow(
                                    title = directionLabel(r.direction),
                                    leading = { com.aura.core.design.components.IconBadge(directionIcon(r.direction), directionColor(r.direction)) },
                                    subtitle = { Subtitle(formatDay(r.timestamp) + " · " + formatTime(r.timestamp) + if (r.durationSec > 0) " · " + formatDuration(r.durationSec) else "") },
                                    onClick = { controller.openCallDetail(r.number) },
                                )
                            }
                        }
                    }
                }
            }
        }
    }
    if (confirmDelete) {
        AuraDialog(
            onDismissRequest = { confirmDelete = false },
            title = stringResource(R.string.comms_delete_contact_title, contact.name),
            icon = AuraIcons.Trash,
            message = stringResource(R.string.comms_delete_contact_msg),
            confirmText = stringResource(R.string.comms_delete),
            onConfirm = { confirmDelete = false; controller.deleteContact(contact.id) },
            dismissText = stringResource(R.string.comms_cancel),
            danger = true,
        )
    }
}

@Composable
private fun DetailSection(title: String, content: @Composable () -> Unit) {
    Column {
        SectionHeader(title)
        AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 4.dp)) { Column { content() } }
    }
}

/** Create or edit a contact: name, numbers with their kind, e-mails, organisation and note. */
@Composable
internal fun ContactEditPage(controller: CommsController, initial: ContactDraft, bottomInset: Dp) {
    var draft by remember(initial) { mutableStateOf(initial) }
    val c = Aura.colors
    val kinds = PhoneKind.entries
    LaunchedEffect(initial) { draft = initial }
    Column(Modifier.fillMaxSize().imePadding()) {
        AuraTopBar(stringResource(if (initial.id == null) R.string.comms_new_contact else R.string.comms_edit_contact), onBack = { controller.pop() }) {
            AuraButton(stringResource(R.string.comms_save), { controller.saveContact(draft) }, enabled = draft.isValid, compact = true)
        }
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = bottomInset + 24.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            item {
                Box(Modifier.fillMaxWidth().padding(vertical = 8.dp), contentAlignment = Alignment.Center) {
                    ContactAvatar(draft.name.ifBlank { null }, null, size = 88.dp, glow = true)
                }
            }
            item {
                AuraTextField(draft.name, { draft = draft.copy(name = it) }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.comms_name), leadingIcon = AuraIcons.Person, imeAction = ImeAction.Next)
            }
            item { SectionHeader(stringResource(R.string.comms_phone_numbers)) }
            draft.phones.forEachIndexed { i, p ->
                item(key = "phone$i") {
                    AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(12.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            AuraTextField(
                                p.number, { v -> draft = draft.copy(phones = draft.phones.toMutableList().also { it[i] = p.copy(number = v) }) },
                                Modifier.fillMaxWidth(), placeholder = stringResource(R.string.comms_phone), leadingIcon = AuraIcons.Phone,
                                keyboardType = KeyboardType.Phone, imeAction = ImeAction.Next,
                                trailing = if (draft.phones.size > 1) ({
                                    AuraIconButton(AuraIcons.Close, stringResource(R.string.comms_remove), { draft = draft.copy(phones = draft.phones.filterIndexed { j, _ -> j != i }) }, size = 36.dp, iconSize = 16.dp, tint = c.onSurfaceMuted)
                                }) else null,
                            )
                            AuraSegmented(
                                kinds.map { kindLabel(it, null).orEmpty() }, kinds.indexOf(p.kind).coerceAtLeast(0),
                                { k -> draft = draft.copy(phones = draft.phones.toMutableList().also { it[i] = p.copy(kind = kinds[k], label = null) }) },
                                Modifier.fillMaxWidth(),
                            )
                        }
                    }
                }
            }
            item {
                AuraButton(stringResource(R.string.comms_add_phone), { draft = draft.copy(phones = draft.phones + ContactPhone("")) }, icon = AuraIcons.Plus, style = AuraButtonStyle.Ghost, compact = true)
            }
            item { SectionHeader(stringResource(R.string.comms_emails)) }
            draft.emails.forEachIndexed { i, e ->
                item(key = "email$i") {
                    AuraTextField(
                        e.address, { v -> draft = draft.copy(emails = draft.emails.toMutableList().also { it[i] = e.copy(address = v) }) },
                        Modifier.fillMaxWidth(), placeholder = stringResource(R.string.comms_email), leadingIcon = AuraIcons.Mail,
                        keyboardType = KeyboardType.Email, imeAction = ImeAction.Next,
                        trailing = { AuraIconButton(AuraIcons.Close, stringResource(R.string.comms_remove), { draft = draft.copy(emails = draft.emails.filterIndexed { j, _ -> j != i }) }, size = 36.dp, iconSize = 16.dp, tint = c.onSurfaceMuted) },
                    )
                }
            }
            item {
                AuraButton(stringResource(R.string.comms_add_email), { draft = draft.copy(emails = draft.emails + ContactEmail("")) }, icon = AuraIcons.Plus, style = AuraButtonStyle.Ghost, compact = true)
            }
            item {
                AuraTextField(draft.organization, { draft = draft.copy(organization = it) }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.comms_organization), leadingIcon = AuraIcons.People)
            }
            item {
                AuraTextField(draft.note, { draft = draft.copy(note = it) }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.comms_note), leadingIcon = AuraIcons.Edit, singleLine = false, minLines = 2)
            }
            item {
                com.aura.core.design.components.ToggleRow(stringResource(R.string.comms_favorite), draft.starred, { draft = draft.copy(starred = it) }, icon = AuraIcons.Star)
            }
        }
    }
}

