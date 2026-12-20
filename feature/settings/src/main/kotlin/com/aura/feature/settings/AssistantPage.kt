package com.aura.feature.settings

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraBottomSheet
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.SliderRow
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.AssistantEffort
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.InterruptionLevel
import com.aura.core.model.config.ProviderKind
import com.aura.core.model.config.SpeakingStyle
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.capability.Capability
import com.aura.core.system.edge.EdgePanelHosting
import java.time.LocalTime
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle

/** Models offered for the Claude provider (the first is the default). */
internal val CLAUDE_MODELS = listOf("claude-opus-5-5" to "Claude Opus 5.5", "claude-sonnet-5-5" to "Claude Sonnet 5.5", "claude-haiku-5-5" to "Claude Haiku 5.5")

/**
 * Luma: voice and personality, when it may speak up, the floating companion, and where its
 * intelligence runs. Device functions never need an external service; Claude is used only after
 * explicit consent, with a key stored encrypted on the device and per-category sharing switches.
 */
@Composable
internal fun AssistantPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val hasKey by controller.hasApiKey.collectAsState()
    val luma = config.luma
    val provider = luma.provider
    var askConsent by remember { mutableStateOf(false) }
    var editKey by remember { mutableStateOf(false) }
    val claude = provider.kind == ProviderKind.Claude && provider.consentGiven
    val floating by controller.floatingLuma.collectAsState()
    val accessibility = caps[Capability.Accessibility]?.granted == true
    val overlay = caps[Capability.Overlay]?.granted == true
    var pickingRule by rememberSaveable { mutableStateOf(false) }
    SettingsPageScaffold(stringResource(R.string.set_assistant), onBack, bottomInset) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconBadge(AuraIcons.Luma, Aura.colors.cyan, size = 52.dp)
                    Spacer(Modifier.width(14.dp))
                    Column(Modifier.weight(1f)) {
                        Text(stringResource(R.string.set_luma_title), style = Aura.typography.title, color = Aura.colors.onSurface)
                        Text(stringResource(R.string.set_luma_body), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                    }
                }
            }
        }
        item {
            SettingsGroup(null) {
                ToggleRow(stringResource(R.string.set_luma_enabled), luma.enabled, { on -> controller.updateLuma { it.copy(enabled = on) } }, icon = AuraIcons.Luma)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_luma_voice)) {
                ToggleRow(stringResource(R.string.set_luma_speak), luma.voice, { on -> controller.updateLuma { it.copy(voice = on) } }, subtitle = stringResource(R.string.set_luma_speak_sub), icon = AuraIcons.Speaker)
                ChipSetting(
                    stringResource(R.string.set_luma_style), SpeakingStyle.entries, luma.style,
                    { stringResource(when (it) { SpeakingStyle.Calm -> R.string.set_style_calm; SpeakingStyle.Cheerful -> R.string.set_style_cheerful; SpeakingStyle.Concise -> R.string.set_style_concise; SpeakingStyle.Playful -> R.string.set_style_playful }) },
                    { s -> controller.updateLuma { it.copy(style = s) } },
                )
                SliderRow(stringResource(R.string.set_luma_rate), luma.speechRate, { v -> controller.updateLuma { it.copy(speechRate = v) } }, valueRange = 0.6f..1.6f, valueLabel = { "%.1f×".format(it) }, enabled = luma.voice)
                SliderRow(stringResource(R.string.set_luma_pitch), luma.speechPitch, { v -> controller.updateLuma { it.copy(speechPitch = v) } }, valueRange = 0.7f..1.5f, valueLabel = { "%.1f×".format(it) }, enabled = luma.voice)
                ToggleRow(stringResource(R.string.set_luma_read_notifications), luma.speakNotifications, { on -> controller.updateLuma { it.copy(speakNotifications = on) } }, subtitle = stringResource(R.string.set_luma_read_notifications_sub), enabled = luma.voice)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_luma_proactive)) {
                ChipSetting(
                    stringResource(R.string.set_luma_interruptions), InterruptionLevel.entries, luma.interruption,
                    { stringResource(when (it) { InterruptionLevel.Silent -> R.string.set_int_silent; InterruptionLevel.Essential -> R.string.set_int_essential; InterruptionLevel.Balanced -> R.string.set_int_balanced; InterruptionLevel.Proactive -> R.string.set_int_proactive }) },
                    { l -> controller.updateLuma { it.copy(interruption = l) } },
                    subtitle = stringResource(when (luma.interruption) { InterruptionLevel.Silent -> R.string.set_int_silent_sub; InterruptionLevel.Essential -> R.string.set_int_essential_sub; InterruptionLevel.Balanced -> R.string.set_int_balanced_sub; InterruptionLevel.Proactive -> R.string.set_int_proactive_sub }),
                )
                val quiet = luma.quietStart != null && luma.quietEnd != null
                ToggleRow(stringResource(R.string.set_quiet_hours), quiet, { on -> controller.updateLuma { it.copy(quietStart = if (on) 23 * 60 else null, quietEnd = if (on) 7 * 60 else null) } }, subtitle = stringResource(R.string.set_quiet_hours_sub), icon = AuraIcons.Moon)
                if (quiet) {
                    TimeStepper(stringResource(R.string.set_quiet_from), luma.quietStart!!) { v -> controller.updateLuma { it.copy(quietStart = v) } }
                    TimeStepper(stringResource(R.string.set_quiet_until), luma.quietEnd!!) { v -> controller.updateLuma { it.copy(quietEnd = v) } }
                }
                ToggleRow(stringResource(R.string.set_luma_monitoring), luma.proactiveMonitoring, { on -> controller.updateLuma { it.copy(proactiveMonitoring = on) } }, subtitle = stringResource(R.string.set_luma_monitoring_sub), icon = AuraIcons.Pulse)
                if (luma.proactiveMonitoring) {
                    SliderRow(stringResource(R.string.set_warn_battery), luma.batteryLowPercent.toFloat(), { v -> controller.updateLuma { it.copy(batteryLowPercent = v.toInt()) } }, valueRange = 5f..30f, steps = 24, valueLabel = { "${it.toInt()}%" })
                    SliderRow(stringResource(R.string.set_warn_temperature), luma.temperatureWarnC, { v -> controller.updateLuma { it.copy(temperatureWarnC = v) } }, valueRange = 38f..50f, steps = 11, valueLabel = { "${it.toInt()} °C" })
                    SliderRow(stringResource(R.string.set_warn_memory), luma.memoryWarnPercent.toFloat(), { v -> controller.updateLuma { it.copy(memoryWarnPercent = v.toInt()) } }, valueRange = 80f..98f, steps = 17, valueLabel = { "${it.toInt()}%" })
                    SliderRow(stringResource(R.string.set_warn_storage), luma.storageWarnPercent.toFloat(), { v -> controller.updateLuma { it.copy(storageWarnPercent = v.toInt()) } }, valueRange = 85f..99f, steps = 13, valueLabel = { "${it.toInt()}%" })
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_luma_floating)) {
                ToggleRow(stringResource(R.string.set_luma_floating_on), luma.floating, { on -> controller.updateLuma { it.copy(floating = on) } }, subtitle = stringResource(R.string.set_luma_floating_sub), icon = AuraIcons.Window, enabled = luma.enabled)
                if (luma.enabled && luma.floating) {
                    FloatingStatus(
                        floating, accessibility, overlay,
                        onAccessibility = { controller.request(Capability.Accessibility) },
                        onOverlay = { controller.request(Capability.Overlay) },
                    )
                }
                SliderRow(stringResource(R.string.set_luma_size), luma.size, { v -> controller.updateLuma { it.copy(size = v) } }, valueRange = 0.6f..1.6f, valueLabel = { "${(it * 100).toInt()}%" })
                SliderRow(stringResource(R.string.set_luma_opacity), luma.opacity, { v -> controller.updateLuma { it.copy(opacity = v) } }, valueRange = 0.3f..1f)
                SegmentedSetting(
                    stringResource(R.string.set_luma_dock), EdgeSide.entries, luma.dockSide,
                    { stringResource(if (it == EdgeSide.Left) R.string.set_side_left else R.string.set_side_right) },
                    { s -> controller.updateLuma { it.copy(dockSide = s) } },
                )
                ToggleRow(stringResource(R.string.set_luma_hide_fullscreen), luma.hideInFullscreen, { on -> controller.updateLuma { it.copy(hideInFullscreen = on) } })
                ToggleRow(stringResource(R.string.set_luma_hide_games), luma.hideInGames, { on -> controller.updateLuma { it.copy(hideInGames = on) } })
            }
        }
        item {
            AppRulesGroup(
                controller, luma.appRules, accessibility,
                onSet = { pkg, rule -> controller.updateLuma { it.copy(appRules = if (rule == null) it.appRules - pkg else it.appRules + (pkg to rule)) } },
                onAdd = { pickingRule = true },
            )
        }
        item {
            SettingsGroup(stringResource(R.string.set_luma_brain)) {
                SegmentedSetting(
                    stringResource(R.string.set_provider), ProviderKind.entries, if (claude) ProviderKind.Claude else ProviderKind.Local,
                    { stringResource(if (it == ProviderKind.Local) R.string.set_provider_local else R.string.set_provider_claude) },
                    { k -> if (k == ProviderKind.Claude && !provider.consentGiven) askConsent = true else controller.setProvider(k) },
                    subtitle = stringResource(if (claude) R.string.set_provider_claude_sub else R.string.set_provider_local_sub),
                )
                if (claude) {
                    NavRow(
                        stringResource(R.string.set_api_key), { editKey = true },
                        subtitle = stringResource(if (hasKey) R.string.set_api_key_saved else R.string.set_api_key_missing), icon = AuraIcons.Key,
                        trailing = { if (!hasKey) StatusPill(stringResource(R.string.set_needed), Aura.colors.warning) },
                    )
                    ChipSetting(stringResource(R.string.set_model), CLAUDE_MODELS.map { it.first }, provider.model, { id -> CLAUDE_MODELS.first { it.first == id }.second }, { m -> controller.updateSharing { it.copy(model = m) } })
                    SegmentedSetting(
                        stringResource(R.string.set_effort), AssistantEffort.entries, provider.effort,
                        { stringResource(when (it) { AssistantEffort.Low -> R.string.set_effort_low; AssistantEffort.Medium -> R.string.set_effort_medium; AssistantEffort.High -> R.string.set_effort_high }) },
                        { e -> controller.updateSharing { it.copy(effort = e) } }, subtitle = stringResource(R.string.set_effort_sub),
                    )
                }
                Note(stringResource(R.string.set_local_always), icon = AuraIcons.Shield)
            }
        }
        if (claude) {
            item {
                SettingsGroup(stringResource(R.string.set_sharing)) {
                    Note(stringResource(R.string.set_sharing_intro))
                    ToggleRow(stringResource(R.string.set_share_device), provider.shareDeviceStatus, { on -> controller.updateSharing { it.copy(shareDeviceStatus = on) } }, subtitle = stringResource(R.string.set_share_device_sub))
                    ToggleRow(stringResource(R.string.set_share_apps), provider.shareAppNames, { on -> controller.updateSharing { it.copy(shareAppNames = on) } })
                    ToggleRow(stringResource(R.string.set_share_notifications), provider.shareNotifications, { on -> controller.updateSharing { it.copy(shareNotifications = on) } }, subtitle = stringResource(R.string.set_share_notifications_sub))
                    ToggleRow(stringResource(R.string.set_share_contacts), provider.shareContactNames, { on -> controller.updateSharing { it.copy(shareContactNames = on) } })
                    ToggleRow(stringResource(R.string.set_share_files), provider.shareFileNames, { on -> controller.updateSharing { it.copy(shareFileNames = on) } })
                    Box(Modifier.padding(start = 20.dp, top = 4.dp, bottom = 12.dp)) {
                        AuraButton(stringResource(R.string.set_withdraw), controller::revokeProviderConsent, style = AuraButtonStyle.Outline, compact = true, icon = AuraIcons.Close)
                    }
                }
            }
        }
    }
    if (pickingRule) {
        AppRulePicker(
            controller, luma.appRules.keys,
            onPick = { pkg -> controller.updateLuma { it.copy(appRules = it.appRules + (pkg to AppVisibility.Hidden)) } },
            onDismiss = { pickingRule = false },
        )
    }
    if (askConsent) {
        AuraDialog(
            onDismissRequest = { askConsent = false },
            title = stringResource(R.string.set_consent_title),
            icon = AuraIcons.Shield,
            message = stringResource(R.string.set_consent_body),
            confirmText = stringResource(R.string.set_consent_agree),
            onConfirm = { askConsent = false; controller.setProvider(ProviderKind.Claude, consent = true) },
            dismissText = stringResource(R.string.set_cancel),
        )
    }
    if (editKey) {
        var text by remember { mutableStateOf("") }
        AuraDialog(
            onDismissRequest = { editKey = false },
            title = stringResource(R.string.set_api_key),
            icon = AuraIcons.Key,
            confirmText = stringResource(R.string.set_save),
            onConfirm = { editKey = false; controller.saveApiKey(text) },
            dismissText = stringResource(if (hasKey) R.string.set_api_key_remove else R.string.set_cancel),
        ) {
            Text(stringResource(R.string.set_api_key_body), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
            Spacer(Modifier.height(10.dp))
            AuraTextField(text, { text = it.trim() }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.set_api_key_hint), singleLine = true, secret = true)
            if (hasKey) {
                Spacer(Modifier.height(8.dp))
                AuraButton(stringResource(R.string.set_api_key_remove), { editKey = false; controller.clearApiKey() }, style = AuraButtonStyle.Danger, compact = true, icon = AuraIcons.Trash)
            }
        }
    }
}

/** A time of day changed in 30-minute steps (minutes from midnight). */
@Composable
private fun TimeStepper(label: String, minutes: Int, onChange: (Int) -> Unit) {
    val formatter = remember { DateTimeFormatter.ofLocalizedTime(FormatStyle.SHORT) }
    val text = LocalTime.of(minutes / 60 % 24, minutes % 60).format(formatter)
    Row(Modifier.fillMaxWidth().padding(start = 78.dp, end = 12.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(label, style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, modifier = Modifier.weight(1f))
        AuraIconButton(AuraIcons.Minus, stringResource(R.string.set_earlier, label), { onChange(Math.floorMod(minutes - 30, 24 * 60)) }, size = 40.dp)
        Text(text, style = Aura.typography.title, color = Aura.colors.onSurface, modifier = Modifier.width(76.dp), textAlign = androidx.compose.ui.text.style.TextAlign.Center)
        AuraIconButton(AuraIcons.Plus, stringResource(R.string.set_later, label), { onChange(Math.floorMod(minutes + 30, 24 * 60)) }, size = 40.dp)
    }
}

/** Where floating Luma runs now, and the two ways to let her float when she cannot. */
@Composable
private fun FloatingStatus(hosting: EdgePanelHosting, accessibility: Boolean, overlay: Boolean, onAccessibility: () -> Unit, onOverlay: () -> Unit) {
    val c = Aura.colors
    val (text, color) = when (hosting) {
        EdgePanelHosting.Off -> stringResource(R.string.set_edge_status_off) to c.onSurfaceMuted
        EdgePanelHosting.Accessibility -> stringResource(R.string.set_edge_status_accessibility) to c.success
        EdgePanelHosting.Overlay -> stringResource(R.string.set_edge_status_overlay) to c.success
        EdgePanelHosting.NeedsPermission -> stringResource(R.string.set_edge_status_needs) to c.warning
    }
    Row(Modifier.padding(horizontal = 20.dp, vertical = 4.dp)) { StatusPill(text, color) }
    Text(
        stringResource(
            when (hosting) {
                EdgePanelHosting.Accessibility -> R.string.set_luma_how_accessibility
                EdgePanelHosting.Overlay -> R.string.set_luma_how_overlay
                else -> R.string.set_luma_how
            },
        ),
        style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 6.dp),
    )
    // As for the edge panel, accessibility comes first: no notification, and per-app rules work.
    if (!accessibility) {
        NavRow(stringResource(R.string.set_edge_use_accessibility), onAccessibility, subtitle = stringResource(R.string.set_edge_use_accessibility_sub), icon = AuraIcons.Hand, accent = c.emerald)
    }
    if (!accessibility && !overlay) {
        NavRow(stringResource(R.string.set_edge_use_overlay), onOverlay, subtitle = stringResource(R.string.set_luma_use_overlay_sub), icon = AuraIcons.Layers, accent = c.cyan)
    }
}

/** Per-app visibility: each rule names an app and whether Luma shows, stays tucked away or hides there. */
@Composable
private fun AppRulesGroup(
    controller: SettingsController,
    rules: Map<String, AppVisibility>,
    accessibility: Boolean,
    onSet: (String, AppVisibility?) -> Unit,
    onAdd: () -> Unit,
) {
    val c = Aura.colors
    SettingsGroup(stringResource(R.string.set_luma_rules)) {
        if (rules.isEmpty()) {
            Text(stringResource(R.string.set_luma_rules_none), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 10.dp))
        } else if (!accessibility) {
            Note(stringResource(R.string.set_luma_rules_needs), icon = AuraIcons.Warning, color = c.warning)
        }
        val labels = rules.keys.associateWith { pkg -> controller.appForPackage(pkg)?.let(controller::labelOf) }
        rules.entries.sortedBy { (labels[it.key] ?: it.key).lowercase() }.forEach { (pkg, rule) ->
            val entry = controller.appForPackage(pkg)
            AuraListRow(
                title = labels[pkg] ?: pkg,
                subtitle = if (entry == null) stringResource(R.string.set_edge_pinned_missing) else null,
                maxTitleLines = 2,
                leading = { if (entry != null) AppIcon(controller, entry, 36.dp) else IconBadge(AuraIcons.Apps, c.onSurfaceMuted) },
                trailing = {
                    IconButton(onClick = { onSet(pkg, null) }) {
                        Icon(AuraIcons.Close, stringResource(R.string.set_luma_rule_remove), tint = c.rose)
                    }
                },
            )
            AuraSegmented(
                AppVisibility.entries.map { stringResource(ruleLabel(it)) }, AppVisibility.entries.indexOf(rule),
                { i -> onSet(pkg, AppVisibility.entries[i]) },
                Modifier.fillMaxWidth().padding(start = 70.dp, end = 20.dp, bottom = 10.dp),
            )
        }
        Row(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
            AuraButton(stringResource(R.string.set_luma_rules_add), onAdd, icon = AuraIcons.Plus, style = AuraButtonStyle.Outline, compact = true)
        }
        Text(stringResource(R.string.set_luma_rules_hint), style = Aura.typography.caption, color = c.onSurfaceMuted, modifier = Modifier.padding(start = 20.dp, end = 20.dp, bottom = 10.dp))
    }
}

@Composable
private fun AppRulePicker(controller: SettingsController, taken: Set<String>, onPick: (String) -> Unit, onDismiss: () -> Unit) {
    var query by remember { mutableStateOf("") }
    val all = controller.allApps.collectAsState().value
    val apps = remember(all, query, taken) {
        all.asSequence().filter { it.mainProfile && it.packageName !in taken }
            .map { it to controller.labelOf(it) }
            .filter { (_, label) -> query.isBlank() || label.contains(query.trim(), ignoreCase = true) }
            .distinctBy { it.first.packageName }
            .sortedBy { it.second.lowercase() }
            .toList()
    }
    AuraBottomSheet(onDismiss) {
        Text(stringResource(R.string.set_luma_rules_add), style = Aura.typography.headline, color = Aura.colors.onSurface, modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 20.dp))
        AuraSearchBar(query, { query = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), placeholder = stringResource(R.string.set_apps_search))
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 460.dp), contentPadding = PaddingValues(bottom = 24.dp)) {
            items(apps, key = { it.first.key }) { (entry, label) ->
                AuraListRow(
                    title = label,
                    leading = { AppIcon(controller, entry, 36.dp) },
                    onClick = { onPick(entry.packageName); onDismiss() },
                )
            }
        }
    }
}

private fun ruleLabel(v: AppVisibility): Int = when (v) {
    AppVisibility.Show -> R.string.set_luma_rule_show
    AppVisibility.Minimized -> R.string.set_luma_rule_minimized
    AppVisibility.Hidden -> R.string.set_luma_rule_hidden
}
