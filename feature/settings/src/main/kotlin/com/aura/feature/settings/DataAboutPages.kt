package com.aura.feature.settings

import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.data.BackupInfo
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LoadingDots
import com.aura.core.design.components.NavRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.lighting.neonGlow
import com.aura.core.design.theme.Aura
import com.aura.core.model.theme.MaterialRoles
import java.text.DateFormat
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** Backups, export and import of the whole configuration, and a reset that keeps a backup. */
@Composable
internal fun DataPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val backups by controller.backups.collectAsState()
    val busy by controller.busy.collectAsState()
    var restoreTarget by remember { mutableStateOf<BackupInfo?>(null) }
    var importTarget by remember { mutableStateOf<Uri?>(null) }
    var confirmReset by remember { mutableStateOf(false) }
    val exporter = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri -> uri?.let(controller::export) }
    val importer = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri -> importTarget = uri }
    val fileName = remember { "aura-settings-" + SimpleDateFormat("yyyyMMdd", Locale.ROOT).format(Date()) + ".json" }
    SettingsPageScaffold(stringResource(R.string.set_data), onBack, bottomInset) {
        item { Note(stringResource(R.string.set_data_intro), icon = AuraIcons.Shield) }
        item {
            SettingsGroup(stringResource(R.string.set_backups)) {
                if (busy) Box(Modifier.fillMaxWidth().padding(12.dp), contentAlignment = Alignment.Center) { LoadingDots() }
                if (backups.isEmpty()) Note(stringResource(R.string.set_backups_none))
                backups.take(8).forEach { b ->
                    AuraListRow(
                        DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT).format(Date(b.createdMs)),
                        subtitle = stringResource(backupReason(b.reason)),
                        maxTitleLines = 2,
                        leading = { IconBadge(AuraIcons.History, Aura.colors.primary) },
                        trailing = { AuraButton(stringResource(R.string.set_restore), { restoreTarget = b }, compact = true, style = AuraButtonStyle.Tonal, enabled = !busy) },
                    )
                }
                Box(Modifier.padding(start = 20.dp, top = 4.dp, bottom = 12.dp)) {
                    AuraButton(stringResource(R.string.set_backup_now), controller::createBackup, compact = true, icon = AuraIcons.Plus, enabled = !busy)
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_transfer)) {
                NavRow(stringResource(R.string.set_export), { exporter.launch(fileName) }, subtitle = stringResource(R.string.set_export_sub), icon = AuraIcons.Upload)
                NavRow(stringResource(R.string.set_import), { importer.launch(arrayOf("application/json", "text/plain", "application/octet-stream")) }, subtitle = stringResource(R.string.set_import_sub), icon = AuraIcons.Download)
            }
        }
        item {
            SettingsGroup(null) {
                NavRow(stringResource(R.string.set_reset), { confirmReset = true }, subtitle = stringResource(R.string.set_reset_sub), icon = AuraIcons.Refresh, accent = Aura.colors.danger)
            }
        }
    }
    restoreTarget?.let { b ->
        AuraDialog(
            onDismissRequest = { restoreTarget = null }, title = stringResource(R.string.set_restore_title), icon = AuraIcons.History,
            message = stringResource(R.string.set_restore_body), confirmText = stringResource(R.string.set_restore),
            onConfirm = { restoreTarget = null; controller.restore(b) }, dismissText = stringResource(R.string.set_cancel),
        )
    }
    importTarget?.let { uri ->
        AuraDialog(
            onDismissRequest = { importTarget = null }, title = stringResource(R.string.set_import_title), icon = AuraIcons.Download,
            message = stringResource(R.string.set_import_body), confirmText = stringResource(R.string.set_import),
            onConfirm = { importTarget = null; controller.import(uri) }, dismissText = stringResource(R.string.set_cancel),
        )
    }
    if (confirmReset) {
        AuraDialog(
            onDismissRequest = { confirmReset = false }, title = stringResource(R.string.set_reset_title), icon = AuraIcons.Warning,
            message = stringResource(R.string.set_reset_body), confirmText = stringResource(R.string.set_reset),
            onConfirm = { confirmReset = false; controller.resetAll() }, dismissText = stringResource(R.string.set_cancel), danger = true,
        )
    }
}

private fun backupReason(reason: String): Int = when {
    reason == "manual" -> R.string.set_backup_manual
    reason == "autosave" -> R.string.set_backup_auto
    reason == "before-restore" -> R.string.set_backup_before_restore
    reason == "before-reset" -> R.string.set_backup_before_reset
    reason == "before-import" -> R.string.set_backup_before_import
    reason == "before-theme" -> R.string.set_backup_before_theme
    reason.startsWith("before-migration") -> R.string.set_backup_before_update
    reason == "newer-version" -> R.string.set_backup_newer
    else -> R.string.set_backup_auto
}

/** Version, device, privacy in plain words, and the open-source software and data Aura uses. */
@Composable
internal fun AboutPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val about = controller.about
    val c = Aura.colors
    SettingsPageScaffold(stringResource(R.string.set_about), onBack, bottomInset) {
        item {
            AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL, contentPadding = PaddingValues(24.dp)) {
                Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                    Box(
                        Modifier.size(72.dp).neonGlow(c.primary, CircleShape, radius = 22.dp, intensity = 0.7f).clip(CircleShape)
                            .background(Brush.linearGradient(listOf(c.primary, c.secondary))),
                        contentAlignment = Alignment.Center,
                    ) { Icon(AuraIcons.Spark, null, Modifier.size(36.dp), tint = c.background) }
                    Spacer(Modifier.height(14.dp))
                    Text(stringResource(R.string.set_app_name), style = Aura.typography.headline, color = c.onSurface)
                    Text(stringResource(R.string.set_tagline), style = Aura.typography.bodySmall, color = c.onSurfaceMuted)
                    Spacer(Modifier.height(8.dp))
                    Text(stringResource(R.string.set_version, about.versionName) + if (about.debugBuild) " · debug" else "", style = Aura.typography.caption, color = c.primary)
                }
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_device)) {
                ValueLine(stringResource(R.string.set_device_model), about.device)
                ValueLine(stringResource(R.string.set_device_android), "${about.android} (API ${about.sdk})")
                ValueLine(stringResource(R.string.set_device_build), about.versionCode.toString())
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_privacy)) {
                Note(stringResource(R.string.set_privacy_local), icon = AuraIcons.Shield)
                Note(stringResource(R.string.set_privacy_network), icon = AuraIcons.Globe)
                Note(stringResource(R.string.set_privacy_actions), icon = AuraIcons.Hand)
            }
        }
        item {
            SettingsGroup(stringResource(R.string.set_licenses)) {
                LICENSES.forEach { (name, license) -> ValueLine(name, license) }
                Note(stringResource(R.string.set_weather_attribution))
            }
        }
    }
}

private val LICENSES = listOf(
    "Jetpack Compose, AndroidX" to "Apache 2.0",
    "Kotlin, kotlinx.coroutines, kotlinx.serialization" to "Apache 2.0",
    "Shizuku API" to "Apache 2.0",
    "Anthropic Java SDK" to "MIT",
    "OkHttp, Okio" to "Apache 2.0",
)
