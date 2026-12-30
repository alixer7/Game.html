package com.aura.feature.settings

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.assistant.brain.AddProblem
import com.aura.core.assistant.brain.BrainProblem
import com.aura.core.assistant.brain.BrainState
import com.aura.core.assistant.brain.IncomingModel
import com.aura.core.assistant.brain.IncomingStage
import com.aura.core.assistant.brain.InstalledModel
import com.aura.core.assistant.brain.KnownModel
import com.aura.core.assistant.brain.KnownModels
import com.aura.core.assistant.brain.ModelNews
import com.aura.core.assistant.brain.ModelRole
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraDialog
import com.aura.core.design.components.AuraDivider
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraListRow
import com.aura.core.design.components.AuraTextField
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.components.NavRow
import com.aura.core.design.components.SliderRow
import com.aura.core.design.components.StatusPill
import com.aura.core.design.components.ToggleRow
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.AssistantEffort
import com.aura.core.model.config.LocalModelPrefs
import com.aura.core.model.config.ProviderKind
import com.aura.core.model.theme.MaterialRoles
import kotlinx.coroutines.launch

/** Models offered for the Claude provider (the first is the default). */
internal val CLAUDE_MODELS = listOf("claude-opus-5-5" to "Claude Opus 5.5", "claude-sonnet-5-5" to "Claude Sonnet 5.5", "claude-haiku-5-5" to "Claude Haiku 5.5")

/**
 * What Luma thinks with: her built-in commands, a language model on this phone, or Claude. The
 * page fetches and manages the models on the phone and says plainly how the chosen one is doing.
 * Claude is used only after explicit consent, with a key stored encrypted on the device and a
 * switch for each kind of data.
 */
@Composable
internal fun BrainPage(controller: SettingsController, onBack: () -> Unit, bottomInset: Dp) {
    val config by controller.config.collectAsState()
    val brain = controller.brain
    val state by brain.state.collectAsState()
    val installed by brain.installed.collectAsState()
    val incoming by brain.incoming.collectAsState()
    val news by brain.news.collectAsState()
    val hasKey by controller.hasApiKey.collectAsState()
    val luma = config.luma
    val provider = luma.provider
    val kind = controller.providerInUse(luma)
    val local = luma.localModel
    val supported = state != BrainState.Unsupported
    var askConsent by rememberSaveable { mutableStateOf(false) }
    var editKey by rememberSaveable { mutableStateOf(false) }
    var addLink by rememberSaveable { mutableStateOf(false) }
    var toDelete by remember { mutableStateOf<InstalledModel?>(null) }
    var mobileData by rememberSaveable { mutableStateOf(false) }
    val list = rememberLazyListState()
    val scope = rememberCoroutineScope()
    LaunchedEffect(brain) { brain.refresh() }

    SettingsPageScaffold(stringResource(R.string.set_brain), onBack, bottomInset, state = list) {
        item(key = "how") {
            SettingsGroup(stringResource(R.string.set_provider)) {
                BrainChoice(stringResource(R.string.set_provider_local), stringResource(R.string.set_provider_local_sub), AuraIcons.Bolt, kind == ProviderKind.Local) { controller.setProvider(ProviderKind.Local) }
                BrainChoice(
                    stringResource(R.string.set_provider_ondevice), stringResource(if (supported) R.string.set_provider_ondevice_sub else R.string.set_brain_unsupported),
                    AuraIcons.Cpu, kind == ProviderKind.OnDevice, enabled = supported,
                ) {
                    // Without a model there is nothing to switch to yet: show where to get one.
                    if (installed.isEmpty()) scope.launch { list.animateScrollToItem(1) } else controller.setProvider(ProviderKind.OnDevice)
                }
                BrainChoice(stringResource(R.string.set_provider_claude), stringResource(R.string.set_provider_claude_sub), AuraIcons.Cloud, kind == ProviderKind.Claude) {
                    if (provider.consentGiven) controller.setProvider(ProviderKind.Claude) else askConsent = true
                }
                Note(stringResource(R.string.set_local_always), icon = AuraIcons.Shield)
            }
        }
        if (supported) {
            item(key = "models") {
                SettingsGroup(stringResource(R.string.set_models)) {
                    news?.let { NewsRow(it, brain::newsRead) }
                    installed.forEach { m ->
                        val chosen = m.file == local.file
                        ModelRow(m, chosen, inUse = chosen && kind == ProviderKind.OnDevice, onChoose = { controller.chooseModel(m.file) }, onDelete = { toDelete = m })
                        if (chosen) ModelState(state, onWake = brain::wake, onSleep = brain::sleep)
                    }
                    incoming.forEach { IncomingRow(it) { brain.stopIncoming(it.file) } }
                    if (installed.isEmpty() && incoming.isEmpty()) Note(stringResource(R.string.set_models_none), icon = AuraIcons.Info)
                }
            }
            item(key = "get") {
                val offered = KnownModels.all.filter { k -> installed.none { it.known == k } && incoming.none { it.file == k.file } }
                val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri -> uri?.let { brain.addFile(it.toString()) } }
                SettingsGroup(stringResource(R.string.set_models_get)) {
                    offered.forEach { k ->
                        KnownModelRow(k, fits = brain.fits(k.sizeBytes), onDownload = { brain.fetch(k, mobileData) }, onAbout = { controller.openUrl(k.page) })
                        AuraDivider()
                    }
                    ToggleRow(stringResource(R.string.set_models_mobile), mobileData, { mobileData = it }, subtitle = stringResource(R.string.set_models_mobile_sub), icon = AuraIcons.Network)
                    NavRow(stringResource(R.string.set_models_link), { addLink = true }, subtitle = stringResource(R.string.set_models_link_sub), icon = AuraIcons.Globe)
                    NavRow(stringResource(R.string.set_models_file), { picker.launch(arrayOf("*/*")) }, subtitle = stringResource(R.string.set_models_file_sub), icon = AuraIcons.Folder)
                    Note(stringResource(R.string.set_models_space, formatBytes(brain.freeBytes()), formatBytes(brain.memoryBytes)), icon = AuraIcons.Storage)
                }
            }
            if (installed.isNotEmpty()) item(key = "tune") { Tuning(local, controller::updateLocalModel) }
        }
        if (kind == ProviderKind.Claude) {
            item(key = "claude") {
                SettingsGroup(stringResource(R.string.set_provider_claude)) {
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
            }
            item(key = "sharing") { Sharing(controller) }
        }
    }

    if (addLink) LinkDialog(onDismiss = { addLink = false }) { link -> addLink = false; brain.fetchLink(link, mobileData) }
    toDelete?.let { m ->
        AuraDialog(
            onDismissRequest = { toDelete = null }, title = stringResource(R.string.set_model_delete_title, m.title), icon = AuraIcons.Trash, danger = true,
            message = stringResource(R.string.set_model_delete_body, formatBytes(m.sizeBytes)),
            confirmText = stringResource(R.string.set_model_delete), onConfirm = { toDelete = null; brain.delete(m.file) }, dismissText = stringResource(R.string.set_cancel),
        )
    }
    if (askConsent) {
        AuraDialog(
            onDismissRequest = { askConsent = false }, title = stringResource(R.string.set_consent_title), icon = AuraIcons.Shield, message = stringResource(R.string.set_consent_body),
            confirmText = stringResource(R.string.set_consent_agree), onConfirm = { askConsent = false; controller.setProvider(ProviderKind.Claude, consent = true) },
            dismissText = stringResource(R.string.set_cancel),
        )
    }
    if (editKey) KeyDialog(controller, hasKey) { editKey = false }
}

/** The one of Luma's brains that is in use, in words (for the overview and her page). */
@Composable
internal fun brainLabel(kind: ProviderKind, model: InstalledModel?): String = when (kind) {
    ProviderKind.Local -> stringResource(R.string.set_provider_local)
    ProviderKind.OnDevice -> model?.title ?: stringResource(R.string.set_provider_ondevice)
    ProviderKind.Claude -> stringResource(R.string.set_provider_claude)
}

@Composable
private fun BrainChoice(title: String, body: String, icon: ImageVector, selected: Boolean, enabled: Boolean = true, onClick: () -> Unit) {
    val c = Aura.colors
    AuraListRow(
        title, subtitle = body, maxSubtitleLines = 5, maxTitleLines = 2, selected = selected, enabled = enabled, onClick = onClick,
        leading = { IconBadge(icon, if (selected) c.primary else c.onSurfaceMuted) },
        trailing = { if (selected) StatusPill(stringResource(R.string.set_in_use), c.success, icon = AuraIcons.Check) },
    )
}

@Composable
private fun ModelRow(m: InstalledModel, chosen: Boolean, inUse: Boolean, onChoose: () -> Unit, onDelete: () -> Unit) {
    val c = Aura.colors
    AuraListRow(
        m.title, maxTitleLines = 2, selected = chosen, onClick = onChoose,
        subtitle = if (chosen && !inUse) stringResource(R.string.set_model_chosen_unused, formatBytes(m.sizeBytes)) else formatBytes(m.sizeBytes), maxSubtitleLines = 2,
        leading = { IconBadge(if (chosen) AuraIcons.Check else AuraIcons.Cpu, if (chosen) c.primary else c.onSurfaceMuted) },
        trailing = { AuraIconButton(AuraIcons.Trash, stringResource(R.string.set_model_delete_one, m.title), onDelete, tint = c.rose, size = 40.dp, iconSize = 20.dp) },
    )
}

/** How the chosen model is doing, with the button that makes sense for it. */
@Composable
private fun ModelState(state: BrainState, onWake: () -> Unit, onSleep: () -> Unit) {
    val c = Aura.colors
    val (text, color) = when (state) {
        BrainState.Unsupported, BrainState.NoModel -> return
        BrainState.Asleep -> stringResource(R.string.set_model_asleep) to c.onSurfaceMuted
        is BrainState.Loading -> stringResource(R.string.set_model_loading) to c.onSurfaceMuted
        BrainState.Learning -> stringResource(R.string.set_model_learning) to c.onSurfaceMuted
        is BrainState.Ready -> stringResource(R.string.set_model_ready) to c.success
        is BrainState.Failed -> stringResource(
            when (state.problem) {
                BrainProblem.Missing -> R.string.set_model_missing
                BrainProblem.NotEnoughMemory -> R.string.set_model_no_memory
                BrainProblem.BadFile -> R.string.set_model_bad_file
                BrainProblem.Crashed -> R.string.set_model_crashed
            },
        ) to c.warning
    }
    Column(Modifier.fillMaxWidth().padding(start = 78.dp, end = 20.dp, bottom = 12.dp)) {
        Text(text, style = Aura.typography.bodySmall, color = color)
        if (state is BrainState.Loading) {
            Spacer(Modifier.height(8.dp))
            LinearMeter(state.progress)
        }
        val action = when (state) {
            is BrainState.Ready -> R.string.set_model_sleep to onSleep
            BrainState.Asleep, is BrainState.Failed -> R.string.set_model_wake to onWake
            else -> null
        }
        action?.let { (label, run) ->
            Spacer(Modifier.height(8.dp))
            AuraButton(stringResource(label), run, style = AuraButtonStyle.Tonal, compact = true)
        }
    }
}

@Composable
private fun IncomingRow(m: IncomingModel, onStop: () -> Unit) {
    val total = m.totalBytes
    val status = when (m.stage) {
        IncomingStage.Waiting -> stringResource(R.string.set_model_waiting)
        IncomingStage.Checking -> stringResource(R.string.set_model_checking)
        IncomingStage.Running -> if (total != null) stringResource(R.string.set_model_progress, formatBytes(m.receivedBytes), formatBytes(total)) else formatBytes(m.receivedBytes)
    }
    AuraListRow(
        m.title, subtitle = status, maxTitleLines = 2, maxSubtitleLines = 2,
        leading = { IconBadge(AuraIcons.Download, Aura.colors.cyan) },
        trailing = { AuraIconButton(AuraIcons.Close, stringResource(R.string.set_model_stop, m.title), onStop, size = 40.dp, iconSize = 20.dp) },
    )
    if (total != null && total > 0) LinearMeter(m.receivedBytes.toFloat() / total, Modifier.padding(start = 78.dp, end = 20.dp, bottom = 12.dp))
}

@Composable
private fun NewsRow(news: ModelNews, onRead: () -> Unit) {
    val c = Aura.colors
    val (text, icon, color) = when (news) {
        is ModelNews.Added -> Triple(stringResource(R.string.set_model_added, news.model.title), AuraIcons.Check, c.success)
        is ModelNews.NotAdded -> Triple(
            stringResource(
                when (news.problem) {
                    AddProblem.NotAModel -> R.string.set_model_not_a_model
                    AddProblem.Damaged -> R.string.set_model_damaged
                    AddProblem.NoSpace -> R.string.set_model_no_space
                    AddProblem.BadLink -> R.string.set_model_bad_link
                    AddProblem.Failed -> R.string.set_model_not_added
                },
                news.title,
            ),
            AuraIcons.Warning, c.warning,
        )
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Note(text, Modifier.weight(1f), icon = icon, color = color)
        AuraIconButton(AuraIcons.Close, stringResource(R.string.set_dismiss), onRead, size = 40.dp, iconSize = 18.dp)
        Spacer(Modifier.width(8.dp))
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun KnownModelRow(k: KnownModel, fits: Boolean, onDownload: () -> Unit, onAbout: () -> Unit) {
    val c = Aura.colors
    val (role, about) = when (k.role) {
        ModelRole.Recommended -> R.string.set_role_recommended to R.string.set_role_recommended_sub
        ModelRole.Light -> R.string.set_role_light to R.string.set_role_light_sub
        ModelRole.Capable -> R.string.set_role_capable to R.string.set_role_capable_sub
    }
    Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 12.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(k.title, style = Aura.typography.title, color = c.onSurface, modifier = Modifier.weight(1f))
            StatusPill(stringResource(role), if (k.role == ModelRole.Recommended) c.primary else c.onSurfaceMuted)
        }
        Text(listOf(formatBytes(k.sizeBytes), k.maker, k.licence).joinToString(" · "), style = Aura.typography.caption, color = c.onSurfaceMuted)
        Spacer(Modifier.height(4.dp))
        Text(stringResource(if (fits) about else R.string.set_model_too_big), style = Aura.typography.bodySmall, color = if (fits) c.onSurfaceMuted else c.warning)
        Spacer(Modifier.height(10.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            AuraButton(stringResource(R.string.set_model_download), onDownload, compact = true, icon = AuraIcons.Download, enabled = fits)
            AuraButton(stringResource(R.string.set_model_about), onAbout, compact = true, style = AuraButtonStyle.Ghost)
        }
    }
}

@Composable
private fun Tuning(local: LocalModelPrefs, update: ((LocalModelPrefs) -> LocalModelPrefs) -> Unit) {
    SettingsGroup(stringResource(R.string.set_tuning)) {
        ToggleRow(stringResource(R.string.set_keep_loaded), local.keepLoaded, { on -> update { it.copy(keepLoaded = on) } }, subtitle = stringResource(R.string.set_keep_loaded_sub), icon = AuraIcons.Memory)
        ChipSetting(
            stringResource(R.string.set_context), (CONTEXTS + local.contextTokens).distinct().sorted(), local.contextTokens, { localFormat("%,d", it) },
            { n -> update { it.copy(contextTokens = n) } }, subtitle = stringResource(R.string.set_context_sub),
        )
        ChipSetting(
            stringResource(R.string.set_threads), listOf(0, 2, 3, 4, 5, 6), local.threads, { if (it == 0) stringResource(R.string.set_threads_auto) else localFormat("%d", it) },
            { n -> update { it.copy(threads = n) } }, subtitle = stringResource(R.string.set_threads_sub),
        )
        SliderRow(stringResource(R.string.set_max_steps), local.maxSteps.toFloat(), { v -> update { it.copy(maxSteps = v.toInt()) } }, valueRange = 4f..30f, steps = 25, valueLabel = { it.toInt().toString() })
        Note(stringResource(R.string.set_max_steps_sub))
    }
}

/** Sizes of the model's working memory worth offering; what Luma can do fills nearly 3000 by itself. */
private val CONTEXTS = listOf(6144, 8192, 16384)

/** What Claude may be told, one switch for each kind of data. */
@Composable
private fun Sharing(controller: SettingsController) {
    val config by controller.config.collectAsState()
    val p = config.luma.provider
    @Composable
    fun row(title: Int, on: Boolean, sub: Int? = null, change: (Boolean) -> Unit) = ToggleRow(stringResource(title), on, change, subtitle = sub?.let { stringResource(it) })
    SettingsGroup(stringResource(R.string.set_sharing)) {
        Note(stringResource(R.string.set_sharing_intro))
        row(R.string.set_share_device, p.shareDeviceStatus, R.string.set_share_device_sub) { on -> controller.updateSharing { it.copy(shareDeviceStatus = on) } }
        row(R.string.set_share_apps, p.shareAppNames) { on -> controller.updateSharing { it.copy(shareAppNames = on) } }
        row(R.string.set_share_calendar, p.shareCalendar, R.string.set_share_calendar_sub) { on -> controller.updateSharing { it.copy(shareCalendar = on) } }
        row(R.string.set_share_notes, p.shareNotes, R.string.set_share_notes_sub) { on -> controller.updateSharing { it.copy(shareNotes = on) } }
        row(R.string.set_share_contacts, p.shareContactNames, R.string.set_share_contacts_sub) { on -> controller.updateSharing { it.copy(shareContactNames = on) } }
        row(R.string.set_share_files, p.shareFileNames) { on -> controller.updateSharing { it.copy(shareFileNames = on) } }
        row(R.string.set_share_notifications, p.shareNotifications, R.string.set_share_notifications_sub) { on -> controller.updateSharing { it.copy(shareNotifications = on) } }
        row(R.string.set_share_messages, p.shareMessages, R.string.set_share_messages_sub) { on -> controller.updateSharing { it.copy(shareMessages = on) } }
        row(R.string.set_share_screen, p.shareScreen, R.string.set_share_screen_sub) { on -> controller.updateSharing { it.copy(shareScreen = on) } }
        Row(Modifier.padding(start = 20.dp, top = 4.dp, bottom = 12.dp)) {
            AuraButton(stringResource(R.string.set_withdraw), controller::revokeProviderConsent, style = AuraButtonStyle.Outline, compact = true, icon = AuraIcons.Close)
        }
    }
}

@Composable
private fun LinkDialog(onDismiss: () -> Unit, onAdd: (String) -> Unit) {
    var text by rememberSaveable { mutableStateOf("") }
    AuraDialog(
        onDismissRequest = onDismiss, title = stringResource(R.string.set_models_link), icon = AuraIcons.Globe,
        confirmText = stringResource(R.string.set_model_download), onConfirm = { if (text.isNotBlank()) onAdd(text) }, dismissText = stringResource(R.string.set_cancel),
    ) {
        Text(stringResource(R.string.set_models_link_body), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        Spacer(Modifier.height(10.dp))
        AuraTextField(text, { text = it.trim() }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.set_models_link_hint), singleLine = true)
    }
}

@Composable
private fun KeyDialog(controller: SettingsController, hasKey: Boolean, onDone: () -> Unit) {
    var text by remember { mutableStateOf("") }
    AuraDialog(
        onDismissRequest = onDone, title = stringResource(R.string.set_api_key), icon = AuraIcons.Key,
        confirmText = stringResource(R.string.set_save), onConfirm = { onDone(); controller.saveApiKey(text) }, dismissText = stringResource(R.string.set_cancel),
    ) {
        Text(stringResource(R.string.set_api_key_body), style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted)
        Spacer(Modifier.height(10.dp))
        AuraTextField(text, { text = it.trim() }, Modifier.fillMaxWidth(), placeholder = stringResource(R.string.set_api_key_hint), singleLine = true, secret = true)
        if (hasKey) {
            Spacer(Modifier.height(8.dp))
            AuraButton(stringResource(R.string.set_api_key_remove), { onDone(); controller.clearApiKey() }, style = AuraButtonStyle.Danger, compact = true, icon = AuraIcons.Trash)
        }
    }
}

/** A card that leads to a page about Luma, with its state at a glance. */
@Composable
internal fun LumaCard(title: String, body: String, icon: ImageVector, accent: Color, modifier: Modifier = Modifier, onClick: () -> Unit) {
    AuraCard(modifier, role = MaterialRoles.PANEL, onClick = onClick, onClickLabel = title, contentPadding = PaddingValues(16.dp)) {
        Column {
            IconBadge(icon, accent)
            Spacer(Modifier.height(10.dp))
            Text(title, style = Aura.typography.title, color = Aura.colors.onSurface, maxLines = 2)
            Text(body, style = Aura.typography.bodySmall, color = Aura.colors.onSurfaceMuted, maxLines = 3)
        }
    }
}
