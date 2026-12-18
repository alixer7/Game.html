package com.aura.core.assistant.claude

import com.anthropic.core.JsonValue
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.longOrNull

/** Converts between the assistant core's kotlinx JSON and the SDK's [JsonValue] without going through text. */
internal object JsonBridge {
    fun toJsonValue(element: JsonElement): JsonValue = JsonValue.from(toPlain(element))

    fun toPlain(element: JsonElement): Any? = when (element) {
        JsonNull -> null
        is JsonPrimitive -> if (element.isString) element.content
        else element.booleanOrNull ?: element.longOrNull ?: element.doubleOrNull ?: element.content
        is JsonArray -> element.map { toPlain(it) }
        is JsonObject -> element.entries.associateTo(LinkedHashMap()) { (k, v) -> k to toPlain(v) }
    }

    fun toKotlin(value: JsonValue): JsonElement = value.accept(object : JsonValue.Visitor<JsonElement> {
        override fun visitNull(): JsonElement = JsonNull
        override fun visitMissing(): JsonElement = JsonNull
        override fun visitDefault(): JsonElement = JsonNull
        override fun visitBoolean(value: Boolean): JsonElement = JsonPrimitive(value)
        override fun visitNumber(value: Number): JsonElement = JsonPrimitive(value)
        override fun visitString(value: String): JsonElement = JsonPrimitive(value)
        override fun visitArray(values: List<JsonValue>): JsonElement = JsonArray(values.map { toKotlin(it) })
        override fun visitObject(values: Map<String, JsonValue>): JsonElement =
            JsonObject(values.entries.associateTo(LinkedHashMap()) { (k, v) -> k to toKotlin(v) })
    })
}
