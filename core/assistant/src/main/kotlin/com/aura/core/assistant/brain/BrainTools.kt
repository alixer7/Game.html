package com.aura.core.assistant.brain

import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.provider.ToolBridge
import com.aura.core.assistant.provider.ToolSpec
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonPrimitive

/**
 * Luma's tools as the on-device model is offered them. They are the tools every brain gets, but a
 * small model chooses better from fewer of them, described in plain words, sorted by what they are
 * for, and with working an app's screen last: it should look a number up with contact_details, not
 * tap its way through the contacts app.
 */
object BrainTools {
    /** The command tool "search" with the app it searches in, which it can't go without here. */
    const val SEARCH_IN_APP = "search_in_app"

    class Group(val title: String, val tools: List<ToolSpec>)

    private val known: Map<String, ToolSpec> = (ToolBridge.specs + AgentTools.all.map { it.spec }).associateBy { it.name }

    /** The tool [name], with only the arguments [args] in that order, if any are named, and [choices] for one of them. */
    private fun tool(name: String, description: String, vararg args: String, choices: Pair<String, List<String>>? = null, source: String = name): ToolSpec {
        val schema = known.getValue(source).schema
        val props = schema["properties"] as JsonObject
        val required = (schema["required"] as JsonArray).map { it.jsonPrimitive.content }
        val kept = if (args.isEmpty()) props.keys.toList() else args.map { it.removeSuffix("!") }
        return ToolSpec(
            name, description,
            JsonObject(
                schema + mapOf(
                    "properties" to buildJsonObject {
                        for (a in kept) {
                            val p = props.getValue(a) as JsonObject
                            put(a, if (choices?.first == a) JsonObject(p + ("enum" to JsonArray(choices.second.map(::JsonPrimitive)))) else p)
                        }
                    },
                    "required" to JsonArray(kept.filter { it in required || "$it!" in args }.map(::JsonPrimitive)),
                ),
            ),
        )
    }

    val groups: List<Group> = listOf(
        Group(
            "Look something up on the phone",
            listOf(
                tool("list_events", "The calendar. when: today, tomorrow, friday, this week. about: words of one event."),
                tool("list_reminders", "Reminders that are set, with their ids."),
                tool("find_notes", "Things the user wrote down or saved: notes, codes, ideas. query: one or two words."),
                tool("show_list", "The shopping list, or another list."),
                tool("read_messages", "Texts and chats that came in, not whole chats in an app. who: only from one person."),
                tool("recent_calls", "Phone calls. missed=true: only missed ones."),
                tool("list_notifications", "Notifications waiting, with keys like n1. Not what is unread inside an app."),
                tool("contact_details", "Someone's phone numbers."),
                tool("list_files", "Files: photos, PDFs, downloads. Returns their paths."),
                tool("list_apps", "Which apps are installed."),
                tool("device_status", "Battery, memory, storage, temperature, network."),
                tool("check_setting", "Whether a setting is on."),
                tool("weather", "Weather now and forecast. place: a city, null for here. about: only if they ask whether it rains, is cold or sunny."),
                tool("now_playing", "Which song is playing."),
                tool("briefing", "Sums up the user's day. missed=true: what came in while they were away."),
                tool("calculate", "Sums and percentages: 18% of 95, (120*3)/4."),
            ),
        ),
        Group(
            "Plan and remember",
            listOf(
                tool("add_reminder", "Reminds the user of something at a time. at: as they said it (tomorrow at 10, in 20 minutes) or 2026-12-21 09:30. repeat: daily, weekdays, mon,wed, every 2 hours."),
                tool("cancel_reminder", "Takes a reminder back. id: from list_reminders, or all."),
                tool("add_event", "Puts something on the calendar. start: sunday 13:00 or 2026-12-20 13:00."),
                tool("set_alarm", "Rings to wake the user; to be reminded of something use add_reminder. 24-hour clock. days: only if it repeats: daily, weekdays, mon,wed."),
                tool("set_timer", "Counts down and rings: cooking, a break."),
                tool("clock", "The next alarm; shows or cancels alarms and timers."),
                tool("add_note", "Writes something down for the user to keep: a code, a password, an idea."),
                tool("delete_note", "Deletes a note. id: from find_notes."),
                tool("add_to_list", "Adds to the shopping list, or another list."),
                tool("remove_from_list", "Takes something off a list. item: what, or all."),
            ),
        ),
        Group(
            "Reach people",
            listOf(
                tool("send_message", "Texts a person or a group. app: WhatsApp, Telegram; null for a normal text message."),
                tool("reply_notification", "Answers a message that is waiting in the notifications. key: from list_notifications."),
                tool("open_notification", "Opens it in its app."),
                tool("dismiss_notification", "Clears one notification."),
                tool("clear_notifications", "Clears all of them, or all from one app."),
                tool("call_contact", "Phones someone, or calls them in an app.", "who", "app", "video"),
                tool("compose_email", "Writes an email for the user to send."),
            ),
        ),
        Group(
            "Sound, screen and settings",
            listOf(
                tool("set_volume", "How loud. stream: media, unless they name another. percent: a level; change: louder or quieter."),
                tool("set_ringer", "Ring, vibrate or silent."),
                tool("set_brightness", "How bright. percent: a level; change: brighter or darker."),
                tool("set_screen_timeout", "How long the screen stays on by itself."),
                tool("switch_setting", "Turns a setting on or off."),
                tool("quick_tool", "The torch, silence, a screenshot… on: true or false, for the first two.", choices = "tool" to listOf("Flashlight", "DoNotDisturb", "Screenshot", "LockScreen", "Recents", "SplitScreen")),
                tool("set_dark_mode", "Aura's own look, dark or light. Other apps have theirs in their settings."),
                tool("open_system_settings", "Opens a page of the phone's settings for the user."),
            ),
        ),
        Group(
            "Music, web and places",
            listOf(
                tool("play_media", "Finds and plays a song, artist, video or podcast. app: Spotify, YouTube; null for the usual one."),
                tool("media", "What is playing: pause, go on, next, previous."),
                tool("web_search", "Searches the web, for news, prices and facts you are not sure of. Not for what is in an app."),
                tool("open_url", "Opens a web page."),
                tool("find_places", "Places near the user on the map: pharmacy, petrol station."),
                tool("directions", "The way to a place."),
            ),
        ),
        Group(
            "Apps and files",
            listOf(
                tool("open_app", "Opens an app."),
                tool("close_app", "Closes an app.", "name"),
                tool("app_info", "The app's page in the phone's settings: storage, permissions."),
                tool("uninstall_app", "Removes an app."),
                tool("open_camera", "Ready to take a picture."),
                tool("open_file", "Opens a file. path: from list_files."),
                tool("share", "Hands a text or file to another app. path: from list_files."),
                tool("copy_text", "Puts text on the clipboard."),
                tool("read_clipboard", "What the user copied."),
            ),
        ),
        Group(
            "Work inside an app, for what no tool above does. Open the app first; each step returns the new screen",
            listOf(
                tool(SEARCH_IN_APP, "Searches inside an app, like YouTube or Maps, and shows the results.", "app!", "query", source = "search"),
                tool("read_screen", "The screen as a numbered list."),
                tool("tap", "Taps an element. label: its text exactly as listed. element: its number."),
                tool("long_press", "The same, held down."),
                tool("type_text", "Fills a text field. submit=true: also presses search or enter."),
                tool("scroll", "Shows more of a list."),
                tool("go_back", "The Back button."),
                tool("go_home", "The home screen."),
                tool("wait", "Until something has loaded."),
            ),
        ),
    )

    val all: List<ToolSpec> = groups.flatMap { it.tools }

    /** The tool as Luma's agent runs it, if it is one of those ("tap"), rather than a command ("open_app"). */
    fun needsScreen(name: String): Boolean = AgentTools.find(name)?.needsScreenControl == true

    /** How a few requests are answered, for the model to go by. Those with tools it isn't offered are left out. */
    internal val examples: List<Example> = listOf(
        Example(
            "write down that my locker is number 214",
            """{"thought": "a note", "tool": "add_note", "args": {"text": "My locker is number 214"}, "done": true}""",
        ),
        Example(
            "ذكرني الخميس الساعة ٥ أكلم البنك",
            """{"thought": "a reminder with its time", "tool": "add_reminder", "args": {"text": "أكلم البنك", "at": "الخميس الساعة ٥", "repeat": null}, "done": true}""",
        ),
        Example(
            "is it going to rain in Jeddah this weekend?",
            """{"thought": "the forecast", "tool": "weather", "args": {"place": "Jeddah", "when": "this weekend", "about": "rain"}, "done": true}""",
        ),
        Example(
            "tell the book club on Telegram we meet on Monday and set a timer for 10 minutes",
            """{"thought": "two things, first the message", "tool": "send_message", "args": {"who": "book club", "body": "We meet on Monday", "app": "Telegram"}, "done": false}""",
            "RESULT: done: Sent to book club on Telegram.",
            """{"thought": "now the timer", "tool": "set_timer", "args": {"seconds": 600, "label": null}, "done": true}""",
        ),
        Example(
            "text Dad where my doctor's appointment is",
            """{"thought": "find the appointment first", "tool": "list_events", "args": {"when": null, "about": "doctor", "next": null}, "done": false}""",
            "RESULT: Tue 22 Dec 09:00–09:30 · Doctor · 12 Palm Street",
            """{"thought": "now tell Dad", "tool": "send_message", "args": {"who": "Dad", "body": "My doctor's appointment is at 12 Palm Street.", "app": null}, "done": true}""",
        ),
        Example(
            "show my orders on Amazon",
            """{"thought": "only the app has them", "tool": "open_app", "args": {"name": "Amazon"}, "done": false}""",
            "RESULT: done: Amazon is now on screen\nNow on screen:\n[1] Field \"Search Amazon\" (text field)\n[2] Tab \"Home\" (selected)\n[3] Tab \"You\"",
            """{"thought": "orders are under You", "tool": "tap", "args": {"label": "You", "element": 3}, "done": false}""",
        ),
        Example("who painted the Mona Lisa?", """{"thought": "general knowledge", "reply": "Leonardo da Vinci, in the early 1500s."}"""),
        Example("شلونك اليوم؟", """{"thought": "small talk", "reply": "بخير، شكرًا! كيف أساعدك؟"}"""),
    )

    /** [turns]: the model's answers with the results in between. */
    internal class Example(val request: String, vararg val turns: String)
}
