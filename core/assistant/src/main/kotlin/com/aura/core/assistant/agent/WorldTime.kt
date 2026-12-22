package com.aura.core.assistant.agent

import com.aura.core.assistant.text.TextNormalizer
import java.time.ZoneId

/** Finds the time zone of a city or country by name, in English or Arabic. */
object WorldTime {
    /** Countries, and cities the zone names don't include. Countries with several zones go by their capital or largest city. */
    private val aliases: Map<String, String> = buildMap {
        fun z(id: String, names: String) = names.split('|').forEach { put(it, id) }
        z("Asia/Riyadh", "saudi arabia|saudi|ksa|jeddah|mecca|makkah|medina|madinah|dammam|khobar|السعوديه|الرياض|جده|مكه|المدينه|المدينه المنوره|الدمام|الخبر")
        z("Asia/Dubai", "uae|united arab emirates|emirates|abu dhabi|sharjah|الامارات|دبي|ابوظبي|ابو ظبي|الشارقه")
        z("Asia/Kuwait", "الكويت"); z("Asia/Qatar", "doha|قطر|الدوحه"); z("Asia/Bahrain", "manama|البحرين|المنامه"); z("Asia/Muscat", "oman|عمان مسقط|مسقط|سلطنه عمان")
        z("Asia/Aden", "yemen|sanaa|sana'a|اليمن|صنعاء|عدن"); z("Asia/Baghdad", "iraq|العراق|بغداد|البصره|اربيل")
        z("Asia/Amman", "jordan|الاردن|عمان"); z("Asia/Beirut", "lebanon|لبنان|بيروت"); z("Asia/Damascus", "syria|aleppo|سوريا|سوريه|دمشق|حلب|الشام")
        z("Asia/Gaza", "palestine|فلسطين|غزه"); z("Asia/Jerusalem", "القدس|israel|tel aviv")
        z("Africa/Cairo", "egypt|alexandria|مصر|القاهره|الاسكندريه|اسكندريه"); z("Africa/Khartoum", "sudan|السودان|الخرطوم"); z("Africa/Tripoli", "libya|ليبيا|طرابلس")
        z("Africa/Tunis", "tunisia|تونس"); z("Africa/Algiers", "algeria|الجزاير"); z("Africa/Casablanca", "morocco|rabat|marrakesh|marrakech|المغرب|الرباط|الدار البيضاء|كازابلانكا|مراكش")
        z("Africa/Nouakchott", "mauritania|موريتانيا"); z("Africa/Mogadishu", "somalia|الصومال"); z("Africa/Johannesburg", "south africa|cape town|جنوب افريقيا"); z("Africa/Lagos", "nigeria|نيجيريا"); z("Africa/Nairobi", "kenya|كينيا"); z("Africa/Addis_Ababa", "ethiopia|اثيوبيا")
        z("Europe/London", "uk|england|britain|united kingdom|scotland|wales|manchester|birmingham|liverpool|لندن|بريطانيا|انجلترا|المملكه المتحده|مانشستر")
        z("Europe/Dublin", "ireland|ايرلندا"); z("Europe/Paris", "france|فرنسا|باريس|نيس"); z("Europe/Berlin", "germany|munich|frankfurt|hamburg|cologne|المانيا|برلين|ميونخ|فرانكفورت")
        z("Europe/Madrid", "spain|barcelona|اسبانيا|مدريد|برشلونه"); z("Europe/Rome", "italy|milan|venice|naples|florence|ايطاليا|روما|ميلان"); z("Europe/Lisbon", "portugal|porto|البرتغال|لشبونه")
        z("Europe/Amsterdam", "netherlands|holland|هولندا|امستردام"); z("Europe/Brussels", "belgium|بلجيكا|بروكسل"); z("Europe/Zurich", "switzerland|geneva|سويسرا|جنيف|زيورخ"); z("Europe/Vienna", "austria|النمسا|فيينا")
        z("Europe/Stockholm", "sweden|السويد|ستوكهولم"); z("Europe/Oslo", "norway|النرويج|اوسلو"); z("Europe/Copenhagen", "denmark|الدنمارك|كوبنهاجن"); z("Europe/Helsinki", "finland|فنلندا"); z("Europe/Athens", "greece|اليونان|اثينا")
        z("Europe/Warsaw", "poland|krakow|بولندا"); z("Europe/Prague", "czech republic|czechia|التشيك|براغ"); z("Europe/Budapest", "hungary|المجر"); z("Europe/Bucharest", "romania|رومانيا"); z("Europe/Kyiv", "ukraine|kiev|اوكرانيا|كييف")
        z("Europe/Istanbul", "turkey|turkiye|ankara|izmir|antalya|تركيا|اسطنبول|انقره|انطاليا"); z("Europe/Moscow", "russia|روسيا|موسكو"); z("Europe/Sarajevo", "bosnia|البوسنه")
        z("Asia/Tokyo", "japan|osaka|kyoto|اليابان|طوكيو|اوساكا"); z("Asia/Seoul", "korea|south korea|busan|كوريا|كوريا الجنوبيه|سيول"); z("Asia/Shanghai", "china|beijing|shenzhen|guangzhou|الصين|بكين|شنغهاي"); z("Asia/Hong_Kong", "هونج كونج|هونغ كونغ")
        z("Asia/Taipei", "taiwan|تايوان"); z("Asia/Singapore", "سنغافوره"); z("Asia/Kuala_Lumpur", "malaysia|ماليزيا|كوالالمبور|كوالا لمبور"); z("Asia/Jakarta", "indonesia|اندونيسيا|جاكرتا"); z("Asia/Makassar", "bali|بالي"); z("Asia/Bangkok", "thailand|phuket|تايلاند|تايلند|بانكوك")
        z("Asia/Manila", "philippines|الفلبين|مانيلا"); z("Asia/Ho_Chi_Minh", "vietnam|hanoi|saigon|فيتنام"); z("Asia/Kolkata", "india|delhi|new delhi|mumbai|bangalore|bengaluru|chennai|hyderabad|الهند|دلهي|نيودلهي|مومباي")
        z("Asia/Karachi", "pakistan|islamabad|lahore|باكستان|كراتشي|اسلام اباد"); z("Asia/Dhaka", "bangladesh|بنغلاديش|بنجلاديش"); z("Asia/Kathmandu", "nepal|نيبال"); z("Asia/Colombo", "sri lanka|سريلانكا"); z("Asia/Kabul", "afghanistan|افغانستان"); z("Asia/Tehran", "iran|ايران|طهران")
        z("Indian/Maldives", "maldives|المالديف"); z("Asia/Baku", "azerbaijan|اذربيجان|باكو"); z("Asia/Tbilisi", "georgia|جورجيا|تبليسي")
        z("America/New_York", "new york city|nyc|washington|washington dc|boston|miami|atlanta|philadelphia|florida|orlando|usa|us|united states|america|نيويورك|واشنطن|ميامي|بوسطن|امريكا|الولايات المتحده")
        z("America/Chicago", "houston|dallas|austin|texas|شيكاغو|هيوستن|تكساس"); z("America/Denver", "colorado|دنفر"); z("America/Phoenix", "arizona")
        z("America/Los_Angeles", "la|san francisco|seattle|san diego|las vegas|california|portland|لوس انجلوس|سان فرانسيسكو|كاليفورنيا|سياتل|لاس فيغاس"); z("Pacific/Honolulu", "hawaii|هاواي")
        z("America/Toronto", "canada|ottawa|montreal|كندا|تورنتو|تورونتو|مونتريال|اوتاوا"); z("America/Vancouver", "فانكوفر"); z("America/Edmonton", "calgary|alberta")
        z("America/Mexico_City", "mexico|المكسيك"); z("America/Sao_Paulo", "brazil|rio|rio de janeiro|البرازيل|ساو باولو|ريو"); z("America/Argentina/Buenos_Aires", "argentina|الارجنتين"); z("America/Bogota", "colombia|كولومبيا"); z("America/Santiago", "chile|تشيلي"); z("America/Lima", "peru|البيرو")
        z("Australia/Sydney", "australia|canberra|استراليا|سيدني"); z("Australia/Melbourne", "ملبورن"); z("Pacific/Auckland", "new zealand|wellington|نيوزيلندا")
        z("UTC", "utc|gmt|greenwich|جرينتش|غرينتش")
    }

    private val regions = setOf("Africa", "America", "Antarctica", "Asia", "Atlantic", "Australia", "Europe", "Indian", "Pacific")

    /** "Asia/Hong_Kong" by "hong kong". */
    private val cities: Map<String, String> by lazy {
        ZoneId.getAvailableZoneIds().filter { it.substringBefore('/') in regions && '/' in it }.sorted()
            .associateBy { TextNormalizer.normalize(it.substringAfterLast('/').replace('_', ' ')) }
    }

    fun zone(place: String): ZoneId? {
        val p = TextNormalizer.normalize(place).removePrefix("the ").trim()
        val id = aliases[p] ?: cities[p] ?: aliases["ال$p"] ?: aliases[p.removePrefix("ال")] ?: return null
        return runCatching { ZoneId.of(id) }.getOrNull()
    }
}
