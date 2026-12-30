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
        p("who_am_i", listOf("I'm Luma, Aura's assistant. I run your phone for you: apps, calls, messages, reminders, your calendar, notes, music, settings and files. Just tell me what you need.", "I'm Luma! I live in Aura and get things done on your phone: apps, calls, messages, reminders, your calendar, music, settings, files. Tell me what you need!"), listOf("أنا لوما، مساعدة أورا. أنجز لك مهام هاتفك: التطبيقات والمكالمات والرسائل والتذكيرات والتقويم والملاحظات والموسيقى والإعدادات والملفات. أخبرني فقط بما تحتاج.", "أنا لوما! أعيش في أورا وأنجز المهام على هاتفك: التطبيقات والمكالمات والرسائل والتذكيرات والتقويم والموسيقى والإعدادات والملفات. أخبرني بما تحتاج!"))
        p("help", listOf("Just ask, for example:\n• Open WhatsApp and text Sara I'm on my way\n• Remind me to call the bank tomorrow at 10\n• What's on my calendar this week?\n• Read my notifications\n• Play Fairuz on Spotify\n• Turn the volume down, or put the phone on vibrate\n• Note that the door code is 4471\n• What's 15% of 240?\n• Brief me"), listOf("اطلب ما تريد، مثلًا:\n• افتح واتساب وأرسل لسارة أني في الطريق\n• ذكرني أتصل بالبنك بكرة الساعة 10\n• ماذا عندي هذا الأسبوع؟\n• اقرأ إشعاراتي\n• شغّل فيروز على سبوتيفاي\n• اخفض الصوت، أو ضع الهاتف على الاهتزاز\n• سجّل ملاحظة: رمز الباب 4471\n• كم 15% من 240؟\n• لخّص يومي"))
        p("time_now", listOf("It's {time}."), listOf("الساعة الآن {time}."))
        p("date_today", listOf("Today is {date}."), listOf("اليوم {date}."))

        p("opening", listOf("Opening {name}.", "Opening {name}!", "Here comes {name}!"), listOf("جارٍ فتح {name}.", "أفتح {name}!", "ها هو {name}!"))
        p("navigating", listOf("Here's {name}.", "Here you go — {name}!"), listOf("تفضل، {name}.", "تفضل — {name}!"))
        p("app_not_found", listOf("I couldn't find an app called \"{query}\"."), listOf("لم أجد تطبيقًا باسم \"{query}\"."))
        p("open_only", listOf("I can open {app}, but the rest is up to you there: doing it myself takes an on-device model, from Settings, Luma."), listOf("أستطيع فتح {app}، أما الباقي فعليك هناك: لأفعله بنفسي أحتاج إلى نموذج على الجهاز من الإعدادات، لوما."))
        p("did_you_mean", listOf("Did you mean {options}?"), listOf("هل تقصد {options}؟"))
        p("which_app", listOf("Which app do you mean: {options}?"), listOf("أي تطبيق تقصد: {options}؟"))

        p("contact_not_found", listOf("I couldn't find \"{query}\" in your contacts."), listOf("لم أجد \"{query}\" في جهات الاتصال."))
        p("contacts_permission", listOf("I need access to your contacts for that. You can allow it in Permissions."), listOf("أحتاج إذن الوصول إلى جهات الاتصال لذلك. يمكنك منحه من صفحة الأذونات."))
        p("which_contact", listOf("Which one: {options}?"), listOf("أيّهم: {options}؟"))
        p("which_number", listOf("{name} has several numbers: {options}. Which one?"), listOf("لدى {name} عدة أرقام: {options}. أيّها؟"))
        p("message_body_question", listOf("What should the message to {name} say?"), listOf("ماذا تريد أن تقول الرسالة إلى {name}؟"))
        p("confirm_message", listOf("Send \"{body}\" to {name}?"), listOf("هل أرسل \"{body}\" إلى {name}؟"))
        p("confirm_call", listOf("Call {name} ({number})?"), listOf("هل أتصل بـ{name} ({number})؟"))
        p("confirm_call_speaker", listOf("Call {name} ({number}) on speaker?"), listOf("هل أتصل بـ{name} ({number}) على مكبر الصوت؟"))
        p("call_placed", listOf("Calling {name}.", "Calling {name} now!"), listOf("جارٍ الاتصال بـ{name}.", "أتصل بـ{name} الآن!"))
        p("message_sent", listOf("Message sent to {name}.", "Done — your message is on its way to {name}!"), listOf("تم إرسال الرسالة إلى {name}.", "تم — رسالتك في طريقها إلى {name}!"))
        p("contact_shown", listOf("Here's {name}."), listOf("تفضل، {name}."))
        p("contact_details", listOf("{name}: {numbers}."), listOf("{name}: {numbers}."))

        // Text already written out by the device: a list of events, what a tool found.
        p("plain", listOf("{text}"), listOf("{text}"))
        p("confirm_generic", listOf("Shall I go ahead?"), listOf("هل أنفذ ذلك؟"))
        p("remind_what", listOf("What should I remind you about?"), listOf("بماذا أذكّرك؟"))
        p("remind_when", listOf("When should I remind you?", "Sure! When should I remind you?"), listOf("متى أذكّرك؟", "أكيد! متى أذكّرك؟"))
        p("time_passed", listOf("That time has already passed. When should it be?"), listOf("هذا الوقت مضى. متى تريده؟"))
        p("event_not_found_when", listOf("I couldn't find \"{query}\" in your calendar. What time should I remind you?"), listOf("لم أجد \"{query}\" في تقويمك. في أي وقت أذكّرك؟"))
        p("reminders_none", listOf("You have no reminders."), listOf("ليس لديك تذكيرات."))
        p("reminder_not_found", listOf("I couldn't find a reminder about \"{query}\"."), listOf("لم أجد تذكيرًا عن \"{query}\"."))
        p("which_reminder", listOf("Which reminder?"), listOf("أي تذكير؟"))
        p("note_what", listOf("What should I write down?"), listOf("ماذا أكتب في الملاحظة؟"))
        p("notes_none", listOf("You have no notes yet."), listOf("ليس لديك ملاحظات بعد."))
        p("note_not_found", listOf("I couldn't find a note about \"{query}\"."), listOf("لم أجد ملاحظة عن \"{query}\"."))
        p("which_note", listOf("Which note?"), listOf("أي ملاحظة؟"))
        p("event_what", listOf("What should I add to your calendar?"), listOf("ماذا أضيف إلى تقويمك؟"))
        p("event_when", listOf("When is \"{title}\"?"), listOf("متى \"{title}\"؟"))
        p("list_what", listOf("What should I put on your {list}?"), listOf("ماذا أضيف إلى {list}؟"))
        p("event_hour", listOf("What time is \"{title}\" {day}?"), listOf("في أي ساعة \"{title}\" {day}؟"))
        p("reply_what", listOf("What should I reply to {name}?"), listOf("بماذا أرد على {name}؟"))
        p("reply_nobody", listOf("I don't see a message to reply to."), listOf("لا أرى رسالة أرد عليها."))
        p("which_message", listOf("Which message?"), listOf("أي رسالة؟"))
        p("confirm_reply", listOf("Reply to {name} on {app}: \"{body}\"?"), listOf("هل أرد على {name} في {app}: \"{body}\"؟"))
        p("confirm_airplane", listOf("Turn on airplane mode? Calls, messages and the internet stop until you turn it off."), listOf("هل أشغّل وضع الطيران؟ ستتوقف المكالمات والرسائل والإنترنت حتى توقفه."))
        p("calculated", listOf("That's {result}."), listOf("الناتج {result}."))
        p("calculate_failed", listOf("I can't work that one out. Is it written right?"), listOf("لم أستطع حسابها. هل هي مكتوبة بشكل صحيح؟"))
        p("time_in_unknown", listOf("I don't know what time it is in {place}. Shall I search the web?"), listOf("لا أعرف الوقت في {place}. هل أبحث في الويب؟"))
        p("days_until_unknown", listOf("I don't know when \"{what}\" is. If you tell me the date, I'll put it on your calendar."), listOf("لا أعرف موعد \"{what}\". أخبرني بالتاريخ وسأضيفه إلى تقويمك."))
        p("file_found", listOf("I found {name}."), listOf("وجدت {name}."))
        p("latest_found", listOf("I found your latest {what}."), listOf("وجدت أحدث {what} لديك."))
        p("searching_web", listOf("Searching the web for \"{query}\"."), listOf("أبحث في الويب عن \"{query}\"."))
        p("offer_web_search_first", listOf("{hint} Shall I search the web for now?"), listOf("{hint} هل أبحث في الويب الآن؟"))
        p("offer_web_search", listOf("I don't have an answer to that myself. Shall I search the web?"), listOf("ليس لدي جواب على ذلك. هل أبحث في الويب؟"))
        p("weather_consent", listOf("I get the weather from Open-Meteo, a free forecast service. It would only get your city, or your location to about 1 km. Is that okay?"), listOf("أحصل على الطقس من Open-Meteo، وهي خدمة توقعات مجانية. لن تتلقى سوى مدينتك أو موقعك بدقة كيلومتر تقريبًا. هل توافق؟"))
        p("weather_place", listOf("Which city are you in?"), listOf("في أي مدينة أنت؟"))

        p("timer_set", listOf("Timer set for {duration}.", "Timer started: {duration}!"), listOf("تم ضبط المؤقت لمدة {duration}.", "بدأ المؤقت: {duration}!"))
        p("alarm_set", listOf("Alarm set for {time}.", "Alarm set for {time}. Sleep well!"), listOf("تم ضبط المنبه على {time}.", "ضبطت المنبه على {time}. نومًا هنيئًا!"))
        p("alarm_set_days", listOf("Alarm set for {time}, {days}."), listOf("تم ضبط المنبه على {time}، {days}."))
        p("alarm_day", listOf("Your clock app can't set an alarm for one later day. Should it ring {often}, or shall I remind you {when} instead?"), listOf("لا يستطيع تطبيق الساعة ضبط منبه ليوم لاحق واحد. هل يرن {often}، أم أذكّرك {when} بدلًا من ذلك؟"))
        p("alarm_repeat", listOf("Your clock app can't repeat an alarm {days}. Shall I remind you instead?"), listOf("لا يستطيع تطبيق الساعة تكرار المنبه {days}. هل أذكّرك بدلًا من ذلك؟"))
        p("theme_applied", listOf("Switched to {name}. Say \"undo\" to go back.", "Ta-da! {name} is on. Say \"undo\" if you miss the old look."), listOf("تم التبديل إلى {name}. قل \"تراجع\" للعودة.", "تفضل! {name} مفعّل الآن. قل \"تراجع\" إن أردت الشكل السابق."))
        p("theme_not_found", listOf("I don't know a theme called \"{query}\". Themes: {options}."), listOf("لا أعرف ثيمًا باسم \"{query}\". الثيمات: {options}."))
        p("dark_mode", listOf("Dark mode is now {state}."), listOf("الوضع الداكن الآن {state}."))
        p("performance_set", listOf("Performance profile set to {profile}."), listOf("تم ضبط نمط الأداء على {profile}."))

        p("files_found", listOf("I found {count} {what}.", "Found {count} {what}!"), listOf("وجدت {count} من {what}.", "وجدت {count} من {what}!"))
        p("files_none", listOf("I couldn't find any {what}."), listOf("لم أعثر على {what}."))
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
        p("not_understood_brain", listOf("I can't do that one by myself yet. Add an on-device model in Settings, Luma, and I can work out requests like this, right on your phone."), listOf("لا أستطيع فعل ذلك وحدي بعد. أضف نموذجًا على الجهاز من الإعدادات، لوما، وسأتمكن من تنفيذ طلبات كهذه على هاتفك مباشرة."))
        p("external_ai_hint", listOf("For that I need a brain: add an on-device model in Settings, Luma (it stays on your phone), or turn on Claude there."), listOf("لهذا أحتاج إلى عقل: أضف نموذجًا على الجهاز من الإعدادات، لوما (يبقى على هاتفك)، أو فعّل Claude من هناك."))
        p("directions_home", listOf("Getting directions home."), listOf("أجلب الاتجاهات إلى البيت."))
        p("confirm_cancel_reminders", listOf("Cancel all {count} reminders?"), listOf("هل ألغي كل التذكيرات ({count})؟"))
        p("directions", listOf("Getting directions to {place}."), listOf("أجلب الاتجاهات إلى {place}."))
        p("searching_in", listOf("Searching {app} for “{query}”."), listOf("أبحث في {app} عن «{query}»."))
        p("search_in_unsupported", listOf("{app} doesn't take searches from other apps, so I opened it for you."), listOf("لا يقبل {app} البحث من تطبيقات أخرى، لذا فتحته لك."))
        p("confirm_call_app", listOf("Call {name} on {app}?"), listOf("هل أتصل بـ{name} على {app}؟"))
        p("confirm_video_call_app", listOf("Video call {name} on {app}?"), listOf("هل أتصل بـ{name} بالفيديو على {app}؟"))
        p("call_placed_app", listOf("Calling {name} on {app}."), listOf("جارٍ الاتصال بـ{name} على {app}."))
        p("call_in_chat", listOf("I opened your chat with {name} in {app}. Tap the call button there."), listOf("فتحت محادثتك مع {name} في {app}. اضغط زر الاتصال هناك."))
        p("call_app_not_there", listOf("I couldn't find {name} on {app}."), listOf("لم أجد {name} على {app}."))
        p("video_needs_app", listOf("A video call needs an app such as WhatsApp, and I can't find one on this phone."), listOf("مكالمة الفيديو تحتاج إلى تطبيق مثل واتساب، ولم أجد واحدًا على هذا الهاتف."))
        p("group_needs_app", listOf("Which app is that group in? I can't find a chat app on this phone."), listOf("في أي تطبيق هذه المجموعة؟ لم أجد تطبيق محادثة على هذا الهاتف."))
        p("message_no_chat", listOf("I couldn't open a chat with {name} in {app}, so I haven't sent it."), listOf("لم أستطع فتح محادثة مع {name} في {app}، فلم أرسلها."))
        p("message_draft_app", listOf("There's an unfinished message of yours to {name} in {app}. I left it as it is and haven't sent mine."), listOf("لديك رسالة غير مكتملة إلى {name} في {app}. تركتها كما هي ولم أرسل رسالتي."))
        p("message_check_chat", listOf("I wrote it in “{chat}” in {app}. Check that it's the right chat, then tap Send."), listOf("كتبتها في «{chat}» في {app}. تأكد أنها المحادثة الصحيحة ثم اضغط إرسال."))
        p("confirm_message_app", listOf("Send “{body}” to {name} on {app}?"), listOf("أرسل «{body}» إلى {name} على {app}؟"))
        p("message_sent_app", listOf("Sent to {name} on {app}."), listOf("أُرسلت إلى {name} على {app}."))
        p("message_written_app", listOf("I've written it to {name} in {app}. Tap Send to send it."), listOf("كتبتها إلى {name} في {app}. اضغط إرسال لإرسالها."))
        p("message_pick_chat", listOf("I've put the message in {app}. Choose {name} there to send it."), listOf("وضعت الرسالة في {app}. اختر {name} هناك لإرسالها."))
        p("message_app_no_number", listOf("{name} has no phone number, which {app} needs to open the chat."), listOf("ليس لدى {name} رقم هاتف، و{app} يحتاجه لفتح المحادثة."))
        p("brain_not_ready", listOf("My on-device brain has no model yet. Add one in Settings, Luma, Brain."), listOf("لا يوجد نموذج لعقلي على الجهاز بعد. أضف واحدًا من الإعدادات، لوما، العقل."))
        p("brain_no_memory", listOf("This phone doesn't have enough memory for the model you chose. Pick a smaller one in Settings, Luma, Brain."), listOf("ذاكرة هذا الهاتف لا تكفي للنموذج المختار. اختر نموذجًا أصغر من الإعدادات، لوما، العقل."))
        p("brain_bad_file", listOf("I can't run the model you chose: its file may be damaged, or of a kind I don't support. Pick another in Settings, Luma, Brain."), listOf("لا أستطيع تشغيل النموذج المختار: قد يكون ملفه تالفًا أو من نوع لا أدعمه. اختر غيره من الإعدادات، لوما، العقل."))
        p("brain_crashed", listOf("My on-device brain stopped before it was done; Android may have needed the memory. Please ask me again. If it keeps happening, a smaller model helps."), listOf("توقف عقلي على الجهاز قبل أن ينتهي، ربما احتاج أندرويد إلى الذاكرة. اطلب مني مرة أخرى، وإن تكرر ذلك فسيساعد نموذج أصغر."))
        p("agent_confirm", listOf("{summary}. Shall I?"), listOf("{summary}. هل أتابع؟"))
        p("agent_step_limit", listOf("I've taken as many steps as I'm allowed for one request and stopped here."), listOf("وصلت إلى أقصى عدد من الخطوات لطلب واحد وتوقفت هنا."))
        p("agent_stuck", listOf("I kept trying the same step without progress, so I stopped."), listOf("كنت أكرر الخطوة نفسها دون تقدّم، فتوقفت."))
        p("brain_failed", listOf("My on-device brain couldn't finish that. Try saying it another way, or ask for one thing at a time."), listOf("لم يستطع عقلي على الجهاز إنهاء ذلك. جرّب صياغة أخرى، أو اطلب شيئًا واحدًا في كل مرة."))
        p("external_ai_error", listOf("I couldn't reach the AI service. Device commands still work offline."), listOf("تعذّر الوصول إلى خدمة الذكاء الاصطناعي. أوامر الجهاز ما زالت تعمل دون اتصال."))
        p("external_ai_refused", listOf("I can't help with that request."), listOf("لا أستطيع المساعدة في هذا الطلب."))
        p("nothing_pending", listOf("There's nothing waiting for confirmation."), listOf("لا يوجد شيء بانتظار التأكيد."))
        p("undo_failed", listOf("I couldn't undo that."), listOf("تعذّر التراجع عن ذلك."))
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
        p("reminder_due", listOf("A reminder for you: {text}", "Don't forget: {text}"), listOf("تذكير لك: {text}", "لا تنسَ: {text}"))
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
