package com.aura.core.assistant.reply

import com.aura.core.assistant.device.DeviceSnapshot
import com.aura.core.assistant.device.NetworkKind
import com.aura.core.assistant.nlu.StatusTopic
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.SpeakingStyle
import kotlin.math.roundToInt

/**
 * Builds spoken device-status answers from a [DeviceSnapshot]. Missing measurements are reported as
 * unavailable; nothing is estimated.
 */
object StatusFormatter {

    fun format(topic: StatusTopic, s: DeviceSnapshot, lang: Lang, style: SpeakingStyle, warnC: Float = 42f): Pair<Phrase, Emotion> {
        fun r(p: Phrase) = Phrases.render(p, lang, style)
        fun unavailable(en: String, ar: String) = Phrase("status_unavailable", "feature" to if (lang == Lang.Ar) ar else en) to Emotion.Sheepish

        return when (topic) {
            StatusTopic.Battery -> {
                val level = s.batteryPercent ?: return unavailable("its battery level", "مستوى البطارية")
                var suffix = if (s.charging == true) r(Phrase("charging")) else ""
                if (s.charging == true && s.chargeMinutesRemaining != null && s.chargeMinutesRemaining > 0) {
                    suffix += Phrases.render(Phrase("status_battery_time", "time" to Phrases.duration(s.chargeMinutesRemaining * 60, lang)), lang, SpeakingStyle.Calm)
                }
                val emotion = when {
                    s.charging != true && level <= 15 -> Emotion.Concerned
                    level >= 80 -> Emotion.Happy
                    else -> Emotion.Neutral
                }
                Phrase("status_battery", "level" to level, "charging" to suffix) to emotion
            }
            StatusTopic.Memory -> {
                val used = s.memUsedPercent ?: return unavailable("its memory use", "استخدام الذاكرة")
                val free = Phrases.bytes(s.memTotalBytes!! - s.memUsedBytes!!, lang)
                Phrase("status_memory", "used" to used, "free" to free) to (if (used >= 90) Emotion.Concerned else Emotion.Neutral)
            }
            StatusTopic.Storage -> {
                val free = s.storageFreeBytes ?: return unavailable("its storage", "مساحة التخزين")
                val total = s.storageTotalBytes ?: return unavailable("its storage", "مساحة التخزين")
                Phrase("status_storage", "free" to Phrases.bytes(free, lang), "total" to Phrases.bytes(total, lang)) to
                    (if ((s.storageUsedPercent ?: 0) >= 90) Emotion.Concerned else Emotion.Neutral)
            }
            StatusTopic.Temperature -> {
                val t = s.batteryTempC ?: return Phrase("status_temp_unknown") to Emotion.Sheepish
                val (key, emotion) = when {
                    t >= warnC -> "temp_hot" to Emotion.Warning
                    t >= 36f -> "temp_warm" to Emotion.Neutral
                    else -> "temp_cool" to Emotion.Happy
                }
                Phrase("status_temp", "temp" to t.roundToInt(), "state" to r(Phrase(key))) to emotion
            }
            StatusTopic.Network -> {
                val n = s.network ?: return unavailable("its network state", "حالة الشبكة")
                if (n == NetworkKind.None) Phrase("status_offline") to Emotion.Concerned
                else Phrase("status_network", "type" to Names.network(n, lang), "detail" to (s.networkDetail?.let { " ($it)" } ?: "")) to Emotion.Neutral
            }
            StatusTopic.Cpu -> {
                val load = s.cpuLoadPercent ?: return Phrase("status_cpu_unknown") to Emotion.Sheepish
                Phrase("status_cpu", "load" to load, "cores" to (s.cpuCores ?: "?")) to (if (load >= 85) Emotion.Concerned else Emotion.Neutral)
            }
            StatusTopic.Overview -> {
                val parts = ArrayList<String>()
                val emotions = ArrayList<Emotion>()
                for (t in listOf(StatusTopic.Battery, StatusTopic.Storage, StatusTopic.Memory, StatusTopic.Temperature)) {
                    val (p, e) = format(t, s, lang, style, warnC)
                    if (p.key == "status_unavailable" || p.key == "status_temp_unknown") continue
                    parts += Phrases.render(p, lang, SpeakingStyle.Calm)
                    emotions += e
                }
                if (parts.isEmpty()) return unavailable("its status", "حالته")
                val emotion = emotions.firstOrNull { it == Emotion.Warning } ?: emotions.firstOrNull { it == Emotion.Concerned } ?: Emotion.Happy
                Phrase("status_overview_list", "items" to parts.joinToString(" ")) to emotion
            }
        }
    }
}
