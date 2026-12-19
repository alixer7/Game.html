package com.aura.app.comms

import android.content.Context
import android.content.Intent
import android.net.Uri
import com.aura.core.system.comms.CommsRouting

/**
 * Where notifications and other apps land in Aura's Phone & Messages, and how their intents
 * become navigation arguments for the comms screen (see CommsController.handle).
 */
object CommsIntents : CommsRouting.Intents {
    const val EXTRA_ARGUMENT = "com.aura.comms.extra.ARGUMENT"

    override fun conversation(context: Context, threadId: Long, addresses: List<String>): Intent =
        Intent(context, CommsActivity::class.java)
            .setData(Uri.parse("aura-thread://$threadId"))
            .putExtra(EXTRA_ARGUMENT, if (threadId > 0) "thread:$threadId" else "messages:${addresses.joinToString(",")}")
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)

    override fun inCall(context: Context): Intent =
        Intent(context, InCallActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_USER_ACTION)

    override fun callLog(context: Context): Intent =
        Intent(context, CommsActivity::class.java).putExtra(EXTRA_ARGUMENT, "calls").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)

    fun dialer(context: Context, number: String = ""): Intent =
        Intent(context, CommsActivity::class.java).putExtra(EXTRA_ARGUMENT, "dialer:$number").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

    /**
     * The navigation argument for an intent from another app or from Aura itself: DIAL and tel:
     * open the dial pad, sms:/smsto:/mms:/mmsto: open the conversation with the body filled in.
     * Shared text and files (SEND) are handled by the activity, not here.
     */
    fun argument(intent: Intent): String? {
        intent.getStringExtra(EXTRA_ARGUMENT)?.let { return it }
        val data = intent.data
        val scheme = data?.scheme?.lowercase()
        return when {
            intent.action == Intent.ACTION_DIAL || (intent.action == Intent.ACTION_VIEW && scheme == "tel") ->
                "dialer:" + (if (scheme == "tel") Uri.decode(data.schemeSpecificPart.orEmpty()) else "")
            scheme in MESSAGE_SCHEMES && (intent.action == Intent.ACTION_SENDTO || intent.action == Intent.ACTION_VIEW) -> {
                val part = data!!.schemeSpecificPart.orEmpty()
                val to = Uri.decode(part.substringBefore('?')).split(',', ';').map { it.trim() }.filter { it.isNotEmpty() }
                val body = intent.getStringExtra("sms_body") ?: intent.getStringExtra(Intent.EXTRA_TEXT)
                    ?: part.substringAfter('?', "").split('&').firstOrNull { it.startsWith("body=") }?.let { Uri.decode(it.removePrefix("body=")) }
                    ?: ""
                "messages:" + to.joinToString(",") + (if (body.isNotEmpty()) "|$body" else "")
            }
            else -> null
        }
    }

    private val MESSAGE_SCHEMES = setOf("sms", "smsto", "mms", "mmsto")
}
