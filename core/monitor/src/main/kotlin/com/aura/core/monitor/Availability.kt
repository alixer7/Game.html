package com.aura.core.monitor

/** Where a reading came from; shown next to each statistic so the user knows how it was obtained. */
enum class Source { PublicApi, Procfs, Sysfs, UsageStats, Shizuku, Root }

/** Optional access the user can grant to unlock a statistic or control. */
enum class Access { UsageAccess, Shizuku, Root }

sealed interface Availability {
    data class Available(val source: Source) : Availability
    /** Readable only after the user grants one of [options] (in order of preference). */
    data class NeedsAccess(val options: List<Access>) : Availability
    /** This device or Android version does not expose it to any app. */
    data object Unsupported : Availability
}

enum class Feature {
    CpuTotal, CpuPerCore, CpuFrequency, GpuLoad, GpuFrequency,
    Memory, MemoryDetail, StorageCapacity, StorageActivity,
    NetworkTotal, NetworkPerApp, Battery, BatteryCurrent,
    ThermalStatus, ThermalZones, Processes, ProcessCpu, AppUsage,
    EndTask, StopBackground, ForceStop, StartupControl,
}

/** Results of probing the device (repeated when access changes). */
data class ProbeResult(
    val direct: KernelPlan,
    /** Plan of the privileged shell, discovered without subtracting what direct access covers. */
    val privileged: KernelPlan?,
    val privilegedSource: Source?,
    /** The privileged shell could list processes with CPU counters. */
    val processes: Boolean,
    val usageAccess: Boolean,
    val batteryCurrentReported: Boolean,
    val thermalStatusApi: Boolean,
)

object CapabilityMatrix {
    private val grant = listOf(Access.Shizuku, Access.Root)

    fun evaluate(p: ProbeResult): Map<Feature, Availability> {
        val priv = p.privileged
        val privSource = p.privilegedSource ?: Source.Shizuku
        fun pick(direct: Boolean, directSource: Source, privileged: Boolean?): Availability = when {
            direct -> Availability.Available(directSource)
            privileged == true -> Availability.Available(privSource)
            // A privileged shell is connected and still cannot read it: the device does not expose it.
            privileged == false -> Availability.Unsupported
            else -> Availability.NeedsAccess(grant)
        }
        val d = p.direct
        val m = LinkedHashMap<Feature, Availability>()
        m[Feature.CpuTotal] = pick(d.procStat, Source.Procfs, priv?.procStat)
        m[Feature.CpuPerCore] = m.getValue(Feature.CpuTotal)
        m[Feature.CpuFrequency] = pick(d.cpuFreq, Source.Sysfs, priv?.cpuFreq)
        m[Feature.GpuLoad] = pick(d.gpuLoad != null, Source.Sysfs, priv?.let { it.gpuLoad != null })
        m[Feature.GpuFrequency] = pick(d.gpuFreqPath != null, Source.Sysfs, priv?.let { it.gpuFreqPath != null })
        m[Feature.Memory] = Availability.Available(Source.PublicApi)
        m[Feature.MemoryDetail] = pick(d.memInfo, Source.Procfs, priv?.memInfo)
        m[Feature.StorageCapacity] = Availability.Available(Source.PublicApi)
        m[Feature.StorageActivity] = pick(d.diskStats, Source.Procfs, priv?.diskStats)
        m[Feature.NetworkTotal] = Availability.Available(Source.PublicApi)
        m[Feature.NetworkPerApp] = if (p.usageAccess) Availability.Available(Source.UsageStats) else Availability.NeedsAccess(listOf(Access.UsageAccess))
        m[Feature.Battery] = Availability.Available(Source.PublicApi)
        m[Feature.BatteryCurrent] = if (p.batteryCurrentReported) Availability.Available(Source.PublicApi) else Availability.Unsupported
        m[Feature.ThermalStatus] = if (p.thermalStatusApi) Availability.Available(Source.PublicApi) else Availability.Unsupported
        m[Feature.ThermalZones] = pick(d.thermalZones.isNotEmpty(), Source.Sysfs, priv?.let { it.thermalZones.isNotEmpty() })
        m[Feature.Processes] = when {
            p.processes -> Availability.Available(privSource)
            priv != null -> Availability.Unsupported
            else -> Availability.NeedsAccess(grant)
        }
        m[Feature.ProcessCpu] = m.getValue(Feature.Processes)
        m[Feature.AppUsage] = if (p.usageAccess) Availability.Available(Source.UsageStats) else Availability.NeedsAccess(listOf(Access.UsageAccess))
        // Controls over other apps need a privileged shell; without it Aura opens App info instead.
        val control = if (priv != null) Availability.Available(privSource) else Availability.NeedsAccess(grant)
        for (f in listOf(Feature.EndTask, Feature.StopBackground, Feature.ForceStop, Feature.StartupControl)) m[f] = control
        return m
    }
}

enum class SamplingProfile { Economy, Balanced, Ultra }

data class SamplingContext(
    val screenOn: Boolean,
    val launcherVisible: Boolean,
    val taskManagerVisible: Boolean,
    val liveWidgetsVisible: Boolean,
    val backgroundSampling: Boolean,
    val profile: SamplingProfile,
    val powerSave: Boolean,
    val thermalSevere: Boolean,
)

/** Decides how often to sample; null means stop. Never polls with the screen off. */
object SamplingPolicy {
    fun intervalMs(c: SamplingContext, baseMs: Long = 1_000): Long? {
        if (!c.screenOn) return null
        val base = baseMs.coerceIn(500, 10_000)
        var interval = when {
            c.taskManagerVisible -> if (c.profile == SamplingProfile.Economy) maxOf(base, 2_000) else base
            c.launcherVisible && c.liveWidgetsVisible -> when (c.profile) {
                SamplingProfile.Economy -> 5_000L
                SamplingProfile.Balanced -> 2_000L
                SamplingProfile.Ultra -> maxOf(base, 1_000)
            }
            c.backgroundSampling -> 60_000L
            else -> return null
        }
        if (c.powerSave || c.thermalSevere) interval = maxOf(interval * 2, 2_000)
        return interval
    }
}
