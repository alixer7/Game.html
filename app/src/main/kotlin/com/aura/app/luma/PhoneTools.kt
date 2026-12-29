package com.aura.app.luma

import android.accessibilityservice.AccessibilityService
import android.app.AlarmManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.net.Uri
import android.os.SystemClock
import android.provider.AlarmClock
import android.provider.MediaStore
import android.provider.Settings
import android.view.KeyEvent
import android.webkit.MimeTypeMap
import androidx.core.content.FileProvider
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentPreview
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.Report
import com.aura.core.assistant.agent.Reports
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.SongRef
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.content.ContactsRepository
import com.aura.core.system.device.Changed
import com.aura.core.system.device.PhoneSettings
import com.aura.core.system.notify.MediaHub
import com.aura.core.system.tasks.AuraAccessibilityService
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.io.File
import java.time.ZonedDateTime

/**
 * Luma's tools for the phone itself: sound, screen and switches, music, the clock, the camera,
 * mail, the web, places, files, apps and the clipboard. Each says what came of it as it can be
 * seen: music that did not start or a switch that did not move is never reported as done.
 */
class PhoneTools(
    context: Context,
    private val inApp: InAppActions,
    private val opener: AppOpener,
    private val settings: PhoneSettings,
    private val directory: DeviceDirectory,
    private val contacts: ContactsRepository,
    private val now: () -> ZonedDateTime,
    private val lang: () -> Lang,
    private val use24h: () -> Boolean,
) {
    private val app = context.applicationContext
    private val audio = app.getSystemService(AudioManager::class.java)
    private val clipboard = app.getSystemService(ClipboardManager::class.java)

    /** Whether the user was told that the accessibility service could flip switches for them; once is enough. */
    @Volatile private var tipped = false

    private fun reports() = Reports(lang(), now(), use24h())
    private fun appFor(name: String?): AppRef? = name?.let { n -> directory.apps().let { Resolvers.appNamed(n, it) ?: (Resolvers.resolveApp(n, it) as? Resolution.Found)?.item } }

    // ---- Before it runs ------------------------------------------------------------------------------ //

    fun preview(c: AgentCall): AgentPreview {
        fun ok(risk: Risk = Risk.Safe) = AgentPreview(c, risk, reports().summary(c), voiceApprovable = true)
        fun bad(why: String) = AgentPreview(c, Risk.Safe, c.tool, error = why)
        return when (c.tool) {
            // Off the network or on the map without having been asked is more than a nuisance.
            "switch_setting" -> ok(if (AgentTools.setting(c.str("setting")) in CAREFUL_SWITCHES) Risk.Sensitive else Risk.Undoable)
            "open_file" -> if (fileAt(c) == null) bad("no such file; use a path from list_files") else ok()
            "share" -> when {
                c.str("path") != null && fileAt(c) == null -> bad("no such file; use a path from list_files")
                c.str("text") == null && c.str("path") == null -> bad("give the text to share or the path of a file from list_files")
                c.str("app") != null && appFor(c.str("app")) == null -> bad("no installed app called \"${c.str("app")}\"")
                else -> ok()
            }
            "app_info" -> if (appFor(c.str("name")) == null) bad("no installed app by that name") else ok()
            "uninstall_app" -> if (appFor(c.str("name")) == null) bad("no installed app by that name") else ok(Risk.Sensitive)
            "play_media" -> if (c.str("app") != null && appFor(c.str("app")) == null) bad("no installed app called \"${c.str("app")}\"") else ok()
            "set_volume", "set_brightness", "set_screen_timeout", "set_ringer" -> ok(Risk.Undoable)
            else -> ok()
        }
    }

    // ---- Running --------------------------------------------------------------------------------------- //

    suspend fun run(c: AgentCall): ActionResult {
        val r = reports()
        return when (c.tool) {
            // Sound and screen
            "set_volume" -> {
                val stream = VolumeStream.entries.firstOrNull { it.name.equals(c.str("stream"), ignoreCase = true) } ?: VolumeStream.Media
                settings.setVolume(stream, c.int("percent"), c.change(LEVEL_STEP) ?: 0).report("notification.policy") { r.volume(stream, it) }
            }
            "set_ringer" -> settings.setRinger(RingerMode.entries.firstOrNull { it.name.equals(c.str("mode"), ignoreCase = true) } ?: RingerMode.Normal).report("notification.policy") { r.ringer(it) }
            "set_brightness" -> settings.setBrightness(c.int("percent"), c.change(LEVEL_STEP) ?: 0).report("settings.write") { r.brightness(it.percent, it.autoTurnedOff) }
            "set_screen_timeout" -> settings.setScreenTimeout((c.int("seconds") ?: 30).coerceIn(15, 3600)).report("settings.write") { r.screenTimeout(it) }
            "switch_setting" -> switch(AgentTools.setting(c.str("setting")) ?: return unknown(c), c.bool("on") == true, r)
            "check_setting" -> (AgentTools.setting(c.str("setting")) ?: return unknown(c)).let { r.switchState(it, settings.state(it)).done() }
            "power_menu" -> if (AuraAccessibilityService.perform(AccessibilityService.GLOBAL_ACTION_POWER_DIALOG)) r.powerMenu().done()
                else ActionResult.Failed(FailReason.PermissionMissing, capability = "accessibility.global_action")

            // Music
            "media" -> media(c.str("action"), r)
            "play_media" -> play(c.str("query"), appFor(c.str("app")), r)
            "now_playing" -> r.nowPlaying(MediaHub.now.value?.let { m -> SongRef(m.title, m.artist, directory.apps().firstOrNull { it.packageName == m.packageName }?.label, m.playing) }).done()

            // The clock, camera and mail
            "clock" -> clock(c.str("what") == "timers", c.str("action"), r)
            "open_camera" -> camera(c.str("mode") ?: "photo", r)
            "compose_email" -> email(c.str("to"), c.str("subject"), c.str("body"), r)

            // The web, places and files
            "web_search" -> inApp.webSearch(c.str("query").orEmpty())
            "open_url" -> inApp.openUrl(c.str("url").orEmpty())
            "find_places" -> opened(Intent(Intent.ACTION_VIEW, Uri.parse("geo:0,0?q=${Uri.encode(c.str("query"))}")), t("the map", "الخريطة"), r) { r.places(c.str("query").orEmpty()) }
            "open_file" -> {
                val f = fileAt(c) ?: return ActionResult.Failed(FailReason.NotFound, output = "no such file")
                opened(viewIntent(f) ?: return r.notOpened(f.name).failed(), f.name, r) { Report("", "Opened ${f.name}.") }
            }
            "share" -> share(c, r)

            // Apps and the clipboard
            "app_info" -> appFor(c.str("name"))?.let { a -> opened(packageIntent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, a), a.label, r) { Report("", "App info for ${a.label} is open.") } } ?: noSuchApp(c)
            "uninstall_app" -> appFor(c.str("name"))?.let { a -> opened(packageIntent(Intent.ACTION_DELETE, a), a.label, r) { Report("", "Android is asking the user to confirm uninstalling ${a.label}.") } } ?: noSuchApp(c)
            "read_clipboard" -> {
                val text = withContext(Dispatchers.Main) { runCatching { clipboard.primaryClip?.getItemAt(0)?.coerceToText(app)?.toString() }.getOrNull() }
                ActionResult.Done(output = text?.take(2000)?.let { "On the clipboard: $it" } ?: "The clipboard is empty, or Android hides it because Aura is not in front.")
            }
            "copy_text" -> {
                withContext(Dispatchers.Main) { clipboard.setPrimaryClip(ClipData.newPlainText("Luma", c.str("text").orEmpty())) }
                r.copied().done()
            }
            else -> unknown(c)
        }
    }

    private fun t(en: String, ar: String) = if (lang() == Lang.Ar) ar else en
    private fun unknown(c: AgentCall) = ActionResult.Failed(FailReason.Unsupported, output = "unknown tool or setting in ${c.tool}")
    private fun noSuchApp(c: AgentCall) = ActionResult.Failed(FailReason.NotFound, output = "no installed app called \"${c.str("name")}\"")

    /** What was changed and how to change it back; without the permission [needs] nothing was. */
    private inline fun <T> Changed<T>?.report(needs: String, say: (T) -> Report): ActionResult =
        if (this == null) ActionResult.Failed(FailReason.PermissionMissing, capability = needs) else say(value).done(UndoHandle(undo))

    /** Opens [i] and reports [done] if it came up, else why it did not. */
    private suspend inline fun opened(i: Intent, what: String, r: Reports, done: () -> Report): ActionResult = when (opener.start(i, what)) {
        AppOpener.Outcome.Failed -> r.noApp().failed(FailReason.Unsupported)
        AppOpener.Outcome.Blocked -> r.openBlocked(what).failed(FailReason.Blocked)
        else -> done().let { if (it.said.isEmpty()) ActionResult.Done(output = it.output) else it.done() }
    }

    // ---- Switches ----------------------------------------------------------------------------------------- //

    private suspend fun switch(s: DeviceSwitch, on: Boolean, r: Reports): ActionResult = when (val o = settings.switch(s, on)) {
        is PhoneSettings.SwitchResult.Done -> if (o.changed) r.switched(s, on).done(UndoHandle { settings.switch(s, !on) is PhoneSettings.SwitchResult.Done }) else r.switchedAlready(s, on).done()
        PhoneSettings.SwitchResult.Opened -> r.switchOpened(s, on, tip = AuraAccessibilityService.overlayContext() == null && !tipped).also { tipped = true }.done()
        is PhoneSettings.SwitchResult.Needs -> ActionResult.Failed(FailReason.PermissionMissing, capability = LumaCapabilities.keyFor(o.capability))
        PhoneSettings.SwitchResult.Missing -> r.switchMissing(s).failed(FailReason.Unsupported)
        PhoneSettings.SwitchResult.Failed -> r.switchFailed(s).failed()
    }

    // ---- Music ------------------------------------------------------------------------------------------------ //

    private suspend fun media(action: String?, r: Reports): ActionResult {
        val session = MediaHub.now.value
        val sounding = audio.isMusicActive
        val command = when (action) {
            "pause" -> MediaCommand.Pause
            "next" -> MediaCommand.Next
            "previous" -> MediaCommand.Previous
            "toggle" -> if (sounding) MediaCommand.Pause else MediaCommand.Play
            else -> MediaCommand.Play
        }
        if (command != MediaCommand.Play && session == null && !sounding) return r.nowPlaying(null).done()
        withContext(Dispatchers.Main) {
            when {
                session == null -> press(command)
                command == MediaCommand.Play -> MediaHub.play()
                command == MediaCommand.Pause -> MediaHub.pause()
                command == MediaCommand.Next -> MediaHub.next()
                else -> MediaHub.previous()
            }
        }
        if (command != MediaCommand.Play || starts(RESUME_MS)) return r.media(command).done()
        // Nothing to go on with, or its app was closed: the user picks something.
        val player = Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_MUSIC)
        return opened(player, t("your music app", "تطبيق الموسيقى"), r) { r.played(null, null, playing = false) }
    }

    /** The button on a headset: Android passes it to whatever played last. */
    private fun press(command: MediaCommand) {
        val key = when (command) {
            MediaCommand.Play -> KeyEvent.KEYCODE_MEDIA_PLAY
            MediaCommand.Pause -> KeyEvent.KEYCODE_MEDIA_PAUSE
            MediaCommand.Next -> KeyEvent.KEYCODE_MEDIA_NEXT
            MediaCommand.Previous -> KeyEvent.KEYCODE_MEDIA_PREVIOUS
        }
        val at = SystemClock.uptimeMillis()
        for (action in intArrayOf(KeyEvent.ACTION_DOWN, KeyEvent.ACTION_UP)) audio.dispatchMediaKeyEvent(KeyEvent(at, at, action, key, 0))
    }

    /** Whether sound comes out within [timeoutMs]. */
    private suspend fun starts(timeoutMs: Long): Boolean {
        val until = SystemClock.elapsedRealtime() + timeoutMs
        while (!audio.isMusicActive) {
            if (SystemClock.elapsedRealtime() >= until) return false
            delay(200)
        }
        return true
    }

    private suspend fun play(query: String?, player: AppRef?, r: Reports): ActionResult {
        // "Play some music" goes on with what was playing, if there is something.
        if (query == null && player == null) {
            withContext(Dispatchers.Main) { if (MediaHub.now.value != null) MediaHub.play() else press(MediaCommand.Play) }
            if (starts(RESUME_MS)) return r.media(MediaCommand.Play).done()
        }
        // What plays already would pass for the new song.
        if (audio.isMusicActive) withContext(Dispatchers.Main) { if (MediaHub.now.value != null) MediaHub.pause() else press(MediaCommand.Pause) }
        return when (val o = inApp.play(query.orEmpty(), player?.packageName, player?.label)) {
            is ActionResult.Done -> r.played(query, player?.label, playing = starts(START_MS)).done()
            is ActionResult.Failed -> if (o.phrase != null) o else r.noApp().failed(o.reason)
        }
    }

    // ---- The clock ---------------------------------------------------------------------------------------------- //

    private fun nextAlarm(): ZonedDateTime? = app.getSystemService(AlarmManager::class.java).nextAlarmClock?.triggerTime?.let { time(it) }

    private suspend fun clock(timers: Boolean, action: String?, r: Reports): ActionResult {
        if (!timers && action != "show") {
            val next = nextAlarm()
            if (action != "cancel" || next == null) return r.nextAlarm(next).done()
            val dismiss = Intent(AlarmClock.ACTION_DISMISS_ALARM).putExtra(AlarmClock.EXTRA_ALARM_SEARCH_MODE, AlarmClock.ALARM_SEARCH_MODE_NEXT)
            if (opener.start(dismiss, t("the clock", "الساعة")) != AppOpener.Outcome.Failed) repeat(15) {
                delay(200)
                if (nextAlarm() != next) return r.alarmCancelled(next).done()
            }
        }
        return opened(Intent(if (timers) AlarmClock.ACTION_SHOW_TIMERS else AlarmClock.ACTION_SHOW_ALARMS), t("the clock", "الساعة"), r) { r.clockShown(timers, cancel = action == "cancel") }
    }

    // ---- The camera and mail ----------------------------------------------------------------------------------------- //

    private suspend fun camera(mode: String, r: Reports): ActionResult {
        val i = Intent(if (mode == "video") MediaStore.INTENT_ACTION_VIDEO_CAMERA else MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA)
        // No public way to ask for the front camera: these are the extras camera apps listen to.
        if (mode == "selfie") i.putExtra("android.intent.extras.CAMERA_FACING", 1).putExtra("android.intent.extras.LENS_FACING_FRONT", 1).putExtra("android.intent.extra.USE_FRONT_CAMERA", true)
        return opened(i, t("the camera", "الكاميرا"), r) { r.camera(mode) }
    }

    private suspend fun email(to: String?, subject: String?, body: String?, r: Reports): ActionResult {
        val address = when {
            to == null -> null
            '@' in to -> to
            else -> {
                val known = runCatching { contacts.emails() }.getOrDefault(emptyList())
                (Resolvers.resolveContact(to, Lookup.Ok(known.map { it.first })) as? Resolution.Found)?.item?.let { who -> known.first { it.first.id == who.id }.second.first() }
            }
        }
        val fields = listOfNotNull(subject?.let { "subject=${Uri.encode(it)}" }, body?.let { "body=${Uri.encode(it)}" }).joinToString("&")
        val i = Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:${Uri.encode(address.orEmpty(), "@")}${if (fields.isEmpty()) "" else "?$fields"}"))
        return opened(i, t("your email app", "تطبيق البريد"), r) { r.email(to, address) }
    }

    // ---- Files and sharing --------------------------------------------------------------------------------------------- //

    private fun fileAt(c: AgentCall): File? = c.str("path")?.let(::File)?.takeIf { it.isFile }
    private fun mime(f: File) = MimeTypeMap.getSingleton().getMimeTypeFromExtension(f.extension.lowercase()) ?: "*/*"
    private fun uri(f: File): Uri? = runCatching { FileProvider.getUriForFile(app, "${app.packageName}.files", f) }.getOrNull()
    private fun viewIntent(f: File): Intent? = uri(f)?.let { Intent(Intent.ACTION_VIEW).setDataAndType(it, mime(f)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION) }
    private fun packageIntent(action: String, a: AppRef) = Intent(action, Uri.fromParts("package", a.packageName, null))

    private suspend fun share(c: AgentCall, r: Reports): ActionResult {
        val f = c.str("path")?.let { fileAt(c) ?: return ActionResult.Failed(FailReason.NotFound, output = "no such file") }
        val target = appFor(c.str("app"))
        val send = Intent(Intent.ACTION_SEND).setType(if (f == null) "text/plain" else mime(f))
        c.str("text")?.let { send.putExtra(Intent.EXTRA_TEXT, it) }
        if (f != null) {
            val uri = uri(f) ?: return r.notOpened(f.name).failed()
            // The chooser passes the permission to read the file on from the clip.
            send.putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).clipData = ClipData.newRawUri(null, uri)
        }
        val i = if (target != null) send.setPackage(target.packageName) else Intent.createChooser(send, null)
        return opened(i, target?.label ?: t("the share sheet", "قائمة المشاركة"), r) { r.handedOver(target?.label, c.str("to")) }
    }

    private companion object {
        val CAREFUL_SWITCHES = setOf(DeviceSwitch.AirplaneMode, DeviceSwitch.MobileData, DeviceSwitch.Hotspot, DeviceSwitch.Location)
        /** Points that "louder" or "brighter" is worth. */
        const val LEVEL_STEP = 15
        const val RESUME_MS = 2_500L
        const val START_MS = 7_000L
    }
}
