package com.aura.feature.studio

import android.net.Uri
import com.aura.core.data.ConfigStore
import com.aura.core.data.ThemeEntry
import com.aura.core.data.ThemeLibrary
import com.aura.core.design.scene.SceneGeometry
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.edit.EditHistory
import com.aura.core.model.scene.Anchor
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.Rect
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.model.theme.ThemeSwitch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.util.UUID
import kotlin.math.max
import androidx.compose.ui.geometry.Rect as PxRect

/**
 * The Design Studio's state and every edit it makes. The theme being designed is the live one:
 * each change is recorded as an undo step, shown on the canvas at once and written into Aura's
 * configuration a moment later (which [ConfigStore] saves atomically), so leaving the Studio or
 * losing power never loses work. Checkpoints of the whole theme are kept on disk at the start of
 * every session, every few minutes of editing and before anything that replaces the design, and
 * any of them can be restored.
 */
class StudioController(
    private val store: ConfigStore,
    private val themes: ThemeLibrary,
    private val storage: StudioStorage,
    private val host: StudioHost,
    private val scope: CoroutineScope,
    private val clock: () -> Long = System::currentTimeMillis,
    private val newId: () -> String = { UUID.randomUUID().toString().replace("-", "").take(8) },
    private val commitDelayMs: Long = 300,
    private val checkpointEveryMs: Long = 3 * 60_000L,
) {
    private var history = EditHistory(store.current.theme)
    private val _draft = MutableStateFlow(store.current.theme)
    private val _sessionStart = MutableStateFlow(store.current.theme)
    private val _history = MutableStateFlow(HistoryState())
    private val _pageId = MutableStateFlow(homePageId(store.current.theme))
    private val _selection = MutableStateFlow<Set<String>>(emptySet())
    private val _module = MutableStateFlow(StudioModule.Layers)
    private val _guides = MutableStateFlow<List<SceneOps.Guide>>(emptyList())
    private val _preview = MutableStateFlow<ThemeSpec?>(null)
    private val _clipboard = MutableStateFlow<List<LayerSpec>>(emptyList())
    private val _messages = MutableSharedFlow<StudioMessage>(extraBufferCapacity = 8)
    private var lastPruneMs: Long? = null

    /** The theme being designed (also the live theme, a moment after each edit). */
    val draft: StateFlow<ThemeSpec> = _draft.asStateFlow()

    /** The theme as it was when the Studio was opened: the Studio's own chrome and "revert" use it. */
    val sessionStart: StateFlow<ThemeSpec> = _sessionStart.asStateFlow()
    val historyState: StateFlow<HistoryState> = _history.asStateFlow()
    val pageId: StateFlow<String> = _pageId.asStateFlow()
    val selection: StateFlow<Set<String>> = _selection.asStateFlow()
    val module: StateFlow<StudioModule> = _module.asStateFlow()

    /** Alignment guides to draw while something is being dragged, in page-width units of the whole page. */
    val guides: StateFlow<List<SceneOps.Guide>> = _guides.asStateFlow()

    /** A library theme shown on the canvas without applying it. */
    val preview: StateFlow<ThemeSpec?> = _preview.asStateFlow()
    val clipboard: StateFlow<List<LayerSpec>> = _clipboard.asStateFlow()
    val messages: SharedFlow<StudioMessage> = _messages.asSharedFlow()
    val config: StateFlow<AuraConfig> get() = store.state
    val themeEntries: StateFlow<List<ThemeEntry>> get() = themes.entries
    val checkpoints: StateFlow<List<Checkpoint>> get() = storage.checkpoints
    val userTemplates: StateFlow<List<StudioTemplate>> get() = storage.templates
    val builtInTemplates: List<StudioTemplate> get() = Templates.builtIn
    val studioHost: StudioHost get() = host

    /** Canvas size and insets, for turning finger movement into page units. */
    var metrics: CanvasMetrics = CanvasMetrics.Default

    private var isOpen = false
    private var watcher: Job? = null
    private var pendingCommit: Job? = null
    private var lastCommitted: ThemeSpec? = null
    private var lastCheckpointMs = 0L
    private var editsSinceCheckpoint = 0

    // -- Session ----------------------------------------------------------------------------------

    /**
     * Starts a Studio session. [argument] picks what to show: a module name ("wallpaper",
     * "themes", ...), "themes:<id>" to preview a library theme, "page:<id>" or "layer:<page>:<layer>".
     */
    fun open(argument: String? = null) {
        val live = store.current.theme
        if (live != _draft.value) {
            history = EditHistory(live)
            _draft.value = live
            _selection.value = emptySet()
        }
        lastCommitted = live
        _sessionStart.value = live
        if (_draft.value.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(live)
        isOpen = true
        publishHistory()
        handleArgument(argument)
        scope.launch {
            runCatching { storage.refresh(); themes.refresh() }
            storage.checkpoint(live, CheckpointReason.SessionStart)
            lastCheckpointMs = clock()
            editsSinceCheckpoint = 0
        }
        if (watcher == null) watcher = scope.launch { store.state.collect { onStoreChanged(it.theme) } }
    }

    /**
     * Ends the session: pending changes are written at once. Afterwards, at most every few hours,
     * pictures that nothing saved refers to any more are deleted.
     */
    fun close() {
        isOpen = false
        _preview.value = null
        _guides.value = emptyList()
        moveStart = null
        commitNow()
        val now = clock()
        val prune = lastPruneMs?.let { now - it >= PRUNE_EVERY_MS } ?: true
        if (prune) lastPruneMs = now
        scope.launch {
            runCatching { store.flush() }
            if (prune) runCatching { storage.pruneImages(host.savedDataRoots) }
        }
    }

    /** Writes the design into the configuration now and saves it. */
    suspend fun flush() {
        commitNow()
        store.flush()
    }

    fun handleArgument(argument: String?) {
        val arg = argument?.trim().orEmpty()
        if (arg.isEmpty()) return
        val section = arg.substringBefore(':')
        val rest = arg.substringAfter(':', "")
        when (section.lowercase()) {
            "themes" -> { _module.value = StudioModule.Themes; if (rest.isNotEmpty()) previewTheme(rest) }
            "page" -> selectPage(rest)
            "layer" -> {
                val sep = if ('/' in rest) '/' else ':'
                val pageId = rest.substringBefore(sep)
                val layerId = rest.substringAfter(sep, "")
                selectPage(pageId)
                if (currentPage().layer(layerId) != null) _selection.value = setOf(layerId)
                _module.value = StudioModule.Layers
            }
            "recovery" -> _module.value = StudioModule.Themes
            else -> StudioModule.parse(section)?.let { _module.value = it }
        }
    }

    fun showModule(module: StudioModule) { _module.value = module }

    private fun onStoreChanged(theme: ThemeSpec) {
        if (!isOpen || pendingCommit != null) return
        if (theme == lastCommitted || theme == _draft.value) return
        // Changed elsewhere while the Studio was open (Luma, a restore): adopt it as an undoable step.
        lastCommitted = theme
        _draft.value = theme
        history.push(theme, "Changed outside the Studio", null, clock())
        fixSelection()
        publishHistory()
    }

    // -- Editing core -----------------------------------------------------------------------------

    /**
     * Changes the theme as one undo step. Steps with the same [key] made in quick succession (every
     * frame of a drag or a slider) merge into one.
     */
    fun editTheme(label: String, key: String? = null, nowMs: Long = clock(), transform: (ThemeSpec) -> ThemeSpec): Boolean {
        val before = _draft.value
        val next = runCatching { transform(before) }.getOrElse { return false }
        if (next == before) return false
        _draft.value = next
        history.push(next, label, key, nowMs)
        editsSinceCheckpoint++
        publishHistory()
        scheduleCommit()
        return true
    }

    /** Changes one page as one undo step (the current page unless [pageId] is given). */
    fun editPage(label: String, key: String? = null, pageId: String = _pageId.value, nowMs: Long = clock(), transform: (PageSpec) -> PageSpec): Boolean =
        editTheme(label, key, nowMs) { t -> t.copy(scene = t.scene.copy(pages = t.scene.pages.map { if (it.id == pageId) transform(it) else it })) }

    /** Ends merging, so the next change starts a new undo step (call at the end of a gesture). */
    fun seal() = history.seal()

    fun undo() { history.undo()?.let(::restoreState) }
    fun redo() { history.redo()?.let(::restoreState) }

    private fun restoreState(state: ThemeSpec) {
        _draft.value = state
        if (state.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(state)
        fixSelection()
        publishHistory()
        scheduleCommit()
    }

    private fun publishHistory() {
        _history.value = HistoryState(history.canUndo, history.canRedo, history.undoLabel, history.redoLabel, history.size)
    }

    private fun fixSelection() {
        val page = currentPage()
        _selection.value = _selection.value.filterTo(mutableSetOf()) { page.layer(it) != null }
    }

    private fun scheduleCommit() {
        pendingCommit?.cancel()
        pendingCommit = scope.launch {
            delay(commitDelayMs)
            pendingCommit = null
            commitNow()
        }
    }

    private fun commitNow() {
        pendingCommit?.cancel()
        pendingCommit = null
        val theme = _draft.value
        if (theme == lastCommitted && store.current.theme == theme) return
        lastCommitted = theme
        store.update { it.copy(theme = theme) }
        maybeCheckpoint()
    }

    private fun maybeCheckpoint() {
        if (editsSinceCheckpoint == 0 || clock() - lastCheckpointMs < checkpointEveryMs) return
        val theme = _draft.value
        lastCheckpointMs = clock()
        editsSinceCheckpoint = 0
        scope.launch { storage.checkpoint(theme, CheckpointReason.Autosave) }
    }

    // -- Pages ------------------------------------------------------------------------------------

    fun currentPage(): PageSpec = pageOf(_draft.value, _pageId.value)

    fun heights(page: PageSpec = currentPage()): PageHeights = metrics.heights(page)

    fun selectPage(id: String) {
        if (_draft.value.scene.pages.none { it.id == id } || id == _pageId.value) return
        _pageId.value = id
        _selection.value = emptySet()
        history.seal()
    }

    /** Adds a page, empty or from a page template, after the current one. */
    fun addPage(template: StudioTemplate? = null, name: String? = null) {
        val id = "page-${newId()}"
        val title = name?.takeIf { it.isNotBlank() } ?: template?.name ?: "Page ${_draft.value.scene.pages.size + 1}"
        val page = template?.takeIf { it.kind == TemplateKind.Page }?.let { Templates.page(it, id, title, newId) }
            ?: PageSpec(id, title, backgroundOf(currentPage()))
        editTheme("Add page") { t ->
            val at = t.scene.pages.indexOfFirst { it.id == _pageId.value } + 1
            val pages = t.scene.pages.toMutableList().apply { add(at.coerceIn(0, size), page) }
            val home = t.scene.pages.getOrNull(t.scene.homePage)?.id
            t.copy(scene = t.scene.copy(pages = pages, homePage = pages.indexOfFirst { it.id == home }.coerceAtLeast(0)))
        }
        selectPage(id)
    }

    fun duplicatePage(id: String = _pageId.value) {
        val src = _draft.value.scene.pages.firstOrNull { it.id == id } ?: return
        val copyId = "page-${newId()}"
        val copied = src.layers.filter { it.isCopyable }
        val ids = copied.associate { it.id to "${it.id.substringBefore('-')}-${newId()}" }
        val copy = src.copy(
            id = copyId, name = "${src.name} copy",
            layers = copied.map { l -> l.copy(id = ids.getValue(l.id), groupId = l.groupId?.let { ids[it] }) },
        )
        editTheme("Duplicate page") { t ->
            val at = t.scene.pages.indexOfFirst { it.id == id } + 1
            val pages = t.scene.pages.toMutableList().apply { add(at, copy) }
            val home = t.scene.pages.getOrNull(t.scene.homePage)?.id
            t.copy(scene = t.scene.copy(pages = pages, homePage = pages.indexOfFirst { it.id == home }.coerceAtLeast(0)))
        }
        selectPage(copyId)
    }

    fun deletePage(id: String = _pageId.value) {
        val pages = _draft.value.scene.pages
        if (pages.size <= 1) { _messages.tryEmit(StudioMessage.LastPage); return }
        val index = pages.indexOfFirst { it.id == id }.takeIf { it >= 0 } ?: return
        val home = pages.getOrNull(_draft.value.scene.homePage)?.id
        val remaining = pages.filterNot { it.id == id }
        if (id == _pageId.value) {
            _pageId.value = remaining[(index - 1).coerceAtLeast(0).coerceAtMost(remaining.lastIndex)].id
            _selection.value = emptySet()
        }
        editTheme("Delete page") { t ->
            t.copy(scene = t.scene.copy(pages = remaining, homePage = remaining.indexOfFirst { it.id == home }.takeIf { it >= 0 } ?: 0))
        }
    }

    fun renamePage(id: String, name: String) {
        val clean = name.trim().take(40)
        if (clean.isEmpty()) return
        editPage("Rename page", pageId = id) { it.copy(name = clean) }
    }

    fun movePage(id: String, toIndex: Int) = editTheme("Reorder pages") { t ->
        val pages = t.scene.pages.toMutableList()
        val from = pages.indexOfFirst { it.id == id }
        if (from < 0) return@editTheme t
        val home = pages[t.scene.homePage.coerceIn(0, pages.lastIndex)].id
        pages.add(toIndex.coerceIn(0, pages.lastIndex), pages.removeAt(from))
        t.copy(scene = t.scene.copy(pages = pages, homePage = pages.indexOfFirst { it.id == home }))
    }

    fun setHomePage(id: String) = editTheme("Set home page") { t ->
        val i = t.scene.pages.indexOfFirst { it.id == id }
        if (i < 0) t else t.copy(scene = t.scene.copy(homePage = i))
    }

    /** Replaces the current page's layers with a page template's, keeping the page itself. */
    fun applyPageTemplate(template: StudioTemplate) {
        if (template.kind != TemplateKind.Page) return
        // It replaces everything on the page, so the design is kept as a checkpoint first.
        val before = _draft.value
        scope.launch { storage.checkpoint(before, CheckpointReason.BeforeApply) }
        val page = Templates.page(template, _pageId.value, currentPage().name, newId)
        _selection.value = emptySet()
        editPage("Use ${template.name}") { it.copy(layers = page.layers, parallax = page.parallax, designHeight = page.designHeight) }
    }

    // -- Selection --------------------------------------------------------------------------------

    /** Selects a layer (adds or removes it with [additive]); null clears the selection. */
    fun select(id: String?, additive: Boolean = false) {
        history.seal()
        if (id == null) { _selection.value = emptySet(); return }
        if (currentPage().layer(id) == null) return
        _selection.value = when {
            !additive -> setOf(id)
            id in _selection.value -> _selection.value - id
            else -> _selection.value + id
        }
    }

    fun selectAll() {
        _selection.value = currentPage().layers.filter { !it.frame.coversPage && it.groupId == null }.map { it.id }.toSet()
    }

    /**
     * Selects what is under a tap at ([x], [y]) canvas pixels. A tap on a group member selects the
     * group first; tapping the selected group again picks the member under the finger.
     */
    fun tapCanvas(x: Float, y: Float, additive: Boolean = false) {
        val page = currentPage()
        val m = metrics
        val hits = SceneGeometry.hitTest(page, x, y, m.size, m.rtl, m.safeTop, m.safeBottom)
        val hit = hits.firstOrNull()
        if (hit == null) { if (!additive) select(null); return }
        val group = hit.groupId?.let { page.layer(it) }
        val target = if (group != null && group.id !in _selection.value && hit.id !in _selection.value) group.id else hit.id
        select(target, additive)
    }

    // -- Direct manipulation ----------------------------------------------------------------------

    private var moveStart: Map<String, Frame>? = null
    private var gestureKey: String = ""
    /** One timestamp for every step of a gesture, so a drag that pauses still merges into one undo step. */
    private var gestureTime: Long = 0L
    private var resizeStart: LayerSpec? = null
    private var rotateStart: Float = Float.NaN

    /** Picks up the selection (or [ids]) for a drag. Locked layers stay put. */
    fun beginMove(ids: Set<String> = _selection.value) {
        val page = currentPage()
        val expanded = SceneOps.expandGroups(page, ids)
        val movable = page.layers.filter { it.id in expanded && !it.locked && !it.frame.coversPage }
        if (movable.isEmpty() && page.layers.any { it.id in expanded && it.locked }) _messages.tryEmit(StudioMessage.Locked)
        moveStart = movable.associate { it.id to it.frame }
        gestureTime = clock()
        gestureKey = "move:$gestureTime:${newId()}"
    }

    /**
     * Moves what [beginMove] picked up by ([dxPx], [dyPx]) pixels from where the drag began, snapping
     * the selection's edges and centre to the page and to other layers.
     */
    fun dragMove(dxPx: Float, dyPx: Float, snap: Boolean = true) {
        val start = moveStart?.takeIf { it.isNotEmpty() } ?: return
        val page = currentPage()
        val m = metrics
        val w = m.size.width.toFloat().coerceAtLeast(1f)
        var dx = dxPx
        var dy = dyPx
        if (snap) {
            val startRects = page.layers.filter { it.id in start }.map { pxRect(it.copy(frame = start.getValue(it.id)), page, m) }
            val moving = startRects.reduce { a, b -> a.unionWith(b) }.translate(dxPx, dyPx)
            val movingGroups = page.layers.filter { it.id in start && it.kind == LayerKind.Group }.map { it.id }.toSet()
            val others = page.layers
                .filter { it.id !in start && it.visible && !it.frame.coversPage && it.kind != LayerKind.Group && it.groupId !in movingGroups }
                .map { pxRect(it, page, m).unitRect(w) }
            val result = SceneOps.snap(moving.unitRect(w), others, m.size.height / w, threshold = m.snapPx / w)
            dx += result.rect.left * w - moving.left
            dy += result.rect.top * w - moving.top
            _guides.value = result.guides
        } else _guides.value = emptyList()
        val heights = heights(page)
        editPage("Move", gestureKey, nowMs = gestureTime) { p ->
            val moved = p.copy(layers = p.layers.map { l ->
                val f0 = start[l.id] ?: return@map l
                val d = SceneGeometry.deltaUnits(l, dx, dy, m.size, m.rtl, m.safeTop, m.safeBottom, p.designHeight)
                val sign = if (f0.anchor == Anchor.Bottom) -1f else 1f
                l.copy(frame = f0.copy(x = f0.x + d.x, y = f0.y + d.y * sign))
            })
            SceneOps.refreshGroupBounds(moved, heights.live)
        }
    }

    /** Nudges the selection by a small step in page units (arrow buttons). */
    fun nudge(dx: Float, dy: Float) {
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        val heights = heights()
        editPage("Nudge", "nudge") { SceneOps.refreshGroupBounds(SceneOps.move(it, ids, dx, dy), heights.live) }
    }

    fun beginResize(id: String) {
        resizeStart = currentPage().layer(id)?.takeIf { !it.locked && !it.frame.coversPage }
        if (resizeStart == null && currentPage().layer(id)?.locked == true) _messages.tryEmit(StudioMessage.Locked)
        gestureTime = clock()
        gestureKey = "resize:$gestureTime:${newId()}"
    }

    /**
     * Resizes the layer picked up by [beginResize] by dragging [handle] ([dxPx], [dyPx]) pixels
     * from where the drag began. [handle] is in the layer's own reading order (start is the left
     * edge in left-to-right pages and the right edge when a right-to-left page mirrors the layer).
     */
    fun dragResize(handle: SceneOps.Handle, dxPx: Float, dyPx: Float, keepAspect: Boolean = false) {
        val start = resizeStart ?: return
        val page = currentPage()
        val m = metrics
        val d = SceneGeometry.deltaUnits(start, dxPx, dyPx, m.size, m.rtl, m.safeTop, m.safeBottom, page.designHeight)
        val h = heights(page).of(start)
        editPage("Resize", gestureKey, nowMs = gestureTime) { p ->
            val restored = SceneOps.updateLayer(p, start.id) { it.copy(frame = start.frame) }
            val resized = SceneOps.resize(restored, start.id, handle, d.x, d.y, h, keepAspect || start.kind == LayerKind.Group, minSize = 0.05f)
            if (start.kind == LayerKind.Group) scaleMembers(resized, start, p, h) else SceneOps.refreshGroupBounds(resized, heights(p).live)
        }
    }

    /** Scales a group's members with the group when the group itself is resized. */
    private fun scaleMembers(page: PageSpec, before: LayerSpec, original: PageSpec, h: Float): PageSpec {
        val after = page.layer(before.id) ?: return page
        val r0 = before.frame.toRect(h)
        val r1 = after.frame.toRect(h)
        val sx = r1.width / r0.width.coerceAtLeast(1e-4f)
        val sy = r1.height / r0.height.coerceAtLeast(1e-4f)
        val startMembers = (resizeMembers ?: original.layers.filter { it.groupId == before.id }.associateBy { it.id }.also { resizeMembers = it })
        return page.copy(layers = page.layers.map { l ->
            val m0 = startMembers[l.id] ?: return@map l
            val mh = heights(page).of(m0)
            val r = m0.frame.toRect(mh)
            val nr = Rect(r1.left + (r.left - r0.left) * sx, r1.top + (r.top - r0.top) * sy, r1.left + (r.right - r0.left) * sx, r1.top + (r.bottom - r0.top) * sy)
            l.copy(frame = Frame.fromRect(nr, m0.frame.anchor, mh))
        })
    }

    private var resizeMembers: Map<String, LayerSpec>? = null

    fun beginRotate(id: String) {
        val layer = currentPage().layer(id)
        if (layer?.locked == true) _messages.tryEmit(StudioMessage.Locked)
        rotateStart = layer?.takeIf { !it.locked }?.rotation ?: Float.NaN
        gestureTime = clock()
        gestureKey = "rotate:$gestureTime:${newId()}"
    }

    /** Rotates by [deltaDegrees] from the angle at [beginRotate], snapping near multiples of 15°. */
    fun dragRotate(id: String, deltaDegrees: Float, snap: Boolean = true) {
        if (rotateStart.isNaN()) return
        editPage("Rotate", gestureKey, nowMs = gestureTime) { SceneOps.rotate(it, id, rotateStart + deltaDegrees, if (snap) 15f else 0f) }
    }

    /** Ends a drag, resize or rotation. */
    fun endGesture() {
        moveStart = null
        resizeStart = null
        resizeMembers = null
        rotateStart = Float.NaN
        _guides.value = emptyList()
        history.seal()
    }

    // -- Layer commands ---------------------------------------------------------------------------

    fun updateLayer(id: String, label: String, key: String? = null, transform: (LayerSpec) -> LayerSpec) =
        editPage(label, key) { SceneOps.updateLayer(it, id, transform) }

    fun updateSelection(label: String, key: String? = null, transform: (LayerSpec) -> LayerSpec) {
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        editPage(label, key) { SceneOps.updateLayers(it, ids, transform) }
    }

    /** Sets a frame from the inspector's numbers (page units); locked layers are left alone. */
    fun setFrame(id: String, frame: Frame) {
        val layer = currentPage().layer(id) ?: return
        if (layer.locked) { _messages.tryEmit(StudioMessage.Locked); return }
        val clean = if (frame.coversPage) frame else frame.copy(width = frame.width.coerceIn(0.03f, 2f), height = frame.height.coerceIn(0.03f, 4f))
        val heights = heights()
        editPage("Position", "frame:$id") { SceneOps.refreshGroupBounds(SceneOps.updateLayer(it, id) { l -> l.copy(frame = clean) }, heights.live) }
    }

    /** Changes what a layer's position is measured from, keeping it where it is on screen. */
    fun setAnchor(id: String, anchor: Anchor) {
        val layer = currentPage().layer(id) ?: return
        if (layer.frame.coversPage || layer.frame.anchor == anchor) return
        val h = heights().of(layer)
        updateLayer(id, "Anchor") { it.copy(frame = Frame.fromRect(it.frame.toRect(h), anchor, h)) }
    }

    /** Makes a layer cover the whole page, or gives a full-page layer a frame of its own. */
    fun setFullPage(id: String, fullPage: Boolean) {
        val layer = currentPage().layer(id) ?: return
        if (layer.frame.coversPage == fullPage) return
        val frame = if (fullPage) Frame.FullPage else Frame(0.06f, 0.1f, 0.88f, 0.6f)
        updateLayer(id, if (fullPage) "Fill page" else "Free size") { it.copy(frame = frame) }
    }

    fun deleteSelection() {
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        val heights = heights()
        _selection.value = emptySet()
        editPage(if (ids.size == 1) "Delete layer" else "Delete ${ids.size} layers") { SceneOps.refreshGroupBounds(SceneOps.removeLayers(it, ids), heights.live) }
    }

    fun duplicateSelection() {
        val page = currentPage()
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        val expanded = SceneOps.expandGroups(page, ids)
        val newIds = expanded.associateWith { "${it.substringBefore('-')}-${newId()}" }
        val copies = page.layers.filter { it.id in expanded && it.isCopyable }.map { l ->
            l.copy(
                id = newIds.getValue(l.id),
                name = if (l.name.isBlank()) "" else "${l.name} copy",
                frame = if (l.frame.coversPage) l.frame else l.frame.copy(x = l.frame.x + 0.04f, y = l.frame.y + if (l.frame.anchor == Anchor.Bottom) -0.04f else 0.04f),
                depth = l.depth + 0.01f,
                locked = false,
                groupId = l.groupId?.let { newIds[it] ?: it },
            )
        }
        if (copies.isEmpty()) return
        editPage("Duplicate") { it.copy(layers = it.layers + copies) }
        _selection.value = copies.filter { c -> c.groupId == null || c.groupId !in newIds.values }.map { it.id }.toSet()
    }

    fun copySelection() {
        val page = currentPage()
        val expanded = SceneOps.expandGroups(page, _selection.value)
        _clipboard.value = page.drawOrder().filter { it.id in expanded && it.isCopyable }
    }

    /** Pastes copied layers into the current page with fresh ids, above everything else. */
    fun paste() {
        val layers = _clipboard.value.takeIf { it.isNotEmpty() } ?: return
        val ids = layers.associate { it.id to "${it.id.substringBefore('-')}-${newId()}" }
        val top = (currentPage().layers.maxOfOrNull { it.depth } ?: 0f).coerceAtLeast(0f) + 1f
        val pasted = layers.mapIndexed { i, l -> l.copy(id = ids.getValue(l.id), groupId = l.groupId?.let { ids[it] }, depth = top + i * 0.01f, locked = false) }
        editPage("Paste") { it.copy(layers = it.layers + pasted) }
        _selection.value = pasted.filter { it.groupId == null }.map { it.id }.toSet()
    }

    /** Moves the selected layers to another page. */
    fun moveSelectionToPage(pageId: String) {
        if (pageId == _pageId.value) return
        val page = currentPage()
        val expanded = SceneOps.expandGroups(page, _selection.value)
        val moving = page.layers.filter { it.id in expanded }
        if (moving.isEmpty()) return
        editTheme("Move to page") { t ->
            val target = t.scene.pages.firstOrNull { it.id == pageId } ?: return@editTheme t
            val taken = target.layers.map { it.id }.toSet()
            val ids = moving.associate { it.id to if (it.id in taken) "${it.id.substringBefore('-')}-${newId()}" else it.id }
            val top = (target.layers.maxOfOrNull { it.depth } ?: 0f).coerceAtLeast(0f) + 1f
            val moved = moving.mapIndexed { i, l -> l.copy(id = ids.getValue(l.id), groupId = l.groupId?.let { ids[it] }, depth = top + i * 0.01f) }
            t.copy(scene = t.scene.copy(pages = t.scene.pages.map { p ->
                when (p.id) {
                    page.id -> p.copy(layers = p.layers.filterNot { it.id in expanded })
                    pageId -> p.copy(layers = p.layers + moved)
                    else -> p
                }
            }))
        }
        _selection.value = emptySet()
    }

    enum class Arrange { Front, Forward, Backward, Back }

    fun arrange(order: Arrange) {
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        editPage("Arrange") { page ->
            val sorted = page.drawOrder().filter { it.id in ids }.let { if (order == Arrange.Front || order == Arrange.Backward) it else it.asReversed() }
            sorted.fold(page) { p, l ->
                when (order) {
                    Arrange.Front -> SceneOps.bringToFront(p, l.id)
                    Arrange.Forward -> SceneOps.bringForward(p, l.id)
                    Arrange.Backward -> SceneOps.sendBackward(p, l.id)
                    Arrange.Back -> SceneOps.sendToBack(p, l.id)
                }
            }
        }
    }

    /** Moves a layer to [toIndex] in the draw order (0 = bottom), from the layer list. */
    fun reorder(id: String, toIndex: Int) = editPage("Reorder", "reorder:$id") { SceneOps.reorder(it, id, toIndex) }

    fun align(align: SceneOps.Align) {
        val ids = _selection.value.takeIf { it.isNotEmpty() } ?: return
        val page = currentPage()
        val heights = heights(page)
        editPage("Align") { p ->
            // Align live and decorative layers each in their own space.
            val live = ids.filter { p.layer(it)?.isDecorative == false }.toSet()
            val deco = ids - live
            var out = p
            if (live.isNotEmpty()) out = SceneOps.align(out, live, align, heights.live)
            if (deco.isNotEmpty()) out = SceneOps.align(out, deco, align, heights.decorative)
            SceneOps.refreshGroupBounds(out, heights.live)
        }
    }

    fun distribute(horizontal: Boolean) {
        val ids = _selection.value.takeIf { it.size >= 3 } ?: return
        val heights = heights()
        editPage("Distribute") { SceneOps.refreshGroupBounds(SceneOps.distribute(it, ids, horizontal, heights.live), heights.live) }
    }

    fun groupSelection(name: String = "") {
        val page = currentPage()
        val ids = _selection.value.filter { page.layer(it)?.let { l -> l.groupId == null && l.kind != LayerKind.Group && !l.frame.coversPage } == true }.toSet()
        if (ids.size < 2) return
        val groupId = "g-${newId()}"
        editPage("Group") { SceneOps.group(it, ids, groupId, heights(it).live, name) }
        _selection.value = setOf(groupId)
    }

    fun ungroupSelection() {
        val page = currentPage()
        val groups = _selection.value.mapNotNull { page.layer(it) }.filter { it.kind == LayerKind.Group }
        if (groups.isEmpty()) return
        val members = groups.flatMap { g -> page.layers.filter { it.groupId == g.id } }.map { it.id }.toSet()
        editPage("Ungroup") { groups.fold(it) { p, g -> SceneOps.ungroup(p, g.id) } }
        _selection.value = members
    }

    fun setLocked(id: String, locked: Boolean) = updateLayer(id, if (locked) "Lock" else "Unlock") { it.copy(locked = locked) }
    fun setVisible(id: String, visible: Boolean) = updateLayer(id, if (visible) "Show" else "Hide") { it.copy(visible = visible) }
    fun renameLayer(id: String, name: String) = updateLayer(id, "Rename", "rename:$id") { it.copy(name = name.take(40)) }

    /** Locks or unlocks every layer of the current page. */
    fun lockPage(locked: Boolean) = editPage(if (locked) "Lock all" else "Unlock all") { p -> p.copy(layers = p.layers.map { it.copy(locked = locked) }) }

    /** Turns Home's own layout lock on or off (stops moving and resizing on the home screen). */
    fun setHomeLayoutLocked(locked: Boolean) = store.update { it.copy(home = it.home.copy(lockLayout = locked)) }

    // -- Adding layers ----------------------------------------------------------------------------

    private fun topDepth(page: PageSpec, decorative: Boolean): Float {
        val live = page.layers.filter { !it.isDecorative }.maxOfOrNull { it.depth } ?: 0f
        return if (decorative) {
            // New decoration goes above the existing decoration but under the live layers.
            val deco = page.layers.filter { it.isDecorative && !it.frame.coversPage }.maxOfOrNull { it.depth } ?: -10f
            val liveMin = page.layers.filter { !it.isDecorative }.minOfOrNull { it.depth } ?: 10f
            ((deco + 1f).coerceAtMost(liveMin - 0.5f))
        } else max(live, 0f) + 1f
    }

    /** A free spot for a [w]×[h] live layer, scanning down the page; falls back to the middle. */
    fun freeSpot(page: PageSpec, w: Float, h: Float, pageHeight: Float = heights(page).live): Frame {
        val margin = 0.06f
        val width = w.coerceAtMost(1f - 2 * margin)
        val taken = page.layers.filter { !it.isDecorative && !it.frame.coversPage && it.kind != LayerKind.Group && it.visible }.map { it.frame.toRect(pageHeight) }
        var y = 0.06f
        while (y + h <= pageHeight - 0.04f) {
            var x = margin
            while (x + width <= 1f - margin + 1e-4f) {
                val r = Rect(x, y, x + width, y + h)
                if (taken.none { it.intersects(r) }) return Frame(x, y, width, h)
                x += 0.02f
            }
            y += 0.02f
        }
        return Frame((1f - width) / 2f, ((pageHeight - h) / 2f).coerceAtLeast(0f), width, h)
    }

    private fun add(layer: LayerSpec, label: String) {
        editPage(label) { SceneOps.addLayer(it, layer) }
        _selection.value = setOf(layer.id)
    }

    fun addWidget(type: WidgetType, variant: String = "default", options: Map<String, String> = emptyMap()) {
        val page = currentPage()
        val frame = freeSpot(page, type.defaultWidth.coerceAtMost(0.88f), type.defaultHeight)
        add(LayerFactory.widget("w-${newId()}", type, frame, topDepth(page, false), variant, options), "Add ${type.name}")
    }

    fun addElement(kind: NewElement, text: String = "Aura") {
        val page = currentPage()
        val id = newId()
        val layer = when (kind) {
            NewElement.Text -> LayerFactory.text("t-$id", freeSpot(page, kind.width, kind.height), topDepth(page, false), text)
            NewElement.Shape -> LayerFactory.shape("s-$id", freeSpot(page, kind.width, kind.height), topDepth(page, false))
            NewElement.Light -> LayerFactory.light("light-$id", Frame(0.15f, 0.2f, kind.width, kind.height), topDepth(page, true))
            NewElement.Gradient -> LayerFactory.gradient("bg-$id", (page.layers.minOfOrNull { it.depth } ?: 0f) - 1f)
            NewElement.Effect -> LayerFactory.effect("fx-$id", EffectKind.Sparkles, topDepth(page, true))
            NewElement.Artwork -> LayerFactory.artwork("art-$id", "organic.blobs", topDepth(page, true))
            NewElement.Image -> return
        }
        add(layer, "Add ${kind.name.lowercase()}")
    }

    fun addEffect(effect: EffectKind) {
        val page = currentPage()
        add(LayerFactory.effect("fx-${newId()}", effect, topDepth(page, true)), "Add ${effect.name}")
    }

    /** Adds artwork drawn by [painter]; as the page background when [background] is set. */
    fun addArtwork(painter: String, background: Boolean) {
        val page = currentPage()
        val depth = if (background) (page.layers.minOfOrNull { it.depth } ?: -100f).coerceAtMost(-95f) - 1f else topDepth(page, true)
        add(LayerFactory.artwork("art-${newId()}", painter, depth, seed = (clock() % 1000).toInt()), "Add artwork")
    }

    /** Adds a picture the user picked; it is copied into Aura's storage first. */
    fun addImage(uri: Uri, background: Boolean) {
        scope.launch {
            val stored = host.importImage(uri) ?: run { _messages.tryEmit(StudioMessage.ImageFailed); return@launch }
            val page = currentPage()
            val frame = if (background) Frame.FullPage else freeSpot(page, NewElement.Image.width, NewElement.Image.height)
            val depth = if (background) (page.layers.minOfOrNull { it.depth } ?: -100f).coerceAtMost(-95f) - 1f else topDepth(page, false)
            add(LayerFactory.image("img-${newId()}", stored, frame, depth), "Add picture")
        }
    }

    /** Replaces the picture of an image layer. */
    fun replaceImage(id: String, uri: Uri) {
        scope.launch {
            val stored = host.importImage(uri) ?: run { _messages.tryEmit(StudioMessage.ImageFailed); return@launch }
            updateLayer(id, "Replace picture") { l ->
                val c = l.content as? com.aura.core.model.scene.LayerContent.Image ?: return@updateLayer l
                l.copy(content = c.copy(uri = stored))
            }
        }
    }

    fun addApp(packageName: String, activity: String?, label: String) {
        val page = currentPage()
        val frame = freeSpot(page, 0.2f, 0.2f)
        add(LayerFactory.app("app-${newId()}", packageName, activity, label, frame, topDepth(page, false)), "Add $label")
    }

    // -- Templates --------------------------------------------------------------------------------

    /** Inserts an element template at a free spot, or adds a page template as a new page. */
    fun insertTemplate(template: StudioTemplate) {
        if (template.kind == TemplateKind.Page) { addPage(template); return }
        val page = currentPage()
        val (w, h) = template.size
        val spot = freeSpot(page, w, h)
        val (next, ids) = Templates.insert(page, template, spot.x, spot.y, newId)
        editPage("Insert ${template.name}") { next }
        _selection.value = ids
    }

    fun saveSelectionAsTemplate(name: String) {
        val template = Templates.fromSelection(currentPage(), _selection.value, "user-${newId()}", name, heights(), clock()) ?: return
        saveTemplate(template)
    }

    fun savePageAsTemplate(name: String) = saveTemplate(Templates.fromPage(currentPage(), "user-${newId()}", name, clock()))

    private fun saveTemplate(template: StudioTemplate) {
        scope.launch {
            val ok = runCatching { storage.saveTemplate(template) }.getOrDefault(false)
            _messages.emit(if (ok) StudioMessage.TemplateSaved(template.name) else StudioMessage.TemplateFailed)
        }
    }

    fun deleteTemplate(id: String) { scope.launch { storage.deleteTemplate(id) } }

    // -- Theme library ----------------------------------------------------------------------------

    fun previewTheme(id: String?) {
        _preview.value = id?.let { themes.find(it)?.theme }
    }

    /** Replaces the design with a library theme (optionally keeping the current pages and widgets). */
    fun applyTheme(id: String, keepLayout: Boolean) {
        val entry = themes.find(id) ?: return
        val before = _draft.value
        scope.launch { storage.checkpoint(before, CheckpointReason.BeforeApply) }
        _preview.value = null
        if (editTheme("Apply ${entry.theme.name}") { ThemeSwitch.apply(it, entry.theme.copy(builtIn = false), keepLayout) }) {
            if (_draft.value.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(_draft.value)
            fixSelection()
            _messages.tryEmit(StudioMessage.Applied(entry.theme.name))
        }
    }

    /** Saves the design into the library: over its own entry, or as a new theme called [asName]. */
    fun saveToLibrary(asName: String? = null) {
        commitNow()
        val snapshot = _draft.value
        scope.launch {
            val stored = runCatching { if (asName != null) themes.saveCopy(snapshot, asName) else themes.save(snapshot) }.getOrNull()
            if (stored == null) { _messages.emit(StudioMessage.SaveFailed); return@launch }
            // From now on the design is that library theme: saving again updates the same entry.
            val oldId = snapshot.id
            val adopt: (ThemeSpec) -> ThemeSpec = { t ->
                if (t.id != oldId) t else t.copy(id = stored.id, name = stored.name, baseId = stored.baseId, builtIn = false, revision = stored.revision)
            }
            history.rewrite(adopt)
            _draft.value = adopt(_draft.value)
            _sessionStart.value = adopt(_sessionStart.value)
            scheduleCommit()
            _messages.emit(StudioMessage.Saved(stored.name))
        }
    }

    fun renameDesign(name: String) {
        val clean = name.trim().take(80)
        if (clean.isNotEmpty()) editTheme("Rename theme", "rename-theme") { it.copy(name = clean) }
    }

    fun duplicateTheme(id: String) { scope.launch { themes.duplicate(id) } }

    fun renameTheme(id: String, name: String) {
        scope.launch {
            if (themes.rename(id, name) && _draft.value.id == id) renameDesign(name)
        }
    }

    fun deleteTheme(id: String) {
        val name = themes.find(id)?.theme?.name ?: return
        scope.launch { if (themes.delete(id)) _messages.emit(StudioMessage.ThemeDeleted(name)) }
    }

    /** Writes a theme (the design itself when [id] is null) to a document the user picked. */
    fun exportTheme(uri: Uri, id: String? = null) {
        val theme = id?.let { themes.find(it)?.theme } ?: _draft.value
        scope.launch {
            val ok = runCatching { host.writeText(uri, themes.export(theme)) }.getOrDefault(false)
            _messages.emit(if (ok) StudioMessage.Exported(theme.name) else StudioMessage.ExportFailed)
        }
    }

    /** Reads a theme document into the library (validated and sanitized), applying it if asked. */
    fun importTheme(uri: Uri, apply: Boolean) {
        scope.launch {
            val text = runCatching { host.readText(uri) }.getOrNull()
            val imported = text?.let { themes.import(it).getOrNull() }
            if (imported == null) { _messages.emit(StudioMessage.ImportFailed); return@launch }
            _messages.emit(StudioMessage.Imported(imported.theme.name, imported.report.removedLayers + imported.report.changedValues))
            if (apply) applyTheme(imported.theme.id, keepLayout = false)
        }
    }

    /** True when the design differs from its saved library entry (or from the built-in it is). */
    fun isModified(theme: ThemeSpec = _draft.value): Boolean {
        val saved = themes.find(theme.id)?.theme ?: return true
        return saved.copy(builtIn = false, revision = 0) != theme.copy(builtIn = false, revision = 0)
    }

    /** The built-in design this theme came from, if any. */
    fun original(): ThemeSpec? = themes.original(_draft.value)

    /** Puts back the built-in design the theme started from, keeping its name. */
    fun restoreOriginal() {
        val original = themes.original(_draft.value) ?: return
        val before = _draft.value
        scope.launch { storage.checkpoint(before, CheckpointReason.BeforeRestore) }
        editTheme("Restore ${original.name}") { cur -> original.copy(id = cur.id, name = cur.name, baseId = cur.baseId, builtIn = false, revision = cur.revision) }
        if (_draft.value.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(_draft.value)
        fixSelection()
    }

    // -- Recovery ---------------------------------------------------------------------------------

    suspend fun loadCheckpoint(checkpoint: Checkpoint): ThemeSpec? = storage.load(checkpoint)

    fun restoreCheckpoint(checkpoint: Checkpoint) {
        scope.launch {
            val theme = storage.load(checkpoint)
            if (theme == null) { _messages.emit(StudioMessage.RestoreFailed); return@launch }
            storage.checkpoint(_draft.value, CheckpointReason.BeforeRestore)
            editTheme("Restore checkpoint") { cur -> theme.copy(id = cur.id, name = cur.name, baseId = cur.baseId, builtIn = false) }
            if (_draft.value.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(_draft.value)
            fixSelection()
            _messages.emit(StudioMessage.Restored)
        }
    }

    fun saveCheckpoint() {
        val theme = _draft.value
        scope.launch {
            storage.checkpoint(theme, CheckpointReason.Manual)
            _messages.emit(StudioMessage.CheckpointSaved)
        }
    }

    fun deleteCheckpoint(checkpoint: Checkpoint) { scope.launch { storage.delete(checkpoint) } }

    /** Puts back the design as it was when this Studio session began. */
    fun revertToSessionStart() {
        val start = _sessionStart.value
        if (editTheme("Revert to session start") { start }) {
            if (start.scene.pages.none { it.id == _pageId.value }) _pageId.value = homePageId(start)
            fixSelection()
        }
    }

    // -- Helpers ----------------------------------------------------------------------------------

    private fun pxRect(layer: LayerSpec, page: PageSpec, m: CanvasMetrics): PxRect =
        SceneGeometry.rect(layer, m.size, m.rtl, m.safeTop, m.safeBottom, page.designHeight)

    private fun PxRect.unitRect(w: Float) = Rect(left / w, top / w, right / w, bottom / w)

    private fun PxRect.unionWith(o: PxRect) = PxRect(minOf(left, o.left), minOf(top, o.top), maxOf(right, o.right), maxOf(bottom, o.bottom))

    private fun Rect.intersects(o: Rect) = left < o.right && o.left < right && top < o.bottom && o.top < bottom

    companion object {
        private const val PRUNE_EVERY_MS = 6 * 60 * 60_000L

        fun homePageId(theme: ThemeSpec): String =
            theme.scene.pages[theme.scene.homePage.coerceIn(0, theme.scene.pages.lastIndex)].id

        fun pageOf(theme: ThemeSpec, id: String): PageSpec =
            theme.scene.pages.firstOrNull { it.id == id } ?: theme.scene.pages[theme.scene.homePage.coerceIn(0, theme.scene.pages.lastIndex)]

        /** A new page starts with the background layers of the page it is added after. */
        private fun backgroundOf(page: PageSpec): List<LayerSpec> =
            page.layers.filter { it.frame.coversPage && (it.kind == LayerKind.Background || it.kind == LayerKind.Artwork) }
                .map { it.copy(id = it.id + "-" + UUID.randomUUID().toString().take(4)) }
    }
}
