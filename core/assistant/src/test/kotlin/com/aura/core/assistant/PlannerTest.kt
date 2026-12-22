package com.aura.core.assistant

import com.aura.core.assistant.device.Lookup
import com.aura.core.assistant.device.NetworkKind
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.nlu.StatusTopic
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Pending
import com.aura.core.assistant.plan.PlanResult
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.plan.Resolution
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.reply.Phrases
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.SpeakingStyle
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertTrue

class PlannerTest {
    private val clock = MutableClock()
    private val dir = FakeDirectory()
    private val parser = IntentParser()
    private val planner = Planner(dir, clock)

    private fun plan(text: String): PlanResult {
        val u = parser.parse(text)
        return planner.plan(u.single, u.lang)
    }

    private fun step(text: String): PlannedStep {
        val r = plan(text)
        assertIs<PlanResult.Steps>(r, "$text → $r")
        return r.steps.single()
    }

    private fun answerKey(text: String): String {
        val r = plan(text)
        assertIs<PlanResult.Answer>(r, "$text → $r")
        return r.phrase.key
    }

    @Test
    fun appsResolveByNameAliasAndTypo() {
        assertEquals(Action.OpenApp("com.whatsapp", "WhatsApp"), step("open whatsapp").action)
        assertEquals("com.sec.android.app.camera", (step("افتح الكاميرا").action as Action.OpenApp).packageName)
        assertEquals("com.sec.android.gallery3d", (Resolvers.resolveApp("photos", dir.apps) as Resolution.Found).item.packageName)
        // A name that sounds the same opens; a typo that only looks close is offered as "did you mean".
        assertEquals("com.whatsapp", (step("open watsap").action as Action.OpenApp).packageName)
        val typo = plan("open whatsapq")
        assertIs<PlanResult.Clarify>(typo)
        assertEquals(listOf("WhatsApp"), typo.options)
        assertEquals("com.whatsapp", (planner.resume(typo.pending, "yes the first", Lang.En) as PlanResult.Steps).steps.single().let { (it.action as Action.OpenApp).packageName })
        assertEquals("app_not_found", answerKey("open qqqzzzxx"))
    }

    @Test
    fun callsResolveRelationsAndArabicPrepositions() {
        val mom = step("call mom")
        assertEquals(Action.PlaceCall("+15550001", "Mom ❤"), mom.action)
        assertEquals(Risk.Sensitive, mom.risk)
        assertEquals("confirm_call", mom.confirm?.key)
        // "بأمي" carries an attached preposition and is a relation word matching "Mom ❤".
        assertEquals(Action.PlaceCall("+15550001", "Mom ❤"), step("اتصل بأمي").action)
        assertEquals(Action.PlaceCall("+966500000002", "خالد"), step("اتصل بخالد").action)
        // A spoken number is dialled as is.
        assertEquals(Action.PlaceCall("0551234567", "0551234567"), step("call 0551234567").action)
        // A primary number wins over the others.
        assertEquals("+15550008", (step("call john smith").action as Action.PlaceCall).number)
        assertEquals("contact_no_number", answerKey("call lina"))
        assertEquals("contact_not_found", answerKey("call zebedee"))
    }

    @Test
    fun ambiguityBecomesAQuestion() {
        val r = plan("call sara")
        assertIs<PlanResult.Clarify>(r)
        assertEquals(2, r.options.size)
        assertTrue(r.options.all { it.startsWith("Sara") })
        val chosen = planner.resume(r.pending, "the second one", Lang.En)
        assertIs<PlanResult.Steps>(chosen)
        assertEquals(r.options[1], (chosen.steps.single().action as Action.PlaceCall).displayName)
        // Arabic ordinal and tap selection.
        assertEquals(r.options[0], ((planner.resume(r.pending, "الأول", Lang.Ar) as PlanResult.Steps).steps.single().action as Action.PlaceCall).displayName)
        assertEquals(r.options[1], ((planner.choose(r.pending, 1, Lang.En) as PlanResult.Steps).steps.single().action as Action.PlaceCall).displayName)

        val numbers = plan("call omar")
        assertIs<PlanResult.Clarify>(numbers)
        assertIs<Pending.PickNumber>(numbers.pending)
        assertEquals("+15550005", ((planner.resume(numbers.pending, "work", Lang.En) as PlanResult.Steps).steps.single().action as Action.PlaceCall).number)
        assertEquals("+15550004", ((planner.resume(numbers.pending, "الجوال", Lang.Ar) as PlanResult.Steps).steps.single().action as Action.PlaceCall).number)
        assertEquals(null, planner.resume(numbers.pending, "banana", Lang.En))
    }

    @Test
    fun messagesAskForMissingPartsAndKeepExactText() {
        val full = step("text Sara Ahmed saying I'm on my way!")
        assertEquals(Action.SendMessage("+15550002", "Sara Ahmed", "I'm on my way!"), full.action)
        assertEquals(Risk.Sensitive, full.risk)

        val noBody = plan("message omar")
        assertIs<PlanResult.Clarify>(noBody) // which number first
        val afterNumber = planner.resume(noBody.pending, "mobile", Lang.En)
        assertIs<PlanResult.Clarify>(afterNumber)
        assertIs<Pending.MessageBody>(afterNumber.pending)
        val sent = planner.resume(afterNumber.pending, "Running 10 min late, sorry", Lang.En)
        assertEquals(Action.SendMessage("+15550004", "Omar", "Running 10 min late, sorry"), (sent as PlanResult.Steps).steps.single().action)

        val arabic = step("ارسل رسالة إلى خالد تقول سأصل بعد ساعة.")
        assertEquals(Action.SendMessage("+966500000002", "خالد", "سأصل بعد ساعة."), arabic.action)
    }

    @Test
    fun contactsPermissionIsReportedNotGuessed() {
        dir.contacts = Lookup.PermissionMissing("contacts.read")
        assertEquals("contacts_permission", answerKey("call mom"))
    }

    @Test
    fun deletionIsNarrowedPreciseAndSensitive() {
        assertEquals("delete_too_broad", (planner.plan(Intent.DeleteFiles(null, com.aura.core.assistant.nlu.FileKind.Any, null), Lang.En) as PlanResult.Answer).phrase.key)
        val del = step("delete screenshots from yesterday")
        val action = del.action as Action.DeleteFiles
        // Only yesterday's screenshots: not the camera photo, not today's screenshot.
        assertEquals(
            listOf(
                "/storage/emulated/0/Pictures/Screenshots/Screenshot_20261217-101500.png",
                "/storage/emulated/0/Pictures/Screenshots/Screenshot_20261217-201500.png",
            ),
            action.paths,
        )
        assertEquals(2_000_000L, action.totalBytes)
        assertEquals(Risk.Sensitive, del.risk)
        assertEquals("Delete 2 screenshots from yesterday (1.9 MB)? They'll be moved to the trash where possible.", Phrases.render(del.confirm!!, Lang.En, SpeakingStyle.Calm))
        // Yesterday = [midnight yesterday, midnight today) in the device zone.
        val q = dir.fileQueries.last()
        assertEquals(BASE_MS - 10 * HOUR - 30 * 60_000 - 24 * HOUR, q.modifiedAfterMs)
        assertEquals(BASE_MS - 10 * HOUR - 30 * 60_000, q.modifiedBeforeMs)

        planner.maxDeleteFiles = 1
        assertEquals("delete_too_many", answerKey("delete screenshots from yesterday"))
        dir.filesAllowed = false
        assertEquals("permission_needed", answerKey("delete screenshots from yesterday"))
    }

    @Test
    fun findFilesCountsWithoutListing() {
        val find = step("find my photos from yesterday")
        assertEquals("files_found", find.announce?.key)
        assertEquals("3", find.announce?.args?.get("count"))
        assertEquals(Risk.Safe, find.risk)
    }

    @Test
    fun statusUsesRealReadingsOnly() {
        fun say(topic: StatusTopic, lang: Lang = Lang.En): String {
            val r = planner.plan(Intent.Status(topic), lang) as PlanResult.Answer
            return Phrases.render(r.phrase, lang, SpeakingStyle.Calm)
        }
        assertEquals("Battery is at 76% and charging — about 42 minutes until full.", say(StatusTopic.Battery))
        assertEquals("You have 100 GB free of 512 GB.", say(StatusTopic.Storage))
        // CPU load is not readable by apps on modern Android: say so instead of inventing a number.
        assertTrue(say(StatusTopic.Cpu).startsWith("Android doesn't let apps read overall CPU load"))
        assertEquals("You're connected via Wi-Fi.", say(StatusTopic.Network))
        assertTrue(say(StatusTopic.Battery, Lang.Ar).startsWith("البطارية 76% وتشحن"))
        dir.snapshot = dir.snapshot.copy(batteryTempC = null, network = NetworkKind.None)
        assertEquals("This device doesn't report its temperature.", say(StatusTopic.Temperature))
        assertEquals("You're offline right now.", say(StatusTopic.Network))
    }

    @Test
    fun themesTimersAndSmallTalk() {
        assertEquals(Action.ApplyTheme("aura.obsidian", "Aura Obsidian"), step("switch theme to obsidian").action)
        assertEquals(Risk.Undoable, step("switch theme to obsidian").risk)
        assertEquals("aura.aurora", (step("غير الثيم الى الشفق").action as Action.ApplyTheme).themeId)
        assertEquals("theme_not_found", answerKey("switch theme to banana"))
        val timer = step("set a timer for 10 minutes")
        assertEquals(Action.SetTimer(600), timer.action)
        assertEquals("Timer set for 10 minutes.", Phrases.render(timer.done!!, Lang.En, SpeakingStyle.Calm))
        assertEquals("تم ضبط المؤقت لمدة 10 دقائق.", Phrases.render(step("اضبط مؤقت 10 دقائق").done!!, Lang.Ar, SpeakingStyle.Calm))
        assertEquals("time_now", answerKey("what time is it"))
        assertEquals("It's 10:30 AM.", Phrases.render((plan("what time is it") as PlanResult.Answer).phrase, Lang.En, SpeakingStyle.Calm))
        assertEquals("Today is Friday, December 18, 2026.", Phrases.render((plan("what's the date") as PlanResult.Answer).phrase, Lang.En, SpeakingStyle.Calm))
        assertEquals(Action.EndTask("com.spotify.music", "Spotify"), step("close spotify").action)
        val force = step("force stop chrome")
        assertEquals(Action.ForceStop("com.android.chrome", "Chrome"), force.action)
        assertEquals(Risk.Sensitive, force.risk)
    }
}
