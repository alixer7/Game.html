package com.aura.core.assistant

import com.aura.core.assistant.auth.ApprovalChannel
import com.aura.core.assistant.auth.ApprovalRequest
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.PlanResult
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactiveDecision
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ChatTurn
import com.aura.core.assistant.provider.ExchangeItem
import com.aura.core.assistant.provider.ProviderRequest
import com.aura.core.assistant.provider.ProviderResponse
import com.aura.core.assistant.provider.Role
import com.aura.core.assistant.provider.SharedContext
import com.aura.core.assistant.provider.ToolBridge
import com.aura.core.assistant.provider.ToolCall
import com.aura.core.assistant.provider.ToolResult
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.ProviderKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.time.Clock
import kotlin.coroutines.cancellation.CancellationException

/** Everything the assistant tells the presentation layer (Luma's character, chat panel, cards). */
sealed interface AssistantOutput {
    data class Say(val text: String, val lang: Lang, val emotion: Emotion, val speak: Boolean = true) : AssistantOutput
    data class Thinking(val active: Boolean) : AssistantOutput
    data class Options(val question: String, val options: List<String>) : AssistantOutput
    data class ApprovalNeeded(val request: ApprovalRequest, val text: String, val voiceAllowed: Boolean) : AssistantOutput
    data class ApprovalClosed(val requestId: String, val decision: Decision) : AssistantOutput
    data class Task(val event: TaskEvent) : AssistantOutput
    data class Proactive(val decision: ProactiveDecision, val text: String) : AssistantOutput
}

/**
 * Luma's conversation controller. Local-first: commands are understood, planned and executed on the
 * device. Only utterances the local parser cannot understand are sent to an external provider, and
 * only when the user enabled one and accepted its data-sharing terms.
 *
 * Inputs are processed one at a time; tasks run in their own job so the user can answer approval
 * prompts ("yes"/"no") or cancel while a task is in progress.
 */
class Assistant(
    private val parser: IntentParser,
    private val planner: Planner,
    private val runner: TaskRunner,
    private val ledger: AuthorizationLedger,
    private val scope: CoroutineScope,
    private val clock: Clock,
    private val prefs: () -> LumaPrefs,
    private val providerFor: (ProviderKind) -> AssistantProvider? = { null },
    private val contextFor: (Lang) -> SharedContext = { SharedContext(localTime = "", language = it) },
    private val listener: (AssistantOutput) -> Unit,
) {
    var maxToolRounds = 4

    private data class Clarification(val result: PlanResult.Clarify, val queue: List<Intent>, val acc: List<PlannedStep>, val lang: Lang)
    private data class Offer(val action: Action, val atMs: Long)
    private data class Outcome(val completed: Int, val total: Int, val failure: ActionResult.Failed?, val texts: List<String>)

    private val inputLock = Mutex()
    private var lang = Lang.En

    /** Language of the user's latest request (follows each utterance that contains letters). */
    val language: Lang get() = lang
    private var clarification: Clarification? = null
    private var offer: Offer? = null
    private var job: Job? = null
    @Volatile private var lastUndo: UndoHandle? = null
    private val history = ArrayDeque<ChatTurn>()

    val busy: Boolean get() = job?.isActive == true

    /** Handles a typed or transcribed utterance. */
    fun submit(text: String): Job = scope.launch { inputLock.withLock { handle(text) } }

    /** Handles a tap on option [index] of the current question. */
    fun choose(index: Int): Job = scope.launch {
        inputLock.withLock {
            val c = clarification ?: return@withLock
            val r = planner.choose(c.result.pending, index, c.lang) ?: return@withLock
            clarification = null
            proceed(r, c.queue, c.acc, c.lang)
        }
    }

    /** Approval card buttons. */
    fun approve(requestId: String, channel: ApprovalChannel = ApprovalChannel.Tap): Boolean = ledger.approve(requestId, channel)

    fun deny(requestId: String): Boolean = ledger.deny(requestId)

    /** Stops whatever Luma is doing and forgets pending questions. */
    fun cancel() {
        job?.cancel()
        ledger.denyAll()
        clarification = null
    }

    /** The suggestion button on a proactive card: runs what Luma offered, as answering "yes" does. */
    fun acceptOffer(): Job = scope.launch {
        inputLock.withLock {
            val o = offer ?: return@withLock
            offer = null
            if (clock.millis() - o.atMs <= OFFER_TTL_MS) startJob { execute(listOf(stepFor(o.action)), lang) }
            else say(Phrase("approval_expired"), Emotion.Sheepish)
        }
    }

    /** The Undo button of a finished task: reverts the last undoable change. */
    fun undo(): Job = scope.launch { inputLock.withLock { undoLast() } }

    /** Presents a proactive decision; a suggestion it carries can be accepted with "yes". */
    fun present(decision: ProactiveDecision) {
        if (decision.presentation == Presentation.None) return
        listener(AssistantOutput.Proactive(decision, render(decision.phrase, lang)))
        offer = decision.suggestion?.takeIf { decision.presentation >= Presentation.Bubble }?.let { Offer(it, clock.millis()) }
    }

    // ---------------------------------------------------------------------------------------- //

    private suspend fun handle(text: String) {
        val u = parser.parse(text)
        if (text.any { it.isLetter() }) lang = u.lang
        val single = u.intents.singleOrNull()
        val control = single == Intent.Confirm || single == Intent.Deny || single == Intent.Cancel

        // 1. A spoken answer to an approval card.
        val waiting = ledger.pending().lastOrNull()
        if (waiting != null && control) {
            if (single == Intent.Confirm) {
                if (!ledger.approve(waiting.id, ApprovalChannel.Voice)) say(Phrase("tap_to_approve"), Emotion.Concerned)
            } else ledger.deny(waiting.id)
            return
        }

        // 2. An answer to a clarifying question.
        clarification?.let { c ->
            if (single == Intent.Cancel || single == Intent.Deny) {
                clarification = null
                say(Phrase("cancelled"))
                return
            }
            val resumed = planner.resume(c.result.pending, text, c.lang)
            if (resumed != null) {
                clarification = null
                proceed(resumed, c.queue, c.acc, c.lang)
                return
            }
            if (!u.understood) {
                ask(c.result, c.queue, c.acc, c.lang)
                return
            }
            clarification = null
        }

        // 3. Accepting something Luma offered proactively.
        offer?.let { o ->
            offer = null
            if (single == Intent.Confirm && clock.millis() - o.atMs <= OFFER_TTL_MS) {
                startJob { execute(listOf(stepFor(o.action)), lang) }
                return
            }
            if (single == Intent.Deny) {
                say(Phrase("denied"))
                return
            }
        }

        if (single == Intent.Cancel && busy) {
            cancel()
            say(Phrase("cancelled"))
            return
        }
        if (single == Intent.Undo) {
            undoLast()
            return
        }

        // 4. Not understood locally: an external provider, only with consent.
        if (!u.understood) {
            val p = prefs().provider
            val provider = if (p.kind != ProviderKind.Local && p.consentGiven) providerFor(p.kind) else null
            if (provider != null) {
                val turnLang = lang
                startJob { converse(provider, text, turnLang) }
            } else say(Phrase(if (looksLikeQuestion(text)) "external_ai_hint" else "not_understood"), Emotion.Confused)
            return
        }

        planAll(u.intents, lang, emptyList())
    }

    private fun undoLast() {
        val undo = lastUndo
        if (undo == null) say(Phrase("undo_nothing")) else {
            lastUndo = null
            startJob { if (undo.undo()) say(Phrase("undone"), Emotion.Happy) else say(Phrase("failed", "reason" to Names.capability(null, lang)), Emotion.Sad) }
        }
    }

    private fun planAll(intents: List<Intent>, lang: Lang, acc: List<PlannedStep>) {
        val steps = acc.toMutableList()
        for ((i, intent) in intents.withIndex()) {
            when (val r = planner.plan(intent, lang)) {
                is PlanResult.Steps -> steps += r.steps
                is PlanResult.Answer -> say(r.phrase, r.emotion, lang)
                is PlanResult.Clarify -> {
                    ask(r, intents.drop(i + 1), steps, lang)
                    return
                }
            }
        }
        if (steps.isNotEmpty()) startJob { execute(steps, lang) }
    }

    private fun proceed(result: PlanResult, queue: List<Intent>, acc: List<PlannedStep>, lang: Lang) {
        when (result) {
            is PlanResult.Steps -> planAll(queue, lang, acc + result.steps)
            is PlanResult.Answer -> {
                say(result.phrase, result.emotion, lang)
                planAll(queue, lang, acc)
            }
            is PlanResult.Clarify -> ask(result, queue, acc, lang)
        }
    }

    private fun ask(r: PlanResult.Clarify, queue: List<Intent>, acc: List<PlannedStep>, lang: Lang) {
        clarification = Clarification(r, queue, acc, lang)
        val q = render(r.question, lang)
        listener(AssistantOutput.Say(q, lang, Emotion.Curious))
        if (r.options.isNotEmpty()) listener(AssistantOutput.Options(q, r.options))
    }

    private fun startJob(block: suspend () -> Unit) {
        job?.cancel()
        ledger.denyAll()
        job = scope.launch { block() }
    }

    private suspend fun execute(steps: List<PlannedStep>, lang: Lang, narrate: Boolean = true): Outcome {
        var completed = 0
        var failure: ActionResult.Failed? = null
        val texts = ArrayList<String>()
        runner.run(steps).collect { e ->
            listener(AssistantOutput.Task(e))
            when (e) {
                is TaskEvent.StepStarted -> e.step.announce?.let { texts += if (narrate) say(it, Emotion.Happy, lang) else render(it, lang) }
                is TaskEvent.AwaitingApproval -> {
                    val text = render(e.request.prompt, lang)
                    listener(AssistantOutput.ApprovalNeeded(e.request, text, e.request.voiceAllowed))
                    listener(AssistantOutput.Say(text, lang, Emotion.Curious))
                }
                is TaskEvent.ApprovalResolved -> listener(AssistantOutput.ApprovalClosed(e.requestId, e.decision))
                is TaskEvent.StepDone -> {
                    (e.result.phrase ?: e.step.done)?.let { texts += if (narrate) say(it, Emotion.Happy, lang) else render(it, lang) }
                    e.result.undo?.let { lastUndo = it }
                }
                is TaskEvent.StepFailed -> {
                    failure = e.result
                    texts += say(failurePhrase(e.result, lang), failureEmotion(e.result), lang)
                }
                is TaskEvent.Finished -> {
                    completed = e.completed
                    if (narrate && e.total > 1) {
                        if (e.success) say(Phrase("done"), Emotion.Proud, lang)
                        else if (e.completed > 0) say(Phrase("task_summary_partial", "done" to e.completed, "total" to e.total), Emotion.Sheepish, lang)
                    }
                }
                is TaskEvent.Started -> Unit
            }
        }
        return Outcome(completed, steps.size, failure, texts)
    }

    // ---- External provider loop ------------------------------------------------------------ //

    private suspend fun converse(provider: AssistantProvider, text: String, lang: Lang) {
        val p = prefs()
        val exchange = ArrayList<ExchangeItem>()
        var final: String? = null
        // Fixed for the whole exchange: every round must resend exactly the same prefix, or a provider
        // that replays its own reasoning (Claude's thinking blocks) would see an edited history.
        val context = contextFor(lang)
        val pastTurns = synchronized(history) { history.toList() }
        listener(AssistantOutput.Thinking(true))
        try {
            for (round in 0..maxToolRounds) {
                val request = ProviderRequest(
                    history = pastTurns, userText = text, context = context,
                    tools = ToolBridge.specs, exchange = exchange.toList(), model = p.provider.model, effort = p.provider.effort, style = p.style,
                )
                val response = try {
                    provider.respond(request)
                } catch (c: CancellationException) {
                    throw c
                } catch (t: Throwable) {
                    ProviderResponse.Failure(t.message ?: t.javaClass.simpleName, retryable = true)
                }
                when (response) {
                    is ProviderResponse.Refused -> {
                        say(Phrase("external_ai_refused"), Emotion.Sheepish, lang)
                        return
                    }
                    is ProviderResponse.Failure -> {
                        say(Phrase("external_ai_error"), Emotion.Sad, lang)
                        return
                    }
                    is ProviderResponse.Reply -> {
                        if (response.toolCalls.isEmpty() || round == maxToolRounds) {
                            final = response.text
                            break
                        }
                        exchange += ExchangeItem.Calls(response.text.ifBlank { null }, response.toolCalls, response.opaque)
                        val results = ArrayList<ToolResult>()
                        for (call in response.toolCalls) {
                            val (result, stop) = runToolCall(call, lang, p)
                            results += result
                            // Luma asked the user a question on the device; the conversation continues locally.
                            if (stop) return
                        }
                        exchange += ExchangeItem.Results(results)
                    }
                }
            }
        } finally {
            listener(AssistantOutput.Thinking(false))
        }
        final?.takeIf { it.isNotBlank() }?.let { reply ->
            listener(AssistantOutput.Say(reply, lang, Emotion.Neutral))
            synchronized(history) {
                history.addLast(ChatTurn(Role.User, text))
                history.addLast(ChatTurn(Role.Assistant, reply))
                while (history.size > MAX_HISTORY) history.removeFirst()
            }
        }
    }

    private suspend fun runToolCall(call: ToolCall, lang: Lang, p: LumaPrefs): Pair<ToolResult, Boolean> {
        val intent = ToolBridge.toIntent(call) ?: return ToolResult(call.id, "error: unknown tool or invalid arguments", isError = true) to false
        return when (val plan = planner.plan(intent, lang)) {
            is PlanResult.Answer -> {
                val content = if (intent is Intent.Status && !p.provider.shareDeviceStatus) "not shared: the user has not allowed sharing device status"
                else render(plan.phrase, lang)
                ToolResult(call.id, content) to false
            }
            is PlanResult.Clarify -> {
                inputLock.withLock { ask(plan, emptyList(), emptyList(), lang) }
                ToolResult(call.id, "waiting: the user is choosing on the device") to true
            }
            is PlanResult.Steps -> {
                val o = execute(plan.steps, lang, narrate = false)
                val content = when {
                    o.completed == o.total -> "done: " + o.texts.joinToString(" ")
                    o.failure?.reason == FailReason.Denied -> "declined by the user"
                    o.failure?.reason == FailReason.Expired -> "not approved in time"
                    else -> "failed: " + o.texts.lastOrNull().orEmpty()
                }
                ToolResult(call.id, content, isError = o.completed != o.total) to false
            }
        }
    }

    // ---- Helpers ------------------------------------------------------------------------------- //

    private fun stepFor(action: Action): PlannedStep = when (action) {
        is Action.SetPerformance -> PlannedStep(action, done = Phrase("performance_set", "profile" to Names.profile(action.profile, lang)))
        is Action.Navigate -> PlannedStep(action, announce = Phrase("navigating", "name" to Names.destination(action.destination, lang)))
        Action.CleanupScan -> PlannedStep(action, announce = Phrase("cleanup_scanning"))
        else -> PlannedStep(action)
    }

    private fun failurePhrase(f: ActionResult.Failed, lang: Lang): Phrase = f.phrase ?: when (f.reason) {
        FailReason.PermissionMissing -> Phrase("permission_needed", "feature" to Names.capability(f.capability, lang))
        FailReason.CapabilityUnavailable -> Phrase("capability_unavailable", "feature" to Names.capability(f.capability, lang))
        FailReason.Denied -> Phrase("denied")
        FailReason.Expired -> Phrase("approval_expired")
        FailReason.Cancelled -> Phrase("cancelled")
        FailReason.NotFound, FailReason.Unsupported, FailReason.Error ->
            Phrase("failed", "reason" to if (lang == Lang.Ar) "حدث خطأ غير متوقع" else "something went wrong")
    }

    private fun failureEmotion(f: ActionResult.Failed) = when (f.reason) {
        FailReason.Denied, FailReason.Cancelled -> Emotion.Neutral
        FailReason.Expired -> Emotion.Sheepish
        FailReason.PermissionMissing, FailReason.CapabilityUnavailable -> Emotion.Concerned
        else -> Emotion.Sad
    }

    private fun render(p: Phrase, lang: Lang) = Phrases.render(p, lang, prefs().style)

    private fun say(p: Phrase, emotion: Emotion = Emotion.Neutral, lang: Lang = this.lang): String {
        val text = render(p, lang)
        listener(AssistantOutput.Say(text, lang, emotion))
        return text
    }

    private fun looksLikeQuestion(text: String): Boolean {
        if (text.trim().endsWith("?") || text.trim().endsWith("؟")) return true
        val first = TextNormalizer.normalize(text).substringBefore(' ')
        return first in QUESTION_WORDS
    }

    companion object {
        private const val OFFER_TTL_MS = 120_000L
        private const val MAX_HISTORY = 12
        private val QUESTION_WORDS = setOf(
            "what", "why", "how", "who", "when", "where", "which", "is", "are", "can", "could", "do", "does", "tell", "explain",
            "ماذا", "لماذا", "كيف", "من", "متي", "اين", "هل", "ما", "شو", "ليش", "وين", "اشرح", "ايش", "مين",
        )
    }
}
