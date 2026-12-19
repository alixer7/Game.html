package com.aura.core.comms

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

/** Consecutive call-log entries with the same number on the same day, shown as one row. */
data class CallGroup(val records: List<CallRecord>) {
    init { require(records.isNotEmpty()) }
    val latest: CallRecord get() = records.first()
    val count: Int get() = records.size
    val key: String get() = "${latest.id}"
    val missed: Boolean get() = latest.direction == CallDirection.Missed
    val unseen: Int get() = records.count { it.isNew && it.direction == CallDirection.Missed }
}

object CallGrouping {
    /** Groups [records] (newest first). Private numbers are never merged. */
    fun group(records: List<CallRecord>, zone: ZoneId = ZoneId.systemDefault()): List<CallGroup> {
        val out = ArrayList<CallGroup>()
        var current = ArrayList<CallRecord>()
        var currentKey: String? = null
        var currentDay: LocalDate? = null
        for (r in records) {
            val day = Instant.ofEpochMilli(r.timestamp).atZone(zone).toLocalDate()
            val key = if (r.isPrivate) null else PhoneNumbers.key(r.number)
            val joins = key != null && key == currentKey && day == currentDay &&
                (r.direction == CallDirection.Missed) == (current.first().direction == CallDirection.Missed)
            if (!joins && current.isNotEmpty()) {
                out += CallGroup(current)
                current = ArrayList()
            }
            current += r
            currentKey = key
            currentDay = day
        }
        if (current.isNotEmpty()) out += CallGroup(current)
        return out
    }

    /** Section a timestamp falls into, relative to [now]. */
    fun section(timestamp: Long, now: Long, zone: ZoneId = ZoneId.systemDefault()): DaySection {
        val day = Instant.ofEpochMilli(timestamp).atZone(zone).toLocalDate()
        val today = Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
        return when {
            !day.isBefore(today) -> DaySection.Today
            day == today.minusDays(1) -> DaySection.Yesterday
            day.isAfter(today.minusDays(7)) -> DaySection.ThisWeek
            else -> DaySection.Older
        }
    }
}

enum class DaySection { Today, Yesterday, ThisWeek, Older }

/** One dialer suggestion: a contact number (or a call-log number) that matches what was typed. */
data class DialMatch(
    val number: String,
    val name: String?,
    val contactId: Long?,
    val photoUri: String?,
    val kind: PhoneKind?,
    /** Custom number label, when the contact has one. */
    val label: String?,
    /** Higher is better. */
    val score: Int,
    /** Which part matched, for highlighting: the name or the number. */
    val byName: Boolean,
)

/**
 * Dialer search: keypad digits are matched against contact names (T9) and against numbers
 * (anywhere in the digits). Recent call-log numbers that belong to no contact are included so a
 * number dialled once can be found again.
 */
object DialSearch {
    fun search(digits: String, contacts: List<Contact>, recent: List<CallRecord>, limit: Int = 30): List<DialMatch> {
        val q = PhoneNumbers.normalize(digits).trimStart('+')
        if (q.isEmpty()) return emptyList()
        val out = ArrayList<DialMatch>()
        val seen = HashSet<String>()
        for (c in contacts) {
            val nameScore = T9.match(c.name, q)
            for (p in c.phones) {
                val n = PhoneNumbers.normalize(p.number).trimStart('+')
                if (n.isEmpty()) continue
                val numberScore = when {
                    n.startsWith(q) -> 5
                    n.contains(q) -> 4
                    // National vs international prefix: "050…" typed for "+97150…".
                    q.length >= 4 && q.startsWith("0") && n.contains(q.drop(1)) -> 4
                    else -> 0
                }
                val best = maxOf(nameScore * 2, numberScore + if (nameScore > 0) 1 else 0)
                if (best == 0) continue
                if (!seen.add(PhoneNumbers.key(p.number))) continue
                out += DialMatch(p.number, c.name, c.id, c.photoUri, p.kind, p.label, best + if (c.starred) 1 else 0, byName = nameScore * 2 >= numberScore && nameScore > 0)
            }
        }
        for (r in recent) {
            if (r.isPrivate) continue
            val n = PhoneNumbers.normalize(r.number).trimStart('+')
            if (!n.contains(q)) continue
            if (!seen.add(PhoneNumbers.key(r.number))) continue
            out += DialMatch(r.number, r.name, r.contactId, r.photoUri, r.numberKind, r.numberLabel, if (n.startsWith(q)) 3 else 2, byName = false)
        }
        return out.sortedWith(compareByDescending<DialMatch> { it.score }.thenBy { it.name ?: "\uFFFF" }).take(limit)
    }
}

/** Contact list search by name, number or email (case and accent insensitive). */
object ContactSearch {
    fun filter(contacts: List<Contact>, query: String): List<Contact> {
        val q = fold(query.trim())
        if (q.isEmpty()) return contacts
        val digits = PhoneNumbers.normalize(query).trimStart('+')
        return contacts.mapNotNull { c ->
            val name = fold(c.name)
            val score = when {
                name.startsWith(q) -> 4
                name.split(' ').any { it.startsWith(q) } -> 3
                name.contains(q) -> 2
                digits.length >= 3 && c.phones.any { PhoneNumbers.normalize(it.number).contains(digits) } -> 2
                c.emails.any { fold(it.address).contains(q) } -> 1
                c.organization?.let { fold(it).contains(q) } == true -> 1
                else -> 0
            }
            if (score > 0) c to score else null
        }.sortedWith(compareByDescending<Pair<Contact, Int>> { it.second }.thenBy { it.first.name.lowercase() }).map { it.first }
    }

    /** Lower-cases and strips Latin accents and Arabic diacritics so "jose" finds "José". */
    fun fold(text: String): String {
        val n = java.text.Normalizer.normalize(text.lowercase(), java.text.Normalizer.Form.NFD)
        return buildString(n.length) {
            for (ch in n) {
                val type = Character.getType(ch)
                if (type == Character.NON_SPACING_MARK.toInt()) continue
                if (ch == '\u0640') continue // tatweel
                append(
                    when (ch) {
                        'أ', 'إ', 'آ' -> 'ا'
                        'ة' -> 'ه'
                        'ى' -> 'ي'
                        else -> ch
                    },
                )
            }
        }
    }
}

/** How many SMS a text takes (GSM 7-bit: 160 / 153 per part; anything else UCS-2: 70 / 67). */
object SmsCounter {
    private const val BASIC = "@£\$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞ\u001BÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà"
    private const val EXTENDED = "^{}\\[~]|€\u000C"

    data class Count(val parts: Int, val remaining: Int, val unicode: Boolean)

    fun count(text: String): Count {
        if (text.isEmpty()) return Count(0, 160, false)
        var septets = 0
        var gsm = true
        for (ch in text) {
            when {
                BASIC.indexOf(ch) >= 0 -> septets += 1
                EXTENDED.indexOf(ch) >= 0 -> septets += 2
                else -> { gsm = false; break }
            }
        }
        return if (gsm) {
            if (septets <= 160) Count(1, 160 - septets, false)
            else { val parts = (septets + 152) / 153; Count(parts, parts * 153 - septets, false) }
        } else {
            // UTF-16 code units: characters outside the BMP (most emoji) take two.
            val units = text.length
            if (units <= 70) Count(1, 70 - units, true)
            else { val parts = (units + 66) / 67; Count(parts, parts * 67 - units, true) }
        }
    }
}

/** Finds the contact behind a phone number or e-mail address quickly. */
class NameIndex(contacts: List<Contact>) {
    private val byKey = HashMap<String, MutableList<Pair<Contact, String>>>()
    private val byEmail = HashMap<String, Contact>()

    init {
        for (c in contacts) {
            for (p in c.phones) {
                val k = PhoneNumbers.key(p.number)
                if (k.isNotEmpty()) byKey.getOrPut(k) { ArrayList() } += c to p.number
            }
            for (e in c.emails) byEmail.putIfAbsent(e.address.trim().lowercase(), c)
        }
    }

    fun contact(address: String): Contact? {
        if (address.contains('@')) return byEmail[address.trim().lowercase()]
        val list = byKey[PhoneNumbers.key(address)] ?: return null
        return list.firstOrNull { PhoneNumbers.same(it.second, address) }?.first
    }

    fun name(address: String): String? = contact(address)?.name
}
