package com.aura.core.assistant.nlu

/**
 * Arabic commands reach Luma in several forms of the same verb: "افتح" to a man, "افتحي" to a woman,
 * "ممكن تفتح" or "تفتحي" when asked politely, "افتحلي" for "open for me". The rules know one form;
 * this turns the first word of a command into it. Works on normalised text.
 */
internal object ArabicVerbs {
    /** Imperative to the stem that follows the "ت" of the present tense. */
    private val verbs = mapOf(
        "افتح" to "فتح", "شغل" to "شغل", "اتصل" to "تصل", "ارسل" to "رسل", "ابعث" to "بعث", "ابعت" to "بعت", "اكتب" to "كتب", "اقرا" to "قرا",
        "قول" to "قول", "وقف" to "وقف", "كمل" to "كمل", "ارفع" to "رفع", "اخفض" to "خفض", "نزل" to "نزل", "اضف" to "ضيف", "سجل" to "سجل",
        "رد" to "رد", "اخبر" to "خبر", "بلغ" to "بلغ", "امسح" to "مسح", "الغي" to "لغي", "احذف" to "حذف", "حط" to "حط", "خلي" to "خلي",
        "اضبط" to "ضبط", "اطفي" to "طفي", "فعل" to "فعل", "عطل" to "عطل", "لخص" to "لخص", "اعرض" to "عرض", "ابحث" to "بحث", "دور" to "دور",
        "صور" to "صور", "غير" to "غير", "اقفل" to "قفل", "اغلق" to "غلق", "سكر" to "سكر", "خذ" to "اخذ", "زيد" to "زيد", "وطي" to "وطي",
        "علي" to "علي", "شارك" to "شارك", "انسخ" to "نسخ", "كلم" to "كلم", "سوي" to "سوي", "اعمل" to "عمل", "احفظ" to "حفظ", "شوف" to "شوف",
        "احسب" to "حسب", "دون" to "دون", "انشي" to "نشي", "رتب" to "رتب", "نظف" to "نظف", "جيب" to "جيب",
    )

    /** Every form to the imperative and, for "افتحلي", whether "لي" is dropped with it. */
    private val forms: Map<String, String> = buildMap {
        for ((imperative, stem) in verbs) {
            for (form in listOf(imperative, "ت$stem")) {
                val feminine = if (form.endsWith("ي")) form else form + "ي"
                for (f in setOf(form, feminine)) {
                    put(f, imperative)
                    put(f + "لي", imperative)
                }
            }
        }
        for (f in listOf("ذكرني", "ذكريني", "تذكرني", "تذكريني", "فكرني", "فكريني", "تفكرني", "تفكريني")) put(f, "ذكرني")
        for (f in listOf("تعطيني", "اعطيني", "عطيني", "عطني")) put(f, "اعطني")
        for (f in listOf("توريني", "ورني", "ورجيني", "فرجيني")) put(f, "وريني")
        // Words of their own: "دوري الابطال" is a league, "علي" a name and "on".
        for (f in listOf("دوري", "علي", "كلمي")) remove(f)
    }

    fun imperative(s: String): String {
        val word = s.substringBefore(' ')
        val verb = forms[word] ?: return s
        return if (verb == word) s else verb + s.substring(word.length)
    }
}
