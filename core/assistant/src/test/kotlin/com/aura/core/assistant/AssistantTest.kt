package com.aura.core.assistant

import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.proactive.DeviceSignal
import com.aura.core.assistant.proactive.ProactivePolicy
import com.aura.core.assistant.provider.AssistantProvider
import com.aura.core.assistant.provider.ContextSharing
import com.aura.core.assistant.provider.ExchangeItem
import com.aura.core.assistant.provider.ProviderRequest
import com.aura.core.assistant.provider.ProviderResponse
import com.aura.core.assistant.provider.ToolBridge
import com.aura.core.assistant.provider.ToolCall
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.AiProviderPrefs
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.config.ProviderKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class FakeProvider(vararg steps: (ProviderRequest) -> ProviderResponse) : AssistantProvider {
    private val script = steps.toMutableList()
    val requests = mutableListOf<ProviderRequest>()

    override suspend fun respond(request: ProviderRequest): ProviderResponse {
        requests += request
        return script.removeAt(0)(request)
    }
}

@OptIn(ExperimentalCoroutinesApi::class)
class AssistantTest {

    private class Harness(scope: CoroutineScope, provider: AssistantProvider? = null, var prefs: LumaPrefs = LumaPrefs()) {
        val clock = MutableClock()
        val dir = FakeDirectory()
        val handler = RecordingHandler()
        val ledger = AuthorizationLedger(clock)
        val out = mutableListOf<AssistantOutput>()
        val assistant = Assistant(
            IntentParser(), Planner(dir, clock), TaskRunner(handler, ledger), ledger, scope, clock,
            prefs = { prefs }, providerFor = { provider }, listener = { out += it },
        )

        fun said() = out.filterIsInstance<AssistantOutput.Say>().map { it.text }
        fun approvals() = out.filterIsInstance<AssistantOutput.ApprovalNeeded>()
    }

    private fun TestScope.harness(provider: AssistantProvider? = null, prefs: LumaPrefs = LumaPrefs()) = Harness(backgroundScope, provider, prefs)

    private fun TestScope.say(h: Harness, text: String) {
        h.assistant.submit(text)
        runCurrent()
    }

    private fun args(vararg pairs: Pair<String, Any>): JsonObject = buildJsonObject {
        for ((k, v) in pairs) when (v) {
            is Int -> put(k, v)
            is Boolean -> put(k, v)
            else -> put(k, v.toString())
        }
    }

    @Test
    fun opensAppsAndNarratesInTheUsersLanguage() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        say(h, "open whatsapp")
        assertEquals(listOf<Action>(Action.OpenApp("com.whatsapp", "WhatsApp")), h.handler.executed)
        assertTrue("Opening WhatsApp!" in h.said(), h.said().toString())
        say(h, "افتح واتساب")
        assertEquals(Lang.Ar, h.out.filterIsInstance<AssistantOutput.Say>().last().lang)
        assertTrue("أفتح WhatsApp!" in h.said(), h.said().toString())
    }

    @Test
    fun messagesNeedApprovalAndSendTheExactText() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        say(h, "text Sara Ahmed saying I'm on my way!")
        val card = h.approvals().single()
        assertTrue(card.voiceAllowed)
        assertEquals("Send \"I'm on my way!\" to Sara Ahmed?", card.text)
        assertTrue(h.handler.executed.isEmpty(), "nothing is sent before approval")
        say(h, "yes")
        assertEquals(listOf<Action>(Action.SendMessage("+15550002", "Sara Ahmed", "I'm on my way!")), h.handler.executed)
        assertTrue(h.said().any { it.contains("on its way to Sara Ahmed") }, h.said().toString())
    }

    @Test
    fun deletionsRequireATapEvenAfterSayingYes() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        say(h, "delete screenshots from yesterday")
        val card = h.approvals().single()
        assertFalse(card.voiceAllowed)
        say(h, "yes")
        assertTrue(h.handler.executed.isEmpty())
        assertTrue("For your safety, please tap Approve on the card." in h.said())
        assertTrue(h.assistant.approve(card.request.id))
        runCurrent()
        assertIs<Action.DeleteFiles>(h.handler.executed.single())
        assertTrue(h.said().any { it.startsWith("Deleted 2 screenshots") }, h.said().toString())
    }

    @Test
    fun ambiguousContactIsChosenThenDeclined() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        say(h, "call sara")
        val options = h.out.filterIsInstance<AssistantOutput.Options>().single()
        assertEquals(2, options.options.size)
        h.assistant.choose(0)
        runCurrent()
        assertEquals(1, h.approvals().size)
        say(h, "no")
        assertTrue(h.handler.executed.isEmpty())
        assertTrue("Okay, I won't do that." in h.said(), h.said().toString())
    }

    @Test
    fun compoundCommandsRunInOrderAndUndoWorks() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        say(h, "open camera then set a timer for 5 minutes")
        assertEquals(listOf(Action.OpenApp("com.sec.android.app.camera", "Camera"), Action.SetTimer(300)), h.handler.executed)
        assertTrue("All done!" in h.said(), h.said().toString())

        var reverted = false
        h.handler.respond = { if (it is Action.ApplyTheme) ActionResult.Done(undo = UndoHandle { reverted = true; true }) else ActionResult.Done() }
        say(h, "switch theme to obsidian")
        say(h, "undo")
        assertTrue(reverted)
        assertTrue("Undone — back to how it was." in h.said())
        say(h, "undo")
        assertTrue("There's nothing to undo." in h.said())
    }

    @Test
    fun unknownRequestsStayLocalWithoutConsent() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider({ ProviderResponse.Reply("should not be asked") })
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = false)))
        say(h, "why is the sky blue?")
        assertTrue(provider.requests.isEmpty(), "no consent, no external request")
        assertTrue(h.said().single().startsWith("I can only handle device commands offline"))
    }

    @Test
    fun providerToolCallsGoThroughThePlanner() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider(
            { ProviderResponse.Reply("", listOf(ToolCall("c1", "set_timer", args("seconds" to 120, "label" to "tea")))) },
            { req ->
                val result = (req.exchange.last() as ExchangeItem.Results).results.single()
                assertEquals("c1", result.callId)
                assertTrue(result.content.startsWith("done:"), result.content)
                ProviderResponse.Reply("Your tea timer is running.")
            },
        )
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = true)))
        say(h, "brew me some tea and remind me when it's ready")
        assertEquals(listOf<Action>(Action.SetTimer(120, "tea")), h.handler.executed)
        assertEquals(2, provider.requests.size)
        assertEquals(ToolBridge.specs.map { it.name }, provider.requests.first().tools.map { it.name })
        assertTrue("Your tea timer is running." in h.said())
        val thinking = h.out.filterIsInstance<AssistantOutput.Thinking>().map { it.active }
        assertEquals(listOf(true, false), thinking)
    }

    @Test
    fun providerCannotBypassApproval() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider(
            { ProviderResponse.Reply("", listOf(ToolCall("c1", "send_message", args("who" to "Sara Ahmed", "body" to "hi")))) },
            { req ->
                assertEquals("declined by the user", (req.exchange.last() as ExchangeItem.Results).results.single().content)
                ProviderResponse.Reply("Okay, I won't send it.")
            },
        )
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = true)))
        say(h, "let sara know hi from me somehow")
        val card = h.approvals().single()
        assertTrue(h.handler.executed.isEmpty())
        h.assistant.deny(card.request.id)
        runCurrent()
        assertTrue(h.handler.executed.isEmpty())
        assertTrue("Okay, I won't send it." in h.said(), h.said().toString())
        // Deleting files is never offered to an external model.
        assertNull(ToolBridge.specs.firstOrNull { it.name.contains("delete") })
    }

    @Test
    fun providerClarificationsAreAskedOnTheDevice() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider({ ProviderResponse.Reply("", listOf(ToolCall("c1", "call_contact", args("who" to "sara")))) })
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = true)))
        say(h, "my gym buddy needs to hear from me")
        assertEquals(1, provider.requests.size)
        assertEquals(2, h.out.filterIsInstance<AssistantOutput.Options>().single().options.size)
        h.assistant.choose(1)
        runCurrent()
        assertEquals(1, h.approvals().size)
    }

    @Test
    fun deviceStatusIsOnlySharedWithConsent() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider(
            { ProviderResponse.Reply("", listOf(ToolCall("c1", "device_status", args("topic" to "Battery")))) },
            { req ->
                assertTrue((req.exchange.last() as ExchangeItem.Results).results.single().content.startsWith("not shared"))
                ProviderResponse.Reply("I can't see that.")
            },
        )
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = true, shareDeviceStatus = false)))
        say(h, "will this thing survive my road trip")
        assertEquals(2, provider.requests.size)

        val snapshot = h.dir.snapshot
        val none = ContextSharing.build(AiProviderPrefs(shareDeviceStatus = false, shareAppNames = false), Lang.En, "10:30", snapshot, h.dir.apps, listOf("Sara: hi"))
        assertNull(none.deviceStatus)
        assertNull(none.installedApps)
        assertNull(none.recentNotifications)
        val defaults = ContextSharing.build(AiProviderPrefs(), Lang.En, "10:30", snapshot, h.dir.apps, listOf("Sara: hi"))
        assertNotNull(defaults.deviceStatus)
        assertTrue("WhatsApp" in defaults.installedApps!!)
        assertNull(defaults.recentNotifications, "notifications are not shared by default")
    }

    @Test
    fun providerFailuresFallBackGracefully() = runTest(UnconfinedTestDispatcher()) {
        val provider = FakeProvider({ throw java.io.IOException("offline") }, { ProviderResponse.Refused() })
        val h = harness(provider, LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.Claude, consentGiven = true)))
        say(h, "write me a poem about rain")
        assertTrue(h.said().last().startsWith("I couldn't reach the AI service"))
        say(h, "write me another poem about snow")
        assertEquals("I can't help with that request.", h.said().last())
        // Local commands keep working.
        say(h, "open maps")
        assertEquals(Action.OpenApp("com.google.android.apps.maps", "Maps"), h.handler.executed.single())
    }

    @Test
    fun proactiveSuggestionsCanBeAccepted() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        val policy = ProactivePolicy(h.clock)
        val decision = assertNotNull(policy.onSignal(DeviceSignal.Battery(14, charging = false, tempC = 30f)))
        h.assistant.present(decision)
        assertIs<AssistantOutput.Proactive>(h.out.last())
        say(h, "yes")
        assertEquals(listOf<Action>(Action.SetPerformance(PerformanceProfile.Economy)), h.handler.executed)
        // Without an offer, "yes" is just acknowledged.
        say(h, "yes")
        assertEquals(1, h.handler.executed.size)
        assertEquals(AuraDestination.TaskManager, (policyMemorySuggestion(h).suggestion as Action.Navigate).destination)
    }

    @Test
    fun buttonsAcceptOffersAndUndoLikeTheirSpokenForms() = runTest(UnconfinedTestDispatcher()) {
        val h = harness()
        // Accepting an offer runs exactly the suggested action, once.
        h.assistant.present(assertNotNull(ProactivePolicy(h.clock).onSignal(DeviceSignal.Battery(14, charging = false, tempC = 30f))))
        h.assistant.acceptOffer()
        runCurrent()
        assertEquals(listOf<Action>(Action.SetPerformance(PerformanceProfile.Economy)), h.handler.executed)
        h.assistant.acceptOffer()
        runCurrent()
        assertEquals(1, h.handler.executed.size, "an offer is used up once accepted")

        // An offer goes stale after two minutes.
        h.assistant.present(assertNotNull(ProactivePolicy(h.clock).onSignal(DeviceSignal.Battery(14, charging = false, tempC = 30f))))
        h.clock.ms += 121_000
        h.assistant.acceptOffer()
        runCurrent()
        assertEquals(1, h.handler.executed.size)

        var reverted = false
        h.handler.respond = { if (it is Action.SetDarkMode) ActionResult.Done(undo = UndoHandle { reverted = true; true }) else ActionResult.Done() }
        say(h, "turn on dark mode")
        h.assistant.undo()
        runCurrent()
        assertTrue(reverted)
        h.assistant.undo()
        runCurrent()
        assertTrue("There's nothing to undo." in h.said())
    }

    private fun policyMemorySuggestion(h: Harness) = ProactivePolicy(h.clock).onSignal(DeviceSignal.Memory(95))!!
}
