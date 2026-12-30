package com.aura.luma.llm

import com.aura.core.assistant.brain.ChatMl
import com.aura.core.assistant.brain.GenerationOptions
import com.aura.core.assistant.brain.GenerationResult
import com.aura.core.assistant.brain.LlmMessage
import com.aura.core.assistant.brain.StopReason

/** The functions of `llm_jni.cpp`. Text crosses as UTF-8 bytes. */
internal object NativeEngine {
    external fun load(fd: Int, contextTokens: Int, threads: Int, promptThreads: Int, repack: Boolean): Long
    external fun loadProgress(): Int
    external fun stopLoading()
    external fun free(handle: Long)
    external fun description(handle: Long): ByteArray
    external fun facts(handle: Long, out: LongArray)
    external fun systemInfo(): ByteArray
    external fun formatChat(handle: Long, roles: Array<ByteArray>, contents: Array<ByteArray>, assistantStart: Boolean): ByteArray?
    external fun countTokens(handle: Long, text: ByteArray): Int
    external fun prime(handle: Long, a: ByteArray, b: ByteArray): Boolean
    external fun generate(
        handle: Long, prompt: ByteArray, maxTokens: Int, temperature: Float, topP: Float, seed: Int, grammar: ByteArray?, stats: LongArray,
    ): ByteArray
    external fun arm(handle: Long)
    external fun cancel(handle: Long)
    external fun saveState(handle: Long, fd: Int): Boolean
    external fun loadState(handle: Long, fd: Int): Boolean
}

/**
 * A model loaded in this process. Calls are made one at a time ([cancel] excepted: it stops the
 * one that is running). The native library must be loaded before the first use.
 */
internal class LoadedModel private constructor(private val handle: Long) : AutoCloseable {
    /** Held during every call into the model. */
    private val lock = Any()
    /** Held while cancelling and while freeing, so that a late [cancel] never reaches a freed model. */
    private val lifeLock = Any()
    @Volatile private var closing = false
    private var freed = false

    val description: String
    val contextTokens: Int
    val trainedContext: Int
    val sizeBytes: Long

    init {
        val facts = LongArray(3)
        NativeEngine.facts(handle, facts)
        contextTokens = facts[0].toInt()
        trainedContext = facts[1].toInt()
        sizeBytes = facts[2]
        description = NativeEngine.description(handle).decodeToString()
    }

    fun formatChat(messages: List<LlmMessage>, assistantStart: Boolean): String? = use {
        NativeEngine.formatChat(
            handle, Array(messages.size) { messages[it].role.encodeToByteArray() }, Array(messages.size) { messages[it].content.encodeToByteArray() }, assistantStart,
        )?.decodeToString()
    }

    /** The prompt for [messages]: in the model's own format, or ChatML when that isn't known. */
    fun prompt(messages: List<LlmMessage>, assistantStart: Boolean = true): String = formatChat(messages, assistantStart) ?: ChatMl.format(messages, assistantStart)

    fun countTokens(text: String): Int = use { NativeEngine.countTokens(handle, text.encodeToByteArray()) }

    /** Reads the instructions [system], so that the next [generate] only reads what follows them. */
    fun prepare(system: String): Boolean {
        // What two prompts that differ only in the user's words share is exactly the instructions.
        val (a, b) = listOf("A", "?").map { prompt(listOf(LlmMessage("system", system), LlmMessage("user", it))).encodeToByteArray() }
        return use { NativeEngine.prime(handle, a, b) }
    }

    /** [begin] is asked once it is this call's turn, after which [cancel] is meant for it; nothing is generated if it says no. */
    fun generate(prompt: String, o: GenerationOptions, begin: () -> Boolean = { true }): GenerationResult = use {
        if (!begin()) return GenerationResult("", StopReason.Cancelled)
        val stats = LongArray(6)
        val bytes = NativeEngine.generate(handle, prompt.encodeToByteArray(), o.maxTokens, o.temperature, o.topP, o.seed, o.grammar?.encodeToByteArray(), stats)
        val stop = StopReason.entries[stats[0].toInt()]
        val text = bytes.decodeToString()
        GenerationResult(
            text = if (stop == StopReason.Error) "" else text,
            stop = stop,
            promptTokens = stats[1].toInt(),
            reusedTokens = stats[2].toInt(),
            generatedTokens = stats[3].toInt(),
            promptMillis = stats[4],
            answerMillis = stats[5],
            error = text.takeIf { stop == StopReason.Error },
        )
    }

    fun cancel() = synchronized(lifeLock) { if (!freed) NativeEngine.cancel(handle) }

    fun saveState(fd: Int): Boolean = use { NativeEngine.saveState(handle, fd) }

    fun loadState(fd: Int): Boolean = use { NativeEngine.loadState(handle, fd) }

    override fun close() {
        closing = true
        cancel()
        synchronized(lock) {
            synchronized(lifeLock) {
                if (freed) return
                freed = true
                NativeEngine.free(handle)
            }
        }
    }

    private inline fun <T> use(block: () -> T): T = synchronized(lock) {
        // First ready for a new call, then checked: a close() in between either shows here or stops the call.
        synchronized(lifeLock) { if (!freed) NativeEngine.arm(handle) }
        check(!closing) { "the model was unloaded" }
        block()
    }

    companion object {
        /** Loads the model in the open file [fd], which is closed afterwards; throws with the reason if that fails. */
        fun load(fd: Int, contextTokens: Int, threads: Int, promptThreads: Int, repack: Boolean): LoadedModel =
            LoadedModel(NativeEngine.load(fd, contextTokens, threads, promptThreads, repack))
    }
}
