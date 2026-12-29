package com.aura.core.assistant

import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.nlu.StatusTopic
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.text.Fuzzy
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class IntentParserTest {
    private val p = IntentParser()
    private fun one(s: String): Intent = p.parse(s).intents.also { assertEquals(1, it.size, "expected one intent for '$s' but got $it") }.single()

    private fun check(expected: Intent, vararg utterances: String) {
        for (u in utterances) assertEquals(expected, one(u), "utterance: $u")
    }

    @Test
    fun openAppsAndDestinationsEnglish() {
        check(Intent.OpenApp("camera"), "open camera", "Open the camera app", "hey luma, launch camera please", "can you start camera")
        check(Intent.OpenApp("google maps"), "open google maps", "Luma, open Google Maps.")
        check(Intent.Navigate(AuraDestination.TaskManager), "open task manager", "show running apps", "task manager")
        check(Intent.Navigate(AuraDestination.DesignStudio), "open design studio", "customize")
        check(Intent.Navigate(AuraDestination.Files), "open my files", "go to file manager")
        check(Intent.Navigate(AuraDestination.Settings), "open settings")
        check(Intent.Navigate(AuraDestination.Messages), "show messages")
    }

    @Test
    fun openAppsAndDestinationsArabic() {
        check(Intent.OpenApp("الكاميرا"), "افتح الكاميرا", "لوما افتح الكاميرا من فضلك", "ممكن تفتحي الكاميرا")
        // "شغّل" is both "start" and "play": the planner settles which by looking for the app.
        check(Intent.OpenApp("الكاميرا", orPlay = true), "شغّل الكاميرا", "شغلي الكاميرا")
        check(Intent.OpenApp("واتساب"), "افتح تطبيق واتساب")
        check(Intent.Navigate(AuraDestination.TaskManager), "افتح مدير المهام")
        check(Intent.Navigate(AuraDestination.Files), "افتح الملفات")
        check(Intent.Navigate(AuraDestination.Settings), "افتح الإعدادات")
        check(Intent.Navigate(AuraDestination.Contacts), "اعرض جهات الاتصال")
    }

    @Test
    fun callsAndMessages() {
        check(Intent.Call("mom"), "call mom", "please call mom", "Luma, phone mom")
        check(Intent.Call("ahmed ali"), "call Ahmed Ali")
        check(Intent.Call("امي"), "اتصل على امي", "اتصل بأمي".let { "اتصل ب امي" })
        // Attached prepositions are kept; the contact resolver tries both "بامي" and "امي".
        check(Intent.Call("بامي"), "اتصل بأمي")
        // Bodies keep the user's exact casing, spelling and closing punctuation.
        check(Intent.Message("sara", "I'm running late"), "text sara saying I'm running late")
        check(Intent.Message("Sara", "I'm running late"), "send a message to Sara saying I'm running late")
        check(Intent.Message("Sara", "See you at 7.30!"), "text Sara saying See you at 7.30!")
        check(Intent.Message("john", null), "message john", "send a text to john")
        check(Intent.Call("omar"), "ring up omar", "ring omar up", "give omar a call")
        check(Intent.Message("احمد", "اني متأخر"), "ارسل رسالة الى احمد تقول اني متأخر")
        check(Intent.Message("أحمد", "سأصل بعد ساعة."), "ارسل رسالة إلى أحمد تقول سأصل بعد ساعة.")
        check(Intent.Message("احمد", null), "ارسل رساله الى احمد")
    }

    @Test
    fun timersAndAlarms() {
        check(Intent.Timer(300), "set a timer for 5 minutes", "timer 5 min", "set timer for five minutes", "5 minute timer")
        check(Intent.Timer(5400), "set a timer for an hour and a half", "timer for 1 hour 30 minutes")
        check(Intent.Timer(1800), "set a timer for half an hour")
        check(Intent.Timer(90), "countdown 90 seconds")
        check(Intent.Timer(600), "اضبط مؤقت ١٠ دقائق", "مؤقت عشر دقائق", "مؤقت لمدة 10 دقايق")
        check(Intent.Timer(120), "مؤقت دقيقتين")
        check(Intent.Timer(900), "مؤقت ربع ساعة")
        check(Intent.Alarm(7, 30), "set an alarm for 7:30 am", "wake me up at 7:30", "alarm 7 30")
        check(Intent.Alarm(18, 0), "set an alarm for 6 pm", "alarm at 6 in the evening")
        check(Intent.Alarm(6, 0), "اضبط منبه الساعة ٦ صباحا", "صحيني الساعة 6 الصبح")
        check(Intent.Alarm(19, 30), "منبه الساعة السابعة ونص مساء")
    }

    @Test
    fun statusQuestions() {
        check(Intent.Status(StatusTopic.Battery), "how's my battery", "what's the battery level", "battery", "كم البطارية", "البطارية")
        check(Intent.Status(StatusTopic.Storage), "how much storage do I have", "كم المساحة المتبقية")
        check(Intent.Status(StatusTopic.Temperature), "is my phone hot", "هل الجهاز ساخن")
        check(Intent.Status(StatusTopic.Memory), "how much ram is used", "كم الذاكرة")
        check(Intent.Status(StatusTopic.Overview), "how is my phone doing", "حالة الجهاز")
    }

    @Test
    fun toolsPanelsAndModes() {
        check(Intent.Tool(QuickToolId.Flashlight, true), "turn on the flashlight", "torch on", "شغل الكشاف")
        check(Intent.Tool(QuickToolId.Flashlight, false), "turn off the flashlight", "اطفي الكشاف")
        check(Intent.Tool(QuickToolId.Screenshot, null), "take a screenshot", "خذ لقطة شاشة")
        check(Intent.Tool(QuickToolId.LockScreen, null), "lock the screen", "اقفل الشاشة")
        check(Intent.Tool(QuickToolId.DoNotDisturb, true), "turn on do not disturb", "فعل عدم الازعاج")
        check(Intent.OpenPanel(SystemPanel.Wifi), "open wifi settings", "افتح إعدادات الواي فاي")
        check(Intent.OpenPanel(SystemPanel.Bluetooth), "bluetooth settings", "اعدادات البلوتوث")
        check(Intent.Performance(PerformanceProfile.Economy), "switch to battery saver mode", "وضع توفير الطاقة")
        check(Intent.Performance(PerformanceProfile.Ultra), "ultra performance mode")
        check(Intent.Theme("obsidian"), "switch theme to obsidian", "change the theme to Obsidian", "apply obsidian theme")
        check(Intent.Theme("الزجاج"), "غير الثيم الى الزجاج")
        check(Intent.DarkMode(true), "turn on dark mode", "فعل الوضع الداكن")
    }

    @Test
    fun filesAndCleanup() {
        check(Intent.FindFiles(null, FileKind.Image, TimeRange.Yesterday), "show my photos from yesterday", "اعرض الصور من امس")
        check(Intent.FindFiles("invoice", FileKind.Document, null), "find documents named invoice", "find my pdfs called invoice")
        check(Intent.FindFiles(null, FileKind.Download, TimeRange.Today), "show downloads from today")
        check(Intent.DeleteFiles(null, FileKind.Video, TimeRange.LastWeek), "delete videos from last week", "احذف الفيديوهات من الاسبوع الماضي")
        check(Intent.Cleanup, "free up space", "clean up my phone", "نظف الجهاز", "وفر مساحة")
        check(Intent.CloseApp("youtube", force = false), "close youtube", "اغلق youtube")
        check(Intent.CloseApp("facebook", force = true), "force stop facebook", "kill facebook")
    }

    @Test
    fun smallTalkAndControl() {
        check(Intent.Greeting, "hi", "Hello Luma", "good morning", "مرحبا", "السلام عليكم")
        check(Intent.Thanks, "thanks", "thank you so much", "شكرا")
        check(Intent.Help, "what can you do", "help", "ماذا تستطيع ان تفعل")
        check(Intent.TimeNow, "what time is it", "كم الساعة")
        check(Intent.Confirm, "yes", "ok", "نعم", "تمام")
        check(Intent.Cancel, "cancel", "never mind", "الغاء")
        check(Intent.Deny, "no", "لا")
    }

    @Test
    fun compoundCommands() {
        val u = p.parse("open the camera and then turn on the flashlight")
        assertEquals(listOf(Intent.OpenApp("camera"), Intent.Tool(QuickToolId.Flashlight, true)), u.intents)
        val ar = p.parse("افتح الكاميرا ثم شغل الكشاف")
        assertEquals(listOf(Intent.OpenApp("الكاميرا"), Intent.Tool(QuickToolId.Flashlight, true)), ar.intents)
        val and = p.parse("open spotify and set a timer for 20 minutes")
        assertEquals(listOf(Intent.OpenApp("spotify"), Intent.Timer(1200)), and.intents)
        // "and" inside a message body must not split.
        assertEquals(listOf(Intent.Message("sara", "bring bread and milk")), p.parse("text sara saying bring bread and milk").intents)
    }

    @Test
    fun unknownStaysUnknown() {
        val u = p.parse("write me a poem about the sea")
        assertTrue(!u.understood)
        assertEquals(Lang.En, u.lang)
        assertEquals(Lang.Ar, p.parse("اكتب لي قصيدة عن البحر").lang)
    }

    @Test
    fun normalizationAndFuzzy() {
        assertEquals("اتصل بامي", TextNormalizer.normalize("اتّصِل بأمّي"))
        assertEquals("10 دقايق", TextNormalizer.normalize("١٠ دقائق"))
        assertTrue(Fuzzy.score("whatsap", "WhatsApp") > 0.7f)
        assertTrue(Fuzzy.score("maps", "Google Maps") > 0.8f)
        assertTrue(Fuzzy.score("yt", "YouTube") < 0.6f || Fuzzy.score("yt", "Y T") > 0.8f)
        assertTrue(Fuzzy.score("كاميرا", "الكاميرا") > 0.8f)
        assertTrue(Fuzzy.score("calculator", "Calendar") < 0.75f)
        val ranked = Fuzzy.rank("cam", listOf("Camera", "Calendar", "Camscanner", "Clock")) { listOf(it) }
        assertEquals("Camera", ranked.first().item)
    }
}
