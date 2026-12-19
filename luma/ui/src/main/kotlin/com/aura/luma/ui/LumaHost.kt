package com.aura.luma.ui

import androidx.compose.runtime.staticCompositionLocalOf
import kotlinx.coroutines.flow.StateFlow

/** What Luma's page asks of the platform: permissions and navigation. */
interface LumaHost {
    val microphoneGranted: StateFlow<Boolean>
    fun requestMicrophone()

    /** Asks for what an assistant capability key ("contacts.read", "sms.send" …) needs. */
    fun requestCapability(capability: String)
    fun hasCapability(capability: String): Boolean

    /** Luma's page in Settings (voice, floating assistant, AI provider). */
    fun openSettings()
}

val LocalLumaHost = staticCompositionLocalOf<LumaHost?> { null }
