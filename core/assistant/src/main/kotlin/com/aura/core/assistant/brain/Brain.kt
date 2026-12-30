package com.aura.core.assistant.brain

import kotlinx.coroutines.flow.StateFlow

/** Where Luma's on-device brain stands. */
sealed interface BrainState {
    /** This phone's processor can't run language models. */
    data object Unsupported : BrainState

    /** No model has been added, or the chosen one is gone. */
    data object NoModel : BrainState

    /** There is a model; it is loaded when Luma needs it. */
    data object Asleep : BrainState

    /** Being loaded into memory; [progress] goes from 0 to 1. */
    data class Loading(val progress: Float) : BrainState

    /** Reading Luma's instructions for the first time. What it makes of them is kept, so later starts are quick. */
    data object Learning : BrainState

    /** In memory. [description]: what the file says it is, e.g. "qwen35 2B Q4_K - Medium". */
    data class Ready(val description: String, val contextTokens: Int) : BrainState

    data class Failed(val problem: BrainProblem, val detail: String? = null) : BrainState
}

enum class BrainProblem {
    /** There is no model, or the chosen one is gone. */
    Missing,

    /** The phone has too little memory for this model. */
    NotEnoughMemory,

    /** The file is damaged, or of a kind this version can't run. */
    BadFile,

    /** The model's process ended while it was needed. */
    Crashed,
}

/** What a [KnownModel] is good for, compared with the others. */
enum class ModelRole { Recommended, Light, Capable }

/**
 * A model tried with Luma's tools (docs/ASSISTANT.md has the results), to be fetched from the
 * public repository its file is published in. The checksum makes sure that it is that very file.
 */
data class KnownModel(
    val title: String,
    val maker: String,
    val licence: String,
    val role: ModelRole,
    /** On huggingface.co. */
    val repository: String,
    val file: String,
    val sizeBytes: Long,
    val sha256: String,
) {
    val url: String get() = "https://huggingface.co/$repository/resolve/main/$file"

    /** The page with the model's description and licence. */
    val page: String get() = "https://huggingface.co/$repository"
}

/** A model in Aura's models folder. [title]: the name in the file, or the file's own. */
data class InstalledModel(val file: String, val title: String, val sizeBytes: Long, val known: KnownModel? = null)

/** A model on its way into the folder. */
data class IncomingModel(
    val file: String,
    val title: String,
    val receivedBytes: Long,
    /** Null until it is known. */
    val totalBytes: Long?,
    val stage: IncomingStage,
)

enum class IncomingStage {
    Running,

    /** For a network it may use, or for the download to be tried again. */
    Waiting,

    /** Everything is here; its checksum is being compared. */
    Checking,
}

/** Why a model could not be added. */
enum class AddProblem {
    /** Not a model file, or one for something else than chat. */
    NotAModel,

    /** Damaged on the way: its checksum is not the published one. */
    Damaged,
    NoSpace,
    BadLink,
    Failed,
}

/** What came of adding a model. */
sealed interface ModelNews {
    data class Added(val model: InstalledModel) : ModelNews
    data class NotAdded(val title: String, val problem: AddProblem) : ModelNews
}

/** Luma's on-device brain and its models, as the app's settings show and manage them. */
interface BrainControl {
    val state: StateFlow<BrainState>
    val installed: StateFlow<List<InstalledModel>>
    val incoming: StateFlow<List<IncomingModel>>

    /** The last thing that came of adding a model, until [newsRead]. */
    val news: StateFlow<ModelNews?>
    fun newsRead()

    /** The phone's memory, and what is free for files now. */
    val memoryBytes: Long
    fun freeBytes(): Long

    /** Whether a model of [sizeBytes] can run in this phone's memory next to everything else. */
    fun fits(sizeBytes: Long): Boolean

    /** Looks at the folder and the downloads again. */
    fun refresh()

    /** Fetches a model; over mobile data only if [mobileData]. */
    fun fetch(model: KnownModel, mobileData: Boolean)

    /** Fetches a model file (GGUF) from a web address, or from its page on huggingface.co. */
    fun fetchLink(link: String, mobileData: Boolean)

    /** Copies a model the user picked with Android's file picker. */
    fun addFile(uri: String)
    fun stopIncoming(file: String)
    fun delete(file: String)

    /** Loads the chosen model now, so that the user sees whether it works. */
    fun wake()

    /** Unloads it and gives its memory back. */
    fun sleep()
}

/** The models Luma suggests. */
object KnownModels {
    val all: List<KnownModel> = listOf(
        KnownModel(
            title = "Qwen3.5 2B", maker = "Alibaba Cloud", licence = "Apache 2.0", role = ModelRole.Recommended,
            repository = "unsloth/Qwen3.5-2B-GGUF", file = "Qwen3.5-2B-Q4_K_M.gguf", sizeBytes = 1_280_835_840,
            sha256 = "aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223",
        ),
    )

    fun ofFile(name: String, sizeBytes: Long): KnownModel? = all.find { it.file == name && it.sizeBytes == sizeBytes }
}
