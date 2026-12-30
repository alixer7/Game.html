package com.aura.core.assistant.provider

import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.brain.BrainProblem
import com.aura.core.assistant.brain.BrainTools
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.DeviceSnapshot
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.StatusTopic
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.reply.StatusFormatter
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.AiProviderPrefs
import com.aura.core.model.config.AssistantEffort
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.SpeakingStyle
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.int
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import kotlinx.serialization.json.putJsonObject
import java.time.LocalTime
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

enum class Role { User, Assistant }

data class ChatTurn(val role: Role, val text: String)

data class ToolSpec(val name: String, val description: String, val schema: JsonObject)

/** What is wrong with [args] by the tool's schema: a required one missing, a number out of range, an unknown choice. Null if nothing is. */
fun ToolSpec.problemWith(args: JsonObject): String? {
    val props = schema["properties"] as? JsonObject ?: JsonObject(emptyMap())
    val required = (schema["required"] as? JsonArray)?.map { it.jsonPrimitive.content }.orEmpty()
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
                val values = (p["enum"] as? JsonArray)?.map { it.jsonPrimitive.content }
                if (values != null && prim.content !in values) return "argument '$k' must be one of ${values.joinToString()}"
            }
        }
    }
    return null
}

data class ToolCall(val id: String, val name: String, val arguments: JsonObject)

data class ToolResult(val callId: String, val content: String, val isError: Boolean = false)

/** One round of tool use inside a single user request. */
sealed interface ExchangeItem {
    /** [opaque] lets a provider replay its raw assistant message (e.g. thinking blocks) unchanged. */
    data class Calls(val text: String?, val calls: List<ToolCall>, val opaque: Any? = null) : ExchangeItem
    data class Results(val results: List<ToolResult>) : ExchangeItem
}

/** Only data the user agreed to share; built by [ContextSharing]. */
data class SharedContext(
    val localTime: String,
    val language: Lang,
    val deviceStatus: String? = null,
    val installedApps: List<String>? = null,
    val recentNotifications: List<String>? = null,
    /** The app on screen, for the on-device model (never shared externally without screen sharing on). */
    val foregroundApp: String? = null,
)

data class ProviderRequest(
    val history: List<ChatTurn>,
    val userText: String,
    val context: SharedContext,
    val tools: List<ToolSpec>,
    val exchange: List<ExchangeItem>,
    val model: String,
    val effort: AssistantEffort,
    val style: SpeakingStyle,
    /** An installed app that the request names. */
    val namedApp: String? = null,
    /** Calls of [exchange] that came to the same result more than once: making them again leads nowhere. */
    val spent: List<ToolCall> = emptyList(),
)

sealed interface ProviderResponse {
    /** [last]: these calls complete the request, so if they succeed Luma tells the user what came of them herself. */
    data class Reply(val text: String, val toolCalls: List<ToolCall> = emptyList(), val opaque: Any? = null, val last: Boolean = false) : ProviderResponse
    data class Refused(val message: String? = null) : ProviderResponse

    /** [message] is for the log; [problem]: why the on-device model could not even start, if that was it. */
    data class Failure(val message: String, val retryable: Boolean, val problem: BrainProblem? = null) : ProviderResponse
}

/**
 * An optional conversational back-end. Providers only *propose* tool calls; every proposal is mapped
 * back to an [Intent] and goes through the same planner, capability checks and approval gate as a
 * locally understood command. Device commands never depend on a provider.
 */
interface AssistantProvider {
    suspend fun respond(request: ProviderRequest): ProviderResponse
}

/** Builds the context sent to an external provider, strictly limited by the user's sharing choices. */
object ContextSharing {
    fun build(
        prefs: AiProviderPrefs,
        lang: Lang,
        localTime: String,
        snapshot: DeviceSnapshot?,
        apps: List<AppRef>,
        notifications: List<String>,
    ): SharedContext {
        val status = if (prefs.shareDeviceStatus && snapshot != null) {
            StatusFormatter.format(StatusTopic.Overview, snapshot, lang, SpeakingStyle.Calm).first.let { Phrases.render(it, lang, SpeakingStyle.Calm) }
        } else null
        return SharedContext(
            localTime = localTime,
            language = lang,
            deviceStatus = status,
            installedApps = if (prefs.shareAppNames) apps.map { it.label }.distinct().sorted().take(300) else null,
            recentNotifications = if (prefs.shareNotifications) notifications.take(10) else null,
        )
    }

    /**
     * What the model on the phone is told with each request. It stays there, so the sharing choices
     * don't apply; and it is in English like the instructions, which small models follow best.
     */
    fun onDevice(now: ZonedDateTime, lang: Lang, batteryPercent: Int?, charging: Boolean, foregroundApp: String?) = SharedContext(
        localTime = ON_DEVICE_TIME.format(now),
        language = lang,
        deviceStatus = batteryPercent?.let { "battery $it%" + if (charging) ", charging" else "" },
        foregroundApp = foregroundApp,
    )

    private val ON_DEVICE_TIME = DateTimeFormatter.ofPattern("EEEE d MMMM yyyy, HH:mm", Locale.ENGLISH)
}

/**
 * Tool definitions offered to external providers, mirroring Luma's intents. Deleting files is
 * deliberately not offered: it is available only through local commands with a tapped approval.
 */
object ToolBridge {
    private fun enumSchema(values: List<String>) = buildJsonObject {
        put("type", "string")
        putJsonArray("enum") { values.forEach { add(JsonPrimitive(it)) } }
    }

    private fun tool(name: String, description: String, required: List<String>, props: Map<String, JsonObject>) = ToolSpec(
        name, description,
        buildJsonObject {
            put("type", "object")
            putJsonObject("properties") { props.forEach { (k, v) -> put(k, v) } }
            putJsonArray("required") { required.forEach { add(JsonPrimitive(it)) } }
            put("additionalProperties", false)
        },
    )

    private fun str(desc: String) = buildJsonObject { put("type", "string"); put("description", desc) }
    private fun int(desc: String, min: Int, max: Int) = buildJsonObject { put("type", "integer"); put("description", desc); put("minimum", min); put("maximum", max) }
    private fun bool(desc: String) = buildJsonObject { put("type", "boolean"); put("description", desc) }

    val specs: List<ToolSpec> = listOf(
        tool("open_app", "Open an installed app by its name.", listOf("name"), mapOf("name" to str("App name as the user said it"))),
        tool("open_aura_screen", "Open a screen of the Aura launcher.", listOf("screen"), mapOf("screen" to enumSchema(AuraDestination.entries.map { it.name }))),
        tool("open_system_settings", "Open an Android settings screen or panel.", listOf("panel"), mapOf("panel" to enumSchema(SystemPanel.entries.map { it.name }))),
        tool("quick_tool", "Run a quick tool such as the flashlight, screenshot or Do Not Disturb.", listOf("tool"),
            mapOf("tool" to enumSchema(QuickToolId.entries.map { it.name }), "on" to bool("For toggles: true to turn on, false to turn off"))),
        tool("call_contact", "Place a phone call, or a call in an app such as WhatsApp when 'app' is given. The user must approve it on the device.", listOf("who"),
            mapOf("who" to str("Contact name or phone number"), "app" to str("App to call with, empty for a phone call"), "video" to bool("true for a video call"), "speaker" to bool("true to put it on speaker"))),
        tool("send_message", "Send a message: by SMS, or through a messaging app when 'app' is given (WhatsApp, Telegram...). The user approves the exact text on the device.", listOf("who", "body"),
            mapOf("who" to str("Contact name, phone number, or the name of a group chat"), "body" to str("Message text"), "app" to str("Messaging app, empty for SMS"))),
        tool("show_contact", "Show a contact card.", listOf("who"), mapOf("who" to str("Contact name"))),
        tool("find_files", "Open the file manager filtered to matching files.", emptyList(),
            mapOf("query" to str("Part of the file name"), "kind" to enumSchema(FileKind.entries.map { it.name }), "range" to enumSchema(TimeRange.entries.map { it.name }))),
        tool("set_timer", "Start a countdown timer.", listOf("seconds"), mapOf("seconds" to int("Duration in seconds", 1, 86_400), "label" to str("Optional label"))),
        tool("set_alarm", "Set an alarm in the clock app.", listOf("hour", "minute"),
            mapOf("hour" to int("Hour, 24-hour clock", 0, 23), "minute" to int("Minute", 0, 59), "days" to str("Days it repeats on: daily, weekdays, mon,wed; empty for once"), "label" to str("Optional label"))),
        tool("device_status", "Read the phone's battery, memory, storage, temperature, network or CPU status.", listOf("topic"),
            mapOf("topic" to enumSchema(StatusTopic.entries.map { it.name }))),
        tool("apply_theme", "Apply an Aura visual theme by name.", listOf("name"), mapOf("name" to str("Theme name"))),
        tool("set_dark_mode", "Turn Aura's dark mode on or off.", listOf("dark"), mapOf("dark" to bool("true for dark, false for light"))),
        tool("set_performance_profile", "Change Aura's performance profile.", listOf("profile"), mapOf("profile" to enumSchema(PerformanceProfile.entries.map { it.name }))),
        tool("close_app", "Close an app; force=true force-stops it (needs approval).", listOf("name"), mapOf("name" to str("App name"), "force" to bool("Force stop"))),
        tool("search", "Search: inside an app when 'app' is given (YouTube, Play Store, Spotify...), otherwise Aura's universal search.", listOf("query"),
            mapOf("query" to str("Search text"), "app" to str("App to search inside"))),
        tool("directions", "Start directions to a place in the maps app.", listOf("place"), mapOf("place" to str("Address or place name"), "walking" to bool("true for walking, otherwise driving"))),
    )

    /** Why [call] can't be carried out as given, told so that a model can put it right; null if it can, or is not one of these tools. */
    fun problemWith(call: ToolCall, now: ZonedDateTime): String? {
        val spec = specs.firstOrNull { it.name == if (call.name == BrainTools.SEARCH_IN_APP) "search" else call.name } ?: return null
        val args = AgentTools.clean(call.arguments)
        spec.problemWith(args)?.let { return it }
        val days = (args["days"] as? JsonPrimitive)?.contentOrNull
        if (call.name != "set_alarm" || days == null || Repeat.parse(days) != null) return null
        // Clock apps take a time of day and weekdays, never a date.
        val at = now.with(LocalTime.of(args.getValue("hour").jsonPrimitive.int, args.getValue("minute").jsonPrimitive.int))
        val rings = if (at.isAfter(now)) at else at.plusDays(1)
        val wanted = AgentTime.days(days, now) ?: return "days must be like daily, weekdays or mon,wed, or null for once"
        return if (wanted.start == rings.toLocalDate() && wanted.endInclusive == wanted.start) null
        else "an alarm rings the next time it is that hour, or every week on its days; for one time on another day use add_reminder"
    }

    /** Maps a proposed tool call to an intent, or null if it is malformed or unknown. */
    fun toIntent(call: ToolCall): Intent? {
        val a = call.arguments
        fun s(k: String) = a[k]?.jsonPrimitive?.contentOrNull?.takeIf { it.isNotBlank() }
        fun i(k: String) = a[k]?.jsonPrimitive?.intOrNull
        fun b(k: String) = a[k]?.jsonPrimitive?.booleanOrNull
        fun <E : Enum<E>> e(k: String, values: List<E>) = s(k)?.let { v -> values.firstOrNull { it.name.equals(v, ignoreCase = true) } }
        return runCatching {
            when (call.name) {
                "open_app" -> s("name")?.let { Intent.OpenApp(it) }
                "open_aura_screen" -> e("screen", AuraDestination.entries)?.let { Intent.Navigate(it) }
                "open_system_settings" -> e("panel", SystemPanel.entries)?.let { Intent.OpenPanel(it) }
                "quick_tool" -> e("tool", QuickToolId.entries)?.let { Intent.Tool(it, b("on")) }
                "call_contact" -> s("who")?.let { Intent.Call(it, b("speaker") == true, s("app"), b("video") == true) }
                "send_message" -> s("who")?.let { who -> s("body")?.let { Intent.Message(who, it, s("app")) } }
                "show_contact" -> s("who")?.let { Intent.FindContact(it) }
                "find_files" -> Intent.FindFiles(s("query"), e("kind", FileKind.entries) ?: FileKind.Any, e("range", TimeRange.entries))
                "set_timer" -> i("seconds")?.takeIf { it in 1..86_400 }?.let { Intent.Timer(it, s("label")) }
                "set_alarm" -> {
                    val h = i("hour"); val m = i("minute")
                    val days = s("days")?.let { Repeat.parse(it) }?.let { "every " + if (it.days.isEmpty()) it.unit.word else it.days.sorted().joinToString(" and ") { d -> d.name.lowercase() } }
                    if (h != null && m != null && h in 0..23 && m in 0..59) Intent.Alarm(h, m, s("label"), days) else null
                }
                "device_status" -> e("topic", StatusTopic.entries)?.let { Intent.Status(it) }
                "apply_theme" -> s("name")?.let { Intent.Theme(it) }
                "set_dark_mode" -> b("dark")?.let { Intent.DarkMode(it) }
                "set_performance_profile" -> e("profile", PerformanceProfile.entries)?.let { Intent.Performance(it) }
                "close_app" -> s("name")?.let { Intent.CloseApp(it, b("force") == true) }
                "search", BrainTools.SEARCH_IN_APP -> s("query")?.let { Intent.Search(it, s("app")) }
                "directions" -> s("place")?.let { Intent.Directions(it, b("walking") == true) }
                else -> null
            }
        }.getOrNull()
    }
}
