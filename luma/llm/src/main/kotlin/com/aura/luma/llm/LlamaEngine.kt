package com.aura.luma.llm

import android.app.ActivityManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.os.Build
import android.os.IBinder
import android.os.ParcelFileDescriptor
import android.os.Process
import android.os.RemoteException
import android.util.Log
import com.aura.core.assistant.brain.BrainProblem
import com.aura.core.assistant.brain.BrainState
import com.aura.core.assistant.brain.GenerationOptions
import com.aura.core.assistant.brain.GenerationResult
import com.aura.core.assistant.brain.LlmMessage
import com.aura.core.assistant.brain.LocalLlm
import com.aura.core.assistant.brain.ModelGoneException
import com.aura.core.model.config.LocalModelPrefs
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import java.io.File
import java.security.MessageDigest
import java.util.concurrent.atomic.AtomicInteger

/**
 * Luma's language model as the launcher uses it: loaded into [LlmService] when it is needed,
 * unloaded after a while without work. If the model's process ends (Android may need its memory),
 * the next request simply loads it again.
 *
 * What the model makes of Luma's instructions is kept in the cache folder. They are long, and
 * reading them takes a phone several seconds; with the saved state that happens once per model.
 */
class LlamaEngine(
    context: Context,
    private val scope: CoroutineScope,
    /** The chosen model's file, or null. */
    private val model: () -> File?,
    private val prefs: () -> LocalModelPrefs,
) {
    private val app = context.applicationContext
    private val loading = Mutex()
    @Volatile private var session: Session? = null
    private var restJob: Job? = null

    private val _state = MutableStateFlow(resting())
    val state: StateFlow<BrainState> = _state.asStateFlow()

    /** The state while nothing is loaded. */
    private fun resting(): BrainState = when {
        !supported -> BrainState.Unsupported
        model()?.isFile != true -> BrainState.NoModel
        else -> BrainState.Asleep
    }

    /**
     * The loaded model, loading it first if need be; null, with the reason in [state], if that
     * isn't possible. Loading goes on if the caller is cancelled: whoever asks next needs it too.
     */
    suspend fun awake(): LocalLlm? = scope.async { loading.withLock { loaded() } }.await()

    private suspend fun loaded(): LocalLlm? {
        val file = model()?.takeIf { it.isFile }
        val p = prefs()
        session?.takeIf { it.alive && it.file == file && it.askedContext == p.contextTokens && it.threads == p.threads }?.let {
            restLater()
            return it
        }
        close()
        if (!supported || file == null) {
            _state.value = resting()
            return null
        }
        return load(file, p)?.also { restLater() }
    }

    /** Unloads the model, and gives its memory back. */
    fun sleep() {
        scope.launch {
            loading.withLock {
                close()
                _state.value = resting()
            }
        }
    }

    /** The choice of model or its settings changed: what is loaded is let go if it is another. */
    fun modelChanged() {
        scope.launch {
            loading.withLock {
                val s = session
                val p = prefs()
                if (s != null && s.file == model() && s.askedContext == p.contextTokens && s.threads == p.threads) return@withLock restLater()
                close()
                _state.value = resting()
            }
        }
    }

    private fun close() {
        restJob?.cancel()
        session?.close()
        session = null
    }

    /** Lets the model go once it has had nothing to do for a while. */
    private fun restLater() {
        restJob?.cancel()
        if (prefs().keepLoaded) return
        restJob = scope.launch {
            while (true) {
                delay(CHECK_MS)
                val s = session ?: return@launch
                if (System.nanoTime() - s.lastUse < IDLE_MS * 1_000_000) continue
                loading.withLock {
                    if (session !== s || System.nanoTime() - s.lastUse < IDLE_MS * 1_000_000) return@withLock
                    s.close()
                    session = null
                    _state.value = resting()
                }
                return@launch
            }
        }
    }

    private suspend fun load(file: File, p: LocalModelPrefs): Session? {
        _state.value = BrainState.Loading(0f)
        fun failed(problem: BrainProblem, detail: String? = null): Session? {
            Log.w(TAG, "could not load ${file.name}: $problem $detail")
            _state.value = BrainState.Failed(problem, detail)
            return null
        }
        val memory = ActivityManager.MemoryInfo().also { app.getSystemService(ActivityManager::class.java).getMemoryInfo(it) }
        if (!fits(file.length(), memory.totalMem)) return failed(BrainProblem.NotEnoughMemory)
        val s = Session(file, p.contextTokens, p.threads)
        try {
            val service = s.connect() ?: run {
                s.close()
                return failed(BrainProblem.Crashed, "the model's process did not start")
            }
            val progress = scope.launch(Dispatchers.IO) {
                while (true) {
                    runCatching { service.loadProgress() }.onSuccess { _state.value = BrainState.Loading(it / 1000f) }
                    delay(120)
                }
            }
            val (writing, reading) = if (p.threads > 0) p.threads to p.threads else threads(coreFrequencies())
            val facts = try {
                stoppable(scope, { runCatching { service.stopLoading() } }) {
                    ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY).use {
                        service.load(it, p.contextTokens, writing, reading, repacks(file.length(), memory.availMem))
                    }
                }
            } finally {
                progress.cancel()
            }
            facts.getString(LlmService.ERROR)?.let {
                s.close()
                return failed(BrainProblem.BadFile, it)
            }
            s.loaded(facts.getString(LlmService.DESCRIPTION).orEmpty(), facts.getInt(LlmService.CONTEXT))
            session = s
            _state.value = s.ready
            return s
        } catch (c: CancellationException) {
            s.close()
            _state.value = resting()
            throw c
        } catch (e: RemoteException) {
            s.close()
            return failed(BrainProblem.Crashed, e.javaClass.simpleName)
        } catch (e: java.io.IOException) {
            s.close()
            return failed(BrainProblem.BadFile, e.message)
        }
    }

    /** One loaded model: a connection to the process that holds it. */
    private inner class Session(val file: File, val askedContext: Int, val threads: Int) : LocalLlm, ServiceConnection {
        private val connected = CompletableDeferred<ILlmService?>()
        @Volatile private var remote: ILlmService? = null
        private val calls = AtomicInteger()
        /** How many calls the model is working on. */
        private val busy = AtomicInteger()
        private var prepared: String? = null
        private val preparing = Mutex()
        @Volatile var alive = true
            private set
        @Volatile var lastUse = System.nanoTime()
            private set
        lateinit var ready: BrainState.Ready
            private set
        override val name: String get() = ready.description
        override val contextTokens: Int get() = ready.contextTokens

        suspend fun connect(): ILlmService? {
            val bound = app.bindService(Intent(app, LlmService::class.java), this, Context.BIND_AUTO_CREATE or Context.BIND_IMPORTANT)
            return if (bound) withTimeoutOrNull(CONNECT_MS) { connected.await() } else null
        }

        fun loaded(description: String, context: Int) {
            ready = BrainState.Ready(description, context)
        }

        override fun onServiceConnected(name: ComponentName?, service: IBinder?) {
            // A process that Android restarted has no model: only the first connection counts.
            val first = remote == null && alive
            if (first) remote = ILlmService.Stub.asInterface(service) else died()
            connected.complete(remote)
        }

        override fun onServiceDisconnected(name: ComponentName?) = died()
        override fun onBindingDied(name: ComponentName?) = died()
        override fun onNullBinding(name: ComponentName?) { connected.complete(null) }

        private fun died() {
            if (!alive) return
            val needed = busy.get() > 0
            close()
            if (session === this) {
                session = null
                _state.value = if (needed) BrainState.Failed(BrainProblem.Crashed, "the model's process ended") else resting()
            }
        }

        fun close() {
            if (!alive) return
            alive = false
            connected.complete(null)
            runCatching { app.unbindService(this) }
        }

        /** A call into the model. */
        private inline fun <T> call(block: ILlmService.() -> T): T {
            lastUse = System.nanoTime()
            busy.incrementAndGet()
            return try {
                (remote?.takeIf { alive } ?: throw ModelGoneException()).block()
            } catch (e: RemoteException) {
                throw ModelGoneException(e)
            } finally {
                busy.decrementAndGet()
                lastUse = System.nanoTime()
            }
        }

        override fun formatChat(messages: List<LlmMessage>, addAssistantStart: Boolean): String? =
            call { formatChat(Array(messages.size) { messages[it].role }, Array(messages.size) { messages[it].content }, addAssistantStart) }

        override fun countTokens(text: String): Int = call { countTokens(text) }

        override suspend fun prepare(system: String): Unit = preparing.withLock {
            if (system == prepared) return
            withContext(Dispatchers.IO) {
                val saved = InstructionCache(File(app.cacheDir, "brain")).file(file, contextTokens, system)
                val restored = saved.isFile && ParcelFileDescriptor.open(saved, ParcelFileDescriptor.MODE_READ_ONLY).use { fd -> call { loadState(fd) } }
                if (!restored) {
                    _state.value = BrainState.Learning
                    try {
                        if (call { prepare(system) }) InstructionCache(File(app.cacheDir, "brain")).keep(saved) { fd -> call { saveState(fd) } }
                    } finally {
                        if (alive) _state.value = ready
                    }
                }
                prepared = system
            }
        }

        override suspend fun generate(prompt: String, options: GenerationOptions): GenerationResult {
            val id = calls.incrementAndGet()
            return stoppable(scope, { runCatching { call { cancel(id) } } }) {
                call { LlmService.resultOf(generate(id, prompt, options.maxTokens, options.temperature, options.topP, options.seed, options.grammar)) }
            }
        }
    }

    companion object {
        private const val TAG = "LumaBrain"
        private const val CONNECT_MS = 15_000L
        private const val IDLE_MS = 6 * 60_000L
        private const val CHECK_MS = 60_000L

        /** Whether this phone can run a model at all: a 64-bit ARM processor, and Aura running in 64 bits. */
        val supported: Boolean by lazy { Process.is64Bit() && "arm64-v8a" in Build.SUPPORTED_64_BIT_ABIS }

        /** Whether a phone with [totalBytes] of memory can hold a model of [modelBytes] next to everything else. */
        fun fits(modelBytes: Long, totalBytes: Long): Boolean = totalBytes >= modelBytes * 3 / 2 + 1_500_000_000

        /**
         * Rearranging the weights for the processor makes the model read about twice as fast, but
         * needs a second copy of them in memory; without it Android can drop and reread them.
         */
        internal fun repacks(modelBytes: Long, availableBytes: Long): Boolean = availableBytes > modelBytes * 11 / 5 + 500_000_000

        /**
         * How many threads write and how many read. Only the fast cores: with a slow one in the
         * team the others wait for it. Writing, one word at a time, leaves one of them to the
         * screen; reading is short and gets them all.
         */
        internal fun threads(frequencies: List<Long>): Pair<Int, Int> {
            val top = frequencies.maxOrNull() ?: return (Runtime.getRuntime().availableProcessors() / 2).coerceIn(2, 4).let { it to it }
            val fast = frequencies.count { it >= top * 7 / 10 }
            return (fast - 1).coerceIn(2, 5) to fast.coerceIn(2, 6)
        }

        /** The highest clock of each core, as far as the phone tells. */
        private fun coreFrequencies(): List<Long> = (0 until Runtime.getRuntime().availableProcessors()).mapNotNull { cpu ->
            runCatching { File("/sys/devices/system/cpu/cpu$cpu/cpufreq/cpuinfo_max_freq").readText().trim().toLong() }.getOrNull()
        }
    }
}

/** What models made of Luma's instructions, saved so that they need not read them again. */
internal class InstructionCache(private val folder: File) {
    /** Where the state of [model] after reading [system] is kept, whether it is there yet or not. */
    fun file(model: File, contextTokens: Int, system: String): File {
        val key = listOf(FORMAT, model.name, model.length(), model.lastModified(), contextTokens, system).joinToString("\n")
        val hash = MessageDigest.getInstance("SHA-256").digest(key.encodeToByteArray())
        return File(folder, hash.take(12).joinToString("") { "%02x".format(it) } + ".state")
    }

    /** Has [write] fill the file, and forgets all but the latest few others: each takes tens of megabytes. */
    fun keep(file: File, write: (ParcelFileDescriptor) -> Boolean) {
        folder.mkdirs()
        val part = File(folder, file.name + ".part")
        val written = ParcelFileDescriptor.open(part, ParcelFileDescriptor.MODE_READ_WRITE or ParcelFileDescriptor.MODE_CREATE or ParcelFileDescriptor.MODE_TRUNCATE).use(write)
        if (!written || !part.renameTo(file)) part.delete()
        folder.listFiles().orEmpty().sortedByDescending { it.lastModified() }.drop(KEEP).forEach { it.delete() }
    }

    fun clear() {
        folder.listFiles()?.forEach { it.delete() }
    }

    private companion object {
        /** Changes with the engine: a state is only good for the version that wrote it. */
        const val FORMAT = "llama.cpp 7b923e60, 1"
        const val KEEP = 2
    }
}

/** Runs the blocking [block]; if the caller is cancelled meanwhile, [stop] makes it end early. [scope] must outlive the call. */
internal suspend fun <T> stoppable(scope: CoroutineScope, stop: () -> Unit, block: () -> T): T {
    val work = scope.async(Dispatchers.IO) { block() }
    return try {
        work.await()
    } catch (c: CancellationException) {
        if (!work.isCompleted) stop()
        throw c
    }
}
