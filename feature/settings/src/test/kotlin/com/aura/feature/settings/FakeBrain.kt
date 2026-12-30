package com.aura.feature.settings

import com.aura.core.assistant.brain.BrainControl
import com.aura.core.assistant.brain.BrainState
import com.aura.core.assistant.brain.IncomingModel
import com.aura.core.assistant.brain.InstalledModel
import com.aura.core.assistant.brain.KnownModel
import com.aura.core.assistant.brain.ModelNews
import kotlinx.coroutines.flow.MutableStateFlow

/** Luma's on-device brain for Settings tests: it remembers what it was told and does nothing. */
class FakeBrain : BrainControl {
    override val state = MutableStateFlow<BrainState>(BrainState.NoModel)
    override val installed = MutableStateFlow<List<InstalledModel>>(emptyList())
    override val incoming = MutableStateFlow<List<IncomingModel>>(emptyList())
    override val news = MutableStateFlow<ModelNews?>(null)
    override var memoryBytes = 12_000_000_000L
    val calls = mutableListOf<String>()

    override fun newsRead() { news.value = null }
    override fun freeBytes(): Long = 64_000_000_000
    override fun fits(sizeBytes: Long): Boolean = sizeBytes * 3 / 2 + 1_500_000_000 <= memoryBytes
    override fun refresh() = Unit
    override fun fetch(model: KnownModel, mobileData: Boolean) { calls += "fetch ${model.file} mobile=$mobileData" }
    override fun fetchLink(link: String, mobileData: Boolean) { calls += "link $link mobile=$mobileData" }
    override fun addFile(uri: String) { calls += "file $uri" }
    override fun stopIncoming(file: String) { calls += "stop $file" }
    override fun delete(file: String) { calls += "delete $file"; installed.value = installed.value.filterNot { it.file == file } }
    override fun wake() { calls += "wake" }
    override fun sleep() { calls += "sleep" }
}
