package com.aura.core.assistant.exec

import com.aura.core.assistant.auth.ApprovalRequest
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.auth.Decision
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.plan.Risk
import com.aura.core.assistant.reply.Phrase
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.FlowCollector
import kotlinx.coroutines.flow.flow
import java.util.UUID
import kotlin.coroutines.cancellation.CancellationException

/** Why a step failed. [Blocked]: Android refused it (a background app start), and the user can finish it with a tap. */
enum class FailReason { NotFound, PermissionMissing, CapabilityUnavailable, Unsupported, Denied, Expired, Cancelled, Blocked, Error }

/** Reverts an [com.aura.core.assistant.plan.Risk.Undoable] change. */
fun interface UndoHandle {
    suspend fun undo(): Boolean
}

sealed interface ActionResult {
    /** [output]: what happened, for a model that called the action as a tool (not spoken). */
    data class Done(val phrase: Phrase? = null, val undo: UndoHandle? = null, val output: String? = null) : ActionResult
    /** [output]: why, for a model that called the action as a tool. */
    data class Failed(val reason: FailReason, val phrase: Phrase? = null, val capability: String? = null, val output: String? = null) : ActionResult
}

/** Executes actions on the device. Implemented by the Android automation layer. */
fun interface ActionHandler {
    suspend fun execute(action: Action): ActionResult
}

enum class CapabilityState { Available, NeedsPermission, Unavailable }

fun interface CapabilityChecker {
    fun check(capability: String): CapabilityState
}

sealed interface TaskEvent {
    val taskId: String

    data class Started(override val taskId: String, val steps: List<PlannedStep>) : TaskEvent
    data class StepStarted(override val taskId: String, val index: Int, val step: PlannedStep) : TaskEvent
    data class AwaitingApproval(override val taskId: String, val index: Int, val request: ApprovalRequest) : TaskEvent
    data class ApprovalResolved(override val taskId: String, val index: Int, val requestId: String, val decision: Decision) : TaskEvent
    data class StepDone(override val taskId: String, val index: Int, val step: PlannedStep, val result: ActionResult.Done) : TaskEvent
    data class StepFailed(override val taskId: String, val index: Int, val step: PlannedStep, val result: ActionResult.Failed) : TaskEvent
    data class Finished(override val taskId: String, val completed: Int, val total: Int) : TaskEvent {
        val success: Boolean get() = completed == total
    }
}

/**
 * Runs planned steps in order and reports progress. A step that fails stops the task. Sensitive
 * steps run only after the user approves them *and* the ledger confirms the approval matches the
 * exact action about to run.
 */
class TaskRunner(
    private val handler: ActionHandler,
    private val ledger: AuthorizationLedger,
    private val capabilities: CapabilityChecker = CapabilityChecker { CapabilityState.Available },
) {
    fun run(steps: List<PlannedStep>, taskId: String = UUID.randomUUID().toString()): Flow<TaskEvent> = flow {
        emit(TaskEvent.Started(taskId, steps))
        var completed = 0
        for ((i, step) in steps.withIndex()) {
            emit(TaskEvent.StepStarted(taskId, i, step))
            val failure = precheck(step) ?: approve(taskId, i, step)
            if (failure != null) {
                emit(TaskEvent.StepFailed(taskId, i, step, failure))
                break
            }
            val result = try {
                handler.execute(step.action)
            } catch (c: CancellationException) {
                throw c
            } catch (t: Throwable) {
                ActionResult.Failed(FailReason.Error, Phrase("failed", "reason" to (t.message ?: t.javaClass.simpleName)))
            }
            when (result) {
                is ActionResult.Done -> {
                    completed++
                    emit(TaskEvent.StepDone(taskId, i, step, result))
                }
                is ActionResult.Failed -> {
                    emit(TaskEvent.StepFailed(taskId, i, step, result))
                    break
                }
            }
        }
        emit(TaskEvent.Finished(taskId, completed, steps.size))
    }

    private fun precheck(step: PlannedStep): ActionResult.Failed? {
        val cap = Actions.capability(step.action) ?: return null
        return when (capabilities.check(cap)) {
            CapabilityState.Available -> null
            CapabilityState.NeedsPermission -> ActionResult.Failed(FailReason.PermissionMissing, capability = cap)
            CapabilityState.Unavailable -> ActionResult.Failed(FailReason.CapabilityUnavailable, capability = cap)
        }
    }

    private suspend fun FlowCollector<TaskEvent>.approve(taskId: String, index: Int, step: PlannedStep): ActionResult.Failed? {
        if (step.risk != Risk.Sensitive) return null
        val request = ledger.request(step.action, step.confirm ?: Phrase("confirm_generic"))
        emit(TaskEvent.AwaitingApproval(taskId, index, request))
        val decision = ledger.awaitDecision(request.id)
        emit(TaskEvent.ApprovalResolved(taskId, index, request.id, decision))
        return when {
            decision == Decision.Expired -> ActionResult.Failed(FailReason.Expired, Phrase("approval_expired"))
            decision != Decision.Approved -> ActionResult.Failed(FailReason.Denied, Phrase("denied"))
            !ledger.consume(step.action) -> ActionResult.Failed(FailReason.Denied, Phrase("approval_expired"))
            else -> null
        }
    }
}
