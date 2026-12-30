package com.aura.luma.llm

import android.app.Service
import android.content.Intent
import android.os.Bundle
import android.os.IBinder
import android.os.ParcelFileDescriptor
import android.os.Process
import com.aura.core.assistant.brain.GenerationOptions
import com.aura.core.assistant.brain.GenerationResult
import com.aura.core.assistant.brain.LlmMessage
import com.aura.core.assistant.brain.StopReason

/**
 * Runs the language model in a process of its own (see the manifest). The process is isolated: it
 * has none of Aura's permissions, no network and no files but the ones it is handed open, so what
 * the model reads can't go anywhere from there, and neither could a broken model file do harm.
 * If the model fails badly, only this process ends, not the launcher; and when it isn't needed the
 * process goes, and all of its memory with it.
 */
class LlmService : Service() {
    @Volatile private var model: LoadedModel? = null
    private val calls = Any()
    /** The call the model is working on, or 0. */
    private var running = 0
    private var cancelledUpTo = 0

    override fun onBind(intent: Intent?): IBinder = binder

    override fun onDestroy() {
        super.onDestroy()
        // Ends anything still running, and gives the memory back at once.
        Process.killProcess(Process.myPid())
    }

    private val binder = object : ILlmService.Stub() {
        override fun load(file: ParcelFileDescriptor, contextTokens: Int, threads: Int, promptThreads: Int, repack: Boolean): Bundle {
            model?.close()
            model = null
            // The engine closes the file itself.
            val fd = file.detachFd()
            return try {
                System.loadLibrary("lumallm")
                val m = LoadedModel.load(fd, contextTokens, threads, promptThreads, repack)
                model = m
                Bundle().apply {
                    putString(DESCRIPTION, m.description)
                    putInt(CONTEXT, m.contextTokens)
                }
            } catch (e: IllegalStateException) {
                Bundle().apply { putString(ERROR, e.message ?: "the model could not be loaded") }
            } catch (e: UnsatisfiedLinkError) {
                Bundle().apply { putString(ERROR, e.message ?: "not available on this phone") }
            }
        }

        // Before the library is there, nothing is loading.
        override fun loadProgress(): Int = try { NativeEngine.loadProgress() } catch (_: UnsatisfiedLinkError) { 0 }

        override fun stopLoading() = try { NativeEngine.stopLoading() } catch (_: UnsatisfiedLinkError) { }

        override fun formatChat(roles: Array<String>, contents: Array<String>, assistantStart: Boolean): String? =
            loaded().formatChat(roles.indices.map { LlmMessage(roles[it], contents[it]) }, assistantStart)

        override fun countTokens(text: String): Int = loaded().countTokens(text)

        override fun prepare(system: String): Boolean = loaded().prepare(system)

        override fun saveState(file: ParcelFileDescriptor): Boolean = file.use { loaded().saveState(it.fd) }

        override fun loadState(file: ParcelFileDescriptor): Boolean = file.use { loaded().loadState(it.fd) }

        override fun generate(call: Int, prompt: String, maxTokens: Int, temperature: Float, topP: Float, seed: Int, grammar: String?): Bundle {
            val opts = GenerationOptions(maxTokens, temperature, topP, grammar, seed)
            return try {
                loaded().generate(prompt, opts) { synchronized(calls) { running = call; call > cancelledUpTo } }.toBundle()
            } finally {
                synchronized(calls) { if (running == call) running = 0 }
            }
        }

        override fun cancel(call: Int) = synchronized(calls) {
            cancelledUpTo = maxOf(cancelledUpTo, call)
            // Only that call: a late one must not stop what came after it.
            if (running == call) model?.cancel()
            Unit
        }
    }

    private fun loaded(): LoadedModel = checkNotNull(model) { "no model is loaded" }

    internal companion object {
        const val ERROR = "error"
        const val DESCRIPTION = "description"
        const val CONTEXT = "context"

        fun GenerationResult.toBundle() = Bundle().apply {
            putString("text", text)
            putInt("stop", stop.ordinal)
            putInt("promptTokens", promptTokens)
            putInt("reusedTokens", reusedTokens)
            putInt("generatedTokens", generatedTokens)
            putLong("promptMillis", promptMillis)
            putLong("answerMillis", answerMillis)
            putString(ERROR, error)
        }

        fun resultOf(b: Bundle) = GenerationResult(
            text = b.getString("text").orEmpty(),
            stop = StopReason.entries[b.getInt("stop")],
            promptTokens = b.getInt("promptTokens"),
            reusedTokens = b.getInt("reusedTokens"),
            generatedTokens = b.getInt("generatedTokens"),
            promptMillis = b.getLong("promptMillis"),
            answerMillis = b.getLong("answerMillis"),
            error = b.getString(ERROR),
        )
    }
}
