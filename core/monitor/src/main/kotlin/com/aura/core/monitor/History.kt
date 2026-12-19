package com.aura.core.monitor

import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream

/** Well-known metric ids; per-core and per-zone metrics append an index or name. */
object Metrics {
    const val CPU_TOTAL = "cpu.total"
    fun cpuCore(i: Int) = "cpu.core.$i"
    fun cpuFreq(i: Int) = "cpu.freq.$i"
    const val GPU_LOAD = "gpu.load"
    const val GPU_FREQ = "gpu.freq"
    const val MEM_USED_PERCENT = "mem.used"
    const val SWAP_USED_PERCENT = "swap.used"
    const val STORAGE_READ = "storage.read"
    const val STORAGE_WRITE = "storage.write"
    const val NET_RX = "net.rx"
    const val NET_TX = "net.tx"
    const val BATTERY_LEVEL = "battery.level"
    const val BATTERY_TEMP = "battery.temp"
    const val BATTERY_CURRENT = "battery.current"
    const val BATTERY_POWER = "battery.power"
    const val THERMAL_HEADROOM = "thermal.headroom"
    fun thermalZone(type: String) = "thermal.zone.$type"
}

data class Sample(val timeMs: Long, val value: Float)

/** Aggregate of the samples that fell into one bucket; empty buckets are reported as gaps. */
data class Bucket(val startMs: Long, val endMs: Long, val min: Float, val max: Float, val avg: Float, val count: Int)

data class SeriesStats(val min: Float, val max: Float, val avg: Float, val last: Float, val count: Int)

private const val INITIAL = 64

/**
 * Bounded ring buffer of aggregated points (a raw sample is an aggregate of one). Storage grows
 * with the data up to [capacity], so a long retention costs memory only once it is used.
 */
class Series(capacity: Int) {
    init { require(capacity > 0) }
    var capacity: Int = capacity
        private set
    private var times = LongArray(minOf(capacity, INITIAL))
    private var mins = FloatArray(times.size)
    private var maxs = FloatArray(times.size)
    private var avgs = FloatArray(times.size)
    private var counts = IntArray(times.size)
    private var head = 0
    var size = 0
        private set

    private fun index(i: Int) = (head + i) % times.size
    fun timeAt(i: Int) = times[index(i)]
    fun valueAt(i: Int) = avgs[index(i)]
    fun minAt(i: Int) = mins[index(i)]
    fun maxAt(i: Int) = maxs[index(i)]
    fun countAt(i: Int) = counts[index(i)]

    val last: Sample? get() = if (size == 0) null else Sample(timeAt(size - 1), valueAt(size - 1))

    /** Appends a point; out-of-order or non-finite values are ignored. */
    fun add(timeMs: Long, value: Float) = addAggregate(timeMs, value, value, value, 1)

    fun addAggregate(timeMs: Long, min: Float, max: Float, avg: Float, count: Int): Boolean {
        if (!avg.isFinite() || !min.isFinite() || !max.isFinite() || count <= 0) return false
        if (size > 0 && timeMs < timeAt(size - 1)) return false
        if (size == times.size && times.size < capacity) reallocate(minOf(capacity, times.size * 2), keepNewest = size)
        val slot = if (size < times.size) index(size).also { size++ } else head.also { head = (head + 1) % times.size }
        times[slot] = timeMs; mins[slot] = min; maxs[slot] = max; avgs[slot] = avg; counts[slot] = count
        return true
    }

    /** Changes how many points are kept; shrinking drops the oldest. */
    fun setCapacity(newCapacity: Int) {
        require(newCapacity > 0)
        if (newCapacity == capacity) return
        capacity = newCapacity
        val keep = minOf(size, newCapacity)
        reallocate(maxOf(minOf(newCapacity, INITIAL), keep), keep)
    }

    /** Drops every point older than [timeMs]. */
    fun dropBefore(timeMs: Long) {
        val k = lowerBound(timeMs)
        if (k == 0) return
        head = (head + k) % times.size
        size -= k
        if (size == 0) head = 0
    }

    /** Moves the newest [keepNewest] points, oldest first, into arrays of [length] slots. */
    private fun reallocate(length: Int, keepNewest: Int) {
        val t = LongArray(length); val mn = FloatArray(length); val mx = FloatArray(length); val av = FloatArray(length); val c = IntArray(length)
        val skip = size - keepNewest
        for (j in 0 until keepNewest) {
            val i = index(skip + j)
            t[j] = times[i]; mn[j] = mins[i]; mx[j] = maxs[i]; av[j] = avgs[i]; c[j] = counts[i]
        }
        times = t; mins = mn; maxs = mx; avgs = av; counts = c
        head = 0
        size = keepNewest
    }

    fun clear() { head = 0; size = 0 }

    /** First index whose time is ≥ [timeMs] (binary search over the ordered ring). */
    private fun lowerBound(timeMs: Long): Int {
        var lo = 0
        var hi = size
        while (lo < hi) {
            val mid = (lo + hi) ushr 1
            if (timeAt(mid) < timeMs) lo = mid + 1 else hi = mid
        }
        return lo
    }

    fun samples(fromMs: Long = Long.MIN_VALUE, toMs: Long = Long.MAX_VALUE): List<Sample> {
        val out = ArrayList<Sample>()
        var i = lowerBound(fromMs)
        while (i < size && timeAt(i) <= toMs) { out += Sample(timeAt(i), valueAt(i)); i++ }
        return out
    }

    fun stats(fromMs: Long = Long.MIN_VALUE, toMs: Long = Long.MAX_VALUE): SeriesStats? {
        var i = lowerBound(fromMs)
        var min = Float.POSITIVE_INFINITY
        var max = Float.NEGATIVE_INFINITY
        var sum = 0.0
        var n = 0L
        var last = 0f
        var points = 0
        while (i < size && timeAt(i) <= toMs) {
            min = minOf(min, minAt(i)); max = maxOf(max, maxAt(i))
            sum += valueAt(i).toDouble() * countAt(i); n += countAt(i)
            last = valueAt(i); points++; i++
        }
        if (points == 0) return null
        return SeriesStats(min, max, (sum / n).toFloat(), last, n.toInt())
    }

    /** Splits [fromMs, toMs) into [buckets] equal slots for drawing; slots without data are null. */
    fun downsample(fromMs: Long, toMs: Long, buckets: Int): List<Bucket?> {
        require(buckets > 0 && toMs > fromMs)
        val width = (toMs - fromMs).toDouble() / buckets
        val mn = FloatArray(buckets) { Float.POSITIVE_INFINITY }
        val mx = FloatArray(buckets) { Float.NEGATIVE_INFINITY }
        val sum = DoubleArray(buckets)
        val cnt = IntArray(buckets)
        var i = lowerBound(fromMs)
        while (i < size && timeAt(i) < toMs) {
            val b = ((timeAt(i) - fromMs) / width).toInt().coerceIn(0, buckets - 1)
            mn[b] = minOf(mn[b], minAt(i)); mx[b] = maxOf(mx[b], maxAt(i))
            sum[b] += valueAt(i).toDouble() * countAt(i); cnt[b] += countAt(i)
            i++
        }
        return List(buckets) { b ->
            if (cnt[b] == 0) null
            else Bucket((fromMs + b * width).toLong(), (fromMs + (b + 1) * width).toLong(), mn[b], mx[b], (sum[b] / cnt[b]).toFloat(), cnt[b])
        }
    }
}

/**
 * Two-tier history: recent raw samples for live graphs and per-minute aggregates for the long-term
 * view. Only the minute tier is persisted. Samples are added only while monitoring runs, so the
 * history contains gaps rather than invented values.
 */
class MetricStore(
    val liveCapacity: Int = 900,
    retentionHours: Int = 24,
    private val minuteMs: Long = 60_000,
) {
    /** Minute aggregates kept per metric; [setRetention] changes it. */
    var minuteCapacity = capacityFor(retentionHours)
        private set

    private fun capacityFor(hours: Int) = (hours.coerceIn(1, MAX_RETENTION_HOURS) * 3_600_000L / minuteMs).toInt()

    private class Track(live: Int, minutes: Int) {
        val live = Series(live)
        val minutes = Series(minutes)
        var bucketStart = Long.MIN_VALUE
        var min = 0f
        var max = 0f
        var sum = 0.0
        var count = 0
    }

    private val tracks = LinkedHashMap<String, Track>()
    private val lock = Any()

    val metricIds: Set<String> get() = synchronized(lock) { tracks.keys.toSet() }

    private fun track(id: String) = tracks.getOrPut(id) { Track(liveCapacity, minuteCapacity) }

    fun record(id: String, timeMs: Long, value: Float?) {
        if (value == null || !value.isFinite()) return
        synchronized(lock) {
            val t = track(id)
            if (!t.live.add(timeMs, value)) return
            val start = timeMs - Math.floorMod(timeMs, minuteMs)
            if (start != t.bucketStart) {
                flush(t)
                t.bucketStart = start; t.min = value; t.max = value; t.sum = 0.0; t.count = 0
            }
            t.min = minOf(t.min, value); t.max = maxOf(t.max, value); t.sum += value; t.count++
        }
    }

    private fun flush(t: Track) {
        if (t.count > 0) t.minutes.addAggregate(t.bucketStart, t.min, t.max, (t.sum / t.count).toFloat(), t.count)
        t.count = 0
    }

    /** Closes the current minute of every metric (call before persisting or when sampling stops). */
    fun flushAll() = synchronized(lock) { tracks.values.forEach { flush(it) } }

    fun live(id: String, fromMs: Long = Long.MIN_VALUE): List<Sample> = synchronized(lock) { tracks[id]?.live?.samples(fromMs) ?: emptyList() }

    fun latest(id: String): Sample? = synchronized(lock) { tracks[id]?.live?.last }

    /** Minute aggregates for long ranges, downsampled to [buckets] (includes the open minute). */
    fun history(id: String, fromMs: Long, toMs: Long, buckets: Int): List<Bucket?> = synchronized(lock) {
        val t = tracks[id] ?: return List(buckets) { null }
        val out = t.minutes.downsample(fromMs, toMs, buckets)
        if (t.count == 0 || t.bucketStart < fromMs || t.bucketStart >= toMs) return out
        // The minute still being filled joins its slot.
        val width = (toMs - fromMs).toDouble() / buckets
        val b = ((t.bucketStart - fromMs) / width).toInt().coerceIn(0, buckets - 1)
        val avg = (t.sum / t.count).toFloat()
        val e = out[b]
        val merged = if (e == null) {
            Bucket((fromMs + b * width).toLong(), (fromMs + (b + 1) * width).toLong(), t.min, t.max, avg, t.count)
        } else {
            val n = e.count + t.count
            e.copy(min = minOf(e.min, t.min), max = maxOf(e.max, t.max), avg = ((e.avg.toDouble() * e.count + t.sum) / n).toFloat(), count = n)
        }
        out.toMutableList().also { it[b] = merged }
    }

    fun stats(id: String, fromMs: Long, toMs: Long): SeriesStats? = synchronized(lock) {
        val t = tracks[id] ?: return null
        val live = t.live
        // Use the raw tier when it covers the range, otherwise the minute tier.
        if (live.size > 0 && live.timeAt(0) <= fromMs) live.stats(fromMs, toMs) else t.minutes.stats(fromMs, toMs) ?: live.stats(fromMs, toMs)
    }

    fun clear() = synchronized(lock) { tracks.clear() }

    /** Keeps [hours] of minute aggregates from now on; shortening drops the oldest at once. */
    fun setRetention(hours: Int) = synchronized(lock) {
        val capacity = capacityFor(hours)
        if (capacity == minuteCapacity) return@synchronized
        minuteCapacity = capacity
        tracks.values.forEach { it.minutes.setCapacity(capacity) }
    }

    /** Drops minute aggregates older than [timeMs], so nothing outlives the chosen retention. */
    fun prune(timeMs: Long) = synchronized(lock) { tracks.values.forEach { it.minutes.dropBefore(timeMs) } }

    /** Versioned binary format: "AURM", version, then per metric its minute aggregates. */
    fun write(out: OutputStream) = synchronized(lock) {
        tracks.values.forEach { flush(it) }
        val d = DataOutputStream(out)
        d.writeInt(MAGIC)
        d.writeShort(VERSION)
        d.writeLong(minuteMs)
        d.writeInt(tracks.size)
        for ((id, t) in tracks) {
            d.writeUTF(id)
            d.writeInt(t.minutes.size)
            for (i in 0 until t.minutes.size) {
                d.writeLong(t.minutes.timeAt(i)); d.writeFloat(t.minutes.minAt(i)); d.writeFloat(t.minutes.maxAt(i))
                d.writeFloat(t.minutes.valueAt(i)); d.writeInt(t.minutes.countAt(i))
            }
        }
        d.flush()
    }

    /** Restores persisted aggregates, dropping points older than [keepAfterMs]. */
    fun read(input: InputStream, keepAfterMs: Long = Long.MIN_VALUE) = synchronized(lock) {
        val d = DataInputStream(input)
        if (d.readInt() != MAGIC) throw IOException("not a metric history file")
        val version = d.readShort().toInt()
        if (version > VERSION) throw IOException("history version $version is newer than supported $VERSION")
        val storedMinute = d.readLong()
        val metrics = d.readInt()
        if (metrics !in 0..100_000) throw IOException("corrupt history")
        repeat(metrics) {
            val id = d.readUTF()
            val n = d.readInt()
            if (n !in 0..10_000_000) throw IOException("corrupt history")
            val t = track(id)
            repeat(n) {
                val time = d.readLong(); val mn = d.readFloat(); val mx = d.readFloat(); val avg = d.readFloat(); val c = d.readInt()
                if (time >= keepAfterMs && storedMinute == minuteMs) t.minutes.addAggregate(time, mn, mx, avg, c)
            }
        }
    }

    companion object {
        /** The longest history a store keeps (two weeks of minutes). */
        const val MAX_RETENTION_HOURS = 24 * 14
        private const val MAGIC = 0x4155524D // "AURM"
        private const val VERSION = 1
    }
}
