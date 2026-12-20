package com.aura.core.design.nav

import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.runtime.Composable
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.model.theme.NavBarStyle
import com.aura.core.model.theme.NavStyleSpec

/** Height Aura's bottom bar takes from the bottom of the screen, including Android's navigation bar. */
@Composable
fun navBarHeight(spec: NavStyleSpec): Dp {
    val system = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    return when (spec.style) {
        NavBarStyle.FloatingPill, NavBarStyle.Orbital -> spec.height.dp + 14.dp + system
        NavBarStyle.Docked -> spec.height.dp + system
        NavBarStyle.Minimal -> spec.height.dp + system
    }
}
