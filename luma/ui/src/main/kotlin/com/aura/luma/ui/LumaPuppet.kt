package com.aura.luma.ui

import androidx.compose.runtime.mutableLongStateOf
import com.aura.luma.rig.LumaController
import com.aura.luma.rig.LumaEvent
import com.aura.luma.rig.LumaPose
import com.aura.luma.rig.LumaState
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Luma's character, shared by every place she appears: the Luma page, the floating assistant and
 * the home-screen widget. Renderers call [advance] once per frame with the frame time; several
 * renderers drawing in the same vsync advance the rig only once, so she never moves at double
 * speed. Nothing advances while no renderer is visible. Main thread only.
 */
class LumaPuppet(val controller: LumaController = LumaController()) {
    private var lastNanos = Long.MIN_VALUE

    var pose: LumaPose = controller.update(0f)
        private set

    /** Changes on every advanced frame; read it while drawing to redraw each frame. */
    val frame = mutableLongStateOf(0L)

    private val _state = MutableStateFlow(controller.state)
    val state: StateFlow<LumaState> = _state.asStateFlow()

    init {
        controller.listener = { _, to -> _state.value = to }
    }

    fun handle(event: LumaEvent) {
        controller.handle(event)
        _state.value = controller.state
    }

    fun advance(frameNanos: Long) {
        if (frameNanos <= lastNanos) return
        // The rig clamps long steps, so the first frame after a pause does not jump.
        val dt = if (lastNanos == Long.MIN_VALUE) FRAME else (frameNanos - lastNanos) / 1e9f
        lastNanos = frameNanos
        pose = controller.update(dt)
        _state.value = controller.state
        frame.longValue = frameNanos
    }

    /**
     * Hides her at once, without a farewell nobody would see: used when the last place showing
     * her goes away, so the next one starts with her appearing instead of mid-vanish.
     */
    fun hideNow() {
        controller.handle(LumaEvent.Hide)
        var guard = 0
        while (controller.state != LumaState.Hidden && guard++ < 20) controller.update(0.1f)
        pose = controller.update(0f)
        _state.value = controller.state
        lastNanos = Long.MIN_VALUE
    }

    /** Fully hidden: nothing to draw until something shows her again. */
    val hidden: Boolean get() = controller.state == LumaState.Hidden

    private companion object {
        const val FRAME = 1f / 60f
    }
}
