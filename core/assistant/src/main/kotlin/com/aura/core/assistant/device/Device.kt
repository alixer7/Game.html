package com.aura.core.assistant.device

import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.agent.Repeat
import java.time.LocalDate
import java.time.ZonedDateTime

/**
 * What Luma can know about the device right now. Every field is nullable: a value the platform does
 * not expose stays null and is reported as unavailable — it is never estimated or invented.
 */
data class DeviceSnapshot(
    val batteryPercent: Int? = null,
    val charging: Boolean? = null,
    val batteryTempC: Float? = null,
    /** From BatteryManager.computeChargeTimeRemaining(); null when the system gives no estimate. */
    val chargeMinutesRemaining: Int? = null,
    val memUsedBytes: Long? = null,
    val memTotalBytes: Long? = null,
    val storageFreeBytes: Long? = null,
    val storageTotalBytes: Long? = null,
    val network: NetworkKind? = null,
    val networkDetail: String? = null,
    /** Whole-device CPU load; usually null on Android 8+ where /proc/stat is not readable by apps. */
    val cpuLoadPercent: Int? = null,
    val cpuCores: Int? = null,
    val thermal: ThermalLevel? = null,
) {
    val memUsedPercent: Int? get() = if (memUsedBytes != null && memTotalBytes != null && memTotalBytes > 0) (memUsedBytes * 100 / memTotalBytes).toInt() else null
    val storageUsedPercent: Int? get() = if (storageFreeBytes != null && storageTotalBytes != null && storageTotalBytes > 0) ((storageTotalBytes - storageFreeBytes) * 100 / storageTotalBytes).toInt() else null
}

enum class NetworkKind { None, Wifi, Cellular, Ethernet, Vpn, Other }

/** Mirrors PowerManager.THERMAL_STATUS_* (API 29+). */
enum class ThermalLevel { None, Light, Moderate, Severe, Critical, Emergency, Shutdown }

data class AppRef(
    val packageName: String,
    val label: String,
    /** Other names it goes by: Aura's own label for it, its name in English and Arabic. */
    val altLabels: List<String> = emptyList(),
    /** True when the app currently has a task or running process that Aura can see. */
    val running: Boolean = false,
    /** The launcher entry, for apps with more than one (a phone app that also lists "Contacts"). */
    val activity: String? = null,
)

data class PhoneRef(val number: String, val type: PhoneType = PhoneType.Other, val primary: Boolean = false)

enum class PhoneType { Mobile, Home, Work, Other }

data class ContactRef(
    val id: Long,
    val name: String,
    val phones: List<PhoneRef>,
    val nicknames: List<String> = emptyList(),
    val starred: Boolean = false,
)

data class FileRef(val path: String, val name: String, val sizeBytes: Long, val modifiedMs: Long, val mime: String? = null)

data class FileQuery(
    val nameContains: String?,
    val kind: FileKind,
    val modifiedAfterMs: Long? = null,
    val modifiedBeforeMs: Long? = null,
    val limit: Int = 500,
)

data class ThemeRef(val id: String, val names: List<String>)

/** A calendar event. An all-day one runs from midnight to midnight. */
data class EventRef(val title: String, val start: ZonedDateTime, val end: ZonedDateTime, val allDay: Boolean = false, val place: String? = null)

/** One of Luma's own reminders. [at] is when it is due next, also for one that comes back every [repeat]. */
data class ReminderRef(val id: Int, val text: String, val at: ZonedDateTime, val repeat: Repeat? = null)

/** One of Luma's own notes. */
data class NoteRef(val id: Int, val text: String, val created: ZonedDateTime)

/** A notification on the shade; [key] finds it again. */
data class NotificationRef(val key: String, val app: String, val title: String, val text: String, val canReply: Boolean, val at: ZonedDateTime)

/** A text message or a chat notification. [with]: the other person; [via]: the app, null for SMS. */
data class MessageRef(val with: String, val text: String, val at: ZonedDateTime, val outgoing: Boolean = false, val unread: Int = 0, val via: String? = null)

enum class CallKind { Incoming, Outgoing, Missed, Rejected, Other }

data class CallRef(val who: String, val kind: CallKind, val at: ZonedDateTime, val seconds: Int = 0)

/** What is playing, as the media app reports it. */
data class SongRef(val title: String, val artist: String?, val app: String?, val playing: Boolean)

enum class Sky { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Thunder }

data class DayWeather(val date: LocalDate, val minC: Double, val maxC: Double, val sky: Sky)

/** The weather now and the coming days at [place] (null: where the user is). */
data class WeatherRef(
    val place: String?,
    val temperatureC: Double,
    val feelsLikeC: Double?,
    val windKmh: Double?,
    val sky: Sky,
    val isDay: Boolean,
    val days: List<DayWeather>,
    /** Celsius and km/h, else Fahrenheit and mph. */
    val metric: Boolean = true,
)

/** A lookup that may be refused because the user has not granted the needed permission. */
sealed interface Lookup<out T> {
    data class Ok<T>(val items: List<T>) : Lookup<T>
    data class PermissionMissing(val capability: String) : Lookup<Nothing>
}

/** Forecasts come from an online service: it is only asked once the user [allowed] it, and needs a place. */
data class WeatherAccess(val allowed: Boolean = true, val hasPlace: Boolean = true)

/**
 * Read-only access to device data used to resolve names in commands. Implemented on Android with
 * PackageManager/UsageStats (apps), ContactsContract (contacts) and MediaStore (files). Results stay
 * on the device; only what the user consented to is ever shared with an external provider.
 */
interface DeviceDirectory {
    fun apps(): List<AppRef>
    fun contacts(): Lookup<ContactRef>
    fun files(query: FileQuery): Lookup<FileRef>
    fun themes(): List<ThemeRef>
    fun snapshot(): DeviceSnapshot

    /** Luma's reminders and notes, to find the one meant by "cancel my reminder about the dentist". */
    fun reminders(): List<ReminderRef> = emptyList()
    fun notes(): List<NoteRef> = emptyList()

    /** What is on the notification shade, newest first ("reply to Khaled"). */
    fun notifications(): Lookup<NotificationRef> = Lookup.Ok(emptyList())

    /** Calendar events of the coming [days], soonest first ("an hour before my dentist appointment"). */
    fun events(days: Int): Lookup<EventRef> = Lookup.Ok(emptyList())

    /** What asking for the weather would need first. */
    fun weather(): WeatherAccess = WeatherAccess()
}
