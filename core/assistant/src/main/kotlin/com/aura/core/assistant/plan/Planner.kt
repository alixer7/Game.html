package com.aura.core.assistant.plan

import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.reply.StatusFormatter
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.SpeakingStyle
import java.time.Clock
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

/** One executable step with the words used around it. */
data class PlannedStep(
    val action: Action,
    /** Said when the step starts ("Opening WhatsApp"). */
    val announce: Phrase? = null,
    /** Approval prompt for sensitive steps ("Send 'hi' to Sara?"). */
    val confirm: Phrase? = null,
    /** Said when the step succeeds, unless the handler supplies its own message. */
    val done: Phrase? = null,
) {
    val risk: Risk get() = Actions.risk(action)
}

sealed interface PlanResult {
    data class Steps(val steps: List<PlannedStep>) : PlanResult
    data class Clarify(val question: Phrase, val options: List<String>, val pending: Pending) : PlanResult
    data class Answer(val phrase: Phrase, val emotion: Emotion = Emotion.Neutral) : PlanResult
}

/** What a clarifying question is waiting for. */
sealed interface Pending {
    data class PickContact(val purpose: ContactPurpose, val candidates: List<ContactRef>) : Pending
    data class PickNumber(val purpose: ContactPurpose, val contact: ContactRef, val phones: List<PhoneRef>) : Pending
    data class MessageBody(val contact: ContactRef, val phone: PhoneRef) : Pending
    data class MessageRecipient(val body: String?) : Pending
    data class PickApp(val purpose: AppPurpose, val candidates: List<AppRef>) : Pending
}

sealed interface ContactPurpose {
    data object Call : ContactPurpose
    data class Message(val body: String?) : ContactPurpose
    data object Show : ContactPurpose
}

enum class AppPurpose { Open, EndTask, ForceStop }

/** Settings the planner reads on every request. */
data class PlannerSettings(val style: SpeakingStyle = SpeakingStyle.Cheerful, val use24h: Boolean = false, val temperatureWarnC: Float = 42f)

/**
 * Turns understood intents into concrete actions by resolving names against device data. Ambiguity
 * becomes a question, never a guess: two matching contacts, several numbers or a missing message
 * body all produce [PlanResult.Clarify].
 */
class Planner(
    private val directory: DeviceDirectory,
    private val clock: Clock,
    private val settings: () -> PlannerSettings = { PlannerSettings() },
) {
    /** The most files a single delete request may cover; larger requests must be narrowed down. */
    var maxDeleteFiles = 500

    fun plan(intent: Intent, lang: Lang): PlanResult = when (intent) {
        is Intent.OpenApp -> planApp(intent.query, AppPurpose.Open, lang)
        is Intent.Navigate -> steps(PlannedStep(Action.Navigate(intent.destination), announce = Phrase("navigating", "name" to Names.destination(intent.destination, lang))))
        is Intent.OpenPanel -> steps(PlannedStep(Action.OpenPanel(intent.panel), announce = Phrase("navigating", "name" to Names.panel(intent.panel, lang))))
        is Intent.Tool -> {
            val name = Names.tool(intent.tool, lang)
            val key = when (intent.on) { true -> "tool_on"; false -> "tool_off"; null -> "tool_run" }
            // Said after the tool ran: the handler replaces it when the tool was already in that
            // state or Android only let Aura open the system controls.
            steps(PlannedStep(Action.Tool(intent.tool, intent.on), done = Phrase(key, "name" to name)))
        }
        is Intent.Call -> planContact(intent.who, ContactPurpose.Call, lang)
        is Intent.Message -> if (intent.who == null) {
            PlanResult.Clarify(Phrase("message_recipient_question"), emptyList(), Pending.MessageRecipient(intent.body))
        } else planContact(intent.who, ContactPurpose.Message(intent.body), lang)
        is Intent.FindContact -> planContact(intent.who, ContactPurpose.Show, lang)
        is Intent.FindFiles -> planFindFiles(intent, lang)
        is Intent.DeleteFiles -> planDelete(intent, lang)
        is Intent.Timer -> steps(PlannedStep(Action.SetTimer(intent.seconds, intent.label), done = Phrase("timer_set", "duration" to Phrases.duration(intent.seconds, lang))))
        is Intent.Alarm -> steps(PlannedStep(Action.SetAlarm(intent.hour, intent.minute, intent.label), done = Phrase("alarm_set", "time" to Phrases.timeOfDay(intent.hour, intent.minute, lang, settings().use24h))))
        is Intent.Status -> {
            val s = settings()
            val (phrase, emotion) = StatusFormatter.format(intent.topic, directory.snapshot(), lang, s.style, s.temperatureWarnC)
            PlanResult.Answer(phrase, emotion)
        }
        is Intent.Theme -> planTheme(intent.query, lang)
        is Intent.DarkMode -> steps(PlannedStep(Action.SetDarkMode(intent.dark), done = Phrase("dark_mode", "state" to Names.onOff(intent.dark, lang))))
        is Intent.Performance -> steps(PlannedStep(Action.SetPerformance(intent.profile), done = Phrase("performance_set", "profile" to Names.profile(intent.profile, lang))))
        is Intent.CloseApp -> planApp(intent.query, if (intent.force) AppPurpose.ForceStop else AppPurpose.EndTask, lang)
        is Intent.Search -> steps(PlannedStep(Action.Navigate(AuraDestination.Search, intent.query), announce = Phrase("searching", "query" to intent.query)))
        Intent.Cleanup -> steps(PlannedStep(Action.CleanupScan, announce = Phrase("cleanup_scanning")))
        Intent.Greeting -> PlanResult.Answer(Phrase("greeting"), Emotion.Happy)
        Intent.Thanks -> PlanResult.Answer(Phrase("thanks.reply"), Emotion.Happy)
        Intent.Goodbye -> PlanResult.Answer(Phrase("goodbye"), Emotion.Happy)
        Intent.Help -> PlanResult.Answer(Phrase("help"), Emotion.Happy)
        Intent.WhoAreYou -> PlanResult.Answer(Phrase("who_am_i"), Emotion.Proud)
        Intent.TimeNow -> {
            val now = ZonedDateTime.now(clock)
            PlanResult.Answer(Phrase("time_now", "time" to Phrases.timeOfDay(now.hour, now.minute, lang, settings().use24h)))
        }
        Intent.DateToday -> {
            val locale = if (lang == Lang.Ar) Locale.forLanguageTag("ar") else Locale.ENGLISH
            val pattern = if (lang == Lang.Ar) "EEEE d MMMM yyyy" else "EEEE, MMMM d, yyyy"
            PlanResult.Answer(Phrase("date_today", "date" to ZonedDateTime.now(clock).format(DateTimeFormatter.ofPattern(pattern, locale))))
        }
        Intent.Cancel, Intent.Confirm, Intent.Deny, Intent.Undo -> PlanResult.Answer(Phrase("nothing_pending"))
        is Intent.Unknown -> PlanResult.Answer(Phrase("not_understood"), Emotion.Confused)
    }

    /**
     * Continues a clarification with the user's answer. Returns null when the answer does not fit
     * the question, so the caller can treat it as a fresh request.
     */
    fun resume(pending: Pending, answer: String, lang: Lang): PlanResult? = when (pending) {
        is Pending.PickContact -> {
            val labels = contactLabels(pending.candidates)
            OptionPicker.pick(answer, labels)?.let { withContact(pending.candidates[it], pending.purpose, lang) }
        }
        is Pending.PickNumber -> Resolvers.phoneByAnswer(answer, pending.phones)?.let { withPhone(pending.contact, it, pending.purpose) }
        is Pending.MessageBody -> answer.trim().takeIf { it.isNotEmpty() }?.let { messageStep(pending.contact.name, pending.phone, it) }
        is Pending.MessageRecipient -> answer.trim().takeIf { it.isNotEmpty() }?.let { planContact(it, ContactPurpose.Message(pending.body), lang) }
        is Pending.PickApp -> OptionPicker.pick(answer, pending.candidates.map { it.label })?.let { appStep(pending.candidates[it], pending.purpose, lang) }
    }

    /** Resolves a tap on option [index] of a clarification. */
    fun choose(pending: Pending, index: Int, lang: Lang): PlanResult? = when (pending) {
        is Pending.PickContact -> pending.candidates.getOrNull(index)?.let { withContact(it, pending.purpose, lang) }
        is Pending.PickNumber -> pending.phones.getOrNull(index)?.let { withPhone(pending.contact, it, pending.purpose) }
        is Pending.PickApp -> pending.candidates.getOrNull(index)?.let { appStep(it, pending.purpose, lang) }
        is Pending.MessageBody, is Pending.MessageRecipient -> null
    }

    // ---------------------------------------------------------------------------------------- //

    private fun steps(vararg s: PlannedStep) = PlanResult.Steps(s.toList())

    private fun planApp(query: String, purpose: AppPurpose, lang: Lang): PlanResult =
        when (val r = Resolvers.resolveApp(query, directory.apps(), preferRunning = purpose != AppPurpose.Open)) {
            is Resolution.Found -> appStep(r.item, purpose, lang)
            is Resolution.Ambiguous -> PlanResult.Clarify(
                Phrase(if (r.candidates.size == 1) "did_you_mean" else "which_app", "options" to Phrases.list(r.candidates.map { it.label }, lang)),
                r.candidates.map { it.label }, Pending.PickApp(purpose, r.candidates),
            )
            else -> PlanResult.Answer(Phrase("app_not_found", "query" to query), Emotion.Confused)
        }

    private fun appStep(app: AppRef, purpose: AppPurpose, lang: Lang): PlanResult = when (purpose) {
        AppPurpose.Open -> steps(PlannedStep(Action.OpenApp(app.packageName, app.label), announce = Phrase("opening", "name" to app.label)))
        AppPurpose.EndTask -> steps(PlannedStep(Action.EndTask(app.packageName, app.label), done = Phrase("end_task_done", "name" to app.label)))
        AppPurpose.ForceStop -> steps(PlannedStep(Action.ForceStop(app.packageName, app.label), confirm = Phrase("confirm_force_stop", "name" to app.label), done = Phrase("force_stopped", "name" to app.label)))
    }

    private fun planContact(who: String, purpose: ContactPurpose, lang: Lang): PlanResult {
        if (purpose !is ContactPurpose.Show && Resolvers.isPhoneNumber(who)) {
            val number = who.filter { it.isDigit() || it == '+' }
            return withPhone(ContactRef(-1, number, listOf(PhoneRef(number))), PhoneRef(number), purpose)
        }
        return when (val r = Resolvers.resolveContact(who, directory.contacts())) {
            is Resolution.Found -> withContact(r.item, purpose, lang)
            is Resolution.Ambiguous -> PlanResult.Clarify(
                Phrase("which_contact", "options" to Phrases.list(contactLabels(r.candidates), lang)),
                contactLabels(r.candidates), Pending.PickContact(purpose, r.candidates),
            )
            is Resolution.PermissionMissing -> PlanResult.Answer(Phrase("contacts_permission"), Emotion.Concerned)
            Resolution.NotFound -> PlanResult.Answer(Phrase("contact_not_found", "query" to who), Emotion.Confused)
        }
    }

    private fun withContact(contact: ContactRef, purpose: ContactPurpose, lang: Lang): PlanResult {
        if (purpose is ContactPurpose.Show) {
            return steps(PlannedStep(Action.ShowContact(contact.id, contact.name), announce = Phrase("contact_shown", "name" to contact.name)))
        }
        return when (val choice = Resolvers.choosePhone(contact)) {
            is PhoneChoice.Single -> withPhone(contact, choice.phone, purpose)
            is PhoneChoice.Multiple -> {
                val labels = choice.phones.map { "${Names.phoneType(it.type, lang)} ${Names.numberTail(it.number)}" }
                PlanResult.Clarify(
                    Phrase("which_number", "name" to contact.name, "options" to Phrases.list(labels, lang)),
                    labels, Pending.PickNumber(purpose, contact, choice.phones),
                )
            }
            PhoneChoice.NoNumber -> PlanResult.Answer(Phrase("contact_no_number", "name" to contact.name), Emotion.Confused)
        }
    }

    private fun withPhone(contact: ContactRef, phone: PhoneRef, purpose: ContactPurpose): PlanResult = when (purpose) {
        ContactPurpose.Call -> steps(
            PlannedStep(
                Action.PlaceCall(phone.number, contact.name),
                confirm = Phrase("confirm_call", "name" to contact.name, "number" to phone.number),
                done = Phrase("call_placed", "name" to contact.name),
            ),
        )
        is ContactPurpose.Message -> if (purpose.body.isNullOrBlank()) {
            PlanResult.Clarify(Phrase("message_body_question", "name" to contact.name), emptyList(), Pending.MessageBody(contact, phone))
        } else messageStep(contact.name, phone, purpose.body)
        ContactPurpose.Show -> steps(PlannedStep(Action.ShowContact(contact.id, contact.name), announce = Phrase("contact_shown", "name" to contact.name)))
    }

    private fun messageStep(name: String, phone: PhoneRef, body: String) = steps(
        PlannedStep(
            Action.SendMessage(phone.number, name, body),
            confirm = Phrase("confirm_message", "name" to name, "body" to body),
            done = Phrase("message_sent", "name" to name),
        ),
    )

    private fun contactLabels(cs: List<ContactRef>): List<String> {
        val dupes = cs.groupBy { it.name }.filterValues { it.size > 1 }.keys
        return cs.map { c -> if (c.name in dupes) "${c.name} ${c.phones.firstOrNull()?.let { Names.numberTail(it.number) } ?: ""}".trim() else c.name }
    }

    private fun fileQuery(query: String?, kind: FileKind, range: com.aura.core.assistant.nlu.TimeRange?, limit: Int): FileQuery {
        val window = range?.let { Resolvers.window(it, clock.millis(), clock.zone) }
        return FileQuery(nameContains = query, kind = kind, modifiedAfterMs = window?.first, modifiedBeforeMs = window?.second, limit = limit)
    }

    private fun planFindFiles(i: Intent.FindFiles, lang: Lang): PlanResult {
        val what = Names.files(i.query, i.kind, lang)
        return when (val r = directory.files(fileQuery(i.query, i.kind, i.range, 1000))) {
            is Lookup.PermissionMissing -> PlanResult.Answer(Phrase("permission_needed", "feature" to Names.destination(AuraDestination.Files, lang)), Emotion.Concerned)
            is Lookup.Ok -> if (r.items.isEmpty()) PlanResult.Answer(Phrase("files_none", "what" to what), Emotion.Sad)
            else steps(PlannedStep(Action.FindFiles(i.query, i.kind, i.range), announce = Phrase("files_found", "count" to r.items.size, "what" to what)))
        }
    }

    private fun planDelete(i: Intent.DeleteFiles, lang: Lang): PlanResult {
        // A delete must be narrowed by name, type or date; "delete everything" is never planned.
        if (i.query.isNullOrBlank() && i.kind == FileKind.Any && i.range == null) return PlanResult.Answer(Phrase("delete_too_broad"), Emotion.Concerned)
        val what = Names.files(i.query, i.kind, lang)
        return when (val r = directory.files(fileQuery(i.query, i.kind, i.range, maxDeleteFiles + 1))) {
            is Lookup.PermissionMissing -> PlanResult.Answer(Phrase("permission_needed", "feature" to Names.destination(AuraDestination.Files, lang)), Emotion.Concerned)
            is Lookup.Ok -> when {
                r.items.isEmpty() -> PlanResult.Answer(Phrase("files_none", "what" to what), Emotion.Neutral)
                r.items.size > maxDeleteFiles -> PlanResult.Answer(Phrase("delete_too_many", "count" to r.items.size, "max" to maxDeleteFiles), Emotion.Concerned)
                else -> {
                    val total = r.items.sumOf { it.sizeBytes }
                    val size = Phrases.bytes(total, lang)
                    steps(
                        PlannedStep(
                            Action.DeleteFiles(r.items.map { it.path }.sorted(), total, what),
                            confirm = Phrase("confirm_delete", "count" to r.items.size, "what" to what, "size" to size),
                            done = Phrase("deleted", "count" to r.items.size, "what" to what, "size" to size),
                        ),
                    )
                }
            }
        }
    }

    private fun planTheme(query: String, lang: Lang): PlanResult {
        val themes = directory.themes()
        return when (val r = Resolvers.resolveTheme(query, themes)) {
            is Resolution.Found -> {
                val name = r.item.names.first()
                steps(PlannedStep(Action.ApplyTheme(r.item.id, name), done = Phrase("theme_applied", "name" to name)))
            }
            is Resolution.Ambiguous -> PlanResult.Answer(Phrase("did_you_mean", "options" to Phrases.list(r.candidates.map { it.names.first() }, lang)), Emotion.Curious)
            else -> PlanResult.Answer(Phrase("theme_not_found", "query" to query, "options" to Phrases.list(themes.map { it.names.first() }, lang)), Emotion.Confused)
        }
    }
}
