package com.aura.feature.comms

import com.aura.core.comms.CallDirection
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.MessageStatus
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.data.ConfigStore
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.CommsPrefs
import com.aura.core.model.config.CommsTab
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runTest
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class CommsControllerTest {
    @get:Rule val tmp = TemporaryFolder()
    private val storeScope = CoroutineScope(SupervisorJob())
    private var controllerScope: CoroutineScope? = null
    @After fun tearDown() { controllerScope?.cancel(); storeScope.cancel() }

    private lateinit var host: FakeCommsHost

    private fun TestScope.controller(prefs: CommsPrefs = CommsPrefs(), full: Boolean = true): CommsController {
        host = FakeCommsHost(full)
        val dispatcher = StandardTestDispatcher(testScheduler)
        val scope = CoroutineScope(SupervisorJob() + dispatcher).also { controllerScope = it }
        val store = ConfigStore(tmp.newFolder("config"), storeScope, defaults = { AuraConfig(comms = prefs) })
        return CommsController(store, host, scope, compute = dispatcher).also { it.refresh() }
    }

    private fun TestScope.events(c: CommsController): MutableList<CommsMessage> {
        val list = mutableListOf<CommsMessage>()
        controllerScope!!.launch { c.messages.collect { list += it } }
        testScheduler.runCurrent() // subscribe before anything is emitted
        return list
    }

    @Test fun callLogGroupsRepeatsAndFiltersMissed() = runTest {
        val c = controller(); advanceUntilIdle()
        val groups = assertNotNull(c.callGroups.value)
        val ben = groups.first { it.latest.name == "Ben Carter" }
        assertEquals(2, ben.count, "two missed calls in a row from one number are one row")
        assertEquals(7, groups.size)
        c.setFilter(CallFilter.Missed); advanceUntilIdle()
        assertEquals(listOf("Ben Carter"), c.callGroups.value!!.map { it.latest.name })
        c.callsSeen(); advanceUntilIdle()
        assertEquals(1, host.missedSeen)
    }

    @Test fun ungroupedLogKeepsEveryCall() = runTest {
        val c = controller(CommsPrefs(groupCallLog = false)); advanceUntilIdle()
        assertEquals(8, c.callGroups.value!!.size)
    }

    @Test fun dialPadFindsContactsByLettersAndNumberAndCallsOnlyWhenAsked() = runTest {
        val c = controller(); advanceUntilIdle()
        "2362".forEach(c::dialInput); advanceUntilIdle() // B-E-N-C
        assertEquals("Ben Carter", c.dialMatches.value.first().name)
        assertTrue(host.placedCalls.isEmpty(), "typing never calls")
        c.setDial("+971 50-123"); advanceUntilIdle()
        assertEquals("+97150123", c.dial.value)
        assertEquals("Amira Haddad", c.dialMatches.value.first().name)
        assertTrue(c.call(c.dialMatches.value.first().number))
        assertEquals(listOf("+971501234567"), host.placedCalls)
    }

    @Test fun aRefusedCallSaysSoAndKeepsTheDigits() = runTest {
        val c = controller(); advanceUntilIdle()
        val events = events(c)
        host.callAllowed = false
        c.setDial("5551234")
        assertFalse(c.call("5551234")); advanceUntilIdle()
        assertEquals("5551234", c.dial.value)
        assertIs<CommsMessage.CallNotPlaced>(events.single())
    }

    @Test fun emptyPadRecallsTheLastNumberDialled() = runTest {
        val c = controller(); advanceUntilIdle()
        c.recallLast()
        assertEquals("+18005550199", c.dial.value)
    }

    @Test fun messageToAKnownNumberOpensItsConversationAndSendingAppends() = runTest {
        val c = controller(); advanceUntilIdle()
        c.messageTo(listOf("0501234567"), "On my way"); advanceUntilIdle()
        val page = assertIs<CommsPage.Thread>(c.page)
        assertEquals(10L, page.threadId, "a national number matches the stored international one")
        assertEquals("On my way", c.composer.value.text)
        assertEquals(10L, host.shownThread)
        assertTrue(10L in host.markedRead, "opening an unread conversation marks it read")
        c.send(); advanceUntilIdle()
        assertEquals(listOf("+971501234567") to "On my way", host.sent.single().let { it.first to it.second })
        assertEquals("", c.composer.value.text)
        assertEquals(MessageStatus.Sending, c.thread.value!!.messages!!.last().status)
    }

    @Test fun newMessageBecomesAThreadAfterSending() = runTest {
        val c = controller(); advanceUntilIdle()
        c.newMessage()
        c.addRecipient("+447700900123")
        c.addRecipient("+44 7700 900123")
        assertEquals(1, c.newRecipients.value.size, "the same number twice is one recipient")
        c.setText("Hello there")
        c.addAttachment(OutgoingAttachment("content://media/1", "image/jpeg", "a.jpg", 1000))
        assertTrue(c.composer.value.isMms)
        c.send(); advanceUntilIdle()
        val page = assertIs<CommsPage.Thread>(c.page)
        assertEquals(listOf("+447700900123"), page.recipients)
        assertEquals(1, c.pages.value.size, "the new-message page is replaced, not stacked")
        assertEquals(1, host.sent.single().third.size)
    }

    @Test fun sharedTextAndFilesStartANewMessageWithoutSending() = runTest {
        val c = controller(); advanceUntilIdle()
        c.selectTab(CommsTab.Contacts)
        val photo = OutgoingAttachment("content://media/7", "image/png", "7.png", 10)
        c.shareIn("Look at this", listOf(photo, photo, OutgoingAttachment("content://media/8", "video/mp4", "8.mp4", 20)))
        assertEquals(CommsTab.Messages, c.tab.value)
        assertIs<CommsPage.NewMessage>(c.page)
        assertEquals("Look at this", c.composer.value.text)
        assertEquals(2, c.composer.value.attachments.size, "the same file shared twice is attached once")
        advanceUntilIdle()
        assertTrue(host.sent.isEmpty(), "nothing is sent until the user picks recipients and presses send")
    }

    @Test fun aRejectedSendKeepsTheTextAndExplains() = runTest {
        val c = controller(); advanceUntilIdle()
        val events = events(c)
        host.sendResult = SendResult.Rejected(SendFailure.TooLarge)
        c.messageTo(listOf("+14155550123")); advanceUntilIdle()
        c.setText("Big file"); c.send(); advanceUntilIdle()
        assertEquals("Big file", c.composer.value.text)
        assertFalse(c.composer.value.sending)
        assertEquals<CommsMessage>(CommsMessage.SendFailed(SendFailure.TooLarge), events.single())
    }

    @Test fun draftsStayWithTheirConversation() = runTest {
        val c = controller(); advanceUntilIdle()
        c.messageTo(listOf("+14155550123")); advanceUntilIdle()
        c.setText("half a thought")
        c.pop()
        assertEquals("", c.composer.value.text)
        assertNull(host.shownThread)
        c.messageTo(listOf("+14155550123")); advanceUntilIdle()
        assertEquals("half a thought", c.composer.value.text)
    }

    @Test fun failedMessagesAreResentAndReplaced() = runTest {
        val c = controller(); advanceUntilIdle()
        c.messageTo(listOf("+14155550123")); advanceUntilIdle()
        val failed = c.thread.value!!.messages!!.first { it.status == MessageStatus.Failed }
        c.resend(failed); advanceUntilIdle()
        assertEquals(failed.body, host.sent.single().second)
        assertTrue(failed.id in host.deletedMessages)
    }

    @Test fun deletingConversationsReportsHowMany() = runTest {
        val c = controller(); advanceUntilIdle()
        val events = events(c)
        c.toggleThread(11); c.toggleThread(12)
        assertEquals(setOf(11L, 12L), c.selectedThreads.value)
        c.deleteConversations(c.selectedThreads.value); advanceUntilIdle()
        assertEquals(listOf(11L, 12L), host.deletedThreads)
        assertTrue(c.selectedThreads.value.isEmpty())
        assertEquals<CommsMessage>(CommsMessage.Deleted(2), events.single())
        assertEquals(listOf(10L, 13L), c.conversations.value!!.map { it.threadId }.sorted())
    }

    @Test fun searchWaitsForTypingToPause() = runTest {
        val c = controller(); advanceUntilIdle()
        c.searchMessages("gal"); advanceTimeBy(100)
        assertNull(c.messageResults.value)
        advanceUntilIdle()
        assertEquals(listOf(1L), c.messageResults.value!!.map { it.id })
    }

    @Test fun savingAContactOpensItAndEditingReplacesTheOldPages() = runTest {
        val c = controller(); advanceUntilIdle()
        val events = events(c)
        c.newContactWith("+15551230000")
        val draft = assertIs<CommsPage.ContactEdit>(c.page).draft
        c.saveContact(draft.copy(name = "Nora Lane")); advanceUntilIdle()
        val detail = assertIs<CommsPage.ContactDetail>(c.page)
        assertEquals(1, c.pages.value.size)
        assertEquals("Nora Lane", c.contacts.value!!.first { it.id == detail.contactId }.name)
        c.editContact(c.contacts.value!!.first { it.id == detail.contactId })
        c.saveContact(ContactDraft(id = detail.contactId, name = "Nora Lane-Hart", phones = listOf(ContactPhone("+15551230000")))); advanceUntilIdle()
        assertEquals(listOf<CommsPage>(CommsPage.ContactDetail(detail.contactId)), c.pages.value)
        assertEquals(listOf<CommsMessage>(CommsMessage.ContactSaved, CommsMessage.ContactSaved), events)
    }

    @Test fun deletingAContactClosesItsPages() = runTest {
        val c = controller(); advanceUntilIdle()
        c.openContact(5); c.editContact(c.contacts.value!!.first { it.id == 5L })
        c.deleteContact(5); advanceUntilIdle()
        assertTrue(c.pages.value.isEmpty())
        assertTrue(c.contacts.value!!.none { it.id == 5L })
    }

    @Test fun starringMovesAContactIntoFavorites() = runTest {
        val c = controller(); advanceUntilIdle()
        assertFalse(c.favorites.value!!.any { it.name == "Emma Rossi" })
        c.toggleStar(c.contacts.value!!.first { it.name == "Emma Rossi" }); advanceUntilIdle()
        assertTrue(c.favorites.value!!.any { it.name == "Emma Rossi" })
    }

    @Test fun blockingIsRememberedByNumber() = runTest {
        val c = controller(); advanceUntilIdle()
        c.setBlocked("+18005550199", true); advanceUntilIdle()
        assertTrue(c.isBlocked("18005550199"))
        c.setBlocked("+18005550199", false); advanceUntilIdle()
        assertFalse(c.isBlocked("+18005550199"))
    }

    @Test fun navigationArgumentsOpenTheRightPlace() = runTest {
        val c = controller(); advanceUntilIdle()
        assertTrue(c.handle("dialer:0501234567"))
        assertEquals(CommsTab.Calls, c.tab.value)
        assertEquals("0501234567", c.dial.value)
        assertFalse(c.handle("messages:+14155550123|See you at 8")); advanceUntilIdle()
        assertEquals(CommsTab.Messages, c.tab.value)
        assertEquals(11L, assertIs<CommsPage.Thread>(c.page).threadId)
        assertEquals("See you at 8", c.composer.value.text)
        c.handle("contact:4")
        assertEquals(listOf<CommsPage>(CommsPage.ContactDetail(4)), c.pages.value)
        c.handle("thread:12"); advanceUntilIdle()
        assertEquals(12L, assertIs<CommsPage.Thread>(c.page).threadId)
    }

    @Test fun withoutPermissionsNothingIsReadButTheScreenStillWorks() = runTest {
        val c = controller(full = false); advanceUntilIdle()
        assertEquals(emptyList<com.aura.core.comms.Contact>(), c.contacts.value)
        assertEquals(emptyList<com.aura.core.comms.CallGroup>(), c.callGroups.value)
        assertEquals(emptyList<com.aura.core.comms.Conversation>(), c.conversations.value)
        host.accessState.value = host.accessState.value.copy(contacts = true)
        c.refresh(); advanceUntilIdle()
        assertEquals(7, c.contacts.value!!.size)
    }

    @Test fun callDetailListsEveryCallWithTheNumber() = runTest {
        val c = controller(); advanceUntilIdle()
        val calls = c.callsWith("4155550123")
        assertEquals(2, calls.size)
        assertTrue(calls.all { it.direction == CallDirection.Missed })
        c.deleteCalls(calls.map { it.id }); advanceUntilIdle()
        assertTrue(c.callsWith("4155550123").isEmpty())
    }
}
