package com.aura.core.monitor

import com.aura.core.monitor.ForegroundServiceEvents.Event as FgsEvent
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

class ServicesTest {
    private val fullDump = """
        ACTIVITY MANAGER SERVICES (dumpsys activity services)
          User 0 active services:
          * ServiceRecord{a1b2c3 u0 com.google.android.gms/.chimera.PersistentDirectBootAwareApiService}
            intent={act=com.google.android.gms.chimera.PersistentDirectBootAwareApiService pkg=com.google.android.gms}
            packageName=com.google.android.gms
            processName=com.google.android.gms.persistent
            app=ProcessRecord{d4e5f6 2345:com.google.android.gms.persistent/u0a123}
            isForeground=false foregroundId=0 types=0x00000000 foregroundNoti=null
            createTime=-1h2m3s4ms startingBgTimeout=--
            startRequested=false delayedStop=false stopIfKilled=false callStart=false lastStartId=0
            Bindings:
            * IntentBindRecord{1a2b3c create}:
              intent={act=com.google.android.gms.chimera.PersistentDirectBootAwareApiService}
            * IntentBindRecord{4d5e6f}:
              intent={cmp=com.google.android.gms/.chimera.PersistentDirectBootAwareApiService}
          * ServiceRecord{77aa11 u0 com.spotify.music/com.spotify.mobile.android.service.SpotifyService c:com.spotify.music}
            app=ProcessRecord{88bb22 6789:com.spotify.music/u0a301}
            isForeground=true foregroundId=17 types=0x00000002 foregroundNoti=Notification(channel=playback)
            createTime=-25m10s startingBgTimeout=--
            startRequested=true delayedStop=false stopIfKilled=false callStart=true lastStartId=3

          User 10 active services:
          * ServiceRecord{99cc33 u10 com.example.mail/.sync.SyncService}
            app=ProcessRecord{aa0011 7001:com.example.mail/u10a88}
            isForeground=false foregroundId=0
            createTime=-12s34ms startingBgTimeout=+9s966ms
            startRequested=true

          Pending services:
          * ServiceRecord{bb2244 u0 com.example.game/.PushService}
            app=null
          Restarting services:
          * ServiceRecord{cc3355 u0 com.example.news/.FeedService}
            app=null
            createTime=-3m
          Connection bindings to services:
          * ConnectionRecord{dd4466 u0 CR com.google.android.gms/.chimera.PersistentDirectBootAwareApiService:@e1}
    """.trimIndent()

    @Test fun readsOnlyActiveServicesWithTheirFacts() {
        val list = ServiceDump.parse(fullDump)
        assertEquals(listOf("com.google.android.gms", "com.spotify.music", "com.example.mail"), list.map { it.packageName })
        val gms = list[0]
        assertEquals("com.google.android.gms.chimera.PersistentDirectBootAwareApiService", gms.className)
        assertEquals("chimera.PersistentDirectBootAwareApiService", gms.shortName)
        assertEquals(2345, gms.pid)
        assertEquals("com.google.android.gms.persistent", gms.processName)
        assertEquals(2, gms.bindings)
        assertFalse(gms.foreground)
        assertFalse(gms.startRequested)
        assertEquals(3_723_004L, gms.runningForMs)
        val spotify = list[1]
        assertTrue(spotify.foreground)
        assertTrue(spotify.startRequested)
        assertEquals(25 * 60_000L + 10_000L, spotify.runningForMs)
        assertEquals("com.spotify.music/com.spotify.mobile.android.service.SpotifyService", spotify.component)
        val mail = list[2]
        assertEquals(10, mail.userId)
        assertEquals(12_034L, mail.runningForMs)
    }

    @Test fun readsTheGrepReducedDump() {
        val reduced = fullDump.lineSequence().filter { line ->
            Regex("services:$|ServiceRecord\\{|isForeground=|app=|createTime=|startRequested=|IntentBindRecord\\{").containsMatchIn(line)
        }.joinToString("\n")
        assertEquals(ServiceDump.parse(fullDump), ServiceDump.parse(reduced))
    }

    @Test fun durationsFollowFormatDuration() {
        assertEquals(-3_723_004L, ServiceDump.parseDuration("-1h2m3s4ms"))
        assertEquals(5_000L, ServiceDump.parseDuration("+5s"))
        assertEquals(-12L, ServiceDump.parseDuration("-12ms"))
        assertEquals(-(86_400_000L + 2 * 60_000L), ServiceDump.parseDuration("-1d2m"))
        assertNull(ServiceDump.parseDuration("--"))
        assertNull(ServiceDump.parseDuration("soon"))
        assertNull(ServiceDump.parseDuration("-"))
    }

    @Test fun standbyBucketsParseAndOnlySettableOnesCanBeSet() {
        assertEquals(Shell.StandbyBucket.Active, Shell.parseStandbyBucket("10\n"))
        assertEquals(Shell.StandbyBucket.Restricted, Shell.parseStandbyBucket("45"))
        assertEquals(Shell.StandbyBucket.Exempted, Shell.parseStandbyBucket("5"))
        assertEquals(Shell.StandbyBucket.Rare, Shell.parseStandbyBucket("rare"))
        assertNull(Shell.parseStandbyBucket("Unknown package"))
        assertNull(Shell.parseStandbyBucket(null))
        assertEquals("am get-standby-bucket --user 0 'com.example.game'", Shell.getStandbyBucket("com.example.game"))
        assertFailsWith<IllegalArgumentException> { Shell.setStandbyBucket("com.example.game", Shell.StandbyBucket.Exempted) }
    }

    @Test fun stopServiceValidatesAndQuotes() {
        assertEquals("am stop-service --user 0 'com.spotify.music/com.spotify.music.Player'", Shell.stopService("com.spotify.music/.Player"))
        assertEquals("am stop-service --user 10 'com.example.mail/com.example.mail.sync.SyncService'", Shell.stopService("com.example.mail/com.example.mail.sync.SyncService", 10))
        assertFailsWith<IllegalArgumentException> { Shell.stopService("com.example/.A; reboot") }
        assertFailsWith<IllegalArgumentException> { Shell.stopService("nope") }
        assertTrue(Shell.servicesDump().startsWith("dumpsys activity services | grep -E "))
    }

    @Test fun foregroundServiceEventsFoldIntoRunningApps() {
        val e = ForegroundServiceEvents
        val uses = e.fold(sequenceOf(
            FgsEvent("com.spotify.music", "Player", e.START, 1_000),
            FgsEvent("com.example.fit", "Tracker", e.START, 2_000),
            FgsEvent("com.example.fit", "Tracker", e.STOP, 3_000),
            FgsEvent("com.example.nav", "Guide", e.STOP, 3_500),
            FgsEvent("com.spotify.music", "Download", e.START, 4_000),
            FgsEvent("com.spotify.music", "Download", e.STOP, 5_000),
        ))
        assertEquals(listOf("com.spotify.music", "com.example.fit"), uses.map { it.packageName })
        assertTrue(uses[0].active)
        assertEquals(setOf("Player"), uses[0].running)
        assertEquals(2, uses[0].starts)
        assertFalse(uses[1].active)
        assertEquals(3_000L, uses[1].lastStopMs)
    }

    @Test fun startupFactsStayFactual() {
        assertTrue(StartupFacts(2, 1, null, null).startsAtBoot)
        assertFalse(StartupFacts(2, 0, true, null).startsAtBoot)
        assertFalse(StartupFacts(1, 1, false, null).startsAtBoot)
        assertTrue(StartupFacts(1, 1, true, Shell.StandbyBucket.Restricted).restricted)
        assertEquals(ControlVerdict.Warn("system_app"), ControlPolicy.check(ControlAction.StopService, "com.google.android.gms", "com.aura.launcher", true))
    }
}

class StartupFactsBatchTest {
    @Test fun batchesAppsIntoOneScriptAndParsesEachSection() {
        val script = Shell.startupFacts(listOf("com.example.a", "com.example.b", "com.example.a"), 0)
        assertEquals(2, Regex("am get-standby-bucket").findAll(script).count())
        assertTrue(script.contains("'com.example.b'"))
        assertFailsWith<IllegalArgumentException> { Shell.startupFacts(listOf("com.example.a; reboot")) }
        val out = """
            @@AURA_SECTION@@com.example.a
            RUN_ANY_IN_BACKGROUND: ignore; time=+2d3h ago
            45
            @@AURA_SECTION@@com.example.b
            No operations.
            10
            @@AURA_SECTION@@com.example.c
            Unknown package: com.example.c
        """.trimIndent()
        val facts = Shell.parseStartupFacts(out)
        assertEquals(false to Shell.StandbyBucket.Restricted, facts["com.example.a"])
        assertEquals(true to Shell.StandbyBucket.Active, facts["com.example.b"])
        assertEquals(null to null, facts["com.example.c"])
    }
}

class ScreenTimeTest {
    private val day = 86_400_000L
    private fun ev(p: String, t: Int, ms: Long) = ScreenTime.Event(p, t, ms)

    @Test fun countsForegroundIntervalsSplitAcrossMidnight() {
        val starts = longArrayOf(0, day)
        val r = ScreenTime.fold(sequenceOf(
            ev("maps", ScreenTime.PAUSED, 60_000), // was already in front when the range began
            ev("chat", ScreenTime.RESUMED, 120_000),
            ev("chat", ScreenTime.PAUSED, 180_000),
            ev("video", ScreenTime.RESUMED, day - 30_000),
            ev("video", ScreenTime.PAUSED, day + 90_000),
            ev("chat", ScreenTime.RESUMED, day + 100_000),
            ev("chat", ScreenTime.RESUMED, day + 110_000), // second activity of the same app
            ev("chat", ScreenTime.STOPPED, day + 160_000),
        ), starts, endMs = day + 200_000)
        assertEquals(60_000L, r.perDay[0]["maps"])
        assertEquals(60_000L, r.perDay[0]["chat"])
        assertEquals(30_000L, r.perDay[0]["video"])
        assertEquals(90_000L, r.perDay[1]["video"])
        assertEquals(60_000L, r.perDay[1]["chat"])
        assertEquals(2, r.opens["chat"])
        assertEquals(1, r.opens["video"])
        assertEquals(120_000L, r.total("chat"))
        assertEquals(listOf(150_000L, 150_000L), r.dayTotals())
    }

    @Test fun screenOffClosesAndTheOpenAppCountsUntilNow() {
        val r = ScreenTime.fold(sequenceOf(
            ev("game", ScreenTime.RESUMED, 1_000),
            ev("android", ScreenTime.SCREEN_NON_INTERACTIVE, 61_000),
            ev("game", ScreenTime.PAUSED, 65_000), // after the screen was already off
            ev("notes", ScreenTime.RESUMED, 100_000),
        ), longArrayOf(0), endMs = 130_000)
        assertEquals(60_000L, r.perDay[0]["game"])
        assertEquals(30_000L, r.perDay[0]["notes"])
        assertEquals(130_000L, r.lastUsed["notes"])
    }

    @Test fun switchingAppsClosesThePreviousOneAndIgnoredAppsDoNotCount() {
        val r = ScreenTime.fold(sequenceOf(
            ev("a", ScreenTime.RESUMED, 0),
            ev("launcher", ScreenTime.RESUMED, 10_000),
            ev("b", ScreenTime.RESUMED, 20_000),
            ev("a", ScreenTime.PAUSED, 25_000), // late pause after b took over: already closed
        ), longArrayOf(0), endMs = 30_000, ignore = setOf("launcher"))
        assertEquals(10_000L, r.perDay[0]["a"])
        assertEquals(10_000L, r.perDay[0]["b"])
        assertEquals(1, r.opens["a"])
        assertNull(r.perDay[0]["launcher"])
    }
}
