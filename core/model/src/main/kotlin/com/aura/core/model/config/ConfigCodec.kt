package com.aura.core.model.config

import com.aura.core.model.theme.ThemeSpec
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.decodeFromJsonElement
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.int
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive

/** A JSON-level transformation from one schema version to the next. */
fun interface JsonMigration {
    fun migrate(root: JsonObject): JsonObject
}

/**
 * Ordered chain of migrations keyed by the version they upgrade *from*. Migrations operate on raw
 * JSON so they can rename, move or restructure fields that the current data classes no longer know.
 */
class ConfigMigrations(private val steps: Map<Int, JsonMigration>) {
    fun migrate(root: JsonObject, from: Int, to: Int): JsonObject {
        var current = root
        for (v in from until to) {
            val step = steps[v] ?: throw IllegalStateException("No migration from schema $v to ${v + 1}")
            current = step.migrate(current)
            current = JsonObject(current + ("schemaVersion" to JsonPrimitive(v + 1)))
        }
        return current
    }

    companion object {
        /**
         * v0 = unversioned files written before `schemaVersion` existed. Early builds used the keys
         * `assistant` and `edge`; they are renamed to `luma` and `edgePanel`.
         */
        private val V0_TO_V1 = JsonMigration { root ->
            val renames = mapOf("assistant" to "luma", "edge" to "edgePanel")
            JsonObject(root.entries.associate { (k, v) -> (renames[k] ?: k) to v })
        }

        /**
         * v1 -> v2: the edge panel used to be off until switched on in Settings, so nobody found
         * its handle. It is now on by default, and turned on in files written before this change
         * (where `false` was the untouched default rather than a choice).
         */
        private val V1_TO_V2 = JsonMigration { root ->
            val edge = (root["edgePanel"] as? JsonObject) ?: JsonObject(emptyMap())
            JsonObject(root + ("edgePanel" to JsonObject(edge + ("enabled" to JsonPrimitive(true)))))
        }

        val Default = ConfigMigrations(mapOf(0 to V0_TO_V1, 1 to V1_TO_V2))
    }
}

sealed interface DecodeResult {
    data class Success(
        val config: AuraConfig,
        val fromVersion: Int,
        /** File came from a newer Aura version: decoded best-effort, unknown fields dropped. */
        val newerThanApp: Boolean,
    ) : DecodeResult {
        val migrated: Boolean get() = fromVersion < ConfigCodec.CURRENT_SCHEMA
    }

    data class Failure(val error: Throwable) : DecodeResult
}

@Serializable
private data class ThemeEnvelope(
    val format: String = ConfigCodec.THEME_FORMAT,
    val formatVersion: Int = ConfigCodec.THEME_FORMAT_VERSION,
    val theme: ThemeSpec,
)

object ConfigCodec {
    const val CURRENT_SCHEMA = 2
    const val THEME_FORMAT = "aura-theme"
    const val THEME_FORMAT_VERSION = 1

    val json: Json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        explicitNulls = false
        coerceInputValues = true
        prettyPrint = true
        prettyPrintIndent = "  "
    }

    fun encode(config: AuraConfig): String = json.encodeToString(AuraConfig.serializer(), config)

    fun decode(text: String, migrations: ConfigMigrations = ConfigMigrations.Default): DecodeResult = try {
        val root = json.parseToJsonElement(text).jsonObject
        val version = root["schemaVersion"]?.jsonPrimitive?.intOrNull ?: 0
        val migrated = if (version < CURRENT_SCHEMA) migrations.migrate(root, version, CURRENT_SCHEMA) else root
        val config = json.decodeFromJsonElement<AuraConfig>(migrated)
        DecodeResult.Success(config.copy(schemaVersion = CURRENT_SCHEMA), version, version > CURRENT_SCHEMA)
    } catch (t: Throwable) {
        DecodeResult.Failure(t)
    }

    fun encodeTheme(theme: ThemeSpec): String =
        json.encodeToString(ThemeEnvelope.serializer(), ThemeEnvelope(theme = theme))

    /** Accepts an exported envelope or a bare theme object. */
    fun decodeTheme(text: String): Result<ThemeSpec> = runCatching {
        val root = json.parseToJsonElement(text).jsonObject
        val format = root["format"]?.jsonPrimitive?.contentOrNull
        if (format != null) {
            require(format == THEME_FORMAT) { "Not an Aura theme file (format=$format)" }
            val v = root["formatVersion"]?.jsonPrimitive?.int ?: 1
            require(v <= THEME_FORMAT_VERSION + 10) { "Theme format $v is too new" }
            json.decodeFromJsonElement<ThemeSpec>(root.getValue("theme"))
        } else {
            json.decodeFromJsonElement<ThemeSpec>(root)
        }
    }

    /** Deep copy through JSON; used to verify that a configuration survives persistence unchanged. */
    fun roundTrip(value: AuraConfig): AuraConfig = json.decodeFromJsonElement(AuraConfig.serializer(), json.encodeToJsonElement(AuraConfig.serializer(), value))
}
