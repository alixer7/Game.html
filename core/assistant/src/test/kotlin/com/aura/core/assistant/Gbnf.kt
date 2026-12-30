package com.aura.core.assistant

/**
 * Reads a grammar in llama.cpp's GBNF notation and tells whether a text follows it, so tests can
 * ask what a model could answer rather than how the grammar is written. Covers what
 * [com.aura.core.assistant.brain.ToolGrammar] uses: literals, character classes, groups,
 * alternatives, rule names and the repetitions `?`, `*` and `{m,n}`.
 */
class Gbnf(source: String) {
    private sealed interface Node
    private data class Lit(val text: String) : Node
    private data class Chars(val not: Boolean, val ranges: List<IntRange>) : Node
    private data class Ref(val rule: String) : Node
    private data class Seq(val parts: List<Node>) : Node
    private data class Alt(val choices: List<Node>) : Node
    private data class Repeat(val node: Node, val min: Int, val max: Int) : Node

    private val rules: Map<String, Node> = source.lines().filter { it.isNotBlank() }.associate { line ->
        val (name, body) = line.split(" ::= ", limit = 2)
        name to Parser(body).all()
    }

    init {
        fun names(n: Node): List<String> = when (n) {
            is Ref -> listOf(n.rule)
            is Seq -> n.parts.flatMap(::names)
            is Alt -> n.choices.flatMap(::names)
            is Repeat -> names(n.node)
            else -> emptyList()
        }
        val missing = rules.values.flatMap(::names).toSet() - rules.keys
        require(missing.isEmpty()) { "undefined rules: $missing" }
    }

    fun accepts(text: String): Boolean = text.length in ends(Ref("root"), text, 0)

    private fun ends(n: Node, s: String, at: Int): Set<Int> = when (n) {
        is Lit -> if (s.startsWith(n.text, at)) setOf(at + n.text.length) else emptySet()
        is Chars -> if (at < s.length && n.ranges.any { s[at].code in it } != n.not) setOf(at + 1) else emptySet()
        is Ref -> ends(rules.getValue(n.rule), s, at)
        is Seq -> n.parts.fold(setOf(at)) { from, part -> from.flatMapTo(HashSet()) { ends(part, s, it) } }
        is Alt -> n.choices.flatMapTo(HashSet()) { ends(it, s, at) }
        is Repeat -> {
            val out = HashSet<Int>()
            var from = setOf(at)
            var times = 0
            if (n.min == 0) out += at
            while (times < n.max && from.isNotEmpty()) {
                from = from.flatMapTo(HashSet()) { ends(n.node, s, it) }
                times++
                if (times >= n.min && !out.addAll(from)) break
            }
            out
        }
    }

    private class Parser(private val s: String) {
        private var i = 0

        fun all(): Node = alternatives().also { skip(); check(i == s.length) { "left over: ${s.substring(i).take(40)}" } }

        private fun skip() { while (i < s.length && s[i] == ' ') i++ }

        private fun alternatives(): Node {
            val out = mutableListOf(sequence())
            while (true) {
                skip()
                if (i < s.length && s[i] == '|') { i++; out += sequence() } else break
            }
            return out.singleOrNull() ?: Alt(out)
        }

        private fun sequence(): Node {
            val out = mutableListOf<Node>()
            while (true) {
                skip()
                if (i >= s.length || s[i] == '|' || s[i] == ')') break
                out += repeated(single())
            }
            return out.singleOrNull() ?: Seq(out)
        }

        private fun single(): Node = when (s[i]) {
            '"' -> { i++; val t = StringBuilder(); while (s[i] != '"') t.appendCodePoint(char()); i++; Lit(t.toString()) }
            '[' -> chars()
            '(' -> { i++; alternatives().also { skip(); check(s[i] == ')'); i++ } }
            else -> { val from = i; while (i < s.length && (s[i].isLetterOrDigit() || s[i] == '-')) i++; check(i > from) { "unexpected '${s[i]}'" }; Ref(s.substring(from, i)) }
        }

        private fun chars(): Node {
            i++
            val not = s[i] == '^'
            if (not) i++
            val ranges = mutableListOf<IntRange>()
            while (s[i] != ']') {
                val a = char()
                ranges += if (s[i] == '-' && s[i + 1] != ']') { i++; a..char() } else a..a
            }
            i++
            return Chars(not, ranges)
        }

        private fun char(): Int {
            if (s[i] != '\\') return s[i++].code
            val c = s[i + 1]
            val digits = when (c) { 'x' -> 2; 'u' -> 4; 'U' -> 8; else -> 0 }
            i += 2
            if (digits == 0) return when (c) { 'n' -> 10; 't' -> 9; 'r' -> 13; '"', '\\', '[', ']' -> c.code; else -> error("unknown escape \\$c") }
            return s.substring(i, i + digits).toInt(16).also { i += digits }
        }

        private fun repeated(n: Node): Node {
            if (i >= s.length) return n
            return when (s[i]) {
                '?' -> { i++; Repeat(n, 0, 1) }
                '*' -> { i++; Repeat(n, 0, Int.MAX_VALUE) }
                '{' -> { val (a, b) = s.substring(i + 1, s.indexOf('}', i)).split(','); i = s.indexOf('}', i) + 1; Repeat(n, a.toInt(), b.toInt()) }
                else -> n
            }
        }
    }
}
