package com.aura.core.system.comms

import android.app.KeyguardManager
import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.net.Uri
import android.os.PowerManager
import android.telecom.Call
import android.telecom.CallAudioState
import android.telecom.InCallService
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallState
import com.aura.core.system.R

/**
 * Telecom binds this while Aura is the default phone app and calls exist. It feeds [CallHub],
 * opens the in-call screen and keeps the call notification current (incoming calls use a
 * full-screen intent so they show over the lock screen).
 */
class AuraInCallService : InCallService() {
    override fun onCreate() {
        super.onCreate()
        CallHub.attach(this)
        CommsSystem.get(this).notifier.ensureChannels()
    }

    override fun onDestroy() {
        CallHub.detach(this)
        cancelNotification()
        super.onDestroy()
    }

    override fun onCallAdded(call: Call) {
        super.onCallAdded(call)
        CallHub.added(call)
        val ringing = call.details?.state == Call.STATE_RINGING
        // Outgoing calls open the call screen right away; incoming calls do so through the
        // full-screen notification when the phone is locked or asleep, or by a tap otherwise.
        if (!ringing || isLockedOrAsleep()) openCallScreen()
    }

    override fun onCallRemoved(call: Call) {
        super.onCallRemoved(call)
        CallHub.removed(call)
    }

    override fun onCallAudioStateChanged(audioState: CallAudioState) {
        super.onCallAudioStateChanged(audioState)
        CallHub.audioChanged(audioState)
    }

    private fun isLockedOrAsleep(): Boolean {
        val keyguard = getSystemService(KeyguardManager::class.java)
        val power = getSystemService(PowerManager::class.java)
        return keyguard?.isKeyguardLocked == true || power?.isInteractive == false
    }

    private fun openCallScreen() {
        runCatching { startActivity(CommsRouting.inCall(this).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }

    /** Called by [CallHub] whenever call state changes. */
    internal fun refreshNotification() {
        val primary = CallHub.calls.value.firstOrNull { it.state != CallState.Disconnected }
        if (primary == null) {
            cancelNotification()
            return
        }
        val nm = getSystemService(NotificationManager::class.java) ?: return
        val open = PendingIntent.getActivity(this, 0, CommsRouting.inCall(this).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val person = android.app.Person.Builder().setName(primary.label.ifBlank { getString(R.string.comms_unknown_caller) }).setImportant(true).build()
        val ringing = primary.state == CallState.Ringing
        val builder = Notification.Builder(this, if (ringing) MessageNotifier.CHANNEL_CALLS_INCOMING else MessageNotifier.CHANNEL_CALLS_ONGOING)
            .setSmallIcon(R.drawable.aura_ic_stat_call)
            .setContentIntent(open)
            .setOngoing(true)
            .setCategory(Notification.CATEGORY_CALL)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
        if (ringing) {
            builder.setFullScreenIntent(open, true)
            builder.style = Notification.CallStyle.forIncomingCall(person, action(primary.id, ACTION_DECLINE), action(primary.id, ACTION_ANSWER))
        } else {
            primary.connectedAt?.let { builder.setUsesChronometer(true).setWhen(it) }
            builder.style = Notification.CallStyle.forOngoingCall(person, action(primary.id, ACTION_HANGUP))
        }
        val posted = runCatching { nm.notify(NOTIFICATION_ID, builder.build()) }.isSuccess
        if (!posted) {
            // Some builds refuse call-style notifications outside a foreground service: fall back.
            val plain = Notification.Builder(this, MessageNotifier.CHANNEL_CALLS_ONGOING)
                .setSmallIcon(R.drawable.aura_ic_stat_call)
                .setContentTitle(person.name)
                .setContentText(getString(if (ringing) R.string.comms_incoming_call else R.string.comms_ongoing_call))
                .setContentIntent(open)
                .setOngoing(true)
                .setCategory(Notification.CATEGORY_CALL)
                .build()
            runCatching { nm.notify(NOTIFICATION_ID, plain) }
        }
    }

    /** Decline and hang up go to a receiver; answering opens the call screen, which answers. */
    private fun action(callId: String, action: String): PendingIntent {
        if (action == ACTION_ANSWER) {
            val intent = CommsRouting.inCall(this).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK).putExtra(EXTRA_ANSWER, callId)
            return PendingIntent.getActivity(this, 1, intent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        }
        val intent = Intent(this, CallActionReceiver::class.java).setAction(action).setData(Uri.parse("aura-call://$callId"))
        return PendingIntent.getBroadcast(this, action.hashCode(), intent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    }

    private fun cancelNotification() {
        getSystemService(NotificationManager::class.java)?.cancel(NOTIFICATION_ID)
    }

    companion object {
        private const val NOTIFICATION_ID = 0x0CA11
        private const val ACTION_ANSWER = "com.aura.comms.ANSWER"
        internal const val ACTION_DECLINE = "com.aura.comms.DECLINE"
        internal const val ACTION_HANGUP = "com.aura.comms.HANGUP"

        /** Extra on the in-call screen's intent: answer this call when the screen opens. */
        const val EXTRA_ANSWER = "com.aura.comms.extra.ANSWER"
    }
}

/** Decline / hang up from the call notification. */
class CallActionReceiver : android.content.BroadcastReceiver() {
    override fun onReceive(context: android.content.Context, intent: Intent) {
        val id = intent.data?.host
        when (intent.action) {
            AuraInCallService.ACTION_DECLINE -> CallHub.command(id, CallCommand.Reject)
            AuraInCallService.ACTION_HANGUP -> CallHub.command(id, CallCommand.Hangup)
        }
    }
}
