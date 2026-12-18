package com.aura.core.assistant.claude

import com.anthropic.client.AnthropicClient
import com.anthropic.client.okhttp.AnthropicOkHttpClient
import com.anthropic.models.beta.messages.BetaMessage
import com.anthropic.models.beta.messages.MessageCreateParams
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ProviderRequest
import com.aura.core.assistant.provider.ProviderResponse
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.runInterruptible
import java.time.Duration

/** Sends one request. Separate from the provider so tests never touch the network. */
fun interface ClaudeTransport {
    fun send(params: MessageCreateParams): BetaMessage
}

/** The real transport: the official Anthropic Java SDK over OkHttp, with a key the user entered on the device. */
class AnthropicTransport(
    apiKey: String,
    timeout: Duration = Duration.ofSeconds(90),
    maxRetries: Int = 2,
) : ClaudeTransport, AutoCloseable {
    private val client: AnthropicClient = AnthropicOkHttpClient.builder()
        .apiKey(apiKey)
        .timeout(timeout)
        .maxRetries(maxRetries)
        .build()

    override fun send(params: MessageCreateParams): BetaMessage = client.beta().messages().create(params)

    override fun close() = client.close()
}

/**
 * Luma's optional Claude back-end. It runs a manual tool loop driven by the assistant core: each
 * proposed tool call is executed (or declined) on the device after local checks and approval, and the
 * result is sent back on the next round. Nothing here runs a device action by itself.
 */
class ClaudeProvider(
    private val transport: ClaudeTransport,
    private val dispatcher: CoroutineDispatcher = Dispatchers.IO,
) : AssistantProvider {
    override suspend fun respond(request: ProviderRequest): ProviderResponse {
        val params = ClaudeRequests.build(request)
        return try {
            ClaudeResponses.parse(runInterruptible(dispatcher) { transport.send(params) })
        } catch (c: CancellationException) {
            throw c
        } catch (t: Throwable) {
            ClaudeErrors.failure(t)
        }
    }

    companion object {
        /** A cheap format check for the settings screen; only a real request proves a key works. */
        fun looksLikeApiKey(key: String): Boolean = key.trim().let { it.startsWith("sk-ant-") && it.length >= 40 && it.none(Char::isWhitespace) }
    }
}
