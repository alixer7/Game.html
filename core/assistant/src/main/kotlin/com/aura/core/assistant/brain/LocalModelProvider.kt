package com.aura.core.assistant.brain

import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.ScreenView
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ExchangeItem
import com.aura.core.assistant.provider.ProviderRequest
import com.aura.core.assistant.provider.ProviderResponse
import com.aura.core.assistant.provider.Role
import com.aura.core.assistant.provider.SharedContext
import com.aura.core.assistant.provider.ToolCall
import com.aura.core.assistant.provider.ToolSpec
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.SpeakingStyle
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive

/**
 * Luma's on-device brain: a language model on the phone deciding, one step at a time, which of
 * Luma's tools to call. It is an [AssistantProvider] like the external one, so every call it
 * proposes goes through the same planner, capability checks and approval cards, and it sees
 * the same tools. Nothing it reads leaves the phone.
 *
 * The prompt is laid out for speed on a phone: the instructions and the tool list come first
 * and never change, so the model reads them once and keeps them; the time, the app in front and
 * the battery go into the user's turn. Answers are constrained by [ToolGrammar], so they always
 * parse. When a long task fills the model's memory, older tool results are shortened first.
 */
class LocalModelProvider(
    /** The model, loaded first if it isn't; null if there is none or it cannot be loaded. */
    private val llm: suspend () -> LocalLlm?,
    private val temperature: () -> Float = { 0.2f },
    /** What went wrong the last time the model was needed, if anything. */
    private val problem: () -> BrainProblem? = { null },
) : AssistantProvider {
    private var cachedTools: List<ToolSpec>? = null
    private var cachedSystem = ""

    /** Loads the model and has it read the instructions for [tools], so the first request starts right away. */
    suspend fun warmUp(tools: List<ToolSpec>) {
        llm()?.prepare(system(tools))
    }

    override suspend fun respond(request: ProviderRequest): ProviderResponse = try {
        answer(request)
    } catch (_: ModelGoneException) {
        // Android took the memory back since the last step; once more with the model loaded again.
        try {
            answer(request)
        } catch (_: ModelGoneException) {
            ProviderResponse.Failure("the model's process ended twice", retryable = false, problem = BrainProblem.Crashed)
        }
    }

    private suspend fun answer(request: ProviderRequest): ProviderResponse {
        val model = llm() ?: return ProviderResponse.Failure("the on-device model is not loaded", retryable = false, problem = problem() ?: BrainProblem.Missing)
        val system = system(request.tools)
        model.prepare(system)
        val messages = fit(model, system, request)
        val prompt = model.formatChat(messages) ?: ChatMl.format(messages)
        // What the answer may be about: everything said, and what the tools found.
        val without = ToolGrammar.Script.entries.filterTo(HashSet()) { script ->
            (script != ToolGrammar.Script.Arabic || request.context.language != Lang.Ar) && messages.drop(1).none { script.isIn(it.content) }
        }
        // Taps and typing go to what the model has seen last.
        val results = request.exchange.filterIsInstance<ExchangeItem.Results>().flatMap { it.results }
        val screen = results.asReversed().firstNotNullOfOrNull { ScreenView.listed(it.content) }
        val options = GenerationOptions(
            maxTokens = MAX_ANSWER_TOKENS, temperature = temperature(),
            grammar = ToolGrammar.build(request.tools, without, screen, request.spent),
        )
        val result = model.generate(prompt, options)
        return when (result.stop) {
            StopReason.Cancelled -> ProviderResponse.Failure("cancelled", retryable = false)
            StopReason.Error -> ProviderResponse.Failure(result.error ?: "the model failed", retryable = true)
            StopReason.End, StopReason.Length -> parse(result.text, request.exchange.size)
        }
    }

    /** Turns the model's JSON into a reply or one tool call; the raw text is kept to replay it exactly. */
    internal fun parse(raw: String, round: Int): ProviderResponse {
        val obj = runCatching { Json.parseToJsonElement(raw.trim()).jsonObject }.getOrNull()
            ?: return ProviderResponse.Failure("the model's answer was cut off", retryable = true)
        val reply = (obj["reply"] as? JsonPrimitive)?.contentOrNull
        val tool = (obj["tool"] as? JsonPrimitive)?.contentOrNull
        return when {
            tool != null -> {
                val args = AgentTools.clean(obj["args"] as? JsonObject ?: JsonObject(emptyMap()))
                ProviderResponse.Reply("", listOf(ToolCall("local-$round", tool, args)), opaque = raw.trim(), last = (obj["done"] as? JsonPrimitive)?.booleanOrNull == true)
            }
            reply != null -> ProviderResponse.Reply(reply.trim())
            else -> ProviderResponse.Failure("the model gave neither a reply nor a tool call", retryable = true)
        }
    }

    private fun system(tools: List<ToolSpec>): String = synchronized(this) {
        if (tools != cachedTools) {
            cachedTools = tools
            cachedSystem = systemPrompt(tools)
        }
        cachedSystem
    }

    /**
     * The chat for this step. If it would not fit next to the answer, tool results are cut down
     * from the oldest, then the oldest conversation turns are dropped.
     */
    private fun fit(model: LocalLlm, system: String, request: ProviderRequest): List<LlmMessage> {
        val budget = model.contextTokens - MAX_ANSWER_TOKENS - SAFETY_TOKENS
        val results = request.exchange.count { it is ExchangeItem.Results }
        var history = request.history
        var keepFull = results
        while (true) {
            val messages = messages(system, request.copy(history = history), keepFull)
            val size = model.countTokens(model.formatChat(messages) ?: ChatMl.format(messages))
            if (size <= budget) return messages
            when {
                keepFull > 1 -> keepFull--
                history.isNotEmpty() -> history = history.drop(2)
                keepFull == 1 -> keepFull = 0
                else -> return messages
            }
        }
    }

    /** [keepFull]: how many of the latest tool results stay whole; older ones keep their first line. */
    private fun messages(system: String, request: ProviderRequest, keepFull: Int): List<LlmMessage> {
        val out = ArrayList<LlmMessage>()
        out += LlmMessage("system", system)
        // Past answers look like the ones it is to give.
        for (t in request.history) out += if (t.role == Role.User) LlmMessage("user", t.text) else LlmMessage("assistant", """{"thought": "", "reply": ${JsonPrimitive(t.text)}}""")
        out += LlmMessage("user", userTurn(request))
        val results = request.exchange.filterIsInstance<ExchangeItem.Results>()
        var seen = 0
        for (item in request.exchange) when (item) {
            is ExchangeItem.Calls -> out += LlmMessage("assistant", (item.opaque as? String) ?: callJson(item))
            is ExchangeItem.Results -> {
                seen++
                val full = results.size - seen < keepFull
                val text = item.results.joinToString("\n") { r ->
                    val body = if (full) r.content else r.content.lineSequence().first().take(160) + " …"
                    (if (r.isError) "RESULT (error): " else "RESULT: ") + body
                }
                out += LlmMessage("user", "$text\n$WHAT_NEXT")
            }
        }
        return out
    }

    private fun callJson(item: ExchangeItem.Calls): String {
        val c = item.calls.first()
        return """{"thought": "", "tool": "${c.name}", "args": ${c.arguments}, "done": false}"""
    }

    private fun userTurn(r: ProviderRequest): String = buildString {
        append(contextLine(r.context, r.style))
        r.namedApp?.let { append("\n[Named app: ").append(it).append(". If no tool does this directly, open it or search in it, then work on its screen.]") }
        append("\n\n")
        append(r.userText)
    }

    companion object {
        const val MAX_ANSWER_TOKENS = 320
        private const val SAFETY_TOKENS = 48

        /** Small models take a RESULT for the end of the story, or forget that only a reply reaches the user. */
        private const val WHAT_NEXT = "(Now the next call, or \"reply\" with what the user wants to know.)"

        fun contextLine(c: SharedContext, style: SpeakingStyle): String = buildString {
            append("[Now: ").append(c.localTime)
            append(" · Language: ").append(if (c.language == Lang.Ar) "Arabic" else "English")
            c.foregroundApp?.let { append(" · On screen: ").append(it) }
            c.deviceStatus?.let { append(" · ").append(it) }
            append(" · Tone: ").append(style.name.lowercase())
            append(']')
        }

        /** The fixed part of every prompt: who Luma is, how to answer, the tools, and examples of using them. */
        fun systemPrompt(tools: List<ToolSpec>): String = buildString {
            append(INSTRUCTIONS)
            val offered = tools.associateBy { it.name }
            for (g in BrainTools.groups) {
                val here = g.tools.mapNotNull { offered[it.name] }
                if (here.isEmpty()) continue
                append("\n\n").append(g.title).append(':')
                for (t in here) append('\n').append(signature(t))
            }
            val others = tools.filter { t -> BrainTools.all.none { it.name == t.name } }
            if (others.isNotEmpty()) append("\n\nMore:")
            for (t in others) append('\n').append(signature(t))
            append("\n\nExamples")
            for (e in BrainTools.examples) {
                if (e.turns.any { turn -> CALLED.find(turn)?.let { it.groupValues[1] !in offered } == true }) continue
                append("\n\nUser: ").append(e.request)
                for (turn in e.turns) append('\n').append(turn)
            }
        }

        private val CALLED = Regex("\"tool\": \"([a-z_]+)\"")

        private val INSTRUCTIONS = """
            You are Luma, the assistant built into the user's Android phone. You get things done with the tools below, and you chat briefly and warmly.

            Every answer is one JSON object, either a tool call:
            {"thought": "...", "tool": "...", "args": {...}, "done": true}
            or words for the user:
            {"thought": "...", "reply": "..."}

            - "thought": a few words on what to do next.
            - "done": true when nothing of the request is left after this call; the phone then tells the user the result itself. false when something is left to do, or when you need the RESULT to answer.
            - "reply" is the only way to tell the user something yourself.
            - One call at a time. You get its RESULT, then go on from there.
            - Use the most direct tool. What is on the phone (calendar, messages, contacts, notes, files, settings) has its own tools: don't open an app for it. Work an app's screen only when no other tool does the job.
            - Small talk, general knowledge, translation and writing need no tool: reply.
            - Take names, times and texts as the user said them, and never make any up. Arguments you don't need are null.
            - The phone itself asks the user before anything is sent, called, paid or deleted, so just call the tool.
            - Say only what a RESULT shows. If something failed, try another way or say so.
            - Reply in the user's language, in one to three short sentences.
        """.trimIndent()

        private fun signature(t: ToolSpec): String {
            val props = t.schema["properties"] as? JsonObject ?: JsonObject(emptyMap())
            val required = (t.schema["required"] as? JsonArray)?.map { it.jsonPrimitive.content }.orEmpty().toSet()
            val args = props.entries.joinToString(", ") { (name, s) ->
                val schema = s as JsonObject
                val enum = (schema["enum"] as? JsonArray)?.map { it.jsonPrimitive.content }
                val type = enum?.joinToString("|") ?: when (schema["type"]?.jsonPrimitive?.content) {
                    "integer", "number" -> "number"
                    "boolean" -> "true|false"
                    else -> "text"
                }
                "$name${if (name in required) "" else "?"}: $type"
            }
            return "${t.name}($args) — ${t.description}"
        }
    }
}
