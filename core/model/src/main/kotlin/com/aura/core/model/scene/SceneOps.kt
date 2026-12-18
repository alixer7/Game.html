package com.aura.core.model.scene

import kotlin.math.abs

/**
 * Pure editing operations used by the Design Studio. All functions return new values; the studio
 * records each result in an [com.aura.core.model.edit.EditHistory].
 */
object SceneOps {

    fun addLayer(page: PageSpec, layer: LayerSpec): PageSpec {
        require(page.layers.none { it.id == layer.id }) { "Duplicate layer id ${layer.id}" }
        return page.copy(layers = page.layers + layer)
    }

    /** Removes layers; removing a group also removes its children. */
    fun removeLayers(page: PageSpec, ids: Set<String>): PageSpec {
        val groups = page.layers.filter { it.id in ids && it.kind == LayerKind.Group }.map { it.id }.toSet()
        return page.copy(layers = page.layers.filterNot { it.id in ids || it.groupId in groups })
    }

    fun updateLayer(page: PageSpec, id: String, transform: (LayerSpec) -> LayerSpec): PageSpec =
        page.copy(layers = page.layers.map { if (it.id == id) transform(it) else it })

    fun updateLayers(page: PageSpec, ids: Set<String>, transform: (LayerSpec) -> LayerSpec): PageSpec =
        page.copy(layers = page.layers.map { if (it.id in ids) transform(it) else it })

    fun duplicate(page: PageSpec, id: String, newId: String, offset: Float = 0.04f): PageSpec {
        val src = page.layer(id) ?: return page
        val copy = src.copy(
            id = newId,
            name = if (src.name.isBlank()) "" else "${src.name} copy",
            frame = if (src.frame.coversPage) src.frame else src.frame.copy(x = src.frame.x + offset, y = src.frame.y + offset),
            depth = src.depth + 0.01f,
            locked = false,
        )
        return page.copy(layers = page.layers + copy)
    }

    /** Moves unlocked, non-page-covering layers (and members of moved groups) by a delta. */
    fun move(page: PageSpec, ids: Set<String>, dx: Float, dy: Float): PageSpec {
        val expanded = expandGroups(page, ids)
        return page.copy(layers = page.layers.map { l ->
            if (l.id in expanded && !l.locked && !l.frame.coversPage) {
                val sign = if (l.frame.anchor == Anchor.Bottom) -1f else 1f
                l.copy(frame = l.frame.copy(x = l.frame.x + dx, y = l.frame.y + dy * sign))
            } else l
        })
    }

    enum class Handle { TopStart, Top, TopEnd, End, BottomEnd, Bottom, BottomStart, Start }

    /** Resizes one layer by dragging [handle]; sizes never go below [minSize]. */
    fun resize(
        page: PageSpec, id: String, handle: Handle, dx: Float, dy: Float,
        pageHeight: Float, keepAspect: Boolean = false, minSize: Float = 0.06f,
    ): PageSpec = updateLayer(page, id) { l ->
        if (l.locked || l.frame.coversPage) return@updateLayer l
        val r = l.frame.toRect(pageHeight)
        var left = r.left; var top = r.top; var right = r.right; var bottom = r.bottom
        when (handle) {
            Handle.TopStart -> { left += dx; top += dy }
            Handle.Top -> top += dy
            Handle.TopEnd -> { right += dx; top += dy }
            Handle.End -> right += dx
            Handle.BottomEnd -> { right += dx; bottom += dy }
            Handle.Bottom -> bottom += dy
            Handle.BottomStart -> { left += dx; bottom += dy }
            Handle.Start -> left += dx
        }
        if (right - left < minSize) { if (handle in setOf(Handle.TopStart, Handle.Start, Handle.BottomStart)) left = right - minSize else right = left + minSize }
        if (bottom - top < minSize) { if (handle in setOf(Handle.TopStart, Handle.Top, Handle.TopEnd)) top = bottom - minSize else bottom = top + minSize }
        if (keepAspect && r.height > 0f) {
            val aspect = r.width / r.height
            val w = right - left
            val h = w / aspect
            if (handle in setOf(Handle.TopStart, Handle.Top, Handle.TopEnd)) top = bottom - h else bottom = top + h
        }
        l.copy(frame = Frame.fromRect(Rect(left, top, right, bottom), l.frame.anchor, pageHeight))
    }

    fun rotate(page: PageSpec, id: String, degrees: Float, snap: Float = 0f): PageSpec = updateLayer(page, id) { l ->
        if (l.locked) l else {
            var d = ((degrees % 360f) + 540f) % 360f - 180f
            if (snap > 0f) {
                val nearest = Math.round(d / snap) * snap
                if (abs(nearest - d) < snap * 0.18f) d = nearest
            }
            l.copy(rotation = d)
        }
    }

    // -- Ordering -------------------------------------------------------------------------------

    private fun reassignDepths(page: PageSpec, order: List<LayerSpec>): PageSpec {
        // Keep background layers below everything by preserving relative magnitude buckets.
        val depths = order.mapIndexed { i, l -> l.id to i.toFloat() }.toMap()
        return page.copy(layers = page.layers.map { it.copy(depth = depths.getValue(it.id)) })
    }

    fun bringToFront(page: PageSpec, id: String): PageSpec {
        val order = page.drawOrder().toMutableList()
        val l = order.firstOrNull { it.id == id } ?: return page
        order.remove(l); order.add(l)
        return reassignDepths(page, order)
    }

    fun sendToBack(page: PageSpec, id: String): PageSpec {
        val order = page.drawOrder().toMutableList()
        val l = order.firstOrNull { it.id == id } ?: return page
        order.remove(l); order.add(0, l)
        return reassignDepths(page, order)
    }

    fun bringForward(page: PageSpec, id: String): PageSpec = step(page, id, +1)
    fun sendBackward(page: PageSpec, id: String): PageSpec = step(page, id, -1)

    private fun step(page: PageSpec, id: String, delta: Int): PageSpec {
        val order = page.drawOrder().toMutableList()
        val i = order.indexOfFirst { it.id == id }
        if (i < 0) return page
        val j = (i + delta).coerceIn(0, order.lastIndex)
        if (i == j) return page
        val l = order.removeAt(i); order.add(j, l)
        return reassignDepths(page, order)
    }

    /** Moves a layer to a position in the draw order (0 = bottom). */
    fun reorder(page: PageSpec, id: String, toIndex: Int): PageSpec {
        val order = page.drawOrder().toMutableList()
        val i = order.indexOfFirst { it.id == id }
        if (i < 0) return page
        val l = order.removeAt(i)
        order.add(toIndex.coerceIn(0, order.size), l)
        return reassignDepths(page, order)
    }

    // -- Grouping -------------------------------------------------------------------------------

    fun expandGroups(page: PageSpec, ids: Set<String>): Set<String> {
        val groups = page.layers.filter { it.id in ids && it.kind == LayerKind.Group }.map { it.id }.toSet()
        return ids + page.layers.filter { it.groupId != null && it.groupId in groups }.map { it.id }
    }

    fun group(page: PageSpec, ids: Set<String>, groupId: String, pageHeight: Float, name: String = "Group"): PageSpec {
        val members = page.layers.filter { it.id in ids && it.kind != LayerKind.Group }
        if (members.size < 2) return page
        val bounds = members.map { it.frame.toRect(pageHeight) }.reduce(Rect::union)
        val group = LayerSpec(
            id = groupId, name = name, kind = LayerKind.Group,
            frame = Frame.fromRect(bounds, Anchor.Top, pageHeight),
            depth = members.maxOf { it.depth } + 0.001f,
            content = LayerContent.Group,
        )
        return page.copy(layers = page.layers.map { if (it.id in ids) it.copy(groupId = groupId) else it } + group)
    }

    fun ungroup(page: PageSpec, groupId: String): PageSpec =
        page.copy(layers = page.layers.filterNot { it.id == groupId }.map { if (it.groupId == groupId) it.copy(groupId = null) else it })

    /** Recomputes group bounds after their members moved. */
    fun refreshGroupBounds(page: PageSpec, pageHeight: Float): PageSpec = page.copy(layers = page.layers.map { l ->
        if (l.kind != LayerKind.Group) l else {
            val members = page.layers.filter { it.groupId == l.id }
            if (members.isEmpty()) l else l.copy(frame = Frame.fromRect(members.map { it.frame.toRect(pageHeight) }.reduce(Rect::union), Anchor.Top, pageHeight))
        }
    })

    // -- Alignment ------------------------------------------------------------------------------

    enum class Align { Start, CenterHorizontal, End, Top, CenterVertical, Bottom }

    /**
     * Aligns layers to the selection bounds (or to the page when only one layer is selected).
     * Coordinates are LTR; the renderer mirrors in RTL.
     */
    fun align(page: PageSpec, ids: Set<String>, align: Align, pageHeight: Float): PageSpec {
        val targets = page.layers.filter { it.id in ids && !it.locked && !it.frame.coversPage }
        if (targets.isEmpty()) return page
        val bounds = if (targets.size == 1) Rect(0f, 0f, 1f, pageHeight) else targets.map { it.frame.toRect(pageHeight) }.reduce(Rect::union)
        return page.copy(layers = page.layers.map { l ->
            if (l !in targets) return@map l
            val r = l.frame.toRect(pageHeight)
            val moved = when (align) {
                Align.Start -> r.offset(bounds.left - r.left, 0f)
                Align.CenterHorizontal -> r.offset(bounds.centerX - r.centerX, 0f)
                Align.End -> r.offset(bounds.right - r.right, 0f)
                Align.Top -> r.offset(0f, bounds.top - r.top)
                Align.CenterVertical -> r.offset(0f, bounds.centerY - r.centerY)
                Align.Bottom -> r.offset(0f, bounds.bottom - r.bottom)
            }
            l.copy(frame = Frame.fromRect(moved, l.frame.anchor, pageHeight))
        })
    }

    /** Distributes three or more layers with equal gaps along an axis. */
    fun distribute(page: PageSpec, ids: Set<String>, horizontal: Boolean, pageHeight: Float): PageSpec {
        val targets = page.layers.filter { it.id in ids && !it.locked && !it.frame.coversPage }
            .sortedBy { if (horizontal) it.frame.toRect(pageHeight).left else it.frame.toRect(pageHeight).top }
        if (targets.size < 3) return page
        val rects = targets.map { it.frame.toRect(pageHeight) }
        val start = if (horizontal) rects.first().left else rects.first().top
        val end = if (horizontal) rects.last().right else rects.last().bottom
        val total = rects.sumOf { (if (horizontal) it.width else it.height).toDouble() }.toFloat()
        val gap = (end - start - total) / (targets.size - 1)
        var cursor = start
        val newRects = rects.map { r ->
            val moved = if (horizontal) r.offset(cursor - r.left, 0f) else r.offset(0f, cursor - r.top)
            cursor += (if (horizontal) r.width else r.height) + gap
            moved
        }
        val byId = targets.zip(newRects).associate { (l, r) -> l.id to Frame.fromRect(r, l.frame.anchor, pageHeight) }
        return page.copy(layers = page.layers.map { l -> byId[l.id]?.let { l.copy(frame = it) } ?: l })
    }

    // -- Snapping -------------------------------------------------------------------------------

    data class Guide(val vertical: Boolean, val position: Float)

    data class SnapResult(val rect: Rect, val guides: List<Guide>)

    /**
     * Snaps a moving rectangle to page edges/centre and to the edges/centres of other layers.
     * Returns the snapped rect plus the guides to draw.
     */
    fun snap(moving: Rect, others: List<Rect>, pageHeight: Float, threshold: Float = 0.012f, margin: Float = 0.05f): SnapResult {
        val xTargets = mutableListOf(0f, margin, 0.5f, 1f - margin, 1f)
        val yTargets = mutableListOf(0f, pageHeight / 2f, pageHeight)
        others.forEach { o ->
            xTargets += listOf(o.left, o.centerX, o.right)
            yTargets += listOf(o.top, o.centerY, o.bottom)
        }
        fun best(values: List<Float>, targets: List<Float>): Pair<Float, Float>? {
            var bestDelta: Float? = null; var bestTarget = 0f
            for (v in values) for (t in targets) {
                val d = t - v
                if (abs(d) <= threshold && (bestDelta == null || abs(d) < abs(bestDelta))) { bestDelta = d; bestTarget = t }
            }
            return bestDelta?.let { it to bestTarget }
        }
        val bx = best(listOf(moving.left, moving.centerX, moving.right), xTargets)
        val by = best(listOf(moving.top, moving.centerY, moving.bottom), yTargets)
        val guides = buildList {
            bx?.let { add(Guide(vertical = true, position = it.second)) }
            by?.let { add(Guide(vertical = false, position = it.second)) }
        }
        return SnapResult(moving.offset(bx?.first ?: 0f, by?.first ?: 0f), guides)
    }

    /** Layers whose frame contains the point (topmost first); used for hit-testing in the editor. */
    fun hitTest(page: PageSpec, x: Float, y: Float, pageHeight: Float): List<LayerSpec> =
        page.drawOrder().asReversed().filter { it.visible && !it.frame.coversPage && it.kind != LayerKind.Group && it.frame.toRect(pageHeight).contains(x, y) }
}
