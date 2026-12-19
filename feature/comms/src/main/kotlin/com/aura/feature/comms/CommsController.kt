package com.aura.feature.comms

import com.aura.core.comms.CallDirection
import com.aura.core.comms.CallGroup
import com.aura.core.comms.CallGrouping
import com.aura.core.comms.CallRecord
import com.aura.core.comms.Contact
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.ContactSearch
import com.aura.core.comms.Conversation
import com.aura.core.comms.DialMatch
import com.aura.core.comms.DialSearch
import com.aura.core.comms.Message
import com.aura.core.comms.MessageStatus
import com.aura.core.comms.NameIndex
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.comms.PhoneNumbers
import com.aura.core.data.ConfigStore
import com.aura.core.model.config.CommsPrefs
import com.aura.core.model.config.CommsTab
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.FlowPreview
import kotlinx.coroutines.Job
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.debounce
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.flowOn
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

/** A page opened above the four tabs. */
sealed interface CommsPage {
    data class Thread(val threadId: Long?, val recipients: List<String>) : CommsPage
    data object NewMessage : CommsPage
    data class ContactDetail(val contactId: Long) : CommsPage
    data class ContactEdit(val draft: ContactDraft) : CommsPage
    data class CallDetail(val number: String) : CommsPage
}

enum class CallFilter { All, Missed }

data class ThreadView(
    val threadId: Long?,
    val recipients: List<String>,
    /** Oldest first; null while loading. */
    val messages: List<Message>? = null,
    val hasOlder: Boolean = false,
)

data class Composer(
    val text: String = "",
    val attachments: List<OutgoingAttachment> = emptyList(),
    val subject: String? = null,
    val sending: Boolean = false,
) {
    val canSend: Boolean get() = !sending && (text.isNotBlank() || attachments.isNotEmpty())
    val isMms: Boolean get() = attachments.isNotEmpty() || !subject.isNullOrBlank()
}

/** One-off events the screen shows as a banner. */
sealed interface CommsMessage {
    data class SendFailed(val reason: SendFailure) : CommsMessage
    data class CallNotPlaced(val number: String) : CommsMessage
    data object ContactSaved : CommsMessage
    data object ContactSaveFailed : CommsMessage
    data object ContactDeleted : CommsMessage
    data class Blocked(val number: String) : CommsMessage
    data class Unblocked(val number: String) : CommsMessage
    data class Deleted(val count: Int) : CommsMessage
    data object DownloadFailed : CommsMessage
}

/**
 * State and actions of Phone & Messages: call history, dialer search, contacts, favorites and
 * conversations. Data is loaded only while the screen observes it ([observe]); every call, send,
 * delete and block is started by the user from the UI.
 */
@OptIn(FlowPreview::class)
class CommsController(
    private val store: ConfigStore,
    private val host: CommsHost,
    private val scope: CoroutineScope,
    private val compute: CoroutineDispatcher = Dispatchers.Default,
) {
    val prefs: StateFlow<CommsPrefs> = store.state.map { it.comms }.stateIn(scope, SharingStarted.Eagerly, store.state.value.comms)
    val access: StateFlow<CommsAccess> get() = host.access

    private val _tab = MutableStateFlow(store.state.value.comms.defaultTab)
    val tab: StateFlow<CommsTab> = _tab.asStateFlow()

    private val _contacts = MutableStateFlow<List<Contact>?>(null)
    val contacts: StateFlow<List<Contact>?> = _contacts.asStateFlow()
    val index: StateFlow<NameIndex> = _contacts.map { NameIndex(it.orEmpty()) }.flowOn(compute).stateIn(scope, SharingStarted.Eagerly, NameIndex(emptyList()))
    val favorites: StateFlow<List<Contact>?> = _contacts.map { list -> list?.filter { it.starred } }.stateIn(scope, SharingStarted.Eagerly, null)

    private val _calls = MutableStateFlow<List<CallRecord>?>(null)
    val callRecords: StateFlow<List<CallRecord>?> = _calls.asStateFlow()
    private val _filter = MutableStateFlow(CallFilter.All)
    val callFilter: StateFlow<CallFilter> = _filter.asStateFlow()

    /** The call log with live contact names, filtered and grouped as the preferences say. */
    val callGroups: StateFlow<List<CallGroup>?> = combine(_calls, index, _filter, prefs) { calls, idx, filter, p ->
        calls?.let { list ->
            val named = list.map { r -> withContact(r, idx) }
            val filtered = if (filter == CallFilter.Missed) named.filter { it.direction == CallDirection.Missed } else named
            if (p.groupCallLog) CallGrouping.group(filtered) else filtered.map { CallGroup(listOf(it)) }
        }
    }.flowOn(compute).stateIn(scope, SharingStarted.Eagerly, null)

    private val _conversations = MutableStateFlow<List<Conversation>?>(null)
    val conversations: StateFlow<List<Conversation>?> = combine(_conversations, index) { list, idx ->
        list?.map { c ->
            c.copy(
                names = c.recipients.map { idx.name(it) },
                photoUri = c.recipients.singleOrNull()?.let { idx.contact(it)?.photoUri },
            )
        }
    }.flowOn(compute).stateIn(scope, SharingStarted.Eagerly, null)

    private val _pages = MutableStateFlow<List<CommsPage>>(emptyList())
    val pages: StateFlow<List<CommsPage>> = _pages.asStateFlow()

    private val _thread = MutableStateFlow<ThreadView?>(null)
    val thread: StateFlow<ThreadView?> = _thread.asStateFlow()
    private val drafts = HashMap<String, Composer>()
    private val _composer = MutableStateFlow(Composer())
    val composer: StateFlow<Composer> = _composer.asStateFlow()
    private val _recipients = MutableStateFlow<List<String>>(emptyList())
    /** Recipients being chosen on the new-message page. */
    val newRecipients: StateFlow<List<String>> = _recipients.asStateFlow()

    private val _detail = MutableStateFlow<Contact?>(null)
    val contactDetail: StateFlow<Contact?> = _detail.asStateFlow()

    private val _dial = MutableStateFlow("")
    val dial: StateFlow<String> = _dial.asStateFlow()
    val dialMatches: StateFlow<List<DialMatch>> = combine(_dial, _contacts, _calls) { d, c, r ->
        DialSearch.search(d, c.orEmpty(), r.orEmpty())
    }.flowOn(compute).stateIn(scope, SharingStarted.Eagerly, emptyList())

    private val _contactQuery = MutableStateFlow("")
    val contactQuery: StateFlow<String> = _contactQuery.asStateFlow()
    val filteredContacts: StateFlow<List<Contact>?> = combine(_contacts, _contactQuery) { c, q -> c?.let { ContactSearch.filter(it, q) } }
        .flowOn(compute).stateIn(scope, SharingStarted.Eagerly, null)

    private val _messageQuery = MutableStateFlow("")
    val messageQuery: StateFlow<String> = _messageQuery.asStateFlow()
    private val _messageResults = MutableStateFlow<List<Message>?>(null)
    val messageResults: StateFlow<List<Message>?> = _messageResults.asStateFlow()

    private val _selectedThreads = MutableStateFlow<Set<Long>>(emptySet())
    val selectedThreads: StateFlow<Set<Long>> = _selectedThreads.asStateFlow()

    private val _blocked = MutableStateFlow<Set<String>>(emptySet())
    /** Keys ([PhoneNumbers.key]) of blocked numbers. */
    val blocked: StateFlow<Set<String>> = _blocked.asStateFlow()

    private val _messages = MutableSharedFlow<CommsMessage>(extraBufferCapacity = 8)
    val messages: SharedFlow<CommsMessage> = _messages.asSharedFlow()

    private val jobs = HashMap<String, Job>()

    init {
        scope.launch {
            _messageQuery.debounce(250).distinctUntilChanged().collect { q ->
                _messageResults.value = if (q.trim().length < 2) null else host.searchMessages(q.trim())
            }
        }
    }

    // --- Loading -------------------------------------------------------------------------------

    /** Loads everything and keeps it current until the caller's coroutine is cancelled. */
    suspend fun observe() {
        refresh()
        coroutineScope {
            launch { host.access.drop(1).collect { refresh() } }
            host.changes().debounce(400).collect { refresh() }
        }
    }

    private fun load(key: String, block: suspend () -> Unit) {
        jobs[key]?.cancel()
        jobs[key] = scope.launch { block() }
    }

    fun refresh() {
        val a = host.access.value
        load("contacts") { _contacts.value = if (a.contacts) host.contacts() else emptyList() }
        load("calls") { _calls.value = if (a.callLog) host.callLog() else emptyList() }
        load("conversations") { _conversations.value = if (a.sms) host.conversations() else emptyList() }
        if (host.canBlock) load("blocked") { _blocked.value = host.blockedNumbers().map { PhoneNumbers.key(it) }.toSet() }
        reloadThread()
        reloadDetail()
    }

    private fun withContact(r: CallRecord, idx: NameIndex): CallRecord {
        if (r.isPrivate) return r
        val c = idx.contact(r.number) ?: return r
        return r.copy(name = c.name, contactId = c.id, photoUri = c.photoUri ?: r.photoUri)
    }

    // --- Tabs, dialer ---------------------------------------------------------------------------

    fun selectTab(tab: CommsTab) {
        _tab.value = tab
        _selectedThreads.value = emptySet()
    }

    /** The Calls tab is on screen: missed calls count as seen. */
    fun callsSeen() {
        if (_calls.value.orEmpty().any { it.isNew && it.direction == CallDirection.Missed }) scope.launch { host.markMissedSeen() }
    }

    fun setFilter(filter: CallFilter) { _filter.value = filter }

    fun dialInput(ch: Char) {
        if (_dial.value.length < MAX_DIAL) _dial.value += ch
    }

    fun dialBackspace() { _dial.value = _dial.value.dropLast(1) }

    fun dialClear() { _dial.value = "" }

    fun setDial(text: String) {
        _dial.value = text.mapNotNull { ch -> PhoneNumbers.asciiDigit(ch) ?: ch.takeIf { it in "+*#,;" } }.joinToString("").take(MAX_DIAL)
    }

    /** Calls [number] because the user pressed call. */
    fun call(number: String): Boolean {
        val n = number.trim()
        if (n.isEmpty()) return false
        val ok = host.placeCall(n)
        if (!ok) _messages.tryEmit(CommsMessage.CallNotPlaced(n)) else if (PhoneNumbers.normalize(_dial.value) == PhoneNumbers.normalize(n)) dialClear()
        return ok
    }

    fun callVoicemail(): Boolean = host.voicemailNumber()?.let(::call) ?: false

    /** Fills the pad with the last number called (call pressed on an empty pad). */
    fun recallLast() {
        _calls.value.orEmpty().firstOrNull { it.direction == CallDirection.Outgoing && !it.isPrivate }?.let { setDial(it.number) }
    }

    // --- Navigation -----------------------------------------------------------------------------

    val page: CommsPage? get() = _pages.value.lastOrNull()

    private fun setPages(pages: List<CommsPage>) {
        val before = _pages.value.lastOrNull()
        saveDraft(before)
        _pages.value = pages
        val now = pages.lastOrNull()
        if (now != before) onTop(now)
    }

    fun push(page: CommsPage) = setPages(_pages.value + page)

    fun pop(): Boolean {
        if (_pages.value.isEmpty()) return false
        setPages(_pages.value.dropLast(1))
        return true
    }

    fun closeAll() = setPages(emptyList())

    private fun onTop(page: CommsPage?) {
        host.setVisibleThread((page as? CommsPage.Thread)?.threadId)
        // The draft of the page left behind was saved by setPages; pages without a composer start clean.
        if (draftKey(page) == null) _composer.value = Composer()
        when (page) {
            is CommsPage.Thread -> {
                _thread.value = ThreadView(page.threadId, page.recipients)
                _composer.value = drafts[draftKey(page)] ?: Composer()
                reloadThread(markRead = true)
            }
            is CommsPage.NewMessage -> _composer.value = drafts[draftKey(page)] ?: Composer()
            is CommsPage.ContactDetail -> {
                _detail.value = _contacts.value?.firstOrNull { it.id == page.contactId }
                reloadDetail()
            }
            else -> Unit
        }
        if (page !is CommsPage.Thread) _thread.value = null
    }

    private fun draftKey(page: CommsPage?): String? = when (page) {
        is CommsPage.Thread -> page.threadId?.toString() ?: page.recipients.joinToString(",")
        is CommsPage.NewMessage -> "new"
        else -> null
    }

    private fun saveDraft(page: CommsPage?) {
        val key = draftKey(page) ?: return
        val c = _composer.value
        if (c.text.isBlank() && c.attachments.isEmpty()) drafts.remove(key) else drafts[key] = c.copy(sending = false)
    }

    // --- Conversations --------------------------------------------------------------------------

    fun openThread(conversation: Conversation) = push(CommsPage.Thread(conversation.threadId, conversation.recipients))

    /** Opens the conversation with [addresses], starting one if there is none. */
    fun messageTo(addresses: List<String>, text: String = "") {
        val clean = addresses.map { it.trim() }.filter { it.isNotEmpty() }.distinct()
        if (clean.isEmpty()) {
            newMessage(text = text)
            return
        }
        scope.launch {
            val existing = _conversations.value?.firstOrNull { c ->
                c.recipients.size == clean.size && c.recipients.all { r -> clean.any { PhoneNumbers.same(it, r) || it.equals(r, true) } }
            }
            val id = existing?.threadId ?: host.threadFor(clean)
            push(CommsPage.Thread(id, existing?.recipients ?: clean))
            if (text.isNotEmpty()) setText(text)
        }
    }

    /** Something shared into Aura from another app: a new message with this text and these files. */
    fun shareIn(text: String, attachments: List<OutgoingAttachment>) {
        closeAll()
        selectTab(CommsTab.Messages)
        newMessage(text = text)
        attachments.take(MAX_ATTACHMENTS).forEach(::addAttachment)
    }

    fun newMessage(recipients: List<String> = emptyList(), text: String = "") {
        _recipients.value = recipients
        push(CommsPage.NewMessage)
        if (text.isNotEmpty()) setText(text)
    }

    fun addRecipient(address: String) {
        val a = address.trim()
        if (a.isEmpty() || _recipients.value.any { PhoneNumbers.same(it, a) || it.equals(a, true) }) return
        _recipients.value = _recipients.value + a
    }

    fun removeRecipient(address: String) { _recipients.value = _recipients.value - address }

    /** Contact numbers (and a typed number) matching what is typed in the recipient field. */
    fun recipientSuggestions(query: String): List<Pair<Contact?, String>> {
        val q = query.trim()
        if (q.isEmpty()) return emptyList()
        val out = ArrayList<Pair<Contact?, String>>()
        if (PhoneNumbers.isDialable(q) || q.contains('@')) out += null to q
        ContactSearch.filter(_contacts.value.orEmpty(), q).take(12).forEach { c -> c.phones.forEach { out += c to it.number } }
        return out.take(16)
    }

    private fun reloadThread(markRead: Boolean = false) {
        val t = _thread.value ?: return
        val id = t.threadId ?: return
        load("thread") {
            val list = host.messages(id, PAGE)
            if (_thread.value?.threadId == id) _thread.value = _thread.value?.copy(messages = list, hasOlder = list.size >= PAGE)
            if (markRead || list.any { !it.read && !it.outgoing }) host.markRead(id)
        }
    }

    fun loadOlder() {
        val t = _thread.value ?: return
        val id = t.threadId ?: return
        val first = t.messages?.firstOrNull() ?: return
        load("older") {
            val older = host.messages(id, PAGE, before = first.timestamp)
            _thread.value = _thread.value?.takeIf { it.threadId == id }?.let { it.copy(messages = older + it.messages.orEmpty(), hasOlder = older.size >= PAGE) }
        }
    }

    fun setText(text: String) { _composer.value = _composer.value.copy(text = text) }

    fun setSubject(subject: String?) { _composer.value = _composer.value.copy(subject = subject) }

    fun addAttachment(attachment: OutgoingAttachment) {
        val c = _composer.value
        if (c.attachments.size < MAX_ATTACHMENTS && c.attachments.none { it.uri == attachment.uri }) _composer.value = c.copy(attachments = c.attachments + attachment)
    }

    fun removeAttachment(attachment: OutgoingAttachment) { _composer.value = _composer.value.copy(attachments = _composer.value.attachments - attachment) }

    /** Sends the composer's message (the user pressed send). */
    fun send() {
        val page = page
        val recipients = when (page) {
            is CommsPage.Thread -> page.recipients
            is CommsPage.NewMessage -> _recipients.value
            else -> return
        }
        val c = _composer.value
        if (!c.canSend) return
        if (recipients.isEmpty()) {
            _messages.tryEmit(CommsMessage.SendFailed(SendFailure.NoRecipients))
            return
        }
        _composer.value = c.copy(sending = true)
        scope.launch {
            when (val r = host.send(recipients, c.text.trim(), c.attachments, c.subject?.takeIf { it.isNotBlank() })) {
                is SendResult.Queued -> {
                    _composer.value = Composer()
                    draftKey(page)?.let(drafts::remove)
                    if (page is CommsPage.NewMessage) {
                        val id = r.threadId ?: host.threadFor(recipients)
                        _recipients.value = emptyList()
                        _pages.value = _pages.value.dropLast(1)
                        push(CommsPage.Thread(id, recipients))
                    } else {
                        reloadThread()
                    }
                    load("conversations") { _conversations.value = host.conversations() }
                }
                is SendResult.Rejected -> {
                    _composer.value = c.copy(sending = false)
                    _messages.emit(CommsMessage.SendFailed(r.reason))
                }
            }
        }
    }

    /** Sends a failed message again, replacing the failed copy. */
    fun resend(message: Message) {
        val page = page as? CommsPage.Thread ?: return
        if (message.status != MessageStatus.Failed) return
        scope.launch {
            val attachments = message.attachments.map { OutgoingAttachment(it.uri, it.mime, it.name, it.size) }
            when (val r = host.send(page.recipients, message.body, attachments, message.subject)) {
                is SendResult.Queued -> { host.deleteMessage(message); reloadThread() }
                is SendResult.Rejected -> _messages.emit(CommsMessage.SendFailed(r.reason))
            }
        }
    }

    fun download(message: Message) {
        if (!host.downloadMms(message)) _messages.tryEmit(CommsMessage.DownloadFailed)
        reloadThread()
    }

    fun deleteMessage(message: Message) {
        scope.launch { if (host.deleteMessage(message)) reloadThread() }
    }

    fun toggleThread(threadId: Long) {
        val s = _selectedThreads.value
        _selectedThreads.value = if (threadId in s) s - threadId else s + threadId
    }

    fun clearThreadSelection() { _selectedThreads.value = emptySet() }

    /** Deletes [threadIds] (the user confirmed). */
    fun deleteConversations(threadIds: Collection<Long>) {
        if (threadIds.isEmpty()) return
        scope.launch {
            val n = host.deleteConversations(threadIds)
            _selectedThreads.value = emptySet()
            if ((page as? CommsPage.Thread)?.threadId in threadIds) pop()
            _conversations.value = host.conversations()
            _messages.emit(CommsMessage.Deleted(n))
        }
    }

    fun searchMessages(query: String) { _messageQuery.value = query }

    // --- Contacts -------------------------------------------------------------------------------

    fun searchContacts(query: String) { _contactQuery.value = query }

    fun openContact(id: Long) = push(CommsPage.ContactDetail(id))

    fun editContact(contact: Contact?) = push(CommsPage.ContactEdit(contact?.let(ContactDraft::from) ?: ContactDraft()))

    fun newContactWith(number: String) = push(CommsPage.ContactEdit(ContactDraft(phones = listOf(ContactPhone(number)))))

    private fun reloadDetail() {
        val p = page as? CommsPage.ContactDetail ?: return
        load("detail") { _detail.value = host.contact(p.contactId) ?: _contacts.value?.firstOrNull { it.id == p.contactId } }
    }

    fun saveContact(draft: ContactDraft) {
        if (!draft.isValid) return
        scope.launch {
            val id = host.saveContact(draft)
            if (id == null) {
                _messages.emit(CommsMessage.ContactSaveFailed)
                return@launch
            }
            _messages.emit(CommsMessage.ContactSaved)
            var stack = _pages.value.dropLast(1)
            if ((stack.lastOrNull() as? CommsPage.ContactDetail)?.contactId == draft.id) stack = stack.dropLast(1)
            setPages(stack + CommsPage.ContactDetail(id))
            load("contacts") { _contacts.value = host.contacts() }
        }
    }

    /** Deletes the contact (the user confirmed). */
    fun deleteContact(id: Long) {
        scope.launch {
            if (!host.deleteContact(id)) return@launch
            setPages(_pages.value.filterNot { (it is CommsPage.ContactDetail && it.contactId == id) || it is CommsPage.ContactEdit })
            _contacts.value = host.contacts()
            _messages.emit(CommsMessage.ContactDeleted)
        }
    }

    fun toggleStar(contact: Contact) {
        scope.launch {
            if (!host.setStarred(contact.id, !contact.starred)) return@launch
            _contacts.value = _contacts.value?.map { if (it.id == contact.id) it.copy(starred = !contact.starred) else it }
            if (_detail.value?.id == contact.id) _detail.value = _detail.value?.copy(starred = !contact.starred)
            load("contacts") { _contacts.value = host.contacts() }
        }
    }

    // --- Call history and blocking --------------------------------------------------------------

    fun openCallDetail(number: String) = push(CommsPage.CallDetail(number))

    /** All call-log entries for [number], newest first. */
    fun callsWith(number: String): List<CallRecord> =
        _calls.value.orEmpty().filter { !it.isPrivate && PhoneNumbers.same(it.number, number) }.map { withContact(it, index.value) }

    /** Deletes call-log entries (the user confirmed). */
    fun deleteCalls(ids: Collection<Long>) {
        if (ids.isEmpty()) return
        scope.launch {
            val n = host.deleteCalls(ids)
            _calls.value = host.callLog()
            _messages.emit(CommsMessage.Deleted(n))
        }
    }

    fun isBlocked(number: String): Boolean = PhoneNumbers.key(number) in _blocked.value

    fun setBlocked(number: String, block: Boolean) {
        scope.launch {
            val ok = if (block) host.block(number) else host.unblock(number)
            if (!ok) return@launch
            _blocked.value = host.blockedNumbers().map { PhoneNumbers.key(it) }.toSet()
            _messages.emit(if (block) CommsMessage.Blocked(number) else CommsMessage.Unblocked(number))
        }
    }

    /**
     * Opens a sub-page from a navigation argument ("dialer:123", "messages:+1…|text",
     * "contact:42", "thread:7" …). Returns true when the dial pad should open.
     */
    fun handle(argument: String): Boolean {
        val kind = argument.substringBefore(':')
        val value = argument.substringAfter(':', "")
        when (kind) {
            "dialer" -> { closeAll(); selectTab(CommsTab.Calls); if (value.isNotEmpty()) setDial(value); return true }
            "calls" -> { closeAll(); selectTab(CommsTab.Calls) }
            "contacts" -> { closeAll(); selectTab(CommsTab.Contacts); if (value.isNotEmpty()) searchContacts(value) }
            "favorites" -> { closeAll(); selectTab(CommsTab.Favorites) }
            "contact" -> value.toLongOrNull()?.let { closeAll(); selectTab(CommsTab.Contacts); openContact(it) }
            "messages" -> {
                closeAll(); selectTab(CommsTab.Messages)
                if (value.isNotEmpty()) {
                    val (to, text) = value.split('|', limit = 2).let { it[0] to it.getOrElse(1) { "" } }
                    messageTo(to.split(',', ';'), text)
                }
            }
            "thread" -> value.toLongOrNull()?.let { id ->
                closeAll(); selectTab(CommsTab.Messages)
                scope.launch {
                    val conv = _conversations.value?.firstOrNull { it.threadId == id } ?: host.conversations().also { _conversations.value = it }.firstOrNull { it.threadId == id }
                    if (conv != null) openThread(conv)
                }
            }
        }
        return false
    }

    companion object {
        const val PAGE = 120
        const val MAX_DIAL = 40
        const val MAX_ATTACHMENTS = 10
    }
}
