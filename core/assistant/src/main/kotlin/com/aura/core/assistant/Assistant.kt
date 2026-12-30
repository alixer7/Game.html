package com.aura.core.assistant

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.AgentRouting
import com.aura.core.assistant.agent.AgentTool
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.Exposure
import com.aura.core.assistant.agent.ModelArguments
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.auth.ApprovalChannel
import com.aura.core.assistant.auth.ApprovalRequest
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.brain.BrainProblem
import com.aura.core.assistant.brain.BrainTools
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.EverydayPending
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
import com.aura.core.assistant.provider.ToolSpec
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
import java.time.DayOfWeek
import java.time.ZonedDateTime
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
    /** Runs agent tools (other apps' screens, notifications, calendar…); null where there are none. */
    private val agentHost: AgentHost? = null,
    /** Installed apps, to notice a request aimed at one ("message Sara on WhatsApp"). */
    private val appNames: () -> List<String> = { emptyList() },
    /** The days off where the user lives, for a model's "weekdays". */
    private val weekend: () -> Set<DayOfWeek> = { Repeat.WEEKEND },
    private val listener: (AssistantOutput) -> Unit,
) {
    /** Most tool calls an external provider may make for one request. */
    var maxToolRounds = 8

    private data class Clarification(val result: PlanResult.Clarify, val queue: List<Intent>, val acc: List<PlannedStep>, val lang: Lang)
    private data class Offer(val action: Action, val atMs: Long)
    private data class Outcome(val completed: Int, val total: Int, val failure: ActionResult.Failed?, val texts: List<String>, val outputs: List<String> = emptyList())

    private val inputLock = Mutex()
    private var lang = Lang.En

    /** Language of the user's latest request (follows each utterance that contains letters). */
    val language: Lang get() = lang
    private var clarification: Clarification? = null
    private var offer: Offer? = null
    private var job: Job? = null
    @Volatile private var lastUndo: UndoHandle? = null
    /** Luma mentions that she could use a bigger brain once, not with every question. */
    private var brainHinted = false
    private val history = ArrayDeque<ChatTurn>()

    val busy: Boolean get() = job?.isActive == true

    /**
     * Handles a typed or transcribed utterance. [toBrain] skips the built-in commands: for a request
     * they took for something else.
     */
    fun submit(text: String, toBrain: Boolean = false): Job = scope.launch { inputLock.withLock { handle(text, toBrain) } }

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

    private suspend fun handle(text: String, toBrain: Boolean) {
        val u = parser.parse(text)
        if (text.any { it.isLetter() }) lang = u.lang
        if (toBrain) brain()?.let { b ->
            clarification = null
            offer = null
            val turnLang = lang
            startJob { converse(b, text, turnLang) }
            return
        }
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
            // An offer that got no yes is dropped; a question about the request is asked again.
            if (!u.understood && c.result.pending !is EverydayPending.Offer) {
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

        // 4. Beyond the built-in commands, or a task in another app: Luma's brain, on the phone or
        //    (only with consent) external.
        val brain = brain()
        val intents = planner.combine(u.intents)
        if (intents.any { it is Intent.Unknown } || (brain != null && (AgentRouting.wantsAgent(text, intents, appNames(), planner::handlesNatively) || intents.any { planner.cannotResolve(it, lang) }))) {
            if (brain != null) {
                val turnLang = lang
                startJob { converse(brain, text, turnLang) }
            } else withoutBrain(text)
            return
        }

        planAll(intents, lang, emptyList())
    }

    /** Beyond the built-in commands, and no brain to ask: Luma offers to look a question up instead. */
    private fun withoutBrain(text: String) {
        val chosen = prefs().provider.kind == ProviderKind.OnDevice
        planner.openOnly(text, lang)?.let { return proceed(it, emptyList(), emptyList(), lang) }
        if (!looksLikeQuestion(text)) {
            // Several words are a request she might manage with a brain; one or two more likely a slip.
            val hint = !chosen && !brainHinted && agentHost != null && text.trim().split(Regex("\\s+")).size > 2
            if (hint) brainHinted = true
            say(Phrase(if (chosen) "brain_not_ready" else if (hint) "not_understood_brain" else "not_understood"), if (chosen) Emotion.Sheepish else Emotion.Confused)
            return
        }
        val hint = if (chosen) "brain_not_ready" else "external_ai_hint"
        if (agentHost == null) return say(Phrase(hint), Emotion.Confused).let { }
        val question = if (brainHinted && !chosen) Phrase("offer_web_search") else Phrase("offer_web_search_first", "hint" to render(Phrase(hint), lang))
        brainHinted = true
        ask(planner.offerWebSearch(text.trim(), question, lang), emptyList(), emptyList(), lang)
    }

    private fun brain(): AssistantProvider? {
        val p = prefs().provider
        return when (p.kind) {
            ProviderKind.Local -> null
            ProviderKind.OnDevice -> providerFor(ProviderKind.OnDevice)
            ProviderKind.Claude -> if (p.consentGiven) providerFor(ProviderKind.Claude) else null
        }
    }

    /**
     * The tools a brain may call: on the phone, those a small model handles well; externally, only
     * what the user shares.
     * Those for other apps' screens are left out while the user keeps Luma off them.
     */
    fun toolsFor(onDevice: Boolean): List<ToolSpec> {
        val p = prefs()
        if (onDevice && agentHost != null) return BrainTools.all.filter { p.agent.screenControl || !BrainTools.needsScreen(it.name) }
        val agent = if (agentHost == null) emptyList() else AgentTools.forExternal(p.provider)
        return ToolBridge.specs + agent.filter { p.agent.screenControl || !it.needsScreenControl }.map { it.spec }
    }

    private fun undoLast() {
        val undo = lastUndo
        if (undo == null) say(Phrase("undo_nothing")) else {
            lastUndo = null
            startJob { if (undo.undo()) say(Phrase("undone"), Emotion.Happy) else say(Phrase("undo_failed"), Emotion.Sad) }
        }
    }

    private fun planAll(intents: List<Intent>, lang: Lang, acc: List<PlannedStep>) {
        val steps = acc.toMutableList()
        for ((i, intent) in intents.withIndex()) {
            when (val r = planner.plan(intent, lang)) {
                is PlanResult.Steps -> {
                    r.notes.forEach { say(it, Emotion.Concerned, lang) }
                    steps += r.steps
                }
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
            is PlanResult.Steps -> {
                result.notes.forEach { say(it, Emotion.Concerned, lang) }
                planAll(queue, lang, acc + result.steps)
            }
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

    /**
     * Runs [steps] and tells the user how they go. With [narrate] off a brain is running them and does
     * the talking: only a missing permission is still said, since just the user can grant it.
     */
    private suspend fun execute(steps: List<PlannedStep>, lang: Lang, narrate: Boolean = true): Outcome {
        var completed = 0
        var failure: ActionResult.Failed? = null
        val texts = ArrayList<String>()
        val outputs = ArrayList<String>()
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
                    e.result.output?.let { outputs += it }
                    e.result.undo?.let { lastUndo = it }
                }
                is TaskEvent.StepFailed -> {
                    failure = e.result
                    val phrase = failurePhrase(e.result, lang)
                    val userMustAct = e.result.reason == FailReason.PermissionMissing || e.result.reason == FailReason.CapabilityUnavailable
                    texts += if (narrate || userMustAct) say(phrase, failureEmotion(e.result), lang) else render(phrase, lang)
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
        return Outcome(completed, steps.size, failure, texts, outputs)
    }

    // ---- External provider loop ------------------------------------------------------------ //

    private suspend fun converse(provider: AssistantProvider, text: String, lang: Lang) {
        val p = prefs()
        val onDevice = p.provider.kind == ProviderKind.OnDevice
        val tools = toolsFor(onDevice)
        val rounds = if (onDevice) p.localModel.maxSteps.coerceIn(1, 40) else maxToolRounds
        val exchange = ArrayList<ExchangeItem>()
        // How often each call came to the same result: a model that goes round in circles is told so, then stopped.
        val outcomes = HashMap<String, Int>()
        val spent = ArrayList<ToolCall>()
        val namedApp = if (onDevice) AgentRouting.appMentioned(text, appNames()) else null
        var final: String? = null
        var mood = Emotion.Neutral
        // Fixed for the whole exchange: every round must resend exactly the same prefix, or a provider
        // that replays its own reasoning (Claude's thinking blocks) would see an edited history.
        val context = contextFor(lang)
        val pastTurns = synchronized(history) { history.toList() }
        listener(AssistantOutput.Thinking(true))
        try {
            for (round in 0..rounds) {
                val request = ProviderRequest(
                    history = pastTurns, userText = text, context = context,
                    tools = tools, exchange = exchange.toList(), model = p.provider.model, effort = p.provider.effort, style = p.style,
                    namedApp = namedApp, spent = spent.toList(),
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
                        say(Phrase(if (onDevice) brainTrouble(response.problem) else "external_ai_error"), Emotion.Sad, lang)
                        return
                    }
                    is ProviderResponse.Reply -> {
                        if (response.toolCalls.isEmpty() || round == rounds) {
                            final = response.text.ifBlank { if (round == rounds) render(Phrase("agent_step_limit"), lang) else response.text }
                            break
                        }
                        exchange += ExchangeItem.Calls(response.text.ifBlank { null }, response.toolCalls, response.opaque)
                        val ran = ArrayList<Ran>()
                        for (call in response.toolCalls) {
                            ran += runToolCall(call, text, lang, p, external = !onDevice, before = exchange)
                            // Luma asked the user a question on the device; the conversation continues locally.
                            if (ran.last().waiting) return
                        }
                        // That was all there was to do: what came of it needs no more of the model.
                        if (response.last && ran.all { it.told != null }) {
                            final = ran.mapNotNull { it.told }.filter { it.isNotBlank() }.joinToString("\n")
                            mood = if (ran.any { it.result.isError }) Emotion.Neutral else Emotion.Happy
                            break
                        }
                        val results = response.toolCalls.zip(ran) { call, r ->
                            val times = outcomes.merge("${call.name}${call.arguments}\n${r.result.content}", 1, Int::plus)!!
                            // Something new: what led nowhere before may lead somewhere now.
                            if (times == 1) spent.clear() else spent += call
                            if (times == MAX_SAME_OUTCOME) final = render(Phrase("agent_stuck"), lang)
                            if (times == 1) r.result else r.result.copy(content = r.result.content + "\n" + SAME_AGAIN)
                        }
                        if (final != null) break
                        exchange += ExchangeItem.Results(results)
                    }
                }
            }
        } finally {
            listener(AssistantOutput.Thinking(false))
        }
        final?.takeIf { it.isNotBlank() }?.let { reply ->
            listener(AssistantOutput.Say(reply, lang, mood))
            synchronized(history) {
                history.addLast(ChatTurn(Role.User, text))
                history.addLast(ChatTurn(Role.Assistant, reply))
                while (history.size > MAX_HISTORY) history.removeFirst()
            }
        }
    }

    private fun brainTrouble(problem: BrainProblem?): String = when (problem) {
        null -> "brain_failed"
        BrainProblem.Missing -> "brain_not_ready"
        BrainProblem.NotEnoughMemory -> "brain_no_memory"
        BrainProblem.BadFile -> "brain_bad_file"
        BrainProblem.Crashed -> "brain_crashed"
    }

    /**
     * What came of a tool call. [told]: the same in Luma's words, for the user; empty if they were
     * told already, null if only the model can make something of it. [waiting]: the user is being asked.
     */
    private class Ran(val result: ToolResult, val told: String? = null, val waiting: Boolean = false)

    /** [said]: the user's request the model is working on; [before]: its calls so far and what came of them. */
    private suspend fun runToolCall(call: ToolCall, said: String, lang: Lang, p: LumaPrefs, external: Boolean, before: List<ExchangeItem>): Ran {
        ToolBridge.problemWith(call, ZonedDateTime.now(clock))?.let { return Ran(ToolResult(call.id, "error: $it", isError = true)) }
        val intent = ToolBridge.toIntent(call)
        if (intent == null) {
            val tool = AgentTools.find(call.name) ?: return Ran(ToolResult(call.id, "error: unknown tool or invalid arguments", isError = true))
            return runAgentTool(tool, call, said, lang, external, before)
        }
        return when (val plan = planner.plan(intent, lang)) {
            is PlanResult.Answer -> {
                val answer = render(plan.phrase, lang)
                val content = if (external && intent is Intent.Status && !p.provider.shareDeviceStatus) "not shared: the user has not allowed sharing device status" else answer
                Ran(ToolResult(call.id, content), told = answer)
            }
            is PlanResult.Clarify -> {
                inputLock.withLock { ask(plan, emptyList(), emptyList(), lang) }
                Ran(ToolResult(call.id, "waiting: the user is choosing on the device"), waiting = true)
            }
            is PlanResult.Steps -> {
                val o = execute(plan.steps, lang, narrate = false)
                val opened = plan.steps.any { it.action is Action.OpenApp || it.action is Action.SearchInApp || it.action is Action.OpenPanel }
                val notes = plan.notes.map { render(it, lang) }
                val content = when {
                    // What happened as the device reports it, else as Luma would have told the user.
                    o.completed == o.total -> "done: " + (notes + o.outputs.ifEmpty { o.texts }).joinToString(" ") + if (opened) screenNote(external) else ""
                    else -> why(o)
                }
                Ran(ToolResult(call.id, content, isError = o.completed != o.total), told(o, notes))
            }
        }
    }

    /** What the user hears of [o] when nothing comes after it; null when they should hear it from the model. */
    private fun told(o: Outcome, notes: List<String> = emptyList()): String? = when (o.failure?.reason) {
        null -> (notes + o.texts).joinToString(" ").takeIf { it.isNotBlank() }
        // They were told as it happened: it takes something of them.
        FailReason.PermissionMissing, FailReason.CapabilityUnavailable -> ""
        FailReason.Denied, FailReason.Expired, FailReason.Cancelled -> o.texts.lastOrNull()
        // The model may know another way.
        else -> null
    }

    /**
     * An agent tool call: checked against its schema and the user's sharing choices, its times
     * settled, previewed by the device (names resolved, risk assessed), then run as a task step, so
     * a sensitive one waits for the user's approval like any other.
     */
    private suspend fun runAgentTool(tool: AgentTool, call: ToolCall, said: String, lang: Lang, external: Boolean, before: List<ExchangeItem>): Ran {
        fun refused(why: String) = Ran(ToolResult(call.id, why, isError = true))
        val host = agentHost ?: return refused("error: not available on this device")
        if (external && !AgentTools.allowedExternally(tool.exposure, prefs().provider)) return refused("not shared: the user has not allowed sharing this with an online assistant")
        val given = AgentTools.clean(call.arguments)
        AgentTools.validate(tool, given)?.let { return refused("error: $it") }
        val lookedUp = before.any { i -> i is ExchangeItem.Calls && i.calls.any { it.name == "list_events" || it.name == "list_reminders" } }
        val settled = ModelArguments.settle(AgentCall(call.name, given), said, ZonedDateTime.now(clock), weekend(), lookedUp)
        settled.error?.let { return refused("error: $it") }
        val preview = host.preview(AgentCall(call.name, settled.args))
        preview.error?.let { return refused("error: $it") }
        val risk = maxOf(preview.risk, tool.baseRisk)
        val action = Action.Agent(call.name, preview.call.args, preview.summary, risk, tool.capability, preview.voiceApprovable)
        val o = execute(listOf(PlannedStep(action, confirm = Phrase("agent_confirm", "summary" to preview.summary))), lang, narrate = false)
        val content = when {
            o.completed == o.total -> o.outputs.joinToString("\n").ifBlank { "done" } + if (tool.showsScreen) screenNote(external) else ""
            else -> why(o)
        }
        return Ran(ToolResult(call.id, content, isError = o.completed != o.total), told(o))
    }

    /** Why a task stopped, for the model that asked for it. */
    private fun why(o: Outcome): String = when (o.failure?.reason) {
        FailReason.Denied -> "declined by the user"
        FailReason.Expired -> "not approved in time"
        else -> "failed: " + (o.failure?.output ?: o.texts.lastOrNull() ?: "unknown error")
    }

    /**
     * The screen a step brought up, for the model to go on from without asking for it: a step saved
     * is seconds saved on a phone. Empty when the model may not see screens.
     */
    private suspend fun screenNote(external: Boolean): String {
        val p = prefs()
        if (!p.agent.screenControl || (external && !AgentTools.allowedExternally(Exposure.Screen, p.provider))) return ""
        return agentHost?.screenNow()?.let { "\nNow on screen:\n$it" }.orEmpty()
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
        FailReason.NotFound, FailReason.Unsupported, FailReason.Blocked, FailReason.Error ->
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
        /** A call that came to the same result this often is not going to come to another. */
        private const val MAX_SAME_OUTCOME = 4
        private const val SAME_AGAIN = "(The same as before. If that doesn't help, do something else, or say what is missing.)"
        private val QUESTION_WORDS = setOf(
            "what", "what's", "why", "how", "how's", "who", "who's", "when", "when's", "where", "where's", "which", "is", "are", "can", "could", "do", "does", "did", "was", "were", "tell", "explain",
            "translate", "define", "meaning", "definition", "synonym", "spell", "convert", "compare", "recommend", "suggest", "recipe",
            "ماذا", "لماذا", "كيف", "من", "متي", "اين", "هل", "ما", "شو", "ليش", "وين", "اشرح", "ايش", "وش", "مين", "كم", "ليه", "ازاي", "فين", "امتي", "ترجم", "ترجمي", "معني", "عرف", "قارن", "اقترح", "وصفه",
        )
    }
}
