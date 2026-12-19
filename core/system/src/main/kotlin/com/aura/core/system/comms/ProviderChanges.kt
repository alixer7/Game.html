package com.aura.core.system.comms

import android.content.ContentResolver
import android.database.ContentObserver
import android.net.Uri
import android.os.Handler
import android.os.Looper
import kotlinx.coroutines.channels.awaitClose
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.callbackFlow
import kotlinx.coroutines.flow.conflate

/** Emits whenever any of [uris] changes; observers are removed when collection stops. */
internal fun ContentResolver.changes(vararg uris: Uri): Flow<Unit> = callbackFlow {
    val observer = object : ContentObserver(Handler(Looper.getMainLooper())) {
        override fun onChange(selfChange: Boolean) {
            trySend(Unit)
        }
    }
    for (uri in uris) runCatching { registerContentObserver(uri, true, observer) }
    awaitClose { unregisterContentObserver(observer) }
}.conflate()

internal inline fun <T> safeQuery(default: T, block: () -> T): T = try {
    block()
} catch (_: SecurityException) {
    default
} catch (_: IllegalArgumentException) {
    default
} catch (_: android.database.sqlite.SQLiteException) {
    default
}
