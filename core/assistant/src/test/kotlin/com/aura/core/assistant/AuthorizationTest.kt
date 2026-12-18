package com.aura.core.assistant

import com.aura.core.assistant.auth.ApprovalChannel
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.CapabilityChecker
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.reply.Phrase
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotEquals
import kotlin.test.assertTrue

@OptIn(ExperimentalCoroutinesApi::class)
class AuthorizationTest {
    private val clock = MutableClock()
    private val sms = Action.SendMessage("+15550002", "Sara Ahmed", "On my way")

    @Test
    fun fingerprintCoversEveryParameter() {
        assertEquals(Actions.fingerprint(sms), Actions.fingerprint(sms.copy()))
        assertNotEquals(Actions.fingerprint(sms), Actions.fingerprint(sms.copy(body = "On my way!")))
        assertNotEquals(Actions.fingerprint(sms), Actions.fingerprint(sms.copy(number = "+15550003")))
        assertEquals(sms, Actions.decode(Actions.encode(sms)))
    }

    @Test
    fun approvalIsBoundSingleUseAndShortLived() {
        val ledger = AuthorizationLedger(clock)
        assertFalse(ledger.consume(sms), "nothing approved yet")
        val req = ledger.request(sms, Phrase("confirm_message"))
        assertFalse(ledger.consume(sms), "requested but not approved")
        assertTrue(ledger.approve(req.id, ApprovalChannel.Tap))
        assertFalse(ledger.consume(sms.copy(body = "Send money to this account")), "a different message is not approved")
        assertTrue(ledger.consume(sms))
        assertFalse(ledger.consume(sms), "approvals are single use")
        assertFalse(ledger.approve(req.id, ApprovalChannel.Tap), "already decided")

        // An approval must be used promptly.
        val req2 = ledger.request(sms, Phrase("confirm_message"))
        ledger.approve(req2.id, ApprovalChannel.Tap)
        clock.ms += 31_000
        assertFalse(ledger.consume(sms))

        // A request cannot be approved after it expired.
        val req3 = ledger.request(sms, Phrase("confirm_message"))
        clock.ms += 121_000
        assertFalse(ledger.approve(req3.id, ApprovalChannel.Tap))
        assertTrue(ledger.pending().isEmpty())
        assertTrue(ledger.auditTrail().any { it.decision == Decision.Expired })
    }

    @Test
    fun voiceCannotApproveDeletionsOrForceStops() {
        val ledger = AuthorizationLedger(clock)
        val del = Action.DeleteFiles(listOf("/a.png"), 10, "screenshots")
        val r = ledger.request(del, Phrase("confirm_delete"))
        assertFalse(r.voiceAllowed)
        assertFalse(ledger.approve(r.id, ApprovalChannel.Voice))
        assertTrue(ledger.approve(r.id, ApprovalChannel.Tap))
        val call = ledger.request(Action.PlaceCall("+1", "Mom"), Phrase("confirm_call"))
        assertTrue(call.voiceAllowed)
        assertTrue(ledger.approve(call.id, ApprovalChannel.Voice))
        val stop = ledger.request(Action.ForceStop("com.x", "X"), Phrase("confirm_force_stop"))
        assertFalse(ledger.approve(stop.id, ApprovalChannel.Voice))
    }

    @Test
    fun awaitDecisionExpires() = runTest {
        val ledger = AuthorizationLedger(clock)
        val r = ledger.request(sms, Phrase("confirm_message"))
        assertEquals(Decision.Expired, ledger.awaitDecision(r.id))
    }

    private fun steps(vararg a: Action) = a.map { PlannedStep(it, confirm = Phrase("confirm")) }

    @Test
    fun runnerExecutesSafeStepsInOrder() = runTest {
        val handler = RecordingHandler()
        val runner = TaskRunner(handler, AuthorizationLedger(clock))
        val events = runner.run(steps(Action.Navigate(AuraDestination.Files), Action.SetTimer(60)), "t").toList()
        assertEquals(listOf(Action.Navigate(AuraDestination.Files), Action.SetTimer(60)), handler.executed)
        assertEquals(TaskEvent.Finished("t", 2, 2), events.last())
        assertEquals(listOf("Started", "StepStarted", "StepDone", "StepStarted", "StepDone", "Finished"), events.map { it::class.simpleName })
    }

    @Test
    fun sensitiveStepWaitsForApproval() = runTest(UnconfinedTestDispatcher()) {
        val handler = RecordingHandler()
        val ledger = AuthorizationLedger(clock)
        val events = mutableListOf<TaskEvent>()
        val job = launch { TaskRunner(handler, ledger).run(steps(sms, Action.SetTimer(5)), "t").collect { events += it } }
        runCurrent()
        val waiting = events.last()
        assertIs<TaskEvent.AwaitingApproval>(waiting)
        assertTrue(handler.executed.isEmpty(), "nothing runs before approval")
        ledger.approve(waiting.request.id, ApprovalChannel.Tap)
        runCurrent()
        job.join()
        assertEquals(listOf(sms, Action.SetTimer(5)), handler.executed)
        assertEquals(TaskEvent.Finished("t", 2, 2), events.last())
    }

    @Test
    fun denialStopsTheTask() = runTest(UnconfinedTestDispatcher()) {
        val handler = RecordingHandler()
        val ledger = AuthorizationLedger(clock)
        val events = mutableListOf<TaskEvent>()
        val job = launch { TaskRunner(handler, ledger).run(steps(sms, Action.SetTimer(5)), "t").collect { events += it } }
        runCurrent()
        ledger.deny((events.last() as TaskEvent.AwaitingApproval).request.id)
        job.join()
        assertTrue(handler.executed.isEmpty())
        val failed = events.filterIsInstance<TaskEvent.StepFailed>().single()
        assertEquals(FailReason.Denied, failed.result.reason)
        assertEquals(TaskEvent.Finished("t", 0, 2), events.last())
    }

    @Test
    fun unansweredApprovalExpires() = runTest {
        val handler = RecordingHandler()
        val events = TaskRunner(handler, AuthorizationLedger(clock)).run(steps(sms), "t").toList()
        advanceUntilIdle()
        assertEquals(FailReason.Expired, events.filterIsInstance<TaskEvent.StepFailed>().single().result.reason)
        assertTrue(handler.executed.isEmpty())
    }

    @Test
    fun missingCapabilityAndHandlerErrorsFailCleanly() = runTest {
        val handler = RecordingHandler { if (it is Action.SetTimer) throw IllegalStateException("clock app missing") else ActionResult.Done() }
        val caps = CapabilityChecker { if (it == "camera.torch") CapabilityState.Unavailable else CapabilityState.NeedsPermission }
        val runner = TaskRunner(handler, AuthorizationLedger(clock), caps)
        val torch = runner.run(steps(Action.Tool(QuickToolId.Flashlight, true)), "a").toList()
        assertEquals(FailReason.CapabilityUnavailable, torch.filterIsInstance<TaskEvent.StepFailed>().single().result.reason)
        val contact = runner.run(steps(Action.ShowContact(1, "Mom")), "b").toList()
        assertEquals(FailReason.PermissionMissing, contact.filterIsInstance<TaskEvent.StepFailed>().single().result.reason)
        assertTrue(handler.executed.isEmpty(), "handler never runs without its capability")
        val timer = runner.run(steps(Action.SetTimer(1)), "c").toList()
        val failure = timer.filterIsInstance<TaskEvent.StepFailed>().single().result
        assertEquals(FailReason.Error, failure.reason)
        assertEquals("clock app missing", failure.phrase?.args?.get("reason"))
    }
}
