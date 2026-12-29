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
import com.aura.core.assistant.agent.Repeat
import com.aura.core.system.R
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.serialization.KSerializer
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.Json
import java.io.File
import java.time.Instant
import java.time.LocalDateTime
import java.time.ZoneId
import java.time.temporal.ChronoUnit

@Serializable
data class LumaNote(val id: Int, val text: String, val createdMs: Long)

@Serializable
data class LumaReminder(
    val id: Int,
    val text: String,
    /** When it is due next. */
    val atMs: Long,
    /** How often it comes back, as [Repeat] writes it; null for once. */
    val repeat: String? = null,
    /**
     * When a repeating one was first due, by the clock on the wall ("2026-12-19T09:00"). Later times
     * count from it, so nine in the morning stays nine in the morning in another time zone.
     */
    val first: String? = null,
)

/**
 * Luma's own notes and reminders, kept in the app's private storage. Reminders are alarms that
 * post a notification at their time: exact when the user allows Aura to schedule exact alarms,
 * otherwise as close as Android's battery saving permits. One that repeats sets its next time as it
 * goes off. All are scheduled again after a restart, and repeating ones when the time zone changes.
 */
class LumaNotebook(context: Context, private val now: () -> Long = System::currentTimeMillis) {
    private val app = context.applicationContext
    private val dir = File(app.filesDir, "luma").apply { mkdirs() }
    private val notesFile = AtomicFile(File(dir, "notes.json"))
    private val remindersFile = AtomicFile(File(dir, "reminders.json"))
    private val json = Json { ignoreUnknownKeys = true }

    // ---- Notes ------------------------------------------------------------------------------ //

    fun notes(): List<LumaNote> = synchronized(lock) { read(notesFile, LumaNote.serializer()) }

    fun addNote(text: String): LumaNote = synchronized(lock) {
        val all = notes()
        val note = LumaNote((all.maxOfOrNull { it.id } ?: 0) + 1, text, now())
        write(notesFile, LumaNote.serializer(), all + note)
        note
    }

    /** Replaces the text of a note; returns the note as it was, or null when it is gone. */
    fun updateNote(id: Int, text: String): LumaNote? = synchronized(lock) {
        val all = notes()
        val old = all.firstOrNull { it.id == id } ?: return null
        write(notesFile, LumaNote.serializer(), all.map { if (it.id == id) it.copy(text = text) else it })
        old
    }

    fun deleteNote(id: Int): LumaNote? = synchronized(lock) {
        val all = notes()
        val gone = all.firstOrNull { it.id == id } ?: return null
        write(notesFile, LumaNote.serializer(), all - gone)
        gone
    }

    /** Puts a note back as it was, whether it was deleted or changed since. */
    fun restoreNote(note: LumaNote) = synchronized(lock) {
        write(notesFile, LumaNote.serializer(), (notes().filter { it.id != note.id } + note).sortedBy { it.id })
    }

    // ---- Reminders --------------------------------------------------------------------------- //

    fun reminders(): List<LumaReminder> = synchronized(lock) { read(remindersFile, LumaReminder.serializer()) }

    /** [atMs]: when it is due, the first time if it comes back every [repeat]. */
    fun addReminder(text: String, atMs: Long, repeat: Repeat? = null): LumaReminder = synchronized(lock) {
        val all = reminders()
        val first = repeat?.let { Instant.ofEpochMilli(atMs).atZone(ZoneId.systemDefault()).toLocalDateTime().truncatedTo(ChronoUnit.SECONDS).toString() }
        val r = LumaReminder((all.maxOfOrNull { it.id } ?: 0) + 1, text, atMs, repeat?.toString(), first)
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

    /** When [r] is due after now: null for one that was for once. */
    private fun next(r: LumaReminder): Long? {
        val repeat = r.repeat?.let { Repeat.parse(it) } ?: return null
        val zone = ZoneId.systemDefault()
        val first = r.first?.let { runCatching { LocalDateTime.parse(it).atZone(zone) }.getOrNull() } ?: Instant.ofEpochMilli(r.atMs).atZone(zone)
        return repeat.after(first, Instant.ofEpochMilli(now()).atZone(zone)).toInstant().toEpochMilli()
    }

    internal fun fire(id: Int) {
        val r = synchronized(lock) {
            val all = reminders()
            val r = all.firstOrNull { it.id == id } ?: return
            val again = next(r)?.let { r.copy(atMs = it) }
            write(remindersFile, LumaReminder.serializer(), all.mapNotNull { if (it.id == id) again else it })
            again?.let(::schedule)
            r
        }
        _fired.tryEmit(r)
        notify(r)
    }

    private fun notify(r: LumaReminder) {
        val nm = app.getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CHANNEL) == null) {
            nm.createNotificationChannel(NotificationChannel(CHANNEL, app.getString(R.string.luma_reminders_channel), NotificationManager.IMPORTANCE_HIGH))
        }
        val open = app.packageManager.getLaunchIntentForPackage(app.packageName)?.let {
            PendingIntent.getActivity(app, r.id, it, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        }
        val snooze = PendingIntent.getBroadcast(
            app, r.id,
            Intent(app, ReminderReceiver::class.java).setAction(ACTION_SNOOZE).putExtra(EXTRA_ID, r.id).putExtra(EXTRA_TEXT, r.text),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val n = NotificationCompat.Builder(app, CHANNEL)
            .setSmallIcon(R.drawable.aura_ic_stat_luma)
            .setContentTitle(app.getString(R.string.luma_reminder_title))
            .setContentText(r.text)
            .setStyle(NotificationCompat.BigTextStyle().bigText(r.text))
            .setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setContentIntent(open)
            .addAction(0, app.getString(R.string.luma_reminder_snooze, SNOOZE_MINUTES), snooze)
            .setAutoCancel(true)
            .build()
        runCatching { nm.notify(TAG, r.id, n) }
    }

    /** "Snooze" on a reminder's notification: the same words once more, a little later. */
    internal fun snooze(id: Int, text: String) {
        runCatching { app.getSystemService(NotificationManager::class.java).cancel(TAG, id) }
        addReminder(text, now() + SNOOZE_MINUTES * 60_000L)
    }

    /**
     * After a restart: what came due meanwhile is said now, the rest is scheduled again. [moved]: the
     * time zone changed, so repeating ones go by the clock of the new one.
     */
    internal fun rescheduleAll(moved: Boolean = false) {
        for (r in reminders()) when {
            r.atMs <= now() -> fire(r.id)
            moved && r.repeat != null -> synchronized(lock) {
                val again = r.copy(atMs = next(r) ?: r.atMs)
                write(remindersFile, LumaReminder.serializer(), reminders().map { if (it.id == r.id) again else it })
                schedule(again)
            }
            else -> schedule(r)
        }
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

    private fun <T> read(file: AtomicFile, s: KSerializer<T>): List<T> =
        runCatching { json.decodeFromString(ListSerializer(s), String(file.readFully(), Charsets.UTF_8)) }.getOrDefault(emptyList())

    private fun <T> write(file: AtomicFile, s: KSerializer<T>, items: List<T>) {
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
        const val SNOOZE_MINUTES = 10
        private const val TAG = "luma.reminder"
        internal const val ACTION_FIRE = "com.aura.luma.REMINDER"
        internal const val ACTION_SNOOZE = "com.aura.luma.SNOOZE"
        internal const val EXTRA_ID = "id"
        internal const val EXTRA_TEXT = "text"

        /** Shared by every instance: the alarm receiver opens one of its own next to Luma's. */
        private val lock = Any()
        private val _fired = MutableSharedFlow<LumaReminder>(extraBufferCapacity = 8)

        /** Reminders as they go off, for Luma to say them when she is around. */
        val fired: SharedFlow<LumaReminder> = _fired.asSharedFlow()
    }
}

/** Fires Luma's reminders, snoozes them, and puts them back after a restart or a new time zone. */
class ReminderReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val book = LumaNotebook(context)
        when (intent.action) {
            LumaNotebook.ACTION_FIRE -> book.fire(intent.getIntExtra(LumaNotebook.EXTRA_ID, -1))
            LumaNotebook.ACTION_SNOOZE -> intent.getStringExtra(LumaNotebook.EXTRA_TEXT)?.let { book.snooze(intent.getIntExtra(LumaNotebook.EXTRA_ID, -1), it) }
            Intent.ACTION_BOOT_COMPLETED, Intent.ACTION_MY_PACKAGE_REPLACED -> book.rescheduleAll()
            Intent.ACTION_TIMEZONE_CHANGED -> book.rescheduleAll(moved = true)
        }
    }
}
