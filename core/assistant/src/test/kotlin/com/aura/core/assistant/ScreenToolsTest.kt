package com.aura.core.assistant

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.ScreenTools
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.AgentPrefs
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class ScreenToolsTest {
    private var prefs = AgentPrefs()
    private var lang = Lang.En
    private var draft: String? = null
    private var screen: () -> List<El> = ::chat
    private var top: String? = "Sara Ahmed"
    private val driver = FakeScreen({ "com.whatsapp" to "WhatsApp" }, { top }) { screen() }
    private val tools = ScreenTools(driver, { prefs }, { lang })

    private fun chat() = listOf(
        El("Button", "Navigate up"), El("Item", "Sara Ahmed · online"), El("Text", "Can you call me later?"),
        El("Field", draft ?: "Message", typed = draft, hint = "Message", type = { t, _ -> draft = t }), El("Button", "Send"),
    )

    private fun call(tool: String, vararg args: Pair<String, Any>) = AgentCall(tool, JsonObject(args.associate { (k, v) -> k to when (v) { is Int -> JsonPrimitive(v); is Boolean -> JsonPrimitive(v); else -> JsonPrimitive(v.toString()) } }))
    private fun run(c: AgentCall) = runBlocking { tools.run(c) }
    private fun out(c: AgentCall) = assertIs<ActionResult.Done>(run(c)).output.orEmpty()

    @Test
    fun `sending is asked about, with the words and the chat`() {
        out(call("read_screen"))
        assertEquals(Risk.Safe, tools.preview(call("type_text", "element" to 4, "text" to "On my way")).risk)
        out(call("type_text", "element" to 4, "text" to "On my way"))
        val p = tools.preview(call("tap", "element" to 5, "label" to "Send"))
        assertEquals(Risk.Sensitive, p.risk)
        assertEquals("Tap “Send” in WhatsApp to Sara Ahmed: “On my way”", p.summary)
        lang = Lang.Ar
        assertEquals("الضغط على «Send» في WhatsApp إلى Sara Ahmed: «On my way»", tools.preview(call("tap", "label" to "send")).summary)
    }

    @Test
    fun `a message that mentions a call is not a call button`() {
        out(call("read_screen"))
        assertEquals(Risk.Safe, tools.preview(call("tap", "label" to "Can you call me later?")).risk)
        screen = { listOf(El("Button", "Voice call"), El("Item", "Sara · can you send me the file please · 09:41"), El("Item", "Delete chat"), El("Button", "دفع الآن"), El("Button", "")) }
        out(call("read_screen"))
        assertEquals(listOf(Risk.Sensitive, Risk.Safe, Risk.Sensitive, Risk.Sensitive, Risk.Safe), (1..5).map { tools.preview(call("tap", "element" to it)).risk })
    }

    @Test
    fun `OK means what the question above it asks`() {
        screen = { listOf(El("Text", "Delete 3 photos?"), El("Button", "Cancel"), El("Button", "OK")) }
        out(call("read_screen"))
        assertEquals(Risk.Sensitive, tools.preview(call("tap", "label" to "OK")).risk)
        assertEquals(Risk.Safe, tools.preview(call("tap", "label" to "Cancel")).risk)
        screen = { listOf(El("Text", "Choose theme"), El("Checkbox", "Dark", "on"), El("Button", "OK")) }
        out(call("read_screen"))
        assertEquals(Risk.Safe, tools.preview(call("tap", "label" to "OK")).risk)
    }

    @Test
    fun `submitting a search is harmless, anything else is asked about`() {
        screen = { listOf(El("Field", "Search YouTube", hint = "Search YouTube", type = { _, _ -> })) }
        out(call("read_screen"))
        assertEquals(Risk.Safe, tools.preview(call("type_text", "text" to "lofi", "submit" to true)).risk)
        screen = { listOf(El("Field", "Reply…", hint = "Reply…", type = { _, _ -> })) }
        out(call("read_screen"))
        assertEquals(Risk.Sensitive, tools.preview(call("type_text", "text" to "Thanks", "submit" to true)).risk)
        prefs = prefs.copy(confirmEveryTap = true)
        assertEquals(Risk.Sensitive, tools.preview(call("type_text", "text" to "Thanks")).risk)
    }

    @Test
    fun `an element that moved is found by its text, one that is gone is refused`() {
        screen = { listOf(El("Button", "Camera"), El("Item", "Khaled"), El("Item", "Family")) }
        out(call("read_screen"))
        screen = { listOf(El("Text", "Archived"), El("Button", "Camera"), El("Item", "Sara"), El("Item", "Khaled"), El("Item", "Family")) }
        val moved = tools.preview(call("tap", "element" to 2, "label" to "Khaled"))
        assertEquals("4", moved.call.str("element"))
        assertTrue(out(moved.call).startsWith("Tapped [4] Item \"Khaled\".\nNow on screen:\nApp: WhatsApp (com.whatsapp)\n[1] Text \"Archived\""), driver.done.toString())
        assertEquals("nothing on screen says \"Omar\"; read the screen again", tools.preview(call("tap", "element" to 2, "label" to "Omar")).error)
        screen = { listOf(El("Button", "Follow"), El("Checkbox", "Follow", "off")) }
        assertEquals("several elements say \"Follow\" (1, 2); give the number too", tools.preview(call("tap", "label" to "Follow")).error)
    }

    @Test
    fun `a long text may be named by its beginning`() {
        val mail = "Unread · Lina Park · Contract draft · Hi, can you review section 4 before Thursday and tell me what you think?"
        var opened = false
        screen = { listOf(El("Button", "Search in mail"), El("Item", mail, tap = { opened = true }), El("Item", "Lina Park · Lunch? · 12:30")) }
        out(call("read_screen"))
        out(call("tap", "label" to "Unread · Lina Park · Contract draft · Hi, can…", "element" to 2))
        assertTrue(opened)
    }

    @Test
    fun `part of a long text is enough to name what shows it`() {
        screen = {
            listOf(
                El("Text", "Primary · 2 unread"), El("Item", "Unread · Noon Weekly · Big deals this week · Up to 60% off everything."),
                El("Item", "Unread · Lina Park · Contract draft · Hi, please check section 4 before you send it."), El("Item", "Khaled · typing"), El("Item", "Khaled"), El("Button", "Send"),
            )
        }
        out(call("read_screen"))
        fun found(vararg args: Pair<String, Any>) = tools.preview(call("tap", *args)).let { it.error ?: it.call.str("element") }
        assertEquals("3", found("label" to "Lina Park"))
        assertEquals("3", found("label" to "Lina Park", "element" to 1), "a wrong number gives way to the text")
        assertEquals("2", found("label" to "Unread · Noon Weekly · Big deals…", "element" to 2))
        assertEquals("5", found("label" to "khaled"), "the one that says just that comes first")
        assertEquals("6", found("label" to "Send", "element" to 3), "a mail that mentions sending is not the Send button")
        assertEquals("nothing on screen says \"Omar\"; read the screen again", found("label" to "Omar", "element" to 3))
    }

    @Test
    fun `text goes into the only field there is, never into a password`() {
        out(call("read_screen"))
        assertEquals("4", tools.preview(call("type_text", "element" to 2, "label" to "Sara Ahmed", "text" to "hi")).call.str("element"))
        screen = { listOf(El("Field", "", password = true, type = { _, _ -> })) }
        out(call("read_screen"))
        assertEquals("Luma does not type into password fields; ask the user to type it", tools.preview(call("type_text", "text" to "hunter2")).error)
        screen = { listOf(El("Text", "Welcome")) }
        out(call("read_screen"))
        assertEquals("there is no text field on screen; tap what opens one first", tools.preview(call("type_text", "text" to "hi")).error)
    }

    @Test
    fun `the user's limits hold`() {
        prefs = prefs.copy(blockedApps = listOf("com.whatsapp"))
        out(call("read_screen"))
        assertEquals("the user keeps Luma out of WhatsApp", tools.preview(call("tap", "label" to "Send")).error)
        prefs = AgentPrefs(screenControl = false)
        assertNotNull(tools.preview(call("read_screen")).error)
        assertNull(runBlocking { tools.now() })
        prefs = AgentPrefs()
        driver.available = false
        assertNotNull(tools.preview(call("tap", "label" to "Send")).error)
        assertNull(tools.preview(call("go_back")).error)
        assertIs<ActionResult.Failed>(run(call("read_screen")))
    }
}
