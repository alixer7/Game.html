package com.aura.core.assistant.agent

import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Fuzzy
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.config.AgentPrefs
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * The tools that read and operate the app in front. A tap names what the model saw; if the screen
 * changed since, the element is found again by its text, and the tap is refused when that is not
 * possible rather than landing on whatever is there now. Password fields are never typed into.
 */
class ScreenTools(private val screen: ScreenDriver, private val prefs: () -> AgentPrefs, private val lang: () -> Lang) {
    private fun t(en: String, ar: String) = if (lang() == Lang.Ar) ar else en

    fun handles(tool: String): Boolean = tool in TOOLS

    // ---- Before it runs ---------------------------------------------------------------------------- //

    fun preview(c: AgentCall): AgentPreview {
        fun ok(summary: String, risk: Risk = Risk.Safe) = AgentPreview(c, risk, summary, voiceApprovable = true)
        fun bad(why: String) = AgentPreview(c, Risk.Safe, c.tool, error = why)
        return when (c.tool) {
            "go_back" -> ok(t("Press Back", "الرجوع"))
            "go_home" -> ok(t("Go home", "الذهاب إلى الرئيسية"))
            "wait" -> ok(t("Wait", "الانتظار"))
            "read_screen" -> gate()?.let(::bad) ?: ok(t("Read the screen", "قراءة الشاشة"))
            "scroll" -> (gate() ?: blocked())?.let(::bad) ?: ok(t("Scroll", "التمرير"))
            "tap", "long_press" -> {
                (gate() ?: blocked())?.let { return bad(it) }
                val (e, why) = resolve(c.int("element"), c.str("label"))
                // Looking it up may have read a screen of another app.
                (why ?: blocked())?.let { return bad(it) }
                val view = screen.latest()
                val ask = ScreenCaution.tap(e!!, view)
                val name = quote(e.label.ifBlank { t("a button without a name", "زر بلا اسم") })
                val summary = (if (c.tool == "tap") t("Tap $name", "الضغط على $name") else t("Press and hold $name", "الضغط مطولًا على $name")) +
                    view?.app?.let { t(" in $it", " في $it") }.orEmpty() + if (ask) sending(view, e) else ""
                pinned(c, e, summary, ask)
            }
            "type_text" -> {
                (gate() ?: blocked())?.let { return bad(it) }
                val (e, why) = field(c)
                (why ?: blocked())?.let { return bad(it) }
                if (e!!.password) return bad("Luma does not type into password fields; ask the user to type it")
                val submit = c.bool("submit") == true
                val summary = t("Type ${quote(c.str("text").orEmpty())}", "كتابة ${quote(c.str("text").orEmpty())}") + screen.latest()?.app?.let { t(" in $it", " في $it") }.orEmpty() + if (submit) t(" and press Enter", " ثم الضغط على إدخال") else ""
                pinned(c, e, summary, submit && ScreenCaution.submit(e))
            }
            else -> bad("unknown tool ${c.tool}")
        }
    }

    /** The call with its element's number and text as they are now, so that is what the user approves. */
    private fun pinned(c: AgentCall, e: ScreenElement, summary: String, ask: Boolean): AgentPreview {
        val args = LinkedHashMap(c.args)
        args["element"] = JsonPrimitive(e.number)
        if (e.label.isBlank()) args.remove("label") else args["label"] = JsonPrimitive(e.label)
        return AgentPreview(c.copy(args = JsonObject(args)), if (ask || prefs().confirmEveryTap) Risk.Sensitive else Risk.Safe, summary, voiceApprovable = true)
    }

    /** What a tap on Send is about to send, and to whom. */
    private fun sending(view: ScreenView?, tapped: ScreenElement): String {
        val typed = view?.elements?.lastOrNull { it.typed != null && !ScreenCaution.isSearch(it) }?.typed ?: return ""
        val to = view.title?.takeIf { it != view.app && it != tapped.label }?.let { t(" to $it", " إلى $it") }.orEmpty()
        return "$to: ${quote(typed, 200)}"
    }

    // ---- Running ------------------------------------------------------------------------------------- //

    suspend fun run(c: AgentCall): ActionResult = when (c.tool) {
        "read_screen" -> gate()?.let(::fail) ?: screen.read()?.let { ActionResult.Done(output = it.text) } ?: fail("the screen can't be read right now")
        "tap", "long_press" -> {
            val (e, why) = resolve(c.int("element"), c.str("label"))
            if (e == null) fail(why!!)
            else shown(screen.tap(e, long = c.tool == "long_press"), "${if (c.tool == "tap") "Tapped" else "Long-pressed"} ${describe(e)}.")
        }
        "type_text" -> {
            val (e, why) = field(c)
            if (e == null) fail(why!!) else shown(screen.type(e, c.str("text").orEmpty(), c.bool("submit") == true), "Typed into ${describe(e)}.")
        }
        "scroll" -> {
            val direction = c.str("direction") ?: "down"
            shown(screen.scroll(direction, c.int("element")?.let { resolve(it, null).first }), "Scrolled $direction.")
        }
        "go_back" -> done(screen.back(), "Pressed Back.")
        "go_home" -> done(screen.home(), "Went to the home screen.")
        "wait" -> {
            delay((c.int("seconds") ?: 2).coerceIn(1, 10) * 1000L)
            ActionResult.Done(output = "Waited.")
        }
        else -> fail("unknown tool ${c.tool}")
    }

    /** What is on screen once it has settled; null when Luma can't or may not see it. */
    suspend fun now(): String? = if (gate() == null) screen.settled()?.text else null

    private fun fail(why: String) = ActionResult.Failed(FailReason.Error, output = why)

    private fun done(o: ScreenDriver.Outcome, what: String): ActionResult = when (o) {
        is ScreenDriver.Outcome.Done -> ActionResult.Done(output = listOfNotNull(what, o.note).joinToString(" "))
        is ScreenDriver.Outcome.Refused -> fail(o.reason)
    }

    /** With the screen it led to, which saves the model asking for it. */
    private suspend fun shown(o: ScreenDriver.Outcome, what: String): ActionResult {
        val r = done(o, what) as? ActionResult.Done ?: return fail((o as ScreenDriver.Outcome.Refused).reason)
        return r.copy(output = r.output + screen.settled()?.let { "\nNow on screen:\n${it.text}" }.orEmpty())
    }

    // ---- What a call means ------------------------------------------------------------------------------- //

    /** Why the screen can't be worked at all right now, or null. */
    private fun gate(): String? = when {
        !prefs().screenControl -> "screen control is off; the user can turn it on in Luma's settings"
        !screen.available -> "the accessibility service is off; the user can turn it on in Luma's settings, under Abilities"
        else -> null
    }

    private fun blocked(): String? = screen.latest()?.takeIf { it.packageName in prefs().blockedApps }?.let { "the user keeps Luma out of ${it.app ?: it.packageName}" }

    /**
     * The element meant by a [number] of the latest reading and the [label] it had there: that one
     * while it still says so, otherwise the one that says it now. Null with the reason when neither.
     */
    private fun resolve(number: Int?, label: String?): Pair<ScreenElement?, String?> {
        if (number == null && label == null) return null to "say which element: give its label or number from the screen"
        val view = screen.latest() ?: screen.read() ?: return null to "the screen can't be read right now"
        number?.let { view.elements.getOrNull(it - 1) }?.let { e ->
            screen.labelNow(e)?.let { shown ->
                val fits = if (label == null) SAME else likeness(shown, label)
                // The number of a message that has "send" in it, given for the Send button: the text decides.
                if (fits == SAME || fits > 0 && view.elements.none { likeness(it.label, label!!) == SAME }) return e to null
            }
        }
        if (label == null) return null to "element $number is not on screen any more; read the screen again"
        val now = screen.read() ?: return null to "the screen can't be read right now"
        val best = now.elements.maxOfOrNull { likeness(it.label, label) } ?: 0
        val matches = if (best == 0) emptyList() else now.elements.filter { likeness(it.label, label) == best }
        return when {
            matches.isEmpty() -> null to "nothing on screen says \"$label\"; read the screen again"
            matches.size == 1 -> matches[0] to null
            else -> (matches.firstOrNull { it.number == number } ?: matches[0].takeIf { m -> matches.all { it.role == m.role && it.label == m.label } })
                ?.let { it to null } ?: (null to "several elements say \"$label\" (${matches.take(4).joinToString { it.number.toString() }}); give the number too")
        }
    }

    /** The text field a call names, or the only one there is. */
    private fun field(c: AgentCall): Pair<ScreenElement?, String?> {
        val named = if (c.int("element") == null && c.str("label") == null) null else resolve(c.int("element"), c.str("label"))
        named?.first?.takeIf { it.editable }?.let { return it to null }
        val fields = (screen.latest() ?: screen.read())?.elements.orEmpty().filter { it.editable }
        return when {
            // It named a label beside the field, or something else altogether.
            fields.size == 1 -> fields[0] to null
            fields.isEmpty() -> null to "there is no text field on screen; tap what opens one first"
            named != null -> null to (named.second ?: "${describe(named.first!!)} is not a text field; the text fields are ${fields.joinToString(transform = ::describe)}")
            else -> null to "there are several text fields: ${fields.joinToString(transform = ::describe)}; give the number"
        }
    }

    private fun quote(s: String, max: Int = 60) = if (lang() == Lang.Ar) "«${s.take(max)}»" else "“${s.take(max)}”"

    companion object {
        private val TOOLS = setOf("read_screen", "tap", "long_press", "type_text", "scroll", "go_back", "go_home", "wait")

        private const val SAME = 4

        fun describe(e: ScreenElement): String = "[${e.number}] ${e.role}" + if (e.label.isEmpty()) "" else " \"${e.label}\""

        /**
         * How well what an element says now fits what a model calls it, or 0. Lists often show a
         * sender, a subject and a preview as one text, of which models name the part that matters.
         */
        private fun likeness(shown: String, called: String): Int {
            val x = TextNormalizer.normalize(shown)
            val y = TextNormalizer.normalize(called.trimEnd('…', '.'))
            if (x.isEmpty() || y.isEmpty()) return if (x == y) SAME else 0
            return when {
                x == y -> SAME
                x.startsWith(y) || " $y " in " $x " -> 3
                Fuzzy.score(y, x) >= 0.85f -> 2
                " $x " in " $y " -> 1
                else -> 0
            }
        }
    }
}
