package com.aura.feature.home

import com.aura.core.data.ConfigStore
import com.aura.core.model.action.AuraAction
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.scene.AppTileStyle
import com.aura.core.model.scene.Rect
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.ShapeSpec
import com.aura.core.widgets.host.AuraAppWidgetHost
import kotlinx.coroutines.flow.StateFlow
import java.util.UUID
import kotlin.math.max
import kotlin.math.min

/**
 * Edits the home pages of the current theme. Every change goes through [ConfigStore.update], so it
 * is autosaved, undoable through backups and visible to the Design Studio at once.
 */
class HomeController(
    private val store: ConfigStore,
    val appWidgetHost: AuraAppWidgetHost?,
    private val newId: () -> String = { UUID.randomUUID().toString().take(8) },
) {
    val config: StateFlow<AuraConfig> get() = store.state

    fun setPage(index: Int) {
        if (store.state.value.home.pageIndex != index) store.update { it.copy(home = it.home.copy(pageIndex = index)) }
    }

    fun setLocked(locked: Boolean) = store.update { it.copy(home = it.home.copy(lockLayout = locked)) }

    private fun updatePage(pageId: String, transform: (PageSpec) -> PageSpec) = store.update { c ->
        val pages = c.theme.scene.pages.map { if (it.id == pageId) transform(it) else it }
        c.copy(theme = c.theme.copy(scene = c.theme.scene.copy(pages = pages), revision = c.theme.revision + 1))
    }

    fun page(pageId: String): PageSpec? = store.state.value.theme.scene.pages.firstOrNull { it.id == pageId }

    /** Moves a layer by a delta in page-width units (from a drag on the home screen). */
    fun moveLayer(pageId: String, layerId: String, dx: Float, dy: Float, pageHeight: Float) = updatePage(pageId) { page ->
        val moved = SceneOps.move(page, setOf(layerId), dx, dy)
        // Keep at least a quarter of the layer on the page so it can always be reached again.
        SceneOps.updateLayer(moved, layerId) { l ->
            if (l.frame.coversPage) l else {
                val f = l.frame
                val r = f.toRect(pageHeight)
                val minX = -f.width * 0.75f; val maxX = 1f - f.width * 0.25f
                val nx = f.x.coerceIn(minX, maxX)
                val top = r.top.coerceIn(-f.height * 0.75f, pageHeight - f.height * 0.25f)
                l.copy(frame = Frame.fromRect(Rect(nx, top, nx + f.width, top + f.height), f.anchor, pageHeight))
            }
        }
    }

    /** Grows or shrinks a layer around its centre, keeping it on the page. */
    fun scaleLayer(pageId: String, layerId: String, factor: Float, pageHeight: Float) = updatePage(pageId) { page ->
        SceneOps.updateLayer(page, layerId) { l ->
            if (l.locked || l.frame.coversPage) l else {
                val r = l.frame.toRect(pageHeight)
                val w = (r.width * factor).coerceIn(0.16f, 1f)
                val h = (r.height * factor).coerceIn(0.1f, pageHeight)
                val cx = (r.left + r.right) / 2f; val cy = (r.top + r.bottom) / 2f
                val left = (cx - w / 2f).coerceIn(0f, max(0f, 1f - w))
                val top = (cy - h / 2f).coerceIn(0f, max(0f, pageHeight - h))
                l.copy(frame = Frame.fromRect(Rect(left, top, left + w, top + h), l.frame.anchor, pageHeight))
            }
        }
    }

    /**
     * Resizes a layer from its top-start corner (the corner opposite the resize handle), keeping its
     * proportions. [keepRight] anchors the model's right edge instead, for right-to-left pages whose
     * layers are not mirrored.
     */
    fun resizeLayer(pageId: String, layerId: String, factor: Float, pageHeight: Float, keepRight: Boolean = false) = updatePage(pageId) { page ->
        SceneOps.updateLayer(page, layerId) { l ->
            if (l.locked || l.frame.coversPage) l else {
                val r = l.frame.toRect(pageHeight)
                val w = (r.width * factor.coerceIn(0.2f, 4f)).coerceIn(0.16f, 1f)
                val h = (r.height * (w / r.width.coerceAtLeast(0.01f))).coerceIn(0.08f, pageHeight)
                val left = (if (keepRight) r.right - w else r.left).coerceIn(0f, max(0f, 1f - w))
                val top = r.top.coerceIn(0f, max(0f, pageHeight - h))
                l.copy(frame = Frame.fromRect(Rect(left, top, left + w, top + h), l.frame.anchor, pageHeight))
            }
        }
    }

    fun bringToFront(pageId: String, layerId: String) = updatePage(pageId) { SceneOps.bringToFront(it, layerId) }
    fun sendToBack(pageId: String, layerId: String) = updatePage(pageId) { page ->
        // "Back" for a widget means just above the artwork, never behind the background.
        val lowestLive = page.layers.filter { it.kind == LayerKind.Widget || it.kind == LayerKind.Interactive }.minOfOrNull { it.depth } ?: 0f
        SceneOps.updateLayer(page, layerId) { it.copy(depth = min(it.depth, lowestLive - 0.5f).coerceAtLeast(-50f)) }
    }

    /** Moves a layer to another page, into the first free spot there. */
    fun moveToPage(fromPageId: String, layerId: String, toPageId: String, pageHeight: Float) = store.update { c ->
        val from = c.theme.scene.pages.firstOrNull { it.id == fromPageId } ?: return@update c
        val to = c.theme.scene.pages.firstOrNull { it.id == toPageId } ?: return@update c
        val layer = from.layer(layerId) ?: return@update c
        if (fromPageId == toPageId) return@update c
        val r = layer.frame.toRect(pageHeight)
        val moved = layer.copy(frame = freeSpot(to, r.width, r.height, pageHeight), depth = topLiveDepth(to) + 1f)
        val pages = c.theme.scene.pages.map { p ->
            when (p.id) {
                fromPageId -> SceneOps.removeLayers(p, setOf(layerId))
                toPageId -> SceneOps.addLayer(p, moved)
                else -> p
            }
        }
        c.copy(theme = c.theme.copy(scene = c.theme.scene.copy(pages = pages), revision = c.theme.revision + 1))
    }

    fun removeLayer(pageId: String, layerId: String) {
        val layer = page(pageId)?.layer(layerId) ?: return
        updatePage(pageId) { SceneOps.removeLayers(it, setOf(layerId)) }
        (layer.content as? LayerContent.AppWidget)?.let { appWidgetHost?.deleteId(it.appWidgetId) }
    }

    /** Persists options written by a widget (note text, timer state) into its layer. */
    fun updateWidgetOptions(layerId: String, options: Map<String, String>) = store.update { c ->
        val pages = c.theme.scene.pages.map { page ->
            if (page.layer(layerId) == null) page else SceneOps.updateLayer(page, layerId) { l ->
                val w = l.content as? LayerContent.Widget ?: return@updateLayer l
                l.copy(content = w.copy(widget = w.widget.copy(options = options)))
            }
        }
        c.copy(theme = c.theme.copy(scene = c.theme.scene.copy(pages = pages)))
    }

    fun addWidget(pageId: String, type: WidgetType, pageHeight: Float, variant: String = "default", options: Map<String, String> = emptyMap()): String {
        val id = "w-" + newId()
        val page = page(pageId) ?: return id
        val frame = freeSpot(page, type.defaultWidth.coerceAtMost(0.88f), type.defaultHeight, pageHeight)
        updatePage(pageId) {
            SceneOps.addLayer(it, LayerSpec(
                id = id, name = type.name, kind = LayerKind.Widget, frame = frame, depth = topLiveDepth(it) + 1f,
                material = MaterialRoles.WIDGET, content = LayerContent.Widget(WidgetSpec(type, variant, options)),
                interaction = InteractionSpec(tap = AuraAction.Expand, longPress = AuraAction.ContextMenu, feedback = PressFeedback.Scale),
            ))
        }
        return id
    }

    fun addAppWidget(pageId: String, appWidgetId: Int, provider: String, label: String, widthDp: Float, heightDp: Float, screenWidthDp: Float, pageHeight: Float): String {
        val id = "aw-" + newId()
        val page = page(pageId) ?: return id
        val w = (widthDp / screenWidthDp).coerceIn(0.3f, 0.92f)
        val h = (heightDp / screenWidthDp).coerceIn(0.14f, pageHeight * 0.7f)
        val frame = freeSpot(page, w, h, pageHeight)
        updatePage(pageId) {
            SceneOps.addLayer(it, LayerSpec(
                id = id, name = label.ifBlank { "Widget" }, kind = LayerKind.Widget, frame = frame, depth = topLiveDepth(it) + 1f,
                material = null, clip = ShapeSpec.Rounded(24f), content = LayerContent.AppWidget(appWidgetId, provider, label),
                interaction = InteractionSpec(longPress = AuraAction.ContextMenu, feedback = PressFeedback.None),
            ))
        }
        return id
    }

    fun addApp(pageId: String, packageName: String, activity: String?, label: String?, style: AppTileStyle, pageHeight: Float): String {
        val id = "app-" + newId()
        val page = page(pageId) ?: return id
        val size = if (style == AppTileStyle.Card) 0.42f else 0.22f
        val frame = freeSpot(page, size, if (style == AppTileStyle.Pill) 0.14f else size, pageHeight)
        updatePage(pageId) {
            SceneOps.addLayer(it, LayerSpec(
                id = id, name = label ?: packageName, kind = LayerKind.Interactive, frame = frame, depth = topLiveDepth(it) + 1f,
                material = if (style == AppTileStyle.Card || style == AppTileStyle.Pill) MaterialRoles.CARD else null,
                content = LayerContent.App(packageName, activity, label, style),
                interaction = InteractionSpec(longPress = AuraAction.ContextMenu, feedback = PressFeedback.None),
            ))
        }
        return id
    }

    /** Ids of hosted widgets no page uses any more (left after crashes or theme switches) are released. */
    fun releaseOrphanedAppWidgets() {
        val host = appWidgetHost ?: return
        val placed = store.state.value.theme.scene.pages.flatMap { p -> p.layers.mapNotNull { (it.content as? LayerContent.AppWidget)?.appWidgetId } }.toSet()
        host.orphanedIds(placed).forEach(host::deleteId)
    }

    private fun topLiveDepth(page: PageSpec): Float =
        page.layers.filter { it.kind == LayerKind.Widget || it.kind == LayerKind.Interactive }.maxOfOrNull { it.depth } ?: 10f

    /** The first spot (scanning top to bottom) where a [w]×[h] layer overlaps no other live layer. */
    internal fun freeSpot(page: PageSpec, w: Float, h: Float, pageHeight: Float): Frame {
        val margin = 0.06f
        val taken = page.layers.filter { (it.kind == LayerKind.Widget || it.kind == LayerKind.Interactive) && !it.frame.coversPage }.map { it.frame.toRect(pageHeight) }
        val step = 0.02f
        var y = 0.06f
        while (y + h <= pageHeight - 0.05f) {
            var x = margin
            while (x + w <= 1f - margin + 1e-4f) {
                val r = Rect(x, y, x + w, y + h)
                if (taken.none { it.left < r.right && r.left < it.right && it.top < r.bottom && r.top < it.bottom }) return Frame(x, y, w, h)
                x += step
            }
            y += step
        }
        // The page is full: place it centred on top; the user can move it.
        return Frame(((1f - w) / 2f).coerceAtLeast(0f), ((pageHeight - h) / 2f).coerceAtLeast(0f), w, h)
    }
}
