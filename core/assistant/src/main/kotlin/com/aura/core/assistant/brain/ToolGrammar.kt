package com.aura.core.assistant.brain

import com.aura.core.assistant.provider.ToolSpec
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonPrimitive

/**
 * Builds the GBNF grammar (llama.cpp's format) that the on-device model's answers must follow:
 *
 *     {"thought": "...", "tool": "<name>", "args": {...}}    to call a tool, or
 *     {"thought": "...", "reply": "..."}                      to answer the user.
 *
 * Each tool's `args` object is spelled out from its schema: exactly its argument names, in
 * schema order, with integers, booleans, strings or one of its enum values. Optional arguments
 * may be `null`. A small model therefore cannot name a tool that doesn't exist, misspell an
 * argument or produce JSON that doesn't parse; whether the values make sense is checked later.
 */
object ToolGrammar {
    fun build(tools: List<ToolSpec>): String = buildString {
        appendLine("root ::= \"{\" ws \"\\\"thought\\\":\" ws string \",\" ws ( reply | call ) ws \"}\"")
        appendLine("reply ::= \"\\\"reply\\\":\" ws string")
        appendLine("call ::= " + tools.joinToString(" | ") { "call-" + rule(it.name) })
        for (t in tools) {
            val props = t.schema["properties"] as? JsonObject ?: JsonObject(emptyMap())
            val required = (t.schema["required"] as? JsonArray)?.map { it.jsonPrimitive.content }.orEmpty().toSet()
            val args = if (props.isEmpty()) "\"{\" ws \"}\"" else props.entries.joinToString(" \",\" ws ", prefix = "\"{\" ws ", postfix = " ws \"}\"") { (name, schema) ->
                val value = value(schema as JsonObject)
                "\"\\\"$name\\\":\" ws " + if (name in required) value else "( $value | \"null\" )"
            }
            appendLine("call-${rule(t.name)} ::= \"\\\"tool\\\":\" ws \"\\\"${t.name}\\\"\" \",\" ws \"\\\"args\\\":\" ws $args")
        }
        appendLine("string ::= \"\\\"\" char* \"\\\"\"")
        appendLine("char ::= [^\"\\\\\\x7F\\x00-\\x1F] | \"\\\\\" ([\"\\\\/bfnrt] | \"u\" [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F])")
        appendLine("integer ::= \"-\"? [0-9] [0-9]? [0-9]? [0-9]? [0-9]? [0-9]?")
        appendLine("boolean ::= \"true\" | \"false\"")
        appendLine("ws ::= [ \\t\\n]? [ \\t\\n]?")
    }

    private fun value(schema: JsonObject): String {
        val values = (schema["enum"] as? JsonArray)?.map { it.jsonPrimitive.content }
        if (values != null) return "( " + values.joinToString(" | ") { "\"\\\"${escape(it)}\\\"\"" } + " )"
        return when (schema["type"]?.jsonPrimitive?.content) {
            "integer", "number" -> "integer"
            "boolean" -> "boolean"
            else -> "string"
        }
    }

    /** GBNF rule names allow letters, digits and dashes. */
    private fun rule(name: String) = name.replace(Regex("[^A-Za-z0-9]"), "-")

    private fun escape(s: String) = s.replace("\\", "\\\\\\\\").replace("\"", "\\\\\\\"")
}
