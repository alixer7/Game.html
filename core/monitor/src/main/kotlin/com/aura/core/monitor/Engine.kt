package com.aura.core.monitor

/** Readings from public Android APIs (ActivityManager, BatteryManager, TrafficStats, StatFs, PowerManager). */
data class MemorySample(val totalBytes: Long, val availableBytes: Long, val thresholdBytes: Long? = null, val lowMemory: Boolean? = null)

data class NetworkTotals(val rxBytes: Long, val txBytes: Long)

data class VolumeSample(val id: String, val label: String, val totalBytes: Long, val freeBytes: Long, val removable: Boolean = false) {
    val usedBytes: Long get() = (totalBytes - freeBytes).coerceAtLeast(0)
}

data class PlatformSample(
    val memory: MemorySample? = null,
    val battery: BatteryRaw? = null,
    val network: NetworkTotals? = null,
    val volumes: List<VolumeSample> = emptyList(),
    /** PowerManager.getCurrentThermalStatus(): 0 (none) … 6 (shutdown). */
    val thermalStatus: Int? = null,
    /** PowerManager.getThermalHeadroom(); 1.0 = severe throttling expected. */
    val thermalHeadroom: Float? = null,
)

fun interface PlatformProbe {
    fun sample(): PlatformSample
}

data class CoreSnapshot(val core: Int, val usagePercent: Float?, val curMhz: Float?, val minMhz: Float?, val maxMhz: Float?, val online: Boolean)

data class CpuSnapshot(val totalPercent: Float?, val cores: List<CoreSnapshot>, val loadSource: Source?, val freqSource: Source?)

data class GpuSnapshot(val loadPercent: Float?, val curMhz: Float?, val maxMhz: Float?, val source: Source)

data class MemorySnapshot(
    val totalBytes: Long,
    val availableBytes: Long,
    val cachedBytes: Long?,
    val swapTotalBytes: Long?,
    val swapUsedBytes: Long?,
    val lowMemory: Boolean?,
) {
    val usedBytes: Long get() = totalBytes - availableBytes
    val usedPercent: Float get() = if (totalBytes > 0) usedBytes * 100f / totalBytes else 0f
}

data class StorageSnapshot(val volumes: List<VolumeSample>, val readBytesPerSec: Float?, val writeBytesPerSec: Float?)

data class NetworkSnapshot(val rxBytesPerSec: Float?, val txBytesPerSec: Float?, val rxTotalBytes: Long, val txTotalBytes: Long)

data class ThermalSnapshot(val status: Int?, val headroom: Float?, val zones: List<ThermalZone>) {
    val hottest: ThermalZone? get() = zones.maxByOrNull { it.celsius }
}

data class PerformanceSnapshot(
    val atMs: Long,
    val cpu: CpuSnapshot?,
    val gpu: GpuSnapshot?,
    val memory: MemorySnapshot?,
    val storage: StorageSnapshot?,
    val network: NetworkSnapshot?,
    val battery: BatteryState?,
    val thermal: ThermalSnapshot?,
    val alerts: List<AlertEvent>,
)

/**
 * Samples every available source once per call, derives rates and usages from consecutive samples,
 * records history and evaluates alert rules. Values that cannot be read stay null; nothing is
 * estimated from unrelated readings.
 */
class MonitorEngine(
    private val direct: KernelProbe,
    private val platform: PlatformProbe,
    val store: MetricStore,
    val alerts: AlertEngine,
    private val clock: () -> Long = System::currentTimeMillis,
) {
    private var directPlan: KernelPlan? = null
    private var privileged: KernelProbe? = null
    private var privilegedPlan: KernelPlan? = null
    private var prevStat: ProcStat? = null
    private val diskRead = RateMeter()
    private val diskWrite = RateMeter()
    private val netRx = RateMeter()
    private val netTx = RateMeter()
    private val currentUnit = CurrentUnitDetector()

    /** Called when Shizuku/root becomes available or is revoked; plans are rediscovered lazily. */
    @Synchronized
    fun setPrivileged(probe: KernelProbe?) {
        privileged = probe
        privilegedPlan = null
    }

    @Synchronized
    fun plans(): Pair<KernelPlan, KernelPlan?> {
        val d = directPlan ?: direct.discover().also { directPlan = it }
        val p = privileged?.let { probe -> privilegedPlan ?: probe.discover().without(d).also { privilegedPlan = it } }
        return d to p
    }

    /** Sampling paused (screen off / hidden): the next sample starts fresh deltas. */
    @Synchronized
    fun pause() {
        prevStat = null
        alerts.pause()
        store.flushAll()
    }

    @Synchronized
    fun sample(): PerformanceSnapshot {
        val (dPlan, pPlan) = plans()
        val now = clock()
        val d = direct.sample(dPlan)
        val p = pPlan?.let { privileged?.sample(it) } ?: KernelSample()
        val pSource = privileged?.reader?.source
        val plat = platform.sample()
        val events = ArrayList<AlertEvent>()
        fun rec(id: String, v: Float?) {
            if (v == null || !v.isFinite()) return
            store.record(id, now, v)
            events += alerts.observe(id, v, now)
        }

        // CPU load (procfs) and frequencies (sysfs), from whichever reader provides them.
        val stat = d.procStat ?: p.procStat
        val loadSource = when { d.procStat != null -> direct.reader.source; p.procStat != null -> pSource; else -> null }
        val prev = prevStat
        prevStat = stat
        val total = if (prev != null && stat != null) ProcStatParser.usage(prev.total, stat.total) else null
        val perCore = if (prev != null && stat != null) ProcStatParser.coreUsage(prev, stat) else emptyMap()
        val freqs = d.frequencies.ifEmpty { p.frequencies }
        val freqSource = when { d.frequencies.isNotEmpty() -> direct.reader.source; p.frequencies.isNotEmpty() -> pSource; else -> null }
        val coreIds = (freqs.map { it.core } + (stat?.cores?.keys ?: emptySet())).toSortedSet()
        val cpu = if (coreIds.isEmpty() && total == null) null else CpuSnapshot(
            totalPercent = total,
            cores = coreIds.map { c ->
                val f = freqs.firstOrNull { it.core == c }
                CoreSnapshot(c, perCore[c], f?.curKhz?.let { it / 1000f }, f?.minKhz?.let { it / 1000f }, f?.maxKhz?.let { it / 1000f }, f?.online ?: (stat?.cores?.containsKey(c) == true))
            },
            loadSource = loadSource,
            freqSource = freqSource,
        )
        rec(Metrics.CPU_TOTAL, total)
        perCore.forEach { (c, u) -> rec(Metrics.cpuCore(c), u) }
        freqs.forEach { f -> if (f.online) rec(Metrics.cpuFreq(f.core), f.curKhz?.let { it / 1000f }) }

        // GPU
        val gpuReading = d.gpu ?: p.gpu
        val gpu = gpuReading?.let { GpuSnapshot(it.loadPercent, it.curMhz, it.maxMhz, if (d.gpu != null) direct.reader.source else pSource ?: direct.reader.source) }
        rec(Metrics.GPU_LOAD, gpu?.loadPercent)
        rec(Metrics.GPU_FREQ, gpu?.curMhz)

        // Memory: public API first, meminfo for cached and swap detail.
        val mi = d.memInfo ?: p.memInfo
        // A zero total means "not reported" (never a real reading); fall back or leave memory unknown.
        val memory = when {
            plat.memory != null && plat.memory.totalBytes > 0 -> MemorySnapshot(
                plat.memory.totalBytes, plat.memory.availableBytes, mi?.cachedKb?.times(1024),
                mi?.swapTotalKb?.times(1024), mi?.swapUsedKb?.times(1024), plat.memory.lowMemory,
            )
            mi != null && mi.totalKb > 0 -> MemorySnapshot(mi.totalKb * 1024, mi.availableKb * 1024, mi.cachedKb * 1024, mi.swapTotalKb * 1024, mi.swapUsedKb * 1024, null)
            else -> null
        }
        rec(Metrics.MEM_USED_PERCENT, memory?.usedPercent)
        memory?.swapTotalBytes?.takeIf { it > 0 }?.let { tot -> rec(Metrics.SWAP_USED_PERCENT, (memory.swapUsedBytes ?: 0) * 100f / tot) }

        // Storage capacity and activity.
        val disks = d.disks.ifEmpty { p.disks }
        val readBps = if (disks.isEmpty()) null else diskRead.update(disks.sumOf { it.sectorsRead } * 512, now)
        val writeBps = if (disks.isEmpty()) null else diskWrite.update(disks.sumOf { it.sectorsWritten } * 512, now)
        val storage = if (plat.volumes.isEmpty() && disks.isEmpty()) null else StorageSnapshot(plat.volumes, readBps, writeBps)
        rec(Metrics.STORAGE_READ, readBps)
        rec(Metrics.STORAGE_WRITE, writeBps)

        // Network totals (TrafficStats reports device-wide counters since boot).
        val network = plat.network?.let { n ->
            NetworkSnapshot(netRx.update(n.rxBytes, now), netTx.update(n.txBytes, now), n.rxBytes, n.txBytes)
        }
        rec(Metrics.NET_RX, network?.rxBytesPerSec)
        rec(Metrics.NET_TX, network?.txBytesPerSec)

        // Battery
        val battery = plat.battery?.let { raw ->
            currentUnit.observe(raw.currentNowRaw)
            BatteryMath.state(raw, currentUnit.unit)
        }
        rec(Metrics.BATTERY_LEVEL, battery?.levelPercent?.toFloat())
        rec(Metrics.BATTERY_TEMP, battery?.temperatureC)
        rec(Metrics.BATTERY_CURRENT, battery?.currentMa)
        rec(Metrics.BATTERY_POWER, battery?.powerW)

        // Thermal
        val zones = d.thermal.ifEmpty { p.thermal }
        val thermal = if (plat.thermalStatus == null && plat.thermalHeadroom == null && zones.isEmpty()) null
        else ThermalSnapshot(plat.thermalStatus, plat.thermalHeadroom?.takeIf { it.isFinite() && it >= 0f }, zones)
        rec(Metrics.THERMAL_HEADROOM, thermal?.headroom)
        zones.forEach { rec(Metrics.thermalZone(it.type), it.celsius) }

        return PerformanceSnapshot(now, cpu, gpu, memory, storage, network, battery, thermal, events)
    }
}

/** One row of the Processes page. */
data class ProcessRow(
    val pid: Int,
    val ppid: Int?,
    val name: String,
    val packageName: String?,
    val user: String?,
    val rssBytes: Long?,
    /** Share of the whole device's CPU capacity since the previous sample (0–100). */
    val cpuPercent: Float?,
    val state: String?,
    val threads: Int?,
) {
    /** Android app uids are named u<user>_a<n> (or u<user>_i<n> for isolated processes). */
    val isAppProcess: Boolean get() = user?.matches(Regex("^u\\d+_[ai]\\d+$")) == true
}

enum class ProcessCategory { App, Background, System }

data class AppGroup(val packageName: String, val processes: List<ProcessRow>, val category: ProcessCategory) {
    val rssBytes: Long get() = processes.sumOf { it.rssBytes ?: 0 }
    val cpuPercent: Float? get() = processes.mapNotNull { it.cpuPercent }.takeIf { it.isNotEmpty() }?.sum()
}

/**
 * Computes per-process CPU share from two snapshots of /proc/<pid>/stat ticks against the total
 * jiffies of /proc/stat. A reused pid (different start time) starts over.
 */
class ProcessCpuTracker {
    private var prevTotal: Long? = null
    private var prev: Map<Int, Pair<Long, Long>> = emptyMap() // pid → (startTicks, cpuTicks)

    fun update(stats: List<PidStat>, totalJiffies: Long): Map<Int, Float> {
        val dTotal = prevTotal?.let { totalJiffies - it }
        val out = HashMap<Int, Float>()
        if (dTotal != null && dTotal > 0) {
            for (s in stats) {
                val (start, ticks) = prev[s.pid] ?: continue
                if (start != s.startTicks || s.cpuTicks < ticks) continue
                out[s.pid] = ((s.cpuTicks - ticks) * 100f / dTotal).coerceIn(0f, 100f)
            }
        }
        prevTotal = totalJiffies
        prev = stats.associate { it.pid to (it.startTicks to it.cpuTicks) }
        return out
    }

    fun reset() { prevTotal = null; prev = emptyMap() }
}

/** Reads the process table through a privileged shell (Android hides other apps' processes otherwise). */
class ProcessSampler(private val reader: KernelReader, private val pageSize: Long = 4096) {
    private val tracker = ProcessCpuTracker()

    fun sample(): List<ProcessRow>? {
        val out = reader.exec(Shell.processSnapshot()) ?: return null
        val sections = Shell.splitSections(out)
        val stat = sections["STAT"]?.let { ProcStatParser.parse(it) }
        val table = sections["PS"]?.let { ProcessTableParser.parse(it) } ?: return null
        val pidStats = sections["PIDS"]?.let { PidStatParser.parse(it) } ?: emptyList()
        val cpu = if (stat != null && pidStats.isNotEmpty()) tracker.update(pidStats, stat.total.total) else emptyMap()
        val byPid = pidStats.associateBy { it.pid }
        return table.map { p ->
            val s = byPid[p.pid]
            ProcessRow(
                pid = p.pid, ppid = p.ppid ?: s?.ppid, name = p.name, packageName = p.packageName, user = p.user,
                rssBytes = p.rssKb?.times(1024) ?: s?.rssPages?.times(pageSize),
                cpuPercent = cpu[p.pid], state = p.state ?: s?.state?.toString(), threads = s?.threads,
            )
        }
    }

    fun reset() = tracker.reset()

    companion object {
        /** Groups app processes by package; [foreground] comes from UsageStats when granted. */
        fun group(rows: List<ProcessRow>, foreground: Set<String>, installed: Set<String>): List<AppGroup> {
            val apps = rows.filter { it.packageName != null && (it.isAppProcess || it.packageName in installed) }
            val grouped = apps.groupBy { it.packageName!! }.map { (pkg, procs) ->
                val cat = when {
                    pkg in foreground -> ProcessCategory.App
                    procs.any { it.isAppProcess } -> ProcessCategory.Background
                    else -> ProcessCategory.System
                }
                AppGroup(pkg, procs.sortedBy { it.pid }, cat)
            }
            val system = rows.filter { it !in apps }.map { AppGroup(it.name, listOf(it), ProcessCategory.System) }
            return (grouped + system).sortedWith(compareBy<AppGroup> { it.category.ordinal }.thenByDescending { it.cpuPercent ?: -1f }.thenByDescending { it.rssBytes })
        }
    }
}
