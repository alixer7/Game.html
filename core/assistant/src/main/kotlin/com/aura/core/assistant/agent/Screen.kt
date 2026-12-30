package com.aura.core.assistant.agent

/** An element on the screen of the app in front. */
interface ScreenElement {
    /** Its place in the listing it came from, counted from 1. */
    val number: Int
    /** "Button", "Item", "Text", "Field", "Switch", "Checkbox", "Tab", "Image" or "List". */
    val role: String
    val label: String
    val editable: Boolean
    val password: Boolean
    val scrollable: Boolean
    /** What a text field holds; null when it is empty, and for everything else. */
    val typed: String?
    /** What an empty text field says is wanted in it. */
    val hint: String?
    /** The app's own name for it ("com.whatsapp:id/send"), when the app tells. */
    val viewId: String?
    /** "on", "off", "selected", "disabled": how it stands now. */
    val state: List<String>
}

/** What the app in front shows. */
interface ScreenView {
    val packageName: String?
    val app: String?
    val elements: List<ScreenElement>
    /** What the top bar says ("Sara Ahmed" in a chat), as far as that can be told. */
    val title: String?
    /** The listing a model reads, as [listing] writes it. */
    val text: String

    companion object {
        /** [more]: there was more to list than fits. */
        fun listing(app: String?, packageName: String?, elements: List<ScreenElement>, more: Boolean = false): String = buildString {
            append("App: ").append(app ?: "?").append(" (").append(packageName ?: "?").append(")\n")
            if (elements.isEmpty()) append("Nothing readable on screen.")
            for (e in elements) {
                append('[').append(e.number).append("] ").append(e.role)
                if (e.label.isNotEmpty()) append(" \"").append(e.label).append('"')
                val notes = listOfNotNull(if (e.password) "password, hidden" else if (e.editable) "text field" else null) + e.state + listOfNotNull("scrollable".takeIf { e.scrollable })
                if (notes.isNotEmpty()) append(" (").append(notes.joinToString(", ")).append(')')
                append('\n')
            }
            if (more) append("(more on screen than listed; scroll to see the rest)")
        }.trimEnd()

        /** The elements of a listing that was written into [text], or null if there is none in it. */
        fun listed(text: String): List<Listed>? {
            val lines = text.lineSequence().dropWhile { !HEAD.matches(it) }.drop(1).toList()
            if (lines.isEmpty()) return null
            return lines.mapNotNull { line ->
                val (number, label, notes) = LINE.matchEntire(line)?.destructured ?: return@mapNotNull null
                val marks = notes.split(", ")
                Listed(number.toInt(), label, field = "text field" in marks, scrollable = "scrollable" in marks)
            }
        }

        private val HEAD = Regex("App: .* \\([\\w.?]+\\)")
        private val LINE = Regex("\\[(\\d+)] [A-Z][a-z]+(?: \"(.*)\")?(?: \\(([a-z, ]+)\\))?")
    }

    /** An element as a reader of the listing knows it. */
    data class Listed(val number: Int, val label: String, val field: Boolean, val scrollable: Boolean)
}

/** Luma's eyes and hands in the app in front; on a phone, Aura's accessibility service. */
interface ScreenDriver {
    sealed interface Outcome {
        /** [note]: something worth telling besides that it was done. */
        data class Done(val note: String? = null) : Outcome
        data class Refused(val reason: String) : Outcome
    }

    /** False while the phone gives no access to the screen at all. */
    val available: Boolean

    /** The latest reading, if there was one. */
    fun latest(): ScreenView?

    /** What is on screen this moment; null when it can't be read. */
    fun read(): ScreenView?

    /** What is on screen once it has stopped changing, or after [maxMs]. */
    suspend fun settled(maxMs: Long = 4_000): ScreenView?

    /** What [e] says now; null when it has left the screen since it was read. */
    fun labelNow(e: ScreenElement): String?

    suspend fun tap(e: ScreenElement, long: Boolean = false): Outcome

    /** Replaces what is in the field [e]; [submit] then presses the keyboard's action key. */
    suspend fun type(e: ScreenElement, text: String, submit: Boolean = false): Outcome

    /** [direction]: down, up, left or right; [e]: the list to scroll, null for the main one. */
    suspend fun scroll(direction: String, e: ScreenElement? = null): Outcome

    suspend fun back(): Outcome
    suspend fun home(): Outcome
}
