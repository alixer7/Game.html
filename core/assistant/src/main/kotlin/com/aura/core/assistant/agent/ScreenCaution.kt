package com.aura.core.assistant.agent

import com.aura.core.assistant.text.TextNormalizer

/**
 * What Luma asks about before doing it in another app: taps that send, pay, buy, delete, call,
 * post, install, allow or sign out, and typing that gets submitted anywhere but in a search box.
 * Asking once too often is a nuisance; not asking could cost the user money or a friend.
 */
object ScreenCaution {
    private const val WORDS =
        "send|resend|pay|payment|buy|purchase|order|reorder|checkout|check out|donate|reserve|book now|delete|remove|erase|wipe|reset|discard|clear data|clear storage|clear all|empty trash|empty bin|" +
            "call|voice call|video call|dial|transfer|withdraw|deposit|post|publish|tweet|repost|share now|confirm|submit|subscribe|unsubscribe|install|uninstall|sign out|log out|logout|deactivate|" +
            "accept|agree|allow|while using the app|only this time|grant|authorize|authorise|approve|block|leave group|exit group|close account|force stop|" +
            "ارسال|ارسل|ادفع|دفع|الدفع|سداد|شراء|اشتر|اشتري|اطلب|طلب|تبرع|احجز|حذف|احذف|ازاله|مسح|امسح|تجاهل|اتصال|اتصل|مكالمه|تحويل|سحب|ايداع|نشر|انشر|تاكيد|اكد|تثبيت|الغاء التثبيت|" +
            "اشتراك|اشترك|تسجيل الخروج|قبول|اوافق|سماح|السماح|اسمح|حظر|مغادره المجموعه|الخروج من المجموعه|فرض الايقاف|فرض ايقاف"
    private val ACTION = Regex("(?:^|(?<=\\s))(?:$WORDS)(?=\\s|$)")
    private val YES = Regex("(?:ok|okay|yes|continue|next|proceed|done|got it|موافق|نعم|متابعه|استمرار|التالي|تم|حسنا)")
    private val SEARCH = Regex("search|find|url|address|query|بحث|ابحث|عنوان الموقع")

    /** [view]: the screen [e] is on. */
    fun tap(e: ScreenElement, view: ScreenView?): Boolean {
        val all = view?.elements.orEmpty()
        // A button without a name beside a written text may well be Send.
        if (e.label.isBlank()) return !e.editable && !e.scrollable && all.any { it.typed != null }
        if (e.label.split('·').any(::asks)) return true
        // "OK" means whatever the question above it is about.
        return YES.matches(TextNormalizer.normalize(e.label)) && all.any { other ->
            other.number != e.number && !other.editable && ACTION.containsMatchIn(TextNormalizer.normalize(other.label)) && (all.size <= DIALOG || other.label.trimEnd().lastOrNull() in QUESTION)
        }
    }

    /** "Send", "Send money" and "Slide to pay" do; a chat that ends in "can you call me later?" doesn't. */
    private fun asks(part: String): Boolean {
        val words = TextNormalizer.normalize(part)
        val hit = ACTION.find(words) ?: return false
        return hit.range.first == 0 || words.count { it == ' ' } < 3
    }

    /** Pressing the keyboard's action key in [field]. Submitting a search is harmless; anything else may be sent. */
    fun submit(field: ScreenElement): Boolean = !isSearch(field)

    fun isSearch(field: ScreenElement): Boolean = listOfNotNull(field.hint, field.label, field.viewId?.substringAfterLast('/')).any { SEARCH.containsMatchIn(TextNormalizer.normalize(it.replace('_', ' '))) }

    private const val DIALOG = 8
    private val QUESTION = setOf('?', '؟')
}
