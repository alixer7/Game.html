package com.aura.feature.settings

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.ProgressRing
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.system.capability.CapStatus
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityGroup
import com.aura.core.system.capability.CapabilityInfo
import com.aura.core.system.capability.CapabilityText

/**
 * Every optional capability with what it is for, what it turns on, its live status and the way to
 * grant or change it. Aura works without any of them; Android's own screens do the granting.
 */
@Composable
internal fun PermissionsPage(controller: SettingsController, focus: Capability?, onBack: () -> Unit, bottomInset: Dp) {
    val caps by controller.capabilities.collectAsState()
    val state = rememberLazyListState()
    var expanded by remember(focus) { mutableStateOf(setOfNotNull(focus)) }
    val groups = remember { CapabilityGroup.entries.map { g -> g to Capability.entries.filter { it.group == g } } }
    val granted = Capability.entries.count { caps[it]?.granted == true }
    LaunchedEffect(focus) {
        val index = groups.indexOfFirst { (_, list) -> focus in list }
        if (focus != null && index >= 0) state.animateScrollToItem(index + 1)
    }
    SettingsPageScaffold(stringResource(R.string.set_permissions), onBack, bottomInset, state = state) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    ProgressRing(granted / Capability.entries.size.toFloat(), size = 64.dp, stroke = 6.dp) {
                        Text(localFormat("%d", granted), style = Aura.typography.title, color = Aura.colors.onSurface)
                    }
                    Spacer(Modifier.size(16.dp))
                    Column(Modifier.weight(1f)) {
                        Text(stringResource(R.string.set_allowed_of, granted, Capability.entries.size), style = Aura.typography.title, color = Aura.colors.onSurface)
                        Text(stringResource(R.string.set_permissions_intro), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                    }
                }
            }
        }
        groups.forEach { (group, list) ->
            item(key = group.name) {
                SettingsGroup(stringResource(groupTitle(group))) {
                    list.forEach { cap ->
                        val info = caps[cap]
                        CapabilityRow(
                            cap, info, expanded = cap in expanded, highlighted = cap == focus,
                            onToggle = { expanded = if (cap in expanded) expanded - cap else expanded + cap },
                            onAllow = {
                                if (cap == Capability.Shizuku || cap == Capability.Root) controller.open(SettingsPage.Advanced) else controller.request(cap)
                            },
                            onManage = { controller.manage(cap) },
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun CapabilityRow(
    cap: Capability,
    info: CapabilityInfo?,
    expanded: Boolean,
    highlighted: Boolean,
    onToggle: () -> Unit,
    onAllow: () -> Unit,
    onManage: () -> Unit,
) {
    val c = Aura.colors
    val status = info?.status
    Column(Modifier.fillMaxWidth()) {
        AuraListRow(
            stringResource(CapabilityText.title(cap)),
            subtitle = stringResource(CapabilityText.enables(cap)),
            maxSubtitleLines = 2,
            maxTitleLines = 2,
            selected = highlighted,
            leading = { IconBadge(capabilityIcon(cap), if (status == CapStatus.Granted) c.success else c.primary) },
            trailing = {
                when (status) {
                    CapStatus.Granted -> StatusPill(stringResource(R.string.set_cap_on), c.success, icon = AuraIcons.Check)
                    is CapStatus.Unavailable -> StatusPill(stringResource(R.string.set_cap_unavailable), c.onSurfaceMuted)
                    else -> StatusPill(stringResource(R.string.set_cap_off), c.warning)
                }
            },
            onClick = onToggle,
        )
        AnimatedVisibility(expanded) {
            Column(Modifier.fillMaxWidth().padding(start = 78.dp, end = 20.dp, bottom = 12.dp)) {
                Text(stringResource(CapabilityText.why(cap)), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                Spacer(Modifier.height(10.dp))
                when (status) {
                    CapStatus.Granted -> AuraButton(stringResource(R.string.set_cap_manage), onManage, style = AuraButtonStyle.Tonal, compact = true, icon = AuraIcons.Settings)
                    is CapStatus.Unavailable -> Text(stringResource(CapabilityText.unavailable(status.reason)), style = Aura.typography.bodySmall, color = c.warning)
                    else -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        AuraButton(stringResource(R.string.set_cap_allow), onAllow, compact = true, icon = AuraIcons.Check)
                    }
                }
            }
        }
    }
}

internal fun groupTitle(g: CapabilityGroup): Int = when (g) {
    CapabilityGroup.Launcher -> R.string.set_capgroup_launcher
    CapabilityGroup.Communication -> R.string.set_capgroup_comms
    CapabilityGroup.Assistant -> R.string.set_capgroup_assistant
    CapabilityGroup.System -> R.string.set_capgroup_system
    CapabilityGroup.Storage -> R.string.set_capgroup_storage
    CapabilityGroup.Advanced -> R.string.set_capgroup_advanced
}

/** Each permission's own icon, so a long list stays easy to scan. */
internal fun capabilityIcon(cap: Capability): ImageVector = when (cap) {
    Capability.HomeRole -> AuraIcons.Home
    Capability.PostNotifications -> AuraIcons.Bell
    Capability.DialerRole -> AuraIcons.Dialpad
    Capability.SmsRole -> AuraIcons.Message
    Capability.Contacts -> AuraIcons.Contacts
    Capability.CallLog -> AuraIcons.History
    Capability.Phone -> AuraIcons.Phone
    Capability.Sms -> AuraIcons.Send
    Capability.Microphone -> AuraIcons.Mic
    Capability.Overlay -> AuraIcons.Window
    Capability.AssistantRole -> AuraIcons.Luma
    Capability.NotificationAccess -> AuraIcons.Eye
    Capability.Calendar -> AuraIcons.Calendar
    Capability.Location -> AuraIcons.Globe
    Capability.UsageAccess -> AuraIcons.Gauge
    Capability.Accessibility -> AuraIcons.Hand
    Capability.NotificationPolicy -> AuraIcons.Dnd
    Capability.WriteSettings -> AuraIcons.Sliders
    Capability.BatteryUnrestricted -> AuraIcons.Battery
    Capability.AllFiles -> AuraIcons.Folder
    Capability.Media -> AuraIcons.Image
    Capability.Shizuku -> AuraIcons.Key
    Capability.Root -> AuraIcons.Bolt
}

