package com.aura.app.shell

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.aura.app.AuraGraph
import com.aura.launcher.R
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraSlider
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.SectionHeader
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.capability.Capability
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.press
import com.aura.core.widgets.toolIcon
import com.aura.core.widgets.toolLabel

/**
 * Quick Tools: every tool with its real state (torch, Do Not Disturb), tools that need a
 * permission marked as such, brightness when Aura may change it, and a quick note.
 */
@Composable
fun QuickToolsScreen(graph: AuraGraph, argument: String?, modifier: Modifier = Modifier, onBack: () -> Unit) {
    val env = LocalWidgetEnvironment.current ?: return
    val toggles by env.toggles.collectAsState()
    val caps by graph.capabilities.state.collectAsState()
    val canWrite = caps[Capability.WriteSettings]?.granted == true
    var brightness by remember { mutableFloatStateOf(graph.tools.brightness() ?: 0.5f) }
    val c = Aura.colors
    Column(modifier.fillMaxSize()) {
        AuraTopBar(stringResource(R.string.tools_title), onBack = onBack)
        LazyVerticalGrid(
            GridCells.Adaptive(104.dp), Modifier.fillMaxSize().navigationBarsPadding(),
            contentPadding = PaddingValues(16.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            // The user's panel tools first, in their order, then the rest.
            val chosen = graph.config.current.quickTiles.tools
            val tools = (chosen + (QuickToolId.entries - chosen.toSet())).filter { it != QuickToolId.Brightness && it != QuickToolId.Notes }
            items(tools, key = { it.name }) { tool ->
                val state = toggles.firstOrNull { it.tool == tool }
                val on = state?.on == true
                Column(
                    Modifier.aspectRatio(1f).auraSurface(Aura.theme.material(if (on) MaterialRoles.ACCENT else MaterialRoles.CARD), Aura.theme.widgetShape)
                        .press(onClick = { env.tool(tool) }).padding(10.dp),
                    horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
                ) {
                    Icon(toolIcon(tool), null, Modifier.size(26.dp), tint = if (on) c.primary else if (state?.available == false) c.onSurfaceMuted else c.onSurface)
                    Spacer(Modifier.height(6.dp))
                    Text(toolLabel(tool), style = Aura.typography.caption, color = c.onSurface, textAlign = TextAlign.Center, maxLines = 2)
                    if (state?.available == false) Icon(AuraIcons.Lock, stringResource(R.string.tools_needs_permission), Modifier.padding(top = 2.dp).size(12.dp), tint = c.warning)
                }
            }
            item(span = { GridItemSpan(maxLineSpan) }, key = "brightness") {
                Column(Modifier.fillMaxWidth().padding(top = 8.dp)) {
                    SectionHeader(stringResource(R.string.tools_brightness))
                    if (canWrite) AuraSlider(brightness, { brightness = it; graph.tools.setBrightness(it) }, Modifier.fillMaxWidth().padding(horizontal = 8.dp))
                    else AuraButton(stringResource(R.string.tools_allow_brightness), { env.requestCapability(Capability.WriteSettings) }, Modifier.fillMaxWidth(), icon = AuraIcons.Sun, style = AuraButtonStyle.Tonal)
                }
            }
            item(span = { GridItemSpan(maxLineSpan) }, key = "note") {
                val config by graph.config.state.collectAsState()
                Column(Modifier.fillMaxWidth().padding(top = 8.dp)) {
                    SectionHeader(stringResource(R.string.tools_note))
                    AuraTextField(
                        config.quickTiles.quickNote, { text -> graph.config.update { it.copy(quickTiles = it.quickTiles.copy(quickNote = text.take(4_000))) } },
                        Modifier.fillMaxWidth().height(if (argument == "note") 240.dp else 160.dp),
                        placeholder = stringResource(R.string.tools_note_hint), singleLine = false,
                    )
                }
            }
        }
    }
}
