package com.aura.core.system.comms

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageDecoder
import android.net.Uri
import com.aura.core.comms.OutgoingAttachment
import com.aura.core.comms.mms.MmsPart
import java.io.ByteArrayOutputStream

/** Turns chosen attachments into MMS parts that fit the carrier's size limits. */
internal object MmsMedia {
    /**
     * Returns the parts, or null when an attachment cannot be read or made small enough.
     * Photos are re-encoded as JPEG within [budget] bytes in total, shared between them.
     */
    fun prepare(context: Context, attachments: List<OutgoingAttachment>, budget: Int, maxWidth: Int, maxHeight: Int): List<MmsPart>? {
        if (attachments.isEmpty()) return emptyList()
        val resolver = context.contentResolver
        val raw = attachments.map { a ->
            val bytes = runCatching { resolver.openInputStream(Uri.parse(a.uri))?.use { it.readBytes() } }.getOrNull() ?: return null
            a to bytes
        }
        val fixed = raw.filter { !isScalable(it.first.mime) }.sumOf { it.second.size }
        if (fixed > budget) return null
        val scalable = raw.count { isScalable(it.first.mime) }
        val perImage = if (scalable == 0) 0 else (budget - fixed) / scalable
        return raw.map { (a, bytes) ->
            val name = a.name ?: Uri.parse(a.uri).lastPathSegment
            if (isScalable(a.mime)) {
                val jpeg = if (bytes.size <= perImage && a.mime == "image/jpeg") bytes else compress(bytes, perImage, maxWidth, maxHeight) ?: return null
                MmsPart("image/jpeg", jpeg, name = name?.substringBeforeLast('.')?.plus(".jpg"), filename = name?.substringBeforeLast('.')?.plus(".jpg"))
            } else {
                MmsPart(a.mime, bytes, name = name, filename = name)
            }
        }
    }

    private fun isScalable(mime: String) = mime.startsWith("image/") && mime != "image/gif"

    private fun compress(bytes: ByteArray, budget: Int, maxWidth: Int, maxHeight: Int): ByteArray? {
        if (budget < 8_000) return null
        val bitmap = runCatching {
            ImageDecoder.decodeBitmap(ImageDecoder.createSource(java.nio.ByteBuffer.wrap(bytes))) { decoder, info, _ ->
                val w = info.size.width
                val h = info.size.height
                val scale = minOf(1f, maxWidth.toFloat() / w, maxHeight.toFloat() / h)
                decoder.setTargetSize((w * scale).toInt().coerceAtLeast(1), (h * scale).toInt().coerceAtLeast(1))
                decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
            }
        }.getOrNull() ?: BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: return null
        var current: Bitmap = bitmap
        repeat(6) { attempt ->
            for (quality in intArrayOf(85, 70, 55, 40)) {
                val out = ByteArrayOutputStream()
                current.compress(Bitmap.CompressFormat.JPEG, quality, out)
                if (out.size() <= budget) return out.toByteArray()
            }
            val next = Bitmap.createScaledBitmap(current, (current.width * 0.75f).toInt().coerceAtLeast(1), (current.height * 0.75f).toInt().coerceAtLeast(1), true)
            if (current !== bitmap) current.recycle()
            current = next
            if (attempt == 5) return null
        }
        return null
    }
}
