package com.aura.feature.settings

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.LanguagePref
import com.aura.core.model.theme.MotionCategory
import com.aura.core.system.capability.Capability
import com.aura.core.system.capability.CapabilityText

private enum class OnboardingStep { Welcome, Home, Look, Access, Done }

/** Capabilities offered during onboarding, each optional and explained. */
private val ONBOARDING_CAPS = listOf(
    Capability.PostNotifications, Capability.NotificationAccess, Capability.Contacts, Capability.Phone,
    Capability.Media, Capability.Calendar, Capability.UsageAccess, Capability.Overlay,
)

/**
 * First run: language, making Aura the home app, choosing a look, and the optional permissions
 * (each one explained, every one skippable). Everything chosen here can be changed in Settings.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun OnboardingScreen(controller: SettingsController, modifier: Modifier = Modifier, onDone: () -> Unit = {}) {
    var index by rememberSaveable { mutableIntStateOf(0) }
    val step = OnboardingStep.entries[index]
    val config by controller.config.collectAsState()
    val caps by controller.capabilities.collectAsState()
    val entries by controller.themeEntries.collectAsState()
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val slide = Aura.motion.enabled(MotionCategory.Navigation)
    fun finish() { controller.finishOnboarding(); onDone() }
    BackHandler(enabled = index > 0) { index-- }

    Column(modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing)) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Dots(index, OnboardingStep.entries.size, Modifier.padding(start = 12.dp).weight(1f))
            if (step != OnboardingStep.Done) AuraButton(stringResource(R.string.onb_skip), ::finish, style = AuraButtonStyle.Ghost, compact = true)
        }
        AnimatedContent(
            targetState = index, modifier = Modifier.weight(1f).fillMaxWidth(), label = "onboarding",
            transitionSpec = {
                val dir = (if (targetState > initialState) 1 else -1) * (if (rtl) -1 else 1)
                if (!slide) fadeIn() togetherWith fadeOut()
                else (slideInHorizontally { dir * it / 4 } + fadeIn()) togetherWith (slideOutHorizontally { -dir * it / 6 } + fadeOut())
            },
        ) { i ->
            Column(
                Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp),
                horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
            ) {
                when (OnboardingStep.entries[i]) {
                    OnboardingStep.Welcome -> {
                        Orb(AuraIcons.Spark, Aura.colors.primary, Aura.colors.secondary)
                        Title(stringResource(R.string.onb_welcome_title))
                        Body(stringResource(R.string.onb_welcome_body))
                        Spacer(Modifier.height(20.dp))
                        Text(stringResource(R.string.set_language), style = Aura.typography.label, color = Aura.colors.onSurfaceMuted)
                        Spacer(Modifier.height(8.dp))
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.CenterHorizontally)) {
                            LanguagePref.entries.forEach { l -> AuraChip(stringResource(languageLabel(l)), selected = config.general.language == l, onClick = { controller.setLanguage(l) }) }
                        }
                    }
                    OnboardingStep.Home -> {
                        val isHome = caps[Capability.HomeRole]?.granted == true
                        Orb(AuraIcons.Home, Aura.colors.cyan, Aura.colors.blue)
                        Title(stringResource(R.string.onb_home_title))
                        Body(stringResource(R.string.onb_home_body))
                        Spacer(Modifier.height(20.dp))
                        if (isHome) StatusPill(stringResource(R.string.set_is_home), Aura.colors.success, icon = AuraIcons.Check)
                        else AuraButton(stringResource(R.string.set_make_home), { controller.request(Capability.HomeRole) }, icon = AuraIcons.Home)
                    }
                    OnboardingStep.Look -> {
                        Title(stringResource(R.string.onb_look_title))
                        Body(stringResource(R.string.onb_look_body))
                        Spacer(Modifier.height(16.dp))
                        LazyRow(contentPadding = PaddingValues(horizontal = 4.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                            items(entries.filter { it.builtIn }, key = { it.theme.id }) { e -> ThemeCard(e, selected = e.theme.id == config.theme.id) { controller.applyTheme(e.theme.id) } }
                        }
                    }
                    OnboardingStep.Access -> {
                        Title(stringResource(R.string.onb_access_title))
                        Body(stringResource(R.string.onb_access_body))
                        Spacer(Modifier.height(14.dp))
                        AuraCard(Modifier.fillMaxWidth(), contentPadding = PaddingValues(vertical = 6.dp)) {
                            Column {
                                ONBOARDING_CAPS.forEach { cap ->
                                    val granted = caps[cap]?.granted == true
                                    AuraListRow(
                                        stringResource(CapabilityText.title(cap)), subtitle = stringResource(CapabilityText.enables(cap)), maxSubtitleLines = 2, maxTitleLines = 2,
                                        leading = { IconBadge(capabilityIcon(cap), if (granted) Aura.colors.success else Aura.colors.primary) },
                                        trailing = {
                                            if (granted) Icon(AuraIcons.Check, stringResource(R.string.set_cap_on), tint = Aura.colors.success)
                                            else AuraButton(stringResource(R.string.set_cap_allow), { controller.request(cap) }, compact = true, style = AuraButtonStyle.Tonal)
                                        },
                                    )
                                }
                            }
                        }
                        Spacer(Modifier.height(8.dp))
                        Text(stringResource(R.string.onb_access_later), style = Aura.typography.caption, color = Aura.colors.onSurfaceMuted, textAlign = TextAlign.Center)
                    }
                    OnboardingStep.Done -> {
                        Orb(AuraIcons.Check, Aura.colors.emerald, Aura.colors.cyan)
                        Title(stringResource(R.string.onb_done_title))
                        Body(stringResource(R.string.onb_done_body))
                    }
                }
            }
        }
        Row(Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 16.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            if (index > 0) AuraButton(stringResource(R.string.onb_back), { index-- }, Modifier.weight(1f), style = AuraButtonStyle.Outline)
            if (step == OnboardingStep.Done) AuraButton(stringResource(R.string.onb_start), ::finish, Modifier.weight(1f), icon = AuraIcons.Spark)
            else AuraButton(stringResource(R.string.onb_next), { index++ }, Modifier.weight(1f))
        }
    }
}

@Composable
private fun Orb(icon: ImageVector, from: Color, to: Color) {
    Box(
        Modifier.size(112.dp).neonGlow(from, CircleShape, radius = 36.dp, intensity = 0.8f).clip(CircleShape).background(Brush.linearGradient(listOf(from, to))),
        contentAlignment = Alignment.Center,
    ) { Icon(icon, null, Modifier.size(52.dp), tint = Aura.colors.background) }
    Spacer(Modifier.height(28.dp))
}

@Composable
private fun Title(text: String) {
    Text(text, style = Aura.typography.headline, color = Aura.colors.onBackground, textAlign = TextAlign.Center, modifier = Modifier.semantics { heading() })
    Spacer(Modifier.height(10.dp))
}

@Composable
private fun Body(text: String) {
    Text(text, style = Aura.typography.body, color = Aura.colors.onSurfaceMuted, textAlign = TextAlign.Center)
}

@Composable
private fun Dots(index: Int, count: Int, modifier: Modifier) {
    Row(modifier, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
        repeat(count) { i ->
            Box(Modifier.size(width = if (i == index) 22.dp else 8.dp, height = 8.dp).clip(CircleShape).background(if (i <= index) Aura.colors.primary else Aura.colors.outline.copy(alpha = 0.35f)))
        }
    }
}
