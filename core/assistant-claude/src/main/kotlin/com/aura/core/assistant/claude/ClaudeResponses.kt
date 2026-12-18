package com.aura.core.assistant.claude

import com.anthropic.errors.AnthropicIoException
import com.anthropic.errors.AnthropicServiceException
import com.anthropic.models.beta.messages.BetaMessage
import com.anthropic.models.beta.messages.BetaStopReason
import com.aura.core.assistant.provider.ProviderResponse
import com.aura.core.assistant.provider.ToolCall
import kotlinx.serialization.json.JsonObject

object ClaudeResponses {
    fun parse(message: BetaMessage): ProviderResponse {
        val stop = message.stopReason().orElse(null)
        // Check the stop reason before reading any content.
        if (stop == BetaStopReason.REFUSAL) {
            return ProviderResponse.Refused(message.stopDetails().flatMap { it.explanation() }.orElse(null))
        }
        if (stop == BetaStopReason.MODEL_CONTEXT_WINDOW_EXCEEDED) {
            return ProviderResponse.Failure("the conversation is too long", retryable = false)
        }
        val texts = ArrayList<String>()
        val calls = ArrayList<ToolCall>()
        for (block in message.content()) {
            block.text().ifPresent { texts += it.text() }
            block.toolUse().ifPresent { use ->
                val args = JsonBridge.toKotlin(use._input()) as? JsonObject ?: JsonObject(emptyMap())
                calls += ToolCall(use.id(), use.name(), args)
            }
        }
        val text = texts.joinToString("\n").trim()
        if (stop == BetaStopReason.MAX_TOKENS) {
            // A cut-off response may end inside a tool call: never propose a possibly truncated action.
            return if (text.isNotEmpty()) ProviderResponse.Reply(text)
            else ProviderResponse.Failure("the reply was cut off", retryable = false)
        }
        return ProviderResponse.Reply(text, calls, opaque = message)
    }
}

object ClaudeErrors {
    /** The SDK has already retried these statuses; the flag tells the UI whether trying later can help. */
    fun retryable(status: Int): Boolean = status == 408 || status == 409 || status == 429 || status >= 500

    fun describe(status: Int): String = when (status) {
        400 -> "the request was rejected"
        401 -> "the API key was rejected"
        402 -> "the API account needs billing attention"
        403 -> "the API key is not allowed to do this"
        404 -> "the model was not found"
        413 -> "the request is too large"
        429 -> "too many requests right now"
        529 -> "the service is overloaded"
        in 500..599 -> "the service had an error"
        else -> "unexpected response"
    } + " (HTTP $status)"

    fun failure(t: Throwable): ProviderResponse.Failure = when (t) {
        is AnthropicServiceException -> ProviderResponse.Failure(describe(t.statusCode()), retryable(t.statusCode()))
        is AnthropicIoException -> ProviderResponse.Failure("network error", retryable = true)
        else -> ProviderResponse.Failure(t.javaClass.simpleName + (t.message?.let { ": $it" } ?: ""), retryable = false)
    }
}
