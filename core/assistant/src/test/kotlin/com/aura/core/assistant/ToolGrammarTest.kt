package com.aura.core.assistant

import com.aura.core.assistant.agent.ScreenElement
import com.aura.core.assistant.agent.ScreenView
import com.aura.core.assistant.brain.BrainTools
import com.aura.core.assistant.brain.ToolGrammar
import com.aura.core.assistant.provider.ToolCall
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** What the on-device model can answer at all, asked of the grammar its answers are held to. */
class ToolGrammarTest {
    private class On(
        override val number: Int, override val role: String, override val label: String, override val editable: Boolean = false,
        override val scrollable: Boolean = false, override val state: List<String> = emptyList(), override val password: Boolean = false,
    ) : ScreenElement {
        override val typed: String? = null
        override val hint: String? = null
        override val viewId: String? = null
    }

    private val chat = listOf(
        On(1, "Button", "Navigate up"), On(2, "List", "", scrollable = true), On(3, "Item", "He said \"ok\" \\ (fine)"), On(4, "Field", "Message", editable = true),
        On(5, "Button", "إرسال", state = listOf("disabled")),
        On(6, "Item", "Unread · Lina Park · Contract draft · Hi, can you review section 4 before Thursday and tell me what you think?"), On(7, "Field", "PIN", editable = true, password = true),
    )
    private val listing = "done: opened\nNow on screen:\n" + ScreenView.listing("WhatsApp", "com.whatsapp", chat, more = true)

    private fun grammar(screen: String? = null, vararg spent: String) = Gbnf(
        ToolGrammar.build(BrainTools.all, screen = screen?.let(ScreenView::listed), spent = spent.map { call(it) }),
    )

    private fun call(json: String) = Json.parseToJsonElement(json).jsonObject.let { ToolCall("x", it.getValue("tool").toString().trim('"'), it.getValue("args").jsonObject) }
    private fun does(tool: String, args: String, thought: String = "next") = """{"thought": "$thought", "tool": "$tool", "args": $args, "done": false}"""

    @Test fun aListingIsReadBackAsItWasWritten() {
        val back = ScreenView.listed(listing)!!
        assertEquals(chat.map { Triple(it.number, it.label, it.scrollable) }, back.map { Triple(it.number, it.label, it.scrollable) })
        // A hidden password field is left to the user.
        assertEquals(listOf(4), back.filter { it.field }.map { it.number })
        assertNull(ScreenView.listed("RESULT: 3 reminders\n[1] call mum"))
        assertEquals(emptyList(), ScreenView.listed(ScreenView.listing("Maps", "com.maps", emptyList())))
    }

    @Test fun anythingBrainToolsShowsAsAnExampleCanBeAnswered() {
        for (e in BrainTools.examples) {
            var screen: String? = null
            for (t in e.turns) {
                if (t.startsWith("RESULT")) { screen = t.replace("Now on screen:\n", "Now on screen:\nApp: Amazon (com.amazon)\n"); continue }
                assertTrue(grammar(screen?.takeIf { "on screen:" in it }).accepts(t), t)
            }
        }
    }

    @Test fun nothingCanBeTappedBeforeTheScreenHasBeenSeen() {
        val blind = grammar()
        assertFalse(blind.accepts(does("tap", """{"label": "Send", "element": 5}""")))
        assertFalse(blind.accepts(does("type_text", """{"text": "hi", "label": "Message", "element": 4, "submit": null}""")))
        assertTrue(blind.accepts(does("read_screen", "{}")))
        assertTrue(blind.accepts("""{"thought": "", "reply": "مرحبا"}"""))
    }

    @Test fun onlyWhatIsListedCanBeNamedAndByItsOwnNumber() {
        val g = grammar(listing)
        assertTrue(g.accepts(does("tap", """{"label": "إرسال", "element": 5}""")))
        assertTrue(g.accepts(does("tap", """{"label": "He said \"ok\" \\ (fine)", "element": 3}""")))
        assertTrue(g.accepts(does("tap", """{"label": null, "element": 2}""")))
        assertFalse(g.accepts(does("tap", """{"label": "إرسال", "element": 3}""")))
        assertFalse(g.accepts(does("tap", """{"label": "Post", "element": 5}""")))
        // Text goes into text fields, a password only the user knows into none.
        assertTrue(g.accepts(does("type_text", """{"text": "On my way", "label": "Message", "element": 4, "submit": true}""")))
        assertFalse(g.accepts(does("type_text", """{"text": "On my way", "label": "Navigate up", "element": 1, "submit": true}""")))
        assertFalse(g.accepts(does("type_text", """{"text": "1234", "label": "PIN", "element": 7, "submit": true}""")))
        // Long texts are named by their beginning.
        assertTrue(g.accepts(does("tap", """{"label": "Unread · Lina Park · Contract draft · Hi, can…", "element": 6}""")))
        // Scrolling takes a list or no element.
        assertTrue(g.accepts(does("scroll", """{"direction": "down", "element": 2}""")))
        assertTrue(g.accepts(does("scroll", """{"direction": "down", "element": null}""")))
        assertFalse(g.accepts(does("scroll", """{"direction": "down", "element": 3}""")))
    }

    @Test fun whatLedNowhereTwiceCannotBeAskedForAgain() {
        val g = grammar(listing, does("tap", """{"label": "Navigate up", "element": 1}"""), does("read_messages", """{"who": "Work", "count": null}"""))
        assertFalse(g.accepts(does("tap", """{"label": "Navigate up", "element": 1}""")))
        assertTrue(g.accepts(does("tap", """{"label": "إرسال", "element": 5}""")))
        assertFalse(g.accepts(does("read_messages", """{"who": "Work", "count": 3}""")))
        assertTrue(g.accepts(does("open_app", """{"name": "WhatsApp"}""")))
        // A tool with nothing left to name is gone altogether.
        val typed = grammar(listing, does("type_text", """{"text": "a", "label": "Message", "element": 4, "submit": null}"""))
        assertFalse(typed.accepts(does("type_text", """{"text": "b", "label": "Message", "element": 4, "submit": null}""")))
    }

    @Test fun answersCannotRunAwayInTheThought() {
        val g = grammar()
        assertTrue(g.accepts("""{"thought": "${"a".repeat(120)}", "reply": "x"}"""))
        assertFalse(g.accepts("""{"thought": "${"a".repeat(121)}", "reply": "x"}"""))
        assertFalse(g.accepts("""{"thought": "a", "tool": "fly", "args": {}, "done": true}"""))
        assertFalse(g.accepts("""{"thought": "a", "tool": "set_timer", "args": {"seconds": "ten"}, "done": true}"""))
    }
}
