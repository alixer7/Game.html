package com.aura.core.assistant.plan

import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DeviceDirectory
import com.aura.core.assistant.device.FileQuery
import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.nlu.Everyday
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.reply.StatusFormatter
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.SpeakingStyle
import java.time.Clock
import java.time.DayOfWeek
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
    /** [notes] are said before anything is done: what the request asked for that can't be. */
    data class Steps(val steps: List<PlannedStep>, val notes: List<Phrase> = emptyList()) : PlanResult
    data class Clarify(val question: Phrase, val options: List<String>, val pending: Pending) : PlanResult
    data class Answer(val phrase: Phrase, val emotion: Emotion = Emotion.Neutral) : PlanResult
}

/** What a clarifying question is waiting for. */
sealed interface Pending {
    data class PickContact(val purpose: ContactPurpose, val candidates: List<ContactRef>) : Pending
    data class PickNumber(val purpose: ContactPurpose, val contact: ContactRef, val phones: List<PhoneRef>) : Pending
    /** [phone] is null for apps that pick the chat themselves. */
    data class MessageBody(val contact: ContactRef, val phone: PhoneRef?, val purpose: ContactPurpose.Message) : Pending
    data class MessageRecipient(val body: String?, val via: AppRef? = null) : Pending
    data class PickApp(val purpose: AppPurpose, val candidates: List<AppRef>) : Pending
}

sealed interface ContactPurpose {
    /** [via] is the app to call with, null for a phone call. */
    data class Call(val speaker: Boolean = false, val via: AppRef? = null, val video: Boolean = false) : ContactPurpose
    /**
     * [via] is the messaging app, null for SMS. A message to several people is planned one by one:
     * [also] are those still to come, [ready] the steps for those before, [notes] who can't be reached.
     */
    data class Message(val body: String?, val via: AppRef? = null, val also: List<String> = emptyList(), val ready: List<PlannedStep> = emptyList(), val notes: List<Phrase> = emptyList()) : ContactPurpose
    data object Show : ContactPurpose
}

enum class AppPurpose { Open, EndTask, ForceStop }

/** Settings the planner reads on every request. [weekend]: the days off where the user lives. */
data class PlannerSettings(val style: SpeakingStyle = SpeakingStyle.Cheerful, val use24h: Boolean = false, val temperatureWarnC: Float = 42f, val weekend: Set<DayOfWeek> = Repeat.WEEKEND)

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

    private val everyday = EverydayPlanner(
        directory, clock, settings,
        splitApp = { splitTrailingApp(it, directory.apps()) },
        message = { who, body, lang -> planMessage(Intent.Message(who, body), lang) },
    )

    fun plan(intent: Intent, lang: Lang): PlanResult = when (intent) {
        // "شغل فيروز" plays her songs unless there is an app by that name.
        is Intent.OpenApp -> if (intent.orPlay && Resolvers.appNamed(intent.query, directory.apps()) == null) everyday.plan(Everyday.Play(intent.query), lang)
        else planApp(intent.query, AppPurpose.Open, lang)
        is Everyday -> everyday.plan(intent, lang)
        is Intent.Navigate -> steps(PlannedStep(Action.Navigate(intent.destination), announce = Phrase("navigating", "name" to Names.destination(intent.destination, lang))))
        is Intent.OpenPanel -> steps(PlannedStep(Action.OpenPanel(intent.panel), announce = Phrase("navigating", "name" to Names.panel(intent.panel, lang))))
        is Intent.Tool -> {
            val name = Names.tool(intent.tool, lang)
            val key = when (intent.on) { true -> "tool_on"; false -> "tool_off"; null -> "tool_run" }
            // Said after the tool ran: the handler replaces it when the tool was already in that
            // state or Android only let Aura open the system controls.
            steps(PlannedStep(Action.Tool(intent.tool, intent.on), done = Phrase(key, "name" to name)))
        }
        is Intent.Call -> planCall(intent, lang)
        is Intent.Message -> planMessage(intent, lang)
        is Intent.FindContact -> planContact(intent.who, ContactPurpose.Show, lang)
        is Intent.FindFiles -> planFindFiles(intent, lang)
        is Intent.DeleteFiles -> planDelete(intent, lang)
        is Intent.Timer -> steps(PlannedStep(Action.SetTimer(intent.seconds, intent.label), done = Phrase("timer_set", "duration" to Phrases.duration(intent.seconds, lang))))
        is Intent.Alarm -> everyday.alarm(intent, lang)
        is Intent.Status -> {
            val s = settings()
            val (phrase, emotion) = StatusFormatter.format(intent.topic, directory.snapshot(), lang, s.style, s.temperatureWarnC)
            PlanResult.Answer(phrase, emotion)
        }
        is Intent.Theme -> planTheme(intent.query, lang)
        is Intent.DarkMode -> steps(PlannedStep(Action.SetDarkMode(intent.dark), done = Phrase("dark_mode", "state" to Names.onOff(intent.dark, lang))))
        is Intent.Performance -> steps(PlannedStep(Action.SetPerformance(intent.profile), done = Phrase("performance_set", "profile" to Names.profile(intent.profile, lang))))
        is Intent.CloseApp -> planApp(intent.query, if (intent.force) AppPurpose.ForceStop else AppPurpose.EndTask, lang)
        is Intent.Search -> planSearch(intent, lang)
        is Intent.Directions -> planDirections(intent, lang)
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
        is Pending.PickNumber -> Resolvers.phoneByAnswer(answer, pending.phones)?.let { withPhone(pending.contact, it, pending.purpose, lang) }
        is Pending.MessageBody -> answer.trim().takeIf { it.isNotEmpty() }?.let { message(pending.contact, pending.phone, pending.purpose.copy(body = it), lang) }
        is Pending.MessageRecipient -> answer.trim().takeIf { it.isNotEmpty() }?.let { said ->
            val (people, rest) = recipients(said)
            messageAll(ContactPurpose.Message(pending.body ?: rest, pending.via, also = people), lang)
        }
        is Pending.PickApp -> OptionPicker.pick(answer, pending.candidates.map { it.label })?.let { appStep(pending.candidates[it], pending.purpose, lang) }
        is EverydayPending -> everyday.resume(pending, answer, lang)
    }

    /** Resolves a tap on option [index] of a clarification. */
    fun choose(pending: Pending, index: Int, lang: Lang): PlanResult? = when (pending) {
        is Pending.PickContact -> pending.candidates.getOrNull(index)?.let { withContact(it, pending.purpose, lang) }
        is Pending.PickNumber -> pending.phones.getOrNull(index)?.let { withPhone(pending.contact, it, pending.purpose, lang) }
        is Pending.PickApp -> pending.candidates.getOrNull(index)?.let { appStep(it, pending.purpose, lang) }
        is Pending.MessageBody, is Pending.MessageRecipient -> null
        is EverydayPending -> everyday.choose(pending, index, lang)
    }

    /** Offers to look [query] up on the web, for a question Luma has no answer to herself. */
    fun offerWebSearch(query: String, question: Phrase, lang: Lang): PlanResult.Clarify = everyday.offerWebSearch(query, question, lang)

    /**
     * Folds "open X and <do something in X>" into one in-app request: "open YouTube and search for
     * cats" searches YouTube, "open WhatsApp and text Sara saying hi" messages her there, "open
     * Spotify and play Fairuz" plays her there. The name of an app and nothing else opens it.
     */
    fun combine(intents: List<Intent>): List<Intent> {
        val out = ArrayList<Intent>()
        for (said in intents) {
            val i = if (said is Intent.Unknown && Resolvers.appNamed(said.text, directory.apps()) != null) Intent.OpenApp(said.text) else said
            val prev = out.lastOrNull() as? Intent.OpenApp
            val merged = when {
                prev == null || Resolvers.appNamed(prev.query, directory.apps()) == null -> null
                i is Intent.Search && i.inApp == null -> i.copy(inApp = prev.query)
                i is Intent.Message && i.via == null -> i.copy(via = prev.query)
                i is Everyday.Play && i.query != null && splitTrailingApp(i.query, directory.apps()) == null -> Everyday.Play("${i.query} on ${prev.query}")
                i is Intent.Directions && !i.orApp && i.via == null -> i.copy(via = prev.query)
                i is Intent.Directions && i.via == null && Resolvers.appNamed(i.place, directory.apps()) == null -> i.copy(orApp = false, via = prev.query)
                i is Everyday.TakePhoto && cameraWords.containsMatchIn(TextNormalizer.normalize(prev.query)) -> i
                else -> null
            }
            if (merged != null) out[out.lastIndex] = merged else out += i
        }
        return out
    }

    /**
     * True when the built-in commands complete [intent] inside the app it names, so Luma's brain
     * is not needed for it: searches an app takes from others, messages and calls.
     */
    fun handlesNatively(intent: Intent): Boolean = when (intent) {
        is Intent.Message, is Intent.Call -> true
        is Intent.Search -> intent.inApp != null || splitTrailingApp(intent.query, directory.apps()) != null
        is Intent.Directions -> true
        is Everyday -> true
        else -> false
    }

    /**
     * True when [intent] names an app, contact, theme, event or the like that isn't there: often a
     * sign that the request was not the simple command it looked like ("text Sara the time of my
     * meeting"), so Luma's brain should read it instead, when there is one.
     */
    fun cannotResolve(intent: Intent, lang: Lang): Boolean = when (intent) {
        is Intent.OpenApp, is Intent.CloseApp, is Intent.Call, is Intent.Message, is Intent.FindContact, is Intent.Theme, is Intent.Search,
        is Everyday.Remind, is Everyday.CancelReminder, is Everyday.DeleteNote, is Everyday.Reply, is Everyday.TimeIn, is Everyday.DaysUntil -> when (val r = plan(intent, lang)) {
            is PlanResult.Answer -> r.phrase.key in NOT_FOUND
            is PlanResult.Clarify -> r.question.key in NOT_FOUND
            is PlanResult.Steps -> false
        }
        else -> false
    }

    // ---------------------------------------------------------------------------------------- //

    private fun steps(vararg s: PlannedStep) = PlanResult.Steps(s.toList())

    private fun planCall(i: Intent.Call, lang: Lang): PlanResult {
        val apps = directory.apps()
        val via = if (i.via != null) Resolvers.appNamed(i.via, apps) ?: return PlanResult.Answer(Phrase("app_not_found", "query" to i.via), Emotion.Confused)
        else if (i.video) CALL_APPS.firstNotNullOfOrNull { p -> apps.firstOrNull { it.packageName == p } } ?: return PlanResult.Answer(Phrase("video_needs_app"), Emotion.Confused)
        else null
        return planContact(i.who, ContactPurpose.Call(i.speaker, via, i.video), lang)
    }

    private val smsWords = Regex("^(?:sms|text|texts|text message|messages|message|الرسائل|رسائل|رساله|رساله نصيه|مسج)$")
    private val messengerNames = Regex("whatsapp|telegram|signal|messenger|viber|واتس|تلجرام|تليجرام|تيليجرام|ماسنجر|سيجنال|فايبر")

    private fun planMessage(i: Intent.Message, lang: Lang): PlanResult {
        var via: AppRef? = null
        if (i.via != null && !smsWords.matches(TextNormalizer.normalize(i.via))) {
            via = Resolvers.appNamed(i.via, directory.apps())?.takeUnless { smsWords.matches(TextNormalizer.normalize(it.label)) }
            // "on WhatsApp" with no WhatsApp installed is an answer; "in the morning" was never an app.
            if (via == null && messengerNames.containsMatchIn(TextNormalizer.normalize(i.via))) {
                return PlanResult.Answer(Phrase("app_not_found", "query" to i.via), Emotion.Confused)
            }
        }
        if (i.who == null) return PlanResult.Clarify(Phrase("message_recipient_question"), emptyList(), Pending.MessageRecipient(i.body, via))
        val (people, body) = if (i.body == null) recipients(i.who) else (listOf(i.who) to i.body)
        return messageAll(ContactPurpose.Message(body, via, also = people), lang)
    }

    /** Plans a message to everyone still in [p]. Someone who can't be reached keeps nobody else from getting theirs. */
    private fun messageAll(p: ContactPurpose.Message, lang: Lang): PlanResult {
        var notes = p.notes
        var last: PlanResult.Answer? = null
        for ((n, who) in p.also.withIndex()) {
            val r = planContact(who, p.copy(also = p.also.drop(n + 1), notes = notes), lang)
            if (r !is PlanResult.Answer) return r
            last = r
            notes = notes + r.phrase
        }
        return if (p.ready.isEmpty() && last != null) last else PlanResult.Steps(p.ready, notes)
    }

    /**
     * Takes "Lina hello" or "mom and Omar the meeting moved to 4" apart: the names at the start that
     * are in the contacts, and what to tell them. Whole when nothing in it is a contact.
     */
    private fun recipients(said: String): Pair<List<String>, String?> {
        val contacts = (directory.contacts() as? Lookup.Ok)?.items ?: return listOf(said) to null
        // Digits may be Arabic ones; the message after the number keeps its own.
        phoneFirst.find(said.trim().map { if (it.isDigit()) Character.digit(it, 10).digitToChar() else it }.joinToString(""))?.let { m ->
            return listOf(m.groupValues[1]) to m.groups[2]?.let { said.trim().substring(it.range.first) }
        }
        TextNormalizer.normalizeMapped(said).let { n -> groupFirst.find(n.text)?.let { m -> return listOf(m.groups[1]!!.range.let { said.substring(n.originalRange(it.first, it.last + 1)) }) to said.substring(n.originalRange(m.groups[2]!!.range.first, n.text.length)).trim() } }
        var rest = said.trim().split(Regex("\\s+"))
        val names = ArrayList<String>()
        while (rest.isNotEmpty()) {
            val joined = names.isNotEmpty()
            val from = if (joined && rest[0].lowercase() in setOf("and", "&", "و")) 1 else 0
            // After the first name, only "and" or "و" brings another.
            val words = if (from == 1) rest.drop(1) else if (joined && rest[0].startsWith("و")) listOf(rest[0].drop(1)) + rest.drop(1) else if (joined) break else rest
            val n = (minOf(3, words.size) downTo 1).firstOrNull { n -> Resolvers.namesContact(words.take(n).joinToString(" ").trimEnd(',', '،', ':'), contacts) } ?: break
            names += words.take(n).joinToString(" ").trimEnd(',', '،', ':')
            rest = words.drop(n)
        }
        if (names.isEmpty()) return listOf(if (said.trim().split(' ').size > 3) said.trim().substringBefore(' ') else said) to null
        return names to rest.joinToString(" ").replace(Regex("^(?:that|saying)\\s+", RegexOption.IGNORE_CASE), "").trim(',', '،', ':', ' ').ifEmpty { null }
    }

    private val searchPreposition = Regex("\\s+(?:on|in|at|using|with|via|inside|علي|في|عبر|داخل|من)\\s+(?:the\\s+|my\\s+)?")

    /** "cats on YouTube" → ("cats", YouTube) when the words after a preposition clearly name an app. */
    private fun splitTrailingApp(query: String, apps: List<AppRef>): Pair<String, AppRef>? {
        for (m in searchPreposition.findAll(query).toList().asReversed()) {
            val head = query.substring(0, m.range.first).trim()
            val tail = query.substring(m.range.last + 1).trim()
            if (head.isEmpty() || tail.isEmpty()) continue
            Resolvers.appNamed(tail, apps)?.let { return head to it }
        }
        return null
    }

    private fun planSearch(i: Intent.Search, lang: Lang): PlanResult {
        val apps = directory.apps()
        val target: Pair<String, AppRef>? = if (i.inApp != null) {
            Resolvers.appNamed(i.inApp, apps)?.let { i.query to it } ?: return PlanResult.Answer(Phrase("app_not_found", "query" to i.inApp), Emotion.Confused)
        } else splitTrailingApp(i.query, apps)
        if (target == null) return steps(PlannedStep(Action.Navigate(AuraDestination.Search, i.query), announce = Phrase("searching", "query" to i.query)))
        val (query, app) = target
        return steps(PlannedStep(Action.SearchInApp(app.packageName, app.label, query), announce = Phrase("searching_in", "query" to query, "app" to app.label)))
    }

    private fun planDirections(i: Intent.Directions, lang: Lang): PlanResult {
        val apps = directory.apps()
        if (i.orApp) Resolvers.appNamed(i.place.replace(Regex("^the\\s+", RegexOption.IGNORE_CASE), ""), apps)?.let { return appStep(it, AppPurpose.Open, lang) }
        // "to the airport with Waze"
        val split = if (i.via == null) splitTrailingApp(i.place, apps) else null
        val place = split?.first ?: i.place
        val app = split?.second ?: i.via?.let { Resolvers.appNamed(it, apps) ?: return PlanResult.Answer(Phrase("app_not_found", "query" to it), Emotion.Confused) }
        // Maps know the user's saved places by their English names.
        val saved = TextNormalizer.normalize(place).let { if (homeWords.matches(it)) "home" else if (workWords.matches(it)) "work" else null }
        return steps(
            PlannedStep(Action.Directions(saved ?: place, i.walking, app?.packageName), announce = if (saved == "home") Phrase("directions_home") else Phrase("directions", "place" to place)),
        )
    }

    private fun planApp(query: String, purpose: AppPurpose, lang: Lang): PlanResult =
        when (val r = Resolvers.resolveApp(query, directory.apps(), preferRunning = purpose != AppPurpose.Open)) {
            is Resolution.Found -> appStep(r.item, purpose, lang)
            is Resolution.Ambiguous -> PlanResult.Clarify(
                Phrase(if (r.candidates.size == 1) "did_you_mean" else "which_app", "options" to Phrases.list(r.candidates.map { it.label }, lang)),
                r.candidates.map { it.label }, Pending.PickApp(purpose, r.candidates),
            )
            else -> openOnly(query, lang).takeIf { purpose == AppPurpose.Open } ?: PlanResult.Answer(Phrase("app_not_found", "query" to query), Emotion.Confused)
        }

    /**
     * "Telegram and mute the family group", with nothing that can work inside Telegram: opens the
     * app and says that the rest is the user's. Null when it doesn't start with an app.
     */
    fun openOnly(request: String, lang: Lang): PlanResult.Steps? {
        val m = openAnd.find(TextNormalizer.normalize(request)) ?: return null
        val app = Resolvers.appNamed(m.groupValues[1], directory.apps()) ?: return null
        return PlanResult.Steps((appStep(app, AppPurpose.Open, lang) as PlanResult.Steps).steps, listOf(Phrase("open_only", "app" to app.label)))
    }

    private fun appStep(app: AppRef, purpose: AppPurpose, lang: Lang): PlanResult = when (purpose) {
        AppPurpose.Open -> steps(PlannedStep(Action.OpenApp(app.packageName, app.label, app.activity), announce = Phrase("opening", "name" to app.label)))
        AppPurpose.EndTask -> steps(PlannedStep(Action.EndTask(app.packageName, app.label), done = Phrase("end_task_done", "name" to app.label)))
        AppPurpose.ForceStop -> steps(PlannedStep(Action.ForceStop(app.packageName, app.label), confirm = Phrase("confirm_force_stop", "name" to app.label), done = Phrase("force_stopped", "name" to app.label)))
    }

    /** "my family group hello", "مجموعة العائلة أنا وصلت": the name ends with "group", or is the word after "مجموعة". */
    private val groupFirst = Regex("^((?:(?:the|my|our)\\s+)?(?:\\S+\\s+){0,3}?group(?:\\s+chat)?|(?:ال|لل)?(?:مجموعه|جروب|قروب|كروب)\\s+\\S+)\\s+(.+)$")
    private val group = Regex("(?:^|\\s)(?:group(?:\\s+chat)?$|(?:ال|لل)?(?:مجموعه|جروب|قروب|كروب)(?=\\s|$))")

    /** A chat that goes by a name of its own. "family group" names no app, and groups are only in chat apps. */
    private fun planChat(name: String, p: ContactPurpose.Message, lang: Lang): PlanResult {
        val via = p.via ?: directory.apps().let { apps -> CHAT_APPS.firstNotNullOfOrNull { c -> apps.firstOrNull { it.packageName == c } } } ?: return PlanResult.Answer(Phrase("group_needs_app"), Emotion.Confused)
        return messageOrAsk(ContactRef(NO_CONTACT, name, emptyList()), null, p.copy(via = via), lang)
    }

    private fun planContact(who: String, purpose: ContactPurpose, lang: Lang): PlanResult {
        if (purpose is ContactPurpose.Message && group.containsMatchIn(TextNormalizer.normalize(who))) return planChat(who, purpose, lang)
        if (purpose !is ContactPurpose.Show && Resolvers.isPhoneNumber(who)) {
            val number = who.filter { it.isDigit() || it == '+' }
            return withPhone(ContactRef(NO_CONTACT, number, listOf(PhoneRef(number))), PhoneRef(number), purpose, lang)
        }
        return when (val r = Resolvers.resolveContact(who, directory.contacts())) {
            is Resolution.Found -> withContact(r.item, purpose, lang)
            is Resolution.Ambiguous -> PlanResult.Clarify(
                Phrase("which_contact", "options" to Phrases.list(contactLabels(r.candidates), lang)),
                contactLabels(r.candidates), Pending.PickContact(purpose, r.candidates),
            )
            is Resolution.PermissionMissing -> PlanResult.Answer(Phrase("contacts_permission"), Emotion.Concerned)
            // People on Telegram or Instagram need not be contacts: their chat goes by their name there.
            Resolution.NotFound -> if (purpose is ContactPurpose.Message && purpose.via != null && purpose.body != null) planChat(who, purpose, lang)
            else PlanResult.Answer(Phrase("contact_not_found", "query" to who), Emotion.Confused)
        }
    }

    private fun withContact(contact: ContactRef, purpose: ContactPurpose, lang: Lang): PlanResult {
        if (purpose is ContactPurpose.Show) return showContact(contact, lang)
        // Which of several numbers only matters to apps that open a chat from one.
        val app = (purpose as? ContactPurpose.Message)?.via ?: (purpose as? ContactPurpose.Call)?.via
        if (app != null && (purpose is ContactPurpose.Call || app.packageName !in Action.SendViaApp.NUMBER_LINK_APPS)) {
            return withPhone(contact, (Resolvers.choosePhone(contact) as? PhoneChoice.Single)?.phone, purpose, lang)
        }
        return when (val choice = Resolvers.choosePhone(contact)) {
            is PhoneChoice.Single -> withPhone(contact, choice.phone, purpose, lang)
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

    /** [phone] may only be null for calls and messages in an app. */
    private fun withPhone(contact: ContactRef, phone: PhoneRef?, purpose: ContactPurpose, lang: Lang): PlanResult = when (purpose) {
        is ContactPurpose.Call -> if (purpose.via != null) steps(
            PlannedStep(
                Action.CallInApp(purpose.via.packageName, purpose.via.label, contact.id, contact.name, phone?.number, purpose.video),
                confirm = Phrase(if (purpose.video) "confirm_video_call_app" else "confirm_call_app", "name" to contact.name, "app" to purpose.via.label),
                done = Phrase("call_placed_app", "name" to contact.name, "app" to purpose.via.label),
            ),
        ) else steps(
            PlannedStep(
                Action.PlaceCall(requireNotNull(phone) { "a phone call needs a number" }.number, contact.name, purpose.speaker),
                confirm = Phrase(if (purpose.speaker) "confirm_call_speaker" else "confirm_call", "name" to contact.name, "number" to phone.number),
                done = Phrase("call_placed", "name" to contact.name),
            ),
        )
        is ContactPurpose.Message -> messageOrAsk(contact, phone, purpose, lang)
        ContactPurpose.Show -> steps(PlannedStep(Action.ShowContact(contact.id, contact.name), announce = Phrase("contact_shown", "name" to contact.name)))
    }

    /** Opens the contact's card and says the numbers, which is what "what's Omar's number" asks. */
    private fun showContact(contact: ContactRef, lang: Lang): PlanResult {
        val numbers = contact.phones.map { if (contact.phones.size == 1) it.number else "${Names.phoneType(it.type, lang)} ${it.number}" }
        val phrase = if (numbers.isEmpty()) Phrase("contact_shown", "name" to contact.name) else Phrase("contact_details", "name" to contact.name, "numbers" to Names.list(numbers, lang))
        return steps(PlannedStep(Action.ShowContact(contact.id, contact.name), announce = phrase))
    }

    private fun messageOrAsk(contact: ContactRef, phone: PhoneRef?, purpose: ContactPurpose.Message, lang: Lang): PlanResult =
        if (purpose.body.isNullOrBlank()) PlanResult.Clarify(Phrase("message_body_question", "name" to contact.name), emptyList(), Pending.MessageBody(contact, phone, purpose))
        else message(contact, phone, purpose, lang)

    /** The message to [contact], and on to whoever else it is for. */
    private fun message(contact: ContactRef, phone: PhoneRef?, purpose: ContactPurpose.Message, lang: Lang): PlanResult =
        messageAll(purpose.copy(ready = purpose.ready + messageStep(contact, phone, purpose.body.orEmpty(), purpose.via)), lang)

    /** [phone] may only be null with [via]: an SMS always has a number. */
    private fun messageStep(to: ContactRef, phone: PhoneRef?, body: String, via: AppRef?): PlannedStep = if (via != null) PlannedStep(
        Action.SendViaApp(via.packageName, via.label, to.name, phone?.number, body, to.id.takeIf { it != NO_CONTACT }),
        confirm = Phrase("confirm_message_app", "name" to to.name, "body" to body, "app" to via.label),
        done = Phrase("message_sent_app", "name" to to.name, "app" to via.label),
    ) else PlannedStep(
        Action.SendMessage(requireNotNull(phone) { "an SMS needs a number" }.number, to.name, body),
        confirm = Phrase("confirm_message", "name" to to.name, "body" to body),
        done = Phrase("message_sent", "name" to to.name),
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
        val what = Names.files(i.query, i.kind, i.range, lang)
        return when (val r = directory.files(fileQuery(i.query, i.kind, i.range, 1000))) {
            is Lookup.PermissionMissing -> PlanResult.Answer(Phrase("permission_needed", "feature" to Names.destination(AuraDestination.Files, lang)), Emotion.Concerned)
            is Lookup.Ok -> if (r.items.isEmpty()) PlanResult.Answer(Phrase("files_none", "what" to what), Emotion.Sad)
            else steps(PlannedStep(Action.FindFiles(i.query, i.kind, i.range), announce = Phrase("files_found", "count" to r.items.size, "what" to what)))
        }
    }

    private fun planDelete(i: Intent.DeleteFiles, lang: Lang): PlanResult {
        // A delete must be narrowed by name, type or date; "delete everything" is never planned.
        if (i.query.isNullOrBlank() && i.kind == FileKind.Any && i.range == null) return PlanResult.Answer(Phrase("delete_too_broad"), Emotion.Concerned)
        val what = Names.files(i.query, i.kind, i.range, lang)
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

    private val openAnd = Regex("^(?:(?:open(?: up)?|launch|start|go to|افتح|افتحي|شغل|شغلي)\\s+)?(\\S+(?:\\s+\\S+){0,2}?)\\s+(?:and\\s+|then\\s+|و\\s*|ثم\\s+)\\S")
    private val cameraWords = Regex("\\bcamera\\b|كاميرا")
    private val homeWords = Regex("^(?:home|my home|my house|(?:ال)?بيت(?:ي|نا)?|(?:ال)?منزلي?|(?:ال)?دار)$")
    private val workWords = Regex("^(?:work|my work|(?:the |my )?office|(?:ال)?شغلي?|(?:ال)?دوامي?|(?:ال)?عملي?|(?:ال)?مكتبي?)$")
    /** A number to write to: one long word of digits, or groups of them after a "+". */
    private val phoneFirst = Regex("^(\\+?\\d[\\d-]{6,}|\\+\\d+(?:[ -]\\d+)+)(?:\\s+(.+))?$")

    private companion object {
        /** Answers and questions that mean something the user named isn't there. */
        /** Stands in for the contact of a bare number or a chat that is only known by its name. */
        const val NO_CONTACT = -1L

        /** Chat apps in the order a group is looked for in them when the user names none. */
        val CHAT_APPS = listOf("com.whatsapp", "com.whatsapp.w4b", "org.telegram.messenger", "org.telegram.messenger.web", "org.thoughtcrime.securesms", "com.facebook.orca", "com.viber.voip", "com.instagram.android", "com.discord")

        /** Apps that take video calls to a contact from other apps, in the order they are tried. */
        val CALL_APPS = listOf("com.whatsapp", "com.whatsapp.w4b", "org.telegram.messenger", "org.telegram.messenger.web", "org.thoughtcrime.securesms", "com.google.android.apps.tachyon", "com.viber.voip")

        val NOT_FOUND = setOf("app_not_found", "contact_not_found", "theme_not_found", "event_not_found_when", "reminder_not_found", "note_not_found", "time_in_unknown", "days_until_unknown")
    }
}
