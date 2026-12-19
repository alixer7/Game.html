package com.aura.app.tiles

import android.content.Intent
import android.graphics.Color as AndroidColor
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.lifecycle.lifecycleScope
import com.aura.app.AuraGraph
import com.aura.app.auraGraph
import com.aura.app.shell.rememberRenderQuality
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.IconBadge
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import com.aura.core.system.AuraLinks
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityText
import com.aura.core.system.edge.EdgePanelHosting
import com.aura.core.system.tasks.AuraAccessibilityService
import com.aura.core.system.tools.ToolOutcome
import com.aura.core.widgets.toolIcon
import com.aura.core.widgets.toolLabel
import com.aura.launcher.R
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch

/** Something the panel has to tell the user instead of running a tool. */
internal sealed interface PanelNotice {
    data class Needs(val capability: Capability) : PanelNotice
    data object EdgeOff : PanelNotice
    data object NoFrontApp : PanelNotice
    data class Unavailable(val reason: String) : PanelNotice
}

/**
 * Aura Tools over the current app, opened from Quick Settings. It shows the tools the user chose
 * for the panel with their real state, or runs one tool straight away (a tile's own tool) and is
 * gone before that tool acts on the screen. When a tool needs a permission it says which and
 * offers the page where it is granted, instead of failing silently.
 */
class ToolsPanelActivity : ComponentActivity() {
    private val graph: AuraGraph get() = auraGraph
    private val notice = mutableStateOf<PanelNotice?>(null)
    private val showPanel = mutableStateOf(true)
    private var frontApp: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.auto(AndroidColor.TRANSPARENT, AndroidColor.TRANSPARENT), SystemBarStyle.auto(AndroidColor.TRANSPARENT, AndroidColor.TRANSPARENT))
        super.onCreate(savedInstanceState)
        frontApp = intent.getStringExtra(EXTRA_FRONT_APP)?.takeIf { it != packageName }
        val run = intent.getStringExtra(EXTRA_RUN)?.let { name -> QuickToolId.entries.firstOrNull { it.name == name } }
        // A tile's own tool runs without showing the panel; it only appears if there is something to say.
        showPanel.value = run == null
        setContent {
            val config by graph.config.state.collectAsState()
            AuraTheme(config.theme, quality = rememberRenderQuality(graph, config.performance)) {
                val visible by showPanel
                val currentNotice by notice
                ToolsPanel(
                    graph = graph,
                    tools = config.quickTiles.tools,
                    visible = visible,
                    notice = currentNotice,
                    onTool = ::start,
                    onClose = ::finish,
                    onSettings = { openAura(AuraDestination.Settings, "tiles") },
                    onAllTools = { openAura(AuraDestination.QuickTools, null) },
                    onSetUp = ::setUp,
                )
            }
        }
        if (run != null && savedInstanceState == null) start(run)
    }

    private fun start(tool: QuickToolId) {
        notice.value = null
        when (kindOf(tool)) {
            TileToolKind.Toggle -> lifecycleScope.launch { report(graph.tools.run(tool, this@ToolsPanelActivity)) }
            TileToolKind.Screen -> when {
                tool == QuickToolId.EdgePanel -> {
                    val hosting = graph.edge.hosting.value
                    if (hosting == EdgePanelHosting.Accessibility || hosting == EdgePanelHosting.Overlay) leave { graph.edge.openPanel() }
                    else show(PanelNotice.EdgeOff)
                }
                tool != QuickToolId.VolumePanel && !AuraAccessibilityService.connected.value -> show(PanelNotice.Needs(Capability.Accessibility))
                // A screenshot waits for the shade and this window to be gone, so it shows the app.
                else -> leave(if (tool == QuickToolId.Screenshot) 650L else 250L) { graph.tools.run(tool) }
            }
            TileToolKind.System -> lifecycleScope.launch {
                val outcome = if (tool == QuickToolId.AppInfo) {
                    val pkg = frontApp
                    if (pkg == null) { show(PanelNotice.NoFrontApp); return@launch }
                    graph.tasks.openAppInfo(pkg)
                    ToolOutcome.OpenedSystemUi
                } else {
                    graph.tools.run(tool, this@ToolsPanelActivity)
                }
                if (outcome == ToolOutcome.Done || outcome == ToolOutcome.OpenedSystemUi) finish() else report(outcome)
            }
            TileToolKind.InApp -> lifecycleScope.launch { report(graph.tools.run(tool, this@ToolsPanelActivity)) }
        }
    }

    /** Closes the panel, then runs [action] once the app behind is back in front. */
    private fun leave(delayMs: Long = 250L, action: suspend () -> Unit) {
        showPanel.value = false
        finish()
        graph.scope.launch {
            delay(delayMs)
            action()
        }
    }

    private fun report(outcome: ToolOutcome) {
        when (outcome) {
            ToolOutcome.Done, ToolOutcome.OpenedSystemUi -> if (!showPanel.value) finish()
            is ToolOutcome.Navigate -> openAura(outcome.destination, outcome.argument)
            is ToolOutcome.NeedsCapability -> show(PanelNotice.Needs(outcome.capability))
            is ToolOutcome.Unavailable -> show(PanelNotice.Unavailable(outcome.reason))
        }
    }

    private fun show(n: PanelNotice) {
        notice.value = n
        showPanel.value = true
    }

    private fun setUp(n: PanelNotice) {
        when (n) {
            is PanelNotice.Needs -> openAura(AuraDestination.Settings, "permissions:${n.capability.key}")
            PanelNotice.EdgeOff -> openAura(AuraDestination.EdgePanelSettings, null)
            else -> Unit
        }
    }

    private fun openAura(destination: AuraDestination, argument: String?) {
        runCatching { startActivity(AuraLinks.intent(this, destination, argument)) }
        finish()
    }

    override fun finish() {
        super.finish()
        @Suppress("DEPRECATION")
        overridePendingTransition(0, android.R.anim.fade_out)
    }

    companion object {
        const val EXTRA_RUN = "com.aura.extra.TILE_TOOL"
        const val EXTRA_FRONT_APP = "com.aura.extra.FRONT_APP"

        fun intent(context: android.content.Context, tool: QuickToolId? = null): Intent =
            Intent(context, ToolsPanelActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                .apply { if (tool != null) putExtra(EXTRA_RUN, tool.name) }
    }
}

/** A tool's live state for the panel: on/off for switches, and whether it can run right now. */
private data class PanelToolState(val on: Boolean?, val ready: Boolean)

@Composable
internal fun ToolsPanel(
    graph: AuraGraph,
    tools: List<QuickToolId>,
    visible: Boolean,
    notice: PanelNotice?,
    onTool: (QuickToolId) -> Unit,
    onClose: () -> Unit,
    onSettings: () -> Unit,
    onAllTools: () -> Unit,
    onSetUp: (PanelNotice) -> Unit,
) {
    val states by remember(graph) {
        combine(graph.tools.torchOn, graph.tools.dndOn, AuraAccessibilityService.connected, graph.capabilities.state, graph.edge.hosting) { _, _, _, _, _ ->
            QuickToolId.entries.associateWith { PanelToolState(graph.tools.state(it), graph.toolReady(it)) }
        }
    }.collectAsState(QuickToolId.entries.associateWith { PanelToolState(graph.tools.state(it), graph.toolReady(it)) })
    ToolsPanelContent(tools, states.mapValues { it.value.on to it.value.ready }, visible, notice, onTool, onClose, onSettings, onAllTools, onSetUp)
}

/** The panel itself, separate from Aura's services so it can be previewed and tested. */
@Composable
internal fun ToolsPanelContent(
    tools: List<QuickToolId>,
    states: Map<QuickToolId, Pair<Boolean?, Boolean>>,
    visible: Boolean,
    notice: PanelNotice?,
    onTool: (QuickToolId) -> Unit,
    onClose: () -> Unit,
    onSettings: () -> Unit,
    onAllTools: () -> Unit,
    onSetUp: (PanelNotice) -> Unit,
) {
    val c = Aura.colors
    val enter = remember { androidx.compose.animation.core.MutableTransitionState(false) }
    LaunchedEffect(visible) { enter.targetState = visible }
    Box(Modifier.fillMaxSize()) {
        if (visible) {
            Box(
                Modifier.fillMaxSize().background(Color.Black.copy(alpha = 0.32f))
                    .clickable(remember { MutableInteractionSource() }, indication = null, onClick = onClose),
            )
        }
        AnimatedVisibility(
            enter,
            Modifier.align(Alignment.BottomCenter),
            enter = slideInVertically(Aura.motion.spring<IntOffset>(MotionCategory.Menus)) { it / 3 } + fadeIn(Aura.motion.fade<Float>(160)),
            exit = slideOutVertically(Aura.motion.fade<IntOffset>(120)) { it / 3 } + fadeOut(Aura.motion.fade<Float>(120)),
        ) {
            Column(
                Modifier.navigationBarsPadding().padding(12.dp).widthIn(max = 520.dp).fillMaxWidth()
                    .auraSurface(Aura.theme.material(MaterialRoles.SHEET), RoundedCornerShape(30.dp))
                    .clickable(remember { MutableInteractionSource() }, indication = null) {}
                    .padding(start = 16.dp, end = 8.dp, top = 12.dp, bottom = 16.dp),
            ) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconBadge(AuraIcons.Spark, c.primary)
                    Spacer(Modifier.size(12.dp))
                    Text(stringResource(R.string.panel_title), style = Aura.typography.headline, color = c.onSurface, modifier = Modifier.weight(1f))
                    IconButton(onClick = onAllTools) { Icon(AuraIcons.Apps, stringResource(R.string.panel_all_tools), tint = c.onSurfaceMuted) }
                    IconButton(onClick = onSettings) { Icon(AuraIcons.Tune, stringResource(R.string.panel_tile_settings), tint = c.onSurfaceMuted) }
                }
                Spacer(Modifier.height(10.dp))
                if (tools.isEmpty()) {
                    Text(stringResource(R.string.panel_empty), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(end = 8.dp, bottom = 4.dp))
                }
                Column(Modifier.padding(end = 8.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    tools.chunked(4).forEach { row ->
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            row.forEach { tool ->
                                val (on, ready) = states[tool] ?: (null to true)
                                ToolCell(tool, on, ready, Modifier.weight(1f)) { onTool(tool) }
                            }
                            repeat(4 - row.size) { Spacer(Modifier.weight(1f)) }
                        }
                    }
                }
                if (notice != null) NoticeRow(notice, onSetUp)
            }
        }
    }
}

@Composable
private fun ToolCell(tool: QuickToolId, on: Boolean?, ready: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val c = Aura.colors
    val onText = stringResource(R.string.tile_on)
    val offText = stringResource(R.string.tile_off)
    val needs = stringResource(R.string.tile_needs_setup)
    Column(
        modifier.aspectRatio(0.92f)
            .auraSurface(Aura.theme.material(if (on == true) MaterialRoles.ACCENT else MaterialRoles.CARD), RoundedCornerShape(22.dp))
            .clickable(role = Role.Button, onClick = onClick)
            .semantics { stateDescription = listOfNotNull(on?.let { if (it) onText else offText }, needs.takeIf { !ready }).joinToString(", ") }
            .padding(6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
    ) {
        Box {
            Icon(toolIcon(tool), null, Modifier.size(26.dp), tint = if (on == true) c.primary else if (!ready) c.onSurfaceMuted else c.onSurface)
            if (!ready) Icon(AuraIcons.Lock, null, Modifier.align(Alignment.BottomEnd).size(11.dp), tint = c.warning)
        }
        Spacer(Modifier.height(6.dp))
        Text(toolLabel(tool), style = Aura.typography.caption, color = c.onSurface, textAlign = TextAlign.Center, maxLines = 2)
    }
}

@Composable
private fun NoticeRow(notice: PanelNotice, onSetUp: (PanelNotice) -> Unit) {
    val c = Aura.colors
    val text = when (notice) {
        is PanelNotice.Needs -> stringResource(R.string.panel_needs, stringResource(CapabilityText.title(notice.capability)))
        PanelNotice.EdgeOff -> stringResource(R.string.panel_edge_off)
        PanelNotice.NoFrontApp -> stringResource(R.string.panel_no_front_app)
        is PanelNotice.Unavailable -> stringResource(
            when (notice.reason) {
                "no_flash" -> R.string.shell_no_flash
                "no_nfc" -> R.string.shell_no_nfc
                "no_app" -> R.string.shell_no_app
                else -> R.string.shell_tool_failed
            },
        )
    }
    Row(Modifier.fillMaxWidth().padding(top = 14.dp, end = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(AuraIcons.Warning, null, Modifier.size(20.dp), tint = c.warning)
        Spacer(Modifier.size(10.dp))
        Text(text, style = Aura.typography.bodySmall, color = c.onSurface, modifier = Modifier.weight(1f))
        if (notice is PanelNotice.Needs || notice == PanelNotice.EdgeOff) {
            Spacer(Modifier.size(8.dp))
            AuraButton(stringResource(R.string.panel_set_up), { onSetUp(notice) }, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}
