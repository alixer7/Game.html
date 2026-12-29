package com.aura.core.assistant.agent

import com.aura.core.assistant.text.TextNormalizer
import kotlinx.coroutines.delay

/** Waits until the app [packageName] is in front and shows what [ready] looks for; null after [timeoutMs]. */
suspend fun ScreenDriver.waitFor(packageName: String, timeoutMs: Long, ready: (ScreenView) -> Boolean): ScreenView? {
    val rounds = (timeoutMs / WAIT_STEP_MS).toInt() + 1
    repeat(rounds) { n ->
        read()?.takeIf { it.packageName == packageName && ready(it) }?.let { return it }
        if (n < rounds - 1) delay(WAIT_STEP_MS)
    }
    return null
}

private const val WAIT_STEP_MS = 300L

/**
 * Writes to someone in a chat app by working its screens, for what those apps offer no other way
 * to do: chats without a phone number, and groups. The user has approved whom it goes to and every
 * word of it beforehand, so a message is only sent when the chat in front is certainly that one;
 * with any doubt it is left written there for the user to send, or not written at all.
 */
class ChatWriter(private val screen: ScreenDriver) {
    sealed interface Result {
        /** The message left the text field: the app took it. */
        data object Sent : Result

        /** It stands in the chat called [chat] (null: not known by name), and the user sends it. */
        data class Written(val chat: String?) : Result

        /** An unfinished message of the user's own is in the way; it was left alone. */
        data class Draft(val chat: String?) : Result

        /** No chat with them could be opened. */
        data object NoChat : Result
    }

    /**
     * Sends [body] in the chat [app] was just asked to open from a phone number. With [filled] the app
     * was asked to write it in as well, and seeing it there proves that it is the right chat;
     * otherwise the chat has to be called [to].
     */
    suspend fun sendInOpened(app: String, to: String, body: String, filled: Boolean): Result {
        val view = screen.waitFor(app, OPEN_MS) { v -> field(v).let { f -> f != null && if (filled) same(f.typed, body) else names(v.title, to) != null } } ?: return Result.NoChat
        return if (filled) press(app, body, view.title) else write(app, body, view.title, sure = names(view.title, to) == Match.Exact)
    }

    /** Finds the chat with [to] in [app], which is in front or about to be, and sends [body] there. */
    suspend fun send(app: String, to: String, body: String): Result {
        repeat(MAX_BACK) {
            val view = screen.waitFor(app, OPEN_MS) { it.elements.size > 1 } ?: return Result.NoChat
            // The app may come up in the very chat; otherwise it is in the list, or a search finds it.
            names(view.title, to)?.takeIf { field(view) != null }?.let { return write(app, body, view.title, it == Match.Exact) }
            row(view, to, exactOnly = true)?.let { return enter(app, it, to, body) }
            search(app, view, to)?.let { return enter(app, it, to, body) }
            // Neither a list nor a search box here: some screen the app was left on.
            if (screen.read()?.let(::searchIn) != null) return Result.NoChat
            if (screen.back() !is ScreenDriver.Outcome.Done) return Result.NoChat
        }
        return Result.NoChat
    }

    private enum class Match { Exact, Loose }
    private class Row(val element: ScreenElement, val name: String, val match: Match)

    private suspend fun enter(app: String, row: Row, to: String, body: String): Result {
        if (screen.tap(row.element) !is ScreenDriver.Outcome.Done) return Result.NoChat
        val view = screen.waitFor(app, OPEN_MS) { v -> field(v)?.let { !ScreenCaution.isSearch(it) } == true } ?: return Result.NoChat
        // Its own title has the last word; an app that shows none is taken at the word of its list.
        val match = if (view.title == null) row.match else names(view.title, to) ?: return Result.NoChat
        return write(app, body, view.title ?: row.name, match == Match.Exact)
    }

    private suspend fun write(app: String, body: String, chat: String?, sure: Boolean): Result {
        val field = screen.latest()?.let(::field) ?: return Result.NoChat
        if (field.typed != null && !same(field.typed, body)) return Result.Draft(chat)
        if (field.typed == null && screen.type(field, body) !is ScreenDriver.Outcome.Done) return Result.NoChat
        return if (sure) press(app, body, chat) else Result.Written(chat)
    }

    /** Send only shows up once there is something to send. */
    private suspend fun press(app: String, body: String, chat: String?): Result {
        val ready = screen.waitFor(app, SEND_MS) { v -> same(field(v)?.typed, body) && sendButton(v) != null } ?: return Result.Written(chat)
        if (screen.tap(sendButton(ready)!!) !is ScreenDriver.Outcome.Done) return Result.Written(chat)
        val gone = screen.waitFor(app, SEND_MS) { v -> field(v).let { it != null && !same(it.typed, body) } }
        return if (gone != null) Result.Sent else Result.Written(chat)
    }

    // ---- Finding things on the screen -------------------------------------------------------------- //

    /** The field messages are written in: the lowest one that isn't for searching. */
    private fun field(v: ScreenView): ScreenElement? = v.elements.lastOrNull { it.editable && !it.password && !ScreenCaution.isSearch(it) }

    private fun sendButton(v: ScreenView): ScreenElement? = v.elements.lastOrNull { e ->
        !e.editable && "disabled" !in e.state && (SEND.matches(TextNormalizer.normalize(e.label)) || (e.viewId?.substringAfterLast('/')?.let(SEND_ID::matches) == true))
    }

    private fun searchIn(v: ScreenView): ScreenElement? = v.elements.firstOrNull { it.editable && ScreenCaution.isSearch(it) }
        ?: v.elements.firstOrNull { !it.editable && !it.scrollable && (SEARCH.matches(TextNormalizer.normalize(it.label)) || (it.viewId?.substringAfterLast('/')?.let(SEARCH_ID::matches) == true)) }

    /** Looks [to] up with the app's own search and returns their row in what it finds. */
    private suspend fun search(app: String, view: ScreenView, to: String): Row? {
        val opener = searchIn(view) ?: return null
        val box = if (opener.editable) opener else {
            if (screen.tap(opener) !is ScreenDriver.Outcome.Done) return null
            screen.waitFor(app, SEND_MS) { v -> v.elements.any { it.editable } }?.elements?.first { it.editable } ?: return null
        }
        if (screen.type(box, bare(to)) !is ScreenDriver.Outcome.Done) return null
        // Results come in bit by bit: an exact one is worth waiting for.
        return screen.waitFor(app, SEARCH_MS) { row(it, to, exactOnly = true) != null }?.let { row(it, to, exactOnly = true) } ?: screen.read()?.let { row(it, to, exactOnly = false) }
    }

    private fun row(v: ScreenView, to: String, exactOnly: Boolean): Row? {
        val rows = v.elements.filter { !it.editable && !it.scrollable && it.label.isNotEmpty() }.mapNotNull { e ->
            // "Sara Ahmed · 10:24 · On my way": her name stands before the time and the message.
            e.label.split(" · ").take(2).firstNotNullOfOrNull { part -> names(part, to)?.let { Row(e, part, it) } }
        }
        rows.firstOrNull { it.match == Match.Exact }?.let { return it }
        return if (exactOnly) null else rows.distinctBy { TextNormalizer.normalize(it.name) }.singleOrNull()
    }

    companion object {
        private const val OPEN_MS = 7_000L
        private const val SEND_MS = 4_000L
        private const val SEARCH_MS = 5_000L
        private const val MAX_BACK = 4

        private val SEND = Regex("(?:send|send message|send now|ارسال|ارسل|ارسال رساله|ارسال الرساله)")
        private val SEND_ID = Regex("(?:.*_)?send(?:_(?:btn|button|message|message_button|icon|image_button))?|(?:btn|button)Send|sendButton", RegexOption.IGNORE_CASE)
        private val SEARCH = Regex("(?:search|search chats|search messages|search conversations|بحث|البحث|ابحث|البحث في المحادثات)")
        private val SEARCH_ID = Regex("(?:.*_)?search(?:_(?:btn|button|bar|box|icon|input|view|action))?", RegexOption.IGNORE_CASE)
        private val GROUP = Regex("(?:^|(?<=\\s))(?:group|chat|the|my|our|مجموعه|المجموعه|جروب|الجروب|قروب|القروب|كروب|الكروب)(?=\\s|$)")

        /** "Family" for "the family group": what to look for, as the user wrote it. */
        private fun bare(to: String): String = to.split(Regex("\\s+")).filterNot { GROUP.matches(TextNormalizer.normalize(it)) }.joinToString(" ").ifEmpty { to }

        /** What a chat's name comes down to: without pictures, case and the word "group". */
        private fun core(name: String): String {
            val words = TextNormalizer.normalize(name).map { if (it.isLetterOrDigit()) it else ' ' }.joinToString("").replace(Regex("\\s+"), " ").trim()
            return words.replace(GROUP, " ").replace(Regex("\\s+"), " ").trim().ifEmpty { words }
        }

        /** Whether the chat called [chat] is the one with [to]: certainly, probably or (null) not. */
        private fun names(chat: String?, to: String): Match? {
            val a = core(chat ?: return null)
            val b = core(to)
            if (a.isEmpty() || b.isEmpty()) return null
            if (a == b) return Match.Exact
            // "Family trip 2025" for "family" may well be another chat.
            return if (" $a ".contains(" $b ") || " $b ".contains(" $a ")) Match.Loose else null
        }

        /** Line breaks and spaces at the ends are read back differently than they were typed. */
        private fun same(typed: String?, body: String): Boolean = typed != null && squeeze(typed) == squeeze(body)

        private fun squeeze(s: String) = s.replace(Regex("\\s+"), " ").trim()
    }
}
