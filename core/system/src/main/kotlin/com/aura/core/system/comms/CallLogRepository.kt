package com.aura.core.system.comms

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.provider.CallLog
import com.aura.core.comms.CallDirection
import com.aura.core.comms.CallRecord
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.withContext

/** The system call log (READ_CALL_LOG to read, WRITE_CALL_LOG to delete or mark seen). */
class CallLogRepository(context: Context) {
    private val resolver = context.applicationContext.contentResolver

    private val projection = arrayOf(
        CallLog.Calls._ID, CallLog.Calls.NUMBER, CallLog.Calls.CACHED_NAME, CallLog.Calls.CACHED_NUMBER_LABEL,
        CallLog.Calls.CACHED_PHOTO_URI, CallLog.Calls.CACHED_LOOKUP_URI, CallLog.Calls.TYPE, CallLog.Calls.DATE,
        CallLog.Calls.DURATION, CallLog.Calls.NEW, CallLog.Calls.FEATURES, CallLog.Calls.GEOCODED_LOCATION,
        CallLog.Calls.NUMBER_PRESENTATION, CallLog.Calls.CACHED_NUMBER_TYPE,
    )

    fun changes(): Flow<Unit> = resolver.changes(CallLog.Calls.CONTENT_URI)

    suspend fun recent(limit: Int = 500): List<CallRecord> = query(null, null, limit)

    suspend fun forNumber(number: String, limit: Int = 50): List<CallRecord> {
        val digits = number.filter { it.isDigit() }.takeLast(7)
        if (digits.isEmpty()) return emptyList()
        return query("${CallLog.Calls.NUMBER} LIKE ?", arrayOf("%$digits"), limit)
    }

    private suspend fun query(selection: String?, args: Array<String>?, limit: Int): List<CallRecord> = withContext(Dispatchers.IO) {
        safeQuery(emptyList()) {
            val uri = CallLog.Calls.CONTENT_URI.buildUpon().appendQueryParameter(CallLog.Calls.LIMIT_PARAM_KEY, limit.toString()).build()
            val out = ArrayList<CallRecord>()
            resolver.query(uri, projection, selection, args, "${CallLog.Calls.DATE} DESC")?.use { c ->
                while (c.moveToNext() && out.size < limit) {
                    val presentation = c.getInt(12)
                    val number = if (presentation == CallLog.Calls.PRESENTATION_ALLOWED) c.getString(1).orEmpty() else ""
                    val lookup = c.getString(5)?.let(Uri::parse)
                    out += CallRecord(
                        id = c.getLong(0),
                        number = number,
                        name = c.getString(2)?.takeIf { it.isNotBlank() },
                        contactId = lookup?.lastPathSegment?.toLongOrNull(),
                        photoUri = c.getString(4),
                        direction = direction(c.getInt(6)),
                        timestamp = c.getLong(7),
                        durationSec = c.getLong(8),
                        isNew = c.getInt(9) == 1,
                        numberKind = if (c.isNull(13) || number.isEmpty()) null else ContactsDirectory.kind(c.getInt(13)),
                        numberLabel = c.getString(3)?.takeIf { it.isNotBlank() },
                        video = c.getInt(10) and CallLog.Calls.FEATURES_VIDEO != 0,
                        location = c.getString(11)?.takeIf { it.isNotBlank() },
                    )
                }
            }
            out
        }
    }

    /** Deletes the given entries; returns how many went. */
    suspend fun delete(ids: Collection<Long>): Int = withContext(Dispatchers.IO) {
        if (ids.isEmpty()) return@withContext 0
        safeQuery(0) {
            ids.chunked(200).sumOf { chunk ->
                resolver.delete(CallLog.Calls.CONTENT_URI, "${CallLog.Calls._ID} IN (${chunk.joinToString(",")})", null)
            }
        }
    }

    /** Clears the "new" flag of missed calls once the user has seen them. */
    suspend fun markMissedSeen(): Int = withContext(Dispatchers.IO) {
        safeQuery(0) {
            val values = ContentValues().apply {
                put(CallLog.Calls.NEW, 0)
                put(CallLog.Calls.IS_READ, 1)
            }
            resolver.update(CallLog.Calls.CONTENT_URI, values, "${CallLog.Calls.NEW} = 1 AND ${CallLog.Calls.TYPE} = ${CallLog.Calls.MISSED_TYPE}", null)
        }
    }

    private fun direction(type: Int) = when (type) {
        CallLog.Calls.OUTGOING_TYPE -> CallDirection.Outgoing
        CallLog.Calls.MISSED_TYPE -> CallDirection.Missed
        CallLog.Calls.REJECTED_TYPE -> CallDirection.Rejected
        CallLog.Calls.BLOCKED_TYPE -> CallDirection.Blocked
        CallLog.Calls.VOICEMAIL_TYPE -> CallDirection.Voicemail
        else -> CallDirection.Incoming
    }
}
