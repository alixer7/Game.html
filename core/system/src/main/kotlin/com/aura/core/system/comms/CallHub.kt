package com.aura.core.system.comms

import android.os.Handler
import android.os.Looper
import android.telecom.Call
import android.telecom.CallAudioState
import android.telecom.DisconnectCause
import android.telecom.TelecomManager
import android.telecom.VideoProfile
import com.aura.core.comms.ActiveCall
import com.aura.core.comms.AudioRoute
import com.aura.core.comms.CallAudio
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallState
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

/**
 * Live calls while Aura is the default phone app. Telecom hands calls to [AuraInCallService];
 * the hub mirrors them as [ActiveCall] state for the in-call screen and executes its commands.
 * All Telecom access happens on the main thread.
 */
object CallHub {
    private val main = Handler(Looper.getMainLooper())
    private val _calls = MutableStateFlow<List<ActiveCall>>(emptyList())
    val calls: StateFlow<List<ActiveCall>> = _calls.asStateFlow()
    private val _audio = MutableStateFlow(CallAudio())
    val audio: StateFlow<CallAudio> = _audio.asStateFlow()

    private val telecomCalls = LinkedHashMap<String, Call>()
    private val ended = LinkedHashMap<String, ActiveCall>()
    private val photos = HashMap<String, String?>()
    private var counter = 0
    private var service: AuraInCallService? = null

    val hasCalls: Boolean get() = telecomCalls.isNotEmpty()

    private val callback = object : Call.Callback() {
        override fun onStateChanged(call: Call, state: Int) = publish()
        override fun onDetailsChanged(call: Call, details: Call.Details) = publish()
        override fun onConferenceableCallsChanged(call: Call, conferenceableCalls: MutableList<Call>) = publish()
        override fun onChildrenChanged(call: Call, children: MutableList<Call>) = publish()
    }

    internal fun attach(s: AuraInCallService) { service = s }

    internal fun detach(s: AuraInCallService) {
        if (service !== s) return
        service = null
        telecomCalls.values.forEach { it.unregisterCallback(callback) }
        telecomCalls.clear()
        publish()
    }

    internal fun added(call: Call): String {
        val id = "call-${++counter}"
        telecomCalls[id] = call
        call.registerCallback(callback)
        publish()
        val number = number(call)
        if (number != null && service != null) {
            val sys = CommsSystem.get(service!!)
            sys.scope.launch {
                val photo = runCatching { sys.contacts.byNumber(number)?.photoUri }.getOrNull()
                main.post { photos[id] = photo; publish() }
            }
        }
        return id
    }

    internal fun removed(call: Call) {
        val id = telecomCalls.entries.firstOrNull { it.value === call }?.key ?: return
        call.unregisterCallback(callback)
        // Keep the ended call on screen briefly so the user sees how it ended.
        snapshot(id, call)?.let { ended[id] = it.copy(state = CallState.Disconnected) }
        telecomCalls.remove(id)
        photos.remove(id)
        publish()
        main.postDelayed({ ended.remove(id); publish() }, ENDED_LINGER_MS)
    }

    internal fun audioChanged(state: CallAudioState) {
        val routes = buildSet {
            if (state.supportedRouteMask and CallAudioState.ROUTE_EARPIECE != 0) add(AudioRoute.Earpiece)
            if (state.supportedRouteMask and CallAudioState.ROUTE_SPEAKER != 0) add(AudioRoute.Speaker)
            if (state.supportedRouteMask and CallAudioState.ROUTE_BLUETOOTH != 0) add(AudioRoute.Bluetooth)
            if (state.supportedRouteMask and CallAudioState.ROUTE_WIRED_HEADSET != 0) add(AudioRoute.Wired)
            if (state.supportedRouteMask and CallAudioState.ROUTE_STREAMING != 0) add(AudioRoute.Streaming)
        }
        _audio.value = CallAudio(state.isMuted, route(state.route), routes)
    }

    private fun route(r: Int) = when (r) {
        CallAudioState.ROUTE_SPEAKER -> AudioRoute.Speaker
        CallAudioState.ROUTE_BLUETOOTH -> AudioRoute.Bluetooth
        CallAudioState.ROUTE_WIRED_HEADSET -> AudioRoute.Wired
        CallAudioState.ROUTE_STREAMING -> AudioRoute.Streaming
        else -> AudioRoute.Earpiece
    }

    private fun number(call: Call): String? {
        val d = call.details ?: return null
        if (d.handlePresentation != TelecomManager.PRESENTATION_ALLOWED) return null
        return d.handle?.schemeSpecificPart?.takeIf { it.isNotBlank() }
    }

    private fun snapshot(id: String, call: Call): ActiveCall? {
        val d = call.details ?: return null
        val state = when (d.state) {
            Call.STATE_RINGING, Call.STATE_SIMULATED_RINGING -> CallState.Ringing
            Call.STATE_DIALING -> CallState.Dialing
            Call.STATE_ACTIVE -> CallState.Active
            Call.STATE_HOLDING -> CallState.Holding
            Call.STATE_DISCONNECTING -> CallState.Disconnecting
            Call.STATE_DISCONNECTED -> CallState.Disconnected
            else -> CallState.Connecting
        }
        val cause = d.disconnectCause?.takeIf { state == CallState.Disconnected && it.code != DisconnectCause.LOCAL && it.code != DisconnectCause.UNKNOWN }
        return ActiveCall(
            id = id,
            number = number(call),
            name = (d.contactDisplayName ?: d.callerDisplayName)?.toString()?.takeIf { it.isNotBlank() },
            photoUri = photos[id],
            state = state,
            connectedAt = d.connectTimeMillis.takeIf { it > 0 },
            canHold = d.can(Call.Details.CAPABILITY_HOLD),
            canMute = d.can(Call.Details.CAPABILITY_MUTE),
            canMerge = d.can(Call.Details.CAPABILITY_MERGE_CONFERENCE) || call.conferenceableCalls.isNotEmpty(),
            canSwap = d.can(Call.Details.CAPABILITY_SWAP_CONFERENCE) || telecomCalls.size > 1,
            isConference = d.hasProperty(Call.Details.PROPERTY_CONFERENCE),
            video = VideoProfile.isVideo(d.videoState),
            disconnectReason = cause?.let { (it.label ?: it.description)?.toString() },
            account = null,
        )
    }

    private fun publish() {
        val live = telecomCalls.mapNotNull { (id, call) -> snapshot(id, call) }
            .filter { s -> telecomCalls[s.id]?.parent == null } // conference children show inside the conference
        val order = listOf(CallState.Ringing, CallState.Dialing, CallState.Connecting, CallState.Active, CallState.Holding, CallState.Disconnecting, CallState.Disconnected)
        _calls.value = (live + ended.values.filter { e -> live.none { it.id == e.id } }).sortedBy { order.indexOf(it.state) }
        service?.refreshNotification()
    }

    /** Runs [command] on [callId] (or the primary call). */
    fun command(callId: String?, command: CallCommand) {
        main.post {
            val call = callId?.let { telecomCalls[it] } ?: primary() ?: return@post
            when (command) {
                CallCommand.Answer -> call.answer(VideoProfile.STATE_AUDIO_ONLY)
                CallCommand.Reject -> call.reject(Call.REJECT_REASON_DECLINED)
                is CallCommand.RejectWithMessage -> call.reject(true, command.text)
                CallCommand.Hangup -> call.disconnect()
                is CallCommand.Hold -> if (command.on) call.hold() else call.unhold()
                is CallCommand.Mute -> service?.setMuted(command.on)
                is CallCommand.Route -> service?.setAudioRoute(
                    when (command.route) {
                        AudioRoute.Speaker -> CallAudioState.ROUTE_SPEAKER
                        AudioRoute.Bluetooth -> CallAudioState.ROUTE_BLUETOOTH
                        AudioRoute.Wired -> CallAudioState.ROUTE_WIRED_HEADSET
                        AudioRoute.Streaming -> CallAudioState.ROUTE_STREAMING
                        AudioRoute.Earpiece -> CallAudioState.ROUTE_EARPIECE
                    },
                )
                is CallCommand.Dtmf -> {
                    call.playDtmfTone(command.digit)
                    main.postDelayed({ call.stopDtmfTone() }, DTMF_MS)
                }
                CallCommand.Merge -> {
                    val other = call.conferenceableCalls.firstOrNull()
                    if (other != null) call.conference(other) else call.mergeConference()
                }
                CallCommand.Swap -> {
                    if (call.details?.can(Call.Details.CAPABILITY_SWAP_CONFERENCE) == true) {
                        call.swapConference()
                    } else {
                        val held = telecomCalls.values.firstOrNull { it.details?.state == Call.STATE_HOLDING }
                        val active = telecomCalls.values.firstOrNull { it.details?.state == Call.STATE_ACTIVE }
                        active?.hold()
                        held?.unhold()
                    }
                }
            }
        }
    }

    private fun primary(): Call? {
        val all = telecomCalls.values
        return all.firstOrNull { it.details?.state == Call.STATE_RINGING }
            ?: all.firstOrNull { it.details?.state == Call.STATE_ACTIVE }
            ?: all.firstOrNull { it.details?.state == Call.STATE_DIALING || it.details?.state == Call.STATE_CONNECTING }
            ?: all.firstOrNull()
    }

    private const val ENDED_LINGER_MS = 2_000L
    private const val DTMF_MS = 160L
}
