package com.aura.core.assistant

import com.aura.core.assistant.agent.ScreenDriver
import com.aura.core.assistant.agent.ScreenDriver.Outcome
import com.aura.core.assistant.agent.ScreenElement
import com.aura.core.assistant.agent.ScreenView

/** Something on a pretend screen; [type] makes it a text field. */
class El(
    val role: String,
    val label: String,
    vararg val state: String,
    val typed: String? = null,
    val hint: String? = null,
    val viewId: String? = null,
    val password: Boolean = false,
    val scrolls: Boolean = false,
    val type: ((text: String, submit: Boolean) -> Unit)? = null,
    val tap: (() -> Unit)? = null,
)

/** A pretend app in front: [elements] is asked for what it shows each time it is read. */
class FakeScreen(
    val app: () -> Pair<String, String>,
    val title: () -> String? = { null },
    val goBack: () -> Unit = {},
    val goHome: () -> Unit = {},
    val elements: () -> List<El>,
) : ScreenDriver {
    class Shown(override val number: Int, val el: El) : ScreenElement {
        override val role get() = el.role
        override val label get() = el.label
        override val editable get() = el.type != null
        override val password get() = el.password
        override val scrollable get() = el.scrolls
        override val typed get() = el.typed
        override val hint get() = el.hint
        override val viewId get() = el.viewId
        override val state get() = el.state.toList()
    }

    class View(override val packageName: String, override val app: String, override val elements: List<Shown>, override val title: String?) : ScreenView {
        override val text get() = ScreenView.listing(app, packageName, elements)
    }

    /** What was done to it, newest last: "tap Send", "type hello", "back". */
    val done = ArrayList<String>()
    private var last: View? = null

    override var available = true
    override fun latest(): View? = last
    override fun read(): View? = if (!available) null else app().let { (pkg, name) -> View(pkg, name, elements().mapIndexed { i, e -> Shown(i + 1, e) }, title()) }.also { last = it }
    override suspend fun settled(maxMs: Long): View? = read()

    override fun labelNow(e: ScreenElement): String? = elements().getOrNull(e.number - 1)?.takeIf { it.role == e.role }?.label

    override suspend fun tap(e: ScreenElement, long: Boolean): Outcome {
        done += (if (long) "hold " else "tap ") + e.label
        (e as Shown).el.tap?.invoke()
        return Outcome.Done()
    }

    override suspend fun type(e: ScreenElement, text: String, submit: Boolean): Outcome {
        done += (if (submit) "submit " else "type ") + text
        val type = (e as Shown).el.type ?: return Outcome.Refused("element ${e.number} is not a text field")
        type(text, submit)
        return Outcome.Done(if (submit) "Pressed the keyboard's action key." else null)
    }

    override suspend fun scroll(direction: String, e: ScreenElement?): Outcome {
        done += "scroll $direction"
        return if (elements().any { it.scrolls }) Outcome.Done() else Outcome.Refused("nothing here scrolls $direction")
    }

    override suspend fun back(): Outcome { done += "back"; goBack(); return Outcome.Done() }
    override suspend fun home(): Outcome { done += "home"; goHome(); return Outcome.Done() }
}
