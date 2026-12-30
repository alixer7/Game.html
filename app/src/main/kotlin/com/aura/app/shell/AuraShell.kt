package com.aura.app.shell

import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.WindowInsets
import com.aura.feature.tasks.TaskManagerScreen
import com.aura.core.design.motion.PauseWhenCovered
import com.aura.feature.studio.StudioController
import com.aura.feature.studio.StudioScreen
import com.aura.feature.tasks.TaskManagerController
import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.ContentTransform
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.app.AuraGraph
import com.aura.launcher.R
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.nav.AuraNavigator
import com.aura.core.design.nav.LocalAuraNavigator
import com.aura.core.design.nav.navBarHeight
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.quality.ThermalLevel
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.PerformancePrefs
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import com.aura.core.system.R as SystemR
import com.aura.core.system.capability.CapabilityText
import com.aura.core.widgets.LocalWidgetEnvironment
import com.aura.core.widgets.LocalLumaAvatar
import com.aura.luma.ui.LocalLumaHost
import com.aura.luma.ui.LumaAvatar
import com.aura.luma.ui.LumaHost
import com.aura.luma.ui.LumaScreen
import com.aura.luma.ui.LumaSession
import com.aura.core.widgets.WidgetEnvironment
import com.aura.feature.home.AppWidgetBinder
import com.aura.feature.home.HomeScreen
import com.aura.feature.home.LocalAppWidgetBinder
import com.aura.feature.library.AppActionsSheet
import com.aura.feature.files.FilesController
import com.aura.feature.files.FilesHost
import com.aura.feature.comms.CommsController
import com.aura.feature.comms.CommsHost
import com.aura.feature.comms.CommsScreen
import com.aura.feature.comms.LocalCommsHost
import com.aura.feature.files.FilesScreen
import com.aura.feature.files.LocalFilesHost
import com.aura.feature.library.LibraryHost
import com.aura.feature.library.LibraryScreen
import com.aura.feature.library.LocalLibraryHost
import com.aura.feature.library.LocalSearchSources
import com.aura.feature.library.SearchScreen
import com.aura.feature.library.SearchSources
import com.aura.feature.settings.LocalSettingsHost
import com.aura.feature.settings.OnboardingScreen
import com.aura.feature.settings.SettingsController
import com.aura.feature.settings.SettingsHost
import com.aura.feature.settings.SettingsScreen
import kotlinx.coroutines.delay

/**
 * The launcher's frame: theme and render quality from the configuration and the device's thermal
 * and power state, the five tabs with the navigation bar, pages above them, and the shared
 * overlays (app options, permission explanations, status messages).
 */
@Composable
fun AuraShell(
    graph: AuraGraph,
    shell: ShellState,
    env: WidgetEnvironment,
    navigator: AuraNavigator,
    binder: AppWidgetBinder?,
    features: ShellFeatures = ShellFeatures(),
    onWindowLook: (WindowLook) -> Unit = {},
) {
    val config by graph.config.state.collectAsState()
    val quality = rememberRenderQuality(graph, config.performance)

    AuraTheme(config.theme, quality = quality) {
        val dark = Aura.colors.isDark
        SideEffect { onWindowLook(WindowLook(dark, config.general.showStatusBar, config.theme.useSystemWallpaper, quality.maxFps)) }
        CompositionLocalProvider(
            LocalWidgetEnvironment provides env,
            LocalAuraNavigator provides navigator,
            LocalLibraryHost provides env as? LibraryHost,
            LocalFilesHost provides features.filesHost,
            LocalCommsHost provides features.commsHost,
            LocalSettingsHost provides features.settingsHost,
            LocalSearchSources provides env as? SearchSources,
            LocalAppWidgetBinder provides binder,
            LocalLumaHost provides features.lumaHost,
            LocalLumaAvatar provides rememberLumaAvatar(features.luma),
        ) {
            // Composed first so that screens' own Back handlers (menus, arrange mode) take precedence.
            BackHandler { shell.back() }
            val navSpec = config.theme.nav
            val bottom = navBarHeight(navSpec)
            Box(Modifier.fillMaxSize()) {
                // Pages above the tabs are opaque: while one is open, the tabs stop animating.
                PauseWhenCovered(covered = shell.stack.isNotEmpty() || (features.settings != null && !config.general.onboardingDone)) {
                    AuraBackground(Modifier.fillMaxSize(), lights = shell.tab != AuraDestination.Home) {
                        TabHost(shell.tab) { tab ->
                            when (tab) {
                                AuraDestination.Home -> HomeScreen(
                                    graph.home, Modifier.fillMaxSize(), bottomInset = bottom,
                                    homeSignal = shell.homeSignal, arrangeSignal = shell.arrangeSignal, pickerSignal = shell.pickerSignal,
                                )
                                AuraDestination.Library -> LibraryScreen(graph.library, Modifier.fillMaxSize(), bottomInset = bottom)
                                AuraDestination.Files -> features.files?.let { FilesScreen(it, Modifier.fillMaxSize(), bottomInset = bottom, argument = shell.tabArgument) }
                                    ?: PendingFeature(tab, shell.tabArgument, Modifier.fillMaxSize(), bottomInset = bottom, onBack = null)
                                AuraDestination.Comms -> features.comms?.let { CommsScreen(it, Modifier.fillMaxSize(), bottomInset = bottom, argument = shell.tabArgument) }
                                    ?: PendingFeature(tab, shell.tabArgument, Modifier.fillMaxSize(), bottomInset = bottom, onBack = null)
                                AuraDestination.Settings -> features.settings?.let {
                                    SettingsScreen(it, Modifier.fillMaxSize(), bottomInset = bottom, argument = shell.tabArgument, argumentKey = shell.tabArgumentSerial)
                                } ?: PendingFeature(tab, shell.tabArgument, Modifier.fillMaxSize(), bottomInset = bottom, onBack = null)
                                else -> PendingFeature(tab, shell.tabArgument, Modifier.fillMaxSize(), bottomInset = bottom, onBack = null)
                            }
                        }
                    }
                }
                AnimatedVisibility(
                    visible = shell.stack.isEmpty(), modifier = Modifier.align(Alignment.BottomCenter),
                    enter = slideInVertically(Aura.motion.spring(MotionCategory.Navigation)) { it } + fadeIn(Aura.motion.fade()),
                    exit = slideOutVertically(Aura.motion.spring(MotionCategory.Navigation)) { it } + fadeOut(Aura.motion.fade()),
                ) {
                    AuraNavBar(shell.tab, shell::selectTab, navSpec, config.navigation)
                }
                PageHost(graph, shell, features)
                features.settings?.let { settings ->
                    // First launch: a short, skippable setup above everything else.
                    AnimatedVisibility(!config.general.onboardingDone, enter = fadeIn(Aura.motion.fade()), exit = fadeOut(Aura.motion.fade())) {
                        AuraBackground(Modifier.fillMaxSize()) { OnboardingScreen(settings, Modifier.fillMaxSize()) }
                    }
                }
                StatusMessage(shell, Modifier.align(Alignment.BottomCenter).padding(bottom = bottom + 12.dp))
            }
            shell.appActions?.let { entry -> AppActionsSheet(entry, graph.library) { shell.appActions = null } }
            ExplanationDialog(shell)
        }
    }
}

/** Why Aura is about to open a system screen for a capability, with Continue / Not now. */
@Composable
internal fun ExplanationDialog(shell: ShellState) {
    val e = shell.explanation ?: return
    AuraDialog(
        onDismissRequest = { shell.explanation = null },
        title = stringResource(CapabilityText.title(e.capability)),
        icon = AuraIcons.Shield,
        message = stringResource(CapabilityText.why(e.capability)),
        confirmText = stringResource(R.string.shell_continue),
        onConfirm = e.proceed,
        dismissText = stringResource(R.string.shell_not_now),
        content = if (!e.restrictedHint) null else {
            {
                Text(stringResource(SystemR.string.cap_restricted_hint), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
                Spacer(Modifier.height(10.dp))
                AuraButton(stringResource(R.string.shell_app_info), e.appInfo, style = AuraButtonStyle.Tonal, compact = true, icon = AuraIcons.Info)
            }
        },
    )
}

/** Render quality for the configured performance profile and the device's thermal and power-save state. */
@Composable
internal fun rememberRenderQuality(graph: AuraGraph, performance: PerformancePrefs): RenderQuality {
    val thermal by graph.device.thermalStatus.collectAsState()
    val powerSave by graph.device.powerSave.collectAsState()
    return remember(performance, thermal, powerSave) {
        RenderQuality.resolve(performance, ThermalLevel.entries[thermal.coerceIn(0, ThermalLevel.entries.lastIndex)], powerSave, Build.VERSION.SDK_INT)
    }
}

/** What the activity applies to its window for the current theme and render quality. */
data class WindowLook(val dark: Boolean, val showStatusBar: Boolean, val showWallpaper: Boolean, val maxFps: Int)

/** Cross-fades between tabs with a slight depth change (a plain fade when motion is reduced). */
@Composable
private fun TabHost(tab: AuraDestination, content: @Composable (AuraDestination) -> Unit) {
    val motion = Aura.motion
    AnimatedContent(
        targetState = tab, label = "tabs",
        transitionSpec = {
            if (!motion.enabled(MotionCategory.Navigation)) fadeIn(motion.fade()) togetherWith fadeOut(motion.fade())
            else (fadeIn(motion.tween(MotionCategory.Navigation, 220)) + scaleIn(motion.spring(MotionCategory.Navigation), initialScale = 0.97f)) togetherWith
                (fadeOut(motion.tween(MotionCategory.Navigation, 160)) + scaleOut(motion.spring(MotionCategory.Navigation), targetScale = 1.02f))
        },
    ) { content(it) }
}

/** Pages opened above the tabs slide in from the reading end and back out on Back. */
@Composable
private fun PageHost(graph: AuraGraph, shell: ShellState, features: ShellFeatures) {
    val motion = Aura.motion
    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val top = shell.top
    AnimatedContent(
        targetState = top, label = "pages", contentKey = { it?.id },
        transitionSpec = {
            val opening = (targetState?.id ?: 0L) > (initialState?.id ?: 0L)
            val dir = if (rtl) -1 else 1
            if (!motion.enabled(MotionCategory.Navigation)) fadeIn(motion.fade()) togetherWith fadeOut(motion.fade())
            else ContentTransform(
                slideInHorizontally(motion.spring(MotionCategory.Navigation)) { w -> if (opening) dir * w / 3 else -dir * w / 3 } + fadeIn(motion.tween(MotionCategory.Navigation, 200)),
                slideOutHorizontally(motion.spring(MotionCategory.Navigation)) { w -> if (opening) -dir * w / 6 else dir * w / 3 } + fadeOut(motion.tween(MotionCategory.Navigation, 160)),
            )
        },
    ) { entry ->
        if (entry == null) return@AnimatedContent
        if (entry.destination == AuraDestination.DesignStudio && features.studio != null) {
            // The Studio draws its own background in the look the session started with.
            StudioScreen(features.studio, Modifier.fillMaxSize(), argument = entry.argument, argumentKey = entry.serial, onBack = { shell.back() })
            return@AnimatedContent
        }
        AuraBackground(Modifier.fillMaxSize()) {
            when (entry.destination) {
                AuraDestination.Search -> SearchScreen(graph.library, entry.argument.orEmpty(), Modifier.fillMaxSize()) { shell.back() }
                AuraDestination.QuickTools -> QuickToolsScreen(graph, entry.argument, Modifier.fillMaxSize()) { shell.back() }
                AuraDestination.Luma -> features.luma?.let { session ->
                    LaunchedEffect(Unit) { graph.luma.warmUp() }
                    LumaScreen(
                        session, Modifier.fillMaxSize(), argument = entry.argument, argumentKey = entry.serial,
                        bottomInset = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding(),
                        onBack = { shell.back() },
                    )
                } ?: PendingFeature(entry.destination, entry.argument, Modifier.fillMaxSize(), onBack = { shell.back() })
                AuraDestination.TaskManager -> features.tasks?.let {
                    TaskManagerScreen(
                        it, Modifier.fillMaxSize(), argument = entry.argument, argumentKey = entry.serial,
                        bottomInset = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding(),
                        onBack = { shell.back() },
                    )
                } ?: PendingFeature(entry.destination, entry.argument, Modifier.fillMaxSize(), onBack = { shell.back() })
                else -> PendingFeature(entry.destination, entry.argument, Modifier.fillMaxSize(), onBack = { shell.back() })
            }
        }
    }
}

@Composable
internal fun StatusMessage(shell: ShellState, modifier: Modifier) {
    val message = shell.message
    LaunchedEffect(message) {
        if (message != null) { delay(2_800); shell.message = null }
    }
    AnimatedVisibility(message != null, modifier, enter = fadeIn() + slideInVertically { it / 2 }, exit = fadeOut()) {
        Text(
            message.orEmpty(), style = Aura.typography.bodySmall, color = Aura.colors.onSurface, textAlign = TextAlign.Center,
            modifier = Modifier.widthIn(max = 360.dp).auraSurface(Aura.theme.material(MaterialRoles.CHIP), Aura.theme.chipShape)
                .padding(horizontal = 18.dp, vertical = 10.dp).semantics { liveRegion = LiveRegionMode.Polite },
        )
    }
}

/** Activity-scoped feature controllers and their Android hosts (absent in previews and tests). */
class ShellFeatures(
    val files: FilesController? = null,
    val filesHost: FilesHost? = null,
    val comms: CommsController? = null,
    val commsHost: CommsHost? = null,
    val settings: SettingsController? = null,
    val settingsHost: SettingsHost? = null,
    val tasks: TaskManagerController? = null,
    val luma: LumaSession? = null,
    val lumaHost: LumaHost? = null,
    val studio: StudioController? = null,
)

/** Luma's avatar for widgets (the shared character), or nothing where Luma is absent. */
@Composable
private fun rememberLumaAvatar(session: LumaSession?): @Composable (Modifier, String) -> Unit = remember(session) {
    val avatar: @Composable (Modifier, String) -> Unit = if (session == null) { _, _ -> } else { m, _ -> LumaAvatar(session, m) }
    avatar
}
