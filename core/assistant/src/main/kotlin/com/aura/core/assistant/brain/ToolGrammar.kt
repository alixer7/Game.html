package com.aura.core.assistant.brain

import com.aura.core.assistant.agent.ScreenView
import com.aura.core.assistant.provider.ToolCall
import com.aura.core.assistant.provider.ToolSpec
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonPrimitive

/**
 * Builds the GBNF grammar (llama.cpp's format) that the on-device model's answers must follow:
 *
 *     {"thought": "...", "tool": "<name>", "args": {...}, "done": true}    to call a tool, or
 *     {"thought": "...", "reply": "..."}                                    to answer the user.
 *
 * Each tool's `args` object is spelled out from its schema: exactly its argument names, in
 * schema order, with integers, booleans, strings or one of its enum values. Optional arguments
 * may be `null`. A small model therefore cannot name a tool that doesn't exist, misspell an
 * argument or produce JSON that doesn't parse; whether the values make sense is checked later.
 * The thought is kept short: what a small model writes at length there costs seconds and tends
 * to lead it astray. Letters of a [Script] are only possible if the conversation calls for it:
 * small models that know many languages slip into another one in the middle of a word.
 *
 * Tools that work a screen can only name what is listed on it, so there is nothing to tap before
 * the model has seen the screen. And a call that has brought nothing new twice isn't possible any
 * more: what a small model has just written pulls it into writing it again.
 */
object ToolGrammar {
    private const val MAX_THOUGHT = 120
    private const val MAX_LABEL = 48
    private const val TYPE = "type_text"

    /** Writing systems an answer in Arabic or English has no use for, unless its topic does. [letters]: a character class of GBNF and of regular expressions. */
    enum class Script(internal val letters: String, languages: String) {
        Arabic("\\u0600-\\u06FF\\u0750-\\u077F\\u08A0-\\u08FF\\uFB50-\\uFDFF\\uFE70-\\uFEFC", "arab|persian|farsi|urdu|pashto|kurd|quran|koran"),
        EastAsian("\\u1100-\\u11FF\\u2E80-\\u9FFF\\uA960-\\uA97F\\uAC00-\\uD7FF\\uF900-\\uFAFF\\uFF00-\\uFFEF", "chin[ae]|mandarin|cantonese|japan|korea|kanji|صين|يابان|كوري"),
        Cyrillic("\\u0400-\\u052F", "russia|ukrain|belarus|bulgar|serbia|macedon|mongol|kazakh|cyrillic|روس|اوكران|أوكران|بلغار|صرب"),
        ;

        private val calledFor = Regex("[$letters]|$languages", RegexOption.IGNORE_CASE)

        /** Whether an answer to [text] may need these letters: they are in it, or it speaks of a language written in them. */
        fun isIn(text: String): Boolean = calledFor.containsMatchIn(text)
    }

    /**
     * [without]: the writing systems no answer may use. [screen]: what is on the screen the model saw
     * last, or null if it has seen none. [spent]: calls it can't make again.
     */
    fun build(tools: List<ToolSpec>, without: Set<Script> = emptySet(), screen: List<ScreenView.Listed>? = null, spent: List<ToolCall> = emptyList()): String = buildString {
        val calls = tools.mapNotNull { t -> arguments(t, screen, spent.filter { it.name == t.name })?.let { t.name to it } }
        appendLine("root ::= \"{\" ws \"\\\"thought\\\":\" ws thought \",\" ws ( reply | call \",\" ws \"\\\"done\\\":\" ws boolean ) ws \"}\"")
        appendLine("thought ::= \"\\\"\" char{0,$MAX_THOUGHT} \"\\\"\"")
        appendLine("reply ::= \"\\\"reply\\\":\" ws string")
        appendLine("call ::= " + calls.joinToString(" | ") { "call-" + rule(it.first) })
        for ((name, args) in calls) appendLine("call-${rule(name)} ::= \"\\\"tool\\\":\" ws \"\\\"$name\\\"\" \",\" ws \"\\\"args\\\":\" ws $args")
        appendLine("string ::= \"\\\"\" char* \"\\\"\"")
        appendLine("char ::= [^\"\\\\\\x7F\\x00-\\x1F${without.joinToString("") { it.letters }}] | \"\\\\\" ([\"\\\\/bfnrt] | \"u\" [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F])")
        appendLine("integer ::= \"-\"? [0-9] [0-9]? [0-9]? [0-9]? [0-9]? [0-9]?")
        appendLine("boolean ::= \"true\" | \"false\"")
        appendLine("ws ::= \" \"?")
    }

    /** The arguments of a tool as a rule's body, or null if it can't be called now. */
    private fun arguments(t: ToolSpec, screen: List<ScreenView.Listed>?, spent: List<ToolCall>): String? {
        val props = t.schema["properties"] as? JsonObject ?: JsonObject(emptyMap())
        val required = (t.schema["required"] as? JsonArray)?.map { it.jsonPrimitive.content }.orEmpty().toSet()
        val onScreen = "element" in props && "label" in props
        if (!onScreen && spent.isNotEmpty()) return null
        val parts = props.entries.mapNotNull { (name, schema) ->
            when {
                onScreen && name == "element" -> null
                onScreen && name == "label" -> targets(screen.orEmpty().filter { it.field || t.name != TYPE }, spent) ?: return null
                name == "element" -> "\"\\\"element\\\":\" ws ( " + (screen.orEmpty().filter { it.scrollable }.map { "\"${it.number}\"" } + "\"null\"").joinToString(" | ") + " )"
                else -> value(schema as JsonObject).let { "\"\\\"$name\\\":\" ws " + if (name in required) it else "( $it | \"null\" )" }
            }
        }
        return if (parts.isEmpty()) "\"{\" ws \"}\"" else parts.joinToString(" \",\" ws ", prefix = "\"{\" ws ", postfix = " ws \"}\"")
    }

    /** Label and number together, one choice for each element; null if there is none left to name. */
    private fun targets(elements: List<ScreenView.Listed>, spent: List<ToolCall>): String? {
        val gone = spent.mapNotNull { (it.arguments["element"] as? JsonPrimitive)?.intOrNull }.toSet()
        val choices = elements.filter { it.number !in gone }.map { e ->
            val label = if (e.label.isEmpty()) "null" else JsonPrimitive(short(e.label)).toString()
            "\"" + "$label, \"element\": ${e.number}".replace("\\", "\\\\").replace("\"", "\\\"") + "\""
        }
        // What all choices begin with stands before them: until they differ there is only one to follow.
        return if (choices.isEmpty()) null else choices.joinToString(" | ", "\"\\\"label\\\": \" ( ", " )")
    }

    /** Long texts by their beginning: the number says which is meant, and every word takes time to write. */
    private fun short(label: String): String =
        if (label.length <= MAX_LABEL) label else label.take(MAX_LABEL).substringBeforeLast(' ').trimEnd(' ', '·', ',', '.') + "…"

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
