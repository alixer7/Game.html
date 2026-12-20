package com.aura.feature.studio

import androidx.compose.animation.core.Animatable
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.scene.AnimationKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.theme.AppLaunchStyle
import com.aura.core.model.theme.EasingKind
import com.aura.core.model.theme.MotionCategory
import com.aura.core.model.theme.MotionSpec
import com.aura.core.model.theme.ReduceMotionMode
import com.aura.core.model.theme.ThemeSpec
import com.aura.core.model.theme.TransitionStyle
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlin.math.roundToInt

/**
 * Motion Studio: overall speed, springiness and easing, page and app transitions, interactive
 * motion (parallax, magnetic pull, ripples, staggering), each motion category, reduced motion and
 * the selected layer's ambient animation, with a preview that plays the theme's own springs.
 */
@Composable
internal fun MotionPanel(controller: StudioController) {
    val draft by controller.draft.collectAsState()
    val pageId by controller.pageId.collectAsState()
    val selection by controller.selection.collectAsState()
    val m = draft.motion
    fun set(label: String, key: String, change: (MotionSpec) -> MotionSpec) = controller.editTheme(label, "motion.$key") { it.copy(motion = change(it.motion)) }
    val layer = remember(draft, pageId, selection) { selection.singleOrNull()?.let { StudioController.pageOf(draft, pageId).layer(it) } }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) {
        MotionPreview(draft)
        if (layer != null) LayerAnimationEditor(controller, layer)
        PanelSection(stringResource(R.string.studio_motion_overall)) {
            StudioSlider(controller, stringResource(R.string.studio_motion_speed), m.speed, { v -> set("Motion speed", "speed") { it.copy(speed = v) } }, 0.25f..3f, { "×%.2f".format(it) })
            StudioSlider(controller, stringResource(R.string.studio_motion_intensity), m.intensity, { v -> set("Motion intensity", "intensity") { it.copy(intensity = v) } }, 0f..2f)
            StudioSlider(controller, stringResource(R.string.studio_motion_stiffness), m.stiffness, { v -> set("Springiness", "stiffness") { it.copy(stiffness = v) } }, 100f..1500f, { it.roundToInt().toString() })
            StudioSlider(controller, stringResource(R.string.studio_motion_damping), m.damping, { v -> set("Bounce", "damping") { it.copy(damping = v) } }, 0.2f..1.2f, { "%.2f".format(it) })
            ChoiceChips(stringResource(R.string.studio_easing), EasingKind.entries, m.easing, { easingLabel(it) }, { v -> set("Easing", "easing") { it.copy(easing = v) } })
            if (m.easing == EasingKind.Custom) {
                val curve = m.customEasing.takeIf { it.size == 4 } ?: listOf(0.2f, 0f, 0f, 1f)
                listOf(R.string.studio_curve_x1, R.string.studio_curve_y1, R.string.studio_curve_x2, R.string.studio_curve_y2).forEachIndexed { i, res ->
                    val range = if (i % 2 == 0) 0f..1f else -0.5f..1.5f
                    StudioSlider(controller, stringResource(res), curve[i], { v -> set("Custom easing", "curve$i") { it.copy(customEasing = curve.toMutableList().also { c -> c[i] = v }) } }, range, { "%.2f".format(it) })
                }
            }
        }
        PanelSection(stringResource(R.string.studio_transitions)) {
            ChoiceChips(stringResource(R.string.studio_page_transition), TransitionStyle.entries, m.transition, { transitionLabel(it) }, { v -> set("Page transition", "transition") { it.copy(transition = v) } })
            ChoiceChips(stringResource(R.string.studio_app_opening), AppLaunchStyle.entries, m.appLaunch, { launchLabel(it) }, { v -> set("App opening", "appLaunch") { it.copy(appLaunch = v) } })
            StudioSlider(controller, stringResource(R.string.studio_app_opening_speed), m.appLaunchSpeed, { v -> set("App opening speed", "appLaunchSpeed") { it.copy(appLaunchSpeed = v) } }, 0.5f..2f, { "×%.1f".format(it) })
            PanelNote(stringResource(R.string.studio_app_opening_note))
        }
        PanelSection(stringResource(R.string.studio_interactive_motion)) {
            ToggleRow(stringResource(R.string.studio_parallax_tilt), m.parallax, { v -> set("Parallax", "parallax") { it.copy(parallax = v) } }, subtitle = stringResource(R.string.studio_parallax_tilt_note))
            if (m.parallax) StudioSlider(controller, stringResource(R.string.studio_parallax_strength), m.parallaxStrength, { v -> set("Parallax strength", "parallaxStrength") { it.copy(parallaxStrength = v) } }, 0f..2f)
            ToggleRow(stringResource(R.string.studio_magnetic), m.magnetic, { v -> set("Magnetic pull", "magnetic") { it.copy(magnetic = v) } })
            ToggleRow(stringResource(R.string.studio_ripples), m.ripples, { v -> set("Light ripples", "ripples") { it.copy(ripples = v) } })
            ToggleRow(stringResource(R.string.studio_stagger), m.stagger, { v -> set("Staggering", "stagger") { it.copy(stagger = v) } })
            if (m.stagger) StudioSlider(controller, stringResource(R.string.studio_stagger_delay), m.staggerMs.toFloat(), { v -> set("Stagger delay", "staggerMs") { it.copy(staggerMs = v.roundToInt()) } }, 0f..80f, { "${it.roundToInt()} ms" })
        }
        PanelSection(stringResource(R.string.studio_motion_categories)) {
            MotionCategory.entries.forEach { cat ->
                val on = m.enabled(cat)
                ToggleRow(categoryLabel(cat), on, { v -> set("Motion category", "cat.$cat") { it.copy(disabledCategories = if (v) it.disabledCategories - cat else it.disabledCategories + cat) } })
                if (on) StudioSlider(controller, stringResource(R.string.studio_category_duration), m.scale(cat), { v -> set("Motion category", "scale.$cat") { it.copy(categoryScale = it.categoryScale + (cat to v)) } }, 0.25f..2f, { "×%.2f".format(it) })
            }
        }
        PanelSection(stringResource(R.string.studio_reduce_motion)) {
            ChoiceChips(
                null, ReduceMotionMode.entries, m.reduceMotion,
                { stringResource(when (it) { ReduceMotionMode.FollowSystem -> R.string.studio_reduce_system; ReduceMotionMode.On -> R.string.studio_reduce_on; ReduceMotionMode.Off -> R.string.studio_reduce_off }) },
                { v -> set("Reduced motion", "reduce") { it.copy(reduceMotion = v) } },
            )
            PanelNote(stringResource(R.string.studio_reduce_motion_note))
        }
        Spacer(Modifier.height(24.dp))
    }
}

/** Plays the theme's card spring and stagger on a sample, so changes can be felt before saving. */
@Composable
private fun MotionPreview(theme: ThemeSpec) {
    val scope = rememberCoroutineScope()
    Box(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 8.dp).height(112.dp).clip(RoundedCornerShape(24.dp)).background(Aura.colors.surface.copy(alpha = 0.5f))) {
        AuraTheme(theme) {
            val motion = Aura.motion
            val card = remember { Animatable(0f) }
            val dots = remember { List(5) { Animatable(0f) } }
            val stagger = if (theme.motion.stagger) theme.motion.staggerMs.toLong() else 0L
            BoxWithConstraints(Modifier.fillMaxSize().padding(14.dp)) {
                val travel = maxWidth - 72.dp
                Box(
                    Modifier.size(72.dp, 44.dp).graphicsLayer { translationX = travel.toPx() * card.value }
                        .clip(RoundedCornerShape(16.dp)).background(Aura.colors.primary.copy(alpha = 0.85f)),
                )
                Row(Modifier.align(Alignment.BottomStart), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    dots.forEach { d ->
                        Box(Modifier.size(14.dp).graphicsLayer { translationY = -24.dp.toPx() * d.value }.clip(CircleShape).background(Aura.colors.secondary))
                    }
                }
                AuraButton(
                    stringResource(R.string.studio_play), {
                        val target = if (card.targetValue < 0.5f) 1f else 0f
                        scope.launch { card.animateTo(target, motion.spring(MotionCategory.Cards)) }
                        dots.forEachIndexed { i, d ->
                            scope.launch {
                                delay(stagger * i)
                                d.animateTo(target, motion.spring(MotionCategory.Feedback))
                            }
                        }
                    },
                    Modifier.align(Alignment.BottomEnd), icon = AuraIcons.Play, style = AuraButtonStyle.Tonal, compact = true,
                )
            }
        }
    }
}

@Composable
private fun LayerAnimationEditor(controller: StudioController, layer: LayerSpec) {
    val context = LocalContext.current
    val a = layer.animation
    fun set(label: String, key: String, change: (com.aura.core.model.scene.LayerAnimation) -> com.aura.core.model.scene.LayerAnimation) =
        controller.updateLayer(layer.id, label, "anim.$key:${layer.id}") { it.copy(animation = change(it.animation)) }
    PanelSection(stringResource(R.string.studio_layer_animation, layerTitle(layer))) {
        ChoiceChips(null, AnimationKind.entries, a.kind, { animationLabel(it) }, { v -> set("Layer animation", "kind") { it.copy(kind = v) } })
        if (a.kind != AnimationKind.None) {
            StudioSlider(controller, stringResource(R.string.studio_amplitude), a.amplitude, { v -> set("Animation amplitude", "amplitude") { it.copy(amplitude = v) } }, 0f..3f, { "×%.1f".format(it) })
            StudioSlider(controller, stringResource(R.string.studio_period), a.periodSec, { v -> set("Animation period", "period") { it.copy(periodSec = v) } }, 1f..30f, { context.getString(R.string.studio_seconds, it.roundToInt()) })
            StudioSlider(controller, stringResource(R.string.studio_phase), a.phase, { v -> set("Animation phase", "phase") { it.copy(phase = v) } })
        }
    }
}

@Composable
private fun easingLabel(e: EasingKind): String = stringResource(
    when (e) {
        EasingKind.Standard -> R.string.studio_easing_standard
        EasingKind.Emphasized -> R.string.studio_easing_emphasized
        EasingKind.Decelerate -> R.string.studio_easing_decelerate
        EasingKind.Accelerate -> R.string.studio_easing_accelerate
        EasingKind.Linear -> R.string.studio_easing_linear
        EasingKind.Custom -> R.string.studio_easing_custom
    },
)

@Composable
private fun transitionLabel(t: TransitionStyle): String = stringResource(
    when (t) {
        TransitionStyle.Fade -> R.string.studio_transition_fade
        TransitionStyle.Slide -> R.string.studio_transition_slide
        TransitionStyle.Zoom -> R.string.studio_transition_zoom
        TransitionStyle.Depth -> R.string.studio_transition_depth
        TransitionStyle.Morph -> R.string.studio_transition_morph
        TransitionStyle.Liquid -> R.string.studio_transition_liquid
    },
)

@Composable
private fun launchLabel(s: AppLaunchStyle): String = stringResource(
    when (s) {
        AppLaunchStyle.System -> R.string.studio_launch_system
        AppLaunchStyle.Fade -> R.string.studio_transition_fade
        AppLaunchStyle.SlideUp -> R.string.studio_launch_slide_up
        AppLaunchStyle.Zoom -> R.string.studio_transition_zoom
        AppLaunchStyle.ScaleFromCard -> R.string.studio_launch_from_card
        AppLaunchStyle.ClipReveal -> R.string.studio_launch_reveal
        AppLaunchStyle.Depth -> R.string.studio_transition_depth
    },
)

@Composable
private fun categoryLabel(c: MotionCategory): String = stringResource(
    when (c) {
        MotionCategory.Navigation -> R.string.studio_motion_cat_navigation
        MotionCategory.Cards -> R.string.studio_motion_cat_cards
        MotionCategory.Ambient -> R.string.studio_motion_cat_ambient
        MotionCategory.Widgets -> R.string.studio_motion_cat_widgets
        MotionCategory.Menus -> R.string.studio_motion_cat_menus
        MotionCategory.Assistant -> R.string.studio_motion_cat_assistant
        MotionCategory.Feedback -> R.string.studio_motion_cat_feedback
        MotionCategory.AppLaunch -> R.string.studio_motion_cat_app_launch
    },
)

@Composable
private fun animationLabel(a: AnimationKind): String = stringResource(
    when (a) {
        AnimationKind.None -> R.string.studio_anim_none
        AnimationKind.Float -> R.string.studio_anim_float
        AnimationKind.Pulse -> R.string.studio_anim_pulse
        AnimationKind.Rotate -> R.string.studio_anim_rotate
        AnimationKind.Drift -> R.string.studio_anim_drift
        AnimationKind.Shimmer -> R.string.studio_anim_shimmer
        AnimationKind.Breathe -> R.string.studio_anim_breathe
        AnimationKind.Sway -> R.string.studio_anim_sway
        AnimationKind.Orbit -> R.string.studio_anim_orbit
    },
)
