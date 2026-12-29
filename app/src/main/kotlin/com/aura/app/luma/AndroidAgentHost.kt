package com.aura.app.luma

import com.aura.core.assistant.agent.AgentCall
import com.aura.core.assistant.agent.AgentHost
import com.aura.core.assistant.agent.AgentPreview
import com.aura.core.assistant.agent.DeskTools
import com.aura.core.assistant.agent.ScreenTools
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Risk
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/**
 * Luma's tools on this phone: her desk (reminders, notes, calendar, notifications, messages), the
 * screen of the app in front, and the phone itself. Everything runs off the main thread: reading a
 * screen or the calendar waits for other processes.
 */
class AndroidAgentHost(private val desk: DeskTools, private val screen: ScreenTools, private val phone: PhoneTools) : AgentHost {

    override suspend fun preview(call: AgentCall): AgentPreview = guarded({ AgentPreview(call, Risk.Safe, call.tool, error = it) }) {
        when {
            desk.handles(call.tool) -> desk.preview(call)
            screen.handles(call.tool) -> screen.preview(call)
            else -> phone.preview(call)
        }
    }

    override suspend fun run(call: AgentCall): ActionResult = guarded({ ActionResult.Failed(FailReason.Error, output = it) }) {
        when {
            desk.handles(call.tool) -> desk.run(call)
            screen.handles(call.tool) -> screen.run(call)
            else -> phone.run(call)
        }
    }

    override suspend fun screenNow(): String? = guarded({ null }) { screen.now() }

    /** An app or a content provider that misbehaves must not take Luma down with it. */
    private suspend inline fun <T> guarded(crossinline failed: (String) -> T, crossinline work: suspend () -> T): T = withContext(Dispatchers.IO) {
        try { work() } catch (e: CancellationException) { throw e } catch (e: Exception) { failed(e.message ?: e.javaClass.simpleName) }
    }
}
