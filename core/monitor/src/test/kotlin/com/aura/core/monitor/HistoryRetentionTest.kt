package com.aura.core.monitor

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class HistoryRetentionTest {
    private fun Series.times() = List(size) { timeAt(it) }

    @Test fun seriesGrowsWithItsDataAndWrapsOnlyAtCapacity() {
        val s = Series(200)
        repeat(150) { s.add(it * 10L, it.toFloat()) }
        assertEquals(150, s.size)
        assertEquals((0 until 150).map { it * 10L }, s.times())
        repeat(100) { s.add((150 + it) * 10L, (150 + it).toFloat()) }
        assertEquals(200, s.size, "full at capacity")
        assertEquals((50 until 250).map { it * 10L }, s.times(), "the oldest 50 were replaced, order kept")
        assertEquals(249f, s.last!!.value)
    }

    @Test fun shrinkingKeepsTheNewestAndGrowingKeepsEverything() {
        val s = Series(100)
        repeat(130) { s.add(it.toLong(), it.toFloat()) } // wrapped: holds 30..129
        s.setCapacity(40)
        assertEquals((90L until 130L).toList(), s.times())
        s.add(130, 130f)
        assertEquals((91L..130L).toList(), s.times(), "still a ring of the new capacity")
        s.setCapacity(500)
        repeat(100) { s.add(131L + it, 0f) }
        assertEquals(140, s.size, "nothing dropped after growing")
        assertEquals(91L, s.timeAt(0))
    }

    @Test fun droppingByAgeAdvancesTheRing() {
        val s = Series(10)
        repeat(15) { s.add(it * 100L, it.toFloat()) } // 500..1400
        s.dropBefore(1_000)
        assertEquals(listOf(1_000L, 1_100L, 1_200L, 1_300L, 1_400L), s.times())
        s.add(1_500, 15f)
        assertEquals(6, s.size)
        s.dropBefore(10_000)
        assertEquals(0, s.size)
        assertNull(s.last)
        s.add(20_000, 1f)
        assertEquals(listOf(20_000L), s.times())
    }

    @Test fun storeRetentionChangesAtRuntimeAndPruneHonoursIt() {
        val minute = 60_000L
        val store = MetricStore(liveCapacity = 10, retentionHours = 1)
        assertEquals(60, store.minuteCapacity)
        // Three hours of one sample per minute.
        repeat(180) { store.record("m", it * minute, it.toFloat()) }
        store.flushAll()
        assertEquals(60, store.history("m", 0, 180 * minute, 180).count { it != null }, "one hour kept")
        store.setRetention(3)
        assertEquals(180, store.minuteCapacity)
        repeat(120) { store.record("m", (180 + it) * minute, 0f) }
        store.flushAll()
        assertEquals(180, store.history("m", 0, 300 * minute, 300).count { it != null }, "three hours kept after the change")
        store.prune(250 * minute)
        assertEquals(50, store.history("m", 0, 300 * minute, 300).count { it != null })
    }

    @Test fun historyIncludesTheMinuteStillBeingFilled() {
        val store = MetricStore(liveCapacity = 100, retentionHours = 1)
        store.record("m", 0, 10f)
        store.record("m", 61_000, 20f) // closes minute 0, opens minute 1
        store.record("m", 62_000, 40f)
        val b = store.history("m", 0, 120_000, 2)
        assertEquals(10f, b[0]!!.avg)
        assertEquals(30f, b[1]!!.avg)
        assertEquals(2, b[1]!!.count)
        val one = store.history("m", 0, 120_000, 1).single()!!
        assertEquals(3, one.count)
        assertEquals(10f, one.min)
        assertEquals(40f, one.max)
        assertEquals(70f / 3, one.avg, 0.001f)
    }
}
