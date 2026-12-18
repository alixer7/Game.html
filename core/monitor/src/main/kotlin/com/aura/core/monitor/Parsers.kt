package com.aura.core.monitor

import kotlin.math.abs

/**
 * Parsers for kernel and shell outputs used by the Task Manager. Android restricts many of these
 * files for ordinary apps (e.g. /proc/stat since Android 8); the same text is obtained through
 * Shizuku/ADB or root when the user enables them. Parsers never invent values: unreadable or
 * malformed input yields null/empty results.
 */

/** Cumulative CPU time counters (jiffies) for one line of /proc/stat. */
data class CpuTimes(val user: Long, val nice: Long, val system: Long, val idle: Long, val iowait: Long, val irq: Long, val softirq: Long, val steal: Long) {
    val idleAll: Long get() = idle + iowait
    val total: Long get() = user + nice + system + idle + iowait + irq + softirq + steal
}

data class ProcStat(val total: CpuTimes, val cores: Map<Int, CpuTimes>)

object ProcStatParser {
    fun parse(text: String): ProcStat? {
        var total: CpuTimes? = null
        val cores = HashMap<Int, CpuTimes>()
        for (line in text.lineSequence()) {
            if (!line.startsWith("cpu")) continue
            val parts = line.trim().split(Regex("\\s+"))
            val v = parts.drop(1).mapNotNull { it.toLongOrNull() }
            if (v.size < 4) continue
            fun f(i: Int) = v.getOrElse(i) { 0L }
            val times = CpuTimes(f(0), f(1), f(2), f(3), f(4), f(5), f(6), f(7))
            val label = parts[0]
            if (label == "cpu") total = times else label.removePrefix("cpu").toIntOrNull()?.let { cores[it] = times }
        }
        return total?.let { ProcStat(it, cores) }
    }

    /** Busy percentage between two samples; null when the counters did not advance. */
    fun usage(prev: CpuTimes, now: CpuTimes): Float? {
        val dt = now.total - prev.total
        val di = now.idleAll - prev.idleAll
        if (dt <= 0 || di < 0) return null
        return ((dt - di).toFloat() * 100f / dt).coerceIn(0f, 100f)
    }

    fun coreUsage(prev: ProcStat, now: ProcStat): Map<Int, Float> =
        now.cores.mapNotNull { (i, t) -> prev.cores[i]?.let { p -> usage(p, t)?.let { i to it } } }.toMap()
}

/** Values read from /sys/devices/system/cpu/cpuN/cpufreq/ (kHz). */
data class CoreFrequency(val core: Int, val curKhz: Long?, val minKhz: Long?, val maxKhz: Long?, val online: Boolean)

object SysfsParser {
    fun long(text: String?): Long? = text?.trim()?.takeWhile { it.isDigit() || it == '-' }?.toLongOrNull()

    /** "0-3,5,7-8" → {0,1,2,3,5,7,8} (format of /sys/devices/system/cpu/online). */
    fun cpuList(text: String?): Set<Int> {
        val out = sortedSetOf<Int>()
        text?.trim()?.split(',')?.forEach { part ->
            val r = part.trim().split('-')
            val a = r[0].toIntOrNull() ?: return@forEach
            val b = r.getOrNull(1)?.toIntOrNull() ?: a
            for (i in a..b) out += i
        }
        return out
    }

    /** Percentage from files like "23 %", "23%", "23". */
    fun percent(text: String?): Float? = text?.trim()?.removeSuffix("%")?.trim()?.toFloatOrNull()?.takeIf { it in 0f..100f }

    /** Adreno /sys/class/kgsl/kgsl-3d0/gpubusy: "busy total" counters for the last window. */
    fun kgslBusy(text: String?): Float? {
        val v = text?.trim()?.split(Regex("\\s+"))?.mapNotNull { it.toLongOrNull() } ?: return null
        if (v.size < 2 || v[1] <= 0) return null
        return (v[0].toFloat() * 100f / v[1]).coerceIn(0f, 100f)
    }

    /**
     * GPU clock as MHz from files in Hz (kgsl), kHz or MHz (Samsung). Mobile GPUs run at roughly
     * 100–2000 MHz, so the magnitude identifies the unit unambiguously.
     */
    fun mhz(text: String?): Float? {
        val v = long(text) ?: return null
        return when {
            v <= 0 -> null
            v >= 10_000_000 -> v / 1_000_000f // Hz
            v >= 10_000 -> v / 1_000f // kHz
            else -> v.toFloat()
        }
    }
}

data class ThermalZone(val type: String, val celsius: Float)

object ThermalParser {
    /** Kernel zones report m°C, d°C or °C depending on the driver; implausible values are dropped. */
    fun normalize(raw: Long): Float? {
        val c = when {
            abs(raw) >= 1000 -> raw / 1000f
            abs(raw) > 150 -> raw / 10f
            else -> raw.toFloat()
        }
        return c.takeIf { it > -40f && it < 150f }
    }

    fun zones(entries: List<Pair<String?, String?>>): List<ThermalZone> = entries.mapNotNull { (type, temp) ->
        val t = SysfsParser.long(temp)?.let { normalize(it) } ?: return@mapNotNull null
        ThermalZone(type?.trim().orEmpty().ifEmpty { "zone" }, t)
    }
}

data class MemInfo(val totalKb: Long, val availableKb: Long, val freeKb: Long, val cachedKb: Long, val swapTotalKb: Long, val swapFreeKb: Long) {
    val usedKb: Long get() = totalKb - availableKb
    val usedPercent: Float get() = if (totalKb > 0) usedKb * 100f / totalKb else 0f
    val swapUsedKb: Long get() = swapTotalKb - swapFreeKb
}

object MemInfoParser {
    fun parse(text: String): MemInfo? {
        val m = HashMap<String, Long>()
        for (line in text.lineSequence()) {
            val i = line.indexOf(':')
            if (i <= 0) continue
            line.substring(i + 1).trim().split(Regex("\\s+")).firstOrNull()?.toLongOrNull()?.let { m[line.substring(0, i)] = it }
        }
        val total = m["MemTotal"] ?: return null
        val free = m["MemFree"] ?: 0
        val available = m["MemAvailable"] ?: (free + (m["Cached"] ?: 0) + (m["Buffers"] ?: 0))
        return MemInfo(total, available, free, m["Cached"] ?: 0, m["SwapTotal"] ?: 0, m["SwapFree"] ?: 0)
    }
}

data class DiskCounters(val device: String, val sectorsRead: Long, val sectorsWritten: Long, val ioMs: Long)

object DiskStatsParser {
    private val wholeDisk = Regex("^(sd[a-z]+|mmcblk\\d+|nvme\\d+n\\d+|vd[a-z]+)$")

    /** Whole physical disks from /proc/diskstats (partitions and virtual devices are skipped). */
    fun parse(text: String): List<DiskCounters> = text.lineSequence().mapNotNull { line ->
        val f = line.trim().split(Regex("\\s+"))
        if (f.size < 14 || !wholeDisk.matches(f[2])) return@mapNotNull null
        DiskCounters(f[2], f[5].toLongOrNull() ?: return@mapNotNull null, f[9].toLongOrNull() ?: return@mapNotNull null, f[12].toLongOrNull() ?: 0)
    }.toList()
}

data class ProcessInfo(
    val pid: Int,
    val ppid: Int?,
    val user: String?,
    val rssKb: Long?,
    val cpuPercent: Float?,
    val state: String?,
    val name: String,
) {
    /** "com.whatsapp:pushservice" → "com.whatsapp"; null for native/system processes. */
    val packageName: String?
        get() {
            val base = name.substringBefore(':').substringAfterLast('/')
            return base.takeIf { Regex("^[a-zA-Z][\\w]*(\\.[a-zA-Z_][\\w]*)+$").matches(it) }
        }
}

object ProcessTableParser {
    /**
     * Parses `ps -A -o ...` or `top -b -n 1` style tables using the header row to locate columns;
     * the last column (NAME/ARGS/CMD) may contain spaces.
     */
    fun parse(text: String): List<ProcessInfo> {
        val lines = text.lines().map { it.trimEnd() }.filter { it.isNotBlank() }
        val headerIndex = lines.indexOfFirst { l -> l.trim().split(Regex("\\s+")).let { "PID" in it } }
        if (headerIndex < 0) return emptyList()
        // toybox top prints "S[%CPU]" as one header token over two data columns.
        val header = lines[headerIndex].trim().split(Regex("\\s+")).flatMap { token ->
            Regex("^(\\w+)\\[(.+)]$").matchEntire(token)?.destructured?.let { (a, b) -> listOf(a, b) } ?: listOf(token)
        }.map { it.uppercase() }
        val col = { names: List<String> -> header.indexOfFirst { it in names } }
        val pidI = col(listOf("PID"))
        val ppidI = col(listOf("PPID"))
        val userI = col(listOf("USER", "UID"))
        val rssI = col(listOf("RSS", "RES"))
        val cpuI = col(listOf("%CPU", "PCPU", "CPU%", "[%CPU]"))
        val stateI = col(listOf("S", "STAT", "STATE"))
        val nameI = header.size - 1
        return lines.drop(headerIndex + 1).mapNotNull { line ->
            val f = line.trim().split(Regex("\\s+"), limit = header.size)
            if (f.size < header.size) return@mapNotNull null
            ProcessInfo(
                pid = f[pidI].toIntOrNull() ?: return@mapNotNull null,
                ppid = if (ppidI >= 0) f[ppidI].toIntOrNull() else null,
                user = if (userI >= 0) f[userI] else null,
                rssKb = if (rssI >= 0) memKb(f[rssI]) else null,
                cpuPercent = if (cpuI >= 0) f[cpuI].removeSuffix("%").toFloatOrNull() else null,
                state = if (stateI >= 0) f[stateI] else null,
                name = f[nameI].trim().removePrefix("[").removeSuffix("]"),
            )
        }
    }

    /** "123456", "120M", "1.2G", "512K" → kB. */
    fun memKb(s: String): Long? {
        val t = s.trim().uppercase()
        val n = t.trimEnd('K', 'M', 'G', 'B').toDoubleOrNull() ?: return null
        return when {
            t.endsWith("G") -> (n * 1024 * 1024).toLong()
            t.endsWith("M") -> (n * 1024).toLong()
            else -> n.toLong()
        }
    }
}

/** One line of /proc/<pid>/stat. Times are clock ticks; rss is in pages. */
data class PidStat(val pid: Int, val comm: String, val state: Char, val ppid: Int, val utime: Long, val stime: Long, val threads: Int, val startTicks: Long, val rssPages: Long) {
    val cpuTicks: Long get() = utime + stime
}

object PidStatParser {
    /** Parses one or many concatenated stat lines (the output of cat over every /proc/PID/stat). */
    fun parse(text: String): List<PidStat> = text.lineSequence().mapNotNull { parseLine(it) }.toList()

    fun parseLine(line: String): PidStat? {
        val open = line.indexOf('(')
        val close = line.lastIndexOf(')')
        if (open <= 0 || close < open) return null
        val pid = line.substring(0, open).trim().toIntOrNull() ?: return null
        val rest = line.substring(close + 1).trim().split(' ').filter { it.isNotEmpty() }
        // rest[0] is field 3 (state); field n is rest[n - 3].
        if (rest.size < 22) return null
        fun f(n: Int) = rest[n - 3].toLongOrNull()
        return PidStat(
            pid = pid,
            comm = line.substring(open + 1, close),
            state = rest[0].firstOrNull() ?: '?',
            ppid = f(4)?.toInt() ?: return null,
            utime = f(14) ?: return null,
            stime = f(15) ?: return null,
            threads = f(20)?.toInt() ?: 0,
            startTicks = f(22) ?: 0,
            rssPages = f(24) ?: 0,
        )
    }
}
