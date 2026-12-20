package com.aura.core.model.edit

/**
 * Snapshot-based undo/redo stack for immutable state. Consecutive edits sharing a coalesce key within
 * [coalesceWindowMs] (for example every frame of a drag) collapse into one undo step.
 */
class EditHistory<T>(
    initial: T,
    private val limit: Int = 200,
    private val coalesceWindowMs: Long = 700,
) {
    data class Entry<T>(val state: T, val label: String, val coalesceKey: String?, val timeMs: Long)

    private val undoStack = ArrayDeque<Entry<T>>()
    private val redoStack = ArrayDeque<Entry<T>>()
    private var head: Entry<T> = Entry(initial, "initial", null, 0L)

    val current: T get() = head.state
    val canUndo: Boolean get() = undoStack.isNotEmpty()
    val canRedo: Boolean get() = redoStack.isNotEmpty()
    val undoLabel: String? get() = if (canUndo) head.label else null
    val redoLabel: String? get() = redoStack.lastOrNull()?.label
    val size: Int get() = undoStack.size

    /** Records [state]. Returns false if it equals the current state (nothing recorded). */
    fun push(state: T, label: String, coalesceKey: String? = null, nowMs: Long = System.currentTimeMillis()): Boolean {
        if (state == head.state) return false
        val coalesce = coalesceKey != null && coalesceKey == head.coalesceKey && nowMs - head.timeMs <= coalesceWindowMs && undoStack.isNotEmpty()
        if (!coalesce) {
            undoStack.addLast(head)
            while (undoStack.size > limit) undoStack.removeFirst()
        }
        head = Entry(state, label, coalesceKey, nowMs)
        redoStack.clear()
        return true
    }

    fun undo(): T? {
        val previous = undoStack.removeLastOrNull() ?: return null
        redoStack.addLast(head.copy(coalesceKey = null))
        head = previous.copy(coalesceKey = null)
        return head.state
    }

    fun redo(): T? {
        val next = redoStack.removeLastOrNull() ?: return null
        undoStack.addLast(head)
        head = next
        return head.state
    }

    /** Ends coalescing so the next edit starts a new undo step (call at the end of a gesture). */
    fun seal() {
        head = head.copy(coalesceKey = null)
    }

    /**
     * Rewrites every recorded state, current and past, without adding a step. Used when something
     * outside the edited content changes for good, such as the identity a design is saved under.
     */
    fun rewrite(transform: (T) -> T) {
        head = head.copy(state = transform(head.state))
        for (i in undoStack.indices) undoStack[i] = undoStack[i].let { it.copy(state = transform(it.state)) }
        for (i in redoStack.indices) redoStack[i] = redoStack[i].let { it.copy(state = transform(it.state)) }
    }

    fun reset(state: T) {
        undoStack.clear(); redoStack.clear()
        head = Entry(state, "reset", null, 0L)
    }
}
