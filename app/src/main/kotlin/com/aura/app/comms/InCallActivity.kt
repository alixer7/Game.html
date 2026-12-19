package com.aura.app.comms

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.os.PowerManager
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import com.aura.app.auraGraph
import com.aura.app.env.AndroidCommsHost
import com.aura.app.shell.AuraWindowTheme
import com.aura.core.comms.AudioRoute
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallState
import com.aura.core.design.components.AuraBackground
import com.aura.core.system.comms.AuraInCallService
import com.aura.core.system.comms.CallHub
import com.aura.feature.comms.InCallScreen
import com.aura.feature.comms.LocalCommsHost
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch

/**
 * The call screen Android shows while Aura is the default phone app: over the lock screen,
 * turning the screen on for an incoming call. It mirrors [CallHub] (fed by Aura's InCallService),
 * sends the user's commands back through it, blanks the screen with the proximity sensor while
 * a call is on the earpiece, and closes itself when the last call ends.
 */
class InCallActivity : ComponentActivity() {
    private val graph get() = auraGraph
    private var proximity: PowerManager.WakeLock? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT), SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT))
        super.onCreate(savedInstanceState)
        window.isNavigationBarContrastEnforced = false
        setShowWhenLocked(true)
        setTurnScreenOn(true)
        if (savedInstanceState == null) answerIfAsked(intent)
        val host = AndroidCommsHost(this, graph, lifecycleScope, request = {}) { startActivity(it) }

        setContent {
            AuraWindowTheme(graph, this) {
                CompositionLocalProvider(LocalCommsHost provides host) {
                    val calls by CallHub.calls.collectAsState()
                    val audio by CallHub.audio.collectAsState()
                    AuraBackground(Modifier.fillMaxSize()) {
                        InCallScreen(
                            calls, audio,
                            onCommand = CallHub::command,
                            onAddCall = { startActivity(CommsIntents.dialer(this@InCallActivity)) },
                            modifier = Modifier.fillMaxSize(),
                        )
                    }
                }
            }
        }

        // Close once the calls are over; a screen opened for a call that is already gone waits briefly first.
        lifecycleScope.launch {
            var seen = false
            CallHub.calls.collectLatest { calls ->
                if (calls.isNotEmpty()) { seen = true; return@collectLatest }
                delay(if (seen) 700 else 2_000)
                finishAndRemoveTask()
            }
        }
        // The proximity sensor turns the screen off against the ear, only while this screen is shown.
        lifecycleScope.launch {
            repeatOnLifecycle(Lifecycle.State.STARTED) {
                try {
                    combine(CallHub.calls, CallHub.audio) { calls, audio ->
                        audio.route == AudioRoute.Earpiece && calls.any { it.state in EAR_STATES }
                    }.distinctUntilChanged().collect(::holdProximity)
                } finally {
                    holdProximity(false)
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        answerIfAsked(intent)
    }

    override fun onDestroy() {
        holdProximity(false)
        super.onDestroy()
    }

    /** "Answer" in the call notification opens this screen with the call to answer. */
    private fun answerIfAsked(intent: Intent) {
        val callId = intent.getStringExtra(AuraInCallService.EXTRA_ANSWER) ?: return
        intent.removeExtra(AuraInCallService.EXTRA_ANSWER)
        CallHub.command(callId, CallCommand.Answer)
    }

    private fun holdProximity(on: Boolean) {
        val held = proximity
        if (on) {
            if (held?.isHeld == true) return
            val pm = getSystemService(PowerManager::class.java) ?: return
            if (!pm.isWakeLockLevelSupported(PowerManager.PROXIMITY_SCREEN_OFF_WAKE_LOCK)) return
            proximity = (held ?: pm.newWakeLock(PowerManager.PROXIMITY_SCREEN_OFF_WAKE_LOCK, "aura:incall")).also { it.acquire(MAX_CALL_MS) }
        } else if (held?.isHeld == true) {
            held.release(PowerManager.RELEASE_FLAG_WAIT_FOR_NO_PROXIMITY)
        }
    }

    private companion object {
        val EAR_STATES = setOf(CallState.Dialing, CallState.Connecting, CallState.Active)
        const val MAX_CALL_MS = 6 * 60 * 60 * 1000L
    }
}
