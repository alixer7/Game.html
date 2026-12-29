package com.aura.luma.ui

import android.content.res.Resources
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang

/**
 * Words for the parts of Luma's conversation the app draws itself (task steps, approval details,
 * buttons). Names of apps, destinations and tools come from the assistant's bilingual tables so a
 * card reads the same as what Luma says; [lang] follows the app's language.
 */
class LumaTexts(private val res: Resources) {
    val lang: Lang = if (res.configuration.locales[0].language == "ar") Lang.Ar else Lang.En

    fun action(a: Action): String = when (a) {
        is Action.OpenApp -> res.getString(R.string.luma_act_open, a.label)
        is Action.Navigate -> res.getString(R.string.luma_act_open, Names.destination(a.destination, lang))
        is Action.OpenPanel -> res.getString(R.string.luma_act_panel, Names.panel(a.panel, lang))
        is Action.Tool -> when (a.on) {
            true -> res.getString(R.string.luma_act_tool_on, Names.tool(a.tool, lang))
            false -> res.getString(R.string.luma_act_tool_off, Names.tool(a.tool, lang))
            null -> Names.tool(a.tool, lang)
        }
        is Action.PlaceCall -> res.getString(R.string.luma_act_call, a.displayName)
        is Action.CallInApp -> res.getString(if (a.video) R.string.luma_act_video_call_app else R.string.luma_act_call_app, a.displayName, a.label)
        is Action.SendMessage -> res.getString(R.string.luma_act_sms, a.displayName)
        is Action.ShowContact -> res.getString(R.string.luma_act_contact, a.displayName)
        is Action.FindFiles -> res.getString(R.string.luma_act_find, Names.files(a.query, a.kind, a.range, lang))
        is Action.DeleteFiles -> res.getString(R.string.luma_act_delete, a.description.ifBlank { Names.files(null, FileKind.Any, null, lang) })
        is Action.SetTimer -> res.getString(R.string.luma_act_timer, Phrases.duration(a.seconds, lang))
        is Action.SetAlarm -> res.getString(R.string.luma_act_alarm, Phrases.timeOfDay(a.hour, a.minute, lang, use24h = false))
        is Action.ApplyTheme -> res.getString(R.string.luma_act_theme, a.name)
        is Action.SetDarkMode -> res.getString(
            when (a.dark) { true -> R.string.luma_act_dark_on; false -> R.string.luma_act_dark_off; null -> R.string.luma_act_dark_auto },
        )
        is Action.SetPerformance -> res.getString(R.string.luma_act_performance, Names.profile(a.profile, lang))
        is Action.EndTask -> res.getString(R.string.luma_act_end, a.label)
        is Action.ForceStop -> res.getString(R.string.luma_act_force, a.label)
        Action.CleanupScan -> res.getString(R.string.luma_act_cleanup)
        is Action.SearchInApp -> res.getString(R.string.luma_act_search_in, a.query, a.label)
        is Action.SendViaApp -> res.getString(R.string.luma_act_message_app, a.recipient, a.label)
        is Action.Directions -> res.getString(R.string.luma_act_directions, a.place)
        is Action.Agent -> a.summary
    }

    /** The second line of an approval card: who, what and how much, exactly as it will run. */
    fun detail(a: Action): String? = when (a) {
        is Action.PlaceCall -> a.number
        is Action.SendMessage -> res.getString(R.string.luma_message_to, a.displayName, a.number)
        is Action.SendViaApp -> a.number?.let { res.getString(R.string.luma_message_to, a.recipient, it) } ?: a.recipient
        is Action.DeleteFiles -> res.getString(
            R.string.luma_delete_detail,
            res.getQuantityString(R.plurals.luma_files, a.paths.size, a.paths.size),
            Phrases.bytes(a.totalBytes, lang),
        )
        is Action.ForceStop -> a.packageName
        else -> null
    }

    fun capability(key: String): String = Names.capability(key, lang)

    fun voiceError(e: SpeechError): String = res.getString(
        when (e) {
            SpeechError.Unavailable -> R.string.luma_err_unavailable
            SpeechError.Permission -> R.string.luma_err_permission
            SpeechError.Network -> R.string.luma_err_network
            SpeechError.NoMatch, SpeechError.NoSpeech -> R.string.luma_err_nomatch
            SpeechError.Busy -> R.string.luma_err_busy
            SpeechError.Audio -> R.string.luma_err_audio
            SpeechError.Other -> R.string.luma_err_other
        },
    )
}
