package com.aura.app.overlay

import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import com.aura.app.AuraGraph
import com.aura.app.shell.rememberRenderQuality
import com.aura.core.design.theme.AuraTheme

/** The user's theme and render quality in windows above other apps, as in Aura's own screens. */
@Composable
fun OverlayTheme(graph: AuraGraph, content: @Composable () -> Unit) {
    val config by graph.config.state.collectAsState()
    val quality = rememberRenderQuality(graph, config.performance)
    AuraTheme(config.theme, quality = quality, content = content)
}
