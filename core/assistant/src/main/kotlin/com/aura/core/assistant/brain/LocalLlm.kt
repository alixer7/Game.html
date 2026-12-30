package com.aura.core.assistant.brain

/** One message of a chat given to a language model. [role] is "system", "user" or "assistant". */
data class LlmMessage(val role: String, val content: String)

data class GenerationOptions(
    val maxTokens: Int = 384,
    val temperature: Float = 0.2f,
    val topP: Float = 0.9f,
    /** GBNF grammar the output must follow (llama.cpp syntax); null for free text. */
    val grammar: String? = null,
    val seed: Int = 1,
)

enum class StopReason { End, Length, Cancelled, Error }

data class GenerationResult(
    val text: String,
    val stop: StopReason,
    /** Tokens of the prompt the model had to read. */
    val promptTokens: Int = 0,
    /** Of those, tokens it kept from the previous request instead of reading again. */
    val reusedTokens: Int = 0,
    val generatedTokens: Int = 0,
    /** Time spent reading the prompt, and writing the answer. */
    val promptMillis: Long = 0,
    val answerMillis: Long = 0,
    val error: String? = null,
)

/**
 * Marks around each message's content in a formatted prompt. A model reads what is between them as
 * plain text, even if it contains the model's own control words, so a message, a web page or a
 * screen that Luma reads cannot pose as her instructions.
 */
object ContentMarks {
    const val START = '\u0001'
    const val END = '\u0002'

    fun wrap(content: String): String = START + content.replace(START, ' ').replace(END, ' ') + END
}

/**
 * A language model running on the phone (llama.cpp on Android; fakes in tests). Implementations
 * keep what they read between calls: a prompt that starts like the previous one is only read
 * from where it differs, which is what makes multi-step work on a phone quick enough.
 */
interface LocalLlm {
    /** Model name for display and logs. */
    val name: String

    /** Most tokens the model can hold (prompt plus answer). */
    val contextTokens: Int

    /**
     * Formats [messages] in the model's own chat format, with [ContentMarks] around their content;
     * null if the model's format is not known.
     */
    fun formatChat(messages: List<LlmMessage>, addAssistantStart: Boolean = true): String?

    fun countTokens(text: String): Int

    /**
     * Gets ready for prompts that start with these instructions, so that the next [generate] only
     * reads what follows them. Quick when nothing changed. Without this, they are read with the
     * first prompt.
     */
    suspend fun prepare(system: String) {}

    /**
     * Answers [prompt]. Cancelling the coroutine stops the model as soon as possible. Throws
     * [ModelGoneException] if there is no model any more, as the other functions do.
     */
    suspend fun generate(prompt: String, options: GenerationOptions): GenerationResult
}

/** The model is gone from memory, e.g. because Android ended its process. Loading it again helps. */
class ModelGoneException(cause: Throwable? = null) : IllegalStateException("the model's process ended", cause)

/** ChatML, the format most small instruct models understand when their template can't be applied. */
object ChatMl {
    fun format(messages: List<LlmMessage>, addAssistantStart: Boolean = true): String = buildString {
        for (m in messages) append("<|im_start|>").append(m.role).append('\n').append(ContentMarks.wrap(m.content)).append("<|im_end|>\n")
        if (addAssistantStart) append("<|im_start|>assistant\n")
    }
}
