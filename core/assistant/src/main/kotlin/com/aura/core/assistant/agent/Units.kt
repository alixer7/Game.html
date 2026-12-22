package com.aura.core.assistant.agent

import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.Numbers
import com.aura.core.assistant.text.TextNormalizer
import kotlin.math.abs

/** Converts between everyday units: "5 miles in km", "كم كيلو في 10 ميل", "convert 98 f to celsius". */
object Units {
    private enum class Kind { Length, Weight, Volume, Speed, Area, Data, Temperature }

    /** [factor]: how many of the kind's base unit (m, kg, l, m/s, m², MB) make one. Temperatures have their own sums. */
    private class U(val kind: Kind, val factor: Double, val en: String, val ar: String, names: String) {
        val names = names.split('|')
    }

    private val units = listOf(
        U(Kind.Length, 1000.0, "km", "كم", "km|kms|kilometer|kilometers|kilometre|kilometres|كم|كيلومتر|كيلو متر|كيلو"),
        U(Kind.Length, 1.0, "m", "م", "m|meter|meters|metre|metres|متر|امتار|مترا"),
        U(Kind.Length, 0.01, "cm", "سم", "cm|cms|centimeter|centimeters|centimetre|centimetres|سم|سنتيمتر|سنتي|سانتي"),
        U(Kind.Length, 0.001, "mm", "مم", "mm|millimeter|millimeters|millimetre|millimetres|مم|مليمتر|ملي"),
        U(Kind.Length, 1609.344, "miles", "ميل", "mi|mile|miles|ميل|اميال"),
        U(Kind.Length, 0.3048, "feet", "قدم", "ft|foot|feet|قدم|اقدام"),
        U(Kind.Length, 0.0254, "inches", "بوصة", "in|inch|inches|بوصه|انش|بوصات"),
        U(Kind.Length, 0.9144, "yards", "ياردة", "yd|yard|yards|يارده|ياردات"),
        U(Kind.Weight, 1.0, "kg", "كجم", "kg|kgs|kilo|kilos|kilogram|kilograms|كجم|كغ|كيلوجرام|كيلوغرام|كيلو جرام|كيلو"),
        U(Kind.Weight, 0.001, "g", "جم", "g|gram|grams|gr|جم|غ|جرام|غرام|جرامات"),
        U(Kind.Weight, 0.45359237, "lb", "رطل", "lb|lbs|pound|pounds|رطل|باوند|ارطال"),
        U(Kind.Weight, 0.028349523125, "oz", "أونصة", "oz|ounce|ounces|اونصه|اوقيه|اونصات"),
        U(Kind.Weight, 1000.0, "tonnes", "طن", "tonne|tonnes|ton|tons|طن|اطنان"),
        U(Kind.Weight, 6.35029318, "stone", "ستون", "stone|stones"),
        U(Kind.Volume, 1.0, "liters", "لتر", "l|liter|liters|litre|litres|لتر|لترات"),
        U(Kind.Volume, 0.001, "ml", "مل", "ml|milliliter|milliliters|millilitre|millilitres|مل|مليلتر"),
        U(Kind.Volume, 0.2365882365, "cups", "كوب", "cup|cups|كوب|اكواب|كاسه|كاسات"),
        U(Kind.Volume, 0.01478676478125, "tablespoons", "ملعقة كبيرة", "tbsp|tablespoon|tablespoons|ملعقه كبيره|ملاعق كبيره|ملعقه طعام"),
        U(Kind.Volume, 0.00492892159375, "teaspoons", "ملعقة صغيرة", "tsp|teaspoon|teaspoons|ملعقه صغيره|ملاعق صغيره|ملعقه شاي"),
        U(Kind.Volume, 3.785411784, "gallons", "جالون", "gal|gallon|gallons|جالون|غالون"),
        U(Kind.Volume, 0.473176473, "pints", "باينت", "pint|pints"),
        U(Kind.Speed, 1 / 3.6, "km/h", "كم/س", "km/h|kmh|kph|kilometers per hour|kilometres per hour|كم/س|كيلومتر في الساعه|كيلو في الساعه"),
        U(Kind.Speed, 0.44704, "mph", "ميل/س", "mph|miles per hour|ميل في الساعه"),
        U(Kind.Area, 1.0, "m²", "م²", "m2|sqm|square meter|square meters|square metre|square metres|متر مربع"),
        U(Kind.Area, 0.09290304, "sq ft", "قدم مربع", "sq ft|sqft|square foot|square feet|قدم مربع"),
        U(Kind.Area, 4046.8564224, "acres", "فدان", "acre|acres|فدان"),
        U(Kind.Area, 10000.0, "hectares", "هكتار", "hectare|hectares|هكتار"),
        U(Kind.Data, 1.0, "MB", "ميجابايت", "mb|megabyte|megabytes|ميجا|ميجابايت|ميغابايت"),
        U(Kind.Data, 1000.0, "GB", "جيجابايت", "gb|gigabyte|gigabytes|جيجا|جيجابايت|غيغابايت|قيقا"),
        U(Kind.Data, 1_000_000.0, "TB", "تيرابايت", "tb|terabyte|terabytes|تيرا|تيرابايت"),
        U(Kind.Temperature, 0.0, "°C", "°م", "c|celsius|centigrade|degrees celsius|degrees c|ميوي|ميويه|درجه ميويه|سيلزيوس|سيلسيوس"),
        U(Kind.Temperature, 1.0, "°F", "°ف", "f|fahrenheit|degrees fahrenheit|degrees f|فهرنهايت|درجه فهرنهايت|فهرنهايتي"),
    )
    /** A word may mean several: "كيلو" is a kilometre or a kilogram, whichever fits the other unit. */
    private val byName: Map<String, List<U>> = units.flatMap { u -> u.names.map { it to u } }.groupBy({ it.first }, { it.second })
    private val unit = byName.keys.sortedByDescending { it.length }.joinToString("|") { Regex.escape(it) }
    private const val NUM = "(-?\\d+(?:\\.\\d+)?|an?|\\p{L}+(?:\\s+(?:\\p{L}+))?)"

    private val forms = listOf(
        // "convert 5 miles to km", "5 miles in km", "what's 98 f in celsius"
        Regex("^(?:(?:convert|change|what's|what is|how much is|حول|حولي|كم|كم يساوي)\\s+)?$NUM\\s*($unit)\\s+(?:to|in|into|as|equals|is how many|=|الي|ل|ب|في|يساوي كم|كم)\\s*($unit)$") to false,
        // "how many km in 5 miles", "كم كيلو في 5 ميل"
        Regex("^(?:how many|how much|كم)\\s+($unit)\\s+(?:are in|are there in|is in|is|are|in|makes?|في|فيها|ب|تساوي|يساوي)\\s*$NUM\\s*($unit)$") to true,
    )

    /** The answer, or null when [text] is no conversion. */
    fun convert(text: String, lang: Lang): String? {
        val t = TextNormalizer.normalize(text).replace("°", " ").replace(Regex("\\s+"), " ").trim()
        for ((form, asked) in forms) {
            val g = form.find(t)?.groupValues ?: continue
            val amount = number(if (asked) g[2] else g[1]) ?: continue
            val (from, to) = byName.getValue(if (asked) g[3] else g[2]).firstNotNullOfOrNull { f ->
                byName.getValue(if (asked) g[1] else g[3]).firstOrNull { it.kind == f.kind && it !== f }?.let { f to it }
            } ?: continue
            val result = if (from.kind == Kind.Temperature) (if (from.factor == 0.0) amount * 9 / 5 + 32 else (amount - 32) * 5 / 9) else amount * from.factor / to.factor
            return if (lang == Lang.Ar) "${show(amount)} ${from.ar} = ${show(result)} ${to.ar}" else "${show(amount)} ${from.en} = ${show(result)} ${to.en}"
        }
        return null
    }

    private fun number(s: String): Double? = s.toDoubleOrNull() ?: if (s == "a" || s == "an") 1.0 else s.split(' ').let { w -> Numbers.parse(w, 0)?.takeIf { it.second == w.size }?.first }

    /** Four significant digits are plenty for a kitchen or a road. */
    private fun show(v: Double): String {
        val a = abs(v)
        val digits = when { a >= 1000 -> 0; a >= 100 -> 1; a >= 1 -> 2; else -> 4 }
        return java.math.BigDecimal(v).setScale(digits, java.math.RoundingMode.HALF_UP).stripTrailingZeros().toPlainString()
    }
}
