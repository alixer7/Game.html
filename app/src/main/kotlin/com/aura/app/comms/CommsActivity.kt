package com.aura.app.comms

import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.lifecycle.ViewModel
import androidx.lifecycle.lifecycleScope
import com.aura.app.auraGraph
import com.aura.app.env.AndroidCommsHost
import com.aura.app.env.CapabilityRequester
import com.aura.app.shell.AuraWindowTheme
import com.aura.app.shell.ExplanationDialog
import com.aura.app.shell.ShellState
import com.aura.app.shell.StatusMessage
import com.aura.app.shell.holdUntilConfigLoaded
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.design.components.AuraBackground
import com.aura.core.model.action.AuraDestination
import com.aura.feature.comms.CommsController
import com.aura.feature.comms.CommsScreen
import com.aura.feature.comms.LocalCommsHost
import com.aura.feature.comms.describeAttachment
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Keeps permission explanations and status messages across re-creation. */
class CommsViewModel : ViewModel() {
    val shell = ShellState(AuraDestination.Comms)
}

/**
 * Aura's Phone & Messages as an app of its own, the one Android opens as the default dialer
 * and SMS app: DIAL and tel: links open the dial pad, sms:/smsto:/mms:/mmsto: links open the
 * conversation, shared text and files start a new message, and Aura's own notifications land
 * here. It shows the same screen as the launcher's Phone tab, on the user's theme.
 */
class CommsActivity : ComponentActivity() {
    private val graph get() = auraGraph
    private val model: CommsViewModel by viewModels()
    private lateinit var controller: CommsController

    /** The navigation argument for the screen; [Routed.serial] makes a repeated one apply again. */
    private data class Routed(val argument: String, val serial: Int)
    private var routed by mutableStateOf<Routed?>(null)

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT), SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT))
        super.onCreate(savedInstanceState)
        window.isNavigationBarContrastEnforced = false
        val shell = model.shell
        val requester = CapabilityRequester(this, graph.capabilities, graph.privileged.shizuku, shell)
        val host = AndroidCommsHost(this, graph, lifecycleScope, requester::request) { startActivity(it) }
        controller = CommsController(graph.config, host, lifecycleScope)
        holdUntilConfigLoaded(graph)
        if (savedInstanceState == null) route(intent)

        setContent {
            AuraWindowTheme(graph, this) {
                CompositionLocalProvider(LocalCommsHost provides host) {
                    val bottom = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
                    Box(Modifier.fillMaxSize()) {
                        AuraBackground(Modifier.fillMaxSize()) {
                            val r = routed
                            CommsScreen(controller, Modifier.fillMaxSize(), bottomInset = bottom, argument = r?.argument, argumentKey = r)
                        }
                        StatusMessage(shell, Modifier.align(Alignment.BottomCenter).padding(bottom = bottom + 12.dp))
                    }
                    ExplanationDialog(shell)
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        route(intent)
    }

    override fun onResume() {
        super.onResume()
        graph.capabilities.refresh()
    }

    private fun route(intent: Intent) {
        when (intent.action) {
            Intent.ACTION_SEND, Intent.ACTION_SEND_MULTIPLE -> shareIn(intent)
            else -> CommsIntents.argument(intent)?.let { routed = Routed(it, (routed?.serial ?: 0) + 1) }
        }
    }

    /** Text and files shared from another app become a new message (the user picks recipients and sends). */
    private fun shareIn(intent: Intent) {
        val text = intent.getStringExtra(Intent.EXTRA_TEXT).orEmpty()
        val uris: List<Uri> = when (intent.action) {
            Intent.ACTION_SEND -> listOfNotNull(intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java))
            else -> intent.getParcelableArrayListExtra(Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
        }
        lifecycleScope.launch {
            val attachments: List<OutgoingAttachment> = withContext(Dispatchers.IO) {
                uris.mapNotNull { uri -> runCatching { describeAttachment(this@CommsActivity, uri) }.getOrNull() }
            }
            controller.shareIn(text, attachments)
        }
    }
}
