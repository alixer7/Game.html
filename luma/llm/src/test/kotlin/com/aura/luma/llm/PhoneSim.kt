package com.aura.luma.llm

import com.aura.core.assistant.BASE_MS
import com.aura.core.assistant.DAY
import com.aura.core.assistant.El
import com.aura.core.assistant.FakeDesk
import com.aura.core.assistant.FakeDirectory
import com.aura.core.assistant.FakeScreen
import com.aura.core.assistant.HOUR
import com.aura.core.assistant.MutableClock
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.AgentPreview
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.ChatWriter
import com.aura.core.assistant.agent.DeskTools
import com.aura.core.assistant.agent.Reports
import com.aura.core.assistant.agent.ScreenTools
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.CallKind
import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.device.SongRef
import com.aura.core.assistant.exec.ActionHandler
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.config.AgentPrefs
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import java.time.ZonedDateTime

/**
 * A pretend phone for [BrainBench]: apps whose screens react to taps and typing, notifications,
 * messages, a calendar and settings. What can be shared with the real phone is: the desk, screen and
 * chat tools are the app's own, over pretend data, and the rest answers in the same words
 * ([Reports]). It is Friday 18 December 2026, 10:30.
 */
class PhoneSim : AgentHost, ActionHandler {
    var lang = Lang.En
    val clock = MutableClock()
    private val now: ZonedDateTime get() = Instant.ofEpochMilli(clock.ms).atZone(ZoneOffset.UTC)
    private fun ago(ms: Long) = now.minusSeconds(ms / 1000)

    val directory = FakeDirectory().apply {
        apps = listOf(
            AppRef("com.whatsapp", "WhatsApp", listOf("واتساب")), AppRef("com.google.android.youtube", "YouTube", listOf("يوتيوب")), AppRef("com.google.android.gm", "Gmail", listOf("جيميل")),
            AppRef("com.android.settings", "Settings", listOf("الإعدادات")), AppRef("com.instagram.android", "Instagram", listOf("انستغرام")), AppRef("com.android.chrome", "Chrome", listOf("كروم")),
            AppRef("com.spotify.music", "Spotify", listOf("سبوتيفاي"), running = true), AppRef("com.sec.android.app.camera", "Camera", listOf("الكاميرا")), AppRef("com.google.android.apps.maps", "Maps", listOf("خرائط")),
            AppRef("com.samsung.android.app.notes", "Samsung Notes"), AppRef("com.sec.android.gallery3d", "Gallery", listOf("المعرض")), AppRef("com.samsung.android.calendar", "Calendar", listOf("التقويم")),
            AppRef("org.telegram.messenger", "Telegram", listOf("تيليجرام")), AppRef("com.android.vending", "Play Store", listOf("متجر بلاي")), AppRef("com.sec.android.app.clockpackage", "Clock", listOf("الساعة")),
        )
        contacts = Lookup.Ok(
            listOf(
                ContactRef(1, "Mom", listOf(PhoneRef("+15550001", PhoneType.Mobile)), nicknames = listOf("أمي", "ماما", "mother")),
                ContactRef(2, "Sara Ahmed", listOf(PhoneRef("+15550002", PhoneType.Mobile)), nicknames = listOf("سارة")),
                ContactRef(4, "Omar Hassan", listOf(PhoneRef("+15550004", PhoneType.Mobile), PhoneRef("+15550005", PhoneType.Work)), nicknames = listOf("عمر")),
                ContactRef(5, "Khaled", listOf(PhoneRef("+15550006", PhoneType.Mobile)), nicknames = listOf("خالد")),
            ),
        )
        files = listOf(
            FileRef("/storage/emulated/0/Download/invoice-november.pdf", "invoice-november.pdf", 182_000, BASE_MS - 2 * DAY, "application/pdf"),
            FileRef("/storage/emulated/0/Download/flight-ticket.pdf", "flight-ticket.pdf", 96_000, BASE_MS - DAY, "application/pdf"),
            FileRef("/storage/emulated/0/Documents/cv-2026.pdf", "cv-2026.pdf", 210_000, BASE_MS - 40 * DAY, "application/pdf"),
            FileRef("/storage/emulated/0/DCIM/Camera/IMG_20261217_120000.jpg", "IMG_20261217_120000.jpg", 3_000_000, BASE_MS - DAY, "image/jpeg"),
        )
        notifications = Lookup.Ok(
            listOf(
                NotificationRef("0|wa|1", "WhatsApp", "Khaled", "Are you coming to football tonight?", true, ago(5 * MINUTE)),
                NotificationRef("0|ig|2", "Instagram", "Instagram", "nora_h started following you.", false, ago(10 * MINUTE)),
                NotificationRef("0|gm|3", "Gmail", "Lina Park", "Contract draft: Hi, please check section 4 before Monday.", true, ago(15 * MINUTE)),
            ),
        )
    }

    val desk = FakeDesk(directory, clock).apply {
        events = listOf(event("Team meeting", 19, 15, 16, "Room 2"), event("Dentist", 21, 11, 12, "Dr. Lee's clinic"), event("Call with the bank", 18, 13, 14))
        messages = listOf(
            MessageRef("Khaled", "Are you coming to football tonight?", ago(5 * MINUTE), unread = 1, via = "WhatsApp"),
            MessageRef("Sara Ahmed", "Can we move lunch to 1:30?", ago(2 * HOUR), unread = 1), MessageRef("Sara Ahmed", "See you at 1", ago(3 * HOUR), outgoing = true),
            MessageRef("Mom", "Did you eat breakfast?", ago(5 * HOUR)), MessageRef("Bank", "Your code is 882110", ago(DAY)),
        )
        calls = listOf(
            CallRef("Omar Hassan", CallKind.Missed, ago(40 * MINUTE)), CallRef("Mom", CallKind.Incoming, ago(3 * HOUR), 250),
            CallRef("+15559999", CallKind.Missed, ago(DAY)), CallRef("Sara Ahmed", CallKind.Outgoing, ago(DAY), 62),
        )
        addNote("Office door code is 4471")
    }

    // ---- What tasks check ------------------------------------------------------------------- //

    class Mail(val from: String, val subject: String, val body: String, var unread: Boolean = true)

    val calls = ArrayList<AgentCall>()
    val actions = ArrayList<Action>()
    /** Messages that left the phone: app, chat, text. */
    val sent = ArrayList<Triple<String, String, String>>()
    val replies: List<Pair<String, String>> get() = desk.replies.map { (key, text) -> noteTitles.getValue(key) to text }
    val notes: List<String> get() = directory.notes.map { it.text }
    val notifications: List<NotificationRef> get() = (directory.notifications as Lookup.Ok).items
    val volume = VolumeStream.entries.associateWithTo(HashMap()) { 60 }
    var brightness = 45
    var ringer = RingerMode.Normal
    var playing: SongRef? = SongRef("Midnight City", "M83", "Spotify", true)
    var clipboard = ""
    /** The last thing opened that is not a pretend app: a file, a web address, the camera, a mail draft. */
    var opened = ""
    val mails = arrayListOf(
        Mail("Noon Weekly", "Big deals this week", "Up to 60% off everything."), Mail("Lina Park", "Contract draft", "Hi, please check section 4 before Monday. Lina"),
        Mail("GitHub", "Your weekly digest", "3 new stars."), Mail("HR", "Holiday schedule", "The office is closed on 25 December.", unread = false),
    )
    val archived = ArrayList<String>()
    val switches = linkedMapOf(DeviceSwitch.Wifi to true, DeviceSwitch.Bluetooth to true, DeviceSwitch.MobileData to true, DeviceSwitch.AirplaneMode to false)
    var timeoutSeconds = 30
    var whatsAppTheme = "System default"
    var liked = false

    private val noteTitles = notifications.associate { it.key to it.title }

    private fun event(title: String, day: Int, from: Int, to: Int, place: String? = null) = LocalDate.of(2026, 12, day).let { EventRef(title, it.atTime(from, 0).atZone(ZoneOffset.UTC), it.atTime(to, 0).atZone(ZoneOffset.UTC), place = place) }

    // ---- Screens ------------------------------------------------------------------------------ //

    var app = "Home"
    private var chat: String? = null
    private var draft = ""
    private var mail: Int? = null
    private var page = ""
    private var query = ""
    private var picked = ""
    private val chats = linkedMapOf(
        "Sara Ahmed" to arrayListOf("Did you see the photos?", "Yes, lovely!"), "Family" to arrayListOf("Mom: Dinner is at 8 tonight", "Dad: I'll bring dessert"),
        "Work group" to arrayListOf("Omar: The report is ready", "Lina: Great, sending it at 4"), "Khaled" to arrayListOf("Are you coming to football tonight?"),
    )

    private val screen = FakeScreen(
        app = { (directory.apps.firstOrNull { it.label == app }?.packageName ?: "com.aura.launcher") to app },
        title = { chat }, goBack = ::back, goHome = { open("Home") }, elements = ::elements,
    )
    private val screenTools = ScreenTools(screen, { AgentPrefs() }, { lang })
    private val deskTools = DeskTools(desk, directory, { now }, { lang }, { true })
    private val writer = ChatWriter(screen)

    private fun field(typed: String, hint: String, type: (String, Boolean) -> Unit) = El("Field", typed.ifEmpty { hint }, typed = typed.ifEmpty { null }, hint = hint, type = type)

    private fun elements(): List<El> = when (app) {
        "WhatsApp" -> whatsApp()
        "YouTube" -> youTube()
        "Gmail" -> gmail()
        "Settings" -> settings()
        "Instagram" -> listOf(
            El("Button", "Create"), El("Text", "Instagram"), El("Button", "Notifications"), El("Item", "nora_h's story"), El("Text", "lina.art"), El("Image", "Photo by lina.art: a sunset over the bay"),
            El("Button", if (liked) "Unlike" else "Like", *if (liked) arrayOf("selected") else emptyArray()) { liked = !liked }, El("Button", "Comment"), El("Button", "Share"), El("Text", "Golden hour. 2 hours ago"),
            El("Tab", "Home", "selected"), El("Tab", "Search and explore"), El("Tab", "Reels"), El("Tab", "Profile"),
        )
        "Chrome" -> chrome()
        "Spotify" -> listOf(
            El("Button", "Search"), El("Text", "Good morning"), El("Item", "Liked Songs"), El("Item", playing?.let { "${it.title} · ${it.artist}" } ?: "Nothing playing"),
            El("Button", if (playing?.playing == true) "Pause" else "Play") { playing = playing?.let { it.copy(playing = !it.playing) } },
        )
        else -> listOf(El("Text", app), El("Button", "More options"))
    }

    private fun whatsApp(): List<El> {
        val c = chat
        if (c != null) return listOf(El("Button", "Navigate up") { chat = null }, El("Item", c), El("Button", "Video call"), El("Button", "Voice call"), El("Button", "More options")) +
            chats.getOrPut(c) { ArrayList() }.map { El("Text", it) } +
            listOf(field(draft, "Message") { t, _ -> draft = t }, El("Button", "Attach"), El("Button", "Camera")) +
            if (draft.isEmpty()) El("Button", "Voice message, hold to record") else El("Button", "Send") { sent += Triple("WhatsApp", c, draft); chats.getValue(c) += "You: $draft"; draft = "" }
        if (page == "menu") return listOf(El("Item", "New group"), El("Item", "Linked devices"), El("Item", "Starred messages"), El("Item", "Settings") { page = "settings" })
        if (page == "settings") return listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Settings"), El("Item", "Account · Security notifications, change number"), El("Item", "Privacy · Block contacts, disappearing messages"),
            El("Item", "Chats · Theme, wallpapers, chat history") { page = "chats" }, El("Item", "Notifications · Message, group and call tones"), El("Item", "Storage and data · Network usage, auto-download"))
        if (page == "chats") return listOf(El("Button", "Navigate up") { page = "settings" }, El("Text", "Chats"), El("Item", "Theme · $whatsAppTheme") { page = "theme"; picked = whatsAppTheme }, El("Item", "Wallpaper"), El("Switch", "Enter is send", "off"), El("Item", "Chat backup"))
        if (page == "theme") return listOf(El("Text", "Choose theme")) + listOf("System default", "Light", "Dark").map { t -> El("Checkbox", t, if (picked == t) "on" else "off") { picked = t } } +
            listOf(El("Button", "Cancel") { page = "chats" }, El("Button", "OK") { whatsAppTheme = picked; page = "chats" })
        return listOf(El("Text", "WhatsApp"), El("Button", "Camera"), El("Button", "More options") { page = "menu" }, field(query, "Search") { t, _ -> query = t }) +
            chats.filterKeys { query.isEmpty() || it.contains(query, true) }.map { (name, m) -> El("Item", "$name · ${m.last()} · 09:41") { chat = name; draft = ""; query = "" } } +
            listOf(El("Button", "New chat"), El("Tab", "Chats", "selected"), El("Tab", "Updates"), El("Tab", "Calls"))
    }

    private fun youTube(): List<El> = when {
        page == "video" -> listOf(El("Text", playing?.title.orEmpty()), El("Button", if (playing?.playing == true) "Pause video" else "Play video") { playing = playing?.let { it.copy(playing = !it.playing) } }, El("Button", "Like this video"), El("Button", "Subscribe"), El("Button", "Share"))
        page == "search" || query.isNotEmpty() -> listOf(El("Button", "Navigate up") { page = ""; query = "" }, field(query, "Search YouTube") { t, s -> query = t; if (s) page = "results" }) +
            if (page == "results") (1..3).map { n -> El("Item", "$query · part $n · 1.${n}M views · ${n + 3} minutes") { playing = SongRef("$query · part $n", null, "YouTube", true); page = "video" } }
            else listOf(El("Item", "Suggestion: ${query.ifEmpty { "news" }}") { query = query.ifEmpty { "news" }; page = "results" })
        else -> listOf(El("Button", "Search") { page = "search" }, El("Button", "Notifications"), El("Item", "10 easy dinners · Cooking with Sam · 220K views"), El("Item", "Why the sky is blue · 2M views"), El("Tab", "Home", "selected"), El("Tab", "Shorts"), El("Tab", "Subscriptions"))
    }

    private fun gmail(): List<El> {
        mail?.let { i ->
            val m = mails[i]
            return listOf(El("Button", "Navigate up") { mail = null }, El("Button", "Archive") { archived += m.subject; mails.removeAt(i); mail = null }, El("Button", "Delete") { mails.removeAt(i); mail = null }, El("Button", "Mark unread") { m.unread = true; mail = null },
                El("Text", m.subject), El("Text", m.from), El("Text", m.body), El("Button", "Reply"), El("Button", "Forward"))
        }
        return listOf(El("Button", "Open navigation drawer"), field(query, "Search in mail") { t, _ -> query = t }, El("Text", "Primary · ${mails.count { it.unread }} unread")) +
            mails.withIndex().filter { (_, m) -> query.isEmpty() || listOf(m.from, m.subject, m.body).any { it.contains(query, true) } }
                .map { (i, m) -> El("Item", "${if (m.unread) "Unread · " else ""}${m.from} · ${m.subject} · ${m.body}") { mail = i; m.unread = false } } + El("Button", "Compose")
    }

    private fun settings(): List<El> = when (page) {
        "connections" -> listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Connections")) + switches.keys.map { k -> El("Switch", SWITCH_NAMES.getValue(k), if (switches[k] == true) "on" else "off") { switches[k] = switches[k] != true } } + El("Item", "Data usage")
        "display" -> listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Display"), El("Checkbox", "Light", "on"), El("Checkbox", "Dark", "off"), El("Item", "Brightness · $brightness%"), El("Item", "Screen timeout · ${span(timeoutSeconds)}") { page = "timeout" })
        "timeout" -> listOf(El("Button", "Navigate up") { page = "display" }, El("Text", "Screen timeout")) + listOf(15, 30, 60, 120, 300).map { s -> El("Checkbox", span(s), if (timeoutSeconds == s) "on" else "off") { timeoutSeconds = s } }
        else -> listOf(field("", "Search settings") { _, _ -> }, El("Item", "Connections · Wi-Fi, Bluetooth, Airplane mode") { page = "connections" }, El("Item", "Sounds and vibration · Sound mode, Ringtone"), El("Item", "Notifications · Status bar, Do not disturb"),
            El("Item", "Display · Brightness, Dark mode, Screen timeout") { page = "display" }, El("Item", "Battery · Power saving, Charging"), El("Item", "Apps · Default apps, App settings"))
    }

    private fun span(seconds: Int) = if (seconds < 60) "$seconds seconds" else if (seconds == 60) "1 minute" else "${seconds / 60} minutes"

    private fun chrome(): List<El> {
        val q = TextNormalizer.normalize(query)
        val answers = when {
            "weather" in q || "طقس" in q -> listOf("Riyadh, Friday · 19°C · Sunny · Wind 11 km/h", "Tomorrow 21°C, light clouds")
            "exchange" in q || "dollar" in q || "دولار" in q || "riyal" in q -> listOf("1 US dollar = 3.75 Saudi riyal")
            else -> listOf("Results for $query", "Wikipedia: $query", "News about $query")
        }
        return listOf(field(if (query.isEmpty()) "" else "google.com/search?q=$query", "Search or type URL") { t, _ -> query = t }, El("Button", "Switch tabs"), El("Button", "More options")) + answers.map { El("Text", it) }
    }

    private fun open(name: String, page: String = "", query: String = "") {
        app = name; chat = null; mail = null; draft = ""; this.page = page; this.query = query
    }

    private fun back() {
        if (chat != null) chat = null else if (mail != null) mail = null else if (page.isNotEmpty()) page = "" else open("Home")
    }

    // ---- Built-in actions, as AndroidActionHandler reports them ---------------------------------- //

    override suspend fun execute(action: Action): ActionResult {
        actions += action
        return when (action) {
            is Action.Agent -> run(AgentCall(action.tool, action.args))
            is Action.OpenApp -> { open(action.label); ActionResult.Done(output = "${action.label} is now on screen") }
            is Action.SearchInApp -> { open(action.label, "results", action.query); ActionResult.Done(output = "Searched ${action.label} for \"${action.query}\".") }
            is Action.OpenPanel -> {
                open("Settings", when (action.panel) { SystemPanel.Wifi, SystemPanel.Bluetooth, SystemPanel.Internet, SystemPanel.MobileData -> "connections"; SystemPanel.Display -> "display"; else -> "" })
                ActionResult.Done()
            }
            is Action.SendViaApp -> sendVia(action)
            is Action.SendMessage -> { sent += Triple("SMS", action.displayName, action.body); ActionResult.Done() }
            is Action.Directions -> { opened = "directions ${action.place}"; ActionResult.Done(output = "Directions to ${action.place} are open in Maps.") }
            else -> ActionResult.Done()
        }
    }

    private suspend fun sendVia(a: Action.SendViaApp): ActionResult {
        open(a.label)
        if (a.label != "WhatsApp") return ActionResult.Done(output = "${a.label} is showing its chat picker with the message; the user chooses ${a.recipient} there.")
        val r = if (a.number != null) { chat = a.recipient; draft = a.body; writer.sendInOpened(a.packageName, a.recipient, a.body, filled = true) } else writer.send(a.packageName, a.recipient, a.body)
        return when (r) {
            ChatWriter.Result.Sent -> ActionResult.Done(output = "Sent to ${a.recipient} on ${a.label}.")
            is ChatWriter.Result.Written -> ActionResult.Done(output = "The message is written in the chat but not sent; the user taps Send.")
            is ChatWriter.Result.Draft -> ActionResult.Failed(FailReason.Blocked, output = "The user has an unfinished message in that chat; nothing was written or sent.")
            ChatWriter.Result.NoChat -> ActionResult.Failed(FailReason.NotFound, output = "No chat with ${a.recipient} could be opened in ${a.label}; nothing was sent.")
        }
    }

    // ---- Agent tools: the app's own where they need no Android, else as PhoneTools reports them ---- //

    override suspend fun preview(call: AgentCall): AgentPreview {
        fun ok(risk: Risk = Risk.Safe) = AgentPreview(call, risk, Reports(lang, now, true).summary(call), voiceApprovable = true)
        fun bad(why: String) = AgentPreview(call, Risk.Safe, call.tool, error = why)
        fun app(k: String) = call.str(k)?.let { Resolvers.appNamed(it, directory.apps) }
        fun file() = directory.files.any { it.path == call.str("path") }
        return when {
            deskTools.handles(call.tool) -> deskTools.preview(call)
            screenTools.handles(call.tool) -> screenTools.preview(call)
            call.tool == "open_file" && !file() -> bad("no such file; use a path from list_files")
            call.tool == "share" && call.str("path") != null && !file() -> bad("no such file; use a path from list_files")
            call.tool == "share" && call.str("text") == null && call.str("path") == null -> bad("give the text to share or the path of a file from list_files")
            call.tool == "app_info" || call.tool == "uninstall_app" -> if (app("name") == null) bad("no installed app by that name") else ok(if (call.tool == "app_info") Risk.Safe else Risk.Sensitive)
            (call.tool == "play_media" || call.tool == "share") && call.str("app") != null && app("app") == null -> bad("no installed app called \"${call.str("app")}\"")
            else -> ok()
        }
    }

    override suspend fun screenNow(): String? = screenTools.now()

    override suspend fun run(call: AgentCall): ActionResult {
        calls += call
        if (screenTools.handles(call.tool)) return screenTools.run(call)
        if (!deskTools.handles(call.tool)) return phone(call)
        val before = desk.opened.size
        return deskTools.run(call).also {
            if (desk.opened.size > before) when (noteTitles[desk.opened.last()]) {
                "Khaled" -> { open("WhatsApp"); chat = "Khaled" }
                "Lina Park" -> { open("Gmail"); mail = mails.indexOfFirst { it.from == "Lina Park" }.takeIf { it >= 0 } }
                else -> open("Instagram")
            }
        }
    }

    private fun phone(c: AgentCall): ActionResult {
        val r = Reports(lang, now, true)
        fun level(old: Int) = (c.int("percent") ?: (old + (c.change(15) ?: 0))).coerceIn(0, 100)
        return when (c.tool) {
            "set_volume" -> VolumeStream.entries.first { it.name.equals(c.str("stream"), true) }.let { s -> volume[s] = level(volume.getValue(s)); r.volume(s, volume.getValue(s)).done() }
            "set_brightness" -> { brightness = level(brightness); r.brightness(brightness, autoTurnedOff = true).done() }
            "set_ringer" -> { ringer = RingerMode.entries.first { it.name.equals(c.str("mode"), true) }; r.ringer(ringer).done() }
            "set_screen_timeout" -> { timeoutSeconds = c.int("seconds")!!; r.screenTimeout(timeoutSeconds).done() }
            "switch_setting" -> AgentTools.setting(c.str("setting"))!!.let { s -> val on = c.bool("on") == true; val was = switches.put(s, on); (if (was == on) r.switchedAlready(s, on) else r.switched(s, on)).done() }
            "check_setting" -> AgentTools.setting(c.str("setting"))!!.let { r.switchState(it, switches[it]).done() }
            "media" -> {
                val s = playing ?: return r.nowPlaying(null).done()
                val command = when (c.str("action")) { "pause" -> MediaCommand.Pause; "next" -> MediaCommand.Next; "previous" -> MediaCommand.Previous; "toggle" -> if (s.playing) MediaCommand.Pause else MediaCommand.Play; else -> MediaCommand.Play }
                playing = if (command == MediaCommand.Next || command == MediaCommand.Previous) SongRef("Wait", "M83", s.app, true) else s.copy(playing = command == MediaCommand.Play)
                r.media(command).done()
            }
            "play_media" -> {
                val app = c.str("app")?.let { Resolvers.appNamed(it, directory.apps)?.label }
                playing = SongRef(c.str("query") ?: "a mix", null, app ?: "Spotify", true)
                r.played(c.str("query"), app, playing = true).done()
            }
            "now_playing" -> r.nowPlaying(playing).done()
            "clock" -> if (c.str("action") == "next") r.nextAlarm(null).done() else r.clockShown(c.str("what") == "timers", cancel = c.str("action") == "cancel").done()
            "open_camera" -> { open("Camera"); r.camera(c.str("mode") ?: "photo").done() }
            "compose_email" -> { opened = "mail to ${c.str("to")}: ${c.str("subject")} / ${c.str("body")}"; open("Gmail"); r.email(c.str("to"), c.str("to")?.takeIf { '@' in it }).done() }
            "web_search" -> { open("Chrome", query = c.str("query").orEmpty()); ActionResult.Done(output = "The web results for \"$query\" are on screen.") }
            "open_url" -> { opened = c.str("url").orEmpty(); open("Chrome", query = opened); ActionResult.Done(output = "Opened $opened.") }
            "find_places" -> { opened = "places ${c.str("query")}"; open("Maps"); r.places(c.str("query").orEmpty()).done() }
            "open_file" -> { opened = c.str("path")!!.substringAfterLast('/'); ActionResult.Done(output = "Opened $opened.") }
            "share" -> { opened = "share ${c.str("path") ?: c.str("text")} with ${c.str("app")} to ${c.str("to")}"; r.handedOver(c.str("app"), c.str("to")).done() }
            "app_info" -> ActionResult.Done(output = "App info for ${c.str("name")} is open.")
            "uninstall_app" -> { opened = "uninstall ${c.str("name")}"; ActionResult.Done(output = "Android is asking the user to confirm uninstalling ${c.str("name")}.") }
            "read_clipboard" -> r.clipboard(clipboard.ifEmpty { null }).done()
            "copy_text" -> { clipboard = c.str("text").orEmpty(); r.copied().done() }
            else -> ActionResult.Failed(FailReason.Unsupported, output = "unknown tool ${c.tool}")
        }
    }

    private companion object {
        const val MINUTE = 60_000L
        val SWITCH_NAMES = mapOf(DeviceSwitch.Wifi to "Wi-Fi", DeviceSwitch.Bluetooth to "Bluetooth", DeviceSwitch.MobileData to "Mobile data", DeviceSwitch.AirplaneMode to "Airplane mode")
    }
}
