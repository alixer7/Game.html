package com.aura.luma.ui

import com.aura.core.assistant.text.Lang

/**
 * The assistant as Luma's conversation sees it: the real [com.aura.core.assistant.Assistant] in the
 * app, a scripted fake in tests. Every call returns at once; replies arrive as assistant outputs.
 */
interface LumaBrain {
    fun submit(text: String)
    /** A tap on option [index] of the current question. */
    fun choose(index: Int)
    /** A tap on an approval card's Approve button (the only way to approve deletions and force stops). */
    fun approve(requestId: String): Boolean
    fun deny(requestId: String): Boolean
    /** Runs the action Luma offered on a proactive card. */
    fun acceptOffer()
    fun undo()
    /** Stops the running task and forgets pending questions and approvals. */
    fun cancel()
}

/** Text to speech. Implemented with Android's TextToSpeech in the app. */
interface SpeechOutput {
    /**
     * Speaks [text]. Returns false when no voice is available for [lang]; the reply is then shown
     * and Luma's mouth follows an estimated timeline instead of the voice.
     */
    fun speak(text: String, lang: Lang, rate: Float, pitch: Float, listener: Listener): Boolean

    fun stop()

    interface Listener {
        /** The voice reached character [index] of the text (keeps the mouth in sync). */
        fun onRange(index: Int)
        fun onDone()
    }

    /** No voice at all (voice replies turned off, or tests). */
    object None : SpeechOutput {
        override fun speak(text: String, lang: Lang, rate: Float, pitch: Float, listener: Listener) = false
        override fun stop() = Unit
    }
}

/** Speech recognition. Implemented with Android's SpeechRecognizer in the app. */
interface SpeechInput {
    /** False when the device has no speech recognition service. */
    val available: Boolean

    /** Starts listening. [lang] = the conversation's language, or null for the device language. */
    fun start(lang: Lang?, listener: Listener)

    /** Stops listening; what was heard so far is still delivered as a result. */
    fun stop()

    /** Stops listening and drops what was heard. */
    fun cancel()

    interface Listener {
        fun onReady() {}
        /** Input loudness, 0..1. */
        fun onLevel(level: Float) {}
        fun onPartial(text: String) {}
        fun onResult(text: String)
        fun onError(error: SpeechError)
    }

    object None : SpeechInput {
        override val available = false
        override fun start(lang: Lang?, listener: Listener) = listener.onError(SpeechError.Unavailable)
        override fun stop() = Unit
        override fun cancel() = Unit
    }
}

enum class SpeechError { NoMatch, NoSpeech, Network, Busy, Permission, Audio, Unavailable, Other }
