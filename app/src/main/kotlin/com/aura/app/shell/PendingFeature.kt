package com.aura.app.shell

import android.content.Intent
import android.provider.Settings
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.launcher.R
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.components.EmptyState
import com.aura.core.design.icons.AuraIcons
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.capability.Capability
import com.aura.core.widgets.LocalWidgetEnvironment

/**
 * Stands in for a part of Aura that is not in this build yet. It says so plainly and offers the
 * system's own screen for the same job, instead of pretending to work.
 */
@Composable
fun PendingFeature(destination: AuraDestination, argument: String?, modifier: Modifier = Modifier, bottomInset: Dp = 0.dp, onBack: (() -> Unit)?) {
    val context = LocalContext.current
    val env = LocalWidgetEnvironment.current
    val (title, icon) = describe(destination)
    fun open(intent: Intent) = runCatching { context.startActivity(intent) }
    Column(modifier.fillMaxSize()) {
        AuraTopBar(stringResource(title), onBack = onBack)
        Column(
            Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState()).padding(start = 24.dp, end = 24.dp, bottom = bottomInset + 24.dp),
            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
        ) {
            EmptyState(icon, stringResource(R.string.pending_title), message = stringResource(R.string.pending_message))
            Spacer(Modifier.height(8.dp))
            when (destination) {
                AuraDestination.Settings -> {
                    AuraButton(stringResource(R.string.pending_set_home), { env?.requestCapability(Capability.HomeRole) }, Modifier.fillMaxWidth(), icon = AuraIcons.Home)
                    Spacer(Modifier.height(10.dp))
                    AuraButton(stringResource(R.string.pending_android_settings), { open(Intent(Settings.ACTION_SETTINGS)) }, Modifier.fillMaxWidth(), icon = AuraIcons.Settings, style = AuraButtonStyle.Tonal)
                }
                AuraDestination.Comms -> {
                    AuraButton(stringResource(R.string.pending_open_dialer), { open(Intent(Intent.ACTION_DIAL)) }, Modifier.fillMaxWidth(), icon = AuraIcons.Phone)
                    Spacer(Modifier.height(10.dp))
                    AuraButton(stringResource(R.string.pending_open_messages), { open(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_APP_MESSAGING)) }, Modifier.fillMaxWidth(), icon = AuraIcons.Message, style = AuraButtonStyle.Tonal)
                }
                AuraDestination.Files -> AuraButton(stringResource(R.string.pending_open_files), { open(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_APP_FILES)) }, Modifier.fillMaxWidth(), icon = AuraIcons.Folder)
                else -> Unit
            }
        }
    }
}

private fun describe(d: AuraDestination): Pair<Int, ImageVector> = when (d) {
    AuraDestination.Files -> R.string.nav_files to AuraIcons.Folder
    AuraDestination.Comms -> R.string.dest_comms to AuraIcons.Phone
    AuraDestination.Settings -> R.string.nav_settings to AuraIcons.Settings
    AuraDestination.TaskManager -> R.string.dest_task_manager to AuraIcons.Gauge
    AuraDestination.DesignStudio -> R.string.dest_design_studio to AuraIcons.Palette
    AuraDestination.Luma -> R.string.dest_luma to AuraIcons.Luma
    AuraDestination.Notifications -> R.string.dest_notifications to AuraIcons.Bell
    AuraDestination.Weather -> R.string.dest_weather to AuraIcons.Sun
    AuraDestination.Calendar -> R.string.dest_calendar to AuraIcons.Calendar
    else -> R.string.dest_generic to AuraIcons.Spark
}
