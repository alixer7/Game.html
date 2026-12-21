package com.aura.core.assistant.nlu

import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile

enum class StatusTopic { Battery, Memory, Storage, Temperature, Network, Cpu, Overview }

enum class FileKind { Image, Video, Audio, Document, Archive, Apk, Download, Any }

enum class TimeRange { Today, Yesterday, ThisWeek, LastWeek, ThisMonth, Recent }

/** Android settings screens Luma can open (mapped to Settings.Panel / Settings.ACTION_* on device). */
enum class SystemPanel {
    Settings, Wifi, Bluetooth, Internet, MobileData, Display, Sound, Battery, Storage, Apps, Notifications,
    Location, Security, Accessibility, DateTime, Language, Nfc, Developer, About, DefaultApps,
}

/** What the user asked for, before resolving names against device data. */
sealed interface Intent {
    data class OpenApp(val query: String) : Intent
    data class Navigate(val destination: AuraDestination) : Intent
    data class OpenPanel(val panel: SystemPanel) : Intent
    data class Tool(val tool: QuickToolId, val on: Boolean? = null) : Intent
    data class Call(val who: String) : Intent
    /** [via]: the app named for it ("on WhatsApp"); null means a plain SMS. */
    data class Message(val who: String?, val body: String?, val via: String? = null) : Intent
    data class FindContact(val who: String) : Intent
    data class FindFiles(val query: String?, val kind: FileKind, val range: TimeRange?) : Intent
    data class DeleteFiles(val query: String?, val kind: FileKind, val range: TimeRange?) : Intent
    data class Timer(val seconds: Int, val label: String? = null) : Intent
    data class Alarm(val hour: Int, val minute: Int, val label: String? = null) : Intent
    data class Status(val topic: StatusTopic) : Intent
    data class Theme(val query: String) : Intent
    data class DarkMode(val dark: Boolean?) : Intent
    data class Performance(val profile: PerformanceProfile) : Intent
    data class CloseApp(val query: String, val force: Boolean) : Intent
    /** [inApp]: the app to search inside ("cats on YouTube"), filled in by the planner. */
    data class Search(val query: String, val inApp: String? = null) : Intent
    /** Directions to a place in the maps app; [walking] for on foot, otherwise driving. */
    data class Directions(val place: String, val walking: Boolean = false) : Intent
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
