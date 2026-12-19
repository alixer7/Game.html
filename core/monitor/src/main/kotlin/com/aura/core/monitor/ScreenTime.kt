package com.aura.core.monitor

/**
 * Screen time and opens per app, folded from Android usage events the way Digital Wellbeing counts
 * them: an app is in front from ACTIVITY_RESUMED until it pauses or stops, the screen turns off or
 * the phone shuts down. Intervals that cross midnight are split between the days.
 */
object ScreenTime {
    // android.app.usage.UsageEvents.Event constants (stable since API 29).
    const val RESUMED = 1
    const val PAUSED = 2
    const val SCREEN_NON_INTERACTIVE = 16
    const val KEYGUARD_SHOWN = 17
    const val STOPPED = 23
    const val DEVICE_SHUTDOWN = 26

    data class Event(val packageName: String, val type: Int, val timeMs: Long)

    data class Result(
        /** One map per day of [dayStarts]: package → foreground milliseconds. */
        val perDay: List<Map<String, Long>>,
        /** Package → times it came to the front from another app (opens). */
        val opens: Map<String, Int>,
        /** Package → newest time it was in front. */
        val lastUsed: Map<String, Long>,
    ) {
        fun total(packageName: String, days: IntRange = perDay.indices): Long =
            days.sumOf { perDay.getOrNull(it)?.get(packageName) ?: 0L }

        fun dayTotals(): List<Long> = perDay.map { it.values.sum() }
    }

    /**
     * [events] oldest first, all at or after `dayStarts[0]`; [dayStarts] ascending local midnights;
     * time after [endMs] is never counted.
     */
    fun fold(events: Sequence<Event>, dayStarts: LongArray, endMs: Long, ignore: Set<String> = emptySet()): Result {
        require(dayStarts.isNotEmpty())
        val perDay = List(dayStarts.size) { HashMap<String, Long>() }
        val opens = HashMap<String, Int>()
        val last = HashMap<String, Long>()
        val open = HashMap<String, Long>()
        val seen = HashSet<String>()
        var front: String? = null

        fun add(pkg: String, from: Long, to: Long) {
            val end = minOf(to, endMs)
            if (end <= from) return
            for (i in dayStarts.indices) {
                val ds = dayStarts[i]
                val de = if (i + 1 < dayStarts.size) dayStarts[i + 1] else endMs
                val a = maxOf(from, ds)
                val b = minOf(end, de)
                if (b > a) perDay[i].merge(pkg, b - a, Long::plus)
            }
            last.merge(pkg, end, ::maxOf)
        }

        fun closeAll(t: Long) {
            for ((pkg, start) in open) add(pkg, start, t)
            open.clear()
            front = null
        }

        for (e in events) {
            if (e.timeMs > endMs) break
            when (e.type) {
                RESUMED -> {
                    // Another app's activity came to the front: whatever was open has left it.
                    for ((pkg, start) in open.entries.toList()) if (pkg != e.packageName) { add(pkg, start, e.timeMs); open.remove(pkg) }
                    // Ignored apps (Aura itself) take the front without being counted.
                    if (e.packageName in ignore) { front = e.packageName; continue }
                    seen += e.packageName
                    if (e.packageName !in open) open[e.packageName] = e.timeMs
                    if (front != e.packageName) opens.merge(e.packageName, 1, Int::plus)
                    front = e.packageName
                }
                PAUSED, STOPPED -> {
                    if (e.packageName in ignore) continue
                    val start = open.remove(e.packageName)
                    when {
                        start != null -> add(e.packageName, start, e.timeMs)
                        // First event of the range: it was already in front when the range began.
                        e.packageName !in seen -> add(e.packageName, dayStarts[0], e.timeMs)
                    }
                    seen += e.packageName
                }
                SCREEN_NON_INTERACTIVE, KEYGUARD_SHOWN, DEVICE_SHUTDOWN -> closeAll(e.timeMs)
            }
        }
        closeAll(endMs)
        return Result(perDay, opens, last)
    }
}
