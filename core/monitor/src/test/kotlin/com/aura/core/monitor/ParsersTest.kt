package com.aura.core.monitor

import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue
import org.junit.Test

internal fun procStat(vararg cores: List<Long>): String {
    val total = cores.reduce { a, b -> a.zip(b) { x, y -> x + y } }
    return buildString {
        append("cpu  ").append(total.joinToString(" ")).append(" 0 0\n")
        cores.forEachIndexed { i, c -> append("cpu$i ").append(c.joinToString(" ")).append(" 0 0\n") }
        append("intr 123456 0 0 0\nctxt 987654\nbtime 1700000000\nprocesses 12345\nprocs_running 2\nprocs_blocked 0\n")
    }
}

class ParsersTest {
    @Test
    fun procStatUsagePerCore() {
        val a = ProcStatParser.parse(procStat(listOf(2500, 50, 1250, 20000, 75, 0, 25, 0), listOf(2500, 50, 1250, 20000, 75, 0, 25, 0)))!!
        // core 0: +60 user, +20 system, +20 idle → 80 % busy; core 1: +100 idle → 0 %.
        val b = ProcStatParser.parse(procStat(listOf(2560, 50, 1270, 20020, 75, 0, 25, 0), listOf(2500, 50, 1250, 20100, 75, 0, 25, 0)))!!
        assertEquals(2, b.cores.size)
        val cores = ProcStatParser.coreUsage(a, b)
        assertEquals(80f, cores[0]!!, 0.01f)
        assertEquals(0f, cores[1]!!, 0.01f)
        assertEquals(40f, ProcStatParser.usage(a.total, b.total)!!, 0.01f)
        assertNull(ProcStatParser.usage(b.total, b.total), "no time elapsed → no reading")
        assertNull(ProcStatParser.parse("garbage\n"))
    }

    @Test
    fun sysfsFormats() {
        assertEquals(setOf(0, 1, 2, 3, 5, 7, 8), SysfsParser.cpuList("0-3,5,7-8\n"))
        assertEquals(emptySet(), SysfsParser.cpuList(null))
        assertEquals(23f, SysfsParser.percent("23 %\n"))
        assertNull(SysfsParser.percent("250"))
        assertEquals(25f, SysfsParser.kgslBusy("  250000  1000000\n")!!, 0.01f)
        assertNull(SysfsParser.kgslBusy("0 0"))
        assertEquals(680f, SysfsParser.mhz("680000000")!!, 0.01f) // Hz
        assertEquals(1200f, SysfsParser.mhz("1200000")!!, 0.01f) // kHz
        assertEquals(545f, SysfsParser.mhz("545")!!, 0.01f) // MHz
        assertEquals(850f, SysfsParser.mhz("850000")!!, 0.01f) // kHz
        assertNull(SysfsParser.mhz("0"))
    }

    @Test
    fun thermalNormalisation() {
        assertEquals(42f, ThermalParser.normalize(42_000))
        assertEquals(42f, ThermalParser.normalize(420))
        assertEquals(42f, ThermalParser.normalize(42))
        assertEquals(-5f, ThermalParser.normalize(-5_000))
        assertNull(ThermalParser.normalize(999_999), "implausible readings are dropped")
        val zones = ThermalParser.zones(listOf("cpu-1-0-usr\n" to "48200\n", "battery" to "31500", null to "40", "skin" to "n/a"))
        assertEquals(listOf(ThermalZone("cpu-1-0-usr", 48.2f), ThermalZone("battery", 31.5f), ThermalZone("zone", 40f)), zones)
    }

    @Test
    fun memInfoAndDiskStats() {
        val mem = MemInfoParser.parse(
            """
            MemTotal:       11497704 kB
            MemFree:          286832 kB
            MemAvailable:    4567890 kB
            Buffers:           12156 kB
            Cached:          4419444 kB
            SwapCached:        41000 kB
            SwapTotal:       4194300 kB
            SwapFree:        3009020 kB
            """.trimIndent(),
        )!!
        assertEquals(11497704 - 4567890L, mem.usedKb)
        assertEquals(1185280L, mem.swapUsedKb)
        assertEquals(60.27f, mem.usedPercent, 0.01f)
        // Kernels without MemAvailable: free + cached + buffers.
        assertEquals(300L, MemInfoParser.parse("MemTotal: 1000 kB\nMemFree: 100 kB\nCached: 150 kB\nBuffers: 50 kB")!!.availableKb)

        val disks = DiskStatsParser.parse(
            """
               7       0 loop0 54 0 2384 13 0 0 0 0 0 52 13 0 0 0 0 0 0
             254       0 dm-0 1200 0 89000 400 300 0 2400 100 0 500 500 0 0 0 0 0 0
               8       0 sda 145000 23000 9876543 120000 98000 45000 5432100 230000 0 180000 350000 0 0 0 0 0 0
               8       1 sda1 100 0 800 10 0 0 0 0 0 10 10 0 0 0 0 0 0
               8      16 sdb 300 0 4000 30 2 0 16 1 0 40 31 0 0 0 0 0 0
            """.trimIndent(),
        )
        assertEquals(listOf("sda", "sdb"), disks.map { it.device })
        assertEquals(DiskCounters("sda", 9876543, 5432100, 180000), disks[0])
    }

    @Test
    fun processTables() {
        val ps = ProcessTableParser.parse(
            """
            PID   PPID USER       RSS S NAME
            1        0 root     11224 S init
            892      1 system   45000 S system_server
            12345  892 u0_a234 220000 S com.whatsapp
            12399  892 u0_a234  80000 S com.whatsapp:pushservice
            13000  892 u0_i5    30000 S com.android.chrome:sandboxed_process0:org.chromium.content.app.SandboxedProcessService0:0
            """.trimIndent(),
        )
        assertEquals(5, ps.size)
        assertEquals("com.whatsapp", ps[3].packageName)
        assertEquals("com.android.chrome", ps[4].packageName)
        assertNull(ps[0].packageName, "native processes have no package")
        assertEquals(80000L, ps[3].rssKb)

        // toybox top: "S[%CPU]" is one header token over two columns; ARGS may contain spaces.
        val top = ProcessTableParser.parse(
            """
            Tasks: 754 total,   1 running, 753 sleeping,   0 stopped,   0 zombie
              Mem:  11497704K total, 11210872K used,   286832K free,    12156K buffers
             Swap:  4194300K total,  1185280K used,  3009020K free,  4419444K cached
            800%cpu  11%user   0%nice  11%sys 774%idle   0%iow   3%irq   1%sirq   0%host
              PID USER         PR  NI VIRT  RES  SHR S[%CPU] %MEM     TIME+ ARGS
             4733 shell        20   0  10G 4.0M 3.0M R 18.1   0.0   0:00.05 top -b -n 1
             1234 u0_a123      10 -10  15G 220M 150M S  3.4   1.9   2:31.40 com.example.app
            """.trimIndent(),
        )
        assertEquals(2, top.size)
        assertEquals("top -b -n 1", top[0].name)
        assertEquals(18.1f, top[0].cpuPercent)
        assertEquals("R", top[0].state)
        assertEquals(220L * 1024, top[1].rssKb)
        assertEquals("com.example.app", top[1].packageName)
    }

    @Test
    fun pidStatHandlesParenthesesInNames() {
        val stats = PidStatParser.parse(
            "12345 (com.whatsapp) S 892 892 0 0 -1 1077952832 123456 0 1234 0 5000 1500 0 0 10 -10 85 0 123456 16000000000 55000 18446744073709551615 1 1 0 0\n" +
                "777 (my (weird) app) R 1 777 0 0 -1 0 0 0 0 0 7 3 0 0 20 0 1 0 999 1000 12 0 0\n" +
                "broken line\n",
        )
        assertEquals(2, stats.size)
        assertEquals(PidStat(12345, "com.whatsapp", 'S', 892, 5000, 1500, 85, 123456, 55000), stats[0])
        assertEquals("my (weird) app", stats[1].comm)
        assertEquals(10L, stats[1].cpuTicks)
    }

    @Test
    fun batteryCurrentUnitsSignsAndPower() {
        val base = BatteryRaw(50, ChargeStatus.Discharging, PowerSource.None, BatteryHealth.Good, 345, 4100, -350_000, null, 2_500_000, 120, null, designCapacityMah = 5000)
        val s = BatteryMath.state(base)
        assertEquals(-350f, s.currentMa)
        assertFalse(s.currentNormalized)
        assertEquals(-1.435f, s.powerW!!, 0.001f)
        assertEquals(34.5f, s.temperatureC)
        assertEquals(5000, s.estimatedCapacityMah)
        assertEquals(100, s.healthPercent)

        // Vendor reporting mA with an inverted sign while discharging.
        val vendor = BatteryMath.state(base.copy(currentNowRaw = 420))
        assertEquals(-420f, vendor.currentMa)
        assertTrue(vendor.currentNormalized)

        // Charging in µA.
        assertEquals(2100f, BatteryMath.state(base.copy(status = ChargeStatus.Charging, currentNowRaw = 2_100_000)).currentMa)
        // Unavailable current falls back to the average, then to null.
        assertEquals(-300f, BatteryMath.state(base.copy(currentNowRaw = Int.MIN_VALUE.toLong(), currentAvgRaw = -300_000)).currentMa)
        val none = BatteryMath.state(base.copy(currentNowRaw = null, levelPercent = 10, voltageMv = 0))
        assertNull(none.currentMa)
        assertNull(none.powerW)
        assertNull(none.estimatedCapacityMah, "estimates need at least 20 % charge")
        assertNull(none.voltageV)

        // Once a value is only plausible in µA the unit is locked, so trickle currents stay correct.
        val d = CurrentUnitDetector()
        d.observe(-350_000)
        assertEquals(CurrentUnit.MicroAmps, d.unit)
        assertEquals(15f, BatteryMath.currentMa(15_000, ChargeStatus.Charging, d.unit)!!.first)
        val m = CurrentUnitDetector()
        m.observe(-420)
        assertEquals(CurrentUnit.MilliAmps, m.unit)
        assertEquals(-15_000f, BatteryMath.currentMa(-15_000, ChargeStatus.Discharging, m.unit)!!.first)
    }

    @Test
    fun rateMeter() {
        val r = RateMeter()
        assertNull(r.update(1000, 0))
        assertEquals(500f, r.update(1500, 1000))
        assertNull(r.update(100, 2000), "counter reset")
        assertEquals(100f, r.update(300, 4000))
    }

    @Test
    fun shellCommandsRejectInjection() {
        assertEquals("am force-stop --user 0 'com.whatsapp'", Shell.forceStop("com.whatsapp"))
        assertEquals("am kill --user 10 'com.example.app'", Shell.stopBackground("com.example.app", 10))
        assertFailsWith<IllegalArgumentException> { Shell.forceStop("com.foo; rm -rf /") }
        assertFailsWith<IllegalArgumentException> { Shell.forceStop("com.foo'bar") }
        assertFailsWith<IllegalArgumentException> { Shell.forceStop("nodots") }
        assertFailsWith<IllegalArgumentException> { Shell.stopBackground("com.a.b", -1) }
        assertEquals("pm disable --user 0 'com.example/com.example.BootReceiver'", Shell.setComponentEnabled("com.example", ".BootReceiver", enabled = false))
        assertFailsWith<IllegalArgumentException> { Shell.setComponentEnabled("com.example", "Boot\$(reboot)", enabled = false) }
        assertEquals("cmd appops set --user 0 'com.example' RUN_ANY_IN_BACKGROUND ignore", Shell.setBackgroundAllowed("com.example", allowed = false))
        assertEquals("'it'\\''s'", Shell.quote("it's"))
        assertEquals(false, Shell.parseBackgroundMode("RUN_ANY_IN_BACKGROUND: ignore; time=+2d3h ago"))
        assertEquals(true, Shell.parseBackgroundMode("RUN_ANY_IN_BACKGROUND: allow"))
        assertNull(Shell.parseBackgroundMode("Error: unknown package"))
        assertEquals("am stack remove 245", Shell.removeRootTask(245))
    }

    @Test
    fun stackListParsing() {
        val android14 = """
            RootTask id=1 bounds=[0,0][1440,3120] displayId=0 userId=0
             configuration={1.0 ?mcc?mnc [en_US] ldltr sw411dp w411dp h891dp 560dpi nrml long port finger -keyb/v/h -nav/h}
              taskId=1: com.sec.android.app.launcher/com.android.quickstep.RecentsActivity bounds=[0,0][1440,3120] userId=0 visible=false topActivity=ComponentInfo{com.sec.android.app.launcher/com.android.quickstep.RecentsActivity}
            RootTask id=245 bounds=[0,0][1440,3120] displayId=0 userId=0
             configuration={1.0}
              taskId=245: com.whatsapp/com.whatsapp.home.ui.HomeActivity bounds=[0,0][1440,3120] userId=0 visible=true topActivity=ComponentInfo{com.whatsapp/com.whatsapp.home.ui.HomeActivity}
            RootTask id=300 bounds=[0,0][1440,3120] displayId=0 userId=0
              taskId=301: com.android.chrome/org.chromium.chrome.browser.ChromeTabbedActivity bounds=[0,0][1440,1560] userId=0 visible=true
              taskId=302: com.google.android.youtube/com.google.android.youtube.app.honeycomb.Shell${'$'}HomeActivity bounds=[0,1560][1440,3120] userId=0 visible=true
        """.trimIndent()
        val tasks = StackList.parse(android14)
        assertEquals(listOf(1, 245, 301, 302), tasks.map { it.taskId })
        assertEquals(true, tasks[1].visible)
        assertEquals(245, StackList.removableRoot(tasks, "com.whatsapp"))
        assertNull(StackList.removableRoot(tasks, "com.android.chrome"), "split-screen roots hold two apps")
        assertNull(StackList.removableRoot(tasks, "com.unknown.app"))

        val android10 = """
            Stack id=0 bounds=[0,0][1080,2280] displayId=0 userId=0
              configuration={1.0}
              taskId=4: com.android.launcher3/com.android.launcher3.Launcher bounds=[0,0][1080,2280] userId=0 visible=true
            Stack id=12 bounds=[0,0][1080,2280] displayId=0 userId=0
              taskId=55: com.android.chrome/org.chromium.chrome.browser.ChromeTabbedActivity bounds=[0,0][1080,2280] userId=0 visible=false
        """.trimIndent()
        assertEquals(12, StackList.removableRoot(StackList.parse(android10), "com.android.chrome"))
    }

    @Test
    fun controlPolicy() {
        val own = "com.aura.launcher"
        assertEquals(ControlVerdict.Refused("self"), ControlPolicy.check(ControlAction.ForceStop, own, own, false))
        assertEquals(ControlVerdict.Refused("critical"), ControlPolicy.check(ControlAction.ForceStop, "com.android.systemui", own, true))
        assertEquals(ControlVerdict.Refused("critical"), ControlPolicy.check(ControlAction.StopBackground, "com.android.providers.media", own, true))
        assertEquals(ControlVerdict.Warn("system_app"), ControlPolicy.check(ControlAction.DisableStartup, "com.samsung.android.weather", own, true))
        assertEquals(ControlVerdict.Warn("default_app"), ControlPolicy.check(ControlAction.ForceStop, "com.google.android.inputmethod.latin", own, false, setOf("com.google.android.inputmethod.latin")))
        assertEquals(ControlVerdict.Warn("force_stop"), ControlPolicy.check(ControlAction.ForceStop, "com.example.game", own, false))
        assertEquals(ControlVerdict.Allowed, ControlPolicy.check(ControlAction.StopBackground, "com.example.game", own, false))
        assertEquals(ControlVerdict.Refused("invalid"), ControlPolicy.check(ControlAction.EndTask, "x; reboot", own, false))
    }
}
