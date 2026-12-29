package com.aura.core.assistant.plan

import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import java.security.MessageDigest

/**
 * How much care an action needs before it runs.
 * - [Safe]: opens or shows something; nothing changes.
 * - [Undoable]: changes Aura's own configuration; runs immediately and offers Undo.
 * - [Sensitive]: affects other people, data or system state (calls, messages, deletions, force
 *   stops, system settings) — always requires explicit per-action approval.
 */
enum class Risk { Safe, Undoable, Sensitive }

/** A fully resolved, executable assistant action. Handlers live in the Android automation layer. */
@Serializable
sealed interface Action {
    @Serializable @SerialName("open_app")
    data class OpenApp(val packageName: String, val label: String, val activity: String? = null) : Action

    /** Search inside [packageName] (its own search screen, not Aura's). */
    @Serializable @SerialName("search_in_app")
    data class SearchInApp(val packageName: String, val label: String, val query: String) : Action

    /**
     * Send [body] to [recipient], a contact ([contactId]) or a chat by its name, through a messaging
     * app. [number] is used by apps that open a chat from a phone number (WhatsApp's click-to-chat
     * link); in others Luma's screen control finds the chat, or the user picks it.
     */
    @Serializable @SerialName("send_via_app")
    data class SendViaApp(val packageName: String, val label: String, val recipient: String, val number: String?, val body: String, val contactId: Long? = null) : Action {
        companion object {
            /** Apps whose public click-to-chat link opens a chat from a phone number with the text filled in. */
            val NUMBER_LINK_APPS = setOf("com.whatsapp", "com.whatsapp.w4b")
        }
    }

    /** [packageName] is the maps app to use, null for the usual one. */
    @Serializable @SerialName("directions")
    data class Directions(val place: String, val walking: Boolean = false, val packageName: String? = null) : Action

    @Serializable @SerialName("navigate")
    data class Navigate(val destination: AuraDestination, val argument: String? = null) : Action

    @Serializable @SerialName("open_panel")
    data class OpenPanel(val panel: SystemPanel) : Action

    @Serializable @SerialName("tool")
    data class Tool(val tool: QuickToolId, val on: Boolean? = null) : Action

    @Serializable @SerialName("call")
    data class PlaceCall(val number: String, val displayName: String, val speaker: Boolean = false) : Action

    /** A voice or video call in a messaging app, through what the app added to the contact. */
    @Serializable @SerialName("app_call")
    data class CallInApp(val packageName: String, val label: String, val contactId: Long, val displayName: String, val number: String?, val video: Boolean = false) : Action

    @Serializable @SerialName("sms")
    data class SendMessage(val number: String, val displayName: String, val body: String) : Action

    @Serializable @SerialName("show_contact")
    data class ShowContact(val contactId: Long, val displayName: String) : Action

    @Serializable @SerialName("find_files")
    data class FindFiles(val query: String?, val kind: FileKind, val range: TimeRange?) : Action

    @Serializable @SerialName("delete_files")
    data class DeleteFiles(val paths: List<String>, val totalBytes: Long, val description: String) : Action

    @Serializable @SerialName("timer")
    data class SetTimer(val seconds: Int, val label: String? = null) : Action

    /** [days]: the weekdays it rings on, as [com.aura.core.assistant.agent.Repeat] writes them ("mon,wed"); null for once. */
    @Serializable @SerialName("alarm")
    data class SetAlarm(val hour: Int, val minute: Int, val label: String? = null, val days: String? = null) : Action

    @Serializable @SerialName("theme")
    data class ApplyTheme(val themeId: String, val name: String) : Action

    @Serializable @SerialName("dark_mode")
    data class SetDarkMode(val dark: Boolean?) : Action

    @Serializable @SerialName("performance")
    data class SetPerformance(val profile: PerformanceProfile) : Action

    /** Removes the app's task and asks the system to kill its background processes. */
    @Serializable @SerialName("end_task")
    data class EndTask(val packageName: String, val label: String) : Action

    /** Force stop: needs Shizuku/ADB or root; otherwise the app-info screen is opened instead. */
    @Serializable @SerialName("force_stop")
    data class ForceStop(val packageName: String, val label: String) : Action

    @Serializable @SerialName("cleanup")
    data object CleanupScan : Action

    /**
     * An agent tool call (the screen of another app, notifications, the calendar…) as the device
     * previewed it: arguments resolved, risk assessed, [summary] shown on the approval card.
     */
    @Serializable @SerialName("agent")
    data class Agent(
        val tool: String,
        val args: JsonObject,
        val summary: String,
        val risk: Risk,
        val capability: String? = null,
        val voiceApprovable: Boolean = false,
    ) : Action
}

object Actions {
    private val json = Json { encodeDefaults = true; classDiscriminator = "type" }

    fun risk(a: Action): Risk = when (a) {
        is Action.Agent -> a.risk
        is Action.PlaceCall, is Action.CallInApp, is Action.SendMessage, is Action.SendViaApp, is Action.DeleteFiles, is Action.ForceStop -> Risk.Sensitive
        is Action.ApplyTheme, is Action.SetDarkMode, is Action.SetPerformance -> Risk.Undoable
        else -> Risk.Safe
    }

    /**
     * Sensitive actions that may be approved by saying "yes". Deleting files and force-stopping apps
     * always need a tap on the approval card.
     */
    fun voiceApprovable(a: Action): Boolean = a is Action.PlaceCall || a is Action.CallInApp || a is Action.SendMessage || a is Action.SendViaApp || (a is Action.Agent && a.voiceApprovable)

    /**
     * Runtime capability an action cannot run without (checked by the Android capability registry
     * before the handler runs). Actions with a built-in fallback — force stop opens App info when
     * Shizuku/root is unavailable — report null and handle the fallback themselves.
     */
    fun capability(a: Action): String? = when (a) {
        is Action.Agent -> a.capability
        // Apps only take calls from others that may place calls themselves.
        is Action.PlaceCall, is Action.CallInApp -> "phone.call"
        is Action.SendMessage -> "sms.send"
        is Action.ShowContact -> "contacts.read"
        is Action.FindFiles, is Action.DeleteFiles, Action.CleanupScan -> "storage.read"
        is Action.Tool -> when (a.tool) {
            QuickToolId.Flashlight -> "camera.torch"
            QuickToolId.DoNotDisturb -> "notification.policy"
            QuickToolId.LockScreen, QuickToolId.Screenshot, QuickToolId.Recents, QuickToolId.SplitScreen,
            QuickToolId.NotificationShade, QuickToolId.QuickSettingsShade -> "accessibility.global_action"
            QuickToolId.Brightness -> "settings.write"
            else -> null
        }
        else -> null
    }

    fun encode(a: Action): String = json.encodeToString(Action.serializer(), a)

    fun decode(s: String): Action = json.decodeFromString(Action.serializer(), s)

    /**
     * Stable fingerprint of every parameter of an action. Approvals are bound to it, so an approved
     * action cannot be altered (different number, different message text) before it executes.
     */
    fun fingerprint(a: Action): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(encode(a).toByteArray(Charsets.UTF_8))
        return digest.joinToString("") { "%02x".format(it) }
    }
}
