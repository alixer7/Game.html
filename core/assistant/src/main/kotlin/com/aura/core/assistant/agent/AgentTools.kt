package com.aura.core.assistant.agent

import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.provider.ToolSpec
import com.aura.core.model.config.AiProviderPrefs
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import kotlinx.serialization.json.putJsonObject

/**
 * What a tool's result may reveal, and so which sharing choice must be on before the tool is
 * offered to an external provider. Every tool is offered to the on-device model: nothing it
 * reads leaves the phone.
 */
enum class Exposure { None, AppNames, Screen, Notifications, Messages, Contacts, Calendar, Notes, Files, Status, Briefing }

/** One of Luma's agent tools: its definition for models and how much care it needs. */
data class AgentTool(
    val spec: ToolSpec,
    val exposure: Exposure,
    /** Runtime capability it cannot run without (checked before it runs), if any. */
    val capability: String? = null,
    /** Risk before the device looks at the arguments; [AgentHost.preview] may raise it. */
    val baseRisk: Risk = Risk.Safe,
    /** Brings something new on screen; the result then includes it, if the model may see screens. */
    val showsScreen: Boolean = false,
) {
    /** Reads or operates other apps' screens, which the user can switch off. */
    val needsScreenControl: Boolean get() = capability == "accessibility.screen"
}

/** A tool call from a model, with its arguments as given (nulls removed). */
data class AgentCall(val tool: String, val args: JsonObject) {
    fun str(k: String): String? = (args[k] as? JsonPrimitive)?.contentOrNull?.trim()?.takeIf { it.isNotEmpty() && it != "null" }
    fun int(k: String): Int? = (args[k] as? JsonPrimitive)?.let { it.intOrNull ?: it.contentOrNull?.toDoubleOrNull()?.toInt() }
    fun bool(k: String): Boolean? = (args[k] as? JsonPrimitive)?.booleanOrNull

    /** "up", "down" or a number of points: how far to move a level, [step] points when not said. */
    fun change(step: Int): Int? = when (str("change")) {
        null -> null
        "up" -> step
        "down" -> -step
        else -> int("change")
    }
}

/**
 * What the device makes of a call before running it: the call with names resolved (an element
 * number pinned to its label, a contact to a number), how risky it is, and one line describing
 * it for the approval card. [error] instead when the call cannot be run as given.
 */
data class AgentPreview(
    val call: AgentCall,
    val risk: Risk,
    val summary: String,
    val voiceApprovable: Boolean = false,
    val error: String? = null,
)

/** Runs agent tools on the device (implemented by the Android layer). */
interface AgentHost {
    suspend fun preview(call: AgentCall): AgentPreview

    /** Runs a previewed call; [ActionResult.Done.output] is what the model reads back. */
    suspend fun run(call: AgentCall): ActionResult

    /** What is on screen once whatever was just opened has settled; null when it can't be read. */
    suspend fun screenNow(): String? = null
}

/**
 * The agent tools Luma can call besides its command tools ([com.aura.core.assistant.provider.ToolBridge]):
 * working inside other apps through the screen, notifications, messages, the calendar, reminders,
 * notes, media, device settings, the web and files.
 */
object AgentTools {
    private fun str(desc: String) = buildJsonObject { put("type", "string"); put("description", desc) }
    private fun int(desc: String, min: Int, max: Int) = buildJsonObject { put("type", "integer"); put("description", desc); put("minimum", min); put("maximum", max) }
    private fun bool(desc: String) = buildJsonObject { put("type", "boolean"); put("description", desc) }
    private fun enum(desc: String, values: List<String>) = buildJsonObject {
        put("type", "string")
        put("description", desc)
        putJsonArray("enum") { values.forEach { add(JsonPrimitive(it)) } }
    }

    private fun tool(
        name: String,
        description: String,
        exposure: Exposure = Exposure.None,
        capability: String? = null,
        risk: Risk = Risk.Safe,
        required: List<String> = emptyList(),
        props: Map<String, JsonObject> = emptyMap(),
        showsScreen: Boolean = false,
    ) = AgentTool(
        ToolSpec(
            name, description,
            buildJsonObject {
                put("type", "object")
                putJsonObject("properties") { props.forEach { (k, v) -> put(k, v) } }
                putJsonArray("required") { required.forEach { add(JsonPrimitive(it)) } }
                put("additionalProperties", false)
            },
        ),
        exposure, capability, risk, showsScreen,
    )

    private const val SCREEN = "accessibility.screen"
    private const val REPEAT = "How often it comes back: daily, weekdays, weekly, monthly, yearly, mon,wed, every 2 hours; empty for once"

    val all: List<AgentTool> = listOf(
        // ---- Working in other apps ----
        tool("read_screen", "List what is on screen now, in the app in front: numbered elements with their text. Do this after opening an app and after every change, before tapping or typing.", Exposure.Screen, SCREEN),
        tool("tap", "Tap element number `element` from the latest read_screen. `label` is its text as listed.", Exposure.Screen, SCREEN,
            required = listOf("element", "label"), props = mapOf("element" to int("Element number", 1, 400), "label" to str("The element's text"))),
        tool("long_press", "Long-press element number `element` from the latest read_screen.", Exposure.Screen, SCREEN,
            required = listOf("element", "label"), props = mapOf("element" to int("Element number", 1, 400), "label" to str("The element's text"))),
        tool("type_text", "Type into text field number `element` (replaces its text). submit=true also presses the keyboard's action key (search, go, send).", Exposure.Screen, SCREEN,
            required = listOf("element", "text"), props = mapOf("element" to int("Element number", 1, 400), "text" to str("Text to type"), "submit" to bool("Press the keyboard action key afterwards"))),
        tool("scroll", "Scroll the screen, or scrollable element `element`, to see more.", Exposure.Screen, SCREEN,
            required = listOf("direction"), props = mapOf("direction" to enum("Where the content should move from", listOf("down", "up", "left", "right")), "element" to int("Scrollable element number", 1, 400))),
        tool("go_back", "Press Back.", capability = "accessibility.global_action", showsScreen = true),
        tool("go_home", "Go to the home screen.", capability = "accessibility.global_action"),
        tool("wait", "Wait for the screen to finish loading.", required = listOf("seconds"), props = mapOf("seconds" to int("Seconds", 1, 10)), showsScreen = true),

        // ---- Notifications ----
        tool("list_notifications", "List current notifications with their keys (newest first), optionally from one app.", Exposure.Notifications, "notifications.read",
            props = mapOf("app" to str("App name to filter by"))),
        tool("open_notification", "Open a notification (as tapping it).", Exposure.Notifications, "notifications.read", required = listOf("key"), props = mapOf("key" to str("Notification key from list_notifications")), showsScreen = true),
        tool("reply_notification", "Reply to a message notification with text. The user approves the exact text.", Exposure.Notifications, "notifications.read", Risk.Sensitive,
            required = listOf("key", "text"), props = mapOf("key" to str("Notification key"), "text" to str("Reply text"))),
        tool("dismiss_notification", "Dismiss a notification.", Exposure.Notifications, "notifications.read", required = listOf("key"), props = mapOf("key" to str("Notification key"))),
        tool("clear_notifications", "Clear all notifications, or all from one app.", Exposure.Notifications, "notifications.read", Risk.Sensitive, props = mapOf("app" to str("App name; empty for all"))),

        // ---- People and messages ----
        // No capability: texts need the SMS permission, chats waiting on the shade notification access, and either will do.
        tool("read_messages", "Read recent messages, optionally only those with one person.", Exposure.Messages,
            props = mapOf("who" to str("Contact name or number"), "count" to int("How many", 1, 30))),
        tool("recent_calls", "List recent phone calls, or only the missed ones.", Exposure.Messages, "calllog.read", props = mapOf("missed" to bool("Only missed calls"), "count" to int("How many", 1, 30))),
        tool("contact_details", "Look up a contact's phone numbers.", Exposure.Contacts, "contacts.read", required = listOf("who"), props = mapOf("who" to str("Contact name"))),
        tool("compose_email", "Open a new email, filled in, for the user to send.", props = mapOf("to" to str("Email address or contact name"), "subject" to str("Subject"), "body" to str("Text")), showsScreen = true),

        // ---- Time ----
        tool("list_events", "List calendar events.", Exposure.Calendar, "calendar.read",
            props = mapOf("when" to str("Which days: today, tomorrow, friday, this week…"), "about" to str("Only events with these words"), "next" to bool("Only the next event"))),
        tool("add_event", "Add an event to the calendar.", Exposure.None, "calendar.write", Risk.Undoable,
            required = listOf("title", "start"),
            props = mapOf("title" to str("Title"), "start" to str("Start, YYYY-MM-DD HH:MM"), "end" to str("End, YYYY-MM-DD HH:MM"), "all_day" to bool("For whole days"), "repeat" to str(REPEAT), "location" to str("Place"))),
        tool("add_reminder", "Remind the user of something at a time (Luma shows a notification).", Exposure.None, risk = Risk.Undoable,
            required = listOf("text", "at"), props = mapOf("text" to str("What to remind"), "at" to str("When, YYYY-MM-DD HH:MM"), "repeat" to str(REPEAT))),
        tool("list_reminders", "List Luma's upcoming reminders with their ids.", Exposure.Calendar),
        tool("cancel_reminder", "Cancel a reminder by id.", Exposure.Calendar, risk = Risk.Undoable, required = listOf("id"), props = mapOf("id" to str("Reminder id, or all"))),
        tool("clock", "The clock app: say the next alarm, show the alarms or timers, or cancel one.", Exposure.Status, required = listOf("what", "action"),
            props = mapOf("what" to enum("Which", listOf("alarms", "timers")), "action" to enum("What to do", listOf("next", "show", "cancel")))),
        tool("briefing", "Sum up the user's day: weather, calendar, reminders, calls and notifications. missed=true: only what came in.", Exposure.Briefing, props = mapOf("missed" to bool("Only missed calls and notifications"))),

        // ---- Notes ----
        tool("add_note", "Save a note in Luma's notes.", risk = Risk.Undoable, required = listOf("text"), props = mapOf("text" to str("Note text"))),
        tool("find_notes", "List Luma's notes, optionally only those containing `query`.", Exposure.Notes, props = mapOf("query" to str("Words to look for"))),
        tool("delete_note", "Delete one of Luma's notes by id.", Exposure.Notes, risk = Risk.Undoable, required = listOf("id"), props = mapOf("id" to str("Note id"))),
        tool("add_to_list", "Add things to the user's shopping list or another list, which is made if there is none.", risk = Risk.Undoable, required = listOf("items"),
            props = mapOf("items" to str("What to add, separated by commas"), "list" to str("Which list; empty for the shopping list"))),
        tool("remove_from_list", "Take something off a list.", Exposure.Notes, risk = Risk.Undoable, required = listOf("item"), props = mapOf("item" to str("What to remove, or all"), "list" to str("Which list; empty for the shopping list"))),
        tool("show_list", "Read the shopping list or another list.", Exposure.Notes, props = mapOf("list" to str("Which list; empty for the shopping list"))),

        // ---- Media and device ----
        tool("media", "Control what is playing.", required = listOf("action"), props = mapOf("action" to enum("Command", listOf("play", "pause", "toggle", "next", "previous")))),
        tool("play_media", "Play a song, artist, video or podcast by searching for it.", props = mapOf("query" to str("What to play; empty for any music"), "app" to str("App to play it in"))),
        tool("now_playing", "Say what song is playing.", Exposure.Notifications, "notifications.read"),
        tool("set_volume", "Set a volume to a level, or turn it up or down.", risk = Risk.Undoable, required = listOf("stream"),
            props = mapOf("stream" to enum("Which volume", listOf("media", "ring", "notification", "alarm")), "percent" to int("Level", 0, 100), "change" to enum("Instead of a level", listOf("up", "down")))),
        tool("set_brightness", "Set the screen brightness to a level, or turn it up or down.", capability = "settings.write", risk = Risk.Undoable,
            props = mapOf("percent" to int("Level", 0, 100), "change" to enum("Instead of a level", listOf("up", "down")))),
        tool("set_screen_timeout", "Set how long the screen stays on when idle.", capability = "settings.write", risk = Risk.Undoable, required = listOf("seconds"), props = mapOf("seconds" to int("Seconds", 15, 3600))),
        tool("switch_setting", "Turn a phone setting on or off.", risk = Risk.Undoable, required = listOf("setting", "on"),
            props = mapOf("setting" to enum("Setting", DeviceSwitch.entries.map(::settingName)), "on" to bool("true for on, false for off"))),
        tool("check_setting", "Tell whether a phone setting is on or off.", Exposure.Status, required = listOf("setting"), props = mapOf("setting" to enum("Setting", DeviceSwitch.entries.map(::settingName)))),
        tool("open_camera", "Open the camera, ready to take a photo, selfie or video.", required = listOf("mode"), props = mapOf("mode" to enum("Mode", listOf("photo", "selfie", "video"))), showsScreen = true),
        tool("set_ringer", "Set the ringer to normal, vibrate or silent.", risk = Risk.Undoable, required = listOf("mode"), props = mapOf("mode" to enum("Mode", listOf("normal", "vibrate", "silent")))),

        // ---- Web, places and files ----
        tool("weather", "The weather now and the forecast, here or in a city.", Exposure.Status, props = mapOf("place" to str("City; empty for here"), "when" to str("today, tomorrow, friday, this week…"), "about" to enum("A yes-or-no question to answer: rain, cold enough for a jacket, or sun", listOf("rain", "cold", "sun")))),
        tool("find_places", "Show places of a kind near the user on the map (pharmacy, petrol station…).", required = listOf("query"), props = mapOf("query" to str("What to look for")), showsScreen = true),
        tool("web_search", "Search the web in the browser.", required = listOf("query"), props = mapOf("query" to str("Search words")), showsScreen = true),
        tool("open_url", "Open a web address.", required = listOf("url"), props = mapOf("url" to str("https address")), showsScreen = true),
        tool("list_files", "List files on the phone by name, kind or date.", Exposure.Files, "storage.read",
            props = mapOf("query" to str("Part of the name"), "kind" to enum("Kind", listOf("any", "image", "video", "audio", "document", "screenshot", "download", "apk", "archive")), "days" to int("Changed within this many days", 0, 3650))),
        tool("open_file", "Open a file with its app.", Exposure.Files, "storage.read", required = listOf("path"), props = mapOf("path" to str("File path from list_files")), showsScreen = true),
        tool("share", "Hand text or a file to another app to send. The user picks who gets it and sends it.",
            props = mapOf("text" to str("Text to share"), "path" to str("File path from list_files"), "app" to str("App to send it with; empty to let the user choose"), "to" to str("Who it is for"))),

        // ---- Apps, clipboard, maths ----
        tool("list_apps", "List installed apps, optionally matching a name.", Exposure.AppNames, props = mapOf("query" to str("Part of the name"))),
        tool("app_info", "Open an app's info page in Android settings (storage, permissions, force stop).", required = listOf("name"), props = mapOf("name" to str("App name")), showsScreen = true),
        tool("uninstall_app", "Ask Android to uninstall an app (Android asks the user to confirm).", risk = Risk.Sensitive, required = listOf("name"), props = mapOf("name" to str("App name"))),
        tool("read_clipboard", "Read the text on the clipboard.", Exposure.Screen),
        tool("copy_text", "Put text on the clipboard.", required = listOf("text"), props = mapOf("text" to str("Text"))),
        tool("calculate", "Work out arithmetic exactly (+ - * / % ^, parentheses, sqrt).", required = listOf("expression"), props = mapOf("expression" to str("Expression, e.g. (120*3)/4"))),
    )

    /** Tools only Luma's own commands use; no model is offered them. */
    private val own: List<AgentTool> = listOf(
        tool("power_menu", "Open Android's power menu.", capability = "accessibility.global_action"),
        tool("weather_setup", "Allow weather lookups and set the home city.", props = mapOf("consent" to bool("The user agreed to ask the weather service"), "city" to str("Home city"))),
    )

    private val byName = (all + own).associateBy { it.spec.name }

    /** The name of [s] in tool calls: "airplane_mode". */
    fun settingName(s: DeviceSwitch): String = s.name.replace(Regex("(?<=[a-z])(?=[A-Z])"), "_").lowercase()

    fun setting(name: String?): DeviceSwitch? = DeviceSwitch.entries.firstOrNull { settingName(it) == name }

    fun find(name: String): AgentTool? = byName[name]

    /** The tools an external provider may see under the user's sharing choices. */
    fun forExternal(p: AiProviderPrefs): List<AgentTool> = all.filter { allowedExternally(it.exposure, p) }

    fun allowedExternally(e: Exposure, p: AiProviderPrefs): Boolean = when (e) {
        Exposure.None -> true
        Exposure.AppNames -> p.shareAppNames
        Exposure.Screen -> p.shareScreen
        Exposure.Notifications -> p.shareNotifications
        Exposure.Messages -> p.shareMessages
        Exposure.Contacts -> p.shareContactNames
        Exposure.Calendar -> p.shareCalendar
        Exposure.Notes -> p.shareNotes
        Exposure.Files -> p.shareFileNames
        Exposure.Status -> p.shareDeviceStatus
        Exposure.Briefing -> p.shareCalendar && p.shareNotifications && p.shareMessages
    }

    /** Arguments with JSON nulls removed (the on-device grammar writes null for unused ones). */
    fun clean(args: JsonObject): JsonObject = JsonObject(args.filterValues { it !is JsonNull && !(it is JsonPrimitive && it.isString && it.content.isBlank()) })

    /** Checks the call against the tool's schema: required arguments present, numbers in range, enums valid. */
    fun validate(tool: AgentTool, args: JsonObject): String? {
        val schema = tool.spec.schema
        val props = schema["properties"] as? JsonObject ?: JsonObject(emptyMap())
        val required = (schema["required"] as? kotlinx.serialization.json.JsonArray)?.map { it.jsonPrimitive.content }.orEmpty()
        for (r in required) if (args[r] == null) return "missing argument '$r'"
        for ((k, v) in args) {
            val p = props[k] as? JsonObject ?: return "unknown argument '$k'"
            val prim = v as? JsonPrimitive ?: return "argument '$k' must be a single value"
            when (p["type"]?.jsonPrimitive?.content) {
                "integer" -> {
                    val n = prim.intOrNull ?: prim.contentOrNull?.toDoubleOrNull()?.toInt() ?: return "argument '$k' must be a whole number"
                    val min = p["minimum"]?.jsonPrimitive?.intOrNull
                    val max = p["maximum"]?.jsonPrimitive?.intOrNull
                    if ((min != null && n < min) || (max != null && n > max)) return "argument '$k' must be between $min and $max"
                }
                "boolean" -> if (prim.booleanOrNull == null) return "argument '$k' must be true or false"
                else -> {
                    val values = (p["enum"] as? kotlinx.serialization.json.JsonArray)?.map { it.jsonPrimitive.content }
                    if (values != null && prim.content !in values) return "argument '$k' must be one of ${values.joinToString()}"
                }
            }
        }
        return null
    }
}
