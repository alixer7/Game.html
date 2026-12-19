package com.aura.core.system.comms

import android.content.Context
import android.content.Intent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob

/**
 * The phone and messaging services, shared by the UI and by the receivers and services Android
 * starts on its own (incoming SMS, MMS push, in-call). One instance per process.
 */
class CommsSystem private constructor(context: Context) {
    val app: Context = context.applicationContext
    val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    val settings by lazy { CommsSettings(app) }
    val callLog by lazy { CallLogRepository(app) }
    val contacts by lazy { ContactsDirectory(app) }
    val messages by lazy { MessagesRepository(app) }
    val mms by lazy { MmsStore(app) }
    val sender by lazy { MessageSender(this) }
    val receiver by lazy { MessageReceiving(this) }
    val notifier by lazy { MessageNotifier(this) }
    val phone by lazy { PhoneControl(app) }

    companion object {
        @Volatile private var instance: CommsSystem? = null

        fun get(context: Context): CommsSystem =
            instance ?: synchronized(this) { instance ?: CommsSystem(context).also { instance = it } }
    }
}

/** Settings the receivers read synchronously (the app mirrors them from its configuration). */
class CommsSettings(context: Context) {
    private val prefs = context.getSharedPreferences("aura_comms", Context.MODE_PRIVATE)

    var deliveryReports: Boolean
        get() = prefs.getBoolean("delivery_reports", false)
        set(v) = prefs.edit().putBoolean("delivery_reports", v).apply()

    var autoDownloadMms: Boolean
        get() = prefs.getBoolean("auto_download_mms", true)
        set(v) = prefs.edit().putBoolean("auto_download_mms", v).apply()

    var messageNotifications: Boolean
        get() = prefs.getBoolean("message_notifications", true)
        set(v) = prefs.edit().putBoolean("message_notifications", v).apply()
}

/** How system-started components open Aura's own screens; supplied by the app at startup. */
object CommsRouting {
    interface Intents {
        fun conversation(context: Context, threadId: Long, addresses: List<String>): Intent
        fun inCall(context: Context): Intent
        fun callLog(context: Context): Intent
    }

    @Volatile var intents: Intents? = null

    /** The conversation currently open on screen; its new messages are not notified. */
    @Volatile var visibleThread: Long? = null

    internal fun conversation(context: Context, threadId: Long, addresses: List<String>): Intent =
        intents?.conversation(context, threadId, addresses) ?: launch(context)

    internal fun inCall(context: Context): Intent = intents?.inCall(context) ?: launch(context)

    private fun launch(context: Context): Intent =
        context.packageManager.getLaunchIntentForPackage(context.packageName) ?: Intent(Intent.ACTION_MAIN).setPackage(context.packageName)
}
