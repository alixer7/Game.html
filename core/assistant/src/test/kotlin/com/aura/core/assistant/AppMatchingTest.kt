package com.aura.core.assistant

import com.aura.core.assistant.device.AppRef
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.PlanResult
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.Phonetic
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertTrue

/**
 * Opening apps by name, the way people ask for them: in English or Arabic, with brand names
 * spelt in the other script, with speech-recognition misspellings, on a phone whose app labels
 * are in English or in Arabic. The app lists are those of a Galaxy S24 with common apps.
 */
class AppMatchingTest {
    private val parser = IntentParser()

    private val englishPhone = listOf(
        AppRef("com.whatsapp", "WhatsApp"),
        AppRef("com.google.android.youtube", "YouTube"),
        AppRef("com.instagram.android", "Instagram"),
        AppRef("com.facebook.katana", "Facebook"),
        AppRef("com.facebook.orca", "Messenger"),
        AppRef("org.telegram.messenger", "Telegram"),
        AppRef("com.snapchat.android", "Snapchat"),
        AppRef("com.zhiliaoapp.musically", "TikTok"),
        AppRef("com.android.chrome", "Chrome"),
        AppRef("com.google.android.gm", "Gmail"),
        AppRef("com.google.android.googlequicksearchbox", "Google"),
        AppRef("com.google.android.apps.maps", "Maps"),
        AppRef("com.google.android.apps.photos", "Photos"),
        AppRef("com.sec.android.gallery3d", "Gallery"),
        AppRef("com.sec.android.app.camera", "Camera"),
        AppRef("com.sec.android.app.popupcalculator", "Calculator"),
        AppRef("com.samsung.android.calendar", "Calendar"),
        AppRef("com.sec.android.app.clockpackage", "Clock"),
        AppRef("com.samsung.android.app.notes", "Samsung Notes"),
        AppRef("com.android.settings", "Settings"),
        AppRef("com.android.vending", "Play Store"),
        AppRef("com.sec.android.app.samsungapps", "Galaxy Store"),
        AppRef("com.sec.android.app.sbrowser", "Samsung Internet"),
        AppRef("com.spotify.music", "Spotify"),
        AppRef("com.netflix.mediaclient", "Netflix"),
        AppRef("net.mbc.shahid", "Shahid"),
        AppRef("com.anghami", "Anghami"),
        AppRef("com.talabat", "talabat"),
        AppRef("com.careem.acma", "Careem"),
        AppRef("com.ubercab", "Uber"),
        AppRef("com.twitter.android", "X"),
        AppRef("us.zoom.videomeetings", "Zoom"),
        AppRef("com.microsoft.teams", "Teams"),
        AppRef("com.microsoft.office.outlook", "Outlook"),
        AppRef("com.discord", "Discord"),
        AppRef("com.linkedin.android", "LinkedIn"),
        AppRef("com.openai.chatgpt", "ChatGPT"),
        AppRef("com.google.android.apps.bard", "Gemini"),
        AppRef("com.sec.android.app.voicenote", "Voice Recorder"),
        AppRef("com.google.android.apps.translate", "Translate"),
    )

    /** The same phone set to Arabic: Samsung and Google apps carry Arabic names, with the English ones Aura reads from the app as alternatives. */
    private val arabicPhone = englishPhone.map { a ->
        val ar = mapOf(
            "Camera" to "الكاميرا", "Gallery" to "المعرض", "Calculator" to "الآلة الحاسبة", "Calendar" to "التقويم",
            "Clock" to "الساعة", "Settings" to "الإعدادات", "Play Store" to "متجر Play", "Maps" to "الخرائط",
            "Photos" to "صور", "Voice Recorder" to "مسجل الصوت", "Translate" to "الترجمة", "Samsung Internet" to "إنترنت Samsung",
        )[a.label]
        if (ar == null) a else a.copy(label = ar, altLabels = listOf(a.label))
    }

    private fun opened(text: String, apps: List<AppRef>): String {
        val dir = FakeDirectory().also { it.apps = apps }
        val u = parser.parse(text)
        val r = Planner(dir, MutableClock()).plan(u.single, u.lang)
        assertIs<PlanResult.Steps>(r, "\"$text\" → $r")
        val action = r.steps.single().action
        assertIs<Action.OpenApp>(action, "\"$text\" → $action")
        return action.packageName
    }

    @Test fun englishRequests() {
        val cases = mapOf(
            "open whatsapp" to "com.whatsapp",
            "open WhatsApp please" to "com.whatsapp",
            "can you open youtube for me" to "com.google.android.youtube",
            "launch the camera" to "com.sec.android.app.camera",
            "open my calendar app" to "com.samsung.android.calendar",
            "start spotify" to "com.spotify.music",
            "open the play store" to "com.android.vending",
            "open tik tok" to "com.zhiliaoapp.musically",
            "open chat gpt" to "com.openai.chatgpt",
            "open linked in" to "com.linkedin.android",
            "open voice recorder" to "com.sec.android.app.voicenote",
            "open calculator" to "com.sec.android.app.popupcalculator",
            "open the browser" to "com.android.chrome",
        )
        for ((text, pkg) in cases) assertEquals(pkg, opened(text, englishPhone), text)
    }

    @Test fun speechMisspellings() {
        val cases = mapOf(
            "open watsapp" to "com.whatsapp",
            "open instagramm" to "com.instagram.android",
            "open telegramm" to "org.telegram.messenger",
            "open snap chat" to "com.snapchat.android",
            "open net flix" to "com.netflix.mediaclient",
        )
        for ((text, pkg) in cases) assertEquals(pkg, opened(text, englishPhone), text)
    }

    @Test fun arabicRequestsForEnglishNames() {
        val cases = mapOf(
            "افتح واتساب" to "com.whatsapp",
            "افتح لي اليوتيوب" to "com.google.android.youtube",
            "افتح انستقرام" to "com.instagram.android",
            "افتح انستغرام" to "com.instagram.android",
            "شغل سبوتيفاي" to "com.spotify.music",
            "افتح تيليجرام" to "org.telegram.messenger",
            "افتح سناب شات" to "com.snapchat.android",
            "افتح تيك توك" to "com.zhiliaoapp.musically",
            "افتح نتفليكس" to "com.netflix.mediaclient",
            "افتح شاهد" to "net.mbc.shahid",
            "افتح انغامي" to "com.anghami",
            "افتح طلبات" to "com.talabat",
            "افتح كريم" to "com.careem.acma",
            "افتح اوبر" to "com.ubercab",
            "افتح زوم" to "us.zoom.videomeetings",
            "افتح ديسكورد" to "com.discord",
            "افتح لينكدان" to "com.linkedin.android",
            "افتح شات جي بي تي" to "com.openai.chatgpt",
            "افتح جيميناي" to "com.google.android.apps.bard",
            "افتح جيميل" to "com.google.android.gm",
            "ممكن تفتح الكاميرا" to "com.sec.android.app.camera",
            "افتح الحاسبة" to "com.sec.android.app.popupcalculator",
            "افتح تطبيق ماسنجر" to "com.facebook.orca",
            "افتح المتصفح" to "com.android.chrome",
        )
        for ((text, pkg) in cases) assertEquals(pkg, opened(text, englishPhone), text)
    }

    @Test fun phonesWithArabicLabels() {
        val cases = mapOf(
            "open camera" to "com.sec.android.app.camera",
            "open the gallery" to "com.sec.android.gallery3d",
            "open calculator" to "com.sec.android.app.popupcalculator",
            "open play store" to "com.android.vending",
            "افتح الكاميرا" to "com.sec.android.app.camera",
            "افتح المعرض" to "com.sec.android.gallery3d",
            "افتح الالة الحاسبة" to "com.sec.android.app.popupcalculator",
            "افتح الساعة" to "com.sec.android.app.clockpackage",
            "افتح مسجل الصوت" to "com.sec.android.app.voicenote",
            "افتح واتساب" to "com.whatsapp",
        )
        for ((text, pkg) in cases) assertEquals(pkg, opened(text, arabicPhone), text)
    }

    @Test fun soundKeysMeetAcrossScripts() {
        val pairs = listOf(
            "Instagram" to "انستقرام", "Spotify" to "سبوتيفاي", "Netflix" to "نتفليكس", "Telegram" to "تلغرام",
            "WhatsApp" to "واتساب", "YouTube" to "يوتيوب", "Messenger" to "ماسنجر", "Snapchat" to "سناب شات",
            "Google" to "جوجل", "Google" to "قوقل", "Chrome" to "كروم", "Discord" to "ديسكورد", "John" to "جون",
            "Camera" to "الكاميرا", "Threads" to "ثريدز", "Viber" to "فايبر", "Skype" to "سكايب",
        )
        for ((latin, arabic) in pairs) assertEquals(Phonetic.key(latin), Phonetic.key(arabic), "$latin / $arabic")
    }

    @Test fun shortAndUnrelatedNamesDoNotMatchBySound() {
        // Two-sound keys only count when identical; one sound never does.
        assertEquals(0f, Phonetic.score("noon", "Nano"))
        assertEquals(0f, Phonetic.score("tb", "Tubi Music"))
        assertEquals(0f, Phonetic.score("camera", "Calendar"))
        // A weak match is offered back as a question instead of being opened.
        val r = Resolvers.resolveApp("calender", englishPhone)
        assertTrue(r is Resolution.Found || r is Resolution.Ambiguous, "$r")
        if (r is Resolution.Ambiguous) assertEquals("com.samsung.android.calendar", r.candidates.first().packageName)
    }

    @Test fun contactsMatchAcrossScripts() {
        val dir = FakeDirectory()
        val r = Resolvers.resolveContact("جون سميث", dir.contacts)
        assertIs<Resolution.Found<*>>(r)
        assertEquals(7L, (r.item as com.aura.core.assistant.device.ContactRef).id)
    }

    private fun planned(text: String): Action {
        val dir = FakeDirectory().also { it.apps = englishPhone }
        val planner = Planner(dir, MutableClock())
        val u = parser.parse(text)
        val r = planner.plan(planner.combine(u.intents).single(), u.lang)
        assertIs<PlanResult.Steps>(r, "\"$text\" → $r")
        return r.steps.single().action
    }

    @Test fun searchesGoInsideTheAppNamed() {
        assertEquals(Action.SearchInApp("com.google.android.youtube", "YouTube", "cats"), planned("search for cats on youtube"))
        assertEquals(Action.SearchInApp("com.google.android.youtube", "YouTube", "cats"), planned("open youtube and search for cats"))
        assertEquals(Action.SearchInApp("com.spotify.music", "Spotify", "فيروز"), planned("ابحث عن فيروز في سبوتيفاي"))
        // Ordinary words after "in" are part of the search.
        val plain = planned("search for restaurants in london")
        assertIs<Action.Navigate>(plain)
        assertEquals("restaurants in london", plain.argument)
    }

    @Test fun callsGoThroughTheAppNamed() {
        val mom = Action.CallInApp("com.whatsapp", "WhatsApp", 1, "Mom ❤", "+15550001")
        for (said in listOf("call mom on whatsapp", "whatsapp call mom", "make a call to mom with WhatsApp", "give mom a whatsapp call", "اتصل بأمي على الواتساب", "اتصل بأمي واتساب", "كلم امي عن طريق الواتس"))
            assertEquals(mom, planned(said), said)
        for (said in listOf("video call mom", "make a video call to mom", "call mom on video", "video call mom on whatsapp", "call mom on whatsapp video", "اتصل بأمي فيديو", "كلم امي بالفيديو على الواتساب", "مكالمة فيديو مع أمي", "اتصال فيديو بأمي", "اعمل مكالمة فيديو مع امي"))
            assertEquals(mom.copy(video = true), planned(said), said)
        // Which number only matters for a phone call; an app that isn't there is an answer.
        assertEquals(Action.CallInApp("org.telegram.messenger", "Telegram", 4, "Omar", null), planned("ring Omar on telegram"))
        assertEquals("app_not_found", (Planner(FakeDirectory().also { it.apps = englishPhone }, MutableClock()).plan(parser.parse("call mom on signal").single, Lang.En) as PlanResult.Answer).phrase.key)
        assertEquals("video_needs_app", (Planner(FakeDirectory().also { it.apps = emptyList() }, MutableClock()).plan(parser.parse("video call mom").single, Lang.En) as PlanResult.Answer).phrase.key)
        assertEquals(Action.PlaceCall("+15550001", "Mom ❤", speaker = true), planned("call mom on speaker"))
        assertEquals(Action.PlaceCall("+15550001", "Mom ❤"), planned("give mom a call"))
    }

    @Test fun messagesGoThroughTheAppNamed() {
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "Sara Ahmed", "+15550002", "hi", contactId = 2), planned("text Sara Ahmed on whatsapp saying hi"))
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "خالد", "+966500000002", "اني متأخر", contactId = 5), planned("ارسل لخالد على الواتس اني متأخر"))
        // Apps that pick the chat themselves need no number.
        assertEquals(Action.SendViaApp("org.telegram.messenger", "Telegram", "Lina", null, "hi", contactId = 6), planned("text Lina on telegram saying hi"))
        // WhatsApp opens chats by number: someone without one is an answer, not a guess.
        val dir = FakeDirectory().also { it.apps = englishPhone }
        val u = parser.parse("whatsapp Lina saying hi")
        assertEquals("whatsapp", (u.single as com.aura.core.assistant.nlu.Intent.Message).via)
        assertIs<PlanResult.Answer>(Planner(dir, MutableClock()).plan(u.single, u.lang))
        // Someone who is no contact, and a group, go by the name of their chat there.
        assertEquals(Action.SendViaApp("org.telegram.messenger", "Telegram", "Coach Pete", null, "hi"), planned("message Coach Pete on telegram: hi"))
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "the family group", null, "I'll be late"), planned("send a message to the family group on whatsapp saying I'll be late"))
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "my family group", null, "hello everyone"), planned("text my family group hello everyone"))
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "قروب العائلة", null, "انا وصلت"), planned("ارسل في قروب العائلة واتساب انا وصلت"))
        assertEquals(Action.SendViaApp("com.whatsapp", "WhatsApp", "مجموعة العائلة", null, "أنا وصلت"), planned("ارسل لمجموعة العائلة أنا وصلت"))
        assertEquals(Action.SendViaApp("org.telegram.messenger", "Telegram", "Omar", null, "I'm on my way", contactId = 4), planned("send I'm on my way to Omar on Telegram"))
        // Being on an app is something to say, not where to say it.
        assertEquals(Action.SendMessage("+15550002", "Sara Ahmed", "I'm on whatsapp"), planned("text Sara Ahmed I'm on whatsapp"))
        // "in the morning" is not an app: a plain SMS.
        assertIs<Action.SendMessage>(planned("text Sara Ahmed in the morning saying hi"))
    }
}
