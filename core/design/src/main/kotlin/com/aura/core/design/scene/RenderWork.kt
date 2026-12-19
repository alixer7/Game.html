package com.aura.core.design.scene

import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import java.util.concurrent.atomic.AtomicInteger

/**
 * Counts paintings running off the main thread (procedural artwork and frosted backdrops). Used by
 * diagnostics and by tests, which wait for it to reach zero before capturing or ending.
 */
object RenderWork {
    private val active = AtomicInteger()

    /**
     * Where off-thread paintings run: one at a time, so a page full of artwork never holds several
     * full-size intermediate bitmaps at once or competes with the UI for every core.
     */
    val dispatcher: CoroutineDispatcher = Dispatchers.Default.limitedParallelism(1)

    /** Paintings in progress right now. */
    val pending: Int get() = active.get()

    inline fun <T> track(block: () -> T): T {
        begin()
        try {
            return block()
        } finally {
            end()
        }
    }

    @PublishedApi internal fun begin() { active.incrementAndGet() }

    @PublishedApi internal fun end() { active.decrementAndGet() }
}
