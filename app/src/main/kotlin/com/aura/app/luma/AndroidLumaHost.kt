package com.aura.app.luma

import com.aura.app.AuraGraph
import com.aura.app.shell.ShellState
import com.aura.core.assistant.exec.CapabilityState
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.capability.Capability
import com.aura.luma.ui.LumaHost
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn

/** Luma's page on Android: permissions through Aura's capability flow, settings through the shell. */
class AndroidLumaHost(
    private val graph: AuraGraph,
    private val shell: ShellState,
    scope: CoroutineScope,
    private val request: (Capability) -> Unit,
) : LumaHost {
    override val microphoneGranted: StateFlow<Boolean> = graph.capabilities.state
        .map { it[Capability.Microphone]?.granted ?: graph.capabilities.has(Capability.Microphone) }
        .stateIn(scope, SharingStarted.Eagerly, graph.capabilities.has(Capability.Microphone))

    override fun requestMicrophone() = request(Capability.Microphone)

    override fun requestCapability(capability: String) {
        LumaCapabilities.forKey(capability)?.let(request)
    }

    override fun hasCapability(capability: String): Boolean = graph.capabilities.check(capability) == CapabilityState.Available

    override fun openSettings() = shell.navigate(AuraDestination.Settings, "luma")
}
