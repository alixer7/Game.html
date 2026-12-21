package com.aura.core.assistant.reply

import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.SpeakingStyle

/** Emotional colouring of a reply; the character layer maps it to an animation. */
enum class Emotion { Neutral, Happy, Excited, Concerned, Warning, Sad, Curious, Proud, Sheepish, Thinking, Confused }

/** A localisable message: a key plus named arguments. */
data class Phrase(val key: String, val args: Map<String, String> = emptyMap()) {
    constructor(key: String, vararg args: Pair<String, Any?>) : this(key, args.associate { it.first to (it.second?.toString() ?: "") })
}

/**
 * English/Arabic phrase bank for everything Luma says. Variants per key give each speaking style its
 * own voice (index 0 = calm/neutral, 1 = cheerful, 2 = playful); concise style uses ".short" keys.
 */
object Phrases {
    private val en = HashMap<String, List<String>>()
    private val ar = HashMap<String, List<String>>()

    private fun p(key: String, enV: List<String>, arV: List<String>) {
        en[key] = enV
        ar[key] = arV
    }

    init {
        p("greeting", listOf("Hello. How can I help?", "Hi there! What can I do for you?", "Hey hey! Luma at your service ✨"), listOf("مرحبًا. كيف أساعدك؟", "أهلًا! ماذا يمكنني أن أفعل لك؟", "هلا! لوما في الخدمة ✨"))
        p("greeting.short", listOf("Hi! What do you need?"), listOf("أهلًا! ماذا تحتاج؟"))
        p("thanks.reply", listOf("You're welcome.", "Anytime!", "Happy to help — that's my favourite thing!"), listOf("على الرحب والسعة.", "في أي وقت!", "يسعدني ذلك — هذا أحب شيء عندي!"))
        p("goodbye", listOf("Goodbye. I'll be here if you need me.", "See you soon!", "Bye for now! I'll keep an eye on things."), listOf("مع السلامة. أنا هنا إن احتجتني.", "أراك قريبًا!", "إلى اللقاء! سأراقب الأمور."))
        p("who_am_i", listOf("I'm Luma, Aura's assistant. I can open apps, find files and contacts, set timers, watch over your phone and help you customise Aura.", "I'm Luma! I live in Aura and help you run your phone — apps, files, calls, messages, timers, and keeping things healthy."), listOf("أنا لوما، مساعدة أورا. أفتح التطبيقات، وأبحث عن الملفات وجهات الاتصال، وأضبط المؤقتات، وأراقب حالة هاتفك وأساعدك في تخصيص أورا.", "أنا لوما! أعيش في أورا وأساعدك في إدارة هاتفك — التطبيقات والملفات والمكالمات والرسائل والمؤقتات والحفاظ على صحة الجهاز."))
        p("help", listOf("Try: \"open camera\", \"call Mom\", \"text Sara I'm on my way\", \"set a timer for 10 minutes\", \"how's my battery?\", \"show photos from yesterday\", \"switch to the Obsidian theme\" or \"open task manager\"."), listOf("جرّب: \"افتح الكاميرا\"، \"اتصل بأمي\"، \"أرسل رسالة إلى سارة أني في الطريق\"، \"اضبط مؤقت 10 دقائق\"، \"كم البطارية؟\"، \"اعرض صور الأمس\"، \"غيّر الثيم إلى أوبسيديان\" أو \"افتح مدير المهام\"."))
        p("time_now", listOf("It's {time}."), listOf("الساعة الآن {time}."))
        p("date_today", listOf("Today is {date}."), listOf("اليوم {date}."))

        p("opening", listOf("Opening {name}.", "Opening {name}!", "Here comes {name}!"), listOf("جارٍ فتح {name}.", "أفتح {name}!", "ها هو {name}!"))
        p("navigating", listOf("Here's {name}.", "Here you go — {name}!"), listOf("تفضل، {name}.", "تفضل — {name}!"))
        p("app_not_found", listOf("I couldn't find an app called \"{query}\"."), listOf("لم أجد تطبيقًا باسم \"{query}\"."))
        p("did_you_mean", listOf("Did you mean {options}?"), listOf("هل تقصد {options}؟"))
        p("which_app", listOf("Which app do you mean: {options}?"), listOf("أي تطبيق تقصد: {options}؟"))

        p("contact_not_found", listOf("I couldn't find \"{query}\" in your contacts."), listOf("لم أجد \"{query}\" في جهات الاتصال."))
        p("contacts_permission", listOf("I need access to your contacts for that. You can allow it in Permissions."), listOf("أحتاج إذن الوصول إلى جهات الاتصال لذلك. يمكنك منحه من صفحة الأذونات."))
        p("which_contact", listOf("Which one: {options}?"), listOf("أيّهم: {options}؟"))
        p("which_number", listOf("{name} has several numbers: {options}. Which one?"), listOf("لدى {name} عدة أرقام: {options}. أيّها؟"))
        p("message_body_question", listOf("What should the message to {name} say?"), listOf("ماذا تريد أن تقول الرسالة إلى {name}؟"))
        p("confirm_message", listOf("Send \"{body}\" to {name}?"), listOf("هل أرسل \"{body}\" إلى {name}؟"))
        p("confirm_call", listOf("Call {name} ({number})?"), listOf("هل أتصل بـ{name} ({number})؟"))
        p("call_placed", listOf("Calling {name}.", "Calling {name} now!"), listOf("جارٍ الاتصال بـ{name}.", "أتصل بـ{name} الآن!"))
        p("message_sent", listOf("Message sent to {name}.", "Done — your message is on its way to {name}!"), listOf("تم إرسال الرسالة إلى {name}.", "تم — رسالتك في طريقها إلى {name}!"))
        p("contact_shown", listOf("Here's {name}."), listOf("تفضل، {name}."))

        p("timer_set", listOf("Timer set for {duration}.", "Timer started: {duration}!"), listOf("تم ضبط المؤقت لمدة {duration}.", "بدأ المؤقت: {duration}!"))
        p("alarm_set", listOf("Alarm set for {time}.", "Alarm set for {time}. Sleep well!"), listOf("تم ضبط المنبه على {time}.", "ضبطت المنبه على {time}. نومًا هنيئًا!"))
        p("theme_applied", listOf("Switched to {name}. Say \"undo\" to go back.", "Ta-da! {name} is on. Say \"undo\" if you miss the old look."), listOf("تم التبديل إلى {name}. قل \"تراجع\" للعودة.", "تفضل! {name} مفعّل الآن. قل \"تراجع\" إن أردت الشكل السابق."))
        p("theme_not_found", listOf("I don't know a theme called \"{query}\". Themes: {options}."), listOf("لا أعرف ثيمًا باسم \"{query}\". الثيمات: {options}."))
        p("dark_mode", listOf("Dark mode is now {state}."), listOf("الوضع الداكن الآن {state}."))
        p("performance_set", listOf("Performance profile set to {profile}."), listOf("تم ضبط نمط الأداء على {profile}."))

        p("files_found", listOf("I found {count} {what}.", "Found {count} {what}!"), listOf("وجدت {count} من {what}.", "وجدت {count} من {what}!"))
        p("files_none", listOf("I couldn't find any {what} matching that."), listOf("لم أجد أي {what} مطابقة."))
        p("confirm_delete", listOf("Delete {count} {what} ({size})? They'll be moved to the trash where possible."), listOf("هل أحذف {count} من {what} ({size})؟ ستنقل إلى سلة المهملات إن أمكن."))
        p("deleted", listOf("Deleted {count} {what} and freed {size}."), listOf("تم حذف {count} من {what} وتحرير {size}."))
        p("cleanup_report", listOf("I can free about {size}: {details}. You can review them in Files › Storage."), listOf("يمكنني تحرير حوالي {size}: {details}. يمكنك مراجعتها في الملفات › التخزين."))
        p("trashed", listOf("Moved {count} {what} ({size}) to Aura's trash. You can restore them from Files › Trash."), listOf("نقلت {count} من {what} ({size}) إلى سلة أورا. يمكنك استعادتها من الملفات › سلة المحذوفات."))
        p("deleted_partly", listOf("I deleted {done} of {count} {what}; the rest couldn't be removed."), listOf("حذفت {done} من أصل {count} من {what}، وتعذّر حذف الباقي."))
        p("delete_failed", listOf("I couldn't delete those files."), listOf("تعذّر حذف هذه الملفات."))
        p("cleanup_clean", listOf("Your storage looks tidy — nothing big to clean."), listOf("مساحة التخزين مرتبة — لا يوجد شيء كبير للتنظيف."))

        p("end_task_done", listOf("Closed {name} and released its background processes."), listOf("أغلقت {name} وأوقفت عملياته في الخلفية."))
        p("confirm_force_stop", listOf("Force stop {name}? Unsaved work in it may be lost."), listOf("هل أوقف {name} إجباريًا؟ قد تُفقد البيانات غير المحفوظة فيه."))
        p("force_stopped", listOf("{name} was force-stopped."), listOf("تم إيقاف {name} إجباريًا."))
        p("force_stop_unavailable", listOf("Android only lets me force-stop apps with Shizuku or root. I've opened {name}'s app info so you can tap Force stop."), listOf("لا يسمح أندرويد بالإيقاف الإجباري إلا عبر Shizuku أو الروت. فتحت معلومات {name} لتضغط على إيقاف إجباري."))

        p("app_unavailable", listOf("I couldn't open {name}."), listOf("تعذّر فتح {name}."))
        p(
            "app_launch_blocked",
            listOf("Android didn't let me open {name} from here. Tap the notification to open it; with Aura's accessibility service on, I can open apps directly."),
            listOf("لم يسمح لي أندرويد بفتح {name} من هنا. اضغط على الإشعار لفتحه؛ وعند تفعيل خدمة إمكانية الوصول في أورا أستطيع فتح التطبيقات مباشرة."),
        )
        p("panel_unavailable", listOf("Your phone doesn't offer a shortcut to that settings screen."), listOf("لا يوفّر هاتفك اختصارًا لشاشة الإعدادات هذه."))
        p("tool_already", listOf("{name} is already {state}."), listOf("{name} {state} بالفعل."))
        p("tool_finish_there", listOf("I've opened the controls for {name} — finish there.", "Android wants you to do this one: the controls for {name} are open."), listOf("فتحت عناصر التحكم في {name} — أكمل من هناك.", "يريدك أندرويد أن تفعل هذا بنفسك: عناصر التحكم في {name} مفتوحة."))
        p("call_failed", listOf("I couldn't start the call to {name}."), listOf("تعذّر بدء الاتصال بـ{name}."))
        p("message_failed", listOf("I couldn't send the message to {name}."), listOf("تعذّر إرسال الرسالة إلى {name}."))
        p("no_clock_app", listOf("There's no clock app here that can do that."), listOf("لا يوجد تطبيق ساعة هنا يمكنه ذلك."))
        p("end_task_recents", listOf("Android doesn't let me close {name} directly, so I've opened Recents — swipe it away there."), listOf("لا يسمح أندرويد بإغلاق {name} مباشرة، لذا فتحت التطبيقات الأخيرة — اسحبه من هناك."))
        p("end_task_needs", listOf("To close apps for you I need Shizuku, or Aura's accessibility service so I can open Recents."), listOf("لإغلاق التطبيقات نيابةً عنك أحتاج Shizuku، أو خدمة إمكانية الوصول في أورا لأفتح التطبيقات الأخيرة."))
        p("end_task_protected", listOf("{name} is protected, so I left it running."), listOf("{name} محمي، لذلك تركته يعمل."))
        p("end_task_confirm", listOf("{name} is a system or default app. If you're sure, close it from the Task Manager."), listOf("{name} تطبيق نظام أو تطبيق افتراضي. إن كنت متأكدًا، أغلقه من مدير المهام."))
        p("tool_on", listOf("Turning on {name}.", "Turning on {name}!"), listOf("جارٍ تشغيل {name}.", "أشغّل {name}!"))
        p("tool_off", listOf("Turning off {name}.", "Turning off {name}!"), listOf("جارٍ إيقاف {name}.", "أوقف {name}!"))
        p("tool_run", listOf("Opening {name}.", "Here's {name}!"), listOf("جارٍ فتح {name}.", "تفضل، {name}!"))
        p("searching", listOf("Searching for \"{query}\".", "Let's find \"{query}\"!"), listOf("أبحث عن \"{query}\".", "لنبحث عن \"{query}\"!"))
        p("cleanup_scanning", listOf("Looking for things to clean up…", "Let me sweep through your storage…"), listOf("أبحث عن أشياء يمكن تنظيفها…", "دعني أتفقد مساحة التخزين…"))
        p("message_recipient_question", listOf("Who should I send it to?"), listOf("لمن أرسلها؟"))
        p("contact_no_number", listOf("{name} doesn't have a phone number saved."), listOf("لا يوجد رقم هاتف محفوظ لـ{name}."))
        p("delete_too_broad", listOf("Tell me which files to delete — for example \"delete screenshots from yesterday\"."), listOf("أخبرني أي الملفات أحذف — مثلًا \"احذف لقطات الشاشة من الأمس\"."))
        p("delete_too_many", listOf("That matches {count} files. I can delete up to {max} at a time — please narrow it down."), listOf("هذا يطابق {count} ملفًا. أستطيع حذف {max} كحد أقصى في المرة — يرجى التضييق."))
        p("tap_to_approve", listOf("For your safety, please tap Approve on the card."), listOf("للأمان، يرجى الضغط على موافقة في البطاقة."))
        p("approval_expired", listOf("The request expired, so I didn't do it."), listOf("انتهت صلاحية الطلب، لذلك لم أنفذه."))
        p("undo_nothing", listOf("There's nothing to undo."), listOf("لا يوجد شيء للتراجع عنه."))
        p("status_unavailable", listOf("This device doesn't report {feature}."), listOf("هذا الجهاز لا يوفر {feature}."))
        p("working_on_it", listOf("On it.", "On it!", "Leave it to me!"), listOf("حاضر.", "حاضر!", "اتركها لي!"))
        p("task_summary_partial", listOf("I finished {done} of {total} steps."), listOf("أنهيت {done} من {total} خطوات."))
        p("permission_needed", listOf("I need permission for {feature} first. I'll show you where to allow it."), listOf("أحتاج إذنًا لـ{feature} أولًا. سأريك أين تمنحه."))
        p("capability_unavailable", listOf("{feature} isn't available on this device."), listOf("ميزة {feature} غير متوفرة على هذا الجهاز."))
        p("cancelled", listOf("Okay, cancelled.", "No problem — cancelled."), listOf("حسنًا، تم الإلغاء.", "لا مشكلة — ألغيت ذلك."))
        p("denied", listOf("Okay, I won't do that."), listOf("حسنًا، لن أفعل ذلك."))
        p("done", listOf("Done.", "All done!", "Done and dusted!"), listOf("تم.", "انتهيت!", "تم بنجاح!"))
        p("failed", listOf("That didn't work: {reason}.", "Hmm, that didn't work: {reason}."), listOf("لم ينجح ذلك: {reason}.", "همم، لم ينجح ذلك: {reason}."))
        p("not_understood", listOf("I'm not sure how to do that yet. Say \"help\" to see what I can do.", "Hmm, I didn't catch that. Say \"help\" to see what I can do."), listOf("لست متأكدة كيف أفعل ذلك بعد. قل \"مساعدة\" لترى ما أستطيعه.", "همم، لم أفهم ذلك. قل \"مساعدة\" لترى ما أستطيعه."))
        p("external_ai_hint", listOf("For that I need a brain: add an on-device model in Settings, Luma (it stays on your phone), or turn on Claude there."), listOf("لهذا أحتاج إلى عقل: أضف نموذجًا على الجهاز من الإعدادات، لوما (يبقى على هاتفك)، أو فعّل Claude من هناك."))
        p("directions", listOf("Getting directions to {place}."), listOf("أجلب الاتجاهات إلى {place}."))
        p("searching_in", listOf("Searching {app} for “{query}”."), listOf("أبحث في {app} عن «{query}»."))
        p("search_in_unsupported", listOf("{app} doesn't take searches from other apps, so I opened it for you."), listOf("لا يقبل {app} البحث من تطبيقات أخرى، لذا فتحته لك."))
        p("confirm_message_app", listOf("Send “{body}” to {name} on {app}?"), listOf("أرسل «{body}» إلى {name} على {app}؟"))
        p("message_sent_app", listOf("Sent to {name} on {app}."), listOf("أُرسلت إلى {name} على {app}."))
        p("message_written_app", listOf("I've written it to {name} in {app}. Tap Send to send it."), listOf("كتبتها إلى {name} في {app}. اضغط إرسال لإرسالها."))
        p("message_pick_chat", listOf("I've put the message in {app}. Choose {name} there to send it."), listOf("وضعت الرسالة في {app}. اختر {name} هناك لإرسالها."))
        p("message_app_no_number", listOf("{name} has no phone number, which {app} needs to open the chat."), listOf("ليس لدى {name} رقم هاتف، و{app} يحتاجه لفتح المحادثة."))
        p("brain_not_ready", listOf("My on-device brain isn't loaded yet. Add or load a model in Settings, Luma, Brain."), listOf("عقلي على الجهاز غير محمّل بعد. أضف نموذجًا أو حمّله من الإعدادات، لوما، العقل."))
        p("agent_confirm", listOf("{summary}. Shall I?"), listOf("{summary}. هل أتابع؟"))
        p("agent_step_limit", listOf("I've taken as many steps as I'm allowed for one request and stopped here."), listOf("وصلت إلى أقصى عدد من الخطوات لطلب واحد وتوقفت هنا."))
        p("agent_stuck", listOf("I kept trying the same step without progress, so I stopped."), listOf("كنت أكرر الخطوة نفسها دون تقدّم، فتوقفت."))
        p("external_ai_error", listOf("I couldn't reach the AI service. Device commands still work offline."), listOf("تعذّر الوصول إلى خدمة الذكاء الاصطناعي. أوامر الجهاز ما زالت تعمل دون اتصال."))
        p("external_ai_refused", listOf("I can't help with that request."), listOf("لا أستطيع المساعدة في هذا الطلب."))
        p("nothing_pending", listOf("There's nothing waiting for confirmation."), listOf("لا يوجد شيء بانتظار التأكيد."))
        p("undone", listOf("Undone — back to how it was."), listOf("تم التراجع — عاد كل شيء كما كان."))

        // Device status
        p("status_battery", listOf("Battery is at {level}%{charging}.", "You're at {level}%{charging}!"), listOf("البطارية {level}%{charging}.", "البطارية عند {level}%{charging}!"))
        p("status_battery_time", listOf(" — about {time} until full", " — about {time} left"), listOf(" — حوالي {time} حتى الامتلاء", " — يتبقى حوالي {time}"))
        p("status_memory", listOf("Memory is {used}% used ({free} free)."), listOf("الذاكرة مستخدمة بنسبة {used}% (المتاح {free})."))
        p("status_storage", listOf("You have {free} free of {total}."), listOf("لديك {free} متاحة من أصل {total}."))
        p("status_temp", listOf("The battery is {temp}°C — {state}."), listOf("حرارة البطارية {temp}° — {state}."))
        p("status_temp_unknown", listOf("This device doesn't report its temperature."), listOf("هذا الجهاز لا يوفر قراءة الحرارة."))
        p("status_network", listOf("You're connected via {type}{detail}."), listOf("أنت متصل عبر {type}{detail}."))
        p("status_offline", listOf("You're offline right now."), listOf("أنت غير متصل حاليًا."))
        p("status_cpu", listOf("CPU load is about {load}% across {cores} cores."), listOf("حمل المعالج حوالي {load}% على {cores} نوى."))
        p("status_cpu_unknown", listOf("Android doesn't let apps read overall CPU load on this device; open Task Manager for what I can measure."), listOf("لا يسمح أندرويد بقراءة حمل المعالج الكلي على هذا الجهاز؛ افتح مدير المهام لرؤية ما يمكنني قياسه."))
        p("status_overview_list", listOf("{items}", "Here's how things look: {items}"), listOf("{items}", "إليك الحالة: {items}"))
        p("temp_cool", listOf("cool", "nice and cool"), listOf("باردة", "باردة ولطيفة"))
        p("temp_warm", listOf("warm"), listOf("دافئة"))
        p("temp_hot", listOf("hot"), listOf("ساخنة"))
        p("charging", listOf(" and charging"), listOf(" وتشحن"))

        // Proactive
        p("warn_battery_low", listOf("Battery is at {level}%. Want me to switch to the Economy profile?", "Heads up — battery's down to {level}%. Economy mode could help!"), listOf("البطارية {level}%. هل أحوّل إلى نمط التوفير؟", "انتبه — البطارية انخفضت إلى {level}%. نمط التوفير قد يساعد!"))
        p("warn_battery_critical", listOf("Battery is critically low ({level}%). Please plug in soon."), listOf("البطارية منخفضة جدًا ({level}%). يرجى توصيل الشاحن قريبًا."))
        p("warn_hot", listOf("Your phone is getting warm ({temp}°C). Closing heavy apps can help it cool down."), listOf("هاتفك يسخن ({temp}°). إغلاق التطبيقات الثقيلة قد يساعد على تبريده."))
        p("warn_overheat", listOf("Your phone is overheating ({temp}°C)! Let it rest and unplug the charger if it's connected."), listOf("هاتفك محموم ({temp}°)! دعه يرتاح وافصل الشاحن إن كان موصولًا."))
        p("warn_thermal", listOf("The system reports {state} thermal status; performance may be throttled."), listOf("يشير النظام إلى حالة حرارية {state}؛ قد ينخفض الأداء."))
        p("warn_memory", listOf("Memory is {used}% full. Want to see what's using it?"), listOf("الذاكرة ممتلئة بنسبة {used}%. هل تريد رؤية ما يستهلكها؟"))
        p("warn_storage", listOf("Storage is {used}% full ({free} left). Want me to look for things to clean?"), listOf("التخزين ممتلئ بنسبة {used}% (المتبقي {free}). هل أبحث عن أشياء للتنظيف؟"))
        p("info_charged", listOf("Fully charged! You can unplug now."), listOf("اكتمل الشحن! يمكنك فصل الشاحن الآن."))
        p("notify_message", listOf("New message from {title} in {app}."), listOf("رسالة جديدة من {title} في {app}."))
        p("notify_generic", listOf("{app}: {title}"), listOf("{app}: {title}"))
        p("notify_call", listOf("Incoming call from {title}."), listOf("مكالمة واردة من {title}."))
        p("notify_count", listOf("You have {count} new notifications."), listOf("لديك {count} إشعارات جديدة."))
    }

    fun has(key: String) = en.containsKey(key)

    fun render(p: Phrase, lang: Lang, style: SpeakingStyle = SpeakingStyle.Cheerful): String {
        val table = if (lang == Lang.Ar) ar else en
        val variants = (if (style == SpeakingStyle.Concise) table[p.key + ".short"] else null)
            ?: table[p.key] ?: return p.key
        val idx = when (style) {
            SpeakingStyle.Calm, SpeakingStyle.Concise -> 0
            SpeakingStyle.Cheerful -> 1
            SpeakingStyle.Playful -> 2
        }.coerceAtMost(variants.size - 1)
        var out = variants[idx]
        for ((k, v) in p.args) out = out.replace("{$k}", v)
        return out
    }

    // ---- Formatting helpers ------------------------------------------------------------------- //

    private fun arCount(n: Int, one: String, two: String, few: String, many: String) = when {
        n == 1 -> one
        n == 2 -> two
        n in 3..10 -> "$n $few"
        else -> "$n $many"
    }

    fun duration(seconds: Int, lang: Lang): String {
        val h = seconds / 3600
        val m = (seconds % 3600) / 60
        val s = seconds % 60
        val parts = ArrayList<String>()
        if (lang == Lang.Ar) {
            if (h > 0) parts += arCount(h, "ساعة", "ساعتين", "ساعات", "ساعة")
            if (m > 0) parts += arCount(m, "دقيقة", "دقيقتين", "دقائق", "دقيقة")
            if (s > 0) parts += arCount(s, "ثانية", "ثانيتين", "ثوانٍ", "ثانية")
            return parts.joinToString(" و")
        }
        if (h > 0) parts += "$h ${if (h == 1) "hour" else "hours"}"
        if (m > 0) parts += "$m ${if (m == 1) "minute" else "minutes"}"
        if (s > 0) parts += "$s ${if (s == 1) "second" else "seconds"}"
        return parts.joinToString(" ")
    }

    fun timeOfDay(hour: Int, minute: Int, lang: Lang, use24h: Boolean): String {
        if (use24h) return "%02d:%02d".format(hour, minute)
        val h12 = if (hour % 12 == 0) 12 else hour % 12
        return if (lang == Lang.Ar) "%d:%02d %s".format(h12, minute, if (hour < 12) "صباحًا" else "مساءً")
        else "%d:%02d %s".format(h12, minute, if (hour < 12) "AM" else "PM")
    }

    fun bytes(b: Long, lang: Lang): String {
        val units = if (lang == Lang.Ar) listOf("بايت", "ك.ب", "م.ب", "غ.ب", "ت.ب") else listOf("B", "KB", "MB", "GB", "TB")
        var v = b.toDouble()
        var i = 0
        while (v >= 1024 && i < units.size - 1) { v /= 1024; i++ }
        return if (i == 0) "${b} ${units[0]}" else "%.1f %s".format(v, units[i]).replace(".0 ", " ")
    }

    fun list(items: List<String>, lang: Lang): String = when (items.size) {
        0 -> ""
        1 -> items[0]
        else -> items.dropLast(1).joinToString(", ") + (if (lang == Lang.Ar) " أو " else " or ") + items.last()
    }
}
