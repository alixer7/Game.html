package com.aura.core.assistant.reply

import com.aura.core.assistant.device.NetworkKind
import com.aura.core.assistant.device.PhoneType
import com.aura.core.assistant.agent.Repeat
import com.aura.core.assistant.device.ThermalLevel
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.SystemPanel
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.text.Lang
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.PerformanceProfile
import java.time.DayOfWeek
import java.time.format.TextStyle
import java.util.Locale

/** Localised display names for things Luma talks about. */
object Names {
    private fun pick(lang: Lang, en: String, ar: String) = if (lang == Lang.Ar) ar else en

    fun destination(d: AuraDestination, lang: Lang): String = when (d) {
        AuraDestination.Home -> pick(lang, "Home", "الرئيسية")
        AuraDestination.Library -> pick(lang, "the App Library", "مكتبة التطبيقات")
        AuraDestination.Files -> pick(lang, "Files", "الملفات")
        AuraDestination.Comms -> pick(lang, "Phone & Messages", "الهاتف والرسائل")
        AuraDestination.Settings -> pick(lang, "Settings", "الإعدادات")
        AuraDestination.TaskManager -> pick(lang, "Task Manager", "مدير المهام")
        AuraDestination.DesignStudio -> pick(lang, "Design Studio", "استوديو التصميم")
        AuraDestination.Widgets -> pick(lang, "Widgets", "الأدوات")
        AuraDestination.Wallpaper -> pick(lang, "Wallpaper Studio", "استوديو الخلفيات")
        AuraDestination.QuickTools -> pick(lang, "Quick Tools", "الأدوات السريعة")
        AuraDestination.Luma -> pick(lang, "Luma settings", "إعدادات لوما")
        AuraDestination.Search -> pick(lang, "Search", "البحث")
        AuraDestination.Notifications -> pick(lang, "Notifications", "الإشعارات")
        AuraDestination.Permissions -> pick(lang, "Permissions", "الأذونات")
        AuraDestination.EdgePanelSettings -> pick(lang, "Edge Panel settings", "إعدادات اللوحة الجانبية")
        AuraDestination.ThemeLibrary -> pick(lang, "the Theme Library", "مكتبة الثيمات")
        AuraDestination.Performance -> pick(lang, "Performance", "الأداء")
        AuraDestination.Startup -> pick(lang, "Startup apps", "تطبيقات بدء التشغيل")
        AuraDestination.Dialer -> pick(lang, "the dialer", "لوحة الاتصال")
        AuraDestination.Contacts -> pick(lang, "Contacts", "جهات الاتصال")
        AuraDestination.Messages -> pick(lang, "Messages", "الرسائل")
        AuraDestination.AppManager -> pick(lang, "App Manager", "مدير التطبيقات")
        AuraDestination.About -> pick(lang, "About Aura", "حول أورا")
        AuraDestination.Weather -> pick(lang, "Weather", "الطقس")
        AuraDestination.Calendar -> pick(lang, "Calendar", "التقويم")
    }

    fun panel(p: SystemPanel, lang: Lang): String = when (p) {
        SystemPanel.Settings -> pick(lang, "system settings", "إعدادات النظام")
        SystemPanel.Wifi -> pick(lang, "Wi-Fi settings", "إعدادات الواي فاي")
        SystemPanel.Bluetooth -> pick(lang, "Bluetooth settings", "إعدادات البلوتوث")
        SystemPanel.Internet -> pick(lang, "the Internet panel", "لوحة الإنترنت")
        SystemPanel.MobileData -> pick(lang, "mobile data settings", "إعدادات بيانات الجوال")
        SystemPanel.Display -> pick(lang, "display settings", "إعدادات الشاشة")
        SystemPanel.Sound -> pick(lang, "sound settings", "إعدادات الصوت")
        SystemPanel.Battery -> pick(lang, "battery settings", "إعدادات البطارية")
        SystemPanel.Storage -> pick(lang, "storage settings", "إعدادات التخزين")
        SystemPanel.Apps -> pick(lang, "app settings", "إعدادات التطبيقات")
        SystemPanel.Notifications -> pick(lang, "notification settings", "إعدادات الإشعارات")
        SystemPanel.Location -> pick(lang, "location settings", "إعدادات الموقع")
        SystemPanel.Security -> pick(lang, "security settings", "إعدادات الأمان")
        SystemPanel.Accessibility -> pick(lang, "accessibility settings", "إعدادات إمكانية الوصول")
        SystemPanel.DateTime -> pick(lang, "date & time settings", "إعدادات التاريخ والوقت")
        SystemPanel.Language -> pick(lang, "language settings", "إعدادات اللغة")
        SystemPanel.Nfc -> pick(lang, "NFC settings", "إعدادات NFC")
        SystemPanel.Developer -> pick(lang, "developer options", "خيارات المطور")
        SystemPanel.About -> pick(lang, "About phone", "حول الهاتف")
        SystemPanel.DefaultApps -> pick(lang, "default apps", "التطبيقات الافتراضية")
    }

    fun tool(t: QuickToolId, lang: Lang): String = when (t) {
        QuickToolId.Flashlight -> pick(lang, "the flashlight", "الكشاف")
        QuickToolId.LockScreen -> pick(lang, "screen lock", "قفل الشاشة")
        QuickToolId.Screenshot -> pick(lang, "a screenshot", "لقطة شاشة")
        QuickToolId.Recents -> pick(lang, "recent apps", "التطبيقات الأخيرة")
        QuickToolId.SplitScreen -> pick(lang, "split screen", "تقسيم الشاشة")
        QuickToolId.NotificationShade -> pick(lang, "notifications", "الإشعارات")
        QuickToolId.QuickSettingsShade -> pick(lang, "quick settings", "الإعدادات السريعة")
        QuickToolId.InternetPanel -> pick(lang, "the Internet panel", "لوحة الإنترنت")
        QuickToolId.VolumePanel -> pick(lang, "the volume panel", "لوحة الصوت")
        QuickToolId.NfcPanel -> pick(lang, "the NFC panel", "لوحة NFC")
        QuickToolId.Timer -> pick(lang, "the timer", "المؤقت")
        QuickToolId.Notes -> pick(lang, "quick notes", "الملاحظات السريعة")
        QuickToolId.TaskManager -> pick(lang, "Task Manager", "مدير المهام")
        QuickToolId.Luma -> pick(lang, "Luma", "لوما")
        QuickToolId.EdgePanel -> pick(lang, "the edge panel", "اللوحة الجانبية")
        QuickToolId.DoNotDisturb -> pick(lang, "Do Not Disturb", "عدم الإزعاج")
        QuickToolId.Brightness -> pick(lang, "brightness", "السطوع")
        QuickToolId.AppInfo -> pick(lang, "app info", "معلومات التطبيق")
    }

    fun switch(s: DeviceSwitch, lang: Lang): String = when (s) {
        DeviceSwitch.Wifi -> pick(lang, "Wi-Fi", "الواي فاي")
        DeviceSwitch.Bluetooth -> pick(lang, "Bluetooth", "البلوتوث")
        DeviceSwitch.MobileData -> pick(lang, "mobile data", "بيانات الجوال")
        DeviceSwitch.AirplaneMode -> pick(lang, "airplane mode", "وضع الطيران")
        DeviceSwitch.Location -> pick(lang, "location", "الموقع")
        DeviceSwitch.AutoRotate -> pick(lang, "auto-rotate", "التدوير التلقائي")
        DeviceSwitch.BatterySaver -> pick(lang, "battery saver", "توفير الطاقة")
        DeviceSwitch.Hotspot -> pick(lang, "the hotspot", "نقطة الاتصال")
        DeviceSwitch.Nfc -> pick(lang, "NFC", "NFC")
    }

    fun profile(p: PerformanceProfile, lang: Lang): String = when (p) {
        PerformanceProfile.Economy -> pick(lang, "Economy", "التوفير")
        PerformanceProfile.Balanced -> pick(lang, "Balanced", "المتوازن")
        PerformanceProfile.Ultra -> pick(lang, "Ultra", "الفائق")
    }

    fun fileKind(k: FileKind, lang: Lang): String = when (k) {
        FileKind.Image -> pick(lang, "photos", "الصور")
        FileKind.Video -> pick(lang, "videos", "الفيديوهات")
        FileKind.Audio -> pick(lang, "audio files", "الملفات الصوتية")
        FileKind.Document -> pick(lang, "documents", "المستندات")
        FileKind.Archive -> pick(lang, "archives", "الأرشيفات")
        FileKind.Apk -> pick(lang, "APK files", "ملفات APK")
        FileKind.Download -> pick(lang, "downloads", "التنزيلات")
        FileKind.Any -> pick(lang, "files", "الملفات")
    }

    /** Describes a file selection: "screenshots from yesterday", "documents matching "tax"", … */
    fun files(query: String?, kind: FileKind, range: TimeRange?, lang: Lang): String = when {
        query.equals("screenshot", ignoreCase = true) -> pick(lang, "screenshots", "لقطات الشاشة")
        !query.isNullOrBlank() -> pick(lang, "${fileKind(kind, lang)} matching \"$query\"", "${fileKind(kind, lang)} المطابقة لـ\"$query\"")
        else -> fileKind(kind, lang)
    } + when (range) {
        null -> ""
        TimeRange.Today -> pick(lang, " from today", " من اليوم")
        TimeRange.Yesterday -> pick(lang, " from yesterday", " من أمس")
        TimeRange.ThisWeek -> pick(lang, " from this week", " من هذا الأسبوع")
        TimeRange.LastWeek -> pick(lang, " from last week", " من الأسبوع الماضي")
        TimeRange.ThisMonth -> pick(lang, " from this month", " من هذا الشهر")
        TimeRange.Recent -> pick(lang, " from the last few days", " من الأيام الأخيرة")
        TimeRange.Old -> pick(lang, " older than a month", " الأقدم من شهر")
    }

    /** One file of [kind], as in "your latest …". */
    fun oneFile(kind: FileKind, query: String?, lang: Lang): String = when {
        query.equals("screenshot", ignoreCase = true) -> pick(lang, "screenshot", "لقطة شاشة")
        kind == FileKind.Image -> pick(lang, "photo", "صورة")
        kind == FileKind.Video -> pick(lang, "video", "فيديو")
        kind == FileKind.Audio -> pick(lang, "recording", "تسجيل")
        kind == FileKind.Document -> pick(lang, "document", "مستند")
        kind == FileKind.Download -> pick(lang, "download", "ملف منزّل")
        else -> pick(lang, "file", "ملف")
    }

    private val everyday = DayOfWeek.entries.toSet()

    fun day(d: DayOfWeek, lang: Lang): String = d.getDisplayName(TextStyle.FULL, if (lang == Lang.Ar) Locale.forLanguageTag("ar") else Locale.ENGLISH)

    /** "every day", "every Monday and Wednesday", "every day from Sunday to Thursday", "every 2 hours". */
    fun repeat(r: Repeat, lang: Lang): String {
        if (r.days.isNotEmpty() && r.days != everyday) {
            // Three days or more in a row read better as a stretch, also over the end of the week.
            val first = r.days.singleOrNull { it.minus(1) !in r.days }
            if (r.days.size >= 3 && first != null) {
                val last = first.plus(r.days.size - 1L)
                return pick(lang, "every day from ${day(first, lang)} to ${day(last, lang)}", "كل يوم من ${day(first, lang)} إلى ${day(last, lang)}")
            }
            val names = r.days.sorted().map { day(it, lang) }
            return if (lang == Lang.Ar) "كل " + list(names.map { it.removePrefix("ال") }, lang) else "every " + list(names, lang)
        }
        val unit = if (r.days.isEmpty()) r.unit else Repeat.Every.Day
        val n = r.every
        val ar = when (unit) {
            Repeat.Every.Minute -> listOf("دقيقة", "دقيقتين", "دقائق")
            Repeat.Every.Hour -> listOf("ساعة", "ساعتين", "ساعات")
            Repeat.Every.Day -> listOf("يوم", "يومين", "أيام")
            Repeat.Every.Week -> listOf("أسبوع", "أسبوعين", "أسابيع")
            Repeat.Every.Month -> listOf("شهر", "شهرين", "أشهر")
            Repeat.Every.Year -> listOf("سنة", "سنتين", "سنوات")
        }
        return pick(
            lang,
            if (n == 1) "every ${unit.word}" else "every $n ${unit.word}s",
            "كل " + when (n) { 1 -> ar[0]; 2 -> ar[1]; in 3..10 -> "$n ${ar[2]}"; else -> "$n ${ar[0]}" },
        )
    }

    fun network(n: NetworkKind, lang: Lang): String = when (n) {
        NetworkKind.None -> pick(lang, "no network", "لا شبكة")
        NetworkKind.Wifi -> pick(lang, "Wi-Fi", "الواي فاي")
        NetworkKind.Cellular -> pick(lang, "mobile data", "بيانات الجوال")
        NetworkKind.Ethernet -> pick(lang, "Ethernet", "إيثرنت")
        NetworkKind.Vpn -> pick(lang, "a VPN", "شبكة VPN")
        NetworkKind.Other -> pick(lang, "a network", "شبكة")
    }

    fun thermal(t: ThermalLevel, lang: Lang): String = when (t) {
        ThermalLevel.None -> pick(lang, "normal", "طبيعية")
        ThermalLevel.Light -> pick(lang, "light", "خفيفة")
        ThermalLevel.Moderate -> pick(lang, "moderate", "متوسطة")
        ThermalLevel.Severe -> pick(lang, "severe", "شديدة")
        ThermalLevel.Critical -> pick(lang, "critical", "حرجة")
        ThermalLevel.Emergency -> pick(lang, "emergency", "طارئة")
        ThermalLevel.Shutdown -> pick(lang, "shutdown", "إيقاف")
    }

    fun phoneType(t: PhoneType, lang: Lang): String = when (t) {
        PhoneType.Mobile -> pick(lang, "mobile", "الجوال")
        PhoneType.Home -> pick(lang, "home", "المنزل")
        PhoneType.Work -> pick(lang, "work", "العمل")
        PhoneType.Other -> pick(lang, "other", "آخر")
    }

    fun onOff(on: Boolean?, lang: Lang): String = when (on) {
        true -> pick(lang, "on", "مفعّل")
        false -> pick(lang, "off", "متوقف")
        null -> pick(lang, "following the system", "يتبع النظام")
    }

    /** What a missing capability enables, for "I need permission for …" messages. */
    fun capability(c: String?, lang: Lang): String = when (c) {
        "phone.call" -> pick(lang, "phone calls", "المكالمات")
        "sms.send" -> pick(lang, "sending messages", "إرسال الرسائل")
        "contacts.read" -> pick(lang, "your contacts", "جهات الاتصال")
        "storage.read" -> pick(lang, "file access", "الوصول إلى الملفات")
        "storage.all" -> pick(lang, "full file access", "الوصول الكامل إلى الملفات")
        "shizuku" -> pick(lang, "Shizuku", "Shizuku")
        "microphone" -> pick(lang, "the microphone", "الميكروفون")
        "camera.torch" -> pick(lang, "the flashlight", "الكشاف")
        "notification.policy" -> pick(lang, "Do Not Disturb access", "صلاحية عدم الإزعاج")
        "accessibility.global_action" -> pick(lang, "Aura's accessibility service", "خدمة إمكانية الوصول في أورا")
        "settings.write" -> pick(lang, "changing system settings", "تعديل إعدادات النظام")
        "accessibility.screen" -> pick(lang, "working inside other apps", "العمل داخل التطبيقات الأخرى")
        "notifications.read" -> pick(lang, "your notifications", "إشعاراتك")
        "calendar.read" -> pick(lang, "your calendar", "تقويمك")
        "calendar.write" -> pick(lang, "adding to your calendar", "الإضافة إلى تقويمك")
        "sms.read" -> pick(lang, "your messages", "رسائلك")
        "calllog.read" -> pick(lang, "your call history", "سجل مكالماتك")
        "usage.access" -> pick(lang, "app usage", "استخدام التطبيقات")
        "location" -> pick(lang, "your location", "موقعك")
        "overlay" -> pick(lang, "showing over other apps", "الظهور فوق التطبيقات")
        else -> pick(lang, "this feature", "هذه الميزة")
    }

    /** One line of a cleanup report: [kind] is duplicates, installers, old_downloads, thumbnails or empty_folders. */
    fun cleanup(kind: String, count: Int, size: String, lang: Lang): String = when (kind) {
        "duplicates" -> pick(lang, "$count duplicate copies ($size)", "$count نسخ مكررة ($size)")
        "installers" -> pick(lang, "$count installer files ($size)", "$count ملفات تثبيت ($size)")
        "old_downloads" -> pick(lang, "$count old downloads ($size)", "$count تنزيلات قديمة ($size)")
        "thumbnails" -> pick(lang, "thumbnail caches ($size)", "ذاكرة الصور المصغّرة ($size)")
        "empty_folders" -> pick(lang, "$count empty folders", "$count مجلدات فارغة")
        else -> size
    }

    /** Joins report lines: "a, b and c" / "أ، ب و ج". */
    fun list(items: List<String>, lang: Lang): String = when (items.size) {
        0 -> ""
        1 -> items[0]
        else -> items.dropLast(1).joinToString(if (lang == Lang.Ar) "، " else ", ") + pick(lang, " and ", " و") + items.last()
    }

    /** Last digits of a number for readable, privacy-friendly option labels. */
    fun numberTail(number: String): String {
        val digits = number.filter { it.isDigit() }
        return if (digits.length <= 4) number else "•••" + digits.takeLast(4)
    }
}
