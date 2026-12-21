package com.aura.app.luma

import android.accessibilityservice.AccessibilityService
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.net.Uri
import android.os.SystemClock
import android.provider.Settings
import android.view.KeyEvent
import androidx.core.content.FileProvider
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.AgentPreview
import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.Calculator
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.comms.CallDirection
import com.aura.core.model.config.AgentPrefs
import com.aura.core.system.agent.LumaNotebook
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.apps.AppCatalog
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.comms.CommsSystem
import com.aura.core.system.content.CalendarRepository
import com.aura.core.system.notify.NotificationHub
import com.aura.core.system.notify.NotificationItem
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.io.File
import java.time.Instant
import java.time.ZoneId
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

/**
 * Runs Luma's agent tools on the phone. Every result is plain text for the model; previews give
 * the approval card its one-line summary and raise the risk where the arguments call for it (a tap
 * on "Send", a typed text that gets submitted).
 */
class AndroidAgentHost(
    context: Context,
    private val screen: ScreenControl,
    private val inApp: InAppActions,
    private val opener: AppOpener,
    private val catalog: AppCatalog,
    private val directory: DeviceDirectory,
    private val calendar: CalendarRepository,
    private val notebook: LumaNotebook,
    private val prefs: () -> AgentPrefs,
    private val lang: () -> Lang,
    private val now: () -> Long = System::currentTimeMillis,
) : AgentHost {
    private val app = context.applicationContext
    private val audio = app.getSystemService(AudioManager::class.java)
    private val zone: ZoneId get() = ZoneId.systemDefault()

    /** Short ids ("n3") for notification keys, which are long and cost a small model many tokens. */
    private val notificationIds = LinkedHashMap<String, String>()

    private fun t(en: String, ar: String) = if (lang() == Lang.Ar) ar else en

    override suspend fun preview(call: AgentCall): AgentPreview {
        fun ok(summary: String, risk: Risk = Risk.Safe, voice: Boolean = false) = AgentPreview(call, risk, summary, voice)
        fun bad(error: String) = AgentPreview(call, Risk.Safe, call.tool, error = error)
        val c = call
        return when (c.tool) {
            "read_screen" -> screenGate()?.let(::bad) ?: ok(t("Read the screen", "قراءة الشاشة"))
            "tap", "long_press" -> {
                (screenGate() ?: blockedGate())?.let { return bad(it) }
                val (e, err) = screen.resolve(c.int("element") ?: return bad("missing element"), c.str("label"))
                if (e == null) return bad(err ?: "no such element")
                blockedGate()?.let { return bad(it) }
                val app = screen.latest()?.appLabel ?: ""
                val sensitive = SENSITIVE.containsMatchIn(TextNormalizer.normalize(e.label)) || prefs().confirmEveryTap
                val verb = if (c.tool == "tap") t("Tap", "النقر على") else t("Long-press", "الضغط المطوّل على")
                AgentPreview(c, if (sensitive) Risk.Sensitive else Risk.Safe, "$verb ${quote(e.label.ifEmpty { e.role })}${if (app.isNotEmpty()) t(" in $app", " في $app") else ""}", voiceApprovable = true)
            }
            "type_text" -> {
                (screenGate() ?: blockedGate())?.let { return bad(it) }
                val (e, err) = screen.resolve(c.int("element") ?: return bad("missing element"), null)
                if (e == null) return bad(err ?: "no such element")
                if (e.password) return bad("Luma does not type into password fields; ask the user to type it")
                if (!e.editable) return bad("element ${e.number} is not a text field")
                blockedGate()?.let { return bad(it) }
                val text = c.str("text") ?: return bad("missing text")
                // Submitting a search is harmless; submitting anything else may send it.
                val submit = c.bool("submit") == true && !SEARCH_FIELD.containsMatchIn(TextNormalizer.normalize(e.label))
                AgentPreview(c, if (submit || prefs().confirmEveryTap) Risk.Sensitive else Risk.Safe,
                    t("Type ${quote(text)}", "كتابة ${quote(text)}") + (if (c.bool("submit") == true) t(" and submit", " والإرسال") else ""), voiceApprovable = true)
            }
            "scroll" -> screenGate()?.let(::bad) ?: ok(t("Scroll", "التمرير"))
            "go_back" -> ok(t("Press Back", "الرجوع"))
            "go_home" -> ok(t("Go home", "الذهاب للرئيسية"))
            "wait" -> ok(t("Wait", "انتظار"))
            "list_notifications" -> ok(t("Read notifications", "قراءة الإشعارات"))
            "open_notification" -> notification(c.str("key")).let { n -> if (n == null) bad("no notification with that key; list notifications again") else ok(t("Open the notification from ${n.title}", "فتح إشعار ${n.title}")) }
            "dismiss_notification" -> notification(c.str("key")).let { n -> if (n == null) bad("no notification with that key; list notifications again") else ok(t("Dismiss the notification from ${n.title}", "إزالة إشعار ${n.title}")) }
            "reply_notification" -> {
                val n = notification(c.str("key")) ?: return bad("no notification with that key; list notifications again")
                if (n.replyAction == null) return bad("that notification has no reply action")
                val text = c.str("text") ?: return bad("missing text")
                ok(t("Reply ${quote(text)} to ${n.title}", "الرد ${quote(text)} على ${n.title}"), Risk.Sensitive, voice = true)
            }
            "read_messages" -> ok(t("Read messages", "قراءة الرسائل"))
            "recent_calls" -> ok(t("Read recent calls", "قراءة المكالمات الأخيرة"))
            "contact_details" -> ok(t("Look up ${c.str("who")}", "البحث عن ${c.str("who")}"))
            "list_events" -> ok(t("Read the calendar", "قراءة التقويم"))
            "add_event" -> {
                val start = c.str("start")?.let { AgentTime.parse(it, nowZ()) } ?: return bad("start must be a date and time like 2026-12-21 09:30")
                if (c.str("end") != null && c.str("end")?.let { AgentTime.parse(it, nowZ()) } == null) return bad("end must be a date and time like 2026-12-21 10:30")
                ok(t("Add “${c.str("title")}” on ${fmt(start)}", "إضافة «${c.str("title")}» في ${fmt(start)}"), Risk.Undoable)
            }
            "add_reminder" -> {
                val at = c.str("at")?.let { AgentTime.parse(it, nowZ()) } ?: return bad("at must be a date and time like 2026-12-21 09:30, or 'in 20 minutes'")
                if (!at.isAfter(nowZ())) return bad("that time has passed")
                ok(t("Remind you “${c.str("text")}” at ${fmt(at)}", "تذكيرك «${c.str("text")}» في ${fmt(at)}"), Risk.Undoable)
            }
            "list_reminders", "find_notes" -> ok(t("Read Luma's notes", "قراءة ملاحظات لوما"))
            "cancel_reminder" -> notebook.reminders().firstOrNull { it.id == c.int("id") }?.let { ok(t("Cancel the reminder “${it.text}”", "إلغاء التذكير «${it.text}»"), Risk.Undoable) } ?: bad("no reminder with that id")
            "add_note" -> ok(t("Save a note", "حفظ ملاحظة"), Risk.Undoable)
            "delete_note" -> notebook.notes().firstOrNull { it.id == c.int("id") }?.let { ok(t("Delete the note “${it.text.take(40)}”", "حذف الملاحظة «${it.text.take(40)}»"), Risk.Undoable) } ?: bad("no note with that id")
            "media" -> ok(t("Media: ${c.str("action")}", "الوسائط: ${c.str("action")}"))
            "play_media" -> ok(t("Play “${c.str("query")}”", "تشغيل «${c.str("query")}»"))
            "set_volume" -> ok(t("Set ${c.str("stream")} volume to ${c.int("percent")}%", "ضبط صوت ${c.str("stream")} على ${c.int("percent")}%"), Risk.Undoable)
            "set_brightness" -> ok(t("Set brightness to ${c.int("percent")}%", "ضبط السطوع على ${c.int("percent")}%"), Risk.Undoable)
            "set_ringer" -> ok(t("Set the ringer to ${c.str("mode")}", "ضبط الرنين على ${c.str("mode")}"), Risk.Undoable)
            "web_search" -> ok(t("Search the web for “${c.str("query")}”", "البحث في الويب عن «${c.str("query")}»"))
            "open_url" -> ok(t("Open ${c.str("url")}", "فتح ${c.str("url")}"))
            "list_files" -> ok(t("List files", "عرض الملفات"))
            "open_file" -> if (c.str("path")?.let { File(it).isFile } == true) ok(t("Open ${File(c.str("path")!!).name}", "فتح ${File(c.str("path")!!).name}")) else bad("no such file; use a path from list_files")
            "share" -> if (c.str("text") == null && c.str("path") == null) bad("give text or a path") else ok(t("Share", "مشاركة"))
            "list_apps" -> ok(t("List apps", "عرض التطبيقات"))
            "app_info" -> appFor(c.str("name"))?.let { ok(t("Open App info for ${it.label}", "فتح معلومات ${it.label}")) } ?: bad("no installed app by that name")
            "uninstall_app" -> appFor(c.str("name"))?.let { ok(t("Uninstall ${it.label}", "إلغاء تثبيت ${it.label}"), Risk.Sensitive) } ?: bad("no installed app by that name")
            "read_clipboard" -> ok(t("Read the clipboard", "قراءة الحافظة"))
            "copy_text" -> ok(t("Copy text", "نسخ نص"))
            "calculate" -> ok(t("Calculate", "حساب"))
            else -> bad("unknown tool ${c.tool}")
        }
    }

    override suspend fun run(call: AgentCall): ActionResult = runCatching { runTool(call) }.getOrElse { e ->
        if (e is kotlinx.coroutines.CancellationException) throw e
        ActionResult.Done(output = "error: ${e.message ?: e.javaClass.simpleName}")
    }

    private suspend fun runTool(c: AgentCall): ActionResult = when (c.tool) {
        "read_screen" -> screen.read()?.let { out(it.text) } ?: fail("the screen can't be read: the accessibility service is off")
        "tap", "long_press" -> {
            val (e, err) = screen.resolve(c.int("element") ?: 0, c.str("label"))
            if (e == null) fail(err ?: "no such element") else screenOutcome(screen.tap(e, long = c.tool == "long_press"))
        }
        "type_text" -> {
            val (e, err) = screen.resolve(c.int("element") ?: 0, null)
            if (e == null) fail(err ?: "no such element") else screenOutcome(screen.type(e, c.str("text").orEmpty(), c.bool("submit") == true))
        }
        "scroll" -> {
            val e = c.int("element")?.let { screen.resolve(it, null).first }
            screenOutcome(screen.scroll(c.str("direction") ?: "down", e))
        }
        "go_back" -> screenOutcome(screen.global(AccessibilityService.GLOBAL_ACTION_BACK, "Pressed Back"))
        "go_home" -> screenOutcome(screen.global(AccessibilityService.GLOBAL_ACTION_HOME, "Went to the home screen"))
        "wait" -> {
            delay((c.int("seconds") ?: 2).coerceIn(1, 10) * 1000L)
            out("Waited.")
        }
        "list_notifications" -> listNotifications(c.str("app"))
        "open_notification" -> notification(c.str("key"))?.let { n -> if (NotificationHub.open(app, n)) out("Opened the notification from ${n.title}.") else fail("it could not be opened") } ?: fail("no such notification")
        "dismiss_notification" -> notification(c.str("key"))?.let { n -> if (NotificationHub.dismiss(n.key)) out("Dismissed.") else fail("it can't be dismissed") } ?: fail("no such notification")
        "reply_notification" -> {
            val n = notification(c.str("key"))
            val reply = n?.replyAction
            if (n == null || reply == null) fail("no such notification or it has no reply")
            else if (NotificationHub.reply(app, reply, c.str("text").orEmpty())) out("Replied to ${n.title}.") else fail("the app did not accept the reply")
        }
        "read_messages" -> readMessages(c.str("who"), (c.int("count") ?: 10).coerceIn(1, 30))
        "recent_calls" -> recentCalls((c.int("count") ?: 10).coerceIn(1, 30))
        "contact_details" -> contactDetails(c.str("who").orEmpty())
        "list_events" -> {
            val events = calendar.upcoming(days = (c.int("days") ?: 1).coerceIn(0, 60) + 1, limit = 40, now = now())
            out(if (events.isEmpty()) "No events." else events.joinToString("\n") { e ->
                val time = if (e.allDay) "${day(e.beginMs)} (all day)" else "${fmt(zoned(e.beginMs))}–${hhmm(e.endMs)}"
                "$time · ${e.title}${e.location?.let { " · $it" } ?: ""}"
            })
        }
        "add_event" -> {
            val start = AgentTime.parse(c.str("start").orEmpty(), nowZ())!!
            val end = c.str("end")?.let { AgentTime.parse(it, nowZ()) }?.takeIf { it.isAfter(start) } ?: start.plusHours(1)
            val id = calendar.insert(c.str("title").orEmpty(), start.toInstant().toEpochMilli(), end.toInstant().toEpochMilli(), c.str("location"), zone.id)
            if (id == null) fail("there is no calendar on this phone that Aura can add to")
            else ActionResult.Done(output = "Added “${c.str("title")}” on ${fmt(start)}.", undo = UndoHandle { calendar.delete(id) })
        }
        "add_reminder" -> {
            val at = AgentTime.parse(c.str("at").orEmpty(), nowZ())!!
            val r = notebook.addReminder(c.str("text").orEmpty(), at.toInstant().toEpochMilli())
            val note = if (notebook.exact) "" else " (Android may deliver it a few minutes late: exact alarms are off for Aura)"
            ActionResult.Done(output = "Reminder ${r.id} set for ${fmt(at)}$note.", undo = UndoHandle { notebook.cancelReminder(r.id) != null })
        }
        "list_reminders" -> out(notebook.reminders().sortedBy { it.atMs }.joinToString("\n") { "id ${it.id} · ${fmt(zoned(it.atMs))} · ${it.text}" }.ifEmpty { "No reminders." })
        "cancel_reminder" -> notebook.cancelReminder(c.int("id") ?: -1)?.let { r -> ActionResult.Done(output = "Cancelled.", undo = UndoHandle { notebook.restoreReminder(r); true }) } ?: fail("no such reminder")
        "add_note" -> notebook.addNote(c.str("text").orEmpty(), now()).let { n -> ActionResult.Done(output = "Saved as note ${n.id}.", undo = UndoHandle { notebook.deleteNote(n.id) != null }) }
        "find_notes" -> {
            val q = c.str("query")?.let(TextNormalizer::normalize)
            out(notebook.notes().filter { q == null || q in TextNormalizer.normalize(it.text) }.takeLast(30).joinToString("\n") { "id ${it.id} · ${day(it.createdMs)} · ${it.text}" }.ifEmpty { "No notes." })
        }
        "delete_note" -> notebook.deleteNote(c.int("id") ?: -1)?.let { n -> ActionResult.Done(output = "Deleted.", undo = UndoHandle { notebook.restoreNote(n); true }) } ?: fail("no such note")
        "media" -> {
            val key = when (c.str("action")) {
                "play" -> KeyEvent.KEYCODE_MEDIA_PLAY
                "pause" -> KeyEvent.KEYCODE_MEDIA_PAUSE
                "next" -> KeyEvent.KEYCODE_MEDIA_NEXT
                "previous" -> KeyEvent.KEYCODE_MEDIA_PREVIOUS
                else -> KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE
            }
            val t = SystemClock.uptimeMillis()
            audio.dispatchMediaKeyEvent(KeyEvent(t, t, KeyEvent.ACTION_DOWN, key, 0))
            audio.dispatchMediaKeyEvent(KeyEvent(t, t, KeyEvent.ACTION_UP, key, 0))
            out("Sent ${c.str("action")} to the media player.")
        }
        "play_media" -> {
            val a = c.str("app")?.let { appFor(it) }
            inApp.playFromSearch(c.str("query").orEmpty(), a?.packageName, a?.label)
        }
        "set_volume" -> {
            val stream = when (c.str("stream")) { "ring" -> AudioManager.STREAM_RING; "notification" -> AudioManager.STREAM_NOTIFICATION; "alarm" -> AudioManager.STREAM_ALARM; else -> AudioManager.STREAM_MUSIC }
            val max = audio.getStreamMaxVolume(stream)
            val before = audio.getStreamVolume(stream)
            val level = ((c.int("percent") ?: 50).coerceIn(0, 100) * max + 50) / 100
            try {
                audio.setStreamVolume(stream, level, AudioManager.FLAG_SHOW_UI)
                ActionResult.Done(output = "Volume set to ${level * 100 / max.coerceAtLeast(1)}%.", undo = UndoHandle { runCatching { audio.setStreamVolume(stream, before, 0) }.isSuccess })
            } catch (_: SecurityException) {
                ActionResult.Failed(FailReason.PermissionMissing, capability = "notification.policy")
            }
        }
        "set_brightness" -> {
            if (!Settings.System.canWrite(app)) ActionResult.Failed(FailReason.PermissionMissing, capability = "settings.write")
            else {
                val r = app.contentResolver
                val beforeMode = Settings.System.getInt(r, Settings.System.SCREEN_BRIGHTNESS_MODE, 0)
                val before = Settings.System.getInt(r, Settings.System.SCREEN_BRIGHTNESS, 128)
                Settings.System.putInt(r, Settings.System.SCREEN_BRIGHTNESS_MODE, Settings.System.SCREEN_BRIGHTNESS_MODE_MANUAL)
                Settings.System.putInt(r, Settings.System.SCREEN_BRIGHTNESS, ((c.int("percent") ?: 50).coerceIn(1, 100) * 255 / 100))
                ActionResult.Done(output = "Brightness set (auto-brightness turned off).", undo = UndoHandle {
                    Settings.System.putInt(r, Settings.System.SCREEN_BRIGHTNESS, before)
                    Settings.System.putInt(r, Settings.System.SCREEN_BRIGHTNESS_MODE, beforeMode)
                })
            }
        }
        "set_ringer" -> {
            val before = audio.ringerMode
            val mode = when (c.str("mode")) { "silent" -> AudioManager.RINGER_MODE_SILENT; "vibrate" -> AudioManager.RINGER_MODE_VIBRATE; else -> AudioManager.RINGER_MODE_NORMAL }
            try {
                audio.ringerMode = mode
                ActionResult.Done(output = "Ringer set to ${c.str("mode")}.", undo = UndoHandle { runCatching { audio.ringerMode = before }.isSuccess })
            } catch (_: SecurityException) {
                // Silencing the phone counts as changing Do Not Disturb.
                ActionResult.Failed(FailReason.PermissionMissing, capability = "notification.policy")
            }
        }
        "web_search" -> inApp.webSearch(c.str("query").orEmpty())
        "open_url" -> inApp.openUrl(c.str("url").orEmpty())
        "list_files" -> listFiles(c.str("query"), c.str("kind"), c.int("days"))
        "open_file" -> openFile(File(c.str("path").orEmpty()))
        "share" -> share(c.str("text"), c.str("path")?.let(::File))
        "list_apps" -> {
            val q = c.str("query")
            val apps = directory.apps().filter { q == null || Resolvers.appNamed(q, listOf(it)) != null || TextNormalizer.normalize(it.label).contains(TextNormalizer.normalize(q)) }
            out(apps.map { it.label }.distinct().sorted().take(150).joinToString(", ").ifEmpty { "No matching apps." })
        }
        "app_info" -> appFor(c.str("name"))?.let { a ->
            val i = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", a.packageName, null))
            startResult(i, a.label, "Opened App info for ${a.label}.")
        } ?: fail("no such app")
        "uninstall_app" -> appFor(c.str("name"))?.let { a ->
            val i = Intent(Intent.ACTION_DELETE, Uri.fromParts("package", a.packageName, null))
            startResult(i, a.label, "Android is asking the user to confirm uninstalling ${a.label}.")
        } ?: fail("no such app")
        "read_clipboard" -> {
            val cm = app.getSystemService(ClipboardManager::class.java)
            val text = withContext(Dispatchers.Main) { runCatching { cm.primaryClip?.getItemAt(0)?.coerceToText(app)?.toString() }.getOrNull() }
            out(text?.take(2000)?.let { "Clipboard: $it" } ?: "The clipboard is empty, or Android hides it while Aura is not the app in front.")
        }
        "copy_text" -> {
            val cm = app.getSystemService(ClipboardManager::class.java)
            withContext(Dispatchers.Main) { cm.setPrimaryClip(ClipData.newPlainText("Luma", c.str("text").orEmpty())) }
            out("Copied.")
        }
        "calculate" -> try { out("= ${Calculator.evaluate(c.str("expression").orEmpty())}") } catch (e: Calculator.Error) { fail(e.message ?: "can't calculate that") }
        else -> fail("unknown tool")
    }

    override suspend fun screenNow(): String? = if (screenGate() == null) screen.readSettled()?.text else null

    // ---------------------------------------------------------------------------------------- //

    private fun out(text: String) = ActionResult.Done(output = text)

    /** A failure the model can read and work around; Luma does not announce it. */
    private fun fail(why: String) = ActionResult.Done(output = "error: $why")

    private fun screenOutcome(o: ScreenControl.Outcome) = when (o) {
        is ScreenControl.Outcome.Done -> out(o.text)
        is ScreenControl.Outcome.Refused -> fail(o.reason)
    }

    /** Why screen tools can't run at all right now, or null. */
    private fun screenGate(): String? = when {
        !prefs().screenControl -> "screen control is off in Settings, Luma; ask the user to turn it on"
        !screen.available -> "the accessibility service is off; the user can turn it on in Settings, Luma, Abilities"
        else -> null
    }

    /** The user keeps Luma out of some apps: no taps or typing there. */
    private fun blockedGate(): String? {
        val snap = screen.latest() ?: return null
        return if (snap.packageName in prefs().blockedApps) "the user has blocked Luma from working in ${snap.appLabel ?: snap.packageName}" else null
    }

    private suspend fun startResult(i: Intent, label: String, output: String): ActionResult = when (opener.start(i, label)) {
        AppOpener.Outcome.Failed -> fail("Android could not open it")
        AppOpener.Outcome.Blocked -> fail("Android blocked opening it from the background; a notification lets the user open it")
        else -> out(output)
    }

    private fun listNotifications(appName: String?): ActionResult {
        val pkg = appName?.let { appFor(it)?.packageName }
        val items = NotificationHub.items.value
            .filter { it.packageName != app.packageName && !it.groupSummary && (pkg == null || it.packageName == pkg) }
            .sortedByDescending { it.postedMs }.take(20)
        if (!NotificationHub.connected.value) return fail("notification access is off")
        notificationIds.clear()
        if (items.isEmpty()) return out("No notifications.")
        return out(items.mapIndexed { i, n ->
            val id = "n${i + 1}"
            notificationIds[id] = n.key
            val label = catalog.apps.value.firstOrNull { it.packageName == n.packageName }?.label ?: n.packageName
            "$id · $label · ${n.title}: ${n.text.take(160)}${if (n.replyAction != null) " (can reply)" else ""} · ${ago(n.postedMs)}"
        }.joinToString("\n"))
    }

    private fun notification(key: String?): NotificationItem? {
        if (key == null) return null
        val full = notificationIds[key] ?: key
        return NotificationHub.items.value.firstOrNull { it.key == full }
    }

    private suspend fun readMessages(who: String?, count: Int): ActionResult {
        val comms = CommsSystem.get(app)
        val threads = comms.messages.conversations(limit = 60)
        val chosen = if (who == null) threads.take(count) else {
            val contact = (Resolvers.resolveContact(who, directory.contacts()) as? Resolution.Found)?.item
            val tails = contact?.phones?.map { it.number.filter(Char::isDigit).takeLast(7) }.orEmpty()
            threads.filter { t -> t.recipients.any { r -> tails.any { it.isNotEmpty() && r.filter(Char::isDigit).endsWith(it) } } || t.names.any { n -> n != null && TextNormalizer.normalize(n).contains(TextNormalizer.normalize(who)) } }
        }
        if (chosen.isEmpty()) return out("No messages${who?.let { " with $it" } ?: ""}.")
        if (who == null) return out(chosen.joinToString("\n") { t ->
            "${t.names.firstOrNull() ?: t.recipients.firstOrNull()} · ${ago(t.timestamp)}${if (t.unreadCount > 0) " · ${t.unreadCount} unread" else ""}: ${t.snippet.take(160)}"
        })
        val t = chosen.first()
        val msgs = comms.messages.messages(t.threadId, limit = count)
        return out(msgs.sortedBy { it.timestamp }.joinToString("\n") { m -> "${if (m.outgoing) "Me" else (t.names.firstOrNull() ?: m.address)} · ${ago(m.timestamp)}: ${m.body.take(300)}" })
    }

    private suspend fun recentCalls(count: Int): ActionResult {
        val calls = CommsSystem.get(app).callLog.recent(limit = count)
        return out(calls.joinToString("\n") { r ->
            val dir = when (r.direction) { CallDirection.Incoming -> "incoming"; CallDirection.Outgoing -> "outgoing"; CallDirection.Missed -> "missed"; else -> r.direction.name.lowercase() }
            "${r.name ?: r.number} · $dir · ${ago(r.timestamp)}${if (r.durationSec > 0) " · ${r.durationSec / 60}m ${r.durationSec % 60}s" else ""}"
        }.ifEmpty { "No calls." })
    }

    private fun contactDetails(who: String): ActionResult {
        return when (val r = Resolvers.resolveContact(who, directory.contacts())) {
            is Resolution.Found -> out("${r.item.name}: " + r.item.phones.joinToString(", ") { "${it.type.name.lowercase()} ${it.number}" }.ifEmpty { "no phone numbers" })
            is Resolution.Ambiguous -> out("Several contacts match: " + r.candidates.joinToString(", ") { it.name } + ". Ask the user which one.")
            is Resolution.PermissionMissing -> ActionResult.Failed(FailReason.PermissionMissing, capability = "contacts.read")
            else -> out("No contact named $who.")
        }
    }

    private fun listFiles(query: String?, kind: String?, days: Int?): ActionResult {
        val k = when (kind) { null, "any" -> FileKind.Any; "screenshot" -> FileKind.Image; else -> FileKind.entries.firstOrNull { it.name.equals(kind, true) } ?: FileKind.Any }
        val name = query ?: if (kind == "screenshot") "screenshot" else null
        val after = days?.takeIf { it > 0 }?.let { now() - it * 86_400_000L }
        return when (val r = directory.files(FileQuery(name, k, modifiedAfterMs = after, limit = 30))) {
            is Lookup.PermissionMissing -> ActionResult.Failed(FailReason.PermissionMissing, capability = "storage.read")
            is Lookup.Ok -> out(r.items.sortedByDescending { it.modifiedMs }.joinToString("\n") { f -> "${f.path} · ${f.sizeBytes / 1024} KB · ${day(f.modifiedMs)}" }.ifEmpty { "No matching files." })
        }
    }

    private suspend fun openFile(f: File): ActionResult {
        val uri = runCatching { FileProvider.getUriForFile(app, "${app.packageName}.files", f) }.getOrNull() ?: return fail("Aura can't share that file")
        val mime = android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(f.extension.lowercase()) ?: "*/*"
        val i = Intent(Intent.ACTION_VIEW).setDataAndType(uri, mime).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        return startResult(i, f.name, "Opened ${f.name}.")
    }

    private suspend fun share(text: String?, f: File?): ActionResult {
        val send = Intent(Intent.ACTION_SEND)
        if (f != null) {
            val uri = runCatching { FileProvider.getUriForFile(app, "${app.packageName}.files", f) }.getOrNull() ?: return fail("Aura can't share that file")
            send.setType(android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(f.extension.lowercase()) ?: "*/*")
                .putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        } else send.setType("text/plain")
        if (text != null) send.putExtra(Intent.EXTRA_TEXT, text)
        return startResult(Intent.createChooser(send, null), "Share", "The share sheet is open; the user picks where to send it.")
    }

    private fun appFor(name: String?) = name?.let { Resolvers.appNamed(it, directory.apps()) ?: (Resolvers.resolveApp(it, directory.apps()) as? Resolution.Found)?.item }

    private fun nowZ(): ZonedDateTime = Instant.ofEpochMilli(now()).atZone(zone)
    private fun zoned(ms: Long): ZonedDateTime = Instant.ofEpochMilli(ms).atZone(zone)
    private fun fmt(z: ZonedDateTime): String = z.format(DateTimeFormatter.ofPattern("EEE d MMM HH:mm", Locale.ENGLISH))
    private fun hhmm(ms: Long): String = zoned(ms).format(DateTimeFormatter.ofPattern("HH:mm", Locale.ENGLISH))
    private fun day(ms: Long): String = zoned(ms).format(DateTimeFormatter.ofPattern("EEE d MMM yyyy", Locale.ENGLISH))
    private fun quote(s: String) = "“${s.take(60)}”"

    private fun ago(ms: Long): String {
        val m = (now() - ms) / 60_000
        return when {
            m < 1 -> "just now"
            m < 60 -> "${m}m ago"
            m < 24 * 60 -> "${m / 60}h ago"
            else -> day(ms)
        }
    }

    companion object {
        /** Labels whose tap sends, pays, buys, deletes, calls, posts or confirms: asked first. */
        private val SENSITIVE = Regex(
            "\\b(send|pay|buy|purchase|order|checkout|check out|delete|remove|erase|call|dial|transfer|post|publish|share now|confirm|submit|subscribe|install|uninstall|sign out|log out|accept|place order)\\b" +
                "|ارسال|ارسل|ادفع|دفع|شراء|اشتر|اطلب|حذف|احذف|مسح|اتصال|اتصل|تحويل|حول|نشر|انشر|تاكيد|اكد|تثبيت|اشتراك|تسجيل الخروج|موافق|قبول",
        )
        private val SEARCH_FIELD = Regex("search|find|url|address|بحث|ابحث|عنوان")
    }
}
