package com.aura.core.monitor

import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue
import org.junit.Test

private class FakeReader(
    override val source: Source,
    val files: MutableMap<String, String> = HashMap(),
    val dirs: Map<String, List<String>> = emptyMap(),
    val exec: ((String) -> String?)? = null,
) : KernelReader {
    var batches = 0
    override fun read(path: String): String? = files[path]
    override fun readMany(paths: List<String>): Map<String, String?> { batches++; return paths.associateWith { files[it] } }
    override fun list(dir: String): List<String>? = dirs[dir]
    override fun exec(command: String): String? = exec?.invoke(command)
}

private fun directFiles(): MutableMap<String, String> = hashMapOf(
    KernelPaths.CPU_POSSIBLE to "0-3\n",
    KernelPaths.CPU_ONLINE to "0-2\n",
    KernelPaths.curFreq(0) to "1200000\n", KernelPaths.minFreq(0) to "300000\n", KernelPaths.maxFreq(0) to "2265600\n",
    KernelPaths.curFreq(1) to "1500000\n", KernelPaths.minFreq(1) to "300000\n", KernelPaths.maxFreq(1) to "2265600\n",
    KernelPaths.curFreq(2) to "2000000\n", KernelPaths.minFreq(2) to "400000\n", KernelPaths.maxFreq(2) to "3302400\n",
    KernelPaths.minFreq(3) to "400000\n", KernelPaths.maxFreq(3) to "3302400\n",
    KernelPaths.MEMINFO to "MemTotal: 11497704 kB\nMemFree: 286832 kB\nMemAvailable: 4567890 kB\nCached: 4419444 kB\nSwapTotal: 4194300 kB\nSwapFree: 3009020 kB\n",
)

class EngineTest {
    @Test
    fun seriesRingAndDownsampling() {
        val s = Series(5)
        for (i in 0 until 8) s.add(i * 1000L, i.toFloat())
        assertEquals(5, s.size)
        assertEquals(listOf(3f, 4f, 5f, 6f, 7f), s.samples().map { it.value })
        assertTrue(!s.add(1000, 1f), "out-of-order samples are ignored")
        assertTrue(!s.add(9000, Float.NaN))
        val stats = s.stats(4000, 6000)!!
        assertEquals(4f, stats.min); assertEquals(6f, stats.max); assertEquals(5f, stats.avg); assertEquals(3, stats.count)
        val buckets = s.downsample(0, 10_000, 5)
        assertNull(buckets[0], "no data before 3 s")
        assertEquals(3f, buckets[1]!!.min)
        assertEquals(7f, buckets[3]!!.max)
        assertNull(buckets[4])
    }

    @Test
    fun metricStoreMinutesAndPersistence() {
        val store = MetricStore(liveCapacity = 100, retentionHours = 1)
        assertEquals(60, store.minuteCapacity)
        // Two minutes of 10 s samples, then a gap, then one more minute.
        for (i in 0 until 12) store.record(Metrics.CPU_TOTAL, i * 10_000L, if (i < 6) 20f else 60f)
        for (i in 0 until 6) store.record(Metrics.CPU_TOTAL, 300_000L + i * 10_000L, 90f)
        store.record(Metrics.CPU_TOTAL, 400_000, null)
        val hist = store.history(Metrics.CPU_TOTAL, 0, 360_000, 6)
        assertEquals(20f, hist[0]!!.avg)
        assertEquals(60f, hist[1]!!.avg)
        assertNull(hist[2], "no samples while monitoring was off → gap, not a guess")
        assertEquals(90f, hist[5]!!.avg, "open minute is included")
        assertEquals(90f, store.latest(Metrics.CPU_TOTAL)!!.value)

        val bytes = ByteArrayOutputStream().also { store.write(it) }.toByteArray()
        val restored = MetricStore(liveCapacity = 100, retentionHours = 1)
        restored.read(ByteArrayInputStream(bytes), keepAfterMs = 60_000)
        val r = restored.history(Metrics.CPU_TOTAL, 0, 360_000, 6)
        assertNull(r[0], "points older than the retention window are dropped")
        assertEquals(60f, r[1]!!.avg)
        assertEquals(90f, r[5]!!.avg)
        assertEquals(6, r[5]!!.count)

        assertFailsWith<IOException> { restored.read(ByteArrayInputStream(byteArrayOf(1, 2, 3, 4, 0, 1))) }
        val future = bytes.copyOf().also { it[4] = 0x7F }
        assertFailsWith<IOException> { restored.read(ByteArrayInputStream(future)) }
    }

    @Test
    fun alertsNeedSustainedBreachAndRespectHysteresis() {
        val rule = AlertRule("cpu", Metrics.CPU_TOTAL, 90f, forMs = 30_000, hysteresis = 10f, cooldownMs = 600_000)
        val engine = AlertEngine(listOf(rule))
        var t = 0L
        fun feed(v: Float) = engine.observe(Metrics.CPU_TOTAL, v, t).also { t += 5_000 }
        repeat(6) { assertTrue(feed(95f).isEmpty()) } // 0..25 s
        val raised = feed(96f) // 30 s
        assertIs<AlertEvent.Raised>(raised.single())
        assertEquals(listOf(rule), engine.active)
        assertTrue(feed(85f).isEmpty(), "still within hysteresis")
        assertIs<AlertEvent.Cleared>(feed(70f).single())
        // Breach again: cooldown prevents a second alert within 10 minutes.
        repeat(10) { assertTrue(feed(99f).isEmpty()) }
        // A spike interrupted by a normal reading never raises.
        val other = AlertEngine(listOf(rule.copy(id = "cpu2")))
        var u = 0L
        repeat(5) { other.observe(Metrics.CPU_TOTAL, 99f, u); u += 5_000 }
        other.observe(Metrics.CPU_TOTAL, 40f, u); u += 5_000
        repeat(5) { assertTrue(other.observe(Metrics.CPU_TOTAL, 99f, u).isEmpty()); u += 5_000 }
        // A gap in sampling restarts the measurement.
        val gap = AlertEngine(listOf(rule.copy(id = "cpu3")))
        gap.observe(Metrics.CPU_TOTAL, 99f, 0)
        for (at in 40_000L until 70_000L step 5_000) assertTrue(gap.observe(Metrics.CPU_TOTAL, 99f, at).isEmpty(), "measured from 40 s, not 0 s")
        assertIs<AlertEvent.Raised>(gap.observe(Metrics.CPU_TOTAL, 99f, 70_000).single())
    }

    @Test
    fun capabilityMatrixIsHonest() {
        val direct = KernelPlan(cpuFreq = true, memInfo = true, cores = listOf(0, 1))
        val base = ProbeResult(direct, null, null, processes = false, usageAccess = false, batteryCurrentReported = true, thermalStatusApi = true)
        val plain = CapabilityMatrix.evaluate(base)
        assertEquals(Availability.NeedsAccess(listOf(Access.Shizuku, Access.Root)), plain[Feature.CpuTotal])
        assertEquals(Availability.Available(Source.Sysfs), plain[Feature.CpuFrequency])
        assertEquals(Availability.Available(Source.PublicApi), plain[Feature.Memory])
        assertEquals(Availability.NeedsAccess(listOf(Access.UsageAccess)), plain[Feature.AppUsage])
        assertEquals(Availability.NeedsAccess(listOf(Access.Shizuku, Access.Root)), plain[Feature.ForceStop])

        val priv = KernelPlan(procStat = true, diskStats = true, gpuLoad = KernelPaths.gpuLoad[0])
        val shizuku = CapabilityMatrix.evaluate(base.copy(privileged = priv, privilegedSource = Source.Shizuku, processes = true, usageAccess = true))
        assertEquals(Availability.Available(Source.Shizuku), shizuku[Feature.CpuTotal])
        assertEquals(Availability.Available(Source.Shizuku), shizuku[Feature.GpuLoad])
        assertEquals(Availability.Unsupported, shizuku[Feature.GpuFrequency], "shell connected but the device exposes no GPU clock")
        assertEquals(Availability.Unsupported, shizuku[Feature.ThermalZones])
        assertEquals(Availability.Available(Source.Shizuku), shizuku[Feature.Processes])
        assertEquals(Availability.Available(Source.UsageStats), shizuku[Feature.NetworkPerApp])
        assertEquals(Availability.Unsupported, CapabilityMatrix.evaluate(base.copy(batteryCurrentReported = false))[Feature.BatteryCurrent])
    }

    @Test
    fun samplingNeverRunsWithScreenOff() {
        val visible = SamplingContext(screenOn = true, launcherVisible = false, taskManagerVisible = true, liveWidgetsVisible = false, backgroundSampling = false, profile = SamplingProfile.Balanced, powerSave = false, thermalSevere = false)
        assertEquals(1_000, SamplingPolicy.intervalMs(visible))
        assertNull(SamplingPolicy.intervalMs(visible.copy(screenOn = false, backgroundSampling = true)))
        assertEquals(2_000, SamplingPolicy.intervalMs(visible.copy(profile = SamplingProfile.Economy)))
        assertEquals(2_000, SamplingPolicy.intervalMs(visible.copy(powerSave = true)))
        val home = visible.copy(taskManagerVisible = false, launcherVisible = true, liveWidgetsVisible = true)
        assertEquals(2_000, SamplingPolicy.intervalMs(home))
        assertEquals(5_000, SamplingPolicy.intervalMs(home.copy(profile = SamplingProfile.Economy)))
        val hidden = visible.copy(taskManagerVisible = false)
        assertNull(SamplingPolicy.intervalMs(hidden), "hidden and no opt-in → no polling")
        assertEquals(60_000, SamplingPolicy.intervalMs(hidden.copy(backgroundSampling = true)))
    }

    @Test
    fun kernelProbeDiscoversOnceAndBatchesSamples() {
        val files = directFiles()
        files["/sys/class/thermal/thermal_zone0/type"] = "cpu-1-0-usr\n"; files["/sys/class/thermal/thermal_zone0/temp"] = "48200\n"
        files["/sys/class/thermal/thermal_zone1/type"] = "cpu-1-0-usr\n"; files["/sys/class/thermal/thermal_zone1/temp"] = "47000\n"
        files["/sys/class/thermal/thermal_zone2/type"] = "battery\n"
        files["/sys/class/thermal/thermal_zone10/type"] = "skin-therm\n"; files["/sys/class/thermal/thermal_zone10/temp"] = "36500\n"
        files["/sys/kernel/gpu/gpu_busy"] = "17 %\n"; files["/sys/kernel/gpu/gpu_clock"] = "545\n"; files["/sys/kernel/gpu/gpu_max_clock"] = "1300\n"
        val reader = FakeReader(Source.Sysfs, files, mapOf(KernelPaths.THERMAL to listOf("thermal_zone10", "thermal_zone2", "thermal_zone1", "thermal_zone0", "cooling_device0")))
        val probe = KernelProbe(reader)
        val plan = probe.discover()
        assertEquals(listOf(0, 1, 2, 3), plan.cores)
        assertTrue(plan.cpuFreq && plan.memInfo && !plan.procStat && !plan.diskStats)
        assertEquals("/sys/kernel/gpu/gpu_busy", plan.gpuLoad?.path)
        assertEquals(1300f, plan.gpuMaxMhz)
        assertEquals(mapOf("thermal_zone0" to "cpu-1-0-usr", "thermal_zone1" to "cpu-1-0-usr#2", "thermal_zone10" to "skin-therm"), plan.thermalZones, "unreadable zones skipped, duplicates numbered")

        reader.batches = 0
        val s = probe.sample(plan)
        assertEquals(1, reader.batches, "one batched read per sample")
        assertEquals(listOf(true, true, true, false), s.frequencies.map { it.online })
        assertEquals(2_000_000L, s.frequencies[2].curKhz)
        assertNull(s.frequencies[3].curKhz)
        assertEquals(GpuReading(17f, 545f, 1300f), s.gpu)
        assertEquals(36.5f, s.thermal.first { it.type == "skin-therm" }.celsius)
        assertNotNull(s.memInfo)

        val privPlan = KernelPlan(procStat = true, memInfo = true, cpuFreq = true, thermalZones = mapOf("thermal_zone0" to "x")).without(plan)
        assertTrue(privPlan.procStat && !privPlan.memInfo && !privPlan.cpuFreq && privPlan.thermalZones.isEmpty())
    }

    @Test
    fun batchReadScriptRoundTrip() {
        val paths = listOf("/proc/stat", "/sys/missing", "/sys/no_newline", "/sys/class/kgsl/kgsl-3d0/gpubusy")
        val script = BatchRead.script(paths)
        assertTrue(script.contains("cat '/proc/stat' 2>/dev/null"))
        // What sh would print: each marker is preceded by a newline; one file lacks its final newline.
        val output = "\n${BatchRead.MARKER}/proc/stat\ncpu  1 2 3 4\ncpu0 1 2 3 4\n" +
            "\n${BatchRead.MARKER}/sys/missing\n" +
            "\n${BatchRead.MARKER}/sys/no_newline\n42" +
            "\n${BatchRead.MARKER}/sys/class/kgsl/kgsl-3d0/gpubusy\n 250 1000\n"
        val r = BatchRead.parse(output, paths)
        assertEquals("cpu  1 2 3 4\ncpu0 1 2 3 4", r["/proc/stat"])
        assertNull(r["/sys/missing"])
        assertEquals("42", r["/sys/no_newline"])
        assertEquals(25f, SysfsParser.kgslBusy(r["/sys/class/kgsl/kgsl-3d0/gpubusy"]))
    }

    @Test
    fun aZeroMemoryTotalIsUnknownNotZeroPercent() {
        val platform = PlatformProbe { PlatformSample(memory = MemorySample(0, 0)) }
        val noMeminfo = MonitorEngine(KernelProbe(FakeReader(Source.Procfs, HashMap())), platform, MetricStore(), AlertEngine(emptyList())) { 1_000L }
        assertNull(noMeminfo.sample().memory, "no total from anyone: memory is unknown")
        val meminfo = "MemTotal: 8000000 kB\nMemFree: 1000000 kB\nMemAvailable: 2000000 kB\nCached: 500000 kB\nSwapTotal: 0 kB\nSwapFree: 0 kB\n"
        val withMeminfo = MonitorEngine(KernelProbe(FakeReader(Source.Procfs, hashMapOf(KernelPaths.MEMINFO to meminfo))), platform, MetricStore(), AlertEngine(emptyList())) { 1_000L }
        assertEquals(75f, withMeminfo.sample().memory!!.usedPercent, 0.01f, "falls back to /proc/meminfo")
    }

    @Test
    fun engineMergesDirectPrivilegedAndPlatformReadings() {
        val direct = FakeReader(Source.Sysfs, directFiles())
        val privFiles = hashMapOf(
            KernelPaths.PROC_STAT to procStat(listOf(1000, 0, 500, 8000, 0, 0, 0, 0), listOf(1000, 0, 500, 8000, 0, 0, 0, 0)),
            "/sys/class/kgsl/kgsl-3d0/gpu_busy_percentage" to "33 %\n",
            KernelPaths.DISKSTATS to "   8       0 sda 100 0 2000 10 50 0 1000 5 0 15 15 0 0 0 0 0 0\n",
        )
        val priv = FakeReader(Source.Shizuku, privFiles)
        var now = 1_000_000L
        var rx = 10_000_000L
        val platform = PlatformProbe {
            PlatformSample(
                memory = MemorySample(12_000_000_000, 4_000_000_000, lowMemory = false),
                battery = BatteryRaw(80, ChargeStatus.Discharging, PowerSource.None, BatteryHealth.Good, 312, 4200, -500_000, null, null, null, null),
                network = NetworkTotals(rx, 5_000_000),
                volumes = listOf(VolumeSample("primary", "Internal storage", 512_000_000_000, 200_000_000_000)),
                thermalStatus = 1, thermalHeadroom = 0.42f,
            )
        }
        val rules = listOf(AlertRule("cpu", Metrics.CPU_TOTAL, 50f, forMs = 1_000, hysteresis = 5f))
        val engine = MonitorEngine(KernelProbe(direct), platform, MetricStore(), AlertEngine(rules)) { now }
        engine.setPrivileged(KernelProbe(priv))
        val (dPlan, pPlan) = engine.plans()
        assertTrue(!dPlan.procStat && pPlan!!.procStat && !pPlan.memInfo, "shell reads only what direct access cannot")

        val first = engine.sample()
        assertNull(first.cpu!!.totalPercent, "usage needs two samples")
        assertEquals(Source.Sysfs, first.cpu!!.freqSource)
        assertNull(first.network!!.rxBytesPerSec)

        // One second later: both cores 100 % busy, 1 MB received, 512 KB read from disk.
        now += 1_000; rx += 1_000_000
        privFiles[KernelPaths.PROC_STAT] = procStat(listOf(1100, 0, 500, 8000, 0, 0, 0, 0), listOf(1100, 0, 500, 8000, 0, 0, 0, 0))
        privFiles[KernelPaths.DISKSTATS] = "   8       0 sda 110 0 3024 11 50 0 1000 5 0 16 16 0 0 0 0 0 0\n"
        val second = engine.sample()
        assertEquals(100f, second.cpu!!.totalPercent)
        assertEquals(Source.Shizuku, second.cpu!!.loadSource)
        assertEquals(100f, second.cpu!!.cores[0].usagePercent)
        assertEquals(1200f, second.cpu!!.cores[0].curMhz)
        assertEquals(33f, second.gpu!!.loadPercent)
        assertEquals(Source.Shizuku, second.gpu!!.source)
        assertEquals(1_000_000f, second.network!!.rxBytesPerSec)
        assertEquals(0f, second.network!!.txBytesPerSec)
        assertEquals(1024f * 512, second.storage!!.readBytesPerSec)
        assertEquals(66.67f, second.memory!!.usedPercent, 0.01f)
        assertEquals((4194300L - 3009020L) * 1024, second.memory!!.swapUsedBytes)
        assertEquals(-500f, second.battery!!.currentMa)
        assertEquals(-2.1f, second.battery!!.powerW!!, 0.001f)
        assertEquals(0.42f, second.thermal!!.headroom)
        assertTrue(second.alerts.isEmpty())

        now += 1_000
        privFiles[KernelPaths.PROC_STAT] = procStat(listOf(1200, 0, 500, 8000, 0, 0, 0, 0), listOf(1200, 0, 500, 8000, 0, 0, 0, 0))
        val third = engine.sample()
        assertIs<AlertEvent.Raised>(third.alerts.single())
        assertEquals(listOf(100f, 100f), engine.store.live(Metrics.CPU_TOTAL).map { it.value })

        // Pausing (screen off) restarts deltas instead of averaging across the gap.
        engine.pause()
        now += 600_000
        assertNull(engine.sample().cpu!!.totalPercent)
    }

    @Test
    fun processSamplerComputesCpuShareAndGroupsApps() {
        fun snapshot(totalUser: Long, waUser: Long, sysUser: Long) = """
            @@AURA_SECTION@@STAT
            cpu  $totalUser 0 0 10000 0 0 0 0 0 0
            @@AURA_SECTION@@PS
            PID   PPID USER       RSS S NAME
            1        0 root     11224 S init
            892      1 system   45000 S system_server
            12345  892 u0_a234 220000 S com.whatsapp
            12399  892 u0_a234  80000 S com.whatsapp:pushservice
            @@AURA_SECTION@@PIDS
            1 (init) S 0 1 0 0 -1 0 0 0 0 0 100 50 0 0 20 0 1 0 1 1000 2806 0 0
            892 (system_server) S 1 892 0 0 -1 0 0 0 0 0 $sysUser 0 0 0 18 -2 200 0 500 1000 11250 0 0
            12345 (com.whatsapp) S 892 892 0 0 -1 0 0 0 0 0 $waUser 100 0 0 10 -10 85 0 123456 1000 55000 0 0
            12399 (com.whatsapp:pu) S 892 892 0 0 -1 0 0 0 0 0 10 10 0 0 10 -10 20 0 123999 1000 20000 0 0
        """.trimIndent()
        val outputs = ArrayDeque(listOf(snapshot(10_000, 500, 2_000), snapshot(11_000, 750, 2_100)))
        val reader = FakeReader(Source.Shizuku, exec = { cmd -> if (cmd == Shell.processSnapshot()) outputs.removeFirst() else null })
        val sampler = ProcessSampler(reader)
        val first = sampler.sample()!!
        assertTrue(first.all { it.cpuPercent == null }, "first snapshot has no interval")
        val rows = sampler.sample()!!
        val wa = rows.first { it.pid == 12345 }
        assertEquals(25f, wa.cpuPercent!!, 0.01f) // 250 of 1000 ticks
        assertEquals(10f, rows.first { it.pid == 892 }.cpuPercent!!, 0.01f)
        assertEquals(0f, rows.first { it.pid == 12399 }.cpuPercent!!, 0.01f)
        assertEquals(85, wa.threads)
        assertEquals(220_000L * 1024, wa.rssBytes)

        val groups = ProcessSampler.group(rows, foreground = emptySet(), installed = setOf("com.whatsapp"))
        val whatsapp = groups.first { it.packageName == "com.whatsapp" }
        assertEquals(ProcessCategory.Background, whatsapp.category)
        assertEquals(2, whatsapp.processes.size)
        assertEquals(300_000L * 1024, whatsapp.rssBytes)
        assertEquals(ProcessCategory.System, groups.first { it.packageName == "system_server" }.category)
        assertEquals(ProcessCategory.App, ProcessSampler.group(rows, setOf("com.whatsapp"), emptySet()).first().category)

        assertNull(ProcessSampler(FakeReader(Source.Sysfs)).sample(), "no privileged shell → no process list")
    }
}
