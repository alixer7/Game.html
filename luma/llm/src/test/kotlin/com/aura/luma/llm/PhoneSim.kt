package com.aura.luma.llm

import com.aura.core.assistant.BASE_MS
import com.aura.core.assistant.FakeDirectory
import com.aura.core.assistant.MutableClock
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.AgentPreview
import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.Calculator
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.exec.ActionHandler
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Fuzzy
import com.aura.core.assistant.text.TextNormalizer
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

/** Something listed on a pretend screen. */
class El(
    val role: String,
    val label: String,
    vararg val flags: String,
    val type: ((text: String, submit: Boolean) -> Unit)? = null,
    val tap: (() -> Unit)? = null,
)

/**
 * A pretend phone for [BrainBench]: apps whose screens react to taps and typing, notifications,
 * messages, a calendar and settings, answering Luma's tools in the words the real phone uses
 * (`AndroidAgentHost`, `ScreenControl`). It is Friday 18 December 2026, 10:30.
 */
class PhoneSim : AgentHost, ActionHandler {
    val clock = MutableClock()
    private val now: ZonedDateTime get() = Instant.ofEpochMilli(clock.ms).atZone(ZoneOffset.UTC)

    val directory = FakeDirectory().apply {
        apps = listOf(
            AppRef("com.whatsapp", "WhatsApp", listOf("واتساب")), AppRef("com.google.android.youtube", "YouTube", listOf("يوتيوب")), AppRef("com.google.android.gm", "Gmail"),
            AppRef("com.android.settings", "Settings", listOf("الإعدادات")), AppRef("com.instagram.android", "Instagram", listOf("انستغرام")), AppRef("com.android.chrome", "Chrome"),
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
            FileRef("/storage/emulated/0/Download/invoice-november.pdf", "invoice-november.pdf", 182_000, BASE_MS - 2 * 86_400_000L, "application/pdf"),
            FileRef("/storage/emulated/0/Download/flight-ticket.pdf", "flight-ticket.pdf", 96_000, BASE_MS - 86_400_000L, "application/pdf"),
            FileRef("/storage/emulated/0/Documents/cv-2026.pdf", "cv-2026.pdf", 210_000, BASE_MS - 40 * 86_400_000L, "application/pdf"),
            FileRef("/storage/emulated/0/DCIM/Camera/IMG_20261217_120000.jpg", "IMG_20261217_120000.jpg", 3_000_000, BASE_MS - 86_400_000L, "image/jpeg"),
        )
    }

    // ---- What tasks check ------------------------------------------------------------------- //

    class Event(val title: String, val start: ZonedDateTime, val end: ZonedDateTime, val place: String? = null)
    class Note(val key: String, val app: String, val title: String, val text: String, val canReply: Boolean, val open: () -> Unit = {})
    class Mail(val from: String, val subject: String, val body: String, var unread: Boolean = true)

    val calls = ArrayList<AgentCall>()
    val actions = ArrayList<Action>()
    val reminders = ArrayList<Pair<String, ZonedDateTime>>()
    val notes = arrayListOf("Office door code is 4471")
    val events = arrayListOf(event("Team meeting", 19, 15, 16, "Room 2"), event("Dentist", 21, 11, 12, "Dr. Lee's clinic"), event("Call with the bank", 18, 13, 14))
    /** Chat messages sent in apps: app, chat, text. */
    val sent = ArrayList<Triple<String, String, String>>()
    val replies = ArrayList<Pair<String, String>>()
    val volume = hashMapOf("media" to 60, "ring" to 80, "notification" to 50, "alarm" to 90)
    var brightness = 45
    var ringer = "normal"
    var playing: String? = "Midnight City by M83 on Spotify"
    var paused = false
    var clipboard = ""
    val mails = arrayListOf(
        Mail("Noon Weekly", "Big deals this week", "Up to 60% off everything."), Mail("Lina Park", "Contract draft", "Hi, please check section 4 before Monday. Lina"),
        Mail("GitHub", "Your weekly digest", "3 new stars."), Mail("HR", "Holiday schedule", "The office is closed on 25 December.", unread = false),
    )
    val archived = ArrayList<String>()
    val switches = linkedMapOf("Wi-Fi" to true, "Bluetooth" to true, "Mobile data" to true, "Airplane mode" to false)
    var whatsAppTheme = "System default"
    var liked = false
    var notifications = listOf(
        Note("k1", "WhatsApp", "Khaled", "Are you coming to football tonight?", true) { app = "WhatsApp"; chat = "Khaled" },
        Note("k2", "Instagram", "Instagram", "nora_h started following you.", false),
        Note("k3", "Gmail", "Lina Park", "Contract draft: Hi, please check section 4 before Monday.", true) { app = "Gmail"; mail = 1 },
    )

    private fun event(title: String, day: Int, from: Int, to: Int, place: String? = null) = LocalDate.of(2026, 12, day).let { Event(title, it.atTime(from, 0).atZone(ZoneOffset.UTC), it.atTime(to, 0).atZone(ZoneOffset.UTC), place) }

    // ---- Screens ------------------------------------------------------------------------------ //

    var app = "Home"
    private var chat: String? = null
    private var draft = ""
    private var mail: Int? = null
    private var page = ""
    private var query = ""
    private val chats = linkedMapOf(
        "Sara Ahmed" to arrayListOf("Did you see the photos?", "Yes, lovely!"), "Family" to arrayListOf("Mom: Dinner is at 8 tonight", "Dad: I'll bring dessert"),
        "Work group" to arrayListOf("Omar: The report is ready", "Lina: Great, sending it at 4"), "Khaled" to arrayListOf("Are you coming to football tonight?"),
    )

    private fun screen(): List<El> = when (app) {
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
        "Spotify" -> listOf(El("Button", "Search"), El("Text", "Good morning"), El("Item", "Liked Songs"), El("Item", "Now playing: ${playing ?: "nothing"}"), El("Button", if (paused) "Play" else "Pause") { paused = !paused })
        else -> listOf(El("Text", app), El("Button", "More options"))
    }

    private fun whatsApp(): List<El> {
        val c = chat
        if (c != null) return listOf(El("Button", "Navigate up") { chat = null }, El("Item", c), El("Button", "Video call"), El("Button", "Voice call"), El("Button", "More options")) +
            chats.getOrPut(c) { ArrayList() }.map { El("Text", it) } +
            listOf(El("Field", draft.ifEmpty { "Message" }, "text field", type = { t, _ -> draft = t }), El("Button", "Attach"), El("Button", "Camera")) +
            if (draft.isEmpty()) El("Button", "Voice message, hold to record") else El("Button", "Send") { sent += Triple("WhatsApp", c, draft); chats.getValue(c) += "Me: $draft"; draft = "" }
        if (page == "menu") return listOf(El("Item", "New group"), El("Item", "Linked devices"), El("Item", "Starred messages"), El("Item", "Settings") { page = "settings" })
        if (page == "settings") return listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Settings"), El("Item", "Account · Security notifications, change number"), El("Item", "Privacy · Block contacts, disappearing messages"),
            El("Item", "Chats · Theme, wallpapers, chat history") { page = "chats" }, El("Item", "Notifications · Message, group and call tones"), El("Item", "Storage and data · Network usage, auto-download"))
        if (page == "chats") return listOf(El("Button", "Navigate up") { page = "settings" }, El("Text", "Chats"), El("Item", "Theme · $whatsAppTheme") { page = "theme" }, El("Item", "Wallpaper"), El("Switch", "Enter is send", "off"), El("Item", "Chat backup"))
        if (page == "theme") return listOf(El("Text", "Choose theme")) + listOf("System default", "Light", "Dark").map { t -> El("Checkbox", t, if (picked == t) "on" else "off") { picked = t } } +
            listOf(El("Button", "Cancel") { page = "chats" }, El("Button", "OK") { whatsAppTheme = picked; page = "chats" })
        return listOf(El("Text", "WhatsApp"), El("Button", "Camera"), El("Button", "More options") { page = "menu"; picked = whatsAppTheme }, El("Field", "Search", "text field", type = { t, _ -> query = t })) +
            chats.filterKeys { query.isEmpty() || it.contains(query, true) }.map { (name, m) -> El("Item", "$name · ${m.last()} · 09:41") { chat = name; draft = ""; query = "" } } +
            listOf(El("Button", "New chat"), El("Tab", "Chats", "selected"), El("Tab", "Updates"), El("Tab", "Calls"))
    }

    private var picked = ""

    private fun youTube(): List<El> = when {
        page == "video" -> listOf(El("Text", playing.orEmpty()), El("Button", if (paused) "Play video" else "Pause video") { paused = !paused }, El("Button", "Like this video"), El("Button", "Subscribe"), El("Button", "Share"))
        page == "search" || query.isNotEmpty() -> listOf(El("Button", "Navigate up") { page = ""; query = "" }, El("Field", query.ifEmpty { "Search YouTube" }, "text field", type = { t, s -> query = t; if (s) page = "results" })) +
            if (page == "results") (1..3).map { n -> El("Item", "$query · part $n · 1.${n}M views · ${n + 3} minutes") { playing = "$query · part $n on YouTube"; paused = false; page = "video" } } else listOf(El("Item", "Suggestion: ${query.ifEmpty { "news" }}"))
        else -> listOf(El("Button", "Search") { page = "search" }, El("Button", "Notifications"), El("Item", "10 easy dinners · Cooking with Sam · 220K views"), El("Item", "Why the sky is blue · 2M views"), El("Tab", "Home", "selected"), El("Tab", "Shorts"), El("Tab", "Subscriptions"))
    }

    private fun gmail(): List<El> {
        mail?.let { i ->
            val m = mails[i]
            return listOf(El("Button", "Navigate up") { mail = null }, El("Button", "Archive") { archived += m.subject; mails.removeAt(i); mail = null }, El("Button", "Delete") { mails.removeAt(i); mail = null }, El("Button", "Mark unread"),
                El("Text", m.subject), El("Text", m.from), El("Text", m.body), El("Button", "Reply"), El("Button", "Forward"))
        }
        return listOf(El("Button", "Open navigation drawer"), El("Item", "Search in mail"), El("Text", "Primary · ${mails.count { it.unread }} unread")) +
            mails.mapIndexed { i, m -> El("Item", "${if (m.unread) "Unread · " else ""}${m.from} · ${m.subject} · ${m.body}") { mail = i; m.unread = false } } + El("Button", "Compose")
    }

    private fun settings(): List<El> = when (page) {
        "connections" -> listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Connections")) + switches.keys.map { k -> El("Switch", k, if (switches[k] == true) "on" else "off") { switches[k] = switches[k] != true } } + El("Item", "Data usage")
        "display" -> listOf(El("Button", "Navigate up") { page = "" }, El("Text", "Display"), El("Checkbox", "Light", "on"), El("Checkbox", "Dark", "off"), El("Item", "Brightness · $brightness%"), El("Item", "Screen timeout · 30 seconds") { page = "timeout" })
        "timeout" -> listOf(El("Button", "Navigate up") { page = "display" }, El("Text", "Screen timeout")) + listOf("15 seconds", "30 seconds", "1 minute", "2 minutes", "5 minutes").map { t -> El("Checkbox", t, if (timeout == t) "on" else "off") { timeout = t } }
        else -> listOf(El("Item", "Search settings"), El("Item", "Connections · Wi-Fi, Bluetooth, Airplane mode") { page = "connections" }, El("Item", "Sounds and vibration · Sound mode, Ringtone"), El("Item", "Notifications · Status bar, Do not disturb"),
            El("Item", "Display · Brightness, Dark mode, Screen timeout") { page = "display" }, El("Item", "Battery · Power saving, Charging"), El("Item", "Apps · Default apps, App settings"))
    }

    var timeout = "30 seconds"

    private fun chrome(): List<El> {
        val q = TextNormalizer.normalize(query)
        val answers = when {
            "weather" in q || "طقس" in q -> listOf("Riyadh, Friday · 19°C · Sunny · Wind 11 km/h", "Tomorrow 21°C, light clouds")
            "exchange" in q || "dollar" in q || "دولار" in q -> listOf("1 US dollar = 3.75 Saudi riyal")
            else -> listOf("Results for $query", "Wikipedia: $query", "News about $query")
        }
        return listOf(El("Field", if (query.isEmpty()) "Search or type URL" else "google.com/search?q=$query", "text field", type = { t, _ -> query = t }), El("Button", "Switch tabs"), El("Button", "More options")) + answers.map { El("Text", it) }
    }

    private var listed: List<El> = emptyList()

    fun screenText(): String {
        listed = screen()
        val pkg = directory.apps.firstOrNull { it.label == app }?.packageName ?: "com.aura.launcher"
        return "App: $app ($pkg)\n" + listed.withIndex().joinToString("\n") { (i, e) ->
            "[${i + 1}] ${e.role} \"${e.label}\"" + if (e.flags.isEmpty()) "" else e.flags.joinToString(", ", " (", ")")
        }
    }

    private fun open(name: String, page: String = "", query: String = "") {
        app = name; chat = null; mail = null; draft = ""; this.page = page; this.query = query
    }

    // ---- Built-in actions, as AndroidActionHandler reports them ---------------------------------- //

    override suspend fun execute(action: Action): ActionResult {
        actions += action
        return when (action) {
            is Action.Agent -> run(AgentCall(action.tool, action.args))
            is Action.OpenApp -> { open(action.label); ActionResult.Done(output = "${action.label} is now on screen") }
            is Action.SearchInApp -> { open(action.label, "results", action.query); if (action.label == "YouTube") page = "results"; ActionResult.Done(output = "Searched ${action.label} for \"${action.query}\".") }
            is Action.OpenPanel -> { open("Settings", when (action.panel) { SystemPanel.Wifi, SystemPanel.Bluetooth, SystemPanel.Internet, SystemPanel.MobileData -> "connections"; SystemPanel.Display -> "display"; else -> "" }); ActionResult.Done() }
            is Action.SendViaApp -> if (action.label == "WhatsApp") { sent += Triple("WhatsApp", action.recipient, action.body); open("WhatsApp"); chat = action.recipient; ActionResult.Done(output = "Sent to ${action.recipient} on WhatsApp.") }
                else ActionResult.Done(output = "${action.label} is showing its chat picker with the message; ${action.recipient} must be chosen there.")
            is Action.SendMessage -> { sent += Triple("SMS", action.displayName, action.body); ActionResult.Done() }
            else -> ActionResult.Done()
        }
    }

    // ---- Agent tools, as AndroidAgentHost previews and runs them ----------------------------------- //

    override suspend fun preview(call: AgentCall): AgentPreview {
        fun ok(risk: Risk = Risk.Safe) = AgentPreview(call, risk, call.tool + " " + call.args, voiceApprovable = true)
        fun bad(why: String) = AgentPreview(call, Risk.Safe, call.tool, error = why)
        return when (call.tool) {
            "tap", "long_press", "type_text" -> {
                val (e, why) = element(call)
                when {
                    e == null -> bad(why!!)
                    call.tool == "type_text" && e.type == null -> bad("element ${call.int("element")} is not a text field")
                    call.tool != "type_text" && SENSITIVE.containsMatchIn(TextNormalizer.normalize(e.label)) -> ok(Risk.Sensitive)
                    call.tool == "type_text" && call.bool("submit") == true && !SEARCH.containsMatchIn(TextNormalizer.normalize(e.label)) -> ok(Risk.Sensitive)
                    else -> ok()
                }
            }
            "open_notification", "dismiss_notification" -> if (note(call) == null) bad("no notification with that key; list notifications again") else ok()
            "reply_notification" -> note(call).let { n -> if (n == null) bad("no notification with that key; list notifications again") else if (!n.canReply) bad("that notification has no reply action") else ok(Risk.Sensitive) }
            "add_event" -> if (AgentTime.parse(call.str("start").orEmpty(), now) == null) bad("start must be a date and time like 2026-12-21 09:30") else ok(Risk.Undoable)
            "add_reminder" -> AgentTime.parse(call.str("at").orEmpty(), now).let { if (it == null) bad("at must be a date and time like 2026-12-21 09:30, or 'in 20 minutes'") else if (!it.isAfter(now)) bad("that time has passed") else ok(Risk.Undoable) }
            "open_file" -> if (directory.files.none { it.path == call.str("path") }) bad("no such file; use a path from list_files") else ok()
            "app_info", "uninstall_app" -> if (Resolvers.appNamed(call.str("name").orEmpty(), directory.apps) == null) bad("no installed app by that name") else ok(if (call.tool == "app_info") Risk.Safe else Risk.Sensitive)
            else -> ok()
        }
    }

    private fun element(c: AgentCall): Pair<El?, String?> {
        val n = c.int("element") ?: return null to "missing element"
        val label = c.str("label")
        fun same(e: El) = label == null || TextNormalizer.normalize(e.label).let { x -> TextNormalizer.normalize(label).let { y -> x == y || (y.isNotEmpty() && (x.startsWith(y) || y.startsWith(x))) || Fuzzy.score(y, x) >= 0.85f } }
        listed.getOrNull(n - 1)?.takeIf(::same)?.let { return it to null }
        if (label == null) return null to "element $n is not on screen any more; read the screen again"
        val matches = listed.filter(::same)
        return if (matches.size == 1) matches[0] to null else null to if (matches.isEmpty()) "no element shows \"$label\" now; read the screen again" else "several elements show \"$label\"; read the screen and use the number"
    }

    private fun note(c: AgentCall): Note? = c.str("key")?.let { k -> notifications.getOrNull((k.removePrefix("n").toIntOrNull() ?: 0) - 1) }

    override suspend fun screenNow(): String = screenText()

    override suspend fun run(call: AgentCall): ActionResult {
        calls += call
        return ActionResult.Done(output = answer(call))
    }

    private fun answer(c: AgentCall): String = when (c.tool) {
        "read_screen" -> screenText()
        "tap", "long_press" -> element(c).first?.let { e -> e.tap?.invoke(); "Tapped [${c.int("element")}] ${e.role} \"${e.label}\".\nNow on screen:\n${screenText()}" } ?: "error: no such element"
        "type_text" -> element(c).first?.let { e ->
            e.type!!(c.str("text").orEmpty(), c.bool("submit") == true)
            "Typed into [${c.int("element")}] ${e.role} \"${e.label}\"." + (if (c.bool("submit") == true) " Pressed the keyboard's action key." else "") + "\nNow on screen:\n${screenText()}"
        } ?: "error: no such element"
        "scroll" -> "error: nothing here scrolls ${c.str("direction")}"
        "go_back" -> { if (chat != null) chat = null else if (mail != null) mail = null else if (page.isNotEmpty()) page = "" else open("Home"); "Pressed Back." }
        "go_home" -> { open("Home"); "Went to the home screen." }
        "wait" -> "Waited."
        "list_notifications" -> notifications.withIndex().filter { (_, n) -> c.str("app") == null || n.app.contains(c.str("app")!!, true) }
            .joinToString("\n") { (i, n) -> "n${i + 1} · ${n.app} · ${n.title}: ${n.text}${if (n.canReply) " (can reply)" else ""} · ${5 * (i + 1)}m ago" }.ifEmpty { "No notifications." }
        "open_notification" -> note(c)!!.let { n -> open(n.app); n.open(); "Opened the notification from ${n.title}." }
        "dismiss_notification" -> note(c)!!.let { n -> notifications = notifications - n; "Dismissed." }
        "reply_notification" -> note(c)!!.let { n -> replies += n.title to c.str("text").orEmpty(); "Replied to ${n.title}." }
        "read_messages" -> readMessages(c.str("who"))
        "recent_calls" -> "Omar Hassan · missed · 40m ago\nMom · incoming · 3h ago · 4m 10s\n+15559999 · missed · Thu 17 Dec 2026\nSara Ahmed · outgoing · Thu 17 Dec 2026 · 1m 2s"
        "contact_details" -> when (val r = Resolvers.resolveContact(c.str("who").orEmpty(), directory.contacts())) {
            is Resolution.Found -> "${r.item.name}: " + r.item.phones.joinToString(", ") { "${it.type.name.lowercase()} ${it.number}" }
            else -> "No contact named ${c.str("who")}."
        }
        "list_events" -> events.sortedBy { it.start }.filter { it.start.toLocalDate() <= now.toLocalDate().plusDays((c.int("days") ?: 1).toLong()) }
            .joinToString("\n") { "${fmt(it.start)}–${it.end.format(HM)} · ${it.title}${it.place?.let { p -> " · $p" } ?: ""}" }.ifEmpty { "No events." }
        "add_event" -> AgentTime.parse(c.str("start").orEmpty(), now)!!.let { s ->
            events += Event(c.str("title").orEmpty(), s, c.str("end")?.let { AgentTime.parse(it, now) } ?: s.plusHours(1), c.str("location")); "Added “${c.str("title")}” on ${fmt(s)}."
        }
        "add_reminder" -> AgentTime.parse(c.str("at").orEmpty(), now)!!.let { at -> reminders += c.str("text").orEmpty() to at; "Reminder ${reminders.size} set for ${fmt(at)}." }
        "list_reminders" -> reminders.withIndex().joinToString("\n") { (i, r) -> "id ${i + 1} · ${fmt(r.second)} · ${r.first}" }.ifEmpty { "No reminders." }
        "cancel_reminder" -> (c.int("id") ?: 0).let { id -> if (id in 1..reminders.size) { reminders.removeAt(id - 1); "Cancelled." } else "error: no reminder with that id" }
        "add_note" -> { notes += c.str("text").orEmpty(); "Saved as note ${notes.size}." }
        "find_notes" -> notes.withIndex().filter { (_, n) -> c.str("query") == null || TextNormalizer.normalize(n).contains(TextNormalizer.normalize(c.str("query")!!)) }.joinToString("\n") { (i, n) -> "id ${i + 1} · Thu 17 Dec 2026 · $n" }.ifEmpty { "No notes." }
        "media" -> { when (c.str("action")) { "pause" -> paused = true; "play" -> paused = false; "toggle" -> paused = !paused; else -> playing = "another song" }; "Sent ${c.str("action")} to the media player." }
        "play_media" -> { playing = "${c.str("query")} on ${c.str("app") ?: "the music app"}"; paused = false; "Asked ${c.str("app") ?: "the music app"} to play \"${c.str("query")}\"." }
        "set_volume" -> { volume[c.str("stream")!!] = c.int("percent")!!; "Volume set to ${c.int("percent")}%." }
        "set_brightness" -> { brightness = c.int("percent")!!; "Brightness set (auto-brightness turned off)." }
        "set_ringer" -> { ringer = c.str("mode")!!; "Ringer set to $ringer." }
        "web_search" -> { open("Chrome", query = c.str("query").orEmpty()); "Searched the web for \"${c.str("query")}\"." }
        "open_url" -> { open("Chrome", query = c.str("url").orEmpty()); "Opened ${c.str("url")}." }
        "list_files" -> directory.files.filter { f ->
            (c.str("query") == null || f.name.contains(c.str("query")!!, true)) && ((c.int("days") ?: 0) == 0 || f.modifiedMs > clock.ms - c.int("days")!! * 86_400_000L) && when (c.str("kind")) {
                "image" -> f.mime == "image/jpeg"; "document" -> f.mime == "application/pdf"; "download" -> "/Download/" in f.path; null, "any" -> true; else -> false
            }
        }.joinToString("\n") { "${it.path} · ${it.sizeBytes / 1024} KB · ${fmt(Instant.ofEpochMilli(it.modifiedMs).atZone(ZoneOffset.UTC))}" }.ifEmpty { "No matching files." }
        "open_file" -> "Opened ${c.str("path")!!.substringAfterLast('/')}."
        "share" -> "The share sheet is open; the user picks where to send it."
        "list_apps" -> directory.apps.filter { c.str("query") == null || it.label.contains(c.str("query")!!, true) }.joinToString(", ") { it.label }.ifEmpty { "No matching apps." }
        "app_info" -> "Opened App info for ${c.str("name")}."
        "uninstall_app" -> "Android is asking the user to confirm uninstalling ${c.str("name")}."
        "read_clipboard" -> if (clipboard.isEmpty()) "The clipboard is empty, or Android hides it while Aura is not the app in front." else "Clipboard: $clipboard"
        "copy_text" -> { clipboard = c.str("text").orEmpty(); "Copied." }
        "calculate" -> try { "= ${Calculator.evaluate(c.str("expression").orEmpty())}" } catch (e: Calculator.Error) { "error: ${e.message}" }
        else -> "error: unknown tool"
    }

    private fun readMessages(who: String?): String {
        val threads = linkedMapOf(
            "Sara Ahmed" to listOf("Sara Ahmed · 2h ago: Can we move lunch to 1:30?", "Me · 3h ago: See you at 1"), "Mom" to listOf("Mom · 5h ago: Did you eat breakfast?"), "Bank" to listOf("Bank · Thu 17 Dec 2026: Your code is 882110"),
        )
        if (who == null) return threads.values.joinToString("\n") { it.first() }
        val name = (Resolvers.resolveContact(who, directory.contacts()) as? Resolution.Found)?.item?.name ?: who
        return threads.entries.firstOrNull { it.key.equals(name, true) }?.value?.joinToString("\n") ?: "No messages with $who."
    }

    private fun fmt(z: ZonedDateTime) = z.format(FMT)

    private companion object {
        val FMT: DateTimeFormatter = DateTimeFormatter.ofPattern("EEE d MMM HH:mm", Locale.ENGLISH)
        val HM: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm", Locale.ENGLISH)
        val SENSITIVE = Regex("\\b(send|pay|buy|purchase|order|delete|remove|call|post|publish|confirm|submit|subscribe|install|uninstall)\\b")
        val SEARCH = Regex("search|find|url|بحث")
    }
}
