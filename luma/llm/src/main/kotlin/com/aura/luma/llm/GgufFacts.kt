package com.aura.luma.llm

import java.io.DataInputStream
import java.io.EOFException
import java.io.File
import java.io.IOException
import java.io.InputStream

/** What a model file says about itself at its beginning (GGUF, llama.cpp's format). */
internal class GgufFacts(private val values: Map<String, String>) {
    val architecture: String get() = values["general.architecture"].orEmpty()

    /** The model's name, or null if the file has none worth showing. */
    val name: String? get() = values["general.name"]?.replace('_', ' ')?.replace('-', ' ')?.trim()?.takeIf { it.length in 2..60 }

    /** Whether it is a language model that writes: not a picture encoder, a search index or an add-on to another model. */
    val chats: Boolean get() = architecture.isNotEmpty() && values["general.type"].let { it == null || it == "model" } && NOT_CHAT.none { it in architecture }

    companion object {
        private val NOT_CHAT = listOf("clip", "bert", "t5encoder", "whisper", "wavtokenizer", "embedding", "sam", "flux", "unet", "vae")
        private const val MAX_ENTRIES = 4096L

        /** Null if [file] is not a model file. */
        fun of(file: File): GgufFacts? = try {
            file.inputStream().use(::read)
        } catch (_: IOException) {
            null
        }

        fun read(input: InputStream): GgufFacts? {
            val data = DataInputStream(input.buffered(1 shl 16))
            return try {
                Reader(data).facts()
            } catch (_: EOFException) {
                null
            }
        }

        private class Reader(private val data: DataInputStream) {
            private fun int() = Integer.reverseBytes(data.readInt())
            private fun long() = java.lang.Long.reverseBytes(data.readLong())

            private fun text(): String? {
                val n = long()
                if (n !in 0..MAX_TEXT) return null
                return ByteArray(n.toInt()).also { data.readFully(it) }.decodeToString()
            }

            fun facts(): GgufFacts? {
                if (data.readInt() != MAGIC || int() !in 2..3) return null
                long() // how many tensors
                val entries = long()
                if (entries !in 1..MAX_ENTRIES) return null
                val values = HashMap<String, String>()
                for (i in 0 until entries) {
                    val key = text() ?: return null
                    // What it is comes first; from here on it is about words and their pieces.
                    if (key.startsWith("tokenizer.") && "general.architecture" in values) break
                    values[key] = value(int()) ?: return null
                }
                return GgufFacts(values)
            }

            /** The value as text; empty for lists, which are skipped. Null if the file makes no sense. */
            private fun value(type: Int): String? = when (type) {
                TEXT -> text()
                LIST -> {
                    val of = int()
                    val n = long()
                    val size = SIZES[of]
                    when {
                        n !in 0..MAX_LIST -> null
                        size != null -> { data.skipNBytesCompat(n * size); "" }
                        of == TEXT -> { for (i in 0 until n) text() ?: return null; "" }
                        else -> null
                    }
                }
                4, 5 -> int().toString()
                10, 11 -> long().toString()
                else -> SIZES[type]?.let { data.skipNBytesCompat(it.toLong()); "" }
            }
        }

        private const val MAGIC = 0x47475546 // "GGUF"
        private const val TEXT = 8
        private const val LIST = 9
        private const val MAX_TEXT = 4L shl 20
        private const val MAX_LIST = 16L shl 20

        /** Bytes of each fixed-size kind of value: small and large numbers, fractions, yes or no. */
        private val SIZES = mapOf(0 to 1, 1 to 1, 2 to 2, 3 to 2, 4 to 4, 5 to 4, 6 to 4, 7 to 1, 10 to 8, 11 to 8, 12 to 8)

        /** InputStream.skipNBytes came with Android 14. */
        private fun DataInputStream.skipNBytesCompat(n: Long) {
            var left = n
            while (left > 0) {
                val skipped = skip(left)
                if (skipped > 0) left -= skipped else { readByte(); left-- }
            }
        }
    }
}
