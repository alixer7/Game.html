package com.aura.core.assistant.agent

import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.plan.Resolvers
import com.aura.core.assistant.text.Phonetic
import com.aura.core.assistant.text.TextNormalizer

/**
 * Decides when a request the built-in commands understood should still go to Luma's brain
 * (only asked when a brain is available). The built-in commands send texts by SMS and search in
 * Aura; "message Sara on WhatsApp" or "open YouTube and search for cats" mean doing it inside
 * that app, which takes the brain and the screen tools.
 */
object AgentRouting {
    private val viaEn = Regex("\\b(?:on|in|via|using|through|with)\\s+(?:the\\s+|my\\s+)?([\\p{L}\\p{N}][\\p{L}\\p{N} .&+'-]{1,30})")
    private val viaAr = Regex("(?:^|\\s)(?:علي|عبر|في|ب|بال|من خلال|باستخدام)\\s*([\\p{L}\\p{N}][\\p{L}\\p{N} ]{1,30})")
    private val generic = setOf(
        "phone", "sms", "text", "the phone", "speaker", "speakerphone", "aura", "luma", "my phone", "mobile", "the morning", "the evening", "tomorrow",
        "الهاتف", "الجوال", "التلفون", "رساله", "رساله نصيه", "السماعه", "اورا", "لوما", "الصباح", "المساء", "بكره", "غدا",
    )

    private val conjunction = Regex("\\s(?:and|then|و|ثم)\\s?\\S")

    /**
     * True when the request names an installed app to do something in, or chains steps inside one.
     * [native] marks intents the built-in commands complete inside the app themselves (see
     * `Planner.handlesNatively`); those never need the brain.
     */
    fun wantsAgent(text: String, intents: List<Intent>, apps: List<String>, native: (Intent) -> Boolean = { false }): Boolean {
        if (apps.isEmpty()) return false
        val inApp = intents.any { (it is Intent.Message || it is Intent.Call || it is Intent.Search || it is Intent.FindContact) && !native(it) }
        if (inApp && namesApp(text, apps)) return true
        // "open YouTube and search for cats": an app, then something to do in it.
        val open = intents.indexOfFirst { it is Intent.OpenApp }
        if (open >= 0 && intents.drop(open + 1).any { (it is Intent.Search || it is Intent.Message || it is Intent.FindFiles) && !native(it) }) return true
        // "open Maps and take me home": steps the parser could not split stay inside the app name,
        // or come out as a second "open" of something that is not an app.
        if (intents.any { it is Intent.OpenApp && conjunction.containsMatchIn(it.query) }) return true
        return open >= 0 && intents.drop(open + 1).any { it is Intent.OpenApp && !isApp(it.query, apps) }
    }

    private fun isApp(name: String, apps: List<String>): Boolean {
        val variants = Resolvers.appQueryVariants(name)
        return apps.any { a -> variants.any { v -> Phonetic.best(v, a) >= 0.86f } }
    }

    private fun namesApp(text: String, apps: List<String>): Boolean {
        val norm = TextNormalizer.normalize(text)
        val candidates = (viaEn.findAll(norm) + viaAr.findAll(norm)).map { it.groupValues[1].trim() }.toList()
        for (c in candidates) {
            // The app name is the start of what follows the preposition ("on whatsapp saying hi").
            val words = c.split(' ').filter { it.isNotEmpty() }
            for (n in minOf(3, words.size) downTo 1) {
                val name = words.take(n).joinToString(" ")
                if (name in generic || name.length < 2) continue
                if (isApp(name, apps)) return true
            }
        }
        return false
    }
}
