package com.aura.feature.comms

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.ContentTransform
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.design.components.AuraIconButton
import com.aura.core.design.components.AuraTabs
import com.aura.core.design.components.AuraTopBar
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.material.auraSurface
import com.aura.core.design.theme.Aura
import com.aura.core.model.config.CommsTab
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.MotionCategory
import kotlinx.coroutines.delay

/**
 * Phone & Messages: Calls, Messages, Contacts and Favorites tabs, the dial pad, and pages for
 * conversations, contacts and call details. [argument] comes from navigation (see
 * [CommsController.handle]); a new [argumentKey] applies the same argument again.
 */
@Composable
fun CommsScreen(
    controller: CommsController,
    modifier: Modifier = Modifier,
    bottomInset: Dp = 0.dp,
    argument: String? = null,
    argumentKey: Any? = argument,
) {
    val tab by controller.tab.collectAsState()
    val pages by controller.pages.collectAsState()
    val access by controller.access.collectAsState()
    val conversations by controller.conversations.collectAsState()
    var dialpad by rememberSaveable { mutableStateOf(false) }
    var banner by remember { mutableStateOf<String?>(null) }
    val texts = CommsTexts.remember()

    LaunchedEffect(controller) { controller.observe() }
    LaunchedEffect(controller) { controller.messages.collect { banner = texts.describe(it) } }
    LaunchedEffect(argumentKey) {
        val arg = argument ?: return@LaunchedEffect
        dialpad = controller.handle(arg)
    }
    BackHandler(enabled = pages.isNotEmpty() || dialpad) {
        if (dialpad && pages.isEmpty()) dialpad = false else controller.pop()
    }

    val rtl = LocalLayoutDirection.current == LayoutDirection.Rtl
    val slide = Aura.motion.enabled(MotionCategory.Navigation)
    Box(modifier.fillMaxSize()) {
        AnimatedContent(
            targetState = pages.size to pages.lastOrNull(),
            transitionSpec = {
                val forward = targetState.first >= initialState.first
                val dir = if (rtl) -1 else 1
                if (!slide) {
                    fadeIn() togetherWith fadeOut()
                } else if (forward) {
                    (slideInHorizontally { dir * it / 5 } + fadeIn()) togetherWith (slideOutHorizontally { -dir * it / 10 } + fadeOut())
                } else {
                    (slideInHorizontally { -dir * it / 10 } + fadeIn()) togetherWith (slideOutHorizontally { dir * it / 5 } + fadeOut())
                }
            },
            contentKey = { (depth, page) -> depth to page?.let { it::class } },
            label = "comms-page",
        ) { (_, page) ->
            when (page) {
                null -> Tabs(controller, tab, bottomInset, unread = conversations.orEmpty().count { it.unreadCount > 0 }, dialpad = dialpad, onDialpad = { dialpad = it })
                is CommsPage.Thread -> ThreadPage(controller, page, bottomInset)
                is CommsPage.NewMessage -> NewMessagePage(controller, bottomInset)
                is CommsPage.ContactDetail -> ContactDetailPage(controller, page.contactId, bottomInset)
                is CommsPage.ContactEdit -> ContactEditPage(controller, page.draft, bottomInset)
                is CommsPage.CallDetail -> CallDetailPage(controller, page.number, bottomInset)
            }
        }
        CommsBanner(banner, Modifier.align(Alignment.TopCenter).padding(top = 64.dp)) { banner = null }
        if (!access.telephony && pages.isEmpty()) {
            Text(
                stringResource(R.string.comms_no_telephony),
                Modifier.align(Alignment.BottomCenter).padding(bottom = bottomInset + 84.dp, start = 24.dp, end = 24.dp),
                style = Aura.typography.caption.copy(color = Aura.colors.warning),
            )
        }
    }
}

@Composable
private fun Tabs(controller: CommsController, tab: CommsTab, bottomInset: Dp, unread: Int, dialpad: Boolean, onDialpad: (Boolean) -> Unit) {
    val titles = listOf(
        stringResource(R.string.comms_tab_calls),
        stringResource(R.string.comms_tab_messages),
        stringResource(R.string.comms_tab_contacts),
        stringResource(R.string.comms_tab_favorites),
    )
    val tabs = CommsTab.entries
    Box(Modifier.fillMaxSize()) {
        Column(Modifier.fillMaxSize()) {
            AuraTopBar(stringResource(R.string.comms_title))
            AuraTabs(titles, tabs.indexOf(tab), { controller.selectTab(tabs[it]) }, Modifier.fillMaxWidth(), fill = true, badges = listOf(0, unread, 0, 0))
            val padding = PaddingValues(top = 8.dp, bottom = bottomInset + 96.dp)
            AnimatedContent(tab, transitionSpec = { fadeIn() togetherWith fadeOut() }, label = "comms-tab", modifier = Modifier.weight(1f)) { t ->
                when (t) {
                    CommsTab.Calls -> CallsPane(controller, padding)
                    CommsTab.Messages -> MessagesPane(controller, padding)
                    CommsTab.Contacts -> ContactsPane(controller, padding)
                    CommsTab.Favorites -> FavoritesPane(controller, padding)
                }
            }
        }
        val fab = when (tab) {
            CommsTab.Messages -> Triple(AuraIcons.Message, stringResource(R.string.comms_new_message)) { controller.newMessage() }
            CommsTab.Contacts -> Triple(AuraIcons.PersonAdd, stringResource(R.string.comms_new_contact)) { controller.editContact(null) }
            else -> Triple(AuraIcons.Dialpad, stringResource(R.string.comms_dialpad)) { onDialpad(true) }
        }
        if (!dialpad) {
            CommsFab(
                fab.first, fab.second, fab.third,
                Modifier.align(Alignment.BottomEnd).padding(end = 20.dp, bottom = bottomInset + 20.dp),
                color = if (tab == CommsTab.Messages) Aura.colors.violet else Aura.colors.emerald,
            )
        }
        // A dimmed backdrop keeps the pad legible over the list; tapping it puts the pad away.
        AnimatedVisibility(dialpad, enter = fadeIn(), exit = fadeOut()) {
            Box(
                Modifier.fillMaxSize()
                    .background(Aura.colors.background.copy(alpha = 0.78f))
                    .clickable(interactionSource = remember { MutableInteractionSource() }, indication = null, onClickLabel = stringResource(R.string.comms_hide_dialpad)) { onDialpad(false) },
            )
        }
        AnimatedVisibility(
            dialpad, Modifier.align(Alignment.BottomCenter),
            enter = slideInVertically { it } + fadeIn(), exit = slideOutVertically { it } + fadeOut(),
        ) {
            Dialpad(controller, onClose = { onDialpad(false) }, Modifier.padding(bottom = bottomInset))
        }
    }
}

@Composable
private fun CommsBanner(text: String?, modifier: Modifier = Modifier, onShown: () -> Unit) {
    LaunchedEffect(text) { if (text != null) { delay(3200); onShown() } }
    AnimatedVisibility(text != null, modifier, enter = fadeIn() + slideInVertically { -it / 2 }, exit = fadeOut()) {
        Box(
            Modifier.padding(horizontal = 24.dp, vertical = 8.dp)
                .auraSurface(Aura.theme.material(MaterialRoles.DIALOG), RoundedCornerShape(18.dp))
                .padding(horizontal = 16.dp, vertical = 10.dp)
                .semantics { liveRegion = LiveRegionMode.Polite },
        ) { Text(text.orEmpty(), style = Aura.typography.bodySmall, color = Aura.colors.onSurface) }
    }
}

/** Banner texts for [CommsMessage]s, resolved once per composition. */
internal class CommsTexts(private val get: (Int) -> String, private val getArg: (Int, Any) -> String, private val plural: (Int, Int) -> String) {
    fun describe(m: CommsMessage): String = when (m) {
        is CommsMessage.SendFailed -> get(
            when (m.reason) {
                SendFailure.NoPermission -> R.string.comms_send_failed_permission
                SendFailure.NoRecipients -> R.string.comms_send_failed_recipients
                SendFailure.Empty -> R.string.comms_send_failed_empty
                SendFailure.TooLarge -> R.string.comms_send_failed_large
                SendFailure.MmsUnavailable -> R.string.comms_send_failed_mms
                SendFailure.Failed -> R.string.comms_send_failed_generic
            },
        )
        is CommsMessage.CallNotPlaced -> getArg(R.string.comms_call_not_placed, ltr(formatNumber(m.number)))
        CommsMessage.ContactSaved -> get(R.string.comms_contact_saved)
        CommsMessage.ContactSaveFailed -> get(R.string.comms_contact_save_failed)
        CommsMessage.ContactDeleted -> get(R.string.comms_contact_deleted)
        is CommsMessage.Blocked -> getArg(R.string.comms_blocked_banner, ltr(formatNumber(m.number)))
        is CommsMessage.Unblocked -> getArg(R.string.comms_unblocked_banner, ltr(formatNumber(m.number)))
        is CommsMessage.Deleted -> plural(R.plurals.comms_deleted, m.count)
        CommsMessage.DownloadFailed -> get(R.string.comms_download_failed)
    }

    companion object {
        @Composable
        fun remember(): CommsTexts {
            val context = androidx.compose.ui.platform.LocalContext.current
            val config = androidx.compose.ui.platform.LocalConfiguration.current
            return androidx.compose.runtime.remember(context, config) {
                CommsTexts(
                    { context.getString(it) },
                    { id, arg -> context.getString(id, arg) },
                    { id, n -> context.resources.getQuantityString(id, n, n) },
                )
            }
        }
    }
}

