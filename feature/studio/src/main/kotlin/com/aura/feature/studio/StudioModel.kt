package com.aura.feature.studio

import android.net.Uri
import androidx.compose.ui.unit.IntSize
import com.aura.core.design.scene.SceneContentProvider
import com.aura.core.design.scene.SceneGeometry
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.system.apps.AppEntry
import kotlinx.coroutines.flow.StateFlow

/** The Studio's work areas, each a panel under the canvas. */
enum class StudioModule {
    Layers, Widgets, Wallpaper, Color, Lighting, Material, Shapes, Motion, Interaction, Themes;

    companion object {
        fun parse(key: String): StudioModule? = entries.firstOrNull { it.name.equals(key, ignoreCase = true) }
    }
}

/**
 * Page height in page-width units for the two coordinate spaces of a page: live layers (widgets,
 * apps, text) are laid out inside the safe area and the fitted design height, decorative layers
 * (artwork, light, effects, backgrounds) across the whole page.
 */
data class PageHeights(val live: Float, val decorative: Float) {
    fun of(layer: LayerSpec): Float = if (layer.isDecorative) decorative else live
}

val LayerSpec.isDecorative: Boolean
    get() = kind == LayerKind.Artwork || kind == LayerKind.Light || kind == LayerKind.Effect || kind == LayerKind.Background

/** Size and insets of the canvas page in pixels, reported by the canvas for direct manipulation. */
data class CanvasMetrics(
    val size: IntSize,
    val safeTop: Float = 0f,
    val safeBottom: Float = 0f,
    val rtl: Boolean = false,
    /** How close (pixels) an edge must come to a guide to snap to it. */
    val snapPx: Float = 18f,
) {
    fun heights(page: PageSpec) = PageHeights(
        live = SceneGeometry.layoutHeight(size, page.designHeight, safeTop, safeBottom),
        decorative = SceneGeometry.pageHeight(size),
    )

    companion object {
        /** A tall phone page, used until the canvas has been measured. */
        val Default = CanvasMetrics(IntSize(1080, 2340), safeTop = 0f, safeBottom = 0f)
    }
}

data class HistoryState(
    val canUndo: Boolean = false,
    val canRedo: Boolean = false,
    val undoLabel: String? = null,
    val redoLabel: String? = null,
    val steps: Int = 0,
)

/** Short status reports from the Studio. */
sealed interface StudioMessage {
    data class Saved(val name: String) : StudioMessage
    data object SaveFailed : StudioMessage
    data class Applied(val name: String) : StudioMessage
    data class Exported(val name: String) : StudioMessage
    data object ExportFailed : StudioMessage
    data class Imported(val name: String, val adjusted: Int) : StudioMessage
    data object ImportFailed : StudioMessage
    data object Restored : StudioMessage
    data object RestoreFailed : StudioMessage
    data class TemplateSaved(val name: String) : StudioMessage
    data object TemplateFailed : StudioMessage
    data class ThemeDeleted(val name: String) : StudioMessage
    data object Locked : StudioMessage
    data object LastPage : StudioMessage
    data object ImageFailed : StudioMessage
    data object CheckpointSaved : StudioMessage
}

/** What the Studio needs from Android. */
interface StudioHost {
    /** Renders widgets, apps and Android widgets on the canvas with live data. */
    val content: SceneContentProvider

    /** Launchable apps, for app layers, the dock and tap actions. */
    val apps: StateFlow<List<AppEntry>>

    suspend fun readText(uri: Uri): String?
    suspend fun writeText(uri: Uri, text: String): Boolean

    /** Copies a picture the user picked into Aura's own storage and returns a URI that stays readable. */
    suspend fun importImage(uri: Uri): String?

    /** Android widgets are added through Home's widget picker; this leaves the Studio for it. */
    fun addAndroidWidget()

    /**
     * Folders holding everything Aura saves (configuration, backups, themes, the Studio's files),
     * searched before a copied picture is deleted. Empty means pictures are never cleaned up.
     */
    val savedDataRoots: List<java.io.File> get() = emptyList()
}

/**
 * Whether a layer can be copied (duplicated, pasted, saved in a template). A hosted Android widget
 * cannot: its id is bound to one view in the widget host, so a copy would steal the original's
 * updates. Another one is added through the widget picker instead.
 */
val LayerSpec.isCopyable: Boolean get() = content !is com.aura.core.model.scene.LayerContent.AppWidget
