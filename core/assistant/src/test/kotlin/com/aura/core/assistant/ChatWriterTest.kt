package com.aura.core.assistant

import com.aura.core.assistant.agent.ChatWriter
import com.aura.core.assistant.agent.ChatWriter.Result
import kotlinx.coroutines.test.runTest
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** Luma writing in a chat app that offers other apps no way to do it. */
class ChatWriterTest {
    /** A chat app with a list of chats, a search and one text field per chat. */
    private class Messenger(vararg val names: String, var open: String? = null, val shows: (String) -> String? = { it }) {
        val sent = ArrayList<Pair<String, String>>()
        val drafts = HashMap<String, String>()
        var query: String? = null
        var listed = names.toList()
        var enter: (String) -> String = { it }

        val screen: FakeScreen = FakeScreen(
            app = { APP to "Chatty" },
            title = { open?.let(shows) ?: "Chatty" },
            goBack = { if (open != null) open = null else query = null },
        ) {
            val chat = open
            val search = query
            when {
                chat != null -> listOfNotNull(
                    El("Text", chat), El("Item", "Hello from yesterday"),
                    El("Field", drafts[chat] ?: "Message", typed = drafts[chat], hint = "Message", type = { t, _ -> drafts[chat] = t }),
                    if (drafts[chat] == null) El("Button", "Voice message") else El("Button", "Send", tap = { sent += chat to drafts.remove(chat)!! }),
                )
                search != null -> listOf(El("Field", search.ifEmpty { "Search" }, typed = search.ifEmpty { null }, hint = "Search", type = { t, _ -> query = t })) +
                    names.filter { search.isNotEmpty() && it.contains(search.substringAfterLast(' '), ignoreCase = true) }.map(::row)
                else -> listOf(El("Text", "Chatty"), El("Button", "Search", tap = { query = "" })) + listed.map(::row)
            }
        }

        private fun row(name: String) = El("Item", "$name · 10:24 · see you", tap = { open = enter(name) })
        val writer = ChatWriter(screen)
    }

    @Test fun aChatInTheListIsOpenedWrittenToAndTheMessageSent() = runTest {
        val app = Messenger("Omar", "Sara Ahmed", "Family ❤️")
        assertEquals(Result.Sent, app.writer.send(APP, "Sara Ahmed", "On my way"))
        assertEquals(listOf("Sara Ahmed" to "On my way"), app.sent)
        // A group goes by its name, whatever the user puts around it.
        app.open = null
        assertEquals(Result.Sent, app.writer.send(APP, "the family group", "I'll be late"))
        assertEquals("Family ❤️" to "I'll be late", app.sent.last())
    }

    @Test fun aChatFurtherDownIsFoundWithTheAppsSearch() = runTest {
        val app = Messenger("Omar", "Sara Ahmed", "Sara Ali").apply { listed = listOf("Omar") }
        assertEquals(Result.Sent, app.writer.send(APP, "Sara Ali", "hi"))
        assertEquals(listOf("Sara Ali" to "hi"), app.sent)
    }

    @Test fun theAppMayComeUpInAnotherChat() = runTest {
        val app = Messenger("Omar", "Sara Ahmed", open = "Omar")
        assertEquals(Result.Sent, app.writer.send(APP, "Sara Ahmed", "hi"))
        assertEquals(listOf("Sara Ahmed" to "hi"), app.sent)
    }

    @Test fun aChatThatOnlySoundsRightIsLeftForTheUserToSend() = runTest {
        val app = Messenger("Omar", "Family trip 2025")
        assertEquals(Result.Written("Family trip 2025"), app.writer.send(APP, "family group", "I'll be late"))
        assertTrue(app.sent.isEmpty())
        assertEquals("I'll be late", app.drafts["Family trip 2025"])
    }

    @Test fun nothingIsWrittenWhenTheChatIsNotTheirs() = runTest {
        // The list moved as it was tapped: another chat came up.
        val app = Messenger("Omar", "Sara Ahmed").apply { enter = { "Omar" } }
        assertEquals(Result.NoChat, app.writer.send(APP, "Sara Ahmed", "I love you"))
        assertTrue(app.sent.isEmpty() && app.drafts.isEmpty())
        assertEquals(Result.NoChat, Messenger("Omar").writer.send(APP, "Lina", "hi"))
    }

    @Test fun theUsersOwnDraftIsNotTouched() = runTest {
        val app = Messenger("Sara Ahmed").apply { drafts["Sara Ahmed"] = "Dear Sara, I've been meaning to" }
        assertEquals(Result.Draft("Sara Ahmed"), app.writer.send(APP, "Sara Ahmed", "hi"))
        assertEquals("Dear Sara, I've been meaning to", app.drafts["Sara Ahmed"])
        assertTrue(app.sent.isEmpty())
    }

    @Test fun aChatOpenedFromANumberIsKnownByTheTextInIt() = runTest {
        // The title may be a number or a nickname: the text the app filled in proves it is the one.
        val app = Messenger("+1 555 0002", open = "+1 555 0002").apply { drafts["+1 555 0002"] = "On my\nway" }
        assertEquals(Result.Sent, app.writer.sendInOpened(APP, "Sara Ahmed", "On my way", filled = true))
        assertEquals(1, app.sent.size)

        // The number has no account there, so the app stayed in the chat it was left in.
        val other = Messenger("Omar", open = "Omar")
        assertEquals(Result.NoChat, other.writer.sendInOpened(APP, "Sara Ahmed", "On my way", filled = true))
        assertEquals(Result.NoChat, other.writer.sendInOpened(APP, "Sara Ahmed", "On my way", filled = false))
        assertTrue(other.sent.isEmpty() && other.drafts.isEmpty())
        assertFalse(other.screen.done.any { it.startsWith("tap") })
    }

    @Test fun aSendButtonThatDoesNothingIsNotReportedAsSent() = runTest {
        var tapped = 0
        var typed: String? = null
        val screen = FakeScreen(app = { APP to "Chatty" }, title = { "Sara Ahmed" }) {
            listOf(El("Text", "Sara Ahmed"), El("Field", typed ?: "Message", typed = typed, hint = "Message", type = { t, _ -> typed = t }), El("Button", "", viewId = "$APP:id/send_btn", tap = { tapped++ }))
        }
        assertEquals(Result.Written("Sara Ahmed"), ChatWriter(screen).send(APP, "Sara Ahmed", "hi"))
        assertEquals(1, tapped)
    }

    private companion object { const val APP = "com.example.chatty" }
}
