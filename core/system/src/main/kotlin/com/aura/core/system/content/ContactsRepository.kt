package com.aura.core.system.content

import android.content.ContentResolver
import android.content.ContentUris
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.ContactsContract
import com.aura.core.assistant.device.ContactRef
import com.aura.core.assistant.device.PhoneRef
import com.aura.core.assistant.device.PhoneType
import com.aura.core.comms.PhoneNumbers
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

data class ContactCard(
    val id: Long,
    val lookupKey: String,
    val name: String,
    val photoUri: Uri?,
    val starred: Boolean,
    val primaryNumber: String?,
) {
    val contentUri: Uri get() = ContactsContract.Contacts.getLookupUri(id, lookupKey)
}

/** Reads contacts through ContactsContract (requires READ_CONTACTS; callers check the capability). */
class ContactsRepository(context: Context) {
    private val resolver: ContentResolver = context.applicationContext.contentResolver
    private val packages = context.applicationContext.packageManager

    /** Starred contacts first, then frequently contacted ones (the system's "strequent" list). */
    suspend fun favorites(limit: Int = 12): List<ContactCard> = withContext(Dispatchers.IO) {
        val cards = ArrayList<ContactCard>()
        resolver.query(
            ContactsContract.Contacts.CONTENT_STREQUENT_URI,
            arrayOf(
                ContactsContract.Contacts._ID, ContactsContract.Contacts.LOOKUP_KEY, ContactsContract.Contacts.DISPLAY_NAME_PRIMARY,
                ContactsContract.Contacts.PHOTO_THUMBNAIL_URI, ContactsContract.Contacts.STARRED, ContactsContract.Contacts.HAS_PHONE_NUMBER,
            ),
            null, null, null,
        )?.use { c ->
            while (c.moveToNext() && cards.size < limit) {
                val id = c.getLong(0)
                val name = c.getString(2) ?: continue
                cards += ContactCard(id, c.getString(1).orEmpty(), name, c.getString(3)?.let(Uri::parse), c.getInt(4) == 1, null)
            }
        }
        val numbers = primaryNumbers(cards.map { it.id })
        cards.map { it.copy(primaryNumber = numbers[it.id]) }
    }

    suspend fun search(query: String, limit: Int = 30): List<ContactCard> = withContext(Dispatchers.IO) {
        if (query.isBlank()) return@withContext emptyList()
        val uri = Uri.withAppendedPath(ContactsContract.Contacts.CONTENT_FILTER_URI, Uri.encode(query))
        val out = ArrayList<ContactCard>()
        resolver.query(
            uri,
            arrayOf(ContactsContract.Contacts._ID, ContactsContract.Contacts.LOOKUP_KEY, ContactsContract.Contacts.DISPLAY_NAME_PRIMARY, ContactsContract.Contacts.PHOTO_THUMBNAIL_URI, ContactsContract.Contacts.STARRED),
            null, null, null,
        )?.use { c ->
            while (c.moveToNext() && out.size < limit) {
                out += ContactCard(c.getLong(0), c.getString(1).orEmpty(), c.getString(2) ?: continue, c.getString(3)?.let(Uri::parse), c.getInt(4) == 1, null)
            }
        }
        val numbers = primaryNumbers(out.map { it.id })
        out.map { it.copy(primaryNumber = numbers[it.id]) }
    }

    private fun primaryNumbers(ids: List<Long>): Map<Long, String> {
        if (ids.isEmpty()) return emptyMap()
        val out = HashMap<Long, String>()
        ids.chunked(200).forEach { chunk ->
            resolver.query(
                ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
                arrayOf(ContactsContract.CommonDataKinds.Phone.CONTACT_ID, ContactsContract.CommonDataKinds.Phone.NUMBER, ContactsContract.CommonDataKinds.Phone.IS_SUPER_PRIMARY),
                "${ContactsContract.CommonDataKinds.Phone.CONTACT_ID} IN (${chunk.joinToString(",")})", null,
                "${ContactsContract.CommonDataKinds.Phone.IS_SUPER_PRIMARY} DESC",
            )?.use { c -> while (c.moveToNext()) out.putIfAbsent(c.getLong(0), c.getString(1) ?: continue) }
        }
        return out
    }

    /** All contacts with their numbers, for the assistant's name resolution (kept on device). */
    suspend fun refs(): List<ContactRef> = withContext(Dispatchers.IO) {
        val byId = LinkedHashMap<Long, Triple<String, Boolean, MutableList<PhoneRef>>>()
        resolver.query(
            ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
            arrayOf(
                ContactsContract.CommonDataKinds.Phone.CONTACT_ID, ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME_PRIMARY,
                ContactsContract.CommonDataKinds.Phone.NUMBER, ContactsContract.CommonDataKinds.Phone.TYPE,
                ContactsContract.CommonDataKinds.Phone.IS_PRIMARY, ContactsContract.CommonDataKinds.Phone.STARRED,
            ),
            null, null, null,
        )?.use { c ->
            while (c.moveToNext()) {
                val id = c.getLong(0)
                val name = c.getString(1) ?: continue
                val number = c.getString(2) ?: continue
                val type = when (c.getInt(3)) {
                    ContactsContract.CommonDataKinds.Phone.TYPE_MOBILE -> PhoneType.Mobile
                    ContactsContract.CommonDataKinds.Phone.TYPE_HOME -> PhoneType.Home
                    ContactsContract.CommonDataKinds.Phone.TYPE_WORK, ContactsContract.CommonDataKinds.Phone.TYPE_WORK_MOBILE -> PhoneType.Work
                    else -> PhoneType.Other
                }
                byId.getOrPut(id) { Triple(name, c.getInt(5) == 1, ArrayList()) }.third += PhoneRef(number, type, c.getInt(4) == 1)
            }
        }
        val nicknames = HashMap<Long, MutableList<String>>()
        resolver.query(
            ContactsContract.Data.CONTENT_URI,
            arrayOf(ContactsContract.Data.CONTACT_ID, ContactsContract.CommonDataKinds.Nickname.NAME),
            "${ContactsContract.Data.MIMETYPE} = ?", arrayOf(ContactsContract.CommonDataKinds.Nickname.CONTENT_ITEM_TYPE), null,
        )?.use { c -> while (c.moveToNext()) nicknames.getOrPut(c.getLong(0)) { ArrayList() } += c.getString(1) ?: continue }
        byId.map { (id, t) -> ContactRef(id, t.first, t.third.distinctBy { it.number.filter(Char::isDigit) }, nicknames[id].orEmpty(), t.second) }
    }

    /** Contacts that have an email address, each with its addresses (the preferred one first). */
    suspend fun emails(): List<Pair<ContactRef, List<String>>> = withContext(Dispatchers.IO) {
        val byId = LinkedHashMap<Long, Pair<ContactRef, ArrayList<String>>>()
        resolver.query(
            ContactsContract.CommonDataKinds.Email.CONTENT_URI,
            arrayOf(
                ContactsContract.CommonDataKinds.Email.CONTACT_ID, ContactsContract.CommonDataKinds.Email.DISPLAY_NAME_PRIMARY,
                ContactsContract.CommonDataKinds.Email.ADDRESS, ContactsContract.CommonDataKinds.Email.STARRED,
            ),
            null, null, "${ContactsContract.CommonDataKinds.Email.IS_SUPER_PRIMARY} DESC, ${ContactsContract.CommonDataKinds.Email.IS_PRIMARY} DESC",
        )?.use { c ->
            while (c.moveToNext()) {
                val name = c.getString(1) ?: continue
                val address = c.getString(2)?.trim()?.takeIf { '@' in it } ?: continue
                byId.getOrPut(c.getLong(0)) { ContactRef(c.getLong(0), name, emptyList(), starred = c.getInt(3) == 1) to ArrayList() }.second += address
            }
        }
        byId.values.map { (contact, addresses) -> contact to addresses.distinct() }
    }

    fun contactUri(id: Long): Uri = ContentUris.withAppendedId(ContactsContract.Contacts.CONTENT_URI, id)

    /**
     * What the app [packageName] has put on the card of the contact [id]: the "Message", "Voice call"
     * and "Video call" lines the Contacts app shows, which any app may open. [number] picks the line
     * of that number when the contact has several.
     */
    suspend fun appLinks(id: Long, packageName: String, number: String? = null): Map<AppLink, Intent> = withContext(Dispatchers.IO) {
        class Row(val link: AppLink, val intent: Intent, val matches: Boolean)
        val rows = ArrayList<Row>()
        resolver.query(
            ContactsContract.Data.CONTENT_URI, arrayOf(ContactsContract.Data._ID, ContactsContract.Data.MIMETYPE, ContactsContract.Data.DATA1),
            "${ContactsContract.Data.CONTACT_ID} = ?", arrayOf(id.toString()), null,
        )?.use { c ->
            while (c.moveToNext()) {
                val type = c.getString(1)?.takeIf { packageName in it } ?: continue
                val kind = type.substringAfter(packageName)
                val link = when {
                    "video" in kind -> AppLink.VideoCall
                    // Google Meet's plain line is a video call; the one without a picture says so.
                    packageName == MEET -> if ("audio" in kind) AppLink.Call else AppLink.VideoCall
                    "call" in kind -> AppLink.Call
                    else -> AppLink.Chat
                }
                val intent = Intent(Intent.ACTION_VIEW).setDataAndType(ContentUris.withAppendedId(ContactsContract.Data.CONTENT_URI, c.getLong(0)), type).setPackage(packageName)
                // "com.whatsapp" also stands in the lines of WhatsApp Business, which only that app opens.
                if (packages.queryIntentActivities(intent, PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_DEFAULT_ONLY.toLong())).isEmpty()) continue
                rows += Row(link, intent, number != null && PhoneNumbers.same(c.getString(2).orEmpty().substringBefore('@'), number))
            }
        }
        rows.sortedByDescending { it.matches }.distinctBy { it.link }.associate { it.link to it.intent }
    }

    enum class AppLink { Chat, Call, VideoCall }

    private companion object { const val MEET = "com.google.android.apps.tachyon" }
}
