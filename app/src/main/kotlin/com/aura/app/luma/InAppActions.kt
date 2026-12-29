package com.aura.app.luma

import android.app.SearchManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.MediaStore
import android.telephony.PhoneNumberUtils
import android.telephony.TelephonyManager
import com.aura.core.assistant.agent.ChatWriter
import com.aura.core.assistant.agent.ScreenDriver
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.reply.Phrase
import com.aura.core.system.apps.AppOpener
import com.aura.core.system.content.ContactsRepository
import com.aura.core.system.content.ContactsRepository.AppLink
import java.net.URLEncoder
import java.util.Locale

/**
 * Doing things inside other apps through the ways those apps offer to other apps: their search
 * screen, a click-to-chat link, the lines they add to a contact, a share target, a navigation link.
 * Where one offers none, Luma works its screens if the user lets her, or leaves the last step to them.
 */
class InAppActions(
    context: Context,
    private val opener: AppOpener,
    private val screen: ScreenDriver,
    private val contacts: ContactsRepository,
    /** Whether Luma may operate the app [String] on screen: allowed at all, and not kept out of that app. */
    private val mayOperate: (String) -> Boolean,
) {
    private val app = context.applicationContext
    private val pm = app.packageManager
    private val chats = ChatWriter(screen)

    private fun resolves(i: Intent) = pm.queryIntentActivities(i, PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_DEFAULT_ONLY.toLong())).isNotEmpty()

    /** The app's own search for [query]: a known link for apps that have one, else Android's search actions. */
    suspend fun search(pkg: String, label: String, query: String): ActionResult {
        val q = Uri.encode(query)
        val known = when (pkg) {
            "com.android.vending" -> Intent(Intent.ACTION_VIEW, Uri.parse("market://search?q=$q"))
            "com.google.android.apps.maps" -> Intent(Intent.ACTION_VIEW, Uri.parse("geo:0,0?q=$q"))
            "com.spotify.music" -> Intent(Intent.ACTION_VIEW, Uri.parse("spotify:search:$q"))
            "com.google.android.youtube" -> Intent(Intent.ACTION_SEARCH).putExtra(SearchManager.QUERY, query).putExtra("query", query)
            else -> null
        }
        val candidates = listOfNotNull(
            known,
            Intent(Intent.ACTION_SEARCH).putExtra(SearchManager.QUERY, query),
            Intent(Intent.ACTION_WEB_SEARCH).putExtra(SearchManager.QUERY, query),
        ).map { it.setPackage(pkg) }
        val intent = candidates.firstOrNull(::resolves)
        if (intent == null) {
            // The app takes no searches from outside: open it, and say so.
            val launch = pm.getLaunchIntentForPackage(pkg) ?: return ActionResult.Failed(FailReason.Error)
            return started(opener.start(launch, label), label, "").let {
                if (it is ActionResult.Failed) it else ActionResult.Done(Phrase("search_in_unsupported", "app" to label), output = "$label opened, but it does not accept searches from other apps: search inside it on screen.")
            }
        }
        return started(opener.start(intent, label), label, "Searched $label for \"$query\".")
    }

    // ---- Messages ------------------------------------------------------------------------------- //

    /**
     * Sends [a]'s message, whose recipient and exact words the user approved. The surest way to the
     * right chat comes first: a link with their number and the text, the line the app added to the
     * contact, then finding the chat by its name on screen. Without access to the screen the user
     * presses Send, or picks the chat in the app's share screen.
     */
    suspend fun send(a: Action.SendViaApp): ActionResult {
        val hands = screen.available && mayOperate(a.packageName)
        chatLink(a.packageName, a.number, a.body)?.let { link ->
            val o = opener.start(link, a.label)
            if (o == AppOpener.Outcome.Blocked) return blocked(a.label)
            if (o != AppOpener.Outcome.Failed) {
                if (!hands) return ActionResult.Done(Phrase("message_written_app", "name" to a.recipient, "app" to a.label), output = "The chat is open with the message written; the user taps Send.")
                val r = chats.sendInOpened(a.packageName, a.recipient, a.body, filled = true)
                if (r != ChatWriter.Result.NoChat) return told(r, a)
            }
        }
        if (hands) {
            a.contactId?.let { contacts.appLinks(it, a.packageName, a.number)[AppLink.Chat] }?.let { chat ->
                val o = opener.start(chat, a.label)
                if (o == AppOpener.Outcome.Blocked) return blocked(a.label)
                if (o != AppOpener.Outcome.Failed) chats.sendInOpened(a.packageName, a.recipient, a.body, filled = false).let { if (it != ChatWriter.Result.NoChat) return told(it, a) }
            }
            val launch = pm.getLaunchIntentForPackage(a.packageName) ?: return ActionResult.Failed(FailReason.Error)
            when (opener.start(launch, a.label)) {
                AppOpener.Outcome.Failed -> return ActionResult.Failed(FailReason.Error)
                AppOpener.Outcome.Blocked -> return blocked(a.label)
                else -> chats.send(a.packageName, a.recipient, a.body).let { if (it != ChatWriter.Result.NoChat) return told(it, a) }
            }
        }
        val share = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, a.body).setPackage(a.packageName)
        if (!resolves(share)) return ActionResult.Failed(FailReason.NotFound, Phrase("message_no_chat", "name" to a.recipient, "app" to a.label), output = "No chat with ${a.recipient} could be opened in ${a.label}; nothing was sent.")
        return started(opener.start(share, a.label), a.label, "").let {
            if (it is ActionResult.Failed) it else ActionResult.Done(Phrase("message_pick_chat", "name" to a.recipient, "app" to a.label), output = "${a.label} is showing its chat picker with the message; the user chooses ${a.recipient} there.")
        }
    }

    private fun told(r: ChatWriter.Result, a: Action.SendViaApp): ActionResult = when (r) {
        ChatWriter.Result.Sent -> ActionResult.Done(output = "Sent to ${a.recipient} on ${a.label}.")
        is ChatWriter.Result.Written -> if (r.chat == null || r.chat == a.recipient) ActionResult.Done(Phrase("message_written_app", "name" to a.recipient, "app" to a.label), output = "The message is written in the chat but not sent; the user taps Send.")
            else ActionResult.Done(Phrase("message_check_chat", "chat" to r.chat!!, "app" to a.label), output = "The message is written in the chat \"${r.chat}\" but not sent: the user checks that it is the right one and taps Send.")
        is ChatWriter.Result.Draft -> ActionResult.Failed(FailReason.Blocked, Phrase("message_draft_app", "name" to (r.chat ?: a.recipient), "app" to a.label), output = "The user has an unfinished message in that chat; nothing was written or sent.")
        ChatWriter.Result.NoChat -> ActionResult.Failed(FailReason.NotFound, Phrase("message_no_chat", "name" to a.recipient, "app" to a.label), output = "No chat with ${a.recipient} could be opened in ${a.label}; nothing was sent.")
    }

    /** A link that opens the chat with [number] in [pkg] with [body] written in it, for apps that have one. */
    private fun chatLink(pkg: String, number: String?, body: String?): Intent? {
        val digits = internationalDigits(number ?: return null)
        val text = body?.let { "&text=${URLEncoder.encode(it, "UTF-8")}" }.orEmpty()
        val link = when (pkg) {
            in Action.SendViaApp.NUMBER_LINK_APPS -> "https://api.whatsapp.com/send?phone=$digits$text"
            in TELEGRAMS -> "tg://resolve?phone=$digits${text.replace("+", "%20")}"
            else -> return null
        }
        return Intent(Intent.ACTION_VIEW, Uri.parse(link)).setPackage(pkg).takeIf(::resolves)
    }

    // ---- Calls ------------------------------------------------------------------------------------ //

    /** Calls in the app through the line it added to the contact, or opens the chat for the user to call from. */
    suspend fun call(a: Action.CallInApp): ActionResult {
        val link = runCatching { contacts.appLinks(a.contactId, a.packageName, a.number)[if (a.video) AppLink.VideoCall else AppLink.Call] }.getOrNull()
        if (link != null) when (opener.start(link, a.label)) {
            AppOpener.Outcome.Failed -> Unit
            AppOpener.Outcome.Blocked -> return blocked(a.label)
            else -> return ActionResult.Done(output = "${if (a.video) "Video calling" else "Calling"} ${a.displayName} on ${a.label}.")
        }
        val chat = chatLink(a.packageName, a.number, null) ?: runCatching { contacts.appLinks(a.contactId, a.packageName, a.number)[AppLink.Chat] }.getOrNull()
        if (chat != null) when (opener.start(chat, a.label)) {
            AppOpener.Outcome.Failed -> Unit
            AppOpener.Outcome.Blocked -> return blocked(a.label)
            else -> return ActionResult.Done(Phrase("call_in_chat", "name" to a.displayName, "app" to a.label), output = "The chat with ${a.displayName} is open; the user taps the call button there.")
        }
        return ActionResult.Failed(FailReason.NotFound, Phrase("call_app_not_there", "name" to a.displayName, "app" to a.label), output = "${a.displayName} was not found on ${a.label}; no call was made.")
    }

    // ---- Places, the web and music ------------------------------------------------------------------- //

    /** Navigation in [pkg], or in Google Maps, or else in whatever shows places. */
    suspend fun directions(place: String, walking: Boolean, pkg: String? = null, label: String? = null): ActionResult {
        val q = Uri.encode(place)
        val navigate = Intent(Intent.ACTION_VIEW, Uri.parse("google.navigation:q=$q&mode=${if (walking) "w" else "d"}"))
        val show = Intent(Intent.ACTION_VIEW, Uri.parse("geo:0,0?q=$q"))
        val candidates = when (pkg) {
            null -> listOf(Intent(navigate).setPackage(GOOGLE_MAPS), show)
            WAZE -> listOf(Intent(Intent.ACTION_VIEW, Uri.parse("https://waze.com/ul?q=$q&navigate=yes")).setPackage(pkg), show.setPackage(pkg))
            else -> listOf(navigate.setPackage(pkg), show.setPackage(pkg))
        }
        val intent = candidates.firstOrNull(::resolves) ?: return ActionResult.Failed(FailReason.Unsupported)
        val name = label ?: "Maps"
        return started(opener.start(intent, name), name, "Directions to $place are open in $name.")
    }

    /** Opens a web address (http and https only). */
    suspend fun openUrl(url: String): ActionResult {
        val u = Uri.parse(if ("://" in url) url else "https://$url")
        if (u.scheme != "https" && u.scheme != "http") return ActionResult.Failed(FailReason.Unsupported, output = "only web addresses can be opened")
        return started(opener.start(Intent(Intent.ACTION_VIEW, u).addCategory(Intent.CATEGORY_BROWSABLE), u.host ?: url), u.host ?: url, "Opened $u.")
    }

    suspend fun webSearch(query: String): ActionResult {
        val i = Intent(Intent.ACTION_WEB_SEARCH).putExtra(SearchManager.QUERY, query)
        val intent = if (resolves(i)) i else Intent(Intent.ACTION_VIEW, Uri.parse("https://www.google.com/search?q=${Uri.encode(query)}"))
        return started(opener.start(intent, "Search"), "Search", "The web results for \"$query\" are on screen.")
    }

    /** Asks a music app to find and play [query] (empty: whatever it likes to play). */
    suspend fun play(query: String, pkg: String?, label: String?): ActionResult {
        val i = Intent(MediaStore.INTENT_ACTION_MEDIA_PLAY_FROM_SEARCH)
            .putExtra(SearchManager.QUERY, query)
            .putExtra(MediaStore.EXTRA_MEDIA_FOCUS, "vnd.android.cursor.item/*")
        if (pkg != null) i.setPackage(pkg)
        if (!resolves(i)) {
            // YouTube plays nothing from a search request; its results are the next best thing.
            return if (pkg != null && label != null) search(pkg, label, query) else ActionResult.Failed(FailReason.Unsupported)
        }
        return started(opener.start(i, label ?: "Music"), label ?: "Music", "Asked ${label ?: "the music app"} to play \"$query\".")
    }

    private fun blocked(label: String) = ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to label), output = "Android blocked opening $label from the background; the user can tap a notification to open it.")

    private fun started(o: AppOpener.Outcome, label: String, output: String): ActionResult = when (o) {
        AppOpener.Outcome.Failed -> ActionResult.Failed(FailReason.Error, output = "$label could not be opened.")
        AppOpener.Outcome.Blocked -> blocked(label)
        else -> ActionResult.Done(output = output)
    }

    /** The digits of [number] in international form, as click-to-chat links need (no "+"). */
    private fun internationalDigits(number: String): String {
        if (number.trim().startsWith("+")) return number.filter { it.isDigit() }
        val tm = app.getSystemService(TelephonyManager::class.java)
        val iso = (tm?.simCountryIso?.takeIf { it.isNotBlank() } ?: tm?.networkCountryIso?.takeIf { it.isNotBlank() } ?: Locale.getDefault().country).uppercase(Locale.ROOT)
        return (PhoneNumberUtils.formatNumberToE164(number, iso) ?: number).filter { it.isDigit() }
    }

    companion object {
        const val GOOGLE_MAPS = "com.google.android.apps.maps"
        private const val WAZE = "com.waze"
        private val TELEGRAMS = setOf("org.telegram.messenger", "org.telegram.messenger.web", "org.thunderdog.challegram")
    }
}
