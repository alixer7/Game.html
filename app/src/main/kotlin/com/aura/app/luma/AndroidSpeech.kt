package com.aura.app.luma

import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import com.aura.core.assistant.text.Lang
import com.aura.luma.ui.SpeechError
import com.aura.luma.ui.SpeechInput
import com.aura.luma.ui.SpeechOutput
import java.util.Locale
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/** The locale Luma speaks and listens in: the device's own variant when it matches [lang]. */
internal fun localeFor(lang: Lang): Locale {
    val device = Locale.getDefault()
    return when (lang) {
        Lang.Ar -> if (device.language == "ar") device else Locale.forLanguageTag("ar-SA")
        Lang.En -> if (device.language == "en") device else Locale.US
    }
}

/**
 * Luma's voice: Android's TextToSpeech with the engine and voices the user installed. The engine
 * starts on first use (or [warmUp]) and is released by [shutdown] when Luma is off. Callbacks
 * arrive on a binder thread and are passed on as they come; the session moves them to its own
 * thread.
 */
class AndroidSpeechOutput(context: Context) : SpeechOutput {
    private val app = context.applicationContext
    private val main = Handler(Looper.getMainLooper())
    private var tts: TextToSpeech? = null
    private var state = State.Idle
    /** Utterances asked for while the engine was still starting. */
    private val waiting = ArrayList<() -> Unit>()
    private val listeners = ConcurrentHashMap<String, SpeechOutput.Listener>()

    private enum class State { Idle, Starting, Ready, Failed }

    private val progress = object : UtteranceProgressListener() {
        override fun onStart(utteranceId: String) = Unit
        override fun onRangeStart(utteranceId: String, start: Int, end: Int, frame: Int) {
            listeners[utteranceId]?.onRange(start)
        }
        override fun onDone(utteranceId: String) { listeners.remove(utteranceId)?.onDone() }
        @Deprecated("Deprecated in Java")
        override fun onError(utteranceId: String) { listeners.remove(utteranceId)?.onDone() }
        override fun onError(utteranceId: String, errorCode: Int) { listeners.remove(utteranceId)?.onDone() }
        override fun onStop(utteranceId: String, interrupted: Boolean) { listeners.remove(utteranceId)?.onDone() }
    }

    /** Starts the engine ahead of the first reply so it does not lag. Main thread. */
    fun warmUp() {
        if (state != State.Idle) return
        state = State.Starting
        tts = TextToSpeech(app) { status ->
            main.post {
                state = if (status == TextToSpeech.SUCCESS) State.Ready else State.Failed
                tts?.setOnUtteranceProgressListener(progress)
                val queued = waiting.toList()
                waiting.clear()
                queued.forEach { it() }
            }
        }
    }

    override fun speak(text: String, lang: Lang, rate: Float, pitch: Float, listener: SpeechOutput.Listener): Boolean {
        when (state) {
            State.Failed -> return false
            State.Ready -> return say(text, lang, rate, pitch, listener)
            State.Idle, State.Starting -> {
                warmUp()
                // Not known yet whether a voice exists: report "voiced" and finish at once if not,
                // which stops the mouth; the reply is on screen either way.
                waiting += { if (!say(text, lang, rate, pitch, listener)) listener.onDone() }
                return true
            }
        }
    }

    private fun say(text: String, lang: Lang, rate: Float, pitch: Float, listener: SpeechOutput.Listener): Boolean {
        val engine = tts ?: return false
        if (state != State.Ready) return false
        val locale = localeFor(lang)
        if (engine.isLanguageAvailable(locale) < TextToSpeech.LANG_AVAILABLE) return false
        if (engine.setLanguage(locale) < TextToSpeech.LANG_AVAILABLE) return false
        engine.setSpeechRate(rate.coerceIn(0.5f, 2f))
        engine.setPitch(pitch.coerceIn(0.5f, 2f))
        val id = UUID.randomUUID().toString()
        listeners[id] = listener
        val ok = engine.speak(text, TextToSpeech.QUEUE_ADD, Bundle(), id) == TextToSpeech.SUCCESS
        if (!ok) listeners.remove(id)
        return ok
    }

    override fun stop() {
        waiting.clear()
        tts?.stop()
        listeners.clear()
    }

    /** Releases the engine (Luma turned off, or the voice disabled). */
    fun shutdown() {
        stop()
        tts?.shutdown()
        tts = null
        state = State.Idle
    }
}

/**
 * Luma's ears: Android's SpeechRecognizer. The on-device recognizer is used whenever the device
 * has one, so speech stays on the phone; otherwise (or when the on-device recognizer lacks the
 * language) the system's speech service handles it with "prefer offline" set. All calls happen on
 * the main thread, as SpeechRecognizer requires.
 */
class AndroidSpeechInput(context: Context) : SpeechInput {
    private val app = context.applicationContext
    private var recognizer: SpeechRecognizer? = null
    private var listener: SpeechInput.Listener? = null
    private var lang: Lang? = null
    private var lastPartial = ""
    private var usingOnDevice = false

    private val onDeviceAvailable: Boolean
        get() = runCatching { SpeechRecognizer.isOnDeviceRecognitionAvailable(app) }.getOrDefault(false)

    override val available: Boolean
        get() = onDeviceAvailable || runCatching { SpeechRecognizer.isRecognitionAvailable(app) }.getOrDefault(false)

    override fun start(lang: Lang?, listener: SpeechInput.Listener) {
        release()
        this.listener = listener
        this.lang = lang
        lastPartial = ""
        begin(onDevice = onDeviceAvailable)
    }

    private fun begin(onDevice: Boolean) {
        val l = listener ?: return
        usingOnDevice = onDevice
        val r = runCatching {
            if (onDevice) SpeechRecognizer.createOnDeviceSpeechRecognizer(app) else SpeechRecognizer.createSpeechRecognizer(app)
        }.getOrNull()
        if (r == null) {
            finish { l.onError(SpeechError.Unavailable) }
            return
        }
        recognizer = r
        r.setRecognitionListener(Callbacks(r))
        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH)
            .putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            .putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
            .putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1)
            .putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true)
            .putExtra(RecognizerIntent.EXTRA_CALLING_PACKAGE, app.packageName)
        lang?.let { intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE, localeFor(it).toLanguageTag()) }
        runCatching { r.startListening(intent) }.onFailure { finish { l.onError(SpeechError.Other) } }
    }

    private inner class Callbacks(private val owner: SpeechRecognizer) : RecognitionListener {
        private fun current() = recognizer === owner

        override fun onReadyForSpeech(params: Bundle?) { if (current()) listener?.onReady() }
        override fun onBeginningOfSpeech() = Unit
        override fun onRmsChanged(rmsdB: Float) {
            // Recognizers report roughly -2..10 dB; 0..1 for the level halo.
            if (current()) listener?.onLevel(((rmsdB + 2f) / 12f).coerceIn(0f, 1f))
        }
        override fun onBufferReceived(buffer: ByteArray?) = Unit
        override fun onEndOfSpeech() = Unit
        override fun onEvent(eventType: Int, params: Bundle?) = Unit

        override fun onPartialResults(partialResults: Bundle?) {
            if (!current()) return
            val text = partialResults?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()?.trim().orEmpty()
            if (text.isNotEmpty()) {
                lastPartial = text
                listener?.onPartial(text)
            }
        }

        override fun onResults(results: Bundle?) {
            if (!current()) return
            val text = results?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()?.trim().orEmpty()
            val l = listener
            finish { l?.onResult(text.ifEmpty { lastPartial }) }
        }

        override fun onError(error: Int) {
            if (!current()) return
            val l = listener
            // The on-device recognizer may not have this language: try the system service once.
            if (usingOnDevice && (error == SpeechRecognizer.ERROR_LANGUAGE_NOT_SUPPORTED || error == SpeechRecognizer.ERROR_LANGUAGE_UNAVAILABLE) &&
                runCatching { SpeechRecognizer.isRecognitionAvailable(app) }.getOrDefault(false)
            ) {
                owner.destroy()
                recognizer = null
                begin(onDevice = false)
                return
            }
            // Silence after some words: keep what was heard.
            if ((error == SpeechRecognizer.ERROR_NO_MATCH || error == SpeechRecognizer.ERROR_SPEECH_TIMEOUT) && lastPartial.isNotBlank()) {
                val heard = lastPartial
                finish { l?.onResult(heard) }
                return
            }
            val mapped = when (error) {
                SpeechRecognizer.ERROR_NO_MATCH -> SpeechError.NoMatch
                SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> SpeechError.NoSpeech
                SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT,
                SpeechRecognizer.ERROR_SERVER, SpeechRecognizer.ERROR_SERVER_DISCONNECTED -> SpeechError.Network
                SpeechRecognizer.ERROR_RECOGNIZER_BUSY, SpeechRecognizer.ERROR_TOO_MANY_REQUESTS -> SpeechError.Busy
                SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> SpeechError.Permission
                SpeechRecognizer.ERROR_AUDIO -> SpeechError.Audio
                SpeechRecognizer.ERROR_LANGUAGE_NOT_SUPPORTED, SpeechRecognizer.ERROR_LANGUAGE_UNAVAILABLE -> SpeechError.Unavailable
                else -> SpeechError.Other
            }
            finish { l?.onError(mapped) }
        }
    }

    /** Ends this listening session, then reports its outcome. */
    private inline fun finish(report: () -> Unit) {
        release()
        report()
    }

    override fun stop() {
        // Results (or the partial transcript) still arrive through onResults/onError.
        recognizer?.let { runCatching { it.stopListening() } }
    }

    override fun cancel() = release()

    private fun release() {
        recognizer?.let { r -> runCatching { r.cancel() }; runCatching { r.destroy() } }
        recognizer = null
        listener = null
    }
}
