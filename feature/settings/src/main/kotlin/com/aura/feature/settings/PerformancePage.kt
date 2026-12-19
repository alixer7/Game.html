package com.aura.feature.settings

import android.os.Build
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.quality.AmbientLevel
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.theme.Aura
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.PerformancePrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.MaterialRoles

/**
 * The three performance profiles with what each one really changes on this device, the
 * thermal-aware switch, per-effect overrides, and the display's supported refresh rates.
 */
@Composable
internal fun PerformancePage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val prefs = config.performance
    val now = Aura.quality
    val rates = remember { controller.refreshRates() }
    val navigator = LocalAuraNavigator.current
    fun edit(t: (PerformancePrefs) -> PerformancePrefs) = controller.update { it.copy(performance = t(it.performance)) }
    SettingsPageScaffold(stringResource(R.string.set_performance), onBack, bottomInset) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(18.dp)) {
                Column {
                    Text(stringResource(R.string.set_perf_now, stringResource(profileLabel(now.profile))), style = Aura.typography.title, color = Aura.colors.onSurface)
                    Spacer(Modifier.height(6.dp))
                    Text(describe(now), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                    if (now.downgraded) {
                        Spacer(Modifier.height(10.dp))
                        StatusPill(stringResource(R.string.set_perf_lowered), Aura.colors.warning, icon = AuraIcons.Thermometer)
                    }
                    if (rates.isNotEmpty()) {
                        Spacer(Modifier.height(10.dp))
                        Text(stringResource(R.string.set_perf_display, rates.joinToString(" · ") { "${it.toInt()} Hz" }), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted)
                    }
                }
            }
        }
        PerformanceProfile.entries.forEach { profile ->
            item(key = profile.name) {
                ProfileCard(profile, selected = prefs.profile == profile, maxRate = rates.maxOrNull()) { controller.setProfile(profile) }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_perf_adapt)) {
                ToggleRow(stringResource(R.string.set_perf_thermal), prefs.thermalAware, { on -> edit { it.copy(thermalAware = on) } }, subtitle = stringResource(R.string.set_perf_thermal_sub), icon = AuraIcons.Thermometer)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_perf_effects)) {
                OverrideSetting(stringResource(R.string.set_perf_blur), prefs.blurOverride) { v -> edit { it.copy(blurOverride = v) } }
                OverrideSetting(stringResource(R.string.set_perf_shaders), prefs.shaderOverride, if (Build.VERSION.SDK_INT < 33) stringResource(R.string.set_perf_shaders_api) else null) { v -> edit { it.copy(shaderOverride = v) } }
                OverrideSetting(stringResource(R.string.set_perf_parallax), prefs.parallaxOverride, stringResource(R.string.set_perf_parallax_sub)) { v -> edit { it.copy(parallaxOverride = v) } }
            }
        }
        item {
            SettingsGroup(null) {
                NavRow(stringResource(R.string.set_perf_monitor), { navigator.navigate(AuraDestination.Performance) }, subtitle = stringResource(R.string.set_perf_monitor_sub), icon = AuraIcons.Pulse)
            }
        }
    }
}

@Composable
private fun OverrideSetting(title: String, value: Boolean?, subtitle: String? = null, onChange: (Boolean?) -> Unit) {
    SegmentedSetting(
        title, listOf(null, true, false), value,
        { stringResource(when (it) { null -> R.string.set_auto; true -> R.string.set_on; false -> R.string.set_off }) },
        onChange, subtitle = subtitle,
    )
}

@Composable
private fun ProfileCard(profile: PerformanceProfile, selected: Boolean, maxRate: Float?, onClick: () -> Unit) {
    val c = Aura.colors
    val (icon, accent) = profileLook(profile)
    val q = remember(profile) { RenderQuality.forProfile(profile, Build.VERSION.SDK_INT) }
    AuraCard(
        Modifier.fillMaxWidth().neonGlow(accent, Aura.theme.cardShape, radius = 16.dp, intensity = 0.5f, enabled = selected)
            .semantics { role = Role.RadioButton; this.selected = selected },
        onClick = onClick, onClickLabel = stringResource(profileLabel(profile)), contentPadding = PaddingValues(16.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconBadge(icon, accent, size = 48.dp)
            Spacer(Modifier.size(14.dp))
            Column(Modifier.weight(1f)) {
                Text(stringResource(profileLabel(profile)), style = Aura.typography.title, color = c.onSurface)
                Text(stringResource(profileBlurb(profile)), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                Spacer(Modifier.height(4.dp))
                Text(describe(q), style = Aura.typography.caption, color = accent)
                if (profile == PerformanceProfile.Ultra && maxRate != null && maxRate < 119f) {
                    Text(stringResource(R.string.set_perf_ultra_limit, maxRate.toInt()), style = Aura.typography.caption, color = c.warning)
                }
            }
            if (selected) Icon(AuraIcons.Check, null, Modifier.size(24.dp), tint = accent)
        }
    }
}

/** "Up to 120 Hz · blur · full ambient motion" — what a quality level means in plain words. */
@Composable
private fun describe(q: RenderQuality): String {
    val parts = ArrayList<String>()
    parts += when (q.maxFps) {
        0 -> stringResource(R.string.set_q_adaptive)
        else -> stringResource(R.string.set_q_fps, q.maxFps)
    }
    parts += stringResource(if (q.blur) R.string.set_q_blur else R.string.set_q_no_blur)
    parts += stringResource(
        when (q.ambient) {
            AmbientLevel.Off -> R.string.set_q_still
            AmbientLevel.Low -> R.string.set_q_ambient_low
            AmbientLevel.Full -> R.string.set_q_ambient_full
        },
    )
    if (q.shaders) parts += stringResource(R.string.set_q_shaders)
    return parts.joinToString(" · ")
}

@Composable
private fun profileLook(p: PerformanceProfile): Pair<ImageVector, Color> = when (p) {
    PerformanceProfile.Economy -> AuraIcons.Leaf to Aura.colors.emerald
    PerformanceProfile.Balanced -> AuraIcons.Gauge to Aura.colors.cyan
    PerformanceProfile.Ultra -> AuraIcons.Bolt to Aura.colors.violet
}

private fun profileBlurb(p: PerformanceProfile): Int = when (p) {
    PerformanceProfile.Economy -> R.string.set_profile_economy_sub
    PerformanceProfile.Balanced -> R.string.set_profile_balanced_sub
    PerformanceProfile.Ultra -> R.string.set_profile_ultra_sub
}
