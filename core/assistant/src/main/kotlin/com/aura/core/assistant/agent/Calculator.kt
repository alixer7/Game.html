package com.aura.core.assistant.agent

import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import java.math.BigDecimal
import java.math.MathContext
import java.math.RoundingMode

/**
 * Exact arithmetic, so sums are worked out rather than guessed by a model: + - × ÷ % ^, parentheses,
 * unary minus, sqrt and abs, Arabic-Indic digits. [fromWords] reads sums as people say them.
 */
object Calculator {
    class Error(message: String) : Exception(message)

    private val mc = MathContext(34, RoundingMode.HALF_EVEN)

    fun evaluate(expression: String): String {
        val src = expression.map { c ->
            when (c) {
                in '٠'..'٩' -> '0' + (c - '٠')
                in '۰'..'۹' -> '0' + (c - '۰')
                '×', 'x', 'X' -> '*'
                '÷' -> '/'
                '−', '–' -> '-'
                '٫' -> '.'
                '،' -> ','
                else -> c
            }
        }.joinToString("").replace(",", "").lowercase()
        val p = Parser(src)
        val v = p.expr()
        p.skip()
        if (p.i != src.length) throw Error("unexpected '${src[p.i]}' at position ${p.i + 1}")
        return format(v)
    }

    /** The value of a sum given as symbols or in words ("15% of 240", "١٢ ضرب ٧"). */
    fun solve(expression: String): String = evaluate(fromWords(expression, bare = true) ?: expression)

    private val leadIns = setOf(
        "luma", "hey", "please", "what's", "whats", "what", "is", "calculate", "compute", "how", "much", "does", "work", "out", "solve", "tell", "me", "the", "a", "an", "result", "equals",
        "لوما", "احسب", "احسبي", "احسبلي", "لي", "كم", "يساوي", "تساوي", "ناتج", "حاصل", "ما", "هو", "هي", "وش", "شو", "ايش", "ايه", "يطلع",
    )
    private val endings = setOf("equal", "equals", "=", "?", "؟", "please", "make", "is", "!", ".", "يساوي", "تساوي", "كم", "يطلع", "لو")
    private val token = Regex("\\d[\\d,]*(?:\\.\\d+)?|\\.\\d+|[\\p{L}\\p{M}']+|\\S")
    private val phrases = listOf(
        listOf("divided", "by") to "/", listOf("multiplied", "by") to "*", listOf("to", "the", "power", "of") to "^", listOf("to", "the", "power") to "^",
        listOf("square", "root", "of") to "sqrt", listOf("square", "root") to "sqrt", listOf("root", "of") to "sqrt", listOf("per", "cent") to "%",
        listOf("half", "of") to "0.5*", listOf("quarter", "of") to "0.25*", listOf("third", "of") to "(1/3)*",
        listOf("في", "الميه") to "%", listOf("في", "المييه") to "%", listOf("في", "المايه") to "%", listOf("مقسوم", "علي") to "/", listOf("تقسيم", "علي") to "/", listOf("مضروب", "في") to "*", listOf("ضرب", "في") to "*",
        listOf("الجذر", "التربيعي", "ل") to "sqrt", listOf("نص", "ال") to "0.5*",
    )
    private val words = mapOf(
        "plus" to "+", "minus" to "-", "times" to "*", "x" to "*", "over" to "/", "percent" to "%", "squared" to "^2", "cubed" to "^3", "sqrt" to "sqrt", "double" to "2*",
        "زايد" to "+", "جمع" to "+", "ناقص" to "-", "طرح" to "-", "ضرب" to "*", "في" to "*", "علي" to "/", "تقسيم" to "/", "قسمه" to "/", "بالميه" to "%", "بالمييه" to "%", "بالمايه" to "%", "اس" to "^", "تربيع" to "^2", "تكعيب" to "^3", "جذر" to "sqrt",
        "+" to "+", "-" to "-", "−" to "-", "–" to "-", "*" to "*", "×" to "*", "/" to "/", "÷" to "/", "%" to "%", "٪" to "%", "^" to "^", "(" to "(", ")" to ")",
    )

    /**
     * [text] as an expression [evaluate] accepts, if it is a sum and nothing else; else null.
     * [bare]: digits joined only by dashes or slashes count too, though they may be a date or a
     * phone number.
     */
    fun fromWords(text: String, bare: Boolean = false): String? {
        val plain = text.map { c ->
            when (c) { in '٠'..'٩' -> '0' + (c - '٠'); in '۰'..'۹' -> '0' + (c - '۰'); '٫' -> '.'; '٬' -> ','; '’', '‘' -> '\''; else -> c }
        }.joinToString("").lowercase()
        discount.find(plain)?.let { m -> return check("${m.groupValues[2]}*(100-${m.groupValues[1]})/100") }
        tip.find(plain)?.let { m -> return check("${m.groupValues[2]}*${m.groupValues[1]}/100") }
        var t = token.findAll(plain).map { TextNormalizer.normalize(it.value).ifEmpty { it.value } }.toList()
        val asked = t.firstOrNull() in leadIns
        t = t.dropWhile { it in leadIns }.dropLastWhile { it in endings }
        if (t.size < 2 || (!asked && !bare && Regex("\\+?[\\d/.-]+").matches(plain.trim()))) return null

        val out = StringBuilder()
        var operators = 0
        var lastWasNumber = false
        var i = 0
        while (i < t.size) {
            val phrase = phrases.firstOrNull { (w, _) -> i + w.size <= t.size && t.subList(i, i + w.size) == w }
            val op = phrase?.second ?: words[t[i]]
            if (op != null) {
                out.append(op)
                operators++
                lastWasNumber = op == "%" || op == ")" || op.startsWith("^") && op.length > 1
                i += phrase?.first?.size ?: 1
                continue
            }
            // "15% of 240", "١٥٪ من ٢٤٠": the word stands for "times".
            if ((t[i] == "of" || t[i] == "من") && out.endsWith("%")) { out.append('*'); lastWasNumber = false; i++; continue }
            if (lastWasNumber) return null
            val (number, used) = number(t, i) ?: return null
            out.append(number)
            lastWasNumber = true
            i += used
        }
        // "50%" alone answers a question about a level; it is not a sum.
        return if (operators == 0 || Regex("[\\d.]+%").matches(out)) null else check(out.toString())
    }

    private val discount = Regex("(\\d+(?:\\.\\d+)?)\\s*(?:%|percent)\\s+off\\s+(?:of\\s+)?(\\d+(?:\\.\\d+)?)\\s*\\??$")
    private val tip = Regex("(\\d+(?:\\.\\d+)?)\\s*(?:%|percent)\\s+tip\\s+(?:on|for)\\s+(\\d+(?:\\.\\d+)?)\\s*\\??$")

    /** Digits ("1,250.5") or number words ("twenty five", "three point five") starting at [i]. */
    private fun number(t: List<String>, i: Int): Pair<String, Int>? {
        if (t[i][0].isDigit() || t[i][0] == '.') {
            if (',' in t[i] && !Regex("\\d{1,3}(?:,\\d{3})+(?:\\.\\d+)?").matches(t[i])) return null
            return t[i].replace(",", "") to 1
        }
        if (t[i] in setOf("a", "an", "couple", "few", "and", "و")) return null
        val (value, used) = Numbers.parse(t, i) ?: return null
        val whole = value.toLong().toString()
        if (t.getOrNull(i + used) != "point" && t.getOrNull(i + used) != "فاصله") return whole to used
        val decimals = t.drop(i + used + 1).takeWhile { w -> Numbers.token(w).let { it != null && it < 10 } }
        if (decimals.isEmpty()) return null
        return "$whole.${decimals.joinToString("") { Numbers.token(it)!!.toInt().toString() }}" to used + 1 + decimals.size
    }

    private fun check(expression: String): String? = try {
        evaluate(expression)
        expression
    } catch (_: Error) { null } catch (_: ArithmeticException) { null }

    fun format(v: BigDecimal): String {
        val r = v.round(MathContext(15, RoundingMode.HALF_EVEN)).stripTrailingZeros()
        return if (r.scale() < 0) r.setScale(0).toPlainString() else r.toPlainString()
    }

    private class Parser(val s: String) {
        var i = 0

        fun skip() { while (i < s.length && s[i].isWhitespace()) i++ }

        fun expr(): BigDecimal {
            var v = term()
            while (true) {
                skip()
                v = when (s.getOrNull(i)) {
                    '+' -> { i++; v.add(term(), mc) }
                    '-' -> { i++; v.subtract(term(), mc) }
                    else -> return v
                }
            }
        }

        fun term(): BigDecimal {
            var v = power()
            while (true) {
                skip()
                v = when (s.getOrNull(i)) {
                    '*' -> { i++; v.multiply(power(), mc) }
                    '/' -> { i++; val d = power(); if (d.signum() == 0) throw Error("division by zero"); v.divide(d, mc) }
                    else -> return v
                }
            }
        }

        fun power(): BigDecimal {
            val base = unary()
            skip()
            if (s.getOrNull(i) != '^') return base
            i++
            val exp = power() // right-associative
            return pow(base, exp)
        }

        fun unary(): BigDecimal {
            skip()
            return when (s.getOrNull(i)) {
                '-' -> { i++; unary().negate() }
                '+' -> { i++; unary() }
                else -> postfix(atom())
            }
        }

        fun postfix(v: BigDecimal): BigDecimal {
            skip()
            return if (s.getOrNull(i) == '%') { i++; postfix(v.divide(BigDecimal(100), mc)) } else v
        }

        fun atom(): BigDecimal {
            skip()
            val c = s.getOrNull(i) ?: throw Error("the expression ends too early")
            if (c == '(') {
                i++
                val v = expr()
                skip()
                if (s.getOrNull(i) != ')') throw Error("missing ')'")
                i++
                return v
            }
            if (c.isDigit() || c == '.') {
                val start = i
                while (i < s.length && (s[i].isDigit() || s[i] == '.')) i++
                return s.substring(start, i).toBigDecimalOrNull() ?: throw Error("bad number '${s.substring(start, i)}'")
            }
            if (c.isLetter()) {
                val start = i
                while (i < s.length && s[i].isLetter()) i++
                val name = s.substring(start, i)
                val arg = atom()
                return when (name) {
                    "sqrt" -> { if (arg.signum() < 0) throw Error("square root of a negative number"); arg.sqrt(mc) }
                    "abs" -> arg.abs()
                    else -> throw Error("unknown function '$name'")
                }
            }
            throw Error("unexpected '$c' at position ${i + 1}")
        }

        fun pow(base: BigDecimal, exp: BigDecimal): BigDecimal {
            val whole = exp.stripTrailingZeros().let { if (it.scale() <= 0) it.toBigInteger() else null }
            if (whole != null && whole.abs() <= java.math.BigInteger.valueOf(999)) {
                val n = whole.toInt()
                if (n >= 0) return base.pow(n, mc)
                if (base.signum() == 0) throw Error("division by zero")
                return BigDecimal.ONE.divide(base.pow(-n, mc), mc)
            }
            val d = Math.pow(base.toDouble(), exp.toDouble())
            if (d.isNaN() || d.isInfinite()) throw Error("the power is out of range")
            return BigDecimal(d, mc)
        }
    }
}
