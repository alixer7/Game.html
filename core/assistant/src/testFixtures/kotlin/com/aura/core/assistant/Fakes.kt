package com.aura.core.assistant

import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.DeviceSnapshot
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NetworkKind
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.ThemeRef
import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.device.WeatherAccess
import com.aura.core.assistant.exec.ActionHandler
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.plan.Action
import java.time.Clock
import java.time.Instant
import java.time.ZoneId
import java.time.ZoneOffset

/** 2026-12-18 10:30 UTC. */
val BASE_MS: Long = Instant.parse("2026-12-18T10:30:00Z").toEpochMilli()

const val HOUR = 3_600_000L
const val DAY = 24 * HOUR

class MutableClock(var ms: Long = BASE_MS, private val zone: ZoneId = ZoneOffset.UTC) : Clock() {
    override fun getZone(): ZoneId = zone
    override fun withZone(zone: ZoneId): Clock = MutableClock(ms, zone)
    override fun instant(): Instant = Instant.ofEpochMilli(ms)
    override fun millis(): Long = ms
}

class FakeDirectory : DeviceDirectory {
    var apps = listOf(
        AppRef("com.whatsapp", "WhatsApp"),
        AppRef("com.sec.android.app.camera", "Camera"),
        AppRef("com.google.android.apps.maps", "Maps"),
        AppRef("com.samsung.android.app.notes", "Samsung Notes"),
        AppRef("com.google.android.keep", "Keep Notes"),
        AppRef("com.sec.android.gallery3d", "Gallery"),
        AppRef("com.spotify.music", "Spotify", running = true),
        AppRef("com.android.chrome", "Chrome", running = true),
    )

    var contacts: Lookup<ContactRef> = Lookup.Ok(
        listOf(
            ContactRef(1, "Mom ❤", listOf(PhoneRef("+15550001", PhoneType.Mobile))),
            ContactRef(2, "Sara Ahmed", listOf(PhoneRef("+15550002", PhoneType.Mobile))),
            ContactRef(3, "Sara Ali", listOf(PhoneRef("+15550003", PhoneType.Mobile))),
            ContactRef(4, "Omar", listOf(PhoneRef("+15550004", PhoneType.Mobile), PhoneRef("+15550005", PhoneType.Work))),
            ContactRef(5, "خالد", listOf(PhoneRef("+966500000002", PhoneType.Mobile))),
            ContactRef(6, "Lina", emptyList()),
            ContactRef(7, "John Smith", listOf(PhoneRef("+15550007", PhoneType.Mobile), PhoneRef("+15550008", PhoneType.Home, primary = true))),
        ),
    )

    var files = listOf(
        FileRef("/storage/emulated/0/Pictures/Screenshots/Screenshot_20261217-101500.png", "Screenshot_20261217-101500.png", 800_000, BASE_MS - DAY - 15 * 60_000, "image/png"),
        FileRef("/storage/emulated/0/Pictures/Screenshots/Screenshot_20261217-201500.png", "Screenshot_20261217-201500.png", 1_200_000, BASE_MS - 14 * HOUR - 15 * 60_000, "image/png"),
        FileRef("/storage/emulated/0/DCIM/Camera/IMG_20261217_120000.jpg", "IMG_20261217_120000.jpg", 3_000_000, BASE_MS - DAY + HOUR + 30 * 60_000, "image/jpeg"),
        FileRef("/storage/emulated/0/Pictures/Screenshots/Screenshot_20261218-090000.png", "Screenshot_20261218-090000.png", 900_000, BASE_MS - 90 * 60_000, "image/png"),
        FileRef("/storage/emulated/0/Documents/tax-2026.pdf", "tax-2026.pdf", 200_000, BASE_MS - 3 * DAY, "application/pdf"),
        FileRef("/storage/emulated/0/Download/song.mp3", "song.mp3", 5_000_000, BASE_MS - 10 * DAY, "audio/mpeg"),
    )
    var filesAllowed = true
    val fileQueries = mutableListOf<FileQuery>()

    var snapshot = DeviceSnapshot(
        batteryPercent = 76, charging = true, batteryTempC = 33.4f, chargeMinutesRemaining = 42,
        memUsedBytes = 6L shl 30, memTotalBytes = 12L shl 30,
        storageFreeBytes = 100L shl 30, storageTotalBytes = 512L shl 30,
        network = NetworkKind.Wifi, cpuLoadPercent = null, cpuCores = 8, thermal = ThermalLevel.None,
    )

    var themeRefs = listOf(
        ThemeRef("aura.pearl", listOf("Aura Pearl")),
        ThemeRef("aura.obsidian", listOf("Aura Obsidian")),
        ThemeRef("aura.aurora", listOf("Aura Aurora")),
        ThemeRef("aura.organic", listOf("Aura Organic")),
        ThemeRef("aura.crystal", listOf("Aura Crystal")),
        ThemeRef("aura.living_world", listOf("Aura Living World")),
    )

    var reminders: List<ReminderRef> = emptyList()
    var notes: List<NoteRef> = emptyList()
    var notifications: Lookup<NotificationRef> = Lookup.Ok(emptyList())
    var events: Lookup<EventRef> = Lookup.Ok(emptyList())
    var weather = WeatherAccess()

    override fun reminders() = reminders
    override fun notes() = notes
    override fun notifications() = notifications
    override fun events(days: Int) = events
    override fun weather() = weather
    override fun apps() = apps
    override fun contacts() = contacts
    override fun themes() = themeRefs
    override fun snapshot() = snapshot

    override fun files(query: FileQuery): Lookup<FileRef> {
        fileQueries += query
        if (!filesAllowed) return Lookup.PermissionMissing("storage.read")
        val out = files.filter { f ->
            val mime = f.mime.orEmpty()
            val kindOk = when (query.kind) {
                FileKind.Image -> mime.startsWith("image/")
                FileKind.Video -> mime.startsWith("video/")
                FileKind.Audio -> mime.startsWith("audio/")
                FileKind.Document -> mime == "application/pdf" || mime.startsWith("text/")
                FileKind.Archive -> mime.contains("zip")
                FileKind.Apk -> f.name.endsWith(".apk")
                FileKind.Download -> f.path.contains("/Download/")
                FileKind.Any -> true
            }
            kindOk && (query.nameContains == null || f.name.contains(query.nameContains, ignoreCase = true)) &&
                (query.modifiedAfterMs == null || f.modifiedMs >= query.modifiedAfterMs) &&
                (query.modifiedBeforeMs == null || f.modifiedMs < query.modifiedBeforeMs)
        }
        return Lookup.Ok(out.take(query.limit))
    }
}

class RecordingHandler(var respond: (Action) -> ActionResult = { ActionResult.Done() }) : ActionHandler {
    val executed = mutableListOf<Action>()

    override suspend fun execute(action: Action): ActionResult {
        executed += action
        return respond(action)
    }
}
