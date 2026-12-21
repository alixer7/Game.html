package com.aura.core.system.agent

import android.app.AlarmManager
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.util.AtomicFile
import androidx.core.app.NotificationCompat
import com.aura.core.system.R
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.Json
import java.io.File

@Serializable
data class LumaNote(val id: Int, val text: String, val createdMs: Long)

@Serializable
data class LumaReminder(val id: Int, val text: String, val atMs: Long)

/**
 * Luma's own notes and reminders, kept in the app's private storage. Reminders are alarms that
 * post a notification at their time: exact when the user allows Aura to schedule exact alarms,
 * otherwise as close as Android's battery saving permits. They are rescheduled after a restart.
 */
class LumaNotebook(context: Context) {
    private val app = context.applicationContext
    private val dir = File(app.filesDir, "luma").apply { mkdirs() }
    private val notesFile = AtomicFile(File(dir, "notes.json"))
    private val remindersFile = AtomicFile(File(dir, "reminders.json"))
    private val json = Json { ignoreUnknownKeys = true }
    private val lock = Any()

    fun notes(): List<LumaNote> = synchronized(lock) { read(notesFile, LumaNote.serializer()) }

    fun addNote(text: String, now: Long = System.currentTimeMillis()): LumaNote = synchronized(lock) {
        val all = notes()
        val note = LumaNote((all.maxOfOrNull { it.id } ?: 0) + 1, text, now)
        write(notesFile, LumaNote.serializer(), all + note)
        note
    }

    fun deleteNote(id: Int): LumaNote? = synchronized(lock) {
        val all = notes()
        val gone = all.firstOrNull { it.id == id } ?: return null
        write(notesFile, LumaNote.serializer(), all - gone)
        gone
    }

    fun restoreNote(note: LumaNote) = synchronized(lock) {
        write(notesFile, LumaNote.serializer(), (notes().filter { it.id != note.id } + note).sortedBy { it.id })
    }

    fun reminders(): List<LumaReminder> = synchronized(lock) { read(remindersFile, LumaReminder.serializer()) }

    fun addReminder(text: String, atMs: Long): LumaReminder = synchronized(lock) {
        val all = reminders()
        val r = LumaReminder((all.maxOfOrNull { it.id } ?: 0) + 1, text, atMs)
        write(remindersFile, LumaReminder.serializer(), all + r)
        schedule(r)
        r
    }

    fun cancelReminder(id: Int): LumaReminder? = synchronized(lock) {
        val all = reminders()
        val gone = all.firstOrNull { it.id == id } ?: return null
        write(remindersFile, LumaReminder.serializer(), all - gone)
        alarms().cancel(pending(gone))
        gone
    }

    fun restoreReminder(r: LumaReminder) = synchronized(lock) {
        write(remindersFile, LumaReminder.serializer(), (reminders().filter { it.id != r.id } + r).sortedBy { it.id })
        schedule(r)
    }

    /** True when reminders will fire on the minute (the user allowed exact alarms). */
    val exact: Boolean get() = alarms().canScheduleExactAlarms()

    internal fun fire(id: Int) {
        val r = synchronized(lock) {
            val all = reminders()
            val r = all.firstOrNull { it.id == id } ?: return
            write(remindersFile, LumaReminder.serializer(), all - r)
            r
        }
        val nm = app.getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CHANNEL) == null) {
            nm.createNotificationChannel(NotificationChannel(CHANNEL, app.getString(R.string.luma_reminders_channel), NotificationManager.IMPORTANCE_HIGH))
        }
        val open = app.packageManager.getLaunchIntentForPackage(app.packageName)?.let {
            PendingIntent.getActivity(app, r.id, it, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        }
        val n = NotificationCompat.Builder(app, CHANNEL)
            .setSmallIcon(R.drawable.aura_ic_stat_luma)
            .setContentTitle(app.getString(R.string.luma_reminder_title))
            .setContentText(r.text)
            .setStyle(NotificationCompat.BigTextStyle().bigText(r.text))
            .setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        runCatching { nm.notify(TAG, r.id, n) }
    }

    internal fun rescheduleAll(now: Long = System.currentTimeMillis()) {
        for (r in reminders()) if (r.atMs <= now) fire(r.id) else schedule(r)
    }

    private fun schedule(r: LumaReminder) {
        val am = alarms()
        val pi = pending(r)
        if (am.canScheduleExactAlarms()) am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, r.atMs, pi)
        else am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, r.atMs, pi)
    }

    private fun pending(r: LumaReminder): PendingIntent = PendingIntent.getBroadcast(
        app, r.id,
        Intent(app, ReminderReceiver::class.java).setAction(ACTION_FIRE).putExtra(EXTRA_ID, r.id),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
    )

    private fun alarms() = app.getSystemService(AlarmManager::class.java)

    private fun <T> read(file: AtomicFile, s: kotlinx.serialization.KSerializer<T>): List<T> =
        runCatching { json.decodeFromString(ListSerializer(s), String(file.readFully(), Charsets.UTF_8)) }.getOrDefault(emptyList())

    private fun <T> write(file: AtomicFile, s: kotlinx.serialization.KSerializer<T>, items: List<T>) {
        val out = file.startWrite()
        try {
            out.write(json.encodeToString(ListSerializer(s), items).toByteArray(Charsets.UTF_8))
            file.finishWrite(out)
        } catch (e: Exception) {
            file.failWrite(out)
            throw e
        }
    }

    companion object {
        const val CHANNEL = "aura.luma.reminders"
        private const val TAG = "luma.reminder"
        internal const val ACTION_FIRE = "com.aura.luma.REMINDER"
        internal const val EXTRA_ID = "id"
    }
}

/** Fires Luma's reminders and puts them back after a restart. */
class ReminderReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val book = LumaNotebook(context)
        when (intent.action) {
            LumaNotebook.ACTION_FIRE -> book.fire(intent.getIntExtra(LumaNotebook.EXTRA_ID, -1))
            Intent.ACTION_BOOT_COMPLETED, Intent.ACTION_MY_PACKAGE_REPLACED -> book.rescheduleAll()
        }
    }
}
