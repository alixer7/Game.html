package com.aura.core.system.comms

import android.content.ContentProviderOperation
import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.provider.ContactsContract
import android.provider.ContactsContract.CommonDataKinds.Email
import android.provider.ContactsContract.CommonDataKinds.Note
import android.provider.ContactsContract.CommonDataKinds.Organization
import android.provider.ContactsContract.CommonDataKinds.Phone
import android.provider.ContactsContract.CommonDataKinds.StructuredName
import android.provider.ContactsContract.Contacts
import android.provider.ContactsContract.Data
import android.provider.ContactsContract.PhoneLookup
import android.provider.ContactsContract.RawContacts
import com.aura.core.comms.Contact
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactEmail
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.PhoneKind
import com.aura.core.comms.PhoneNumbers
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.withContext

/**
 * Full contact records for the integrated Phone app: every number, e-mail, organization and note,
 * and editing that changes only what the user changed (rows synced from other accounts are
 * updated in place, never duplicated).
 */
class ContactsDirectory(context: Context) {
    private val resolver = context.applicationContext.contentResolver

    fun changes(): Flow<Unit> = resolver.changes(Contacts.CONTENT_URI)

    suspend fun all(): List<Contact> = withContext(Dispatchers.IO) {
        safeQuery(emptyList()) {
            val base = LinkedHashMap<Long, Contact>()
            resolver.query(
                Contacts.CONTENT_URI,
                arrayOf(Contacts._ID, Contacts.LOOKUP_KEY, Contacts.DISPLAY_NAME_PRIMARY, Contacts.PHOTO_THUMBNAIL_URI, Contacts.STARRED),
                null, null, "${Contacts.SORT_KEY_PRIMARY} COLLATE LOCALIZED ASC",
            )?.use { c ->
                while (c.moveToNext()) {
                    val id = c.getLong(0)
                    base[id] = Contact(id, c.getString(1).orEmpty(), c.getString(2).orEmpty(), c.getString(3), c.getInt(4) == 1)
                }
            }
            val details = details(null, null)
            base.values.mapNotNull { contact ->
                val d = details[contact.id]
                val merged = if (d == null) contact else contact.copy(phones = d.phones, emails = d.emails, organization = d.organization, note = d.note)
                merged.takeIf { it.name.isNotBlank() || it.phones.isNotEmpty() || it.emails.isNotEmpty() }
                    ?.let { if (it.name.isBlank()) it.copy(name = it.phones.firstOrNull()?.number ?: it.emails.first().address) else it }
            }
        }
    }

    suspend fun get(id: Long): Contact? = withContext(Dispatchers.IO) {
        safeQuery(null) {
            val head = resolver.query(
                ContentUris.withAppendedId(Contacts.CONTENT_URI, id),
                arrayOf(Contacts._ID, Contacts.LOOKUP_KEY, Contacts.DISPLAY_NAME_PRIMARY, Contacts.PHOTO_URI, Contacts.STARRED),
                null, null, null,
            )?.use { c -> if (c.moveToFirst()) Contact(c.getLong(0), c.getString(1).orEmpty(), c.getString(2).orEmpty(), c.getString(3), c.getInt(4) == 1) else null }
                ?: return@safeQuery null
            val d = details("${Data.CONTACT_ID} = ?", arrayOf(id.toString()))[id] ?: return@safeQuery head
            head.copy(phones = d.phones, emails = d.emails, organization = d.organization, note = d.note)
        }
    }

    /** The contact a number belongs to, through the platform's number matching. */
    suspend fun byNumber(number: String): Contact? = withContext(Dispatchers.IO) {
        if (number.isBlank()) return@withContext null
        safeQuery(null) {
            val uri = Uri.withAppendedPath(PhoneLookup.CONTENT_FILTER_URI, Uri.encode(number))
            val id = resolver.query(uri, arrayOf(PhoneLookup._ID), null, null, null)?.use { c -> if (c.moveToFirst()) c.getLong(0) else null }
            id?.let { get(it) }
        }
    }

    private class Details(
        val phones: MutableList<ContactPhone> = ArrayList(),
        val emails: MutableList<ContactEmail> = ArrayList(),
        var organization: String? = null,
        var note: String? = null,
    )

    private fun details(selection: String?, args: Array<String>?): Map<Long, Details> {
        val out = HashMap<Long, Details>()
        val mimes = listOf(Phone.CONTENT_ITEM_TYPE, Email.CONTENT_ITEM_TYPE, Organization.CONTENT_ITEM_TYPE, Note.CONTENT_ITEM_TYPE)
        val mimeSel = "${Data.MIMETYPE} IN (${mimes.joinToString(",") { "?" }})"
        resolver.query(
            Data.CONTENT_URI,
            arrayOf(Data.CONTACT_ID, Data.MIMETYPE, Data.DATA1, Data.DATA2, Data.DATA3, Data.IS_SUPER_PRIMARY, Data.IS_PRIMARY),
            if (selection == null) mimeSel else "$mimeSel AND $selection",
            (mimes + args.orEmpty()).toTypedArray(),
            "${Data.IS_SUPER_PRIMARY} DESC, ${Data.IS_PRIMARY} DESC, ${Data._ID} ASC",
        )?.use { c ->
            while (c.moveToNext()) {
                val d = out.getOrPut(c.getLong(0)) { Details() }
                val value = c.getString(2)?.trim().orEmpty()
                if (value.isEmpty()) continue
                when (c.getString(1)) {
                    Phone.CONTENT_ITEM_TYPE -> {
                        if (d.phones.none { PhoneNumbers.same(it.number, value) && PhoneNumbers.normalize(it.number) == PhoneNumbers.normalize(value) }) {
                            d.phones += ContactPhone(value, kind(c.getInt(3)), c.getString(4)?.takeIf { c.getInt(3) == Phone.TYPE_CUSTOM }, c.getInt(5) == 1 || c.getInt(6) == 1)
                        }
                    }
                    Email.CONTENT_ITEM_TYPE -> if (d.emails.none { it.address.equals(value, true) }) d.emails += ContactEmail(value, c.getString(4)?.takeIf { c.getInt(3) == Email.TYPE_CUSTOM })
                    Organization.CONTENT_ITEM_TYPE -> if (d.organization == null) d.organization = value
                    Note.CONTENT_ITEM_TYPE -> if (d.note == null) d.note = value
                }
            }
        }
        return out
    }

    /**
     * Saves [draft] (WRITE_CONTACTS). New contacts go to the device's local account; edits change
     * the rows that differ. Returns the contact id, or null when the provider refused.
     */
    suspend fun save(draft: ContactDraft): Long? = withContext(Dispatchers.IO) {
        safeQuery(null) { if (draft.id == null) insert(draft) else update(draft.id!!, draft) }
    }

    private fun insert(draft: ContactDraft): Long? {
        val ops = ArrayList<ContentProviderOperation>()
        ops += ContentProviderOperation.newInsert(RawContacts.CONTENT_URI)
            .withValue(RawContacts.ACCOUNT_TYPE, null)
            .withValue(RawContacts.ACCOUNT_NAME, null)
            .withValue(RawContacts.STARRED, if (draft.starred) 1 else 0)
            .build()
        fun data(mime: String) = ContentProviderOperation.newInsert(Data.CONTENT_URI)
            .withValueBackReference(Data.RAW_CONTACT_ID, 0)
            .withValue(Data.MIMETYPE, mime)
        if (draft.name.isNotBlank()) ops += data(StructuredName.CONTENT_ITEM_TYPE).withValue(StructuredName.DISPLAY_NAME, draft.name.trim()).build()
        draft.cleanPhones.forEachIndexed { i, p -> ops += phoneValues(data(Phone.CONTENT_ITEM_TYPE), p, i == 0).build() }
        draft.cleanEmails.forEach { e -> ops += emailValues(data(Email.CONTENT_ITEM_TYPE), e).build() }
        if (draft.organization.isNotBlank()) ops += data(Organization.CONTENT_ITEM_TYPE).withValue(Organization.COMPANY, draft.organization.trim()).build()
        if (draft.note.isNotBlank()) ops += data(Note.CONTENT_ITEM_TYPE).withValue(Note.NOTE, draft.note.trim()).build()
        val results = resolver.applyBatch(ContactsContract.AUTHORITY, ops)
        val rawId = results.firstOrNull()?.uri?.let(ContentUris::parseId) ?: return null
        return resolver.query(ContentUris.withAppendedId(RawContacts.CONTENT_URI, rawId), arrayOf(RawContacts.CONTACT_ID), null, null, null)
            ?.use { c -> if (c.moveToFirst()) c.getLong(0) else null }
    }

    private class Row(val id: Long, val rawId: Long, val mime: String, val value: String, val type: Int, val label: String?)

    private fun update(id: Long, draft: ContactDraft): Long? {
        val rawIds = resolver.query(RawContacts.CONTENT_URI, arrayOf(RawContacts._ID), "${RawContacts.CONTACT_ID} = ? AND ${RawContacts.DELETED} = 0", arrayOf(id.toString()), null)
            ?.use { c -> buildList { while (c.moveToNext()) add(c.getLong(0)) } }.orEmpty()
        if (rawIds.isEmpty()) return null
        val nameRaw = resolver.query(ContentUris.withAppendedId(Contacts.CONTENT_URI, id), arrayOf(Contacts.NAME_RAW_CONTACT_ID), null, null, null)
            ?.use { c -> if (c.moveToFirst()) c.getLong(0) else null }?.takeIf { it in rawIds } ?: rawIds.first()
        val rows = ArrayList<Row>()
        resolver.query(
            Data.CONTENT_URI,
            arrayOf(Data._ID, Data.RAW_CONTACT_ID, Data.MIMETYPE, Data.DATA1, Data.DATA2, Data.DATA3),
            "${Data.CONTACT_ID} = ?", arrayOf(id.toString()), null,
        )?.use { c -> while (c.moveToNext()) rows += Row(c.getLong(0), c.getLong(1), c.getString(2).orEmpty(), c.getString(3).orEmpty(), c.getInt(4), c.getString(5)) }

        val ops = ArrayList<ContentProviderOperation>()
        fun deleteRow(row: Row) { ops += ContentProviderOperation.newDelete(ContentUris.withAppendedId(Data.CONTENT_URI, row.id)).build() }
        fun updateRow(row: Row) = ContentProviderOperation.newUpdate(ContentUris.withAppendedId(Data.CONTENT_URI, row.id))
        fun insertRow(mime: String) = ContentProviderOperation.newInsert(Data.CONTENT_URI).withValue(Data.RAW_CONTACT_ID, nameRaw).withValue(Data.MIMETYPE, mime)

        // Name: rewrite the display name and let the provider derive the parts again.
        val nameRow = rows.firstOrNull { it.mime == StructuredName.CONTENT_ITEM_TYPE && it.rawId == nameRaw } ?: rows.firstOrNull { it.mime == StructuredName.CONTENT_ITEM_TYPE }
        val name = draft.name.trim()
        if (nameRow == null) {
            if (name.isNotEmpty()) ops += insertRow(StructuredName.CONTENT_ITEM_TYPE).withValue(StructuredName.DISPLAY_NAME, name).build()
        } else if (nameRow.value != name) {
            ops += updateRow(nameRow)
                .withValue(StructuredName.DISPLAY_NAME, name.ifEmpty { null })
                .withValue(StructuredName.GIVEN_NAME, null).withValue(StructuredName.FAMILY_NAME, null)
                .withValue(StructuredName.MIDDLE_NAME, null).withValue(StructuredName.PREFIX, null).withValue(StructuredName.SUFFIX, null)
                .withValue(StructuredName.PHONETIC_GIVEN_NAME, null).withValue(StructuredName.PHONETIC_FAMILY_NAME, null)
                .build()
        }

        // Numbers: keep matching rows (updating kind/label), delete removed ones, insert new ones.
        val phoneRows = rows.filter { it.mime == Phone.CONTENT_ITEM_TYPE }.toMutableList()
        draft.cleanPhones.forEachIndexed { i, p ->
            val match = phoneRows.firstOrNull { PhoneNumbers.normalize(it.value) == PhoneNumbers.normalize(p.number) }
                ?: phoneRows.firstOrNull { PhoneNumbers.same(it.value, p.number) }
            if (match != null) {
                phoneRows.remove(match)
                val type = phoneType(p)
                if (match.type != type || match.value != p.number.trim() || (type == Phone.TYPE_CUSTOM && match.label != p.label)) {
                    ops += phoneValues(updateRow(match), p, primary = null).build()
                }
            } else {
                ops += phoneValues(insertRow(Phone.CONTENT_ITEM_TYPE), p, primary = i == 0 && draft.phones.none { it.primary }).build()
            }
        }
        phoneRows.forEach(::deleteRow)

        val emailRows = rows.filter { it.mime == Email.CONTENT_ITEM_TYPE }.toMutableList()
        draft.cleanEmails.forEach { e ->
            val match = emailRows.firstOrNull { it.value.equals(e.address.trim(), true) }
            if (match != null) emailRows.remove(match) else ops += emailValues(insertRow(Email.CONTENT_ITEM_TYPE), e).build()
        }
        emailRows.forEach(::deleteRow)

        fun single(mime: String, column: String, value: String) {
            val existing = rows.filter { it.mime == mime }
            val v = value.trim()
            when {
                existing.isEmpty() && v.isNotEmpty() -> ops += insertRow(mime).withValue(column, v).build()
                existing.isNotEmpty() && v.isEmpty() -> existing.forEach(::deleteRow)
                existing.isNotEmpty() && existing.first().value != v -> ops += updateRow(existing.first()).withValue(column, v).build()
            }
        }
        single(Organization.CONTENT_ITEM_TYPE, Organization.COMPANY, draft.organization)
        single(Note.CONTENT_ITEM_TYPE, Note.NOTE, draft.note)

        if (ops.isNotEmpty()) resolver.applyBatch(ContactsContract.AUTHORITY, ops)
        resolver.update(ContentUris.withAppendedId(Contacts.CONTENT_URI, id), ContentValues().apply { put(Contacts.STARRED, if (draft.starred) 1 else 0) }, null, null)
        // Editing can re-aggregate; return the id the raw contact belongs to now.
        return resolver.query(ContentUris.withAppendedId(RawContacts.CONTENT_URI, nameRaw), arrayOf(RawContacts.CONTACT_ID), null, null, null)
            ?.use { c -> if (c.moveToFirst()) c.getLong(0) else null } ?: id
    }

    private fun phoneValues(b: ContentProviderOperation.Builder, p: ContactPhone, primary: Boolean?): ContentProviderOperation.Builder {
        val type = phoneType(p)
        b.withValue(Phone.NUMBER, p.number.trim()).withValue(Phone.TYPE, type).withValue(Phone.LABEL, if (type == Phone.TYPE_CUSTOM) p.label else null)
        if (primary == true) b.withValue(Data.IS_PRIMARY, 1)
        return b
    }

    private fun emailValues(b: ContentProviderOperation.Builder, e: ContactEmail): ContentProviderOperation.Builder =
        b.withValue(Email.ADDRESS, e.address.trim())
            .withValue(Email.TYPE, if (e.label.isNullOrBlank()) Email.TYPE_HOME else Email.TYPE_CUSTOM)
            .withValue(Email.LABEL, e.label?.takeIf { it.isNotBlank() })

    private fun phoneType(p: ContactPhone): Int = when {
        !p.label.isNullOrBlank() -> Phone.TYPE_CUSTOM
        else -> when (p.kind) {
            PhoneKind.Mobile -> Phone.TYPE_MOBILE
            PhoneKind.Home -> Phone.TYPE_HOME
            PhoneKind.Work -> Phone.TYPE_WORK
            PhoneKind.Main -> Phone.TYPE_MAIN
            PhoneKind.Other -> Phone.TYPE_OTHER
        }
    }

    suspend fun setStarred(id: Long, starred: Boolean): Boolean = withContext(Dispatchers.IO) {
        safeQuery(false) {
            resolver.update(ContentUris.withAppendedId(Contacts.CONTENT_URI, id), ContentValues().apply { put(Contacts.STARRED, if (starred) 1 else 0) }, null, null) > 0
        }
    }

    /** Deletes the contact from every account it is in (the caller confirms with the user first). */
    suspend fun delete(id: Long): Boolean = withContext(Dispatchers.IO) {
        safeQuery(false) { resolver.delete(ContentUris.withAppendedId(Contacts.CONTENT_URI, id), null, null) > 0 }
    }

    companion object {
        fun kind(type: Int): PhoneKind = when (type) {
            Phone.TYPE_MOBILE, Phone.TYPE_WORK_MOBILE -> PhoneKind.Mobile
            Phone.TYPE_HOME, Phone.TYPE_FAX_HOME -> PhoneKind.Home
            Phone.TYPE_WORK, Phone.TYPE_FAX_WORK, Phone.TYPE_COMPANY_MAIN, Phone.TYPE_WORK_PAGER -> PhoneKind.Work
            Phone.TYPE_MAIN -> PhoneKind.Main
            else -> PhoneKind.Other
        }
    }
}
