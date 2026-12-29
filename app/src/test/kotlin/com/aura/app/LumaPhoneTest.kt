package com.aura.app

import android.Manifest
import android.app.AlarmManager
import android.app.AppOpsManager
import android.app.Application
import android.app.NotificationManager
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.media.AudioManager
import android.net.Uri
import android.os.Looper
import android.os.Process
import android.provider.AlarmClock
import android.provider.CalendarContract
import android.provider.ContactsContract
import android.provider.Settings
import androidx.test.core.app.ApplicationProvider
import com.aura.app.luma.InAppActions
import com.aura.app.luma.LumaPhone
import com.aura.core.assistant.El
import com.aura.core.assistant.FakeScreen
import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentTools
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.text.Lang
import com.aura.core.system.RowsProvider
import com.aura.core.system.agent.LumaNotebook
import com.aura.luma.ui.ChatItem
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.test.runTest
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowContentResolver
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * Luma working the phone for the user: writing and calling in chat apps the way those apps allow,
 * and her everyday tools on Android's own services.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LumaPhoneTest {
    private val context: Context get() = ApplicationProvider.getApplicationContext()
    private val app: Application get() = context as Application
    private val graph get() = context.auraGraph
    private val luma by lazy { LumaPhone(context, graph, { graph.config.current.luma }, lang = { Lang.En }) }

    /** Lines apps have added to contact 2 (Sara), and her addresses. */
    private var lines = emptyList<Map<String, Any?>>()
    private val contacts = RowsProvider { uri ->
        when {
            uri.path.orEmpty().startsWith("/data/emails") -> listOf(mapOf("contact_id" to 2L, "display_name" to "Sara Ahmed", "data1" to "sara@example.com", "starred" to 0))
            uri == ContactsContract.Data.CONTENT_URI -> lines
            else -> emptyList()
        }
    }

    private fun line(id: Long, type: String, number: String) = mapOf<String, Any?>("_id" to id, "mimetype" to type, "data1" to number)

    private fun idle() = shadowOf(Looper.getMainLooper()).idle()
    private fun started(): Intent = assertNotNull(shadowOf(app).nextStartedActivity, "an activity was started")

    private fun waitUntil(what: String, seen: () -> Any? = { null }, condition: () -> Boolean) {
        repeat(1_500) {
            idle()
            if (condition()) return
            Thread.sleep(10)
        }
        throw AssertionError("timed out waiting until $what; ${seen()}")
    }

    /** Puts an app on the phone that answers to each of [filters], and can be opened. */
    private fun install(pkg: String, vararg filters: IntentFilter) {
        val main = ComponentName(pkg, "$pkg.Main")
        shadowOf(context.packageManager).apply {
            addActivityIfNotPresent(main)
            for (f in filters.toList() + IntentFilter(Intent.ACTION_MAIN).apply { addCategory(Intent.CATEGORY_LAUNCHER) }) {
                f.addCategory(Intent.CATEGORY_DEFAULT)
                addIntentFilterForActivity(main, f)
            }
        }
    }

    private fun links(scheme: String, host: String? = null) = IntentFilter(Intent.ACTION_VIEW).apply { addDataScheme(scheme); if (host != null) addDataAuthority(host, null) }
    private fun shares() = IntentFilter(Intent.ACTION_SEND).apply { addDataType("text/plain") }
    private fun opensLine(type: String) = IntentFilter(Intent.ACTION_VIEW).apply { addDataScheme("content"); addDataType(type) }

    /** As in the app: the tool works on its own thread while the main one stays free for what needs it. */
    private fun tool(name: String, vararg args: Pair<String, Any>): ActionResult {
        val result = CoroutineScope(Dispatchers.IO).async { luma.host.run(call(name, *args)) }
        waitUntil("$name is done") { result.isCompleted }
        return runBlocking { result.await() }
    }
    private fun call(name: String, vararg args: Pair<String, Any>) = AgentCall(name, JsonObject(args.associate { (k, v) ->
        k to when (v) { is Number -> JsonPrimitive(v); is Boolean -> JsonPrimitive(v); else -> JsonPrimitive(v.toString()) }
    }))
    private fun said(r: ActionResult): String = assertIs<ActionResult.Done>(r, "$r").phrase?.args?.get("text").orEmpty()

    /** Whether Aura can tell which app is in front (usage access). */
    private fun canTell(yes: Boolean) = shadowOf(context.getSystemService(AppOpsManager::class.java)).setMode(
        AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), context.packageName, if (yes) AppOpsManager.MODE_ALLOWED else AppOpsManager.MODE_IGNORED,
    )

    @Before fun loaded() {
        canTell(false)
        ShadowContentResolver.registerProviderInternal(ContactsContract.AUTHORITY, contacts)
        shadowOf(app).grantPermissions(Manifest.permission.READ_CONTACTS, Manifest.permission.WRITE_CONTACTS)
        waitUntil("the configuration is loaded") { graph.config.isLoaded }
    }

    // ---- Messages in chat apps --------------------------------------------------------------- //

    private val hello = Action.SendViaApp(WHATSAPP, "WhatsApp", "Sara Ahmed", "+15550002", "hi & bye", contactId = 2)
    private fun whatsApp() = install(WHATSAPP, links("https", "api.whatsapp.com"), shares())

    @Test fun withoutAccessToTheScreenTheUserPressesSend() = runTest {
        whatsApp()
        val r = assertIs<ActionResult.Done>(luma.handler.execute(hello))
        assertEquals("message_written_app", r.phrase?.key, "not claimed as sent")
        val link = started()
        assertEquals("https://api.whatsapp.com/send?phone=15550002&text=hi+%26+bye", link.dataString)
        assertEquals(WHATSAPP, link.`package`)

        // A group has no number: the app's own share screen, where the user picks it.
        val group = assertIs<ActionResult.Done>(luma.handler.execute(Action.SendViaApp(WHATSAPP, "WhatsApp", "the family group", null, "I'll be late")))
        assertEquals("message_pick_chat", group.phrase?.key)
        assertEquals(Intent.ACTION_SEND to "I'll be late", started().let { it.action to it.getStringExtra(Intent.EXTRA_TEXT) })
    }

    @Test fun anAppAndroidDidNotLetHerOpenIsOneTapAway() = runTest {
        whatsApp()
        canTell(true)
        val r = assertIs<ActionResult.Failed>(luma.handler.execute(hello))
        assertEquals(FailReason.Blocked to "app_launch_blocked", r.reason to r.phrase?.key)
        val tap = shadowOf(context.getSystemService(NotificationManager::class.java)).allNotifications.single()
        assertEquals("https://api.whatsapp.com/send?phone=15550002&text=hi+%26+bye", shadowOf(tap.contentIntent).savedIntent.dataString, "the notification goes on where it stopped")
    }

    /** WhatsApp on screen: it opens the chat with whoever the last link was for, if [knows] them. */
    private inner class Chats(val knows: (String) -> String?, vararg val names: String) {
        val sent = ArrayList<Pair<String, String>>()
        private var open: String? = null
        private var written: String? = null
        private var seen: Intent? = null

        private fun follow() {
            val i = shadowOf(app).peekNextStartedActivity() ?: return
            if (i === seen) return
            seen = i
            shadowOf(app).nextStartedActivity
            val phone = i.data?.takeIf { it.isHierarchical }?.getQueryParameter("phone")
            when {
                phone != null -> { open = knows(phone); written = i.data!!.getQueryParameter("text")?.takeIf { open != null } }
                i.scheme == "content" -> { open = "Sara Ahmed"; written = null }
                else -> { open = null; written = null }
            }
        }

        val screen = FakeScreen(app = { follow(); WHATSAPP to "WhatsApp" }, title = { open ?: "WhatsApp" }, goBack = { open = null }) {
            open?.let { chat ->
                listOfNotNull(
                    El("Text", chat), El("Field", written ?: "Message", typed = written, hint = "Message", type = { t, _ -> written = t }),
                    written?.let { El("Button", "Send", tap = { sent += chat to it; written = null }) },
                )
            } ?: names.map { n -> El("Item", n, tap = { open = n }) }
        }
        val actions = InAppActions(context, graph.opener, screen, graph.contacts) { true }
    }

    @Test fun withTheScreenSheSendsItAndSaysSo() = runTest {
        whatsApp()
        val chats = Chats({ if (it == "15550002") "+1 555 0002" else null })
        val r = assertIs<ActionResult.Done>(chats.actions.send(hello))
        assertNull(r.phrase, "the planner's \"sent\" reply is used")
        assertEquals(listOf("+1 555 0002" to "hi & bye"), chats.sent)
    }

    @Test fun whenTheNumberIsNotThereTheChatIsFoundByNameOrTheContactsLine() = runTest {
        whatsApp()
        val byName = Chats({ null }, "Omar", "Sara Ahmed")
        assertIs<ActionResult.Done>(byName.actions.send(hello))
        assertEquals(listOf("Sara Ahmed" to "hi & bye"), byName.sent)

        // An app without links for numbers: the line it added to the contact opens the chat.
        install(SIGNAL, opensLine("vnd.android.cursor.item/vnd.$SIGNAL.contact"))
        lines = listOf(line(71, "vnd.android.cursor.item/vnd.$SIGNAL.contact", "+15550002"))
        val byLine = Chats({ null })
        val signal = object { val screen = FakeScreen(app = { SIGNAL to "Signal" }, title = byLine.screen.title, elements = { byLine.screen.app(); byLine.screen.elements() }) }.screen
        val r = InAppActions(context, graph.opener, signal, graph.contacts) { true }.send(hello.copy(packageName = SIGNAL, label = "Signal"))
        assertIs<ActionResult.Done>(r, "$r")
        assertEquals(listOf("Sara Ahmed" to "hi & bye"), byLine.sent)
    }

    @Test fun withNoChatToBeFoundNothingIsClaimed() = runTest {
        install(TELEGRAM)
        val nobody = Chats({ null }, "Omar")
        val telegram = FakeScreen(app = { nobody.screen.app(); TELEGRAM to "Telegram" }, title = { "Telegram" }, elements = nobody.screen.elements)
        val r = assertIs<ActionResult.Failed>(InAppActions(context, graph.opener, telegram, graph.contacts) { true }.send(Action.SendViaApp(TELEGRAM, "Telegram", "Lina", null, "hi", 6)))
        assertEquals("message_no_chat", r.phrase?.key)
        assertTrue(nobody.sent.isEmpty())
    }

    @Test fun appsTheUserKeepsLumaOutOfAreNotOperated() = runTest {
        whatsApp()
        val chats = Chats({ "Sara Ahmed" })
        val r = assertIs<ActionResult.Done>(InAppActions(context, graph.opener, chats.screen, graph.contacts) { it != WHATSAPP }.send(hello))
        assertEquals("message_written_app", r.phrase?.key)
        assertTrue(chats.sent.isEmpty() && chats.screen.done.isEmpty())
    }

    // ---- Calls in chat apps -------------------------------------------------------------------- //

    @Test fun aCallInAnAppGoesThroughTheLineItAddedToTheContact() = runTest {
        val voice = "vnd.android.cursor.item/vnd.com.whatsapp.voip.call"
        val video = "vnd.android.cursor.item/vnd.com.whatsapp.video.call"
        install(WHATSAPP, links("https", "api.whatsapp.com"), opensLine(voice), opensLine(video))
        val call = Action.CallInApp(WHATSAPP, "WhatsApp", 2, "Sara Ahmed", "+15550002")

        // Sara isn't on WhatsApp as far as her card says: the chat opens, and that is what is said.
        assertEquals("call_in_chat", assertIs<ActionResult.Done>(luma.handler.execute(call)).phrase?.key)
        assertEquals("https://api.whatsapp.com/send?phone=15550002", started().dataString)

        lines = listOf(line(41, voice, "19990000@s.whatsapp.net"), line(42, voice, "15550002@s.whatsapp.net"), line(43, video, "15550002@s.whatsapp.net"))
        assertNull(assertIs<ActionResult.Done>(luma.handler.execute(call)).phrase, "the planner's \"calling\" reply is used")
        val placed = started()
        assertEquals("content://com.android.contacts/data/42" to voice, placed.dataString to placed.type, "the line of the number that was asked for")
        assertIs<ActionResult.Done>(luma.handler.execute(call.copy(video = true)))
        assertEquals(video, started().type)

        // An app that knows nothing of her can't call her.
        install(TELEGRAM)
        val none = assertIs<ActionResult.Failed>(luma.handler.execute(call.copy(packageName = TELEGRAM, label = "Telegram")))
        assertEquals("call_app_not_there", none.phrase?.key)
    }

    // ---- The clock and directions ---------------------------------------------------------------- //

    @Test fun alarmsKeepTheirDaysAndDirectionsTheirApp() = runTest {
        install("com.example.clock", IntentFilter(AlarmClock.ACTION_SET_ALARM))
        assertIs<ActionResult.Done>(luma.handler.execute(Action.SetAlarm(7, 30, "Gym", days = "mon,wed,sun")))
        val alarm = started()
        assertEquals(listOf(1, 2, 4), alarm.getIntegerArrayListExtra(AlarmClock.EXTRA_DAYS)?.toList())
        assertEquals(7 to 30, alarm.getIntExtra(AlarmClock.EXTRA_HOUR, 0) to alarm.getIntExtra(AlarmClock.EXTRA_MINUTES, 0))

        install("com.waze", links("https", "waze.com"), links("geo"))
        assertIs<ActionResult.Done>(luma.handler.execute(Action.Directions("the airport", walking = false, packageName = "com.waze")))
        val way = started()
        assertEquals("com.waze" to "https://waze.com/ul?q=the%20airport&navigate=yes", way.`package` to way.dataString)
    }

    // ---- Everyday tools ------------------------------------------------------------------------------ //

    @Test fun remindersNotesAndListsAreKeptOnThePhone() {
        val r = tool("add_reminder", "text" to "call mom", "at" to "in 10 minutes")
        assertTrue(said(r).contains("call mom"), said(r))
        val alarms = shadowOf(context.getSystemService(AlarmManager::class.java))
        assertEquals(1, alarms.scheduledAlarms.size)
        assertTrue(runBlocking { assertNotNull((r as ActionResult.Done).undo).undo() })
        assertTrue(alarms.scheduledAlarms.isEmpty() && LumaNotebook(context).reminders().isEmpty())

        tool("add_to_list", "items" to "milk, bread")
        tool("add_to_list", "items" to "eggs")
        assertTrue(said(tool("show_list")).let { "milk" in it && "bread" in it && "eggs" in it })
        tool("remove_from_list", "item" to "bread")
        assertTrue("bread" !in said(tool("show_list")))
    }

    @Test fun volumeIsSetAndPutBack() {
        val audio = context.getSystemService(AudioManager::class.java)
        shadowOf(audio).setStreamMaxVolume(10)
        audio.setStreamVolume(AudioManager.STREAM_MUSIC, 3, 0)
        val r = tool("set_volume", "stream" to "media", "percent" to 80)
        assertTrue("80%" in said(r), said(r))
        assertEquals(8, audio.getStreamVolume(AudioManager.STREAM_MUSIC))
        runBlocking { (r as ActionResult.Done).undo!!.undo() }
        assertEquals(3, audio.getStreamVolume(AudioManager.STREAM_MUSIC))
    }

    @Test fun aSwitchAndroidKeepsForTheUserIsShownNotClaimed() {
        Settings.Global.putInt(context.contentResolver, Settings.Global.AIRPLANE_MODE_ON, 0)
        assertEquals(Risk.Sensitive, runBlocking { luma.host.preview(call("switch_setting", "setting" to "airplane_mode", "on" to true)) }.risk)
        val r = tool("switch_setting", "setting" to "airplane_mode", "on" to true)
        assertEquals(Settings.ACTION_AIRPLANE_MODE_SETTINGS, started().action)
        assertTrue("accessibility" in said(r).lowercase(), "says once what would let her do it herself: ${said(r)}")
        assertTrue("accessibility" !in said(tool("switch_setting", "setting" to "location", "on" to false)).lowercase())
    }

    @Test fun mailGoesToTheAddressOnTheContactsCard() {
        assertIs<ActionResult.Done>(tool("compose_email", "to" to "Sara", "subject" to "Report", "body" to "See attached & call me"))
        assertEquals("mailto:sara@example.com?subject=Report&body=See%20attached%20%26%20call%20me", started().dataString)
        // Someone without an address: the letter is started, and the user fills in who it is for.
        assertIs<ActionResult.Done>(tool("compose_email", "to" to "Khaled", "subject" to "Report"))
        assertEquals("mailto:?subject=Report", started().dataString)
    }

    @Test fun missingPermissionsAreNamedAndBrokenServicesDoNotTakeLumaDown() {
        // What a tool can't do without is asked for before it runs; what it makes do without, as it runs.
        assertEquals("calendar.read", Actions.capability(Action.Agent("list_events", JsonObject(emptyMap()), "", Risk.Safe, AgentTools.find("list_events")!!.capability)))
        assertEquals(CapabilityState.NeedsPermission, graph.capabilities.check("calendar.read"))
        assertEquals("notifications.read", assertIs<ActionResult.Failed>(tool("list_notifications")).capability)

        shadowOf(app).grantPermissions(Manifest.permission.READ_CALENDAR, Manifest.permission.WRITE_CALENDAR)
        graph.capabilities.refresh()
        ShadowContentResolver.registerProviderInternal(CalendarContract.AUTHORITY, RowsProvider { error("the calendar app was closed") })
        val broken = assertIs<ActionResult.Failed>(tool("list_events", "when" to "today"))
        assertEquals(FailReason.Error to "the calendar app was closed", broken.reason to broken.output)
    }

    @Test fun textIsCopiedAndTheWebOpensOnlyWebAddresses() {
        tool("copy_text", "text" to "orange-42")
        assertEquals("orange-42", context.getSystemService(ClipboardManager::class.java).primaryClip?.getItemAt(0)?.text.toString())
        assertTrue("orange-42" in assertIs<ActionResult.Done>(tool("read_clipboard")).output.orEmpty())
        assertIs<ActionResult.Done>(tool("open_url", "url" to "example.com/a"))
        assertEquals(Uri.parse("https://example.com/a"), started().data)
        assertIs<ActionResult.Failed>(tool("open_url", "url" to "tel://911"))
        assertNull(shadowOf(app).nextStartedActivity)
    }

    // ---- From the chat ---------------------------------------------------------------------------------- //

    @Test fun plainRequestsNeedNoModel() {
        val session = graph.luma.session
        fun ask(text: String, answer: (String) -> Boolean) {
            val before = session.items.value.size
            session.send(text)
            waitUntil("Luma answers \"$text\"", { session.items.value.drop(before) }) { session.items.value.drop(before).filterIsInstance<ChatItem.Luma>().any { answer(it.text) } }
        }
        ask("remind me to water the plants tomorrow at 9") { "water the plants" in it }
        assertEquals("water the plants", LumaNotebook(context).reminders().single().text)
        ask("what are my reminders?") { "water the plants" in it }
        ask("ذكرني أشرب ماء كل ساعتين") { "أشرب ماء" in it }
        ask("how much is 15% of 240?") { "36" in it }
        ask("add milk and eggs to my shopping list") { "milk" in it }
        ask("شو على قائمة التسوق؟") { "milk" in it && "eggs" in it }
    }

    private companion object {
        const val WHATSAPP = "com.whatsapp"
        const val SIGNAL = "org.thoughtcrime.securesms"
        const val TELEGRAM = "org.telegram.messenger"
    }
}
