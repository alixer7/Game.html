package com.aura.core.assistant.agent

import com.aura.core.assistant.device.CallKind
import com.aura.core.assistant.device.CallRef
import com.aura.core.assistant.device.DayWeather
import com.aura.core.assistant.device.EventRef
import com.aura.core.assistant.device.MessageRef
import com.aura.core.assistant.device.NoteRef
import com.aura.core.assistant.device.NotificationRef
import com.aura.core.assistant.device.ReminderRef
import com.aura.core.assistant.device.Sky
import com.aura.core.assistant.device.SongRef
import com.aura.core.assistant.device.WeatherRef
import com.aura.core.assistant.exec.ActionResult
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
import java.time.LocalDate
import java.time.ZonedDateTime
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit
import java.util.Locale
import kotlin.math.roundToInt

/** What a tool found or did: [said] to the user in their language, [output] for a model that called it. */
data class Report(val said: String, val output: String) {
    fun done(undo: UndoHandle? = null) = ActionResult.Done(Phrase("plain", "text" to said), undo, output)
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

    fun eventAdded(title: String, start: ZonedDateTime, place: String?): Report = Report(
        t("Added to your calendar: $title, ${moment(start)}${place?.let { ", $it" } ?: ""}.", "أضفت إلى تقويمك: $title، ${moment(start)}${place?.let { "، $it" } ?: ""}."),
        "Added \"$title\" on ${stamp(start)}.",
    )

    // ---- Reminders and notes ----------------------------------------------------------------------------- //

    fun reminders(items: List<ReminderRef>): Report {
        if (items.isEmpty()) return Report(t("You have no reminders.", "ليس لديك تذكيرات."), "No reminders.")
        val sorted = items.sortedBy { it.at }
        val output = sorted.joinToString("\n") { "id ${it.id} · ${stamp(it.at)} · ${it.text}" }
        val count = counted(items.size, "reminder", "reminders", "تذكير واحد", "تذكيران", "تذكيرات", "تذكيرًا")
        return Report(t("You have $count:", "لديك $count:") + "\n" + lines(sorted.map { "${moment(it.at).cap()}: ${it.text}" }), output)
    }

    /** [exact]: false when Android may deliver it late, because the user has not allowed exact alarms. */
    fun reminderSet(r: ReminderRef, exact: Boolean): Report = Report(
        t("Okay, I'll remind you ${soon(r.at)}: ${r.text}.", "حسنًا، سأذكّرك ${soon(r.at)}: ${r.text}.") +
            if (exact) "" else t(" It may come a few minutes late, because Aura isn't allowed exact alarms.", " قد يتأخر بضع دقائق لأن المنبهات الدقيقة غير مسموحة لأورا."),
        "Reminder ${r.id} set for ${stamp(r.at)}: ${r.text}." + if (exact) "" else " (Android may deliver it a few minutes late: exact alarms are off for Aura.)",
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
        if (items.isEmpty()) return Report(t("I don't see any messages from $who.", "لا أرى أي رسائل من $who."), "No messages with $who.")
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
     * The weather now, or on [days] when those are later. [asked]: the user's own words, so that
     * "do I need an umbrella?" gets a yes or no first.
     */
    fun weather(w: WeatherRef, days: ClosedRange<LocalDate>?, asked: String = ""): Report {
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
        val q = TextNormalizer.normalize(asked)
        val wet = setOf(Sky.Drizzle, Sky.Rain, Sky.Thunder, Sky.Snow)
        val inPlace = place?.let { t(" in $it", " في $it") } ?: ""
        fun range(d: DayWeather) = t("${deg(d.minC)} to ${deg(d.maxC)}", "من ${deg(d.minC)} إلى ${deg(d.maxC)}")
        if (days != null && chosen.isEmpty() && days.start > today) return Report(t("The forecast doesn't reach that far; I can see ${w.days.size} days ahead.", "التوقعات لا تصل إلى ذلك اليوم؛ أرى ${w.days.size} أيام فقط."), output)

        val said = when {
            RAIN.containsMatchIn(q) -> {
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

    // ---- Everything else ----------------------------------------------------------------------------------------------------- //

    fun nextAlarm(at: ZonedDateTime?): Report =
        if (at == null) Report(t("No alarm is set.", "لا يوجد منبه مضبوط."), "No alarm is set.")
        else Report(t("Your next alarm is ${moment(at)}.", "منبهك القادم ${moment(at)}."), "Next alarm: ${stamp(at)}.")

    /**
     * The day ahead ([missed] false) or what came in meanwhile. Null parts could not be read (no
     * permission, no weather consent) and are left out.
     */
    fun briefing(
        weather: WeatherRef?, events: List<EventRef>?, reminders: List<ReminderRef>, notifications: List<NotificationRef>?, missedCalls: List<CallRef>?, batteryPercent: Int?, missed: Boolean,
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
        if (missed && parts.isEmpty()) return Report(t("You didn't miss anything.", "لم يفتك شيء."), "Nothing missed.")
        batteryPercent?.takeIf { !missed && it <= 30 }?.let { parts += t("Your battery is at $it%, so charge before you go.", "بطاريتك $it%، فاشحنها قبل أن تخرج.") }
        return Report(parts.joinToString("\n"), output.joinToString("\n"))
    }

    // ---- What a call is about to do ------------------------------------------------------------------------------------------------ //

    /** One line on what [c] does, for its approval card and the list of a task's steps. */
    fun summary(c: AgentCall): String {
        fun s(k: String) = c.str(k).orEmpty()
        fun on(k: String) = c.str(k)?.let { quote(it.take(60)) }.orEmpty()
        val at = c.str("at") ?: c.str("start")
        val moment = at?.let { AgentTime.parse(it, now) }?.let { if (c.bool("all_day") == true) day(it.toLocalDate()) else moment(it) } ?: at.orEmpty()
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
            "add_event" -> t("Add ${on("title")} $moment", "إضافة ${on("title")} $moment")
            "add_reminder" -> t("Remind you $moment: ${s("text")}", "تذكيرك $moment: ${s("text")}")
            "list_reminders" -> t("Check reminders", "مراجعة التذكيرات")
            "cancel_reminder" -> t("Cancel a reminder", "إلغاء تذكير")
            "clock" -> t("Check the clock app", "مراجعة تطبيق الساعة")
            "briefing" -> t("Sum up your day", "تلخيص يومك")
            "add_note" -> t("Save a note: ${on("text")}", "حفظ ملاحظة: ${on("text")}")
            "find_notes" -> t("Look through your notes", "البحث في ملاحظاتك")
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
            "open_camera" -> t("Open the camera", "فتح الكاميرا")
            "weather" -> t("Check the weather", "معرفة الطقس") + c.str("place")?.let { t(" in $it", " في $it") }.orEmpty()
            "weather_setup" -> t("Turn on weather", "تفعيل الطقس")
            "web_search" -> t("Search the web for ${on("query")}", "البحث في الويب عن ${on("query")}")
            "open_url" -> t("Open ${s("url")}", "فتح ${s("url")}")
            "list_files" -> t("Look through your files", "البحث في ملفاتك")
            "open_file" -> t("Open ${s("path").substringAfterLast('/')}", "فتح ${s("path").substringAfterLast('/')}")
            "share" -> t("Open the share sheet", "فتح قائمة المشاركة")
            "list_apps" -> t("List apps", "عرض التطبيقات")
            "app_info" -> t("Open App info for ${s("name")}", "فتح معلومات ${s("name")}")
            "uninstall_app" -> t("Uninstall ${s("name")}", "إلغاء تثبيت ${s("name")}")
            "read_clipboard" -> t("Read the clipboard", "قراءة الحافظة")
            "copy_text" -> t("Copy text", "نسخ نص")
            "calculate" -> t("Calculate", "إجراء عملية حسابية")
            else -> c.tool
        }
    }

    // ---- For models -------------------------------------------------------------------------------------------------------------- //

    companion object {
        private val STAMP: DateTimeFormatter = DateTimeFormatter.ofPattern("EEE d MMM HH:mm", Locale.ENGLISH)
        private val DAY: DateTimeFormatter = DateTimeFormatter.ofPattern("EEE d MMM yyyy", Locale.ENGLISH)
        private val HM: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm", Locale.ENGLISH)
        private val RAIN = Regex("\\b(?:rain|raining|rainy|umbrella|snow|snowing)\\b|مطر|ممطر|مظله|شمسيه")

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
