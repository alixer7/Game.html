package com.aura.core.assistant.nlu

import com.aura.core.assistant.agent.AgentTime
import com.aura.core.assistant.agent.Calculator
import com.aura.core.assistant.agent.Countdown
import com.aura.core.assistant.agent.WorldTime
import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.assistant.text.TimeWords
import java.time.ZonedDateTime

/**
 * Understands the [Everyday] requests, in English and in Arabic as people speak it (standard, Gulf,
 * Egyptian, Levantine). They are tried before the older rules, which would take "stop the music" for
 * closing an app or "google X" for a search in Aura; anything not clearly one of these returns null
 * and falls through to them.
 *
 * Patterns work on [TextNormalizer]'s form: lower case, no hamzas, ه for ة, ي for ى, plain digits.
 * `\b` is only used next to Latin letters: outside Android it does not see Arabic ones.
 */
internal object EverydayRules {
    fun match(s: String): Intent? {
        for (rule in rules) rule(s)?.let { return it }
        return null
    }

    /** Sums are read from the text as typed: normalising drops the brackets. */
    fun calculation(text: String): Everyday.Calculate? = Calculator.fromWords(text)?.let { Everyday.Calculate(it) }

    private val rules: List<(String) -> Intent?> = listOf(
        ::reminders, ::clock, ::lists, ::notes, ::media, ::power, ::ringer, ::volume, ::brightness, ::screenTimeout, ::switches,
        ::briefing, ::notifications, ::reply, ::email, ::sendFile, ::tell, ::messages, ::calls, ::weather, ::countdown, ::photo, ::events, ::agenda, ::nearby, ::webSearch, ::play,
    )

    private fun re(p: String) = Regex(p)
    private fun String.orNull() = trim().trim(':', ',').trim().ifEmpty { null }
    private infix fun Regex.on(s: String): MatchResult? = find(s)
    private infix fun Regex.fits(s: String): Boolean = containsMatchIn(s)

    // ---- Reminders ----------------------------------------------------------------------------- //

    private val cancelReminderEn = re("^(?:cancel|delete|remove|clear|drop|forget)\\s+(all\\s+)?(?:(?:of\\s+)?(?:my|the|that|this)\\s+)?(?:(.+?)\\s+)?reminders?(?:\\s+(?:about|to|for|of|on|at|that)\\s+(.+))?$")
    private val cancelReminderAr = re("^(?:الغي|الغ|احذف|احذفي|امسح|امسحي|شيل|ازل|حذف|الغاء|وقف)\\s+(كل\\s+|جميع\\s+)?(?:ال)?(?:تذكير|تذكيرات|تذكيراتي|تنبيه)(?:\\s+(?:عن|حق|تبع|الخاص|بخصوص)?\\s*(.+))?$")
    private val listRemindersEn = re("^(?:what|which|show|list|read|see|check|open|view|tell me|do i have|are there|is there|any|my|see)\\b.*\\breminders?\\b|^reminders$")
    private val listRemindersAr = re("^(?:اعرض|عرض|اقرا|وريني|ورني|وش|شو|ايش|ايه|ما هي|ماهي|هل|في|فيه|عندي|افتح|كم)\\s.*(?:تذكير|تذكيرات|تذكيراتي)|^(?:ال)?تذكيرات(?:ي)?$")
    private val remindEn = re("^(?:(?:please )?remind me|(?:set|add|create|make|new)\\s+(?:me\\s+)?(?:a\\s+|new\\s+)*reminder|reminder|don't let me forget|do not let me forget|remember to)(?:\\s+for me)?(?=\\s|:|$)\\s*:?\\s*(.*)$")
    private val remindAr = re("^(?:ذكرني|ذكريني|فكرني|فكريني|ذكرنا|لا تخليني انسي|(?:اضبط|اضف|ضيف|حط|حطي|سوي|سو|اعمل|اعملي|انشي|سجل)\\s+(?:لي\\s+)?(?:تذكير|تنبيه))(?=\\s|:|$)\\s*:?\\s*(.*)$")
    private val alertAr = re("^(?:نبهني|نبهيني)\\s+(.+)$")

    private fun reminders(s: String): Intent? {
        // "delete my reminders": all of them, as said.
        (cancelReminderEn on s)?.let { m -> val about = m.groupValues[2].orNull() ?: m.groupValues[3].orNull(); return Everyday.CancelReminder(about, all = m.groupValues[1].isNotBlank() || (about == null && s.endsWith("reminders"))) }
        (cancelReminderAr on s)?.let { m -> val about = m.groupValues[2].orNull(); return Everyday.CancelReminder(about, all = m.groupValues[1].isNotBlank() || (about == null && re("تذكيرات(?:ي)?$") fits s)) }
        (remindEn on s)?.let { return Everyday.Remind(it.groupValues[1].orNull()) }
        (remindAr on s)?.let { return Everyday.Remind(it.groupValues[1].orNull()) }
        (alertAr on s)?.let { m ->
            // "نبهني الساعه ٧" is an alarm; "نبهني الساعه ٧ اطلع الزباله" is a reminder.
            val body = m.groupValues[1]
            val rest = AgentTime.split(body)?.rest
            if (rest == null || rest.isNotBlank()) return Everyday.Remind(body)
        }
        if (listRemindersEn fits s || listRemindersAr fits s) return Everyday.Reminders
        return null
    }

    // ---- The clock app -------------------------------------------------------------------------- //

    private val alarmWord = re("\\balarms?\\b|(?:^|\\s)(?:ال)?(?:منبه|منبهات|منبهي|منبهاتي)(?=\\s|$)")
    private val timerWord = re("\\btimers?\\b|(?:^|\\s)(?:ال)?(?:موقت|موقتات|تايمر|عداد)(?=\\s|$)")
    private val stopEn = re("^(?:cancel|delete|remove|turn off|switch off|stop|dismiss|disable|clear|kill|end)\\b")
    private val stopAr = re("^(?:الغي|الغ|احذف|امسح|طفي|اطفي|وقف|اوقف|سكر|اقفل|عطل|شيل|الغاء|حذف)\\s")
    private val nextAlarm = re("^(?:when(?:'s| is)|what time(?:'s| is)|what(?:'s| is)|do i have|is there|is my|have i)\\b|^(?:متي|امتي|كم|هل|وش|ايش|شو|في|عندي)\\s")
    private val showEn = re("^(?:show|list|open|see|check|view)\\b|^(?:اعرض|افتح|وريني|ورني)\\s")

    private fun clock(s: String): Intent? {
        val timers = timerWord fits s
        if (!timers && !(alarmWord fits s)) return null
        return when {
            stopEn fits s || stopAr fits s -> Everyday.Clock(timers, ClockAction.Cancel)
            showEn fits s -> Everyday.Clock(timers, ClockAction.Show)
            nextAlarm fits s -> Everyday.Clock(timers, if (timers) ClockAction.Show else ClockAction.Next)
            else -> null
        }
    }

    // ---- Lists ----------------------------------------------------------------------------------- //

    /** Lists that are not Luma's: "my contact list", "the app list". */
    private val otherLists = re("^(?:contacts?|apps?|applications?|calls?|friends?|block(?:ed)?|play|watch|waiting|wish|channel|task|process|file|phone|guest|price|notification|chat)s?$|^(?:الاتصال|جهات الاتصال|التطبيقات|التشغيل|المحظورين|الطعام|الاسعار|المكالمات)$")
    private const val THE_EN = "(?:(?:my|the|our|a|an)\\s+)?"
    private const val LIST_AR = "(?:ال|ل)?(?:قايمه|لسته|ليسته|قايمتي)"
    private val addToListEn = re("^(?:add|put|write|include|append|stick)\\s+(.+?)\\s+(?:to|on|onto|in|into)\\s+$THE_EN(?:(.+?)\\s+)?list$")
    private val addToListAr = re("^(?:اضف|ضيف|حط|سجل|اكتب|زيد|ضم)\\s+(?:لي\\s+)?(.+?)\\s+(?:(?:الي|علي|في|ب|ع)\\s*|ل)$LIST_AR(?:\\s+(.+))?$")
    /** Nothing named yet: "add to my shopping list". */
    private val startAddEn = re("^(?:add|put|write)\\s+(?:(?:something|items?|stuff|things?|some things)\\s+)?(?:to|on|onto|in|into)\\s+$THE_EN(?:(.+?)\\s+)?list$")
    private val startAddAr = re("^(?:اضف|ضيف|حط|سجل|اكتب|زيد|ضم)\\s+(?:(?:شي|شيء|حاجه|اشياء|اغراض)\\s+)?(?:(?:الي|علي|في|ب|ع)\\s*|ل)$LIST_AR(?:\\s+(.+))?$")
    private val newListEn = listOf(
        re("^(?:make|create|start|write|begin|new)\\s+(?:me\\s+)?$THE_EN(?:new\\s+)?list\\s+(?:called|named)\\s+(\\S+(?:\\s+(?!with\\b|:)\\S+)?)(?:\\s*(?:with|:)\\s*(.+))?$"),
        re("^(?:make|create|start|write|begin|new)\\s+(?:me\\s+)?$THE_EN(?:new\\s+)?(?:(\\S+(?:\\s+\\S+)?)\\s+)?list(?:\\s*:\\s*(.+)|\\s+(?:with|containing)\\s+(.+))?$"),
    )
    private val newListAr = re("^(?:سوي|سو|اعمل|انشي|اكتب|جهز|ابدا|حط)\\s+(?:لي\\s+)?(?:قايمه|لسته|ليسته)(?:\\s+(?!فيها)([^\\s:]+))?\\s*(?::|فيها)?\\s*(.*)$")
    private val showListEn = listOf(
        re("^(?:show|read|open|see|check|view|tell me|get|list|what's|what is|what do i have|what's left)\\s+(?:me\\s+)?(?:(?:on|in|of)\\s+)?(?:my|the|our)\\s+(?:(.+?)\\s+)?list$"),
        re("^(?:my\\s+)?(shopping|grocery|to-?do|packing)\\s+list$"),
        re("^what\\s+(?:do i need|do we need|should i|should we|am i supposed)\\s+to\\s+(buy|do)$|^what\\s+should\\s+(?:i|we)\\s+(buy)$"),
    )
    private val showListAr = listOf(
        re("^(?:وش|ايش|شو|ايه|شنو|ما(?:ذا)?(?:\\s+الذي)?|اعرض|اقرا|وريني|ورني|افتح|هات|اعطني)\\s+(?:لي\\s+)?(?:(?:(?:اللي|(?:ال)?موجود|يوجد|هناك|عندي|باقي)\\s+)?(?:في|علي|ع|ب)\\s*)?$LIST_AR(?:\\s+(.+))?$"),
        re("^$LIST_AR(?:\\s+(.+?))?\\s+(?:فيها|عليها)\\s+(?:ايه|شو|ايش|وش|شنو|ماذا)$"),
        re("^قايمه\\s+(التسوق|المشتريات|المقاضي|المهام|الاغراض)$|^(?:وش|ايش|شو|ايه)\\s+(?:لازم\\s+|المفروض\\s+)?(?:اشتري|نشتري|ناقصنا)$"),
    )
    private val removeFromListEn = re("^(?:remove|delete|take|cross|strike|check|tick|drop)\\s+(?:off\\s+)?(.+?)\\s+(?:off\\s+of|off|from|on)\\s+$THE_EN(?:(.+?)\\s+)?list$")
    private val removeFromListAr = re("^(?:احذف|شيل|امسح|اشطب|ازل|الغي)\\s+(?:لي\\s+)?(.+?)\\s+من\\s+$LIST_AR(?:\\s+(.+))?$")
    private val clearListEn = re("^(?:clear|delete|empty|erase|remove|reset|throw away)\\s+$THE_EN(?:(.+?)\\s+)?list$")
    private val clearListAr = re("^(?:احذف|امسح|فضي|نظف|الغي|شيل)\\s+$LIST_AR(?:\\s+(.+))?$")

    private fun lists(s: String): Intent? {
        if (!(re("\\blist$|\\blist\\b.*(?::|\\bwith\\b|\\bcalled\\b|\\bnamed\\b)|(?:قايمه|قايمتي|لسته|ليسته)|\\b(?:buy|do)$|(?:اشتري|نشتري|ناقصنا)$") fits s)) return null
        fun ok(name: String?) = name == null || !(otherLists fits name)
        (startAddEn on s ?: (startAddAr on s))?.let { m -> val name = m.groupValues[1].orNull(); if (ok(name)) return Everyday.AddToList(null, name) }
        (addToListEn on s ?: (addToListAr on s))?.let { m -> val name = m.groupValues[2].orNull(); if (ok(name)) return Everyday.AddToList(m.groupValues[1].orNull(), name) }
        (removeFromListEn on s ?: (removeFromListAr on s))?.let { m -> val name = m.groupValues[2].orNull(); if (ok(name)) m.groupValues[1].orNull()?.let { return Everyday.RemoveFromList(it, name) } }
        (clearListEn on s ?: (clearListAr on s))?.let { m -> val name = m.groupValues[1].orNull(); if (ok(name)) return Everyday.ClearList(name) }
        for (r in newListEn) (r on s)?.let { m -> val name = m.groupValues[1].orNull(); if (ok(name)) return Everyday.AddToList(m.groupValues.drop(2).firstNotNullOfOrNull { it.orNull() }, name ?: "shopping") }
        (newListAr on s)?.let { m -> val name = m.groupValues[1].orNull(); if (ok(name)) return Everyday.AddToList(m.groupValues[2].orNull(), name ?: "التسوق") }
        for (r in showListEn + showListAr) (r on s)?.let { m ->
            val name = m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }
            if (ok(name)) return Everyday.ShowList(name ?: if (re("(?:اشتري|ناقصنا)$") fits s) "التسوق" else null)
        }
        return null
    }

    // ---- Notes ----------------------------------------------------------------------------------- //

    private val addNoteEn = re("^(?:(?:take|make|write|add|save|create|jot)\\s+(?:me\\s+)?(?:down\\s+)?(?:a\\s+)?(?:new\\s+|quick\\s+)*notes?|new note)(?:\\s+(?:that|saying|about|of|to|for me|to self))?\\s*:?\\s*(.*)$")
    private val noteThatEn = re("^note(?:\\s+(?:that|down|this|this down|to self))?\\s*:?\\s+(.+)$|^note:\\s*(.+)$")
    private val writeDownEn = re("^(?:write|jot|put|note)\\s+(?:this\\s+|that\\s+|it\\s+)?down\\s*:?\\s*(?:that\\s+)?(.+)$|^(?:please )?remember\\s+(?:that\\s+)(.+)$|^(?:save|keep|put)\\s+(?:this|that)?\\s*(?:in|to)\\s+(?:my\\s+)?notes\\s*:?\\s*(.+)$")
    private val addNoteAr = re("^(?:(?:اكتب|اكتبي|سجل|سجلي|دون|احفظ|احفظي|اضف|ضيف|خذ|خذي|حط|حطي|سوي|سو|انشي|اعمل|اعملي)\\s+(?:لي\\s+|عندك\\s+)?)?(?:ال)?ملاحظه(?:\\s+(?:جديده|سريعه))?\\s*(?:(?:ان|انه|اني|بان|عن|تقول)(?=\\s))?\\s*:?\\s*(.*)$")
    private val writeDownAr = re("^(?:دون|دوني|سجل عندك|سجلي عندك|اكتب عندك|اكتبي عندك|تذكر ان|تذكري ان|تذكر اني|تذكري اني)\\s*:?\\s*(?:ان\\s+|اني\\s+)?(.+)$")
    private val deleteNoteEn = re("^(?:delete|remove|erase)\\s+(?:my\\s+|the\\s+|that\\s+|this\\s+)?(?:(.+?)\\s+)?note(?:\\s+(?:about|on|for|that says|with)\\s+(.+))?$")
    private val deleteNoteAr = re("^(?:احذف|احذفي|امسح|امسحي|شيل)\\s+(?:ال)?ملاحظه(?:\\s+(?:عن|حق|تبع|اللي عن)?\\s*(.+))?$")
    private val findNotesEn = listOf(
        re("^(?:show|list|read|see|check|view|open|what's in|what is in|what are|get|tell me)\\s+(?:me\\s+)?(?:all\\s+)?(?:of\\s+)?my\\s+notes(?:\\s+(?:about|on|for|with|from)\\s+(.+))?$"),
        re("^(?:find|search|look for|look up|show|read|get|open)\\s+(?:me\\s+)?(?:my\\s+|the\\s+|a\\s+)?notes?\\s+(?:about|on|for|with|called|named|that says)\\s+(.+)$"),
        re("^(?:search|look in|look through|check)\\s+(?:in\\s+)?(?:my\\s+)?notes\\s+(?:for|about)\\s+(.+)$"),
        re("^what did i (?:note|write|jot|save)(?:\\s+down)?(?:\\s+(?:about|on|for)\\s+(.+))?$"),
        re("^my notes(?:\\s+(?:about|on|for)\\s+(.+))?$"),
    )
    private val findNotesAr = listOf(
        re("^(?:(?:اعرض|اقرا|وريني|ورني|هات|شو|وش|ايش|ايه|ما هي|ماهي|كل|افتح)\\s+(?:لي\\s+)?)?ملاحظاتي(?:\\s+(?:عن|حول|بخصوص)\\s+(.+))?$"),
        re("^(?:ابحث|دور|فتش|شوف)\\s+(?:لي\\s+)?(?:في|ب)\\s*(?:ملاحظاتي|الملاحظات)\\s+(?:عن|علي)\\s+(.+)$"),
        re("^(?:وش|شو|ايش|ايه|ماذا)\\s+(?:اللي\\s+)?(?:كتبت|سجلت|دونت)(?:\\s+(?:عن|حول)\\s+(.+))?$"),
    )

    private fun notes(s: String): Intent? {
        // A voice note is a recording, not one of Luma's notes.
        if (re("\\bvoice notes?\\b|ملاحظ(?:ه|ات) صوتيه") fits s) return null
        for (r in findNotesEn + findNotesAr) (r on s)?.let { return Everyday.FindNotes(it.groupValues.getOrNull(1)?.orNull()) }
        (deleteNoteEn on s)?.let { m -> return Everyday.DeleteNote(m.groupValues[1].orNull() ?: m.groupValues[2].orNull()) }
        (deleteNoteAr on s)?.let { return Everyday.DeleteNote(it.groupValues[1].orNull()) }
        (addNoteEn on s)?.let { return Everyday.AddNote(it.groupValues[1].orNull()) }
        (writeDownEn on s)?.let { m -> return Everyday.AddNote(m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }) }
        (noteThatEn on s)?.let { m -> return Everyday.AddNote(m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }) }
        (writeDownAr on s)?.let { return Everyday.AddNote(it.groupValues[1].orNull()) }
        (addNoteAr on s)?.let { m ->
            // "ملاحظه" alone opens the quick note, as "note" does.
            if (s != "ملاحظه" && s != "الملاحظه") return Everyday.AddNote(m.groupValues[1].orNull())
        }
        return null
    }

    // ---- The phone itself ------------------------------------------------------------------------------ //

    private val powerMenu = re(
        "^(?:restart|reboot|power off|power down|shut ?down|shut off|turn off|switch off)\\s+(?:my\\s+|the\\s+|this\\s+)?(?:phone|device|mobile|cell ?phone)$|^(?:restart|reboot|shut ?down|power off)$|^(?:open|show)\\s+(?:the\\s+)?power\\s+menu$" +
            "|^(?:اعد تشغيل|اعاده تشغيل|ريستارت|رستارت|اطفي|طفي|اغلق|ايقاف تشغيل)\\s+(?:لي\\s+)?(?:ال)?(?:جوال|هاتف|موبايل|تلفون|تليفون|جهاز)(?:ي)?$|^(?:رستر|ريستر)\\s+(?:ال)?(?:جوال|موبايل)$",
    )

    private fun power(s: String): Intent? = if (powerMenu fits s) Everyday.PowerMenu else null

    // ---- What is playing ----------------------------------------------------------------------------- //

    private const val PLAYING_EN = "(?:music|song|songs|track|tune|video|playback|media|podcast|audio|episode|playing|radio)"
    private const val PLAYING_AR = "(?:ال)?(?:موسيقي|اغنيه|اغاني|تشغيل|فيديو|مقطع|بودكاست|سوره|قران|صوتيات|شيله|انشوده)"
    private val pauseMedia = re(
        "^pause(?:\\s+(?:the\\s+|this\\s+|my\\s+)?(?:$PLAYING_EN|it|this|spotify|youtube))?$|^(?:stop|halt)\\s+(?:playing\\s+)?(?:the\\s+|this\\s+|my\\s+)?$PLAYING_EN$|^stop playing(?:\\s+.+)?$" +
            "|^(?:وقف|وقفي|اوقف|ايقاف|سكت|سكر|طفي|اطفي|بوز|اسكت)\\s+(?:لي\\s+)?$PLAYING_AR(?:\\s+موقتا)?$",
    )
    private val resumeMedia = re(
        "^(?:resume|continue|unpause|keep)(?:\\s+(?:the\\s+|my\\s+)?(?:$PLAYING_EN|it))?$|^play$|^(?:press |hit )play$" +
            "|^(?:كمل|كملي|استانف|تابع|رجع|رجعي)\\s+(?:لي\\s+)?$PLAYING_AR$",
    )
    private val playAnything = re("^(?:play|put on|start)\\s+(?:me\\s+)?(?:some\\s+|the\\s+|my\\s+|any\\s+)?(?:music|songs?|tunes|something)$|^(?:شغل|شغلي|حط|سمعني|شغللي)\\s+(?:لي\\s+)?(?:اي\\s+)?(?:ال)?(?:موسيقي|اغاني|اغنيه)$")
    private val nextMedia = re(
        "^(?:(?:play|skip to|go to)\\s+)?(?:the\\s+)?next(?:\\s+(?:song|track|one|tune|episode))?$|^skip(?:\\s+(?:this|the|it|ahead))?(?:\\s+(?:song|track|one|tune))?$|^(?:change|switch)\\s+the\\s+(?:song|track)$" +
            "|^(?:(?:شغل|حط|روح|انتقل)\\s+(?:علي\\s+|الي\\s+|ل)?)?(?:(?:ال)?(?:اغنيه|مقطع|تراك|سوره)\\s+)?(?:التاليه|التالي|الجايه|اللي بعدها|اللي بعده|اللي بعد|بعدها)$|^(?:غير|بدل|تخطي|تخط|عدي|طوف)\\s+(?:هال|هذي ال|ال)?(?:اغنيه|مقطع|سوره)(?:\\s+هذي)?$",
    )
    private val previousMedia = re(
        "^(?:(?:play|go back to|back to)\\s+)?(?:the\\s+)?(?:previous|last)\\s+(?:song|track|one|tune|episode)$|^previous$|^go back (?:a|one) (?:song|track)$" +
            "|^(?:(?:شغل|حط|رجع|ارجع|روح)\\s+(?:علي\\s+|الي\\s+|ل)?)?(?:(?:ال)?(?:اغنيه|مقطع|تراك|سوره)\\s+)?(?:السابقه|السابق|اللي قبلها|اللي قبله|اللي قبل|قبلها)$",
    )
    private val nowPlaying = re(
        "^(?:what(?:'s| is|s)|which|who(?:'s| is))\\s+(?:song\\s+(?:is\\s+)?)?(?:currently\\s+)?(?:playing|this song|that song|the song|the name of (?:this|the|that) song|singing)(?:\\s+(?:called|playing))?$|^(?:what|which) song is (?:this|that|it|playing|on)$|^name (?:this|that) song$" +
            "|^(?:وش|ايش|شو|ايه|ما|شنو|ما هي|ماهي)\\s+(?:هي\\s+|اسم\\s+)?(?:هال|هذي ال|هذه ال|ال)?(?:اغنيه|شغال|اللي شغال|اللي شغاله|مقطع)(?:\\s+(?:هذي|هذه|دي|هاي|شغاله|اللي شغاله|الحين))?$",
    )

    private fun media(s: String): Intent? = when {
        pauseMedia fits s -> Everyday.Media(MediaCommand.Pause)
        nextMedia fits s -> Everyday.Media(MediaCommand.Next)
        previousMedia fits s -> Everyday.Media(MediaCommand.Previous)
        resumeMedia fits s -> Everyday.Media(MediaCommand.Play)
        nowPlaying fits s -> Everyday.NowPlaying
        playAnything fits s -> Everyday.Play(null)
        else -> null
    }

    private val playEn = re("^(?:play|put on|listen to|let me hear|i want to hear|i wanna hear)\\s+(?:me\\s+)?(?:some\\s+|the song\\s+|a song by\\s+|songs by\\s+|music by\\s+)?(.+)$")
    private val playAr = re("^(?:سمعني|سمعيني|اسمعني|اسمع|حط|حطي|شغل|شغلي|شغللي|شغليلي)\\s+(?:لي\\s+)?(?:(?:ال)?(?:اغنيه|اغاني|موسيقي|شيله|انشوده|اناشيد|البوم)\\s+)(.+)$|^(?:سمعني|سمعيني|اسمعني)\\s+(?:لي\\s+)?(.+)$|^(?:شغل|شغلي|حط|حطي)\\s+(?:لي\\s+)?((?:سوره|بودكاست|القران|قران)(?:\\s+.+)?)$")

    /** Last of all, so that "play the next song" and "put on silent" are already taken. */
    private fun play(s: String): Intent? {
        (playEn on s)?.let { return Everyday.Play(it.groupValues[1].orNull()) }
        (playAr on s)?.let { m -> return Everyday.Play(m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }) }
        return null
    }

    // ---- Sound and screen ------------------------------------------------------------------------------ //

    private val percentWords = re("(\\d{1,3})\\s*(?:%|percent|per cent|بالميه|بالمييه|في الميه|في المييه|بالمئه)?")

    /** The level named in [s]: "50%", "half", "max", "للاخر"; null when there is none. */
    private fun level(s: String): Int? = when {
        re("\\b(?:max|maximum|full|highest|all the way up)\\b|للاخر|لاخر شي|الاقصي|اقصي|اعلي شي|فل(?=\\s|$)") fits s -> 100
        re("\\b(?:min|minimum|lowest|all the way down)\\b|لادني|ادني|اقل شي|الاقل") fits s -> 0
        re("\\b(?:half|halfway)\\b|(?:^|\\s)(?:نص|النص|نصف|النصف)(?=\\s|$)") fits s -> 50
        else -> (percentWords on s)?.groupValues?.get(1)?.toInt()?.takeIf { it in 0..100 }
            ?: s.split(' ').let { w -> w.indices.firstNotNullOfOrNull { i -> if (Numbers.token(w[i]) != null && w[i] !in setOf("a", "an", "one")) Numbers.parse(w, i)?.first?.toInt() else null } }?.takeIf { it in 0..100 }
    }

    private val up = re("\\b(?:up|raise|increase|louder|higher|boost|crank|brighten|brighter|more)\\b|(?:^|\\s)(?:ارفع|ارفعي|علي|عالي|اعلي|زود|زودي|زيد|زيدي|كبر|زياده)(?=\\s|$)")
    private val down = re("\\b(?:down|lower|decrease|reduce|quieter|softer|dim|dimmer|darken|darker|less)\\b|(?:^|\\s)(?:اخفض|خفض|خفضي|وطي|واطي|نزل|نزلي|قصر|قصري|خفف|خففي|قلل|قللي|اوطي|اغمق|غمق)(?=\\s|$)")
    private const val STEP = 15

    /** The change asked for: an exact level, or a step up or down ("by 20", or [STEP] when unsaid). */
    private fun change(s: String, step: Int = STEP): Pair<Int?, Int?>? {
        val value = level(s)
        val by = re("\\bby\\s+\\d|(?:^|\\s)ب(?:مقدار\\s+|نسبه\\s+)?\\s*\\d").containsMatchIn(s)
        val sign = if (down fits s) -1 else if (up fits s) 1 else 0
        return when {
            value != null && !(by && sign != 0) -> value to null
            sign != 0 -> null to sign * (value ?: step)
            else -> null
        }
    }

    private val volumeEn = re("\\bvolume\\b|^(?:louder|quieter|softer|mute|unmute)(?:\\s+(?:it|the (?:music|sound|video|media)|music|sound|media))?$|^(?:turn|crank|make)\\s+(?:it|this|that|the\\s+(?:music|sound|song|audio))\\s+(?:up|down|louder|quieter|softer)\\b|^(?:turn|crank)\\s+(?:up|down)\\s+(?:the\\s+)?(?:music|sound|song|audio)$")
    private val volumeAr = re("^(?:خل|خلي|حط|حطي|اضبط|ضبط|ارفع|ارفعي|علي|عالي|زود|زودي|زيد|كبر|اخفض|خفض|خفضي|وطي|واطي|نزل|نزلي|قصر|قصري|خفف|خففي|قلل|اكتم|كتم|اكتمي|الغي كتم)\\s+(?:لي\\s+)?(?:مستوي\\s+|درجه\\s+)?(?:ال)?صوت(?=\\s|$)|^(?:ال)?صوت\\s+(?:علي\\s+)?(?:\\d+|فل|نص|عالي|واطي|اعلي|اوطي)|^(?:مستوي الصوت)\\s+(?:علي\\s+)?\\d+")

    private fun volume(s: String): Intent? {
        if (!(volumeEn fits s) && !(volumeAr fits s)) return null
        val stream = when {
            re("\\balarms?\\b|(?:^|\\s)(?:ال)?منبه") fits s -> VolumeStream.Alarm
            re("\\bnotifications?\\b|الاشعارات|اشعارات|التنبيهات") fits s -> VolumeStream.Notification
            re("\\b(?:ring|ringer|ringtone|ringing|call|calls)\\b|الرنين|رنين|النغمه|الجرس|المكالمات") fits s -> VolumeStream.Ring
            else -> VolumeStream.Media
        }
        if (re("^unmute\\b|الغي كتم") fits s) return Everyday.Volume(stream, percent = 40)
        if (re("\\bmute\\b|(?:^|\\s)(?:اكتم|كتم|اكتمي)(?=\\s|$)") fits s) return Everyday.Volume(stream, percent = 0)
        val (percent, by) = change(s) ?: return null
        return Everyday.Volume(stream, percent, by)
    }

    private val silentWord = re("\\b(?:silent|silence|silenced)\\b|(?:^|\\s)(?:ال)?(?:صامت|سايلنت)(?=\\s|$)")
    private val vibrateWord = re("\\b(?:vibrate|vibration|vibrating)\\b|(?:^|\\s)(?:ال)?(?:هزاز|اهتزاز|رجاج)(?=\\s|$)")
    private val ringerWord = re("\\b(?:ringer|ring mode|ringing)\\b|\\b(?:mute|unmute)\\s+(?:my\\s+|the\\s+)?(?:phone|mobile|calls)\\b|(?:^|\\s)(?:ال)?رنين(?=\\s|$)")
    private val offWord = re("\\b(?:off|disable|deactivate|stop|cancel|unsilence|unmute|out of)\\b|(?:^|\\s)(?:طفي|اطفي|الغي|شيل|وقف|اوقف|عطل|سكر|طلع|بدون)(?=\\s|$)")
    private val ringerVerb = re("^(?:put|set|switch|turn|change|make|go|keep|enable|disable|activate|deactivate|my phone|phone|silence|mute|unmute|stop|cancel|take)\\b|^(?:حط|حطي|خل|خلي|خله|خليه|شغل|شغلي|طفي|اطفي|فعل|عطل|حول|غير|الغي|شيل|وقف|اوقف|رجع|رجعي|ابغي|سوي|سو|ضع)\\s")

    private fun ringer(s: String): Intent? {
        val silent = silentWord fits s
        val vibrate = vibrateWord fits s
        val ringer = ringerWord fits s
        if (!silent && !vibrate && !ringer) return null
        // "vibrate", "silent mode", "الوضع الصامت" or a verb about it; not "a silent film".
        val bare = re("^(?:silent|vibrate|vibration|silence)(?:\\s+mode)?$|^(?:ال)?(?:وضع\\s+)?(?:ال)?(?:صامت|هزاز|اهتزاز)$|^(?:ringer|ring)\\s+(?:on|off|mode)$|^(?:الجوال|الهاتف|التلفون|الموبايل)\\s+(?:علي\\s+)?(?:ال)?(?:صامت|هزاز)$") fits s
        if (!bare && !(ringerVerb fits s)) return null
        if (volumeEn fits s && !silent && !vibrate && level(s) != null) return null
        val off = offWord fits s
        return Everyday.Ringer(
            when {
                vibrate -> if (off) RingerMode.Normal else RingerMode.Vibrate
                silent -> if (off) RingerMode.Normal else RingerMode.Silent
                re("^mute\\b") fits s || (off && !(re("^unmute\\b") fits s)) -> RingerMode.Silent
                else -> RingerMode.Normal
            },
        )
    }

    private val brightnessWord = re("\\bbright(?:ness|er|en)?\\b|^dim\\b|\\bdimmer\\b|\\b(?:screen|display)\\s+(?:darker|dimmer|lighter)\\b|(?:^|\\s)(?:ال)?(?:سطوع|اضاءه|اضاه)(?=\\s|$)|^(?:خل|خلي|سوي)\\s+الشاشه\\s+(?:اغمق|افتح|اوضح)(?=\\s|$)")

    private fun brightness(s: String): Intent? {
        if (!(brightnessWord fits s) || re("\\b(?:keyboard|auto|adaptive)\\b|تلقاي") fits s) return null
        val brighterAr = re("الشاشه\\s+(?:افتح|اوضح)(?=\\s|$)") fits s
        val (percent, by) = change(s, 20) ?: if (brighterAr) null to 20 else return null
        return Everyday.Brightness(percent, by)
    }

    private val timeoutEn = re("\\b(?:screen|display)\\s+time ?out\\b|\\b(?:keep|make|let|have)\\s+(?:the\\s+|my\\s+)?(?:screen|display)\\s+(?:stay\\s+|stays\\s+)?(?:on|awake)\\s+(?:for|longer)\\b|\\b(?:screen|display)\\b.*\\b(?:turn|turns|go|goes|switch|switches)\\s+(?:itself\\s+)?off\\s+(?:after|in)\\b|\\b(?:screen|display)\\b.*\\bsleeps?\\s+after\\b")
    private val timeoutAr = re("(?:مهله|مده|وقت|زمن)\\s+(?:اضاءه\\s+|اقفال\\s+|قفل\\s+|اطفاء\\s+|انطفاء\\s+)?الشاشه|(?:^|\\s)(?:ال)?شاشه\\s+(?:ما\\s+)?(?:تطفي|تنطفي|تقفل|تنام|تطفا|شغاله|مفتوحه|تفضل|تظل|تضل|تبقي)(?=\\s|$)")

    private fun screenTimeout(s: String): Intent? =
        if (timeoutEn fits s || timeoutAr fits s) TimeWords.duration(s)?.let { Everyday.ScreenTimeout(it) } else null

    private val switchNames: List<Pair<Regex, DeviceSwitch>> = listOf(
        re("^(?:wi-?fi|wireless)$|^(?:ال)?واي ?فاي$") to DeviceSwitch.Wifi,
        re("^bluetooth$|^(?:ال)?بلوتوث$") to DeviceSwitch.Bluetooth,
        re("^(?:mobile|cellular|cell) data$|^data$|^4g$|^5g$|^(?:بيانات (?:الجوال|الهاتف|الشبكه)|البيانات(?: الخلويه)?|الداتا|داتا|نت الجوال)$") to DeviceSwitch.MobileData,
        re("^(?:airplane|aeroplane|flight|plane)(?: mode)?$|^(?:وضع )?(?:ال)?(?:طيران|طياره)$") to DeviceSwitch.AirplaneMode,
        re("^(?:location|location services|gps)$|^(?:ال)?(?:موقع|جي بي اس|تحديد الموقع|خدمات الموقع)$") to DeviceSwitch.Location,
        re("^(?:auto|automatic|screen)[- ]?(?:rotate|rotation)$|^rotation$|^(?:ال)?(?:تدوير|دوران)(?: (?:التلقاي|الشاشه|التلقاي للشاشه))?$|^(?:تدوير|دوران) الشاشه$") to DeviceSwitch.AutoRotate,
        re("^(?:battery saver|power saving|power saver|low power)$|^(?:ال)?(?:توفير|موفر) (?:الطاقه|البطاريه|الشحن)$") to DeviceSwitch.BatterySaver,
        re("^(?:mobile |wi-?fi )?(?:hotspot|hot spot)$|^(?:ال)?(?:هوتسبوت|هوت سبوت)$|^نقطه (?:ال)?اتصال$") to DeviceSwitch.Hotspot,
        re("^nfc$") to DeviceSwitch.Nfc,
    )
    private val switchEn = re("^(?:turn|switch)\\s+(on|off)\\s+(?:the\\s+|my\\s+)?(.+?)$|^(?:turn|switch)\\s+(?:the\\s+|my\\s+)?(.+?)\\s+(on|off)$|^(enable|disable|activate|deactivate|disconnect|connect)\\s+(?:the\\s+|my\\s+)?(.+?)$|^(.+?)\\s+(on|off)$")
    private val switchAr = re("^(شغل|شغلي|فعل|فعلي|تشغيل|تفعيل|ولع|طفي|اطفي|اطفيلي|اقفل|اغلق|سكر|سكري|عطل|وقف|اوقف|افصل|ايقاف|الغي)\\s+(?:لي\\s+)?(.+)$")

    private val switchState = re(
        "^(?:is|are)\\s+(?:the\\s+|my\\s+)?(.+?)\\s+(?:turned\\s+|switched\\s+|still\\s+)?(?:on|off|enabled|disabled|active|activated|connected|running|working)$|^(?:check\\s+(?:if|whether)|do i have|did i (?:turn|leave|switch))\\s+(?:the\\s+|my\\s+)?(.+?)\\s+(?:is\\s+)?(?:on|off)$" +
            "|^(?:هل\\s+)?(.+?)\\s+(?:شغال|شغاله|مفعل|مفعله|مفتوح|مفتوحه|مشغل|مشغله|طافي|مطفي|مقفل|متصل|مغلق)$",
    )

    private fun switches(s: String): Intent? {
        (switchState on s)?.let { m ->
            m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }?.let { n -> switchNames.firstOrNull { it.first fits n }?.let { return Everyday.SwitchState(it.second) } }
        }
        var name: String? = null
        var on = false
        (switchEn on s)?.groupValues?.let { g ->
            name = listOf(g[2], g[3], g[6], g[7]).firstOrNull { it.isNotEmpty() }
            on = listOf(g[1], g[4], g[5], g[8]).firstOrNull { it.isNotEmpty() } in setOf("on", "enable", "activate", "connect")
        } ?: (switchAr on s)?.groupValues?.let { g ->
            name = g[2]
            on = g[1] in setOf("شغل", "شغلي", "فعل", "فعلي", "تشغيل", "تفعيل", "ولع")
        }
        val n = name?.trim() ?: return null
        return switchNames.firstOrNull { it.first fits n }?.let { Everyday.Switch(it.second, on) }
    }

    // ---- The day ahead --------------------------------------------------------------------------------- //

    private val briefing = re(
        "^(?:brief me|catch me up|(?:give me |read |start |what's |what is )?(?:my |a |the |today's )?(?:(?:daily|morning|evening) )?(?:brief|briefing|rundown|recap|summary)(?: (?:of|for) (?:my day|today|the day))?|(?:what's|what is|how's|how is|how does|how do) my day(?: (?:like|look|looking|look like|looking like))?|what does my day look like|summari[sz]e my day)(?: today)?$" +
            "|^(?:(?:اعطني|عطني|هات|ابي|جهز|قل لي|قولي)\\s+)?(?:لي\\s+)?(?:ال)?(?:ملخص|موجز|تلخيص)(?:\\s+(?:اليوم|يومي|اليومي|الصباح|يومنا))?$|^لخص(?:ي)?\\s+(?:لي\\s+)?(?:اليوم|يومي)$|^كيف\\s+(?:يومي|جدولي اليوم)$",
    )
    private val missed = re("^what(?:'d| did| have) i miss(?:ed)?$|^did i miss anything$|^(?:وش|ايش|شو|ايه|ماذا)\\s+(?:اللي\\s+)?فاتني$|^فاتني\\s+(?:شي|شيء|حاجه)$")

    private fun briefing(s: String): Intent? = if (missed fits s) Everyday.Briefing(missed = true) else if (briefing fits s) Everyday.Briefing() else null

    // ---- Notifications, messages and calls ------------------------------------------------------------------- //

    private val clearNotificationsEn = re("^(?:clear|dismiss|delete|remove|close|swipe away|get rid of)\\s+(?:all\\s+)?(?:of\\s+)?(?:my\\s+|the\\s+)?(?:(?!all\\b)(.+?)\\s+)?notifications?(?:\\s+(?:from|of|by)\\s+(.+))?$")
    private val clearNotificationsAr = re("^(?:امسح|امسحي|احذف|احذفي|نظف|شيل|ازل|سكر)\\s+(?:لي\\s+)?(?:كل\\s+|جميع\\s+)?(?:ال)?(?:اشعارات|اشعار|تنبيهات)(?:\\s+(?:من\\s+|حق\\s+|حقت\\s+|تبع\\s+)?(.+))?$")
    private val readNotificationsEn = re("^(?:read|what are|what're|what's in|tell me|check|any|do i have(?: any)?|have i got(?: any)?|are there(?: any)?|got any|list)\\s+(?:me\\s+)?(?:my\\s+|the\\s+)?(?:new\\s+|unread\\s+|latest\\s+|recent\\s+|pending\\s+)*(?:(\\S+)\\s+)?notifications?(?:\\s+(?:from|on|in)\\s+(.+))?$")
    private val readNotificationsAr = re("^(?:اقرا|اقري|وش|ايش|شو|ايه|ما هي|ماهي|في|فيه|عندي|هل عندي|هل لدي|هل هناك|وصلني|جاني|عطني|كم)\\s+(?:لي\\s+|اي\\s+)?(?:ال)?(?:اشعارات|اشعار|تنبيهات)(?:ي)?(?:\\s+(?:جديده|الجديده|جديد))?(?:\\s+(?:من|في|علي)\\s+(.+))?$|^(?:وش|ايش|شو)\\s+وصلني$")

    private fun notifications(s: String): Intent? {
        fun app(vararg v: String) = v.firstNotNullOfOrNull { it.orNull() }?.removePrefix("the ")?.takeIf { it !in setOf("all", "new", "unread", "كلها", "كله", "جديده", "الجديده") }
        (clearNotificationsEn on s)?.let { return Everyday.ClearNotifications(app(it.groupValues[1], it.groupValues[2])) }
        (clearNotificationsAr on s)?.let { return Everyday.ClearNotifications(app(it.groupValues[1])) }
        (readNotificationsEn on s)?.let { return Everyday.Notifications(app(it.groupValues[1], it.groupValues[2])) }
        (readNotificationsAr on s)?.let { return Everyday.Notifications(app(it.groupValues[1])) }
        return null
    }

    private val replyEn = listOf(
        re("^(?:reply|respond|answer|write back)\\s+(?:to\\s+)?(?!that\\b|saying\\b|with\\b)(.+?)(?:'s\\s+(?:message|text|chat))?\\s+(?:that|saying|with|and say|and tell (?:him|her|them)|and tell (?:him|her|them) that|:)\\s+(.+)$"),
        re("^(?:reply|respond|write back)\\s+to\\s+(\\S+?):?\\s+(.+)$"),
        re("^(?:reply|respond|write back)\\s+to\\s+(\\S+)$"),
    )
    private val replyLast = re("^(?:reply|respond)\\s+(?:that|saying|with|:)\\s+(.+)$|^(?:رد|ردي)\\s+(?:عليه|عليها|عليهم)\\s+(?:(?:بانه|باني|بان|انه|اني|ان|وقل|وقول)\\s+)?(.+)$|^(?:رد|ردي)\\s+(?:(?:بانه|باني|بان|انه|اني|ان|وقل|وقول)\\s+|ب(?=\\S))(.+)$")
    private const val SAY_AR = "(?:(?:وقل(?:ي)?\\s+(?:له|لها|لهم)|قل(?:ي)?\\s+(?:له|لها|لهم)|وقول(?:ي)?\\s+(?:له|لها|لهم)|وقوله|وقولها|وقوليله|وقوليلها|بانها|بانه|باني|بان|انها|انه|انو|اني|ان)(?=\\s)|:)"
    /** "reply sounds good", "رد ساره تمام": the planner knows whether a name comes first. */
    private val replyWords = re("^(?:reply|respond|رد|ردي)(?:\\s+(?!(?:to|علي|ع)\\s)(.+))?$")
    private val replyAr = re("^(?:رد|ردي)\\s+(?:علي|ع)\\s+(?:رساله\\s+|الرساله من\\s+)?(\\S+)(?:\\s+$SAY_AR)?(?:\\s+(.+))?$")

    private fun reply(s: String): Intent? {
        (replyLast on s)?.let { m -> return Everyday.Reply(null, m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }) }
        for (r in replyEn) (r on s)?.let { return Everyday.Reply(it.groupValues[1].orNull(), it.groupValues.getOrNull(2)?.orNull()) }
        (replyAr on s)?.let { m -> return Everyday.Reply(m.groupValues[1].orNull(), m.groupValues[2].orNull()) }
        (replyWords on s)?.let { return Everyday.Reply(null, it.groupValues[1].orNull()) }
        return null
    }

    // ---- Email and sending files ----------------------------------------------------------------------- //

    private val emailEn = listOf(
        re("^(?:send|write|compose|draft|start)\\s+(?:me\\s+)?(?:an?\\s+)?(?:new\\s+)?e-?mail(?:\\s+to\\s+(.+?))?(?:\\s+(?:about|regarding|re|on|with the subject)\\s+(.+?))?(?:\\s+(?:saying|that says|to say|and say|:)\\s+(.+))?$"),
        re("^e-?mail\\s+(?:to\\s+)?(.+?)(?:\\s+(?:about|regarding|re|with the subject)\\s+(.+?))?(?:\\s+(?:saying|that says|to say|and say|and tell (?:him|her|them)|that|:)\\s+(.+))?$"),
    )
    private val emailAr = re("^(?:ارسل|ارسلي|ابعث|ابعت|اكتب|اكتبي|حضر|جهز|طرش)\\s+(?:لي\\s+)?(?:ال)?(?:ايميل|بريد(?:\\s+الكتروني)?)(?:\\s+(?:الي\\s+|ل)(\\S+(?:\\s+(?!عن|بخصوص|حول|بشان|يقول|تقول|اقول|ان|انه|اني)\\S+)?))?(?:\\s+(?:عن|بخصوص|حول|بشان)\\s+(.+?))?(?:\\s+(?:(?:و)?(?:اقول|يقول|تقول|قل|قول)(?:\\s+(?:له|لها|لهم|فيه))?|$SAY_AR)\\s*(.+))?$")

    private fun email(s: String): Intent? {
        val m = emailEn.firstNotNullOfOrNull { it on s } ?: (emailAr on s) ?: return null
        return Everyday.Email(m.groupValues[1].orNull(), m.groupValues[2].orNull(), m.groupValues[3].orNull())
    }

    private const val FILE_EN = "(photo|picture|pic|image|screenshot|screen shot|selfie|video|clip|file|document|doc|pdf|download|recording|voice note)"
    private val sendFileEn = re("^(?:send|share|forward|text|whatsapp)\\s+(?:me\\s+)?(?:my\\s+|the\\s+)?(?:(?:very\\s+)?(?:last|latest|newest|most recent)\\s+$FILE_EN(?:\\s+(?:that\\s+)?i\\s+(?:just\\s+)?(?:took|made|downloaded|recorded|got))?|$FILE_EN\\s+(?:that\\s+)?i\\s+just\\s+(?:took|made|downloaded|recorded|got))(?:\\s+(?:to|with)\\s+(.+?))?(?:\\s+(?:on|via|through|using|in|over|by)\\s+(.+?))?$")
    private val sendFileAr = re("^(?:ارسل|ارسلي|ابعث|ابعت|شارك|شاركي|طرش)\\s+(?:لي\\s+)?(?:اخر|احدث)\\s+(صوره|سكرين ?شوت|لقطه شاشه|لقطه|سيلفي|فيديو|مقطع|ملف|مستند|تسجيل|تنزيل)(?:\\s+(?:صورتها|صورته|التقطتها|اخذتها|نزلته|نزلتها|سجلته))?(?:\\s+(?:(?:الي|مع)\\s+|ل)(\\S+(?:\\s+(?!علي|في|عبر|ب)\\S+)?))?(?:\\s+(?:علي|في|عبر|ب)\\s*(.+?))?$")

    /** A document by name: "send the tax pdf to John", "ارسل ملف العقد لخالد". */
    private val sendNamedEn = re("^(?:send|share|forward)\\s+(?:my\\s+|the\\s+)(.+?)\\s+(pdf|file|document|doc|spreadsheet|presentation|word file)\\s+(?:to|with)\\s+(.+?)(?:\\s+(?:on|via|through|using|in|over|by)\\s+(.+?))?$")
    private val sendNamedAr = re("^(?:ارسل|ارسلي|ابعث|ابعت|شارك|شاركي|طرش)\\s+(?:لي\\s+)?(ملف|مستند)\\s+(.+?)\\s+(?:(?:الي|مع)\\s+|ل)(\\S+(?:\\s+(?!علي|في|عبر|ب)\\S+)?)(?:\\s+(?:علي|في|عبر|ب)\\s*(.+?))?$")

    private fun sendFile(s: String): Intent? {
        (sendNamedEn on s)?.groupValues?.let { return Everyday.SendFile(if (it[2] == "file") FileKind.Any else FileKind.Document, it[1], it[3], it[4].orNull()) }
        (sendNamedAr on s)?.groupValues?.let { return Everyday.SendFile(if (it[1] == "ملف") FileKind.Any else FileKind.Document, it[2], it[3], it[4].orNull()) }
        val g = (sendFileEn on s)?.groupValues?.let { listOf(it[1].ifEmpty { it[2] }, it[3], it[4]) } ?: (sendFileAr on s)?.groupValues?.let { listOf(it[1], it[2], it[3]) } ?: return null
        val what = g[0]
        val shot = re("screen ?shot|سكرين|لقطه") fits what
        val kind = when {
            shot || re("photo|picture|pic|image|selfie|صوره|سيلفي") fits what -> FileKind.Image
            re("video|clip|فيديو|مقطع") fits what -> FileKind.Video
            re("recording|voice|تسجيل") fits what -> FileKind.Audio
            re("doc|pdf|مستند") fits what -> FileKind.Document
            re("download|تنزيل") fits what -> FileKind.Download
            else -> FileKind.Any
        }
        return Everyday.SendFile(kind, Everyday.SendFile.SCREENSHOT.takeIf { shot }, g[1].orNull(), g[2].orNull())
    }

    /** Words a message starts with, more often than not. */
    private const val SAID_EN = "(?:i|i'm|i'll|i've|i'd|im|we|we're|we'll|it's|its|my|he|she|he's|she's|they|they're|you|you're|your|there|there's|this|that's|the|to|don't|do|please|call|come|bring|what|what's|where|when|how|how's|why|who|if|can|could|will|would|are|is|did|have|happy|good|great|thanks|thank|yes|yeah|no|not|ok|okay|sure|hi|hey|hello|sorry|congrats|congratulations|see|let's|lets|wait|just|meet|pick|dinner|lunch|breakfast|on|at|tomorrow|today|tonight|everything|all)"
    private const val CHAT_EN = "(?:whatsapp|telegram|signal|messenger|viber|instagram|snapchat|discord|slack|teams|sms|text)"
    private const val CHAT_AR = "(?:ال)?(?:واتساب|واتس اب|واتس|تلجرام|تليجرام|تيليجرام|ماسنجر|سيجنال|فايبر|انستا|انستغرام|انستقرام|سناب شات|سناب|ديسكورد|رسايل|رساله نصيه)"
    private const val NOT_ME = "(?!me\\b|us\\b|it\\b|an?\\b|the time\\b|some\\b|another\\b|jokes?\\b|stor(?:y|ies)\\b)"
    private val tellVia = re("^(?:tell|let|ask)\\s+$NOT_ME(.+?)\\s+(?:on|via|in|through|by|over)\\s+(?:the\\s+|my\\s+)?($CHAT_EN)\\s+(?:know\\s+)?(?:that\\s+|to\\s+)?(.+)$")
    private const val GROUP_EN = "(?:(?:the|my|our)\\s+)?(?:\\S+\\s+){0,3}?group(?:\\s+chat)?"
    private val tellThat = re("^(?:tell|let)\\s+$NOT_ME($GROUP_EN|\\S+(?:\\s+\\S+)?)\\s+(?:that|know that|know|to)\\s+(.+)$")
    private val tellSaid = re("^tell\\s+$NOT_ME($GROUP_EN|(?!the\\s)\\S+(?:\\s+(?!$SAID_EN\\b)\\S+)?)\\s+($SAID_EN\\b.*)$")
    /** Neither: the planner looks for a contact at the start. */
    private val tellPlain = re("^tell\\s+$NOT_ME(?!the\\s|about\\s|if\\s|whether\\s)(\\S+\\s+\\S.*)$")
    private val tellAr = re("^(?:قل|قول|قولي|خبر|خبري|بلغ|بلغي|ابلغ|علم|علمي|اخبر|كلم)\\s+(?:ل\\s*|الي\\s+)?(\\S+)(?:\\s+(?:علي|في|عبر|ب)\\s*($CHAT_AR))?\\s+$SAY_AR\\s*(.+)$")
    /** "قول لساره تجيب خبز": no "that", so the name must carry the "ل". */
    private val tellToAr = re("^(?:قل|قول|قولي|بلغ|اخبر|خبر)\\s+ل(?!ي\\s|نا\\s|ك\\s)(\\S{2,})\\s+(.+)$")
    private val writeInGroupAr = re("^(?:اكتب|ارسل|ارسلي|ابعث|ابعت|اكتبي)\\s+(?:رساله\\s+)?(?:في|ل|لل|الي|علي)\\s*((?:ال)?(?:جروب|قروب|كروب|مجموعه)(?:\\s+(?!علي|في|عبر|اني|ان\\s)\\S+){0,3}?)(?:\\s+(?:(?:علي|في|عبر|ب)\\s*)?($CHAT_AR)(?=\\s|:)(?:\\s*$SAY_AR)?|\\s*$SAY_AR)\\s*(.+)$")

    /** "tell Sara I'm late" is a message; "tell me a joke" is not. */
    private fun tell(s: String): Intent? {
        (tellVia on s)?.let { m -> return Intent.Message(m.groupValues[1], m.groupValues[3], m.groupValues[2]) }
        val that = tellThat on s
        val said = tellSaid on s
        // "tell Omar I have to go": what comes first decides.
        listOfNotNull(that, said).minByOrNull { it.groups[2]!!.range.first }?.let { m -> return Intent.Message(m.groupValues[1], m.groupValues[2]) }
        (tellPlain on s)?.let { m -> return Intent.Message(m.groupValues[1], null) }
        (writeInGroupAr on s)?.let { m -> return Intent.Message(m.groupValues[1], m.groupValues[3], m.groupValues[2].orNull()) }
        (tellAr on s)?.let { m ->
            // "قل لساره": the ل is part of the word; "قل لي" is a question to Luma.
            val who = m.groupValues[1].let { if (it.length > 3 && it.startsWith("ل")) it.removePrefix("ل") else it }
            if (who !in setOf("لي", "لنا", "ي")) return Intent.Message(who, m.groupValues[3], m.groupValues[2].orNull())
        }
        (tellToAr on s)?.let { m -> return Intent.Message("${m.groupValues[1]} ${m.groupValues[2]}", null) }
        return null
    }

    private val readMessagesEn = listOf(
        re("^(?:read|check|any|do i have(?: any)?|have i got(?: any)?|are there(?: any)?|got any|what are|what's)\\s+(?:me\\s+)?(?:my\\s+|the\\s+)?(?:(?:new|unread|latest|last|recent)\\s+)*(?:texts?|text messages?|messages?|sms)(?:\\s+from\\s+(.+))?$"),
        re("^(?:read|what's|what is|show)\\s+(?:me\\s+)?(?:the\\s+)?(.+?)'s\\s+(?:(?:last|latest|new|unread)\\s+)*(?:messages?|texts?|sms)$"),
        re("^what\\s+(?:did|does|has)\\s+(?!i\\b|you\\b|we\\b|that\\b|this\\b|it\\b)(.+?)\\s+(?:say|said|text|texted|send|sent|write|written|message|messaged|want)(?:\\s+(?:to\\s+)?me)?$"),
        re("^(?:the\\s+)?(?:last|latest|new)\\s+(?:messages?|texts?|sms)\\s+from\\s+(.+)$"),
        re("^did\\s+(?!i\\b|you\\b|we\\b)(.+?)\\s+(?:text|message|write|reply|send me (?:anything|a message))(?:\\s+(?:to\\s+)?me)?(?:\\s+back)?$"),
    )
    private val readMessagesAr = listOf(
        re("^(?:اقرا|اقري|قرالي|افتح|شوف|اعرض)\\s+(?:لي\\s+)?(?:اخر\\s+)?(?:رسايلي|الرسايل الجديده|رسايل جديده|الرسايل|رسايل|رساله)(?:\\s+(?:من\\s+)?(.+))?$"),
        re("^(?:وش|ايش|شو|ماذا|ايه|شنو)\\s+(?:قال|قالت|قالي|قالتلي|ارسل|ارسلت|ارسلي|كتب|كتبت|رد|ردت|بعت|بعتت|بعتلي|بعتتلي|يبي|تبي|يبغي|تبغي|بدو|بدها|عايز|عايزه)\\s+(?:لي\\s+|مني\\s+)?(.+)$"),
        re("^(?:اخر|احدث)\\s+رساله\\s+من\\s+(.+)$"),
        re("^(?:في|فيه|عندي|هل عندي|هل لدي|وصلني|جاني|جاتني|وصلتني)\\s+(?:اي\\s+)?(?:رسايل|رساله)(?:\\s+جديده)?(?:\\s+من\\s+(.+))?$"),
    )

    private fun messages(s: String): Intent? {
        // "show my messages" and "افتح الرسايل" open the page; questions are answered.
        if (re("^(?:افتح|اعرض)\\s+(?:ال)?رسايل(?:ي)?$") fits s) return null
        for (r in readMessagesEn + readMessagesAr) (r on s)?.let { m -> return Everyday.ReadMessages(m.groupValues.getOrNull(1)?.orNull()) }
        return null
    }

    private val missedCalls = re(
        "\\bmissed\\s+calls?\\b|^(?:did|have) i miss(?:ed)?\\s+(?:any\\s+|a\\s+)?(?:phone\\s+)?calls?$|^who\\s+(?:called|rang|phoned|was calling|tried to call|has called)(?:\\s+me)?(?:\\s+(?:today|earlier))?$|^(?:did )?any(?:one|body) call(?:ed)?(?:\\s+me)?$" +
            "|^(?:مين|من|منو|مينو)\\s+(?:اتصل|اتصلت|دق|دقت|رن|كلمني|متصل)(?:\\s+(?:فيني|علي|بي|فيا|عليا|لي|اليوم))*$|مكالم(?:ه|ات)\\s+(?:فايته|لم يرد عليها|مفقوده|ما رديت عليها|فاتتني)|^(?:احد|حد)\\s+(?:اتصل|دق)(?:\\s+(?:فيني|علي|بي))?$|^فاتتني\\s+(?:اي\\s+)?مكالم",
    )

    private fun calls(s: String): Intent? = if (missedCalls fits s && !(re("^(?:open|افتح)\\s") fits s)) Everyday.MissedCalls else null

    // ---- Weather, camera, calendar, web ------------------------------------------------------------------------ //

    private val weatherWord = re(
        "\\b(?:weather|forecast|umbrella|raining|rainy|sunny|snowing)\\b|\\b(?:need|take|wear|bring|want)\\s+(?:a\\s+|an\\s+|my\\s+|the\\s+)?(?:jacket|coat|sweater|hoodie|sunscreen|sunglasses|scarf)\\b|(?:احتاج|البس|اخذ|محتاج)\\s+(?:معي\\s+)?(?:ال)?(?:جاكيت|معطف|كوت|سويتر|جاكت)|\\b(?:will|is|does|going to|gonna)\\b.*\\b(?:rain|snow)\\b|\\bhow (?:hot|cold|warm) is it\\b(?!.*\\b(?:phone|battery|device)\\b)|\\b(?:temperature|hot|cold|warm)\\b.*\\boutside\\b|\\bwhat(?:'s| is) it like outside\\b" +
            "|(?:^|\\s)(?:ال)?(?:طقس|جو|مناخ)(?=\\s|$)|(?:^|\\s)(?:بتمطر|تمطر|راح تمطر|هتمطر|حتمطر|في مطر|فيه مطر|مظله|شمسيه)(?=\\s|$)|(?:حراره|الحراره)\\s+(?:بره|برا|بالخارج|في الخارج|الخارجيه|الجو)",
    )
    private val weatherAsk = re("^(?:what|how|is|will|do|does|should|tell|check|weather|forecast|the weather|give|today's|tomorrow's|show)\\b|^(?:كيف|وش|ايش|شو|ايه|ما|كم|هل|حاله|درجه|الطقس|الجو|طقس|عطني|اخبار|بتمطر|تمطر|راح|هتمطر|حتمطر|في|فيه|احتاج|محتاج|لازم|البس|توقعات|ازاي|اخبرني)(?=\\s|$)")
    private const val DAY_WORDS = "today|tomorrow|tonight|now|right now|this|the|week|weekend|morning|afternoon|evening|night|day|outside|here|celsius|fahrenheit|monday|tuesday|wednesday|thursday|friday|saturday|sunday"
    private val placeEn = re("\\b(?:in|at|for)\\s+(?!(?:$DAY_WORDS)\\b)([a-z][\\p{L}' .-]*?)(?=\\s+(?:$DAY_WORDS|on)\\b|$)")
    private val placeAr = re("(?:^|\\s)(?:في|ب)\\s*(?!الخارج|بره|برا|المساء|الصباح|الليل|كره|كرا|عد|تمطر)(\\S+(?:\\s+(?!اليوم|بكره|بكرا|غدا|بعد|الان|الحين|الليله|هذا|الاسبوع|يوم)\\S+)?)")

    private fun weather(s: String): Intent? {
        if (!(weatherWord fits s) || !(weatherAsk fits s)) return null
        // Aura's page by that name: "weather", "open the weather".
        if (re("^(?:show |show me )?(?:the )?(?:weather|forecast)$|^(?:حاله )?الطقس$") fits s) return null
        val place = ((placeEn on s) ?: (if (re("[\\u0600-\\u06FF]") fits s) placeAr on s else null))?.groupValues?.get(1)?.orNull()
        val about = when {
            re("\\b(?:umbrella|rain|raining|rainy|snow|snowing)\\b|(?:^|\\s)(?:بتمطر|تمطر|هتمطر|حتمطر|مطر|مظله|شمسيه)(?=\\s|$)") fits s -> "rain"
            re("\\b(?:jacket|coat|sweater|hoodie|scarf)\\b|جاكيت|جاكت|معطف|كوت|سويتر") fits s -> "cold"
            re("\\b(?:sunscreen|sunglasses)\\b|واقي (?:ال)?شمس|نظاره شمسيه") fits s -> "sun"
            else -> null
        }
        return Everyday.Weather(place, s, about)
    }

    private val photoEn = re("^(?:take|snap|shoot|capture|get)\\s+(?:me\\s+)?(?:a\\s+|an\\s+|some\\s+)?(?:quick\\s+|new\\s+)?(photo|picture|pic|selfie|video)s?(?:\\s+(?:of|with)\\s+.+)?$|^record\\s+(?:a\\s+|me a\\s+)?(video)$|^(selfie)(?:\\s+time)?$")
    private val photoAr = re("^(?:خذ|خذي|خد|خدي|التقط|التقطي|اخذ|سوي|صور|صوري)\\s+(?:لي\\s+)?(صوره|سيلفي|فيديو)$|^(?:صورني|صوريني|(سيلفي))$")

    private fun photo(s: String): Intent? {
        val m = (photoEn on s) ?: (photoAr on s) ?: return null
        val what = m.groupValues.drop(1).firstOrNull { it.isNotEmpty() }.orEmpty()
        return Everyday.TakePhoto(video = what == "video" || what == "فيديو", selfie = what == "selfie" || what == "سيلفي")
    }

    private const val CALENDAR_AR = "(?:ال)?(?:تقويم|تقويمي|روزنامه|اجنده|كالندر)"
    private val addToCalendarEn = re("^(?:add|put|schedule|create|save|enter|book)\\s+(.+?)\\s+(?:to|on|in|into)\\s+(?:my\\s+|the\\s+)?calendar(?:\\s+(.+))?$")
    private val newEventEn = re("^(?:add|create|new|make|set up|set|put)\\s+(?:an?\\s+)?(?:new\\s+)?(?:calendar\\s+)?(?:event|entry)(?:\\s+(?:called|named|titled|for|about))?\\s*:?\\s*(.*)$")
    private val scheduleEn = re("^(?:schedule|book|arrange|plan|set up|add|create)\\s+(?:an?\\s+|my\\s+)?((?:.+?\\s+)?(?:meeting|appointment|call|lunch|dinner|breakfast|interview|visit|event|party|class|lesson|session|birthday|anniversary|flight|exam|test|game|match|trip|deadline|gym|workout|training|doctor|dentist|haircut|wedding|concert|holiday|vacation)\\b.*)$")
    private val addToCalendarAr = re("^(?:اضف|ضيف|حط|حطي|سجل|سجلي|احفظ)\\s+(?:لي\\s+)?(.+?)\\s+(?:الي|في|علي|ب)\\s*$CALENDAR_AR(?:\\s+(.+))?$")
    private val newEventAr = re("^(?:اضف|ضيف|حط|حطي|سجل|سجلي|انشي|احجز|احجزي|رتب|سوي|حدد|جدول)\\s+(?:لي\\s+)?((?:موعد|اجتماع|حدث|مناسبه|لقاء|مقابله|زياره|عيد ميلاد|حفله|رحله|امتحان|اختبار|عرس|زواج)(?=\\s|$).*)$")

    private fun events(s: String): Intent? {
        (addToCalendarEn on s)?.let { return Everyday.AddEvent(it.groupValues[1].orNull(), it.groupValues[2].orNull()) }
        (newEventEn on s)?.let { return Everyday.AddEvent(it.groupValues[1].orNull()) }
        (scheduleEn on s)?.let { m ->
            // Needs a time to be about the calendar: "add a call button" is not.
            if (AgentTime.split(m.groupValues[1]) != null) return Everyday.AddEvent(m.groupValues[1].orNull())
        }
        (addToCalendarAr on s)?.let { return Everyday.AddEvent(it.groupValues[1].orNull(), it.groupValues[2].orNull()) }
        (newEventAr on s)?.let { return Everyday.AddEvent(it.groupValues[1].removePrefix("حدث ").orNull()) }
        return null
    }

    private const val EVENT_EN = "(?:meetings?|appointments?|events?|plans?|calls?)"
    private const val DAY_EN = "(?:today|tonight|tomorrow|this week|next week|this weekend|the weekend|this month|(?:next |this |on )?(?:mon|tues|wednes|thurs|fri|satur|sun)day)"
    private val nextEventEn = re("^(?:when(?:'s| is)|what(?:'s| is)|what time(?:'s| is)|where(?:'s| is))\\s+(?:my\\s+|the\\s+)?next\\s+(?:$EVENT_EN|thing)\\b.*$|^(?:my\\s+)?next\\s+$EVENT_EN$|^what(?:'s| is)\\s+(?:up\\s+)?next(?:\\s+on my (?:calendar|schedule|agenda))?$")
    private val whenEventEn = re("^(?:when(?:'s| is)|what time(?:'s| is)|where(?:'s| is))\\s+(?:my|the)\\s+(.+?)$")
    private val agendaEn = listOf(
        re("^(?:what(?:'s| is|s)|what do i have|what have i got|show me what's|tell me what's|is there anything|anything|do i have (?:anything|something|any $EVENT_EN))\\b.*\\b(?:calendar|schedule|agenda|diary|planned|scheduled|coming up|going on|$DAY_EN)\\b.*$"),
        re("^(?:do i have|have i got|are there|is there|any)\\s+(?:any\\s+|some\\s+|a\\s+|an\\s+)?$EVENT_EN\\b.*$"),
        re("^what\\s+$EVENT_EN\\s+(?:do i have|have i got|are there|are on)\\b.*$"),
        re("^(?:show|read|check|tell me|list|what are|what's|what is)\\s+(?:me\\s+)?(?:my\\s+|the\\s+|today's\\s+|tomorrow's\\s+)?(?:calendar|schedule|agenda|appointments|meetings|events|plans)\\s+.*\\b$DAY_EN.*$"),
        re("^(?:read|check|tell me|what are|what's|what is)\\s+(?:me\\s+)?(?:my\\s+|today's\\s+|tomorrow's\\s+)?(?:schedule|agenda|appointments|meetings|events|plans)$"),
        re("^(?:my\\s+|today's\\s+|tomorrow's\\s+)(?:calendar|schedule|agenda|appointments|meetings|events|plans)(?:\\s+(?:for\\s+|on\\s+)?.*$DAY_EN.*)?$"),
        re("^(?:calendar|schedule|agenda|appointments|meetings|events|plans)\\s+(?:for\\s+|on\\s+)?$DAY_EN$"),
        re("^am i\\s+(?:free|busy|available|booked)\\b.*$"),
    )
    private const val ASK_AR = "(?:وش|ايش|شو|ماذا|ما|ايه|شنو|شن)"
    private const val EVENT_AR = "(?:ال)?(?:موعد|مواعيد|مواعيدي|اجتماع|اجتماعات|اجتماعاتي|التزامات|حدث|احداث|مناسبات)"
    private val nextEventAr = re("^(?:متي|امتي|ايمتي|$ASK_AR)\\s+(?:هو\\s+)?(?:موعدي|اجتماعي|الموعد|الاجتماع)(?:\\s+(?:القادم|الجاي|التالي|المقبل))?$|^(?:موعدي|اجتماعي)\\s+(?:القادم|الجاي|التالي|المقبل)$|^$ASK_AR\\s+(?:التالي|بعدين)\\s+(?:في جدولي|عندي)$")
    private val whenEventAr = re("^(?:متي|امتي|ايمتي|وين|كم الساعه)\\s+(?:هو\\s+)?(?:(?:موعد|اجتماع|حفله|مقابله)\\s+)(.+)$")
    private val agendaAr = listOf(
        re("^$ASK_AR\\s+(?:اللي\\s+|هي\\s+|هو\\s+)?(?:عندي|لدي|ورانا|وراي|جدولي|برنامجي|مواعيدي|اجتماعاتي)(?:\\s+.*)?$"),
        re("^(?:هل\\s+)?(?:عندي|لدي|في|فيه)\\s+(?:اي\\s+)?(?:شي|شيء|حاجه|ايه|$EVENT_AR)(?:\\s+.*)?$"),
        re("^عندي\\s+(?:ايه|شو|ايش|وش)(?:\\s+.*)?$"),
        re("^(?:مواعيدي|جدولي|اجتماعاتي|برنامجي|مواعيد|جدول)\\s+(?:.*\\s)?(?:اليوم|بكره|بكرا|غدا|الليله|الاسبوع|هالاسبوع|يوم|الاحد|الاثنين|الثلاثاء|الاربعاء|الخميس|الجمعه|السبت)(?:\\s+.*)?$"),
        re("^(?:هل\\s+)?(?:انا\\s+)?(?:فاضي|فاضيه|مشغول|مشغوله|متفرغ|متفرغه)(?:\\s+.*)?$"),
    )

    private fun agenda(s: String): Intent? {
        if (nextEventEn fits s || nextEventAr fits s) return Everyday.Agenda(null, next = true)
        (whenEventAr on s)?.let { return Everyday.Agenda(null, about = it.groupValues[1].orNull()) }
        (whenEventEn on s)?.let { m ->
            val about = m.groupValues[1].replace(re("\\s+(?:meeting|appointment|event|today|tomorrow|this week|happening|scheduled)$"), "").orNull()
            // "where's my phone" and "what time is the match" are not about the calendar unless they say so.
            if (re("\\b$EVENT_EN\\b") fits s) return Everyday.Agenda(null, about = about?.takeUnless { re("^$EVENT_EN$") fits it }, next = about == null || re("^$EVENT_EN$") fits about)
        }
        if (agendaEn.any { it fits s } || agendaAr.any { it fits s }) return Everyday.Agenda(s)
        return null
    }

    // ---- Clocks elsewhere, days ahead, places nearby -------------------------------------------------------- //

    private val timeInEn = re("^(?:what time is it|what's the time|what is the time|what's the current time|what is the current time|current time|local time|time|the time|time now)\\s+(?:right now\\s+|now\\s+|currently\\s+)?(?:in|over in|at)\\s+(?:the\\s+)?(.+?)(?:\\s+(?:right now|now|at the moment))?$")
    private val timeInAr = re("^(?:كم الساعه|الساعه كم|كم الوقت|كم التوقيت|(?:ما|ايش|وش|شو|ايه)\\s+(?:هو\\s+)?(?:الوقت|التوقيت|الساعه)|الوقت|التوقيت|توقيت|الساعه)\\s+(?:الان\\s+|الحين\\s+|هلا\\s+|هلق\\s+|دلوقتي\\s+)?(?:في\\s+|ب)(.+?)(?:\\s+(?:الان|الحين|هلا|هلق|دلوقتي))?$")
    private val cityTime = re("^(?:what's\\s+|what is\\s+)?(.+?)\\s+time(?:\\s+(?:now|right now))?$|^(?:ال)?توقيت\\s+(.+)$")

    /** Tried before "what time is it", which would answer with the time here. */
    fun timeIn(s: String): Intent? {
        (timeInEn on s ?: (timeInAr on s))?.let { m -> if (!(re("^(?:the )?(?:morning|evening|afternoon|night|moment)$") fits m.groupValues[1])) return Everyday.TimeIn(m.groupValues[1]) }
        (cityTime on s)?.let { m -> m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }?.takeIf { WorldTime.zone(it) != null }?.let { return Everyday.TimeIn(it) } }
        return null
    }

    private val daysUntilEn = re("^(?:how many\\s+(?:more\\s+)?(?:days|weeks|sleeps|months)|days|countdown)\\s+(?:(?:are|is|do we have)\\s+)?(?:(?:there|it)\\s+)?(?:left\\s+)?(?:until|till|til|to|before|for)\\s+(?:the\\s+|my\\s+)?(.+)$|^how\\s+(?:long|much longer|much time)\\s+(?:(?:is|do i have|do we have)\\s+)?(?:(?:there|it)\\s+)?(?:left\\s+)?(?:until|till|til|before)\\s+(?:the\\s+|my\\s+)?(.+)$|^how\\s+(?:far away|soon)\\s+is\\s+(?:the\\s+|my\\s+)?(.+)$")
    private val daysUntilAr = re("^(?:كم\\s+(?:يوم\\s+|اسبوع\\s+|شهر\\s+)?(?:باقي|بقي|تبقي|فاضل|ضل|متبقي|يوم)|باقي\\s+كم(?:\\s+يوم)?|كم\\s+يوم)\\s+(?:و\\s*(?:يجي|يبدا)\\s+)?(?:(?:علي|الي|حتي|عن|ع)\\s+|ل(?=ل)|ل)(.+)$")
    private val whenIs = re("^when(?:'s| is| does)\\s+(.+?)(?:\\s+(?:this year|next year|start|begin))?$|^(?:متي|امتي|ايمتي)\\s+(?:يجي\\s+|يبدا\\s+|موعد\\s+)?(.+?)(?:\\s+(?:هذي السنه|هالسنه|هذا العام|السنه هذي))?$")

    private fun countdown(s: String): Intent? {
        (daysUntilEn on s)?.let { m -> return Everyday.DaysUntil(m.groupValues.drop(1).firstNotNullOf { it.orNull() }) }
        (daysUntilAr on s)?.let { m -> return Everyday.DaysUntil(m.groupValues[1].let { if (it.startsWith("ل") && s.contains(" لل")) "ا$it" else it }) }
        // "when is Eid" asks for a date only for days Luma knows; "when is my flight" is about the calendar.
        (whenIs on s)?.let { m -> m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }?.takeIf { Countdown.holiday(it, ZonedDateTime.now()) != null }?.let { return Everyday.DaysUntil(it) } }
        return null
    }

    private val nearbyEn = listOf(
        re("^(?:(?:find|show|search for|look for|locate|where(?:'s| is| are)|what(?:'s| is)|is there|are there|take|get|drive|navigate|directions|go|i need|give)\\s+)?(?:me\\s+)?(?:to\\s+)?(?:directions\\s+to\\s+)?(?:(?:a|an|the|some|any)\\s+)?(?:nearest|closest|nearby)\\s+(.+)$"),
        re("^(?:(?:find|show|search for|look for|locate|where(?:'s| is| are| can i find)|what(?:'s| is| are)|is there|are there|any|i need|i want)\\s+)?(?:me\\s+)?(?:(?:a|an|the|some|any|good)\\s+)*(.+?)\\s+(?:near me|nearby|near here|close to me|close by|around me|around here|in the area)$"),
    )
    private val nearbyAr = listOf(
        re("^(?:(?:وين|اين|فين|ابي|ابغي|دور|ابحث|شوف|وريني|دلني|خذني|خدني|ودني|وصلني|اعطني|هات)\\s+)?(?:لي\\s+)?(?:(?:علي|عن|الي|ع)\\s+|ل)?اقرب\\s+(.+)$"),
        re("^(?:(?:وين|اين|فين|في|فيه|ابي|دور|ابحث|شوف|وريني|هل)\\s+)?(?:(?:في|علي|عن)\\s+)?(?:اي\\s+)?(.+?)\\s+(?:قريب(?:ه|ين)?(?:\\s+(?:مني|من هنا|من عندي|من موقعي))?|حولي|حواليني|بالقرب مني)$"),
    )

    private fun nearby(s: String): Intent? {
        for (r in nearbyEn + nearbyAr) (r on s)?.let { m ->
            val what = m.groupValues[1].replace(re("\\s+(?:to me|from here|from me|مني|من هنا|لي)$"), "").orNull() ?: return@let
            if (!(re("\\b(?:devices?|bluetooth|files?|photos?|wi-?fi|networks?|date|day|friday)\\b|(?:^|\\s)(?:اجهزه|شبكه|شبكات|موعد|وقت)(?=\\s|$)") fits what)) return Everyday.Nearby(what)
        }
        return null
    }

    private val webEn = re("^(?:google|search\\s+(?:the\\s+)?(?:web|internet|google|online)\\s+(?:for|about)?|search\\s+google\\s+for|look\\s+up\\s+online|look\\s+online\\s+for|web search(?:\\s+for)?|search\\s+on(?:\\s+the)?\\s+(?:web|internet|google)\\s+for)\\s+(.+)$|^(?:search(?:\\s+for)?|look\\s+up|find)\\s+(.+?)\\s+(?:online|on\\s+(?:the\\s+)?(?:web|internet|google|net))$")
    private val webAr = re("^(?:ابحث|ابحثي|دور|دوري|بحث|سيرش)\\s+(?:لي\\s+)?(?:في|ب|علي)\\s*(?:جوجل|قوقل|غوغل|الجوجل|النت|الانترنت|الويب|الشبكه)\\s+(?:عن|علي)?\\s*(.+)$|^(?:ابحث|ابحثي|دور|دوري)\\s+(?:لي\\s+)?(?:عن|علي)\\s+(.+?)\\s+(?:في|ب|علي)\\s*(?:جوجل|قوقل|غوغل|النت|الانترنت|الويب)$|^(?:جوجل|قوقل|غوغل)\\s+(?:لي\\s+)?(.+)$")

    private const val MONEY_EN = "(?:usd|(?:us\\s+)?dollars?|\\$|eur|euros?|gbp|(?:british\\s+|egyptian\\s+)?pounds?(?:\\s+sterling)?|jpy|yen|sar|(?:saudi\\s+|qatari\\s+)?riyals?|aed|dirhams?|egp|kwd|jod|bhd|omr|qar|(?:kuwaiti\\s+|jordanian\\s+)?dinars?|inr|rupees?|cad|aud|chf|francs?|cny|yuan|(?:turkish\\s+)?liras?|btc|bitcoins?|eth)"
    private const val MONEY_AR = "(?:ال)?(?:دولار(?:ات)?|يورو|جنيه(?:ات)?|ريال(?:ات)?|درهم|دراهم|دينار|دنانير|ليره|روبيه|ين|يوان|فرنك|بيتكوين)(?:\\s+(?:امريكي|سعودي|مصري|استرليني|قطري|عماني|يمني|اماراتي|مغربي|كويتي|اردني|بحريني|عراقي|تونسي|جزايري|تركيه|سوريه|لبنانيه|هنديه|ياباني|صيني))?"
    /** Rates, prices and news: only the web knows today's. */
    private val live = listOf(
        re("^(?:(?:convert|change|exchange|how much is|what's|what is)\\s+)?(?:(?:the|an?|\\$?[\\d.]+|one|(?:\\p{L}+\\s+)?(?:hundred|thousand|million))\\s+)?$MONEY_EN\\s+(?:to|in|into|worth in)\\s+$MONEY_EN$"),
        re("^\\$[\\d.]+\\s+(?:to|in|into)\\s+$MONEY_EN$"),
        re("^(?:(?:حول|حولي|كم|كم يساوي|كم يسوي|كم تساوي|صرف)\\s+)?(?:[\\d.]+\\s*)?$MONEY_AR\\s+(?:(?:الي|في|كم|يساوي كم|كم يساوي|مقابل)\\s+|ل|ب)$MONEY_AR$"),
        re("^(?:(?:what's|what is|what are|show me|check|get|find|how's)\\s+)?(?:the\\s+)?(?:(?:current|latest|today's)\\s+)?(?:(?:exchange|conversion|currency)\\s+rates?|(?:price|prices|exchange rate)\\s+(?:of|for)\\s+\\S.*|(?:gold|silver|oil|bitcoin|btc|ethereum|dollar|euro|stock|stocks|share|gas|fuel)\\s+(?:prices?|rates?)|stock\\s+market)(?:\\s+(?:today|now|right now|for|of|in)\\b.*)?$"),
        re("^(?:(?:كم|وش|ايش|شو|ايه|ما|ما هو|بكم)\\s+)?(?:سعر|اسعار)\\s+\\S.*$|^بكم\\s+\\S.*$"),
        re("^(?:(?:what's|what is|what are|show|get|read|tell|give|check|any|find)\\s+(?:me\\s+)?)?(?:in\\s+)?(?:the\\s+)?(?:(?:latest|today's|breaking|top|world|sports?|local|tech|business|morning)\\s+)+(?:news|headlines)(?:\\s+.+)?$"),
        re("^(?:(?:what's|what is|show|get|read|tell|give|check|any|find)\\s+(?:me\\s+)?)(?:in\\s+)?(?:the\\s+)?(?:news|headlines)(?:\\s+.+)?$|^(?:the\\s+)?(?:news|headlines)\\s+(?:today|about|on|in|from)\\b.*$"),
        re("^(?:(?:وش|ايش|شو|ايه|ما|ما هي|اعطني|عطني|هات|اقرا|وريني|في)\\s+(?:لي\\s+)?)?(?:اخر|احدث|اهم)\\s+(?:ال)?اخبار(?:\\s+.+)?$|^اخبار\\s+\\S.*$"),
    )

    private fun webSearch(s: String): Intent? {
        ((webEn on s) ?: (webAr on s))?.let { m -> return m.groupValues.drop(1).firstNotNullOfOrNull { it.orNull() }?.let { Everyday.WebSearch(it) } }
        return if (live.any { it fits s }) Everyday.WebSearch(s) else null
    }
}
