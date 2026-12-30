package com.aura.feature.settings

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDivider
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.ProgressRing
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.AgentPrefs
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.R as SystemR
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.CapabilityText
import com.aura.core.system.capability.GrantRoute
import kotlinx.coroutines.delay

/**
 * What Luma can do, in the user's words, and what each of these things still needs from Android;
 * then what she may do inside other apps. The guided setup walks through all that is missing.
 */
@Composable
internal fun AbilitiesPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    var expanded by rememberSaveable { mutableStateOf<LumaAbility?>(null) }
    var picking by rememberSaveable { mutableStateOf(false) }
    val agent = config.luma.agent
    val everyday = LumaAbility.everyday
    val ready = everyday.count { it.ready(caps, config.weather) }

    SettingsPageScaffold(stringResource(R.string.set_abilities), onBack, bottomInset) {
        item(key = "summary") {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    ProgressRing(ready / everyday.size.toFloat(), size = 76.dp, stroke = 7.dp, secondColor = Aura.colors.secondary) {
                        Text(localFormat("%d/%d", ready, everyday.size), style = Aura.typography.title, color = Aura.colors.onSurface)
                    }
                    Spacer(Modifier.width(16.dp))
                    Column(Modifier.weight(1f)) {
                        val missing = LumaAbility.missing(caps)
                        Text(stringResource(if (missing.isEmpty()) R.string.set_abilities_all else R.string.set_abilities_some), style = Aura.typography.title, color = Aura.colors.onSurface)
                        Text(stringResource(R.string.set_abilities_intro), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                        if (missing.isNotEmpty()) {
                            Spacer(Modifier.height(10.dp))
                            AuraButton(stringResource(R.string.set_setup_start), controller::startLumaSetup, icon = AuraIcons.Spark, compact = true)
                        }
                    }
                }
            }
        }
        item(key = "abilities") {
            SettingsGroup(stringResource(R.string.set_abilities_list)) {
                LumaAbility.entries.forEach { a ->
                    AbilityRow(
                        a, a.ready(caps, config.weather), caps, expanded = expanded == a,
                        onToggle = { expanded = if (expanded == a) null else a },
                        onAllow = { if (it == Capability.Shizuku) controller.open(SettingsPage.Advanced) else controller.request(it) },
                        onWeather = { controller.open(SettingsPage.Weather) },
                    )
                }
            }
        }
        item(key = "agent") { InsideAppsGroup(controller, agent) { picking = true } }
    }
    if (picking) {
        AppPickerSheet(
            controller, stringResource(R.string.set_agent_blocked_add), agent.blockedApps.toSet(),
            onPick = { pkg -> controller.updateAgent { it.copy(blockedApps = it.blockedApps + pkg) } }, onDismiss = { picking = false },
        )
    }
}

@Composable
private fun AbilityRow(
    ability: LumaAbility,
    ready: Boolean,
    caps: Map<Capability, CapabilityInfo>,
    expanded: Boolean,
    onToggle: () -> Unit,
    onAllow: (Capability) -> Unit,
    onWeather: () -> Unit,
) {
    val c = Aura.colors
    val missing = ability.missing(caps)
    AuraListRow(
        stringResource(ability.title), subtitle = stringResource(ability.say), maxTitleLines = 2, maxSubtitleLines = 3, onClick = onToggle,
        leading = { IconBadge(ability.icon, if (ready) c.success else c.primary) },
        trailing = {
            when {
                ready -> StatusPill(stringResource(R.string.set_ability_ready), c.success, icon = AuraIcons.Check)
                ability.expert -> StatusPill(stringResource(R.string.set_ability_optional), c.onSurfaceMuted)
                ability == LumaAbility.Weather || missing.isNotEmpty() -> StatusPill(stringResource(R.string.set_ability_off), c.warning)
                else -> StatusPill(stringResource(R.string.set_cap_unavailable), c.onSurfaceMuted)
            }
        },
    )
    AnimatedVisibility(expanded) {
        Column(Modifier.fillMaxWidth().padding(start = 78.dp, end = 20.dp, bottom = 12.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (ability == LumaAbility.Weather) {
                Text(stringResource(R.string.set_can_weather_why), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                AuraButton(stringResource(R.string.set_weather), onWeather, style = AuraButtonStyle.Tonal, compact = true, icon = AuraIcons.Sun)
            }
            ability.needs.forEach { cap -> Need(cap, caps[cap], wanted = cap in missing, onAllow = { onAllow(cap) }) }
        }
    }
}

/** A permission behind an ability: allowed, still to allow, or not possible on this phone. */
@Composable
private fun Need(cap: Capability, info: CapabilityInfo?, wanted: Boolean, onAllow: () -> Unit) {
    val c = Aura.colors
    val status = info?.status
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(if (status == CapStatus.Granted) AuraIcons.Check else capabilityIcon(cap), null, tint = if (status == CapStatus.Granted) c.success else c.onSurfaceMuted)
            Spacer(Modifier.width(8.dp))
            Text(stringResource(CapabilityText.title(cap)), style = Aura.typography.body, color = c.onSurface)
        }
        Text(
            if (status is CapStatus.Unavailable) stringResource(CapabilityText.unavailable(status.reason)) else stringResource(CapabilityText.why(cap)),
            style = Aura.typography.bodySmall, color = c.onSurfaceMuted,
        )
        if (wanted) AuraButton(stringResource(R.string.set_cap_allow), onAllow, compact = true, icon = AuraIcons.Check)
    }
}

/** What Luma may do inside other apps, and the apps she stays out of. */
@Composable
private fun InsideAppsGroup(controller: SettingsController, agent: AgentPrefs, onAdd: () -> Unit) {
    val c = Aura.colors
    SettingsGroup(stringResource(R.string.set_agent)) {
        ToggleRow(stringResource(R.string.set_agent_screen), agent.screenControl, { on -> controller.updateAgent { it.copy(screenControl = on) } }, subtitle = stringResource(R.string.set_agent_screen_sub), icon = AuraIcons.Hand)
        ToggleRow(stringResource(R.string.set_agent_every), agent.confirmEveryTap, { on -> controller.updateAgent { it.copy(confirmEveryTap = on) } }, subtitle = stringResource(R.string.set_agent_every_sub), icon = AuraIcons.Shield, enabled = agent.screenControl)
        Note(stringResource(R.string.set_agent_asks), icon = AuraIcons.Info)
        AuraDivider()
        Text(stringResource(R.string.set_agent_blocked), style = Aura.typography.title, color = c.onSurface, modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 12.dp))
        Text(stringResource(R.string.set_agent_blocked_sub), style = Aura.typography.bodySmall, color = c.onSurfaceMuted, modifier = Modifier.padding(horizontal = 20.dp, vertical = 4.dp))
        agent.blockedApps.map { pkg -> pkg to (controller.appForPackage(pkg)) }.sortedBy { (pkg, app) -> (app?.let(controller::labelOf) ?: pkg).lowercase() }.forEach { (pkg, app) ->
            AuraListRow(
                app?.let(controller::labelOf) ?: pkg, maxTitleLines = 2,
                leading = { if (app != null) AppIcon(controller, app, 36.dp) else IconBadge(AuraIcons.Apps, c.onSurfaceMuted) },
                trailing = {
                    IconButton(onClick = { controller.updateAgent { it.copy(blockedApps = it.blockedApps - pkg) } }) {
                        Icon(AuraIcons.Close, stringResource(R.string.set_agent_blocked_remove), tint = c.rose)
                    }
                },
            )
        }
        Row(Modifier.padding(horizontal = 20.dp, vertical = 8.dp)) {
            AuraButton(stringResource(R.string.set_agent_blocked_add), onAdd, icon = AuraIcons.Plus, style = AuraButtonStyle.Outline, compact = true)
        }
    }
}

/**
 * The guided setup: one permission at a time, with what it is for. What is allowed moves on by
 * itself; everything can be left for later. [steps] is fixed when it starts, so nothing jumps
 * while the user goes back and forth between Aura and Android's screens.
 */
@Composable
internal fun LumaSetupPage(controller: SettingsController, steps: List<Capability>, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    var index by rememberSaveable { mutableIntStateOf(0) }
    val step = steps.getOrNull(index)
    val granted = step != null && caps[step]?.granted == true
    LaunchedEffect(index, granted) {
        if (granted) { delay(SEEN_MS); index++ }
    }
    Column(Modifier.fillMaxSize()) {
        AuraTopBar(stringResource(R.string.set_setup), onBack = onBack)
        AnimatedContent(step, Modifier.weight(1f).fillMaxWidth(), transitionSpec = { fadeIn() togetherWith fadeOut() }, label = "setup") { cap ->
            Column(
                Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp),
                horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
            ) {
                if (cap == null) SetupDone(LumaAbility.everyday.count { it.ready(caps, config.weather) }) else SetupStep(controller, cap, caps[cap], steps.indexOf(cap), steps.size)
            }
        }
        Row(Modifier.fillMaxWidth().padding(start = 24.dp, end = 24.dp, top = 12.dp, bottom = bottomInset + 16.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            when {
                step == null -> AuraButton(stringResource(R.string.set_setup_done), onBack, Modifier.weight(1f), icon = AuraIcons.Check)
                granted -> AuraButton(stringResource(R.string.onb_next), { index++ }, Modifier.weight(1f))
                else -> {
                    AuraButton(stringResource(R.string.set_setup_skip), { index++ }, Modifier.weight(1f), style = AuraButtonStyle.Outline)
                    // The page has said why; Android's own dialog or screen comes next.
                    AuraButton(stringResource(R.string.set_cap_allow), { controller.request(step, explained = true) }, Modifier.weight(1f))
                }
            }
        }
    }
}

@Composable
private fun SetupStep(controller: SettingsController, cap: Capability, info: CapabilityInfo?, index: Int, count: Int) {
    val c = Aura.colors
    val granted = info?.granted == true
    Text(stringResource(R.string.set_setup_step, index + 1, count), style = Aura.typography.label, color = c.onSurfaceMuted)
    Spacer(Modifier.height(20.dp))
    IconBadge(if (granted) AuraIcons.Check else capabilityIcon(cap), if (granted) c.success else c.primary, size = 88.dp)
    Spacer(Modifier.height(20.dp))
    Text(stringResource(CapabilityText.title(cap)), style = Aura.typography.headline, color = c.onBackground, textAlign = TextAlign.Center, modifier = Modifier.semantics { heading(); liveRegion = LiveRegionMode.Polite })
    Spacer(Modifier.height(8.dp))
    Text(stringResource(CapabilityText.why(cap)), style = Aura.typography.body, color = c.onSurfaceMuted, textAlign = TextAlign.Center)
    Spacer(Modifier.height(12.dp))
    val abilities = LumaAbility.everyday.filter { cap in it.needs }
    if (abilities.isNotEmpty()) {
        Text(
            abilities.map { stringResource(it.say) }.joinToString("\n"), style = Aura.typography.bodySmall, color = c.primary, textAlign = TextAlign.Center,
        )
    }
    if (granted) {
        Spacer(Modifier.height(16.dp))
        StatusPill(stringResource(R.string.set_cap_on), c.success, icon = AuraIcons.Check)
    } else if ((info?.route as? GrantRoute.SystemSettings)?.restrictedSettingHint == true) {
        Spacer(Modifier.height(18.dp))
        AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(16.dp)) {
            Column {
                Text(stringResource(SystemR.string.cap_restricted_hint), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                Spacer(Modifier.height(10.dp))
                AuraButton(stringResource(R.string.set_app_info), { controller.openSystemPage(SystemPage.AuraInfo) }, style = AuraButtonStyle.Tonal, compact = true, icon = AuraIcons.Info)
            }
        }
    }
}

@Composable
private fun SetupDone(ready: Int) {
    val c = Aura.colors
    val total = LumaAbility.everyday.size
    ProgressRing(ready / total.toFloat(), size = 112.dp, secondColor = c.secondary) {
        Text(localFormat("%d/%d", ready, total), style = Aura.typography.headline, color = c.onBackground)
    }
    Spacer(Modifier.height(24.dp))
    Text(stringResource(R.string.set_setup_done_title), style = Aura.typography.headline, color = c.onBackground, textAlign = TextAlign.Center, modifier = Modifier.semantics { heading() })
    Spacer(Modifier.height(8.dp))
    Text(pluralStringResource(R.plurals.set_setup_done_body, ready, ready), style = Aura.typography.body, color = c.onSurfaceMuted, textAlign = TextAlign.Center)
}

/** Long enough to see that it worked. */
private const val SEEN_MS = 900L
