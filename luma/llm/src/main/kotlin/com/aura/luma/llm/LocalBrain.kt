package com.aura.luma.llm

import android.app.ActivityManager
import android.content.Context
import com.aura.core.assistant.brain.BrainControl
import com.aura.core.assistant.brain.BrainState
import com.aura.core.assistant.brain.IncomingModel
import com.aura.core.assistant.brain.InstalledModel
import com.aura.core.assistant.brain.KnownModel
import com.aura.core.assistant.brain.LocalModelProvider
import com.aura.core.assistant.brain.ModelGoneException
import com.aura.core.assistant.brain.ModelNews
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ToolSpec
import com.aura.core.model.config.LocalModelPrefs
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch

/**
 * Luma's on-device brain: the models on this phone, and the chosen one at work. Nothing is loaded
 * until she needs it; [provider] does that by itself.
 */
class LocalBrain(
    context: Context,
    private val scope: CoroutineScope,
    /** The user's choice of model, and how it is to run. */
    private val prefs: StateFlow<LocalModelPrefs>,
    /** Makes a file of the models folder the chosen one; null for none. */
    private val choose: (String?) -> Unit,
    /** The tools Luma has at the moment, which are part of the model's instructions. */
    private val tools: () -> List<ToolSpec>,
) : BrainControl {
    private val store = ModelStore(context, scope, ::added)
    private val engine = LlamaEngine(context, scope, { prefs.value.file?.let(store::file) }, { prefs.value })
    private val local = LocalModelProvider({ engine.awake() }, { prefs.value.temperature }, { (engine.state.value as? BrainState.Failed)?.problem })

    /** Answers with the chosen model, loading it first if need be. */
    val provider: AssistantProvider get() = local

    override val state: StateFlow<BrainState> get() = engine.state
    override val installed: StateFlow<List<InstalledModel>> get() = store.installed
    override val incoming: StateFlow<List<IncomingModel>> get() = store.incoming
    override val news: StateFlow<ModelNews?> get() = store.news

    override val memoryBytes: Long = ActivityManager.MemoryInfo().also { context.getSystemService(ActivityManager::class.java).getMemoryInfo(it) }.totalMem

    init {
        scope.launch { prefs.drop(1).collect { engine.modelChanged() } }
        // A download may have ended while Aura wasn't running.
        if (store.incoming.value.isNotEmpty()) store.refresh()
    }

    /** Whether there is a model to answer with. */
    val hasModel: Boolean get() = when (state.value) {
        BrainState.Unsupported, BrainState.NoModel -> false
        else -> true
    }

    private fun added(model: InstalledModel) {
        val chosen = prefs.value.file
        // The first one is what the user has been waiting for; later ones are theirs to choose.
        if (chosen == null || !store.file(chosen).isFile) choose(model.file) else engine.modelChanged()
    }

    override fun newsRead() = store.newsRead()
    override fun freeBytes(): Long = store.freeBytes()
    override fun fits(sizeBytes: Long): Boolean = LlamaEngine.fits(sizeBytes, memoryBytes)
    override fun refresh() = store.refresh()
    override fun fetch(model: KnownModel, mobileData: Boolean) = store.fetch(model, mobileData)
    override fun fetchLink(link: String, mobileData: Boolean) = store.fetchLink(link, mobileData)
    override fun addFile(uri: String) = store.addFile(uri)
    override fun stopIncoming(file: String) = store.stop(file)

    /** Android reports the end of a download. */
    suspend fun downloadEnded(id: Long) = store.downloadEnded(id)

    override fun delete(file: String) {
        store.delete(file)
        if (prefs.value.file == file) choose(store.installed.value.firstOrNull()?.file)
    }

    override fun wake() {
        scope.launch {
            try {
                local.warmUp(tools())
            } catch (_: ModelGoneException) {
                // The state says so; the next request tries again.
            }
        }
    }

    override fun sleep() = engine.sleep()
}
