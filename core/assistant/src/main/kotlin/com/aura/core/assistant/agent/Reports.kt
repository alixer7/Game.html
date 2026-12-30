package com.aura.core.assistant.agent

import com.aura.core.assistant.device.CallKind
import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.DayWeather
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.FileRef
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.Sky
import com.aura.core.assistant.device.SongRef
import com.aura.core.assistant.device.WeatherRef
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.assistant.reply.Names
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import java.time.Duration
import java.time.Instant
import java.time.LocalDate
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit
import java.util.Locale
import kotlin.math.roundToInt

/** What a tool found or did: [said] to the user in their language, [output] for a model that called it. */
data class Report(val said: String, val output: String) {
    fun done(undo: UndoHandle? = null) = ActionResult.Done(Phrase("plain", "text" to said), undo, output)

    /** For something that could not be done: the task stops here. */
    fun failed(reason: FailReason = FailReason.Error, capability: String? = null) = ActionResult.Failed(reason, Phrase("plain", "text" to said), capability, output)
}

/**
 * Words the results of Luma's tools: once as she tells the user, in [lang], and once for a language
 * model, in terse English with the ids it needs for its next call. The phone and the benchmark's
 * pretend phone share this, so a model is measured on the very words it meets in real use.
 */
class Reports(private val lang: Lang, private val now: ZonedDateTime, private val use24h: Boolean = false) {

    // ---- Dates and times ------------------------------------------------------------------------- //

    private fun t(en: String, ar: String) = if (lang == Lang.Ar) ar else en
    private val locale = if (lang == Lang.Ar) Locale.forLanguageTag("ar") else Locale.ENGLISH

    fun time(z: ZonedDateTime): String = Phrases.timeOfDay(z.hour, z.minute, lang, use24h)

    /** "today", "tomorrow", "on Monday", "on Monday 4 January". */
    fun day(d: LocalDate): String {
        val ahead = ChronoUnit.DAYS.between(now.toLocalDate(), d)
        fun name(p: String) = t("on ", "يوم ") + d.format(DateTimeFormatter.ofPattern(p, locale))
        return when {
            ahead == 0L -> t("today", "اليوم")
            ahead == 1L -> t("tomorrow", "غدًا")
            ahead == -1L -> t("yesterday", "أمس")
            ahead in 2..6 -> name("EEEE")
            d.year == now.year -> name("EEEE d MMMM")
            else -> name("EEEE d MMMM yyyy")
        }
    }

    /** "in 20 minutes" for the coming hour, with the time; else the moment. */
    private fun soon(z: ZonedDateTime): String {
        val minutes = Math.round(Duration.between(now, z).seconds / 60.0).toInt()
        return if (minutes in 1..59) Phrases.duration(minutes * 60, lang).let { t("in $it (${time(z)})", "بعد $it (${time(z)})") } else moment(z)
    }

    /** "tomorrow at 10:00 AM". */
    fun moment(z: ZonedDateTime): String = "${day(z.toLocalDate())} ${t("at", "الساعة")} ${time(z)}"

    fun ago(z: ZonedDateTime): String {
        val minutes = Duration.between(z, now).toMinutes().toInt()
        return when {
            minutes < 1 -> t("just now", "الآن")
            minutes < 60 -> since(minutes * 60)
            minutes < 12 * 60 -> since(minutes / 60 * 3600)
            else -> moment(z)
        }
    }

    private fun since(seconds: Int) = Phrases.duration(seconds, lang).let { t("$it ago", "قبل $it") }

    private fun counted(n: Int, one: String, many: String, ar1: String, ar2: String, arFew: String, arMany: String) = if (lang == Lang.Ar) when (n) {
        1 -> ar1
        2 -> ar2
        in 3..10 -> "$n $arFew"
        else -> "$n $arMany"
    } else "$n ${if (n == 1) one else many}"

    private fun String.cap() = replaceFirstChar { it.titlecase(Locale.ENGLISH) }

    /** "new york" as a name is written: "New York". Left alone when the user gave it capitals. */
    private fun String.proper() = if (any { it.isUpperCase() }) cap() else split(' ').mapIndexed { i, w -> if (i > 0 && w in SMALL) w else w.cap() }.joinToString(" ")

    /** [items] one per line, the first [max] of them. */
    private fun lines(items: List<String>, max: Int = 5): String =
        items.take(max).joinToString("\n") + if (items.size > max) t("\nand ${items.size - max} more.", "\nو${items.size - max} غيرها.") else ""

    private fun quote(s: String) = t("“$s”", "«$s»")

    // ---- The calendar -------------------------------------------------------------------------------- //

    private fun eventLine(e: EventRef, withDay: Boolean): String {
        val at = when {
            e.allDay && withDay -> day(e.start.toLocalDate()).cap()
            e.allDay -> t("All day", "طوال اليوم")
            withDay -> moment(e.start).cap()
            else -> t("${time(e.start)} to ${time(e.end)}", "${time(e.start)} إلى ${time(e.end)}")
        }
        return "$at: ${e.title}" + (e.place?.let { t(", ", "، ") + it } ?: "")
    }

    /** What is on the calendar on [days]; only what [about] names, or only the [next] one. */
    fun events(items: List<EventRef>, days: ClosedRange<LocalDate>, about: String? = null, next: Boolean = false): Report {
        val span = if (days.start == days.endInclusive) day(days.start) else t("from ${bare(days.start)} to ${bare(days.endInclusive)}", "من ${bare(days.start)} إلى ${bare(days.endInclusive)}")
        val spanModel = if (days.start == days.endInclusive) DAY.format(days.start) else "${DAY.format(days.start)} to ${DAY.format(days.endInclusive)}"
        if (items.isEmpty()) return when {
            about != null -> Report(t("I couldn't find ${quote(about)} in your calendar.", "لم أجد ${quote(about)} في تقويمك."), "No event about \"$about\" ($spanModel).")
            next -> Report(t("Nothing is coming up on your calendar.", "لا يوجد شيء قادم في تقويمك."), "No upcoming events.")
            else -> Report(t("Your calendar is free $span.", "تقويمك فارغ $span."), "No events, $spanModel.")
        }
        val output = items.joinToString("\n", transform = ::eventModel)
        if (next || (about != null && items.size == 1)) {
            val e = items.first()
            val at = if (e.allDay) t("${day(e.start.toLocalDate())}, all day", "${day(e.start.toLocalDate())}، طوال اليوم") else moment(e.start)
            val said = if (about != null) t("${e.title} is $at", "${e.title}: $at") else t("Next is ${e.title}, $at", "التالي ${e.title}، $at")
            return Report(said + (e.place?.let { t(", ", "، ") + it } ?: "") + ".", eventModel(e))
        }
        val count = counted(items.size, "thing", "things", "موعد واحد", "موعدان", "مواعيد", "موعدًا")
        val oneDay = days.start == days.endInclusive
        val head = t("You have $count ${if (about != null) "matching ${quote(about)}" else span}:", "لديك $count $span:")
        return Report(head + "\n" + lines(items.map { eventLine(it, withDay = !oneDay) }, max = 6), output)
    }

    /** The day without "on": "today", "Monday". */
    private fun bare(d: LocalDate) = day(d).removePrefix("on ")

    private fun eventModel(e: EventRef): String =
        (if (e.allDay) "${DAY.format(e.start)} (all day)" else "${stamp(e.start)}–${HM.format(e.end)}") + " · ${e.title}" + (e.place?.let { " · $it" } ?: "")

    /** [alertMinutes]: how long before it the calendar alerts the user, if it does. */
    fun eventAdded(e: EventRef, repeat: Repeat? = null, alertMinutes: Int? = null): Report {
        val at = if (e.allDay) day(e.start.toLocalDate()) else moment(e.start)
        val often = repeat?.let { t(", ", "، ") + Names.repeat(it, lang) }.orEmpty()
        val alert = alertMinutes?.let { Phrases.duration(it * 60, lang) }?.let { t(" You'll be alerted $it before.", " سيصلك تنبيه قبله بـ$it.") }.orEmpty()
        return Report(
            t("Added to your calendar: ${e.title}, $at$often${e.place?.let { ", $it" } ?: ""}.", "أضفت إلى تقويمك: ${e.title}، $at$often${e.place?.let { "، $it" } ?: ""}.") + alert,
            "Added \"${e.title}\" on ${if (e.allDay) DAY.format(e.start) + ", all day" else stamp(e.start)}${repeat?.let { ", " + Names.repeat(it, Lang.En) } ?: ""}.",
        )
    }

    fun noCalendar(): Report = Report(
        t("There's no calendar on this phone that I can add to. Add an account to your calendar app first.", "لا يوجد في هاتفك تقويم أستطيع الإضافة إليه. أضف حسابًا إلى تطبيق التقويم أولًا."),
        "There is no calendar on this phone that Luma can add to.",
    )

    /** How long until [date]; [moon] when sighting the moon settles it. */
    fun countdown(what: String, date: LocalDate, moon: Boolean = false): Report {
        val days = ChronoUnit.DAYS.between(now.toLocalDate(), date).toInt()
        val name = what.proper()
        val on = date.format(DateTimeFormatter.ofPattern(if (date.year == now.year) "EEEE d MMMM" else "EEEE d MMMM yyyy", locale))
        val said = when (days) {
            0 -> t("$name is today.", "$name اليوم.")
            1 -> t("$name is tomorrow, $on.", "$name غدًا، $on.")
            else -> t("$days days until $name: $on.", "باقي ${counted(days, "", "", "يوم", "يومان", "أيام", "يومًا")} على $name: $on.")
        } + if (moon) t(" The moon sighting may move it by a day.", " قد يتقدم أو يتأخر يومًا حسب رؤية الهلال.") else ""
        return Report(said, "$what: ${DAY.format(date)}, in $days days${if (moon) " (may shift by a day with the moon sighting)" else ""}.")
    }

    fun timeIn(place: String, there: ZonedDateTime): Report {
        val ahead = ChronoUnit.DAYS.between(now.toLocalDate(), there.toLocalDate())
        val day = when { ahead > 0 -> t(" tomorrow", " غدًا"); ahead < 0 -> t(" yesterday", " أمس"); else -> "" }
        return Report(t("It's ${time(there)}$day in ${place.proper()}.", "الساعة ${time(there)}$day في $place."), "${place.proper()}: ${stamp(there)}.")
    }

    // ---- Reminders and notes ----------------------------------------------------------------------------- //

    fun reminders(items: List<ReminderRef>): Report {
        if (items.isEmpty()) return Report(t("You have no reminders.", "ليس لديك تذكيرات."), "No reminders.")
        val sorted = items.sortedBy { it.at }
        val output = sorted.joinToString("\n") { "id ${it.id} · ${stamp(it.at)}${it.repeat?.let { r -> ", " + Names.repeat(r, Lang.En) } ?: ""} · ${it.text}" }
        val count = counted(items.size, "reminder", "reminders", "تذكير واحد", "تذكيران", "تذكيرات", "تذكيرًا")
        return Report(t("You have $count:", "لديك $count:") + "\n" + lines(sorted.map { "${due(it).cap()}: ${it.text}" }), output)
    }

    /** "tomorrow at 9:00 AM", "every day at 9:00 AM", "every month: next on Friday 1 January at 9:00 AM". */
    fun due(r: ReminderRef): String {
        val repeat = r.repeat ?: return moment(r.at)
        val often = Names.repeat(repeat, lang)
        return if (repeat.weekdays() != null) t("$often at ${time(r.at)}", "$often الساعة ${time(r.at)}") else t("$often, next ${moment(r.at)}", "$often، القادم ${moment(r.at)}")
    }

    /** [exact]: false when Android may deliver it late, because the user has not allowed exact alarms. */
    fun reminderSet(r: ReminderRef, exact: Boolean): Report = Report(
        (if (r.repeat == null) t("Okay, I'll remind you ${soon(r.at)}: ${r.text}.", "حسنًا، سأذكّرك ${soon(r.at)}: ${r.text}.") else t("Okay, I'll remind you ${due(r)}: ${r.text}.", "حسنًا، سأذكّرك ${due(r)}: ${r.text}.")) +
            if (exact) "" else t(" It may come a few minutes late, because Aura isn't allowed exact alarms.", " قد يتأخر بضع دقائق لأن المنبهات الدقيقة غير مسموحة لأورا."),
        "Reminder ${r.id} set for ${stamp(r.at)}${r.repeat?.let { ", " + Names.repeat(it, Lang.En) } ?: ""}: ${r.text}." + if (exact) "" else " (Android may deliver it a few minutes late: exact alarms are off for Aura.)",
    )

    fun remindersCancelled(gone: List<ReminderRef>): Report = when (gone.size) {
        0 -> Report(t("There was no reminder to cancel.", "لا يوجد تذكير لإلغائه."), "No reminder to cancel.")
        1 -> Report(t("Cancelled the reminder: ${gone[0].text}.", "ألغيت التذكير: ${gone[0].text}."), "Cancelled: ${gone[0].text}.")
        else -> Report(t("Cancelled all ${gone.size} reminders.", "ألغيت كل التذكيرات (${gone.size})."), "Cancelled ${gone.size} reminders.")
    }

    fun noteSaved(n: NoteRef): Report = Report(t("Noted: ${quote(n.text)}.", "سجّلتها: ${quote(n.text)}."), "Saved as note ${n.id}.")

    fun notes(items: List<NoteRef>, about: String?): Report {
        val output = items.joinToString("\n") { "id ${it.id} · ${DAY.format(it.created)} · ${it.text}" }
        return when {
            items.isEmpty() && about != null -> Report(t("I have no note about ${quote(about)}.", "ليس لدي ملاحظة عن ${quote(about)}."), "No note contains \"$about\".")
            items.isEmpty() -> Report(t("You have no notes yet.", "ليس لديك ملاحظات بعد."), "No notes.")
            items.size == 1 -> Report(t("Your note says: ${quote(items[0].text)}.", "ملاحظتك تقول: ${quote(items[0].text)}."), output)
            else -> {
                val count = counted(items.size, "note", "notes", "ملاحظة واحدة", "ملاحظتان", "ملاحظات", "ملاحظة")
                Report(t("You have $count${about?.let { " about ${quote(it)}" } ?: ""}:", "لديك $count${about?.let { " عن ${quote(it)}" } ?: ""}:") + "\n" + lines(items.map { it.text }), output)
            }
        }
    }

    // ---- Lists ------------------------------------------------------------------------------------------------ //

    private fun title(list: NoteRef) = Lists.inline(list.text.lineSequence().first())

    /** [added]: the entries that were not on [list] before; [made]: the list is new. */
    fun listAdded(list: NoteRef, added: List<String>, made: Boolean): Report {
        val name = title(list)
        val things = Names.list(added, lang)
        return when {
            added.isEmpty() -> Report(t("That's already on your $name.", "هذا موجود في $name بالفعل."), "Already on \"$name\".")
            made -> Report(t("I started a $name with $things.", "أنشأت $name وفيها: $things."), "Made \"$name\" with ${added.joinToString()}.")
            else -> Report(t("Added $things to your $name.", "أضفت $things إلى $name."), "Added ${added.joinToString()} to \"$name\".")
        }
    }

    /** [removed] went off the list called [name]; [cleared]: that was all there was, and what the user wanted. */
    fun listRemoved(name: String, removed: List<String>, asked: String, cleared: Boolean): Report = when {
        cleared && removed.isEmpty() -> Report(t("Your $name was empty already.", "$name فارغة بالفعل."), "\"$name\" was empty already.")
        // Named, so that a list cleared by mistake can be made again.
        cleared -> Report(t("Your $name is empty now. I took off ${Names.list(removed, lang)}.", "أفرغت $name، وكان فيها: ${Names.list(removed, lang)}."), "Cleared \"$name\"; it had ${removed.joinToString()}.")
        removed.isEmpty() -> Report(t("${quote(asked)} isn't on your $name.", "${quote(asked)} ليست في $name."), "\"$asked\" is not on \"$name\".")
        else -> Report(t("Took ${Names.list(removed, lang)} off your $name.", "حذفت ${Names.list(removed, lang)} من $name."), "Removed ${removed.joinToString()} from \"$name\".")
    }

    /** [list]: the one asked for, null when there is none; [others]: the lists there are. */
    fun list(list: NoteRef?, name: String, others: List<NoteRef>): Report {
        if (list == null) {
            val there = if (others.isEmpty()) "" else t(" You have: ${Names.list(others.map(::title), lang)}.", " لديك: ${Names.list(others.map(::title), lang)}.")
            return Report(t("You have no $name.", "ليس لديك $name.") + there, "No list called \"$name\".${if (others.isEmpty()) "" else " Lists: ${others.joinToString { title(it) }}."}")
        }
        val entries = Lists.entries(list.text)
        if (entries.isEmpty()) return Report(t("Your ${title(list)} is empty.", "${title(list)} فارغة."), "\"${title(list)}\" is empty.")
        return Report("${title(list).cap()}:\n" + entries.joinToString("\n") { "• $it" }, "${title(list).cap()}: ${entries.joinToString()}")
    }

    fun noteDeleted(n: NoteRef): Report = Report(t("Deleted the note ${quote(n.text.take(60))}.", "حذفت الملاحظة ${quote(n.text.take(60))}."), "Deleted.")

    // ---- Notifications, messages and calls ------------------------------------------------------------------- //

    /** [items] newest first; [ids] are the short names a model uses for them. */
    fun notifications(items: List<NotificationRef>, app: String?, ids: List<String> = items.indices.map { "n${it + 1}" }): Report {
        if (items.isEmpty()) return Report(if (app != null) t("Nothing from $app.", "لا شيء من $app.") else t("No notifications.", "لا توجد إشعارات."), "No notifications${app?.let { " from $it" } ?: ""}.")
        val output = items.mapIndexed { i, n -> "${ids[i]} · ${n.app} · ${n.title}: ${n.text.take(160)}${if (n.canReply) " (can reply)" else ""} · ${agoModel(n.at)}" }.joinToString("\n")
        val count = counted(items.size, "notification", "notifications", "إشعار واحد", "إشعاران", "إشعارات", "إشعارًا")
        val said = items.map { n ->
            val from = if (app != null || n.title.equals(n.app, true) || n.title.isBlank()) n.title.ifBlank { n.app } else t("${n.title} on ${n.app}", "${n.title} في ${n.app}")
            from + if (n.text.isBlank()) "" else ": ${n.text.take(120)}"
        }
        return Report(t("You have $count${app?.let { " from $it" } ?: ""}:", "لديك $count${app?.let { " من $it" } ?: ""}:") + "\n" + lines(said), output)
    }

    fun notificationsCleared(count: Int, app: String?): Report = when {
        count == 0 -> Report(if (app != null) t("There's nothing from $app to clear.", "لا يوجد شيء من $app لمسحه.") else t("There was nothing to clear.", "لا يوجد شيء لمسحه."), "Nothing to clear.")
        else -> {
            val n = counted(count, "notification", "notifications", "إشعارًا واحدًا", "إشعارين", "إشعارات", "إشعارًا")
            Report(t("Cleared $n${app?.let { " from $it" } ?: ""}.", "مسحت $n${app?.let { " من $it" } ?: ""}."), "Cleared $count${app?.let { " from $it" } ?: ""}.")
        }
    }

    fun replied(to: String): Report = Report(t("Replied to $to.", "أرسلت الرد إلى $to."), "Replied to $to.")

    fun notificationGone(): Report = Report(t("That notification isn't there anymore.", "هذا الإشعار لم يعد موجودًا."), "No notification with that key; list the notifications again.")

    /** [app]'s notification has nowhere to type an answer, or did not take it ([tried]). */
    fun noReply(app: String, tried: Boolean = false): Report = Report(
        if (tried) t("$app didn't take the reply. Open it to answer.", "لم يقبل $app الرد. افتحه للرد.") else t("$app doesn't take replies from its notifications. Open it to answer.", "لا يقبل $app الرد من الإشعار. افتحه للرد."),
        if (tried) "$app did not accept the reply." else "That notification takes no reply; open it instead.",
    )

    /** The latest message of each conversation, newest first. */
    fun conversations(items: List<MessageRef>): Report {
        if (items.isEmpty()) return Report(t("You have no messages.", "ليس لديك رسائل."), "No messages.")
        val output = items.joinToString("\n") { m -> "${m.with}${m.via?.let { " on $it" } ?: ""} · ${agoModel(m.at)}${if (m.unread > 0) " · ${m.unread} unread" else ""}: ${if (m.outgoing) "(me) " else ""}${m.text.take(160)}" }
        val unread = items.filter { it.unread > 0 }
        if (unread.isEmpty()) {
            val last = items.firstOrNull { !it.outgoing } ?: return Report(t("No new messages.", "لا رسائل جديدة."), output)
            return Report(t("No new messages. The latest is from ${sentence(last)}", "لا رسائل جديدة. آخرها من ${sentence(last)}"), output)
        }
        val head = counted(unread.size, "person has", "people have", "وصلتك رسالة من شخص واحد", "وصلتك رسائل من شخصين", "أشخاص راسلوك", "شخصًا راسلوك")
        val said = if (unread.size == 1) t("A new message from ${sentence(unread[0])}", "رسالة جديدة من ${sentence(unread[0])}")
        else t("$head written to you:", "$head:") + "\n" + lines(unread.map { sentence(it) })
        return Report(said, output)
    }

    private fun sentence(m: MessageRef) = "${m.with}${m.via?.let { t(" on $it", " في $it") } ?: ""}${t(",", "،")} ${ago(m.at)}: ${m.text.take(240)}"

    /** One conversation, newest first: what [who] wrote since the user's own last message, or their latest. */
    fun messagesWith(who: String, items: List<MessageRef>): Report {
        if (items.isEmpty()) return Report(t("I don't see any messages from $who.", "لا أرى أي رسائل من $who."), "No messages with $who among the texts and the chats that are still in the notifications. Older chats are only in their app: open it, tap the chat, and read the screen.")
        val sorted = items.sortedByDescending { it.at }
        val output = sorted.reversed().joinToString("\n") { m -> "${if (m.outgoing) "Me" else m.with}${m.via?.let { " on $it" } ?: ""} · ${agoModel(m.at)}: ${m.text.take(300)}" }
        val theirs = sorted.takeWhile { !it.outgoing }.ifEmpty { listOfNotNull(sorted.firstOrNull { !it.outgoing }) }.take(3).reversed()
        if (theirs.isEmpty()) return Report(t("$who hasn't written back. You wrote ${ago(sorted[0].at)}: ${sorted[0].text.take(200)}", "لم يصل رد من $who. كتبتَ ${ago(sorted[0].at)}: ${sorted[0].text.take(200)}"), output)
        return Report(if (theirs.size == 1) sentence(theirs[0]) else theirs.joinToString("\n") { sentence(it) }, output)
    }

    fun calls(items: List<CallRef>, missedOnly: Boolean): Report {
        if (items.isEmpty()) return if (missedOnly) Report(t("No missed calls.", "لا مكالمات فائتة."), "No missed calls.") else Report(t("No calls.", "لا توجد مكالمات."), "No calls.")
        val output = items.joinToString("\n") { "${it.who} · ${it.kind.name.lowercase()} · ${agoModel(it.at)}${if (it.seconds > 0) " · ${it.seconds / 60}m ${it.seconds % 60}s" else ""}" }
        if (missedOnly) {
            if (items.size == 1) return Report(t("You missed a call from ${items[0].who}, ${ago(items[0].at)}.", "فاتتك مكالمة من ${items[0].who}، ${ago(items[0].at)}."), output)
            val count = counted(items.size, "call", "calls", "مكالمة", "مكالمتان", "مكالمات", "مكالمة")
            return Report(t("You missed $count:", "فاتتك $count:") + "\n" + lines(items.map { "${it.who}${t(",", "،")} ${ago(it.at)}" }), output)
        }
        return Report(t("Your latest calls:", "آخر مكالماتك:") + "\n" + lines(items.map { "${it.who}${t(",", "،")} ${callKind(it.kind)}${t(",", "،")} ${ago(it.at)}" }), output)
    }

    private fun callKind(k: CallKind) = when (k) {
        CallKind.Incoming -> t("incoming", "واردة")
        CallKind.Outgoing -> t("outgoing", "صادرة")
        CallKind.Missed -> t("missed", "فائتة")
        CallKind.Rejected -> t("declined", "مرفوضة")
        CallKind.Other -> t("call", "مكالمة")
    }

    // ---- The weather --------------------------------------------------------------------------------------------- //

    private fun sky(s: Sky, day: Boolean = true) = when (s) {
        Sky.Clear -> if (day) t("sunny", "مشمس") else t("clear", "صافٍ")
        Sky.PartlyCloudy -> t("partly cloudy", "غائم جزئيًا")
        Sky.Cloudy -> t("cloudy", "غائم")
        Sky.Fog -> t("foggy", "ضبابي")
        Sky.Drizzle -> t("drizzling", "رذاذ")
        Sky.Rain -> t("rainy", "ممطر")
        Sky.Snow -> t("snowy", "ثلوج")
        Sky.Thunder -> t("stormy", "عواصف رعدية")
    }

    /**
     * The weather now, or on [days] when those are later. [about] is what a question like "do I need
     * an umbrella?" is after ("rain", "cold" or "sun"), which gets a yes or no first.
     */
    fun weather(w: WeatherRef, days: ClosedRange<LocalDate>?, about: String? = null): Report {
        fun deg(c: Double) = (if (w.metric) c else c * 9 / 5 + 32).roundToInt().toString() + "°"
        val today = now.toLocalDate()
        val place = w.place
        val output = buildString {
            append(place ?: "Here").append(" now: ").append(w.temperatureC.roundToInt()).append("°C, ").append(w.sky.name.replace(Regex("(?<=[a-z])(?=[A-Z])"), " ").lowercase())
            w.feelsLikeC?.let { append(", feels like ").append(it.roundToInt()).append("°C") }
            w.windKmh?.let { append(", wind ").append(it.roundToInt()).append(" km/h") }
            for (d in w.days) append("\n${DAY.format(d.date)}: ${d.minC.roundToInt()} to ${d.maxC.roundToInt()}°C, ${d.sky.name.replace(Regex("(?<=[a-z])(?=[A-Z])"), " ").lowercase()}")
        }
        val chosen = if (days == null) emptyList() else w.days.filter { it.date in days }
        val wet = setOf(Sky.Drizzle, Sky.Rain, Sky.Thunder, Sky.Snow)
        val inPlace = place?.let { t(" in $it", " في $it") } ?: ""
        fun range(d: DayWeather) = t("${deg(d.minC)} to ${deg(d.maxC)}", "من ${deg(d.minC)} إلى ${deg(d.maxC)}")
        if (days != null && chosen.isEmpty() && days.start > today) return Report(t("The forecast doesn't reach that far; I can see ${w.days.size} days ahead.", "التوقعات لا تصل إلى ذلك اليوم؛ أرى ${w.days.size} أيام فقط."), output)

        val said = when {
            about == "cold" || about == "sun" -> {
                val d = chosen.firstOrNull() ?: w.days.firstOrNull { it.date == today }
                val sky = d?.sky ?: w.sky
                val low = d?.minC ?: w.feelsLikeC ?: w.temperatureC
                val yes = if (about == "cold") low < JACKET_C else sky == Sky.Clear || sky == Sky.PartlyCloudy
                val facts = "${d?.let { day(it.date).cap() } ?: t("Now", "الآن")}$inPlace: ${sky(sky)}${t(",", "،")} ${d?.let(::range) ?: deg(w.temperatureC)}."
                when {
                    about == "cold" -> if (yes) t("Yes, take something warm. $facts", "نعم، خذ معك شيئًا دافئًا. $facts") else t("No need. $facts", "لا حاجة. $facts")
                    yes -> t("Yes, the sun will be out. $facts", "نعم، الشمس ستكون ظاهرة. $facts")
                    else -> t("Probably not. $facts", "على الأغلب لا. $facts")
                }
            }
            about == "rain" -> {
                val over = chosen.ifEmpty { w.days.filter { it.date == today } }
                val hit = over.firstOrNull { it.sky in wet }
                val now = w.sky in wet && over.any { it.date == today }
                when {
                    now -> t("Yes, it's ${sky(w.sky, w.isDay)} right now$inPlace, ${deg(w.temperatureC)}.", "نعم، الجو ${sky(w.sky, w.isDay)} الآن$inPlace، ${deg(w.temperatureC)}.")
                    hit != null -> t("Yes: ${day(hit.date)} looks ${sky(hit.sky)}$inPlace, ${range(hit)}.", "نعم: ${day(hit.date)} ${sky(hit.sky)}$inPlace، ${range(hit)}.")
                    else -> over.firstOrNull().let { d -> t("No rain expected${d?.let { " ${day(it.date)}" } ?: ""}$inPlace: ${sky(d?.sky ?: w.sky)}${d?.let { ", ${range(it)}" } ?: ""}.", "لا يُتوقع مطر${d?.let { " ${day(it.date)}" } ?: ""}$inPlace: ${sky(d?.sky ?: w.sky)}${d?.let { "، ${range(it)}" } ?: ""}.") }
                }
            }
            chosen.isEmpty() || chosen.singleOrNull()?.date == today -> {
                val d = w.days.firstOrNull { it.date == today }
                val feels = w.feelsLikeC?.takeIf { kotlin.math.abs(it - w.temperatureC) >= 2 }
                t("It's ${deg(w.temperatureC)} and ${sky(w.sky, w.isDay)}$inPlace", "الحرارة الآن ${deg(w.temperatureC)} والجو ${sky(w.sky, w.isDay)}$inPlace") +
                    (feels?.let { t(", feels like ${deg(it)}", "، والإحساس بها ${deg(it)}") } ?: "") + "." +
                    (d?.let { t(" Today: ${range(it)}.", " اليوم ${range(it)}.") } ?: "")
            }
            chosen.size == 1 -> chosen[0].let { d -> t("${day(d.date).cap()}$inPlace: ${sky(d.sky)}, ${range(d)}.", "${day(d.date)}$inPlace: ${sky(d.sky)}، ${range(d)}.") }
            else -> t("The forecast$inPlace:", "التوقعات$inPlace:") + "\n" + lines(chosen.map { d -> "${bare(d.date).cap()}: ${sky(d.sky)}${t(",", "،")} ${range(d)}" }, max = 7)
        }
        return Report(said, output)
    }

    /** Only the user can agree to ask the weather service, by asking Luma about the weather. */
    fun weatherOff(): Report = Report(t("The weather is off until you allow the weather service.", "الطقس متوقف حتى تسمح بخدمة الطقس."), "The weather is off: the user has not allowed the weather service. Search the web instead.")
    fun weatherNoPlace(): Report = Report(t("I don't know which city you're in.", "لا أعرف في أي مدينة أنت."), "No home city is set; give a place.")
    fun weatherUnreachable(): Report = Report(t("I can't reach the weather service right now.", "لا أستطيع الوصول إلى خدمة الطقس الآن."), "The weather service can't be reached.")
    fun placeUnknown(place: String): Report = Report(t("I couldn't find a place called $place.", "لم أجد مكانًا باسم $place."), "No place called \"$place\".")

    // ---- Sound, screen and switches --------------------------------------------------------------------------------- //

    fun volume(stream: VolumeStream, percent: Int): Report {
        val name = when (stream) {
            VolumeStream.Media -> t("Media volume", "صوت الوسائط")
            VolumeStream.Ring -> t("Ringtone volume", "صوت الرنين")
            VolumeStream.Notification -> t("Notification volume", "صوت الإشعارات")
            VolumeStream.Alarm -> t("Alarm volume", "صوت المنبه")
        }
        return Report(if (percent == 0) t("$name is off.", "$name مكتوم.") else t("$name is at $percent%.", "$name الآن $percent%."), "${stream.name} volume is now $percent%.")
    }

    fun brightness(percent: Int, autoTurnedOff: Boolean): Report = Report(
        t("Brightness is at $percent%.", "السطوع الآن $percent%.") + if (autoTurnedOff) t(" I turned off adaptive brightness so it stays there.", " أوقفت السطوع التلقائي ليبقى كذلك.") else "",
        "Brightness is now $percent%.",
    )

    fun ringer(mode: RingerMode): Report = Report(
        when (mode) {
            RingerMode.Vibrate -> t("Your phone is on vibrate.", "هاتفك الآن على الاهتزاز.")
            RingerMode.Silent -> t("Your phone is on silent.", "هاتفك الآن صامت.")
            RingerMode.Normal -> t("Your phone rings again.", "عاد هاتفك إلى الرنين.")
        },
        "The ringer is now ${mode.name.lowercase()}.",
    )

    fun switched(what: DeviceSwitch, on: Boolean): Report {
        val name = Names.switch(what, lang)
        return Report(t("${name.cap()} is ${if (on) "on" else "off"}.", if (on) "شغّلت $name." else "أوقفت $name."), "${Names.switch(what, Lang.En)} is now ${if (on) "on" else "off"}.")
    }

    /** Arabic words agree with the setting's name: "البيانات تعمل", "الواي فاي يعمل". */
    private fun ar(what: DeviceSwitch, he: String, she: String) = if (what == DeviceSwitch.MobileData || what == DeviceSwitch.Hotspot) she else he

    fun switchedAlready(what: DeviceSwitch, on: Boolean): Report {
        val name = Names.switch(what, lang)
        return Report(
            if (on) t("${name.cap()} is already on.", "$name ${ar(what, "يعمل", "تعمل")} بالفعل.") else t("${name.cap()} is already off.", "$name ${ar(what, "متوقف", "متوقفة")} بالفعل."),
            "${Names.switch(what, Lang.En)} is ${if (on) "on" else "off"} already.",
        )
    }

    /** Its settings are in front, for the user to do it. [tip]: say how Luma could next time. */
    fun switchOpened(what: DeviceSwitch, on: Boolean, tip: Boolean): Report {
        val name = Names.switch(what, lang)
        return Report(
            t("Android leaves $name to you. I opened its settings: turn it ${if (on) "on" else "off"} there.", "يترك أندرويد $name لك. فتحت الإعدادات، ${if (on) ar(what, "شغّله", "شغّلها") else ar(what, "أوقفه", "أوقفها")} من هناك.") +
                if (tip) t(" With Aura's accessibility service on, I can do it for you.", " إن فعّلت خدمة إمكانية الوصول لأورا فسأفعل ذلك بنفسي.") else "",
            "Its settings are open; the user turns ${Names.switch(what, Lang.En)} ${if (on) "on" else "off"} there.",
        )
    }

    fun switchMissing(what: DeviceSwitch): Report = Report(t("This phone has no ${Names.switch(what, lang)}.", "لا يوجد ${Names.switch(what, lang)} في هذا الهاتف."), "This phone has no ${Names.switch(what, Lang.En)}.")
    fun switchFailed(what: DeviceSwitch): Report = Report(t("I couldn't change ${Names.switch(what, lang)}.", "تعذّر عليّ تغيير ${Names.switch(what, lang)}."), "${Names.switch(what, Lang.En)} could not be changed.")

    /** [on]: null when the phone doesn't say. */
    fun switchState(what: DeviceSwitch, on: Boolean?): Report {
        val name = Names.switch(what, lang)
        val en = Names.switch(what, Lang.En)
        return when (on) {
            true -> Report(t("Yes, ${name} is on.", "نعم، $name ${ar(what, "يعمل", "تعمل")}."), "$en is on.")
            false -> Report(t("No, ${name} is off.", "لا، $name ${ar(what, "متوقف", "متوقفة")}."), "$en is off.")
            null -> Report(t("Android doesn't tell me whether $name is on.", "لا يخبرني أندرويد إن ${ar(what, "كان", "كانت")} $name ${ar(what, "يعمل", "تعمل")}."), "The state of $en is not available.")
        }
    }

    fun powerMenu(): Report = Report(t("Here's the power menu. Restart or turn off your phone from there.", "تفضل قائمة الطاقة. أعد تشغيل الهاتف أو أطفئه منها."), "The power menu is open.")

    fun places(query: String): Report = Report(t("Here's where to find ${quote(query)} near you.", "هذه نتائج ${quote(query)} بالقرب منك."), "The map shows places matching \"$query\".")

    /** The text or file was handed to [app] (null: the user picks one) for [to]. */
    fun handedOver(app: String?, to: String?): Report = Report(
        when {
            app != null && to != null -> t("Choose $to in $app and tap Send.", "اختر $to في $app ثم اضغط إرسال.")
            app != null -> t("Choose who gets it in $app.", "اختر المستلم في $app.")
            to != null -> t("Choose the app to send it to $to with.", "اختر التطبيق الذي ترسلها به إلى $to.")
            else -> t("Choose where to send it.", "اختر أين ترسلها.")
        },
        "${app ?: "The share sheet"} is open. The user chooses the recipient and sends it.",
    )

    fun screenTimeout(seconds: Int): Report = Phrases.duration(seconds, lang).let {
        Report(t("The screen now stays on for $it.", "ستبقى الشاشة مضاءة $it."), "The screen now turns off after ${Phrases.duration(seconds, Lang.En)}.")
    }

    // ---- Music ----------------------------------------------------------------------------------------------------------- //

    fun media(command: MediaCommand): Report = Report(
        when (command) {
            MediaCommand.Play -> t("Playing.", "أكمل التشغيل.")
            MediaCommand.Pause -> t("Paused.", "أوقفته مؤقتًا.")
            MediaCommand.Next -> t("Next one.", "التالي.")
            MediaCommand.Previous -> t("Going back one.", "السابق.")
        },
        when (command) { MediaCommand.Play -> "Playing."; MediaCommand.Pause -> "Paused."; MediaCommand.Next -> "Skipped to the next one."; MediaCommand.Previous -> "Went back to the previous one." },
    )

    fun nowPlaying(s: SongRef?): Report {
        if (s == null) return Report(t("Nothing is playing.", "لا يوجد شيء يعمل الآن."), "Nothing is playing.")
        val song = quote(s.title) + (s.artist?.takeIf { it.isNotBlank() }?.let { t(" by $it", " — $it") } ?: "")
        return Report(
            if (s.playing) t("This is $song.", "هذه $song.") else t("$song is paused.", "$song متوقفة مؤقتًا."),
            "${if (s.playing) "Playing" else "Paused"}: ${s.title}${s.artist?.let { " by $it" } ?: ""}${s.app?.let { " on $it" } ?: ""}.",
        )
    }

    /** [playing]: sound came out within a few seconds of asking [app] (null: the phone's music app) for [query]. */
    fun played(query: String?, app: String?, playing: Boolean): Report {
        val what = query?.let(::quote)
        val on = app?.let { t(" on $it", " في $it") }.orEmpty()
        val model = query?.let { "\"$it\"" } ?: "music"
        return if (playing) Report(t("Playing ${what ?: "music"}$on.", "أشغّل ${what ?: "الموسيقى"}$on."), "Playing $model${app?.let { " on $it" } ?: ""}.")
        else Report(
            t("I asked ${app ?: "your music app"} for ${what ?: "music"}, but nothing is playing yet. Pick it there.", "طلبت ${what ?: "الموسيقى"} من ${app ?: "تطبيق الموسيقى"} لكن لم يبدأ التشغيل بعد. اخترها من هناك."),
            "Asked ${app ?: "the music app"} for $model, but nothing is playing yet.",
        )
    }

    // ---- Everything else ----------------------------------------------------------------------------------------------------- //

    fun contact(c: ContactRef): Report {
        val numbers = c.phones.joinToString(t(", ", "، ")) { p -> (if (p.type == PhoneType.Other) "" else Names.phoneType(p.type, lang) + " ") + p.number }
        return Report(
            if (c.phones.isEmpty()) t("${c.name} has no phone number in your contacts.", "لا يوجد رقم لـ${c.name} في جهات اتصالك.") else "${c.name}: $numbers.",
            "${c.name}: " + c.phones.joinToString(", ") { "${it.type.name.lowercase()} ${it.number}" }.ifEmpty { "no phone numbers" },
        )
    }

    fun noContact(who: String): Report = Report(t("I couldn't find $who in your contacts.", "لم أجد $who في جهات اتصالك."), "No contact named $who.")

    /** [items], newest first. */
    fun files(items: List<FileRef>): Report {
        if (items.isEmpty()) return Report(t("I found no files like that.", "لم أجد ملفات كهذه."), "No matching files.")
        fun on(f: FileRef) = Instant.ofEpochMilli(f.modifiedMs).atZone(now.zone)
        val found = counted(items.size, "file", "files", "ملفًا واحدًا", "ملفين", "ملفات", "ملفًا")
        return Report(
            t("I found $found:\n", "وجدت $found:\n") + lines(items.map { "${it.name}${t(",", "،")} ${day(on(it).toLocalDate()).removePrefix("on ")}" }),
            items.joinToString("\n") { "${it.path} · ${it.sizeBytes / 1024} KB · ${date(on(it))}" },
        )
    }

    fun apps(names: List<String>): Report {
        if (names.isEmpty()) return Report(t("No app like that is installed.", "لا يوجد تطبيق كهذا على هاتفك."), "No matching apps.")
        val count = counted(names.size, "app", "apps", "تطبيقًا واحدًا", "تطبيقين", "تطبيقات", "تطبيقًا")
        return Report(t("You have $count: ", "لديك $count: ") + names.take(8).joinToString(t(", ", "، ")) + if (names.size > 8) t(" and ${names.size - 8} more.", " و${names.size - 8} غيرها.") else ".", names.joinToString(", "))
    }

    fun sum(value: String): Report = Report(t("That's $value.", "الناتج $value."), "= $value")

    fun clipboard(text: String?): Report =
        if (text == null) Report(t("Your clipboard is empty, or Android hides it from me right now.", "الحافظة فارغة، أو يخفيها أندرويد عني الآن."), "The clipboard is empty, or Android hides it because Aura is not in front.")
        else Report(t("On your clipboard: ${quote(text.take(300))}", "في الحافظة: ${quote(text.take(300))}"), "On the clipboard: ${text.take(2000)}")

    fun noApp(): Report = Report(t("No app on this phone does that.", "لا يوجد على هاتفك تطبيق لذلك."), "No app on this phone does that.")
    fun notOpened(what: String): Report = Report(t("I couldn't open $what.", "تعذّر عليّ فتح $what."), "$what could not be opened.")

    /** Android kept Luma from opening [what] over another app; a notification lets the user do it. */
    fun openBlocked(what: String): Report = Report(t("Android didn't let me open $what from here. Tap my notification to open it.", "لم يسمح لي أندرويد بفتح $what من هنا. اضغط إشعاري لفتحه."), "Android blocked opening $what from the background; the user can tap a notification to open it.")

    fun camera(mode: String): Report = when (mode) {
        "selfie" -> Report(t("Here's the camera. Switch to the front one if it isn't on yet.", "تفضل الكاميرا. بدّل إلى الأمامية إن لم تكن مفعّلة."), "The camera is open for a selfie; the user takes it.")
        "video" -> Report(t("Here's the camera. Press record when you're ready.", "تفضل الكاميرا. اضغط زر التسجيل حين تكون جاهزًا."), "The camera is open for a video; the user records it.")
        else -> Report(t("Here's the camera.", "تفضل الكاميرا."), "The camera is open; the user takes the photo.")
    }

    /** [address]: null when [to] has none on this phone. */
    fun email(to: String?, address: String?): Report = when {
        address != null -> Report(t("Your email to $to is ready. Check it and tap Send.", "رسالتك إلى $to جاهزة. راجعها ثم اضغط إرسال."), "An email to $address is open; the user sends it.")
        to != null -> Report(t("Your email is ready, but I have no address for $to. Add it, then tap Send.", "رسالتك جاهزة، لكن ليس لدي بريد $to. أضفه ثم اضغط إرسال."), "An email is open, without an address: none is known for $to. The user adds it and sends it.")
        else -> Report(t("Your email is ready. Add who it's for and tap Send.", "رسالتك جاهزة. أضف المستلم ثم اضغط إرسال."), "An email is open; the user adds the recipient and sends it.")
    }

    fun copied(): Report = Report(t("Copied.", "نسخته."), "Copied.")

    fun alarmCancelled(at: ZonedDateTime): Report = Report(t("Turned off your alarm for ${moment(at)}.", "أوقفت منبّه ${moment(at)}."), "The alarm for ${stamp(at)} is off.")

    /** The clock app is showing them; [cancel]: for the user to turn one off there. */
    fun clockShown(timers: Boolean, cancel: Boolean): Report = Report(
        if (timers) t("Here are your timers.", "هذه مؤقتاتك.") + if (cancel) t(" Stop it there.", " أوقفه منها.") else ""
        else t("Here are your alarms.", "هذه منبّهاتك.") + if (cancel) t(" Turn it off there.", " أوقفه منها.") else "",
        "The clock app is showing the ${if (timers) "timers" else "alarms"}${if (cancel) "; the user turns it off there" else ""}.",
    )

    fun nextAlarm(at: ZonedDateTime?): Report =
        if (at == null) Report(t("No alarm is set.", "لا يوجد منبه مضبوط."), "No alarm is set.")
        else Report(t("Your next alarm is ${moment(at)}.", "منبهك القادم ${moment(at)}."), "Next alarm: ${stamp(at)}.")

    /**
     * The day ahead ([missed] false) or what came in meanwhile. Null parts could not be read and are
     * left out; [blocked] names those the user has not allowed, by their capability.
     */
    fun briefing(
        weather: WeatherRef?, events: List<EventRef>?, reminders: List<ReminderRef>, notifications: List<NotificationRef>?, missedCalls: List<CallRef>?, batteryPercent: Int?, missed: Boolean,
        blocked: List<String> = emptyList(),
    ): Report {
        val parts = ArrayList<String>()
        val output = ArrayList<String>()
        val today = now.toLocalDate()
        if (!missed) {
            parts += when (now.hour) {
                in 4..11 -> t("Good morning!", "صباح الخير!")
                in 12..17 -> t("Good afternoon!", "طاب يومك!")
                else -> t("Good evening!", "مساء الخير!")
            }
            weather?.let { w -> weather(w, null).let { parts += it.said; output += it.output.lineSequence().take(2).joinToString("; ") } }
            events?.filter { it.start.toLocalDate() <= today && (it.allDay || it.end.isAfter(now)) }?.let { left ->
                parts += if (left.isEmpty()) t("Nothing more on your calendar today.", "لا شيء آخر في تقويمك اليوم.")
                else t("On your calendar: ", "في تقويمك: ") + Names.list(left.take(4).map { e -> if (e.allDay) e.title else "${e.title} ${t("at", "الساعة")} ${time(e.start)}" }, lang) + "."
                output += if (left.isEmpty()) "No more events today." else left.joinToString("\n", transform = ::eventModel)
            }
            reminders.filter { it.at.toLocalDate() == today && it.at.isAfter(now) }.sortedBy { it.at }.takeIf { it.isNotEmpty() }?.let { due ->
                parts += t("Reminders: ", "تذكيرات: ") + Names.list(due.take(4).map { "${it.text} ${t("at", "الساعة")} ${time(it.at)}" }, lang) + "."
                output += due.joinToString("\n") { "Reminder ${stamp(it.at)}: ${it.text}" }
            }
        }
        missedCalls?.takeIf { it.isNotEmpty() }?.let { calls ->
            val who = calls.map { it.who }.distinct()
            parts += t("You missed ${counted(calls.size, "call", "calls", "", "", "", "")} from ${Names.list(who.take(3), lang)}.", "فاتتك ${counted(calls.size, "", "", "مكالمة", "مكالمتان", "مكالمات", "مكالمة")} من ${Names.list(who.take(3), lang)}.")
            output += calls.joinToString("\n") { "Missed call from ${it.who}, ${agoModel(it.at)}" }
        }
        notifications?.let { all ->
            val people = all.filter { it.canReply }
            if (people.isNotEmpty()) parts += people.take(3).joinToString("\n") { "${t("${it.title} on ${it.app}", "${it.title} في ${it.app}")}: ${it.text.take(120)}" }
            val rest = all.size - people.size
            if (rest > 0) parts += t("${counted(rest, "other notification", "other notifications", "", "", "", "")} waiting.".let { if (people.isEmpty()) it.replace("other ", "") else it }, "و${counted(rest, "", "", "إشعار آخر", "إشعاران آخران", "إشعارات أخرى", "إشعارًا آخر")} بانتظارك.")
            output += if (all.isEmpty()) "No notifications." else notifications(all, null).output
        }
        val unseen = if (blocked.isEmpty()) null else {
            output += "Not allowed to read: ${blocked.joinToString { Names.capability(it, Lang.En).removePrefix("your ") }}."
            t("I'm not allowed to see ${Names.list(blocked.map { Names.capability(it, lang) }, lang)} yet. You can change that in Luma's settings.", "لا يُسمح لي بعد برؤية ${Names.list(blocked.map { Names.capability(it, lang) }, lang)}. يمكنك تغيير ذلك من إعدادات لوما.")
        }
        if (missed && parts.isEmpty()) return if (unseen == null) Report(t("You didn't miss anything.", "لم يفتك شيء."), "Nothing missed.") else Report(unseen, output.joinToString("\n"))
        batteryPercent?.takeIf { !missed && it <= 30 }?.let { parts += t("Your battery is at $it%, so charge before you go.", "بطاريتك $it%، فاشحنها قبل أن تخرج.") }
        unseen?.let { parts += it }
        return Report(parts.joinToString("\n"), output.joinToString("\n"))
    }

    // ---- What a call is about to do ------------------------------------------------------------------------------------------------ //

    /** One line on what [c] does, for its approval card and the list of a task's steps. */
    fun summary(c: AgentCall): String {
        fun s(k: String) = c.str(k).orEmpty()
        fun on(k: String) = c.str(k)?.let { quote(it.take(60)) }.orEmpty()
        val given = c.str("at") ?: c.str("start")
        val at = given?.let { AgentTime.parse(it, now) }
        val moment = at?.let { if (c.bool("all_day") == true) day(it.toLocalDate()) else moment(it) } ?: given.orEmpty()
        val level = c.int("percent")?.let { t("to $it%", "إلى $it%") } ?: c.change(1)?.let { if (it > 0) t("up", "للأعلى") else t("down", "للأسفل") }.orEmpty()
        return when (c.tool) {
            "read_screen" -> t("Read the screen", "قراءة الشاشة")
            "scroll" -> t("Scroll", "التمرير")
            "go_back" -> t("Press Back", "الرجوع")
            "go_home" -> t("Go home", "الذهاب إلى الرئيسية")
            "wait" -> t("Wait", "الانتظار")
            "list_notifications" -> t("Read notifications", "قراءة الإشعارات")
            "clear_notifications" -> c.str("app")?.let { t("Clear notifications from $it", "مسح إشعارات $it") } ?: t("Clear all notifications", "مسح كل الإشعارات")
            "read_messages" -> c.str("who")?.let { t("Read messages from $it", "قراءة رسائل $it") } ?: t("Read messages", "قراءة الرسائل")
            "recent_calls" -> t("Check recent calls", "مراجعة المكالمات الأخيرة")
            "contact_details" -> t("Look up ${s("who")}", "البحث عن ${s("who")}")
            "compose_email" -> t("Write an email", "كتابة بريد إلكتروني") + c.str("to")?.let { t(" to $it", " إلى $it") }.orEmpty()
            "list_events" -> t("Check the calendar", "مراجعة التقويم")
            "add_event" -> t("Add ${on("title")} $moment", "إضافة ${on("title")} $moment") + often(c)
            "add_reminder" -> {
                val repeat = c.str("repeat")?.let { Repeat.parse(it) }
                val due = at?.takeIf { repeat != null }?.let { due(ReminderRef(0, s("text"), it, repeat)) } ?: moment
                t("Remind you $due: ${s("text")}", "تذكيرك $due: ${s("text")}")
            }
            "list_reminders" -> t("Check reminders", "مراجعة التذكيرات")
            "cancel_reminder" -> if (s("id") == "all") t("Cancel all reminders", "إلغاء كل التذكيرات") else t("Cancel a reminder", "إلغاء تذكير")
            "clock" -> t("Check the clock app", "مراجعة تطبيق الساعة")
            "briefing" -> t("Sum up your day", "تلخيص يومك")
            "add_note" -> t("Save a note: ${on("text")}", "حفظ ملاحظة: ${on("text")}")
            "find_notes" -> t("Look through your notes", "البحث في ملاحظاتك")
            "add_to_list" -> Lists.inline(Lists.title(c.str("list"), lang)).let { l -> t("Add ${s("items")} to your $l", "إضافة ${s("items")} إلى $l") }
            "remove_from_list" -> Lists.inline(Lists.title(c.str("list"), lang)).let { l -> if (s("item") == "all") t("Clear your $l", "إفراغ $l") else t("Take ${s("item")} off your $l", "حذف ${s("item")} من $l") }
            "show_list" -> Lists.inline(Lists.title(c.str("list"), lang)).let { l -> t("Read your $l", "قراءة $l") }
            "delete_note" -> t("Delete a note", "حذف ملاحظة")
            "media" -> when (s("action")) {
                "pause" -> t("Pause", "إيقاف مؤقت")
                "next" -> t("Next song", "الأغنية التالية")
                "previous" -> t("Previous song", "الأغنية السابقة")
                else -> t("Play", "تشغيل")
            }
            "play_media" -> t("Play ${on("query")}", "تشغيل ${on("query")}").trim() + c.str("app")?.let { t(" on $it", " في $it") }.orEmpty()
            "now_playing" -> t("Check what's playing", "معرفة ما يعمل الآن")
            "set_volume" -> t("Turn the ${s("stream")} volume $level", "ضبط الصوت $level")
            "set_brightness" -> t("Turn the brightness $level", "ضبط السطوع $level")
            "set_ringer" -> when (s("mode")) {
                "vibrate" -> t("Set the phone to vibrate", "ضبط الهاتف على الاهتزاز")
                "silent" -> t("Silence the phone", "كتم رنين الهاتف")
                else -> t("Turn the ringer on", "تشغيل الرنين")
            }
            "set_screen_timeout" -> Phrases.duration(c.int("seconds") ?: 0, lang).let { t("Keep the screen on for $it", "إبقاء الشاشة مضاءة $it") }
            "switch_setting" -> {
                val name = AgentTools.setting(c.str("setting"))?.let { Names.switch(it, lang) } ?: s("setting")
                if (c.bool("on") == true) t("Turn on $name", "تشغيل $name") else t("Turn off $name", "إيقاف $name")
            }
            "check_setting" -> (AgentTools.setting(c.str("setting"))?.let { Names.switch(it, lang) } ?: s("setting")).let { t("Check $it", "التحقق من $it") }
            "power_menu" -> t("Open the power menu", "فتح قائمة الطاقة")
            "find_places" -> t("Find ${s("query")} nearby", "البحث عن ${s("query")} بالقرب منك")
            "open_camera" -> t("Open the camera", "فتح الكاميرا")
            "weather" -> t("Check the weather", "معرفة الطقس") + c.str("place")?.let { t(" in $it", " في $it") }.orEmpty()
            "weather_setup" -> t("Turn on weather", "تفعيل الطقس")
            "web_search" -> t("Search the web for ${on("query")}", "البحث في الويب عن ${on("query")}")
            "open_url" -> t("Open ${s("url")}", "فتح ${s("url")}")
            "list_files" -> t("Look through your files", "البحث في ملفاتك")
            "open_file" -> t("Open ${s("path").substringAfterLast('/')}", "فتح ${s("path").substringAfterLast('/')}")
            "share" -> t("Share", "مشاركة") + (c.str("path")?.substringAfterLast('/') ?: c.str("text")?.take(40)?.let(::quote))?.let { " $it" }.orEmpty() + c.str("app")?.let { t(" with $it", " عبر $it") }.orEmpty()
            "reply_notification" -> t("Reply ${on("text")}", "الرد ${on("text")}")
            "open_notification" -> t("Open the notification", "فتح الإشعار")
            "dismiss_notification" -> t("Dismiss the notification", "إزالة الإشعار")
            "tap" -> t("Tap ${on("label")}", "الضغط على ${on("label")}")
            "long_press" -> t("Press and hold ${on("label")}", "الضغط مطولًا على ${on("label")}")
            "type_text" -> t("Type ${on("text")}", "كتابة ${on("text")}")
            "list_apps" -> t("List apps", "عرض التطبيقات")
            "app_info" -> t("Open App info for ${s("name")}", "فتح معلومات ${s("name")}")
            "uninstall_app" -> t("Uninstall ${s("name")}", "إلغاء تثبيت ${s("name")}")
            "read_clipboard" -> t("Read the clipboard", "قراءة الحافظة")
            "copy_text" -> t("Copy text", "نسخ نص")
            "calculate" -> t("Calculate", "إجراء عملية حسابية")
            else -> c.tool
        }
    }

    private fun often(c: AgentCall): String = c.str("repeat")?.let { Repeat.parse(it) }?.let { " " + Names.repeat(it, lang) }.orEmpty()

    // ---- For models -------------------------------------------------------------------------------------------------------------- //

    companion object {
        private val STAMP: DateTimeFormatter = DateTimeFormatter.ofPattern("EEE d MMM HH:mm", Locale.ENGLISH)
        private val DAY: DateTimeFormatter = DateTimeFormatter.ofPattern("EEE d MMM yyyy", Locale.ENGLISH)
        private val HM: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm", Locale.ENGLISH)
        private val SMALL = setOf("of", "the", "and", "de", "da", "do", "del", "la", "al", "in", "on", "to")
        /** Below this many degrees people reach for a jacket. */
        private const val JACKET_C = 16.0

        /** "Sat 19 Dec 15:00", as models read times. */
        fun stamp(z: ZonedDateTime): String = STAMP.format(z)
        fun date(z: ZonedDateTime): String = DAY.format(z)
    }

    private fun agoModel(z: ZonedDateTime): String {
        val m = Duration.between(z, now).toMinutes()
        return when {
            m < 1 -> "just now"
            m < 60 -> "${m}m ago"
            m < 24 * 60 -> "${m / 60}h ago"
            else -> date(z)
        }
    }
}
