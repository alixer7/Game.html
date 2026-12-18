package com.aura.core.design.components

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import com.aura.core.design.material.auraSurface
import com.aura.core.design.motion.pressFeedback
import com.aura.core.design.motion.staggeredEntrance
import com.aura.core.design.theme.Aura
import com.aura.core.design.util.HapticKind
import com.aura.core.design.util.rememberHaptics
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.theme.GlowSpec
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.MotionCategory

/**
 * The basic Aura surface: a material from the theme library (glass, pearl, titanium...) in the
 * theme's card shape, with light-based press feedback when interactive.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun AuraCard(
    modifier: Modifier = Modifier,
    role: String = MaterialRoles.CARD,
    material: MaterialSpec? = null,
    shape: Shape = Aura.theme.cardShape,
    glow: GlowSpec? = null,
    onClick: (() -> Unit)? = null,
    onLongClick: (() -> Unit)? = null,
    onClickLabel: String? = null,
    feedback: PressFeedback = PressFeedback.Scale,
    contentPadding: PaddingValues = PaddingValues(16.dp),
    content: @Composable BoxScope.() -> Unit,
) {
    val theme = Aura.theme
    val source = remember { MutableInteractionSource() }
    val haptics = rememberHaptics()
    val interactive = onClick != null || onLongClick != null
    val isPressed by source.collectIsPressedAsState()
    val pressed = animateFloatAsState(if (isPressed) 1f else 0f, theme.motion.fade(120), label = "press")
    var m = modifier
    if (interactive) m = m.pressFeedback(source, feedback)
    m = m.auraSurface(material ?: theme.material(role), shape, glow, if (interactive) pressed else null)
    if (interactive) m = m.combinedClickable(
        interactionSource = source, indication = null, role = Role.Button, onClickLabel = onClickLabel,
        onClick = { onClick?.invoke() },
        onLongClick = onLongClick?.let { lc -> { haptics.perform(HapticKind.LongPress); lc() } },
    )
    Box(m.padding(contentPadding), content = content)
}

/** Expressive variant whose entrance follows the Motion Studio's stagger settings. */
@Composable
fun AuraStaggeredCard(
    index: Int,
    modifier: Modifier = Modifier,
    role: String = MaterialRoles.CARD,
    onClick: (() -> Unit)? = null,
    onLongClick: (() -> Unit)? = null,
    contentPadding: PaddingValues = PaddingValues(16.dp),
    content: @Composable BoxScope.() -> Unit,
) = AuraCard(
    modifier.staggeredEntrance(index, MotionCategory.Cards),
    role = role, onClick = onClick, onLongClick = onLongClick, contentPadding = contentPadding, content = content,
)
