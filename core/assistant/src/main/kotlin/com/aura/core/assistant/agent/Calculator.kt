package com.aura.core.assistant.agent

import java.math.BigDecimal
import java.math.MathContext
import java.math.RoundingMode

/**
 * Exact arithmetic for Luma's `calculate` tool, so sums are worked out rather than guessed by a
 * model: + - × ÷ % ^, parentheses, unary minus, sqrt and abs, Arabic-Indic digits.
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
