package com.aura.core.system

import android.content.ContentProvider
import android.content.ContentUris
import android.content.ContentValues
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri

/**
 * One of the phone's databases (contacts, calendar) for tests: [rows] says what is asked of it holds,
 * whatever the selection; what is written to it is kept in [inserted] and [deleted].
 */
class RowsProvider(private val rows: (Uri) -> List<Map<String, Any?>>) : ContentProvider() {
    val inserted = ArrayList<Pair<Uri, ContentValues>>()
    val deleted = ArrayList<Uri>()

    override fun onCreate() = true
    override fun getType(uri: Uri): String? = null

    override fun query(uri: Uri, projection: Array<out String>?, selection: String?, args: Array<out String>?, sort: String?): Cursor {
        val columns = projection ?: rows(uri).flatMap { it.keys }.distinct().toTypedArray()
        return MatrixCursor(columns).apply { rows(uri).forEach { r -> addRow(columns.map { r[it] }) } }
    }

    override fun insert(uri: Uri, values: ContentValues?): Uri {
        inserted += uri to ContentValues(values)
        return ContentUris.withAppendedId(uri, 100L + inserted.size)
    }

    override fun delete(uri: Uri, selection: String?, args: Array<out String>?): Int { deleted += uri; return 1 }
    override fun update(uri: Uri, values: ContentValues?, selection: String?, args: Array<out String>?): Int = 0
}
