package com.aura.core.assistant.nlu

import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile

enum class StatusTopic { Battery, Memory, Storage, Temperature, Network, Cpu, Overview }

enum class FileKind { Image, Video, Audio, Document, Archive, Apk, Download, Any }

/** [Old]: untouched for a month or more. */
enum class TimeRange { Today, Yesterday, ThisWeek, LastWeek, ThisMonth, Recent, Old }

/** Android settings screens Luma can open (mapped to Settings.Panel / Settings.ACTION_* on device). */
enum class SystemPanel {
    Settings, Wifi, Bluetooth, Internet, MobileData, Display, Sound, Battery, Storage, Apps, Notifications,
    Location, Security, Accessibility, DateTime, Language, Nfc, Developer, About, DefaultApps,
}

/** What the user asked for, before resolving names against device data. */
sealed interface Intent {
    /** [orPlay]: said with a verb that also means "play" ("شغل فيروز"), so it may be music instead of an app. */
    data class OpenApp(val query: String, val orPlay: Boolean = false) : Intent
    data class Navigate(val destination: AuraDestination) : Intent
    data class OpenPanel(val panel: SystemPanel) : Intent
    data class Tool(val tool: QuickToolId, val on: Boolean? = null) : Intent
    /** [via]: the app to call with ("call mom on WhatsApp"), null for an ordinary phone call. */
    data class Call(val who: String, val speaker: Boolean = false, val via: String? = null, val video: Boolean = false) : Intent
    /** [via]: the app named for it ("on WhatsApp"); null means a plain SMS. */
    data class Message(val who: String?, val body: String?, val via: String? = null) : Intent
    data class FindContact(val who: String) : Intent
    data class FindFiles(val query: String?, val kind: FileKind, val range: TimeRange?) : Intent
    data class DeleteFiles(val query: String?, val kind: FileKind, val range: TimeRange?) : Intent
    data class Timer(val seconds: Int, val label: String? = null) : Intent
    /** [on]: the words naming its days, when some were said ("every weekday", "tomorrow"). */
    data class Alarm(val hour: Int, val minute: Int, val label: String? = null, val on: String? = null) : Intent
    data class Status(val topic: StatusTopic) : Intent
    data class Theme(val query: String) : Intent
    data class DarkMode(val dark: Boolean?) : Intent
    data class Performance(val profile: PerformanceProfile) : Intent
    data class CloseApp(val query: String, val force: Boolean) : Intent
    /** [inApp]: the app to search inside ("cats on YouTube"), filled in by the planner. */
    data class Search(val query: String, val inApp: String? = null) : Intent
    /**
     * Directions to a place in the maps app; [walking] for on foot, otherwise driving. [orApp]: said
     * with words that also open apps ("take me to YouTube"). [via]: the maps app to use.
     */
    data class Directions(val place: String, val walking: Boolean = false, val orApp: Boolean = false, val via: String? = null) : Intent
    data object Cleanup : Intent
    data object Greeting : Intent
    data object Thanks : Intent
    data object Goodbye : Intent
    data object Help : Intent
    data object WhoAreYou : Intent
    data object TimeNow : Intent
    data object DateToday : Intent
    data object Cancel : Intent
    data object Confirm : Intent
    data object Deny : Intent
    data object Undo : Intent
    data class Unknown(val text: String) : Intent
}

enum class VolumeStream { Media, Ring, Notification, Alarm }

enum class RingerMode { Normal, Vibrate, Silent }

enum class MediaCommand { Play, Pause, Next, Previous }

/** Phone settings that are simply on or off. */
enum class DeviceSwitch { Wifi, Bluetooth, MobileData, AirplaneMode, Location, AutoRotate, BatterySaver, Hotspot, Nfc }

/**
 * Everyday requests Luma carries out herself, without a language model: reminders, notes, the
 * calendar, sound and screen, music, messages, notifications, the weather. Free text ("call the
 * dentist tomorrow at 10") keeps the user's own spelling; times inside it are read by the planner.
 */
sealed interface Everyday : Intent {
    /** Requests that hold the user's own words restore them through this. */
    fun mapText(f: (String) -> String): Everyday = this

    data class Remind(val body: String?) : Everyday {
        override fun mapText(f: (String) -> String) = copy(body = body?.let(f))
    }
    data object Reminders : Everyday
    data class CancelReminder(val about: String?, val all: Boolean = false) : Everyday

    data class AddNote(val text: String?) : Everyday {
        override fun mapText(f: (String) -> String) = copy(text = text?.let(f))
    }
    data class FindNotes(val about: String?) : Everyday
    data class DeleteNote(val about: String?) : Everyday

    /** [days]: the words naming the day or days ("tomorrow", "this week"); [next]: only the next one. */
    /** Lists ("my shopping list") are notes with entries; a null [list] means the one there is. */
    data class AddToList(val items: String?, val list: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(items = items?.let(f), list = list?.let(f))
    }
    data class RemoveFromList(val item: String, val list: String? = null) : Everyday
    data class ShowList(val list: String? = null) : Everyday
    data class ClearList(val list: String? = null) : Everyday

    data class Agenda(val days: String?, val about: String? = null, val next: Boolean = false) : Everyday
    data class AddEvent(val what: String?, val time: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(what = what?.let(f), time = time?.let(f))
    }

    /** An exact [percent], or a [change] up or down in points. */
    data class Volume(val stream: VolumeStream, val percent: Int? = null, val change: Int? = null) : Everyday
    data class Brightness(val percent: Int? = null, val change: Int? = null) : Everyday
    data class Ringer(val mode: RingerMode) : Everyday
    data class Switch(val what: DeviceSwitch, val on: Boolean) : Everyday
    /** "is the wifi on?" */
    data class SwitchState(val what: DeviceSwitch) : Everyday
    /** Android's power menu, where the user restarts the phone or turns it off. */
    data object PowerMenu : Everyday
    data class ScreenTimeout(val seconds: Int) : Everyday

    data class Media(val command: MediaCommand) : Everyday
    data object NowPlaying : Everyday
    /** [query] may end in the app's name ("Fairuz on Spotify"); null plays whatever the music app suggests. */
    data class Play(val query: String?) : Everyday {
        override fun mapText(f: (String) -> String) = copy(query = query?.let(f))
    }

    data class Calculate(val expression: String) : Everyday
    /** "5 miles in km" */
    data class Convert(val text: String) : Everyday
    data class TimeIn(val place: String) : Everyday {
        override fun mapText(f: (String) -> String) = copy(place = f(place))
    }
    /** How long until a holiday, a date or something on the calendar. */
    data class DaysUntil(val what: String) : Everyday {
        override fun mapText(f: (String) -> String) = copy(what = f(what))
    }
    data class WebSearch(val query: String) : Everyday {
        override fun mapText(f: (String) -> String) = copy(query = f(query))
    }
    /** [about]: what a yes-or-no question asks: "rain", "cold" (do I need a jacket) or "sun" (sunscreen). */
    data class Weather(val place: String?, val day: String? = null, val about: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(place = place?.let(f))
    }

    data class Notifications(val app: String? = null) : Everyday
    data class ClearNotifications(val app: String? = null) : Everyday
    data class Reply(val who: String?, val text: String?) : Everyday {
        override fun mapText(f: (String) -> String) = copy(who = who?.let(f), text = text?.let(f))
    }
    data class ReadMessages(val who: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(who = who?.let(f))
    }
    data class Email(val to: String?, val subject: String? = null, val body: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(to = to?.let(f), subject = subject?.let(f), body = body?.let(f))
    }
    /** The newest photo, screenshot, video or file ([kind], [query]) to someone, through an app ([via]). */
    data class SendFile(val kind: FileKind, val query: String?, val to: String?, val via: String? = null) : Everyday {
        override fun mapText(f: (String) -> String) = copy(query = query?.let { if (it == SCREENSHOT) it else f(it) }, to = to?.let(f), via = via?.let(f))

        companion object {
            /** The [query] that stands for screenshots, whatever the user called them. */
            const val SCREENSHOT = "screenshot"
        }
    }
    data object MissedCalls : Everyday

    /** "the nearest pharmacy": places of a kind on the map. */
    data class Nearby(val what: String) : Everyday {
        override fun mapText(f: (String) -> String) = copy(what = f(what))
    }

    /** "wake me up in half an hour" */
    data class WakeIn(val seconds: Int) : Everyday
    data class TakePhoto(val video: Boolean = false, val selfie: Boolean = false) : Everyday
    /** The clock app's alarms or timers: say the next one, show them all, or stop one. */
    data class Clock(val timers: Boolean, val action: ClockAction) : Everyday
    /** The day ahead, or ([missed]) what came in while the user was away. */
    data class Briefing(val missed: Boolean = false) : Everyday
}

enum class ClockAction { Next, Show, Cancel }
