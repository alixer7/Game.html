package com.aura.app.luma

import android.app.SearchManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.telephony.PhoneNumberUtils
import android.telephony.TelephonyManager
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.FailReason
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.reply.Phrase
import com.aura.core.system.agent.ScreenControl
import com.aura.core.system.apps.AppOpener
import java.net.URLEncoder
import java.util.Locale

/**
 * Doing things inside other apps through the ways those apps offer to other apps: their search
 * screen, a click-to-chat link, a share target, a navigation link. Used by Luma's built-in
 * commands and by its agent tools alike.
 */
class InAppActions(context: Context, private val opener: AppOpener, private val screen: ScreenControl) {
    private val app = context.applicationContext
    private val pm = app.packageManager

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
            return when (opener.start(launch, label)) {
                AppOpener.Outcome.Failed -> ActionResult.Failed(FailReason.Error)
                AppOpener.Outcome.Blocked -> ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to label))
                else -> ActionResult.Done(Phrase("search_in_unsupported", "app" to label), output = "$label opened, but it does not accept searches from other apps: search inside it on screen.")
            }
        }
        return started(opener.start(intent, label), label, "Searched $label for \"$query\".")
    }

    /**
     * Sends [a]'s message. WhatsApp opens the chat from the number with the text written; with
     * screen control Luma then presses Send (the user approved this exact message), otherwise the
     * user does. Other apps get the text through their share target and the user picks the chat.
     */
    suspend fun send(a: Action.SendViaApp): ActionResult {
        if (a.packageName in Action.SendViaApp.NUMBER_LINK_APPS) {
            val number = a.number ?: return ActionResult.Done(Phrase("message_app_no_number", "name" to a.recipient, "app" to a.label), output = "${a.recipient} has no phone number.")
            val link = "https://api.whatsapp.com/send?phone=${internationalDigits(number)}&text=${URLEncoder.encode(a.body, "UTF-8")}"
            val intent = Intent(Intent.ACTION_VIEW, Uri.parse(link)).setPackage(a.packageName)
            val outcome = opener.start(intent, a.label)
            if (outcome == AppOpener.Outcome.Failed) return ActionResult.Failed(FailReason.Error)
            if (outcome == AppOpener.Outcome.Blocked) return ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to a.label))
            if (!screen.available) return ActionResult.Done(Phrase("message_written_app", "name" to a.recipient, "app" to a.label), output = "The chat is open with the message written; the user taps Send.")
            val send = screen.waitFor(a.packageName, 6_000) { e ->
                e.viewId == "${a.packageName}:id/send" || (e.role == "Button" && SEND_LABEL.matches(e.label.trim()))
            } ?: return ActionResult.Done(Phrase("message_written_app", "name" to a.recipient, "app" to a.label), output = "The chat is open with the message written, but its Send button was not found; the user taps Send.")
            return when (screen.tap(send)) {
                is ScreenControl.Outcome.Done -> ActionResult.Done(output = "Sent to ${a.recipient} on ${a.label}.")
                is ScreenControl.Outcome.Refused -> ActionResult.Done(Phrase("message_written_app", "name" to a.recipient, "app" to a.label), output = "Send could not be pressed; the user taps Send.")
            }
        }
        val share = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, a.body).setPackage(a.packageName)
        if (!resolves(share)) return ActionResult.Failed(FailReason.Unsupported)
        return when (opener.start(share, a.label)) {
            AppOpener.Outcome.Failed -> ActionResult.Failed(FailReason.Error)
            AppOpener.Outcome.Blocked -> ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to a.label))
            else -> ActionResult.Done(Phrase("message_pick_chat", "name" to a.recipient, "app" to a.label), output = "${a.label} is showing its chat picker with the message; ${a.recipient} must be chosen there.")
        }
    }

    suspend fun directions(place: String, walking: Boolean): ActionResult {
        val maps = Intent(Intent.ACTION_VIEW, Uri.parse("google.navigation:q=${Uri.encode(place)}&mode=${if (walking) "w" else "d"}")).setPackage(GOOGLE_MAPS)
        val intent = if (resolves(maps)) maps else Intent(Intent.ACTION_VIEW, Uri.parse("geo:0,0?q=${Uri.encode(place)}"))
        if (!resolves(intent)) return ActionResult.Failed(FailReason.Unsupported)
        return started(opener.start(intent, "Maps"), "Maps", "Directions to $place started.")
    }

    /** Opens a web address (http and https only). */
    suspend fun openUrl(url: String): ActionResult {
        val u = Uri.parse(if ("://" in url) url else "https://$url")
        if (u.scheme != "https" && u.scheme != "http") return ActionResult.Failed(FailReason.Unsupported)
        return started(opener.start(Intent(Intent.ACTION_VIEW, u).addCategory(Intent.CATEGORY_BROWSABLE), u.host ?: url), u.host ?: url, "Opened $u.")
    }

    suspend fun webSearch(query: String): ActionResult {
        val i = Intent(Intent.ACTION_WEB_SEARCH).putExtra(SearchManager.QUERY, query)
        val intent = if (resolves(i)) i else Intent(Intent.ACTION_VIEW, Uri.parse("https://www.google.com/search?q=${Uri.encode(query)}"))
        return started(opener.start(intent, "Search"), "Search", "Searched the web for \"$query\".")
    }

    suspend fun playFromSearch(query: String, pkg: String?, label: String?): ActionResult {
        val i = Intent(android.provider.MediaStore.INTENT_ACTION_MEDIA_PLAY_FROM_SEARCH)
            .putExtra(SearchManager.QUERY, query)
            .putExtra(android.provider.MediaStore.EXTRA_MEDIA_FOCUS, "vnd.android.cursor.item/*")
        if (pkg != null) i.setPackage(pkg)
        if (!resolves(i)) {
            // YouTube plays nothing from a search request; its results are the next best thing.
            return if (pkg != null && label != null) search(pkg, label, query) else ActionResult.Failed(FailReason.Unsupported)
        }
        return started(opener.start(i, label ?: "Music"), label ?: "Music", "Asked ${label ?: "the music app"} to play \"$query\".")
    }

    private fun started(o: AppOpener.Outcome, label: String, output: String): ActionResult = when (o) {
        AppOpener.Outcome.Failed -> ActionResult.Failed(FailReason.Error)
        AppOpener.Outcome.Blocked -> ActionResult.Failed(FailReason.Blocked, Phrase("app_launch_blocked", "name" to label))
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
        private val SEND_LABEL = Regex("(?i)^(send|ارسال|إرسال|أرسل|ارسل)$")
    }
}
