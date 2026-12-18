package com.aura.core.monitor

/**
 * Reads kernel files. Implementations: direct file access (ordinary app), a Shizuku/ADB shell or a
 * root shell. Readers return null for anything unreadable and never throw for missing files.
 */
interface KernelReader {
    val source: Source
    fun read(path: String): String?
    /** Batched read; privileged readers override this to use a single shell invocation. */
    fun readMany(paths: List<String>): Map<String, String?> = paths.associateWith { read(it) }
    /** Entry names of a directory, or null when it cannot be listed. */
    fun list(dir: String): List<String>?
    /** Runs a shell command; only privileged readers support this. */
    fun exec(command: String): String? = null
}

object KernelPaths {
    const val PROC_STAT = "/proc/stat"
    const val MEMINFO = "/proc/meminfo"
    const val DISKSTATS = "/proc/diskstats"
    const val CPU_POSSIBLE = "/sys/devices/system/cpu/possible"
    const val CPU_PRESENT = "/sys/devices/system/cpu/present"
    const val CPU_ONLINE = "/sys/devices/system/cpu/online"
    const val THERMAL = "/sys/class/thermal"
    fun curFreq(core: Int) = "/sys/devices/system/cpu/cpu$core/cpufreq/scaling_cur_freq"
    fun minFreq(core: Int) = "/sys/devices/system/cpu/cpu$core/cpufreq/cpuinfo_min_freq"
    fun maxFreq(core: Int) = "/sys/devices/system/cpu/cpu$core/cpufreq/cpuinfo_max_freq"

    enum class GpuFormat { Percent, KgslBusy, DevfreqLoad, FirstNumber }

    data class GpuLoadPath(val path: String, val format: GpuFormat)

    /** Adreno (kgsl), Samsung Mali/Xclipse, generic devfreq, MediaTek GED. */
    val gpuLoad = listOf(
        GpuLoadPath("/sys/class/kgsl/kgsl-3d0/gpu_busy_percentage", GpuFormat.Percent),
        GpuLoadPath("/sys/class/kgsl/kgsl-3d0/gpubusy", GpuFormat.KgslBusy),
        GpuLoadPath("/sys/kernel/gpu/gpu_busy", GpuFormat.Percent),
        GpuLoadPath("/sys/class/kgsl/kgsl-3d0/devfreq/gpu_load", GpuFormat.Percent),
        GpuLoadPath("/sys/kernel/ged/hal/gpu_utilization", GpuFormat.FirstNumber),
        GpuLoadPath("/sys/class/misc/mali0/device/utilization", GpuFormat.Percent),
    )
    val gpuCurFreq = listOf(
        "/sys/class/kgsl/kgsl-3d0/devfreq/cur_freq",
        "/sys/class/kgsl/kgsl-3d0/gpuclk",
        "/sys/kernel/gpu/gpu_clock",
        "/sys/class/misc/mali0/device/clock",
    )
    val gpuMaxFreq = listOf(
        "/sys/class/kgsl/kgsl-3d0/devfreq/max_freq",
        "/sys/class/kgsl/kgsl-3d0/max_gpuclk",
        "/sys/kernel/gpu/gpu_max_clock",
    )
}

/** Which files a reader can provide, decided once by [KernelProbe.discover]. */
data class KernelPlan(
    val procStat: Boolean = false,
    val memInfo: Boolean = false,
    val diskStats: Boolean = false,
    val cores: List<Int> = emptyList(),
    val cpuFreq: Boolean = false,
    val minKhz: Map<Int, Long> = emptyMap(),
    val maxKhz: Map<Int, Long> = emptyMap(),
    val gpuLoad: KernelPaths.GpuLoadPath? = null,
    val gpuFreqPath: String? = null,
    val gpuMaxMhz: Float? = null,
    /** thermal_zoneN directory → zone type. */
    val thermalZones: Map<String, String> = emptyMap(),
) {
    val isEmpty: Boolean get() = !procStat && !memInfo && !diskStats && !cpuFreq && gpuLoad == null && gpuFreqPath == null && thermalZones.isEmpty()

    /** This plan minus what [covered] already provides (so a privileged shell reads only the rest). */
    fun without(covered: KernelPlan) = copy(
        procStat = procStat && !covered.procStat,
        memInfo = memInfo && !covered.memInfo,
        diskStats = diskStats && !covered.diskStats,
        cpuFreq = cpuFreq && !covered.cpuFreq,
        gpuLoad = gpuLoad.takeIf { covered.gpuLoad == null },
        gpuFreqPath = gpuFreqPath.takeIf { covered.gpuFreqPath == null },
        thermalZones = if (covered.thermalZones.isNotEmpty()) emptyMap() else thermalZones,
    )
}

data class GpuReading(val loadPercent: Float?, val curMhz: Float?, val maxMhz: Float?)

data class KernelSample(
    val procStat: ProcStat? = null,
    val online: Set<Int>? = null,
    val frequencies: List<CoreFrequency> = emptyList(),
    val gpu: GpuReading? = null,
    val thermal: List<ThermalZone> = emptyList(),
    val memInfo: MemInfo? = null,
    val disks: List<DiskCounters> = emptyList(),
)

class KernelProbe(val reader: KernelReader) {
    fun discover(): KernelPlan {
        val cores = SysfsParser.cpuList(reader.read(KernelPaths.CPU_POSSIBLE) ?: reader.read(KernelPaths.CPU_PRESENT)).toList()
        val statics = reader.readMany(
            listOf(KernelPaths.PROC_STAT, KernelPaths.MEMINFO, KernelPaths.DISKSTATS) +
                cores.flatMap { listOf(KernelPaths.curFreq(it), KernelPaths.minFreq(it), KernelPaths.maxFreq(it)) } +
                KernelPaths.gpuLoad.map { it.path } + KernelPaths.gpuCurFreq + KernelPaths.gpuMaxFreq,
        )
        val gpuLoad = KernelPaths.gpuLoad.firstOrNull { parseGpuLoad(it, statics[it.path]) != null }
        val gpuFreq = KernelPaths.gpuCurFreq.firstOrNull { SysfsParser.mhz(statics[it]) != null }
        val zoneDirs = reader.list(KernelPaths.THERMAL)?.filter { it.startsWith("thermal_zone") }?.sortedBy { it.removePrefix("thermal_zone").toIntOrNull() ?: Int.MAX_VALUE } ?: emptyList()
        val zoneFiles = reader.readMany(zoneDirs.flatMap { listOf("${KernelPaths.THERMAL}/$it/type", "${KernelPaths.THERMAL}/$it/temp") })
        val zones = LinkedHashMap<String, String>()
        val seen = HashMap<String, Int>()
        for (dir in zoneDirs) {
            if (SysfsParser.long(zoneFiles["${KernelPaths.THERMAL}/$dir/temp"])?.let { ThermalParser.normalize(it) } == null) continue
            val type = zoneFiles["${KernelPaths.THERMAL}/$dir/type"]?.trim()?.takeIf { it.isNotEmpty() } ?: dir
            val n = seen.merge(type, 1, Int::plus)!!
            zones[dir] = if (n == 1) type else "$type#$n"
        }
        return KernelPlan(
            procStat = statics[KernelPaths.PROC_STAT]?.let { ProcStatParser.parse(it) } != null,
            memInfo = statics[KernelPaths.MEMINFO]?.let { MemInfoParser.parse(it) } != null,
            diskStats = statics[KernelPaths.DISKSTATS]?.let { DiskStatsParser.parse(it).isNotEmpty() } == true,
            cores = cores,
            cpuFreq = cores.any { SysfsParser.long(statics[KernelPaths.curFreq(it)]) != null },
            minKhz = cores.mapNotNull { c -> SysfsParser.long(statics[KernelPaths.minFreq(c)])?.let { c to it } }.toMap(),
            maxKhz = cores.mapNotNull { c -> SysfsParser.long(statics[KernelPaths.maxFreq(c)])?.let { c to it } }.toMap(),
            gpuLoad = gpuLoad,
            gpuFreqPath = gpuFreq,
            gpuMaxMhz = KernelPaths.gpuMaxFreq.firstNotNullOfOrNull { SysfsParser.mhz(statics[it]) },
            thermalZones = zones,
        )
    }

    /** One batched read of every dynamic value in [plan]. */
    fun sample(plan: KernelPlan): KernelSample {
        if (plan.isEmpty) return KernelSample()
        val paths = buildList {
            if (plan.procStat) add(KernelPaths.PROC_STAT)
            if (plan.memInfo) add(KernelPaths.MEMINFO)
            if (plan.diskStats) add(KernelPaths.DISKSTATS)
            if (plan.cpuFreq) { add(KernelPaths.CPU_ONLINE); plan.cores.forEach { add(KernelPaths.curFreq(it)) } }
            plan.gpuLoad?.let { add(it.path) }
            plan.gpuFreqPath?.let { add(it) }
            plan.thermalZones.keys.forEach { add("${KernelPaths.THERMAL}/$it/temp") }
        }
        val r = reader.readMany(paths)
        val online = if (plan.cpuFreq) r[KernelPaths.CPU_ONLINE]?.let { SysfsParser.cpuList(it) }?.takeIf { it.isNotEmpty() } else null
        val freqs = if (!plan.cpuFreq) emptyList() else plan.cores.map { c ->
            val cur = SysfsParser.long(r[KernelPaths.curFreq(c)])
            CoreFrequency(c, cur, plan.minKhz[c], plan.maxKhz[c], online?.contains(c) ?: (cur != null))
        }
        val gpu = if (plan.gpuLoad == null && plan.gpuFreqPath == null) null else GpuReading(
            loadPercent = plan.gpuLoad?.let { parseGpuLoad(it, r[it.path]) },
            curMhz = plan.gpuFreqPath?.let { SysfsParser.mhz(r[it]) },
            maxMhz = plan.gpuMaxMhz,
        )
        return KernelSample(
            procStat = r[KernelPaths.PROC_STAT]?.let { ProcStatParser.parse(it) },
            online = online,
            frequencies = freqs,
            gpu = gpu,
            thermal = plan.thermalZones.mapNotNull { (dir, type) ->
                SysfsParser.long(r["${KernelPaths.THERMAL}/$dir/temp"])?.let { ThermalParser.normalize(it) }?.let { ThermalZone(type, it) }
            },
            memInfo = r[KernelPaths.MEMINFO]?.let { MemInfoParser.parse(it) },
            disks = r[KernelPaths.DISKSTATS]?.let { DiskStatsParser.parse(it) } ?: emptyList(),
        )
    }

    companion object {
        fun parseGpuLoad(p: KernelPaths.GpuLoadPath, text: String?): Float? = when (p.format) {
            KernelPaths.GpuFormat.Percent -> SysfsParser.percent(text)
            KernelPaths.GpuFormat.KgslBusy -> SysfsParser.kgslBusy(text)
            KernelPaths.GpuFormat.DevfreqLoad -> SysfsParser.percent(text?.substringBefore('@'))
            KernelPaths.GpuFormat.FirstNumber -> SysfsParser.percent(text?.trim()?.split(Regex("\\s+"))?.firstOrNull())
        }
    }
}

/**
 * Shell script used by privileged readers to fetch many files in one process: each file is
 * preceded by a marker line; unreadable files produce a marker with no content.
 */
object BatchRead {
    const val MARKER = "@@AURA@@"

    /** The newline before each marker also terminates a previous file that lacks a final newline. */
    fun script(paths: List<String>): String = paths.joinToString("; ") { p ->
        "printf '\\n%s\\n' ${Shell.quote(MARKER + p.replace("'", ""))}; cat ${Shell.quote(p)} 2>/dev/null"
    }

    fun parse(output: String, paths: List<String>): Map<String, String?> {
        val result = HashMap<String, String?>()
        var current: String? = null
        val buf = StringBuilder()
        fun close() { current?.let { result[it] = buf.toString().takeIf { s -> s.isNotEmpty() } }; buf.setLength(0) }
        for (line in output.split('\n')) {
            if (line.startsWith(MARKER)) { close(); current = line.removePrefix(MARKER) } else if (current != null) {
                if (buf.isNotEmpty()) buf.append('\n')
                buf.append(line)
            }
        }
        close()
        return paths.associateWith { result[it.replace("'", "")]?.trimEnd('\n') }
    }
}
