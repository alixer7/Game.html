package com.aura.luma.ui

import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.auth.ApprovalRequest
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.exec.UndoHandle
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactiveDecision
import com.aura.core.assistant.proactive.Severity
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runTest
import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class FakeBrain : LumaBrain {
    val calls = mutableListOf<String>()
    override fun submit(text: String) { calls += "submit:$text" }
    override fun choose(index: Int) { calls += "choose:$index" }
    override fun approve(requestId: String): Boolean { calls += "approve:$requestId"; return true }
    override fun deny(requestId: String): Boolean { calls += "deny:$requestId"; return true }
    override fun acceptOffer() { calls += "offer" }
    override fun undo() { calls += "undo" }
    override fun cancel() { calls += "cancel" }
}

class FakeVoice : SpeechOutput {
    var hasVoice = true
    val spoken = mutableListOf<String>()
    private val listeners = ArrayDeque<SpeechOutput.Listener>()
    var stops = 0

    override fun speak(text: String, lang: Lang, rate: Float, pitch: Float, listener: SpeechOutput.Listener): Boolean {
        if (!hasVoice) return false
        spoken += text
        listeners.addLast(listener)
        return true
    }

    override fun stop() { stops++ }

    /** The engine finished the oldest sentence. */
    fun finish() = listeners.removeFirst().onDone()
}

class FakeEars : SpeechInput {
    override var available = true
    var listener: SpeechInput.Listener? = null
    var starts = 0
    var stops = 0
    var cancels = 0
    override fun start(lang: Lang?, listener: SpeechInput.Listener) { starts++; this.listener = listener }
    override fun stop() { stops++ }
    override fun cancel() { cancels++ }
}

@OptIn(ExperimentalCoroutinesApi::class)
class LumaSessionTest {
    private class Harness(scope: TestScope, val prefs: LumaPrefs = LumaPrefs()) {
        val brain = FakeBrain()
        val voice = FakeVoice()
        val ears = FakeEars()
        val session = LumaSession(scope, LumaPuppet(), voice, ears, { prefs }, now = { 1_000L }).also { it.brain = brain }
        val items get() = session.items.value
    }

    private fun say(text: String, emotion: Emotion = Emotion.Neutral, lang: Lang = Lang.En) = AssistantOutput.Say(text, lang, emotion)

    private fun request(id: String, action: Action, voice: Boolean) =
        ApprovalRequest(id, action, Actions.fingerprint(action), Phrase("confirm_generic"), voice, createdAtMs = 0, expiresAtMs = 120_000)

    @Test fun typedRequestsAndRepliesBecomeChatItems() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val release = h.session.appear(Surface.Page)
        h.session.send("   ")
        h.session.send("  open camera ")
        assertEquals(listOf("submit:open camera"), h.brain.calls)
        h.session.onOutput(say("Opening Camera.", Emotion.Happy))
        val user = assertIs<ChatItem.User>(h.items[0])
        assertEquals("open camera", user.text)
        assertFalse(user.spoken)
        assertEquals("Opening Camera.", assertIs<ChatItem.Luma>(h.items[1]).text)
        // Her page is open, so the reply is spoken.
        assertEquals(listOf("Opening Camera."), h.voice.spoken)
        assertEquals("Opening Camera.", h.session.lastLine.value)
        release()
    }

    @Test fun sentencesAreSpokenOneAtATime() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Page)
        h.session.onOutput(say("One."))
        h.session.onOutput(say("Two."))
        assertEquals(listOf("One."), h.voice.spoken)
        h.voice.finish()
        assertEquals(listOf("One.", "Two."), h.voice.spoken)
        h.voice.finish()
        assertEquals(2, h.voice.spoken.size)
    }

    @Test fun nothingIsSpokenWithVoiceOffOrNowhereToBeSeen() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this, LumaPrefs(voice = false))
        // No surface: the reply is recorded (and shown later) but neither voiced nor animated.
        h.session.onOutput(say("Hello."))
        assertTrue(h.voice.spoken.isEmpty())
        assertEquals("Hello.", assertIs<ChatItem.Luma>(h.items.single()).text)
        h.session.appear(Surface.Page)
        h.session.onOutput(say("Still quiet."))
        assertTrue(h.voice.spoken.isEmpty())
        // A widget alone never speaks.
        val h2 = Harness(this)
        h2.session.appear(Surface.Widget)
        h2.session.onOutput(say("Quiet widget."))
        assertTrue(h2.voice.spoken.isEmpty())
    }

    @Test fun leavingTheLastSurfaceStopsSpeechAndHidesLuma() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val release = h.session.appear(Surface.Page)
        assertFalse(h.session.puppet.hidden)
        h.session.onOutput(say("A long answer."))
        release()
        assertEquals(1, h.voice.stops)
        assertTrue(h.session.puppet.hidden)
        // A late callback for the dropped sentence changes nothing.
        h.voice.finish()
        assertEquals(1, h.voice.spoken.size)
    }

    @Test fun approvalCardsTakeOneDecision() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val bubbles = mutableListOf<Bubble>()
        val collector = launch { h.session.bubbles.toList(bubbles) }
        val call = Action.PlaceCall("+15551234567", "Sara")
        h.session.onOutput(AssistantOutput.ApprovalNeeded(request("r1", call, voice = true), "Call Sara (+15551234567)?", voiceAllowed = true))
        // The assistant also says the prompt; it is already on the card.
        h.session.onOutput(say("Call Sara (+15551234567)?", Emotion.Curious))
        val card = assertIs<ChatItem.Approval>(h.items.single())
        assertEquals(call, card.action)
        assertTrue(card.voiceAllowed)
        assertEquals(120_000, card.expiresAtMs)
        // Nobody was looking: the floating assistant gets a bubble and a badge.
        assertEquals(1, h.session.unseen.value)
        assertTrue(bubbles.single().approval)

        h.session.approve(card.id)
        assertEquals(listOf("approve:r1"), h.brain.calls)
        h.session.onOutput(AssistantOutput.ApprovalClosed("r1", Decision.Approved))
        assertEquals(Decision.Approved, assertIs<ChatItem.Approval>(h.items.single()).decision)
        h.session.approve(card.id)
        h.session.deny(card.id)
        assertEquals(listOf("approve:r1"), h.brain.calls)
        collector.cancel()
    }

    @Test fun questionsTurnIntoTappableOptions() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Page)
        h.session.onOutput(say("Which one: Sara Ali or Sara Omar?", Emotion.Curious))
        h.session.onOutput(AssistantOutput.Options("Which one: Sara Ali or Sara Omar?", listOf("Sara Ali", "Sara Omar")))
        val q = assertIs<ChatItem.Question>(h.items.single())
        assertEquals(listOf("Sara Ali", "Sara Omar"), q.options)
        h.session.choose(q.id, 1)
        h.session.choose(q.id, 0)
        assertEquals(listOf("choose:1"), h.brain.calls)
        val answered = assertIs<ChatItem.Question>(h.items[0])
        assertEquals(1, answered.chosen)
        assertTrue(answered.closed)
        assertEquals("Sara Omar", assertIs<ChatItem.User>(h.items[1]).text)
    }

    @Test fun typingClosesAnOpenQuestion() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.onOutput(AssistantOutput.Options("Which app?", listOf("Maps", "Mail")))
        h.session.send("never mind")
        assertTrue(assertIs<ChatItem.Question>(h.items[0]).closed)
    }

    @Test fun multiStepTasksShowProgressAndMissingPermissions() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val steps = listOf(PlannedStep(Action.OpenApp("com.maps", "Maps")), PlannedStep(Action.ShowContact(7, "Sara")))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t", steps)))
        assertTrue(h.session.busy.value)
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepStarted("t", 0, steps[0])))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepDone("t", 0, steps[0], ActionResult.Done())))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepStarted("t", 1, steps[1])))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepFailed("t", 1, steps[1], ActionResult.Failed(FailReason.PermissionMissing, capability = "contacts.read"))))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Finished("t", 1, 2)))

        val task = h.items.filterIsInstance<ChatItem.Task>().single()
        assertEquals(listOf(StepStatus.Done, StepStatus.Failed), task.steps.map { it.status })
        assertEquals(FailReason.PermissionMissing, task.steps[1].reason)
        assertTrue(task.finished)
        assertEquals(1, task.completed)
        assertFalse(h.session.busy.value)

        val permission = h.items.filterIsInstance<ChatItem.Permission>().single()
        assertEquals("contacts.read", permission.capability)
        h.session.permissionGranted("contacts.read")
        assertTrue(h.items.filterIsInstance<ChatItem.Permission>().single().granted)
    }

    @Test fun oneStepTasksAreToldByTheReplyAlone() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val step = PlannedStep(Action.SetTimer(600))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t", listOf(step))))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepDone("t", 0, step, ActionResult.Done())))
        h.session.onOutput(say("Timer set for 10 minutes."))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Finished("t", 1, 1)))
        assertTrue(h.items.none { it is ChatItem.Task })
        assertEquals("Timer set for 10 minutes.", assertIs<ChatItem.Luma>(h.items.single()).text)
    }

    @Test fun undoableChangesOfferUndoOnce() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val step = PlannedStep(Action.SetDarkMode(true))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t", listOf(step))))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.StepDone("t", 0, step, ActionResult.Done(undo = UndoHandle { true }))))
        h.session.onOutput(say("Dark mode is now on."))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Finished("t", 1, 1)))
        assertTrue(assertIs<ChatItem.Luma>(h.items.single()).undo)
        h.session.undo()
        h.session.undo()
        assertEquals(listOf("undo"), h.brain.calls)
        assertFalse(assertIs<ChatItem.Luma>(h.items.single()).undo)

        // A new task forgets the previous change's Undo.
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t2", listOf(step))))
        h.session.undo()
        assertEquals(listOf("undo"), h.brain.calls)
    }

    @Test fun proactiveNoticesWaitForTheUserAndOfferHelpOnce() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val bubbles = mutableListOf<Bubble>()
        val collector = launch { h.session.bubbles.toList(bubbles) }
        val decision = ProactiveDecision(
            "battery", Severity.High, Phrase("battery_low"), Emotion.Concerned, Presentation.Speak,
            suggestion = Action.SetPerformance(PerformanceProfile.Economy),
        )
        h.session.onOutput(AssistantOutput.Proactive(decision, "Battery is at 14%. Switch to Economy?"))
        assertEquals(1, h.session.unseen.value)
        assertEquals(Severity.High, bubbles.single().severity)
        // Nobody to speak to.
        assertTrue(h.voice.spoken.isEmpty())

        h.session.appear(Surface.Page)
        assertEquals(0, h.session.unseen.value)
        val notice = assertIs<ChatItem.Notice>(h.items.single())
        assertEquals(Action.SetPerformance(PerformanceProfile.Economy), notice.suggestion)
        h.session.acceptSuggestion(notice.id)
        h.session.acceptSuggestion(notice.id)
        assertEquals(listOf("offer"), h.brain.calls)
        assertTrue(assertIs<ChatItem.Notice>(h.items.single()).accepted)
        collector.cancel()
    }

    @Test fun theFloatingAssistantSpeaksUrgentNoticesButCountsThemUnseen() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Floating)
        val decision = ProactiveDecision("overheat", Severity.Critical, Phrase("overheat"), Emotion.Warning, Presentation.Speak)
        h.session.onOutput(AssistantOutput.Proactive(decision, "Your phone is very hot."))
        assertEquals(listOf("Your phone is very hot."), h.voice.spoken)
        assertEquals(1, h.session.unseen.value)
        // Badge-only notices make no sound.
        h.session.onOutput(AssistantOutput.Proactive(decision.copy(kind = "memory", severity = Severity.Low, presentation = Presentation.Badge), "Memory is filling up."))
        assertEquals(1, h.voice.spoken.size)
        assertEquals(2, h.session.unseen.value)
    }

    @Test fun voiceInputSendsWhatWasHeard() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Page)
        h.ears.available = false
        h.session.listen()
        assertEquals(SpeechError.Unavailable, h.session.voiceError.value)
        assertEquals(0, h.ears.starts)

        h.ears.available = true
        h.session.dismissVoiceError()
        h.session.listen()
        assertNotNull(h.session.listening.value)
        val ears = assertNotNull(h.ears.listener)
        ears.onReady()
        ears.onLevel(3f)
        ears.onPartial("open")
        assertEquals(Listening(partial = "open", level = 1f, ready = true), h.session.listening.value)
        ears.onResult("open camera")
        assertNull(h.session.listening.value)
        val user = assertIs<ChatItem.User>(h.items.single())
        assertTrue(user.spoken)
        assertEquals(listOf("submit:open camera"), h.brain.calls)
    }

    @Test fun theMicButtonFinishesOrCancelsListening() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Page)
        h.session.listen()
        h.session.listen()
        assertEquals(1, h.ears.stops)
        h.session.cancelListening()
        assertEquals(1, h.ears.cancels)
        assertNull(h.session.listening.value)

        h.session.listen()
        h.ears.listener!!.onError(SpeechError.NoMatch)
        assertNull(h.session.listening.value)
        assertEquals(SpeechError.NoMatch, h.session.voiceError.value)
        // Silence: nothing is sent.
        h.session.listen()
        h.ears.listener!!.onResult(" ")
        assertTrue(h.items.isEmpty())
        assertTrue(h.brain.calls.isEmpty())
    }

    @Test fun listeningStopsWhenLumaIsPutAway() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        val release = h.session.appear(Surface.Page)
        h.session.listen()
        release()
        assertEquals(1, h.ears.cancels)
        assertNull(h.session.listening.value)
    }

    @Test fun stopCancelsTheTaskAndQueuedSpeech() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.appear(Surface.Page)
        h.session.onOutput(say("One."))
        h.session.onOutput(say("Two."))
        h.session.stop()
        assertEquals(listOf("cancel"), h.brain.calls)
        assertEquals(1, h.voice.stops)
        h.voice.finish()
        assertEquals(listOf("One."), h.voice.spoken)

        h.session.clear()
        assertTrue(h.items.isEmpty())
    }

    @Test fun withoutAVoiceTheMouthFollowsAnEstimate() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.voice.hasVoice = false
        h.session.appear(Surface.Page)
        h.session.onOutput(say("First sentence."))
        h.session.onOutput(say("Second."))
        assertTrue(h.voice.spoken.isEmpty())
        // The estimated timeline ends; nothing is left waiting.
        advanceTimeBy(10_000)
        assertEquals(2, h.items.size)
    }

    @Test fun thinkingIsShown() = runTest(UnconfinedTestDispatcher()) {
        val h = Harness(this)
        h.session.onOutput(AssistantOutput.Thinking(true))
        assertTrue(h.session.thinking.value)
        h.session.onOutput(AssistantOutput.Thinking(false))
        assertFalse(h.session.thinking.value)
    }
}
