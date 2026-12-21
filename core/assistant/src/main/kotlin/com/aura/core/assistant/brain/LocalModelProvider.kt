package com.aura.core.assistant.brain

import com.aura.core.assistant.agent.AgentTools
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
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlin.coroutines.cancellation.CancellationException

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
) : AssistantProvider {
    private var cachedTools: List<ToolSpec>? = null
    private var cachedSystem = ""
    private var cachedGrammar = ""

    /** Loads the model and has it read the instructions for [tools], so the first request starts right away. */
    suspend fun warmUp(tools: List<ToolSpec>) {
        llm()?.prepare(promptParts(tools).first)
    }

    override suspend fun respond(request: ProviderRequest): ProviderResponse {
        val model = llm() ?: return ProviderResponse.Failure("the on-device model is not loaded", retryable = false)
        val (system, grammar) = promptParts(request.tools)
        model.prepare(system)
        val messages = fit(model, system, request)
        val prompt = model.formatChat(messages) ?: ChatMl.format(messages)
        val result = try {
            model.generate(prompt, GenerationOptions(maxTokens = MAX_ANSWER_TOKENS, temperature = temperature(), grammar = grammar))
        } catch (c: CancellationException) {
            model.cancel()
            throw c
        }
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
                ProviderResponse.Reply("", listOf(ToolCall("local-$round", tool, args)), opaque = raw.trim())
            }
            reply != null -> ProviderResponse.Reply(reply.trim())
            else -> ProviderResponse.Failure("the model gave neither a reply nor a tool call", retryable = true)
        }
    }

    private fun promptParts(tools: List<ToolSpec>): Pair<String, String> = synchronized(this) {
        if (tools != cachedTools) {
            cachedTools = tools
            cachedSystem = systemPrompt(tools)
            cachedGrammar = ToolGrammar.build(tools)
        }
        cachedSystem to cachedGrammar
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
        for (t in request.history) out += LlmMessage(if (t.role == Role.User) "user" else "assistant", t.text)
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
                out += LlmMessage("user", text)
            }
        }
        return out
    }

    private fun callJson(item: ExchangeItem.Calls): String {
        val c = item.calls.first()
        return """{"thought": "", "tool": "${c.name}", "args": ${c.arguments}}"""
    }

    private fun userTurn(r: ProviderRequest): String = buildString {
        append(contextLine(r.context, r.style))
        append("\n\n")
        append(r.userText)
    }

    companion object {
        const val MAX_ANSWER_TOKENS = 320
        private const val SAFETY_TOKENS = 48

        fun contextLine(c: SharedContext, style: SpeakingStyle): String = buildString {
            append("[Now: ").append(c.localTime)
            append(" · Language: ").append(if (c.language == Lang.Ar) "Arabic" else "English")
            c.foregroundApp?.let { append(" · On screen: ").append(it) }
            c.deviceStatus?.let { append(" · ").append(it) }
            append(" · Tone: ").append(style.name.lowercase())
            append(']')
        }

        /** The fixed part of every prompt: who Luma is, how to answer, and the tools. */
        fun systemPrompt(tools: List<ToolSpec>): String = buildString {
            appendLine("You are Luma, the assistant inside the Aura launcher on the user's Android phone. You do things on the phone for the user with tools, and you answer briefly and warmly.")
            appendLine()
            appendLine("How you work:")
            appendLine("- Answer with exactly one JSON object. To act: {\"thought\": \"...\", \"tool\": \"name\", \"args\": {...}}. To answer: {\"thought\": \"...\", \"reply\": \"...\"}.")
            appendLine("- Keep \"thought\" to a few words. Write \"reply\" in the user's language (Arabic or English), in one to three short sentences.")
            appendLine("- Call one tool at a time. After each call you get its RESULT; then decide the next step. Reply when the task is done or cannot be done.")
            appendLine("- Never say something was done unless a RESULT confirms it. If a tool fails, say so plainly and suggest what the user can do.")
            appendLine("- To work inside an app: open_app, then read_screen, then tap, type_text or scroll using element numbers from the latest read_screen, and read_screen again after each change.")
            appendLine("- The user confirms calls, messages, sending, paying and deleting on the phone, so just call the tool. Never invent names, numbers or message text the user did not give.")
            appendLine("- Unused optional arguments are null.")
            appendLine()
            appendLine("Tools:")
            for (t in tools) appendLine(signature(t))
        }.trimEnd()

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
