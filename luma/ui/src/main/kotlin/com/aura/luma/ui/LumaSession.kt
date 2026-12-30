package com.aura.luma.ui

import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.brain.BrainState
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.Severity
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.LumaPrefs
import com.aura.luma.rig.Expression
import com.aura.luma.rig.LumaEvent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

/** One entry of Luma's conversation. */
sealed interface ChatItem {
    val id: Long

    data class User(override val id: Long, val text: String, val spoken: Boolean) : ChatItem

    /** A reply. [undo] = it reports a change the Undo button can revert. */
    data class Luma(override val id: Long, val text: String, val emotion: Emotion, val lang: Lang, val undo: Boolean = false) : ChatItem

    /** A question with answers to tap; [closed] once answered (by a tap or by typing). */
    data class Question(override val id: Long, val text: String, val lang: Lang, val options: List<String>, val chosen: Int? = null, val closed: Boolean = false) : ChatItem

    /**
     * A sensitive action (call, message, deletion, force stop) waiting for the user. It runs only
     * after a tap on Approve, or a spoken "yes" where [voiceAllowed]; the assistant checks that the
     * approval matches exactly this action before running it.
     */
    data class Approval(
        override val id: Long,
        val requestId: String,
        val action: Action,
        val text: String,
        val lang: Lang,
        val voiceAllowed: Boolean,
        val expiresAtMs: Long,
        val decision: Decision? = null,
    ) : ChatItem

    /** Progress of a task with several steps. */
    data class Task(override val id: Long, val taskId: String, val steps: List<TaskStep>, val finished: Boolean = false) : ChatItem {
        val completed: Int get() = steps.count { it.status == StepStatus.Done }
    }

    /** Something Luma noticed on her own (battery, heat, a message), with an optional offer. */
    data class Notice(override val id: Long, val kind: String, val text: String, val severity: Severity, val suggestion: Action?, val accepted: Boolean = false) : ChatItem

    /** A step failed for want of a permission; the card's button asks for it. */
    data class Permission(override val id: Long, val capability: String, val granted: Boolean = false) : ChatItem
}

data class TaskStep(val action: Action, val status: StepStatus, val reason: FailReason? = null)

enum class StepStatus { Waiting, Running, Approval, Done, Failed }

/** The microphone is open. */
data class Listening(val partial: String = "", val level: Float = 0f, val ready: Boolean = false)

/** A short message for the floating assistant to show beside the character. */
data class Bubble(val itemId: Long, val text: String, val severity: Severity?, val approval: Boolean = false)

/** Where Luma is on screen. The conversation surfaces may speak replies aloud. */
enum class Surface { Page, FloatingChat, Floating, Widget }

/**
 * Luma's conversation: turns what the assistant says and does into chat items, speech and the
 * character's behaviour, and the user's typing, speech and taps into assistant input.
 *
 * Assistant outputs may arrive on any thread; [scope] (the main thread in the app) serialises all
 * state changes. Only one sentence is spoken at a time and the character's mouth follows the voice.
 */
class LumaSession(
    private val scope: CoroutineScope,
    val puppet: LumaPuppet,
    private val voice: SpeechOutput,
    private val ears: SpeechInput,
    private val prefs: () -> LumaPrefs,
    private val now: () -> Long = System::currentTimeMillis,
) {
    var brain: LumaBrain? = null

    /** Whether her language model is loaded or still waking up, where she has one on the phone. */
    var brainState: StateFlow<BrainState> = MutableStateFlow(BrainState.NoModel)

    private var nextId = 1L
    private val _items = MutableStateFlow<List<ChatItem>>(emptyList())
    val items: StateFlow<List<ChatItem>> = _items.asStateFlow()

    private val _listening = MutableStateFlow<Listening?>(null)
    val listening: StateFlow<Listening?> = _listening.asStateFlow()

    private val _thinking = MutableStateFlow(false)
    val thinking: StateFlow<Boolean> = _thinking.asStateFlow()

    /** Whether a task is running (the Stop button). */
    private val _busy = MutableStateFlow(false)
    val busy: StateFlow<Boolean> = _busy.asStateFlow()

    /** The last thing Luma said, for the home-screen widget. */
    private val _lastLine = MutableStateFlow<String?>(null)
    val lastLine: StateFlow<String?> = _lastLine.asStateFlow()

    /** Notices that arrived while no conversation was open (badge on the floating assistant). */
    private val _unseen = MutableStateFlow(0)
    val unseen: StateFlow<Int> = _unseen.asStateFlow()

    private val _voiceError = MutableStateFlow<SpeechError?>(null)
    val voiceError: StateFlow<SpeechError?> = _voiceError.asStateFlow()

    private val _bubbles = MutableSharedFlow<Bubble>(extraBufferCapacity = 8)
    val bubbles: SharedFlow<Bubble> = _bubbles.asSharedFlow()

    private val surfaces = HashMap<Surface, Int>()
    private val speechQueue = ArrayDeque<Utterance>()
    private var speaking: Utterance? = null
    private var unvoicedJob: Job? = null
    private var lang: Lang? = null
    private var undoReady = false

    private data class Utterance(val text: String, val lang: Lang, val mood: Expression)

    // ---- Presence ---------------------------------------------------------------------------- //

    /** A place Luma is shown appeared; call the returned function when it goes away. */
    fun appear(surface: Surface): () -> Unit {
        scope.launch {
            surfaces[surface] = (surfaces[surface] ?: 0) + 1
            if (surface == Surface.Page || surface == Surface.FloatingChat) _unseen.value = 0
            if (puppet.hidden) puppet.handle(LumaEvent.Show)
        }
        var released = false
        return {
            if (!released) {
                released = true
                scope.launch { leave(surface) }
            }
        }
    }

    private fun leave(surface: Surface) {
        val n = (surfaces[surface] ?: 1) - 1
        if (n <= 0) surfaces.remove(surface) else surfaces[surface] = n
        if (!speaksAloud()) stopSpeaking()
        if (surfaces.isEmpty()) {
            cancelListening()
            puppet.hideNow()
        }
    }

    private fun conversationOpen() = (surfaces[Surface.Page] ?: 0) > 0 || (surfaces[Surface.FloatingChat] ?: 0) > 0
    private fun speaksAloud() = conversationOpen() || (surfaces[Surface.Floating] ?: 0) > 0

    // ---- User input -------------------------------------------------------------------------- //

    fun send(text: String, spoken: Boolean = false) {
        val t = text.trim()
        if (t.isEmpty()) return
        stopSpeaking()
        closeQuestions()
        add { ChatItem.User(it, t, spoken) }
        brain?.submit(t)
    }

    fun choose(itemId: Long, index: Int) {
        val q = find<ChatItem.Question>(itemId) ?: return
        if (q.closed || index !in q.options.indices) return
        replace(itemId) { q.copy(chosen = index, closed = true) }
        stopSpeaking()
        add { ChatItem.User(it, q.options[index], spoken = false) }
        brain?.choose(index)
    }

    fun approve(itemId: Long) {
        val a = find<ChatItem.Approval>(itemId) ?: return
        if (a.decision == null) brain?.approve(a.requestId)
    }

    fun deny(itemId: Long) {
        val a = find<ChatItem.Approval>(itemId) ?: return
        if (a.decision == null) brain?.deny(a.requestId)
    }

    fun acceptSuggestion(itemId: Long) {
        val n = find<ChatItem.Notice>(itemId) ?: return
        if (n.suggestion == null || n.accepted) return
        replace(itemId) { n.copy(accepted = true) }
        brain?.acceptOffer()
    }

    fun undo() {
        if (!undoReady) return
        undoReady = false
        _items.update { list -> list.map { if (it is ChatItem.Luma && it.undo) it.copy(undo = false) else it } }
        brain?.undo()
    }

    /** Stops the running task, pending questions and speech. */
    fun stop() {
        stopSpeaking()
        brain?.cancel()
        closeQuestions()
    }

    fun clear() {
        stop()
        _items.value = emptyList()
        _unseen.value = 0
    }

    fun permissionGranted(capability: String) {
        _items.update { list -> list.map { if (it is ChatItem.Permission && it.capability == capability) it.copy(granted = true) else it } }
    }

    fun dismissVoiceError() { _voiceError.value = null }

    // ---- Voice input -------------------------------------------------------------------------- //

    /** The microphone button: starts listening, or finishes listening when already open. */
    fun listen() {
        if (_listening.value != null) {
            ears.stop()
            return
        }
        if (!ears.available) {
            _voiceError.value = SpeechError.Unavailable
            return
        }
        stopSpeaking()
        _voiceError.value = null
        _listening.value = Listening()
        puppet.handle(LumaEvent.ListenStart)
        ears.start(lang, object : SpeechInput.Listener {
            override fun onReady() = onMain { _listening.update { it?.copy(ready = true) } }
            override fun onLevel(level: Float) = onMain { _listening.update { it?.copy(level = level.coerceIn(0f, 1f)) } }
            override fun onPartial(text: String) = onMain { _listening.update { it?.copy(partial = text) } }
            override fun onResult(text: String) = onMain {
                if (_listening.value == null) return@onMain
                _listening.value = null
                if (text.isBlank()) {
                    puppet.handle(LumaEvent.ListenCancel)
                } else {
                    puppet.handle(LumaEvent.ListenEnd)
                    send(text, spoken = true)
                }
            }
            override fun onError(error: SpeechError) = onMain {
                if (_listening.value == null) return@onMain
                _listening.value = null
                puppet.handle(LumaEvent.ListenCancel)
                _voiceError.value = error
            }
        })
    }

    fun cancelListening() {
        if (_listening.value == null) return
        ears.cancel()
        _listening.value = null
        puppet.handle(LumaEvent.ListenCancel)
    }

    // ---- Assistant output --------------------------------------------------------------------- //

    /** Listener for the assistant; safe to call from any thread. */
    fun onOutput(output: AssistantOutput) {
        scope.launch { handle(output) }
    }

    private fun handle(o: AssistantOutput) {
        when (o) {
            is AssistantOutput.Say -> say(o)
            is AssistantOutput.Thinking -> {
                _thinking.value = o.active
                puppet.handle(if (o.active) LumaEvent.ThinkStart else LumaEvent.ThinkEnd)
            }
            is AssistantOutput.Options -> {
                closeQuestions()
                val last = _items.value.lastOrNull()
                val qLang = (last as? ChatItem.Luma)?.lang ?: lang ?: Lang.En
                if (last is ChatItem.Luma && last.text == o.question) replace(last.id) { ChatItem.Question(last.id, o.question, qLang, o.options) }
                else add { ChatItem.Question(it, o.question, qLang, o.options) }
            }
            is AssistantOutput.ApprovalNeeded -> {
                val id = add { ChatItem.Approval(it, o.request.id, o.request.action, o.text, lang ?: Lang.En, o.voiceAllowed, o.request.expiresAtMs) }
                _bubbles.tryEmit(Bubble(id, o.text, null, approval = true))
                if (!conversationOpen()) _unseen.update { it + 1 }
            }
            is AssistantOutput.ApprovalClosed -> {
                val item = _items.value.firstOrNull { it is ChatItem.Approval && it.requestId == o.requestId } as? ChatItem.Approval ?: return
                replace(item.id) { item.copy(decision = o.decision) }
            }
            is AssistantOutput.Task -> task(o.event)
            is AssistantOutput.Proactive -> proactive(o)
        }
    }

    private fun say(o: AssistantOutput.Say) {
        lang = o.lang
        _lastLine.value = o.text
        // An approval prompt is already shown on its card.
        val last = _items.value.lastOrNull()
        val onCard = last is ChatItem.Approval && last.text == o.text && last.decision == null
        if (!onCard) {
            val undo = undoReady
            add { ChatItem.Luma(it, o.text, o.emotion, o.lang, undo) }
        }
        val mood = expressionOf(o.emotion)
        if (o.speak && prefs().voice && speaksAloud()) enqueue(Utterance(o.text, o.lang, mood))
        else if (surfaces.isNotEmpty()) speakSilently(Utterance(o.text, o.lang, mood))
    }

    private fun task(e: TaskEvent) {
        val existing = _items.value.firstOrNull { it is ChatItem.Task && it.taskId == e.taskId } as? ChatItem.Task
        when (e) {
            is TaskEvent.Started -> {
                _busy.value = true
                undoReady = false
                _items.update { list -> list.map { if (it is ChatItem.Luma && it.undo) it.copy(undo = false) else it } }
                puppet.handle(LumaEvent.TaskStart())
                // One-step tasks are told by Luma's reply (and an approval card when sensitive).
                if (e.steps.size > 1) add { ChatItem.Task(it, e.taskId, e.steps.map { s -> TaskStep(s.action, StepStatus.Waiting) }) }
            }
            is TaskEvent.StepStarted -> existing?.let { t -> replace(t.id) { t.step(e.index) { it.copy(status = StepStatus.Running) } } }
            is TaskEvent.AwaitingApproval -> existing?.let { t -> replace(t.id) { t.step(e.index) { it.copy(status = StepStatus.Approval) } } }
            is TaskEvent.ApprovalResolved -> existing?.let { t ->
                replace(t.id) { t.step(e.index) { it.copy(status = if (e.decision == Decision.Approved) StepStatus.Running else StepStatus.Failed) } }
            }
            is TaskEvent.StepDone -> {
                if (e.result.undo != null) undoReady = true
                existing?.let { t -> replace(t.id) { t.step(e.index) { it.copy(status = StepStatus.Done) } } }
            }
            is TaskEvent.StepFailed -> {
                existing?.let { t -> replace(t.id) { t.step(e.index) { it.copy(status = StepStatus.Failed, reason = e.result.reason) } } }
                val cap = e.result.capability
                if (e.result.reason == FailReason.PermissionMissing && cap != null) add { ChatItem.Permission(it, cap) }
            }
            is TaskEvent.Finished -> {
                _busy.value = false
                existing?.let { t -> replace(t.id) { t.copy(finished = true) } }
                puppet.handle(LumaEvent.TaskEnd(e.success))
            }
        }
    }

    private fun proactive(o: AssistantOutput.Proactive) {
        val d = o.decision
        val id = add { ChatItem.Notice(it, d.kind, o.text, d.severity, d.suggestion) }
        if (!conversationOpen()) _unseen.update { it + 1 }
        if (d.presentation >= Presentation.Bubble) _bubbles.tryEmit(Bubble(id, o.text, d.severity))
        when {
            d.severity >= Severity.High -> puppet.handle(LumaEvent.Warn(critical = d.severity == Severity.Critical))
            d.presentation >= Presentation.Bubble -> puppet.handle(LumaEvent.Notify(urgent = d.severity >= Severity.Medium))
            else -> Unit
        }
        if (d.presentation == Presentation.Speak && prefs().voice && speaksAloud()) enqueue(Utterance(o.text, lang ?: Lang.En, expressionOf(d.emotion)))
    }

    // ---- Speech output ------------------------------------------------------------------------- //

    private fun enqueue(u: Utterance) {
        speechQueue.addLast(u)
        if (speaking == null && unvoicedJob?.isActive != true) speakNext()
    }

    private fun speakNext() {
        val u = speechQueue.removeFirstOrNull()
        speaking = u
        if (u == null) return
        val p = prefs()
        val voiced = voice.speak(u.text, u.lang, p.speechRate, p.speechPitch, object : SpeechOutput.Listener {
            override fun onRange(index: Int) = onMain { if (speaking === u) puppet.handle(LumaEvent.SpeechAt(index)) }
            override fun onDone() = onMain {
                if (speaking !== u) return@onMain
                puppet.handle(LumaEvent.SpeechDone)
                speakNext()
            }
        })
        if (!voiced) {
            speaking = null
            speakSilently(u)
        } else {
            puppet.handle(LumaEvent.Speak(u.text, u.mood, p.speechRate, voiced = true))
        }
    }

    /** No voice: the mouth follows an estimate of the sentence; the next one waits for it. */
    private fun speakSilently(u: Utterance) {
        val rate = prefs().speechRate.coerceIn(0.5f, 2f)
        puppet.handle(LumaEvent.Speak(u.text, u.mood, rate, voiced = false))
        unvoicedJob?.cancel()
        unvoicedJob = scope.launch {
            delay(((u.text.length * 62L) / rate).toLong().coerceIn(600L, 9000L))
            if (speechQueue.isNotEmpty()) speakNext()
        }
    }

    private fun stopSpeaking() {
        speechQueue.clear()
        unvoicedJob?.cancel()
        if (speaking != null) {
            speaking = null
            voice.stop()
            puppet.handle(LumaEvent.SpeechDone)
        }
    }

    // ---- Helpers ------------------------------------------------------------------------------- //

    private fun onMain(block: () -> Unit) {
        scope.launch { block() }
    }

    private fun add(make: (Long) -> ChatItem): Long {
        val id = nextId++
        _items.update { (it + make(id)).takeLast(MAX_ITEMS) }
        return id
    }

    private inline fun <reified T : ChatItem> find(id: Long): T? = _items.value.firstOrNull { it.id == id } as? T

    private fun replace(id: Long, make: () -> ChatItem) {
        _items.update { list -> list.map { if (it.id == id) make() else it } }
    }

    private fun closeQuestions() {
        _items.update { list -> list.map { if (it is ChatItem.Question && !it.closed) it.copy(closed = true) else it } }
    }

    private fun ChatItem.Task.step(index: Int, change: (TaskStep) -> TaskStep): ChatItem.Task =
        copy(steps = steps.mapIndexed { i, s -> if (i == index) change(s) else s })

    companion object {
        private const val MAX_ITEMS = 200

        fun expressionOf(e: Emotion): Expression = when (e) {
            Emotion.Neutral -> Expression.Neutral
            Emotion.Happy -> Expression.Happy
            Emotion.Excited -> Expression.Excited
            Emotion.Concerned -> Expression.Concerned
            Emotion.Warning -> Expression.Warning
            Emotion.Sad -> Expression.Sad
            Emotion.Curious -> Expression.Curious
            Emotion.Proud -> Expression.Proud
            Emotion.Sheepish -> Expression.Sheepish
            Emotion.Thinking -> Expression.Thinking
            Emotion.Confused -> Expression.Confused
        }
    }
}
