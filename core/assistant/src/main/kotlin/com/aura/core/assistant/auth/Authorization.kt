package com.aura.core.assistant.auth

import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.reply.Phrase
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.withTimeoutOrNull
import java.time.Clock
import java.util.UUID

enum class ApprovalChannel { Tap, Voice, Biometric }

enum class Decision { Approved, Denied, Expired }

/** A sensitive action waiting for the user's explicit decision. */
data class ApprovalRequest(
    val id: String,
    val action: Action,
    /** SHA-256 of every action parameter; the approval only ever authorises exactly this. */
    val fingerprint: String,
    val prompt: Phrase,
    /** Whether saying "yes" may approve it; deletions and force stops need a tap. */
    val voiceAllowed: Boolean,
    val createdAtMs: Long,
    val expiresAtMs: Long,
)

data class AuditRecord(
    val requestId: String,
    val action: String,
    val decision: Decision,
    val channel: ApprovalChannel?,
    val atMs: Long,
    val executed: Boolean,
)

/**
 * Records explicit user approvals for sensitive actions. Every approval is:
 * - bound to the action's parameter fingerprint, so a different number, message text or file list
 *   is a different action that needs its own approval;
 * - single use: [consume] succeeds once;
 * - short lived: a request expires after [requestTtlMs], and an approval must be used within
 *   [consumeWindowMs] of being given.
 * An audit trail of recent decisions is kept on the device for the Settings activity log.
 */
class AuthorizationLedger(
    private val clock: Clock,
    private val requestTtlMs: Long = 120_000,
    private val consumeWindowMs: Long = 30_000,
    private val newId: () -> String = { UUID.randomUUID().toString() },
) {
    private class Entry(val request: ApprovalRequest) {
        val decision = CompletableDeferred<Decision>()
        var channel: ApprovalChannel? = null
        var approvedAtMs = 0L
        var consumed = false
    }

    private val lock = Any()
    private val entries = LinkedHashMap<String, Entry>()
    private val audit = ArrayDeque<AuditRecord>()

    fun request(action: Action, prompt: Phrase): ApprovalRequest {
        val now = clock.millis()
        val req = ApprovalRequest(newId(), action, Actions.fingerprint(action), prompt, Actions.voiceApprovable(action), now, now + requestTtlMs)
        synchronized(lock) {
            entries[req.id] = Entry(req)
            // Forget settled entries beyond a small window.
            if (entries.size > 32) entries.entries.removeAll { (_, e) -> e.decision.isCompleted && (e.consumed || e.channel == null) && entries.size > 32 }
        }
        return req
    }

    /** Approves a pending request. Voice approval is refused for actions that require a tap. */
    fun approve(requestId: String, channel: ApprovalChannel): Boolean = synchronized(lock) {
        val e = entries[requestId] ?: return false
        if (e.decision.isCompleted) return false
        if (clock.millis() > e.request.expiresAtMs) {
            settle(e, Decision.Expired, null)
            return false
        }
        if (channel == ApprovalChannel.Voice && !e.request.voiceAllowed) return false
        e.channel = channel
        e.approvedAtMs = clock.millis()
        settle(e, Decision.Approved, channel)
        true
    }

    fun deny(requestId: String): Boolean = synchronized(lock) {
        val e = entries[requestId] ?: return false
        if (e.decision.isCompleted) return false
        settle(e, Decision.Denied, null)
        true
    }

    fun denyAll() = synchronized(lock) { entries.values.filter { !it.decision.isCompleted }.forEach { settle(it, Decision.Denied, null) } }

    fun pending(): List<ApprovalRequest> = synchronized(lock) {
        val now = clock.millis()
        entries.values.filter { !it.decision.isCompleted && now <= it.request.expiresAtMs }.map { it.request }
    }

    /** Suspends until the user decides or the request expires. */
    suspend fun awaitDecision(requestId: String): Decision {
        val e = synchronized(lock) { entries[requestId] } ?: return Decision.Denied
        val remaining = (e.request.expiresAtMs - clock.millis()).coerceAtLeast(0)
        return withTimeoutOrNull(remaining) { e.decision.await() } ?: synchronized(lock) {
            if (!e.decision.isCompleted) settle(e, Decision.Expired, null)
            e.decision.getCompleted()
        }
    }

    /**
     * Called immediately before a sensitive action executes. Succeeds only when an unused approval
     * exists for exactly these parameters and was given within the consume window.
     */
    fun consume(action: Action): Boolean {
        val fp = Actions.fingerprint(action)
        synchronized(lock) {
            val now = clock.millis()
            val e = entries.values.firstOrNull {
                it.request.fingerprint == fp && it.channel != null && !it.consumed && now - it.approvedAtMs <= consumeWindowMs
            } ?: return false
            e.consumed = true
            audit.addLast(AuditRecord(e.request.id, Actions.encode(action), Decision.Approved, e.channel, now, executed = true))
            while (audit.size > 50) audit.removeFirst()
            return true
        }
    }

    fun auditTrail(): List<AuditRecord> = synchronized(lock) { audit.toList() }

    private fun settle(e: Entry, d: Decision, channel: ApprovalChannel?) {
        e.decision.complete(d)
        if (d != Decision.Approved) {
            audit.addLast(AuditRecord(e.request.id, Actions.encode(e.request.action), d, channel, clock.millis(), executed = false))
            while (audit.size > 50) audit.removeFirst()
        }
    }
}
