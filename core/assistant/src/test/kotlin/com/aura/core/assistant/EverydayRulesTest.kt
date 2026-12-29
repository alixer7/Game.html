package com.aura.core.assistant

import com.aura.core.assistant.nlu.ClockAction
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.Everyday
import com.aura.core.assistant.nlu.FileKind
import com.aura.core.assistant.nlu.Intent
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.nlu.MediaCommand
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.TimeRange
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.action.QuickToolId
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

/** Everyday requests in English and in Arabic as people say them. */
class EverydayRulesTest {
    private val parser = IntentParser()

    /** Reports every mismatch of a table at once. */
    private fun check(vararg cases: Pair<String, Intent>) {
        val wrong = cases.mapNotNull { (said, want) ->
            val got = parser.parse(said).intents
            if (got == listOf(want)) null else "\"$said\"\n    wanted $want\n    got    ${got.joinToString()}"
        }
        assertTrue(wrong.isEmpty(), wrong.joinToString("\n", prefix = "\n"))
    }

    @Test
    fun reminders() = check(
        "remind me to call mom tomorrow at 5" to Everyday.Remind("to call mom tomorrow at 5"),
        "Remind me in 20 minutes to check the oven" to Everyday.Remind("in 20 minutes to check the oven"),
        "set a reminder for 6pm to take my medicine" to Everyday.Remind("for 6pm to take my medicine"),
        "set a reminder" to Everyday.Remind(null),
        "don't let me forget to buy milk" to Everyday.Remind("to buy milk"),
        "can you remind me about Omar's birthday on friday" to Everyday.Remind("about Omar's birthday on friday"),
        "ذكرني أتصل بأمي بكرة الساعة ٥" to Everyday.Remind("أتصل بأمي بكرة الساعة ٥"),
        "ممكن تذكرني بالدواء بعد ساعة" to Everyday.Remind("بالدواء بعد ساعة"),
        "ذكريني بعد نص ساعة أطفي الفرن" to Everyday.Remind("بعد نص ساعة أطفي الفرن"),
        "what are my reminders" to Everyday.Reminders,
        "show my reminders" to Everyday.Reminders,
        "do I have any reminders today" to Everyday.Reminders,
        "وش تذكيراتي" to Everyday.Reminders,
        "cancel my reminder about the dentist" to Everyday.CancelReminder("the dentist"),
        "delete the milk reminder" to Everyday.CancelReminder("milk"),
        "delete all my reminders" to Everyday.CancelReminder(null, all = true),
        "الغي التذكير عن الدواء" to Everyday.CancelReminder("الدواء"),
        "احذف كل التذكيرات" to Everyday.CancelReminder(null, all = true),
    )

    @Test
    fun alarmsAndTimers() = check(
        "cancel my 7 am alarm" to Everyday.Clock(false, ClockAction.Cancel),
        "turn off the alarm" to Everyday.Clock(false, ClockAction.Cancel),
        "stop the timer" to Everyday.Clock(true, ClockAction.Cancel),
        "when is my next alarm" to Everyday.Clock(false, ClockAction.Next),
        "do i have an alarm set" to Everyday.Clock(false, ClockAction.Next),
        "show my alarms" to Everyday.Clock(false, ClockAction.Show),
        "الغي المنبه" to Everyday.Clock(false, ClockAction.Cancel),
        "متى المنبه" to Everyday.Clock(false, ClockAction.Next),
        "set an alarm for 7 am" to Intent.Alarm(7, 0),
        "set an alarm for 7 am every weekday" to Intent.Alarm(7, 0, on = "every weekday"),
        "wake me up at 6:30 on monday" to Intent.Alarm(6, 30, on = "at 6:30 on monday"),
        "اضبط منبه الساعة 7 كل يوم" to Intent.Alarm(7, 0, on = "كل يوم"),
        "wake me up in 30 minutes" to Everyday.WakeIn(1800),
        "صحيني بعد ساعتين" to Everyday.WakeIn(7200),
        "set a timer for 10 minutes" to Intent.Timer(600),
    )

    @Test
    fun lists() = check(
        "add milk and eggs to my shopping list" to Everyday.AddToList("milk and eggs", "shopping"),
        "add bread to the list" to Everyday.AddToList("bread", null),
        "put Tylenol on the shopping list" to Everyday.AddToList("Tylenol", "shopping"),
        "add to my shopping list" to Everyday.AddToList(null, "shopping"),
        "make a packing list with socks and a charger" to Everyday.AddToList("socks and a charger", "packing"),
        "what's on my shopping list" to Everyday.ShowList("shopping"),
        "what do I need to buy" to Everyday.ShowList("buy"),
        "remove milk from my shopping list" to Everyday.RemoveFromList("milk", "shopping"),
        "clear my shopping list" to Everyday.ClearList("shopping"),
        "ضيف حليب وبيض لقائمة التسوق" to Everyday.AddToList("حليب وبيض", "التسوق"),
        "اضف لقائمة المهام" to Everyday.AddToList(null, "المهام"),
        "وش في قائمة التسوق" to Everyday.ShowList("التسوق"),
        "شو على قائمة التسوق؟" to Everyday.ShowList("التسوق"),
        "ما الذي في قائمة المهام" to Everyday.ShowList("المهام"),
        "ايه اللي في القايمة" to Everyday.ShowList(null),
        "قايمة التسوق فيها ايه" to Everyday.ShowList("التسوق"),
        "احذف الحليب من قائمة التسوق" to Everyday.RemoveFromList("الحليب", "التسوق"),
        "امسح قائمة التسوق" to Everyday.ClearList("التسوق"),
    )

    @Test
    fun placesTimesAndDays() = check(
        "what time is it in Tokyo" to Everyday.TimeIn("Tokyo"),
        "time in Dubai" to Everyday.TimeIn("Dubai"),
        "كم الساعة في لندن" to Everyday.TimeIn("لندن"),
        "what time is it" to Intent.TimeNow,
        "how many days until Ramadan" to Everyday.DaysUntil("Ramadan"),
        "how long until my dentist appointment" to Everyday.DaysUntil("dentist appointment"),
        "كم باقي على رمضان" to Everyday.DaysUntil("رمضان"),
        "take me home" to Intent.Directions("home"),
        "take me to the airport" to Intent.Directions("the airport", orApp = true),
        "take me to settings" to Intent.Navigate(AuraDestination.Settings),
        "navigate to Dubai Mall" to Intent.Directions("Dubai Mall"),
        "خذني للبيت" to Intent.Directions("البيت", orApp = true),
        "nearest pharmacy" to Everyday.Nearby("pharmacy"),
        "find a restaurant near me" to Everyday.Nearby("restaurant"),
        "وين أقرب محطة بنزين" to Everyday.Nearby("محطة بنزين"),
    )

    @Test
    fun emailsAndFiles() = check(
        "email Omar about the invoice" to Everyday.Email("Omar", "the invoice", null),
        "send an email to Sara saying I will be late" to Everyday.Email("Sara", null, "I will be late"),
        "ارسل ايميل لعمر عن الفاتورة" to Everyday.Email("عمر", "الفاتورة", null),
        "send the last photo to Sara" to Everyday.SendFile(FileKind.Image, null, "Sara"),
        "send my latest screenshot to Omar on WhatsApp" to Everyday.SendFile(FileKind.Image, "screenshot", "Omar", "WhatsApp"),
        "send the tax pdf to John" to Everyday.SendFile(FileKind.Document, "tax", "John"),
        "ارسل اخر صورة لسارة" to Everyday.SendFile(FileKind.Image, null, "سارة"),
        "أرسل ملف الضرائب لخالد" to Everyday.SendFile(FileKind.Any, "الضرائب", "خالد"),
    )

    /** Conditions a delete can't keep must not be quietly dropped. */
    @Test
    fun deletingKeepsToWhatWasSaid() {
        check(
            "delete old screenshots" to Intent.DeleteFiles("screenshot", FileKind.Image, TimeRange.Old),
            "احذف لقطات الشاشة القديمة" to Intent.DeleteFiles("screenshot", FileKind.Image, TimeRange.Old),
            "delete duplicate photos" to Intent.Cleanup,
        )
        for (said in listOf("delete photos except the last one", "delete all screenshots but the newest", "delete videos older than a year", "احذف الصور ما عدا الاخيرة"))
            assertTrue(parser.parse(said).intents.none { it is Intent.DeleteFiles }, "\"$said\" would delete too much: ${parser.parse(said).intents}")
    }

    @Test
    fun notes() = check(
        "note that the door code is 4471" to Everyday.AddNote("the door code is 4471"),
        "Take a note: buy Milk and Eggs" to Everyday.AddNote("buy Milk and Eggs"),
        "take a note" to Everyday.AddNote(null),
        "write down my car is on level 3" to Everyday.AddNote("my car is on level 3"),
        "سجّل ملاحظة: رمز الباب ٤٤٧١" to Everyday.AddNote("رمز الباب ٤٤٧١"),
        "اكتب ملاحظة" to Everyday.AddNote(null),
        "show my notes" to Everyday.FindNotes(null),
        "show my notes about wifi" to Everyday.FindNotes("wifi"),
        "what did i write down about the door" to Everyday.FindNotes("the door"),
        "اعرض ملاحظاتي" to Everyday.FindNotes(null),
        "ملاحظاتي عن الباب" to Everyday.FindNotes("الباب"),
        "delete the note about the door" to Everyday.DeleteNote("the door"),
        "احذف ملاحظة الباب" to Everyday.DeleteNote("الباب"),
        // The bare words stay Aura's quick notes.
        "notes" to Intent.Tool(QuickToolId.Notes),
        "note" to Intent.Tool(QuickToolId.Notes),
    )

    @Test
    fun soundAndScreen() = check(
        "turn the volume up" to Everyday.Volume(VolumeStream.Media, change = 15),
        "volume down" to Everyday.Volume(VolumeStream.Media, change = -15),
        "louder" to Everyday.Volume(VolumeStream.Media, change = 15),
        "set the volume to 30%" to Everyday.Volume(VolumeStream.Media, percent = 30),
        "set volume to max" to Everyday.Volume(VolumeStream.Media, percent = 100),
        "turn the volume down by 20" to Everyday.Volume(VolumeStream.Media, change = -20),
        "set alarm volume to 80" to Everyday.Volume(VolumeStream.Alarm, percent = 80),
        "raise the ringtone volume" to Everyday.Volume(VolumeStream.Ring, change = 15),
        "mute" to Everyday.Volume(VolumeStream.Media, percent = 0),
        "وطي الصوت" to Everyday.Volume(VolumeStream.Media, change = -15),
        "ارفع الصوت" to Everyday.Volume(VolumeStream.Media, change = 15),
        "خلي الصوت على ٤٠" to Everyday.Volume(VolumeStream.Media, percent = 40),
        "ارفع الصوت للآخر" to Everyday.Volume(VolumeStream.Media, percent = 100),
        "set brightness to 50%" to Everyday.Brightness(percent = 50),
        "dim the screen" to Everyday.Brightness(change = -20),
        "make the screen brighter" to Everyday.Brightness(change = 20),
        "زيد السطوع" to Everyday.Brightness(change = 20),
        "خلي السطوع نص" to Everyday.Brightness(percent = 50),
        "put my phone on vibrate" to Everyday.Ringer(RingerMode.Vibrate),
        "silent mode" to Everyday.Ringer(RingerMode.Silent),
        "turn off silent mode" to Everyday.Ringer(RingerMode.Normal),
        "mute my phone" to Everyday.Ringer(RingerMode.Silent),
        "حط الجوال على الصامت" to Everyday.Ringer(RingerMode.Silent),
        "خلي الجوال هزاز" to Everyday.Ringer(RingerMode.Vibrate),
        "شيل الصامت" to Everyday.Ringer(RingerMode.Normal),
        "keep the screen on for 5 minutes" to Everyday.ScreenTimeout(300),
        "set the screen timeout to 2 minutes" to Everyday.ScreenTimeout(120),
        "خلي الشاشة ما تطفي الا بعد خمس دقايق" to Everyday.ScreenTimeout(300),
    )

    @Test
    fun switches() = check(
        "turn on wifi" to Everyday.Switch(DeviceSwitch.Wifi, true),
        "turn off the bluetooth" to Everyday.Switch(DeviceSwitch.Bluetooth, false),
        "turn bluetooth on" to Everyday.Switch(DeviceSwitch.Bluetooth, true),
        "airplane mode on" to Everyday.Switch(DeviceSwitch.AirplaneMode, true),
        "enable auto rotate" to Everyday.Switch(DeviceSwitch.AutoRotate, true),
        "turn on battery saver" to Everyday.Switch(DeviceSwitch.BatterySaver, true),
        "شغل البلوتوث" to Everyday.Switch(DeviceSwitch.Bluetooth, true),
        "طفي الواي فاي" to Everyday.Switch(DeviceSwitch.Wifi, false),
        "فعّل وضع الطيران" to Everyday.Switch(DeviceSwitch.AirplaneMode, true),
        "turn on the flashlight" to Intent.Tool(QuickToolId.Flashlight, true),
        "is wifi on" to Everyday.SwitchState(DeviceSwitch.Wifi),
        "is the bluetooth on" to Everyday.SwitchState(DeviceSwitch.Bluetooth),
        "هل الواي فاي شغال" to Everyday.SwitchState(DeviceSwitch.Wifi),
        "lock my phone" to Intent.Tool(QuickToolId.LockScreen),
        "restart my phone" to Everyday.PowerMenu,
        "turn off my phone" to Everyday.PowerMenu,
        "اعد تشغيل الجوال" to Everyday.PowerMenu,
    )

    @Test
    fun music() = check(
        "pause" to Everyday.Media(MediaCommand.Pause),
        "stop the music" to Everyday.Media(MediaCommand.Pause),
        "next song" to Everyday.Media(MediaCommand.Next),
        "skip this song" to Everyday.Media(MediaCommand.Next),
        "previous track" to Everyday.Media(MediaCommand.Previous),
        "resume the music" to Everyday.Media(MediaCommand.Play),
        "وقف الاغنية" to Everyday.Media(MediaCommand.Pause),
        "الاغنية التالية" to Everyday.Media(MediaCommand.Next),
        "كمل الاغنية" to Everyday.Media(MediaCommand.Play),
        "what song is this" to Everyday.NowPlaying,
        "what's playing" to Everyday.NowPlaying,
        "وش هذي الاغنية" to Everyday.NowPlaying,
        "play Fairuz" to Everyday.Play("Fairuz"),
        "play some music" to Everyday.Play(null),
        "Play Midnight City on Spotify" to Everyday.Play("Midnight City on Spotify"),
        "شغل اغاني فيروز" to Everyday.Play("فيروز"),
        "سمعني سورة الكهف" to Everyday.Play("سورة الكهف"),
        "شغل فيروز" to Intent.OpenApp("فيروز", orPlay = true),
        "شغّل الكاميرا" to Intent.OpenApp("الكاميرا", orPlay = true),
    )

    @Test
    fun sumsWeatherAndWeb() = check(
        "what's 15% of 240?" to Everyday.Calculate("15%*240"),
        "12 times 7" to Everyday.Calculate("12*7"),
        "كم ١٢ ضرب ٧" to Everyday.Calculate("12*7"),
        "google best pizza in town" to Everyday.WebSearch("best pizza in town"),
        "search the web for solar panels" to Everyday.WebSearch("solar panels"),
        "ابحث في جوجل عن سعر الذهب" to Everyday.WebSearch("سعر الذهب"),
        // What changes by the hour is looked up, never made up.
        "20 usd to eur" to Everyday.WebSearch("20 usd to eur"),
        "how much is 100 dollars in riyals" to Everyday.WebSearch("how much is 100 dollars in riyals"),
        "كم 100 دولار بالريال" to Everyday.WebSearch("كم 100 دولار بالريال"),
        "what's the price of the iPhone 17" to Everyday.WebSearch("what's the price of the iPhone 17"),
        "سعر الدولار اليوم" to Everyday.WebSearch("سعر الدولار اليوم"),
        "what's the latest news" to Everyday.WebSearch("what's the latest news"),
        "آخر الأخبار" to Everyday.WebSearch("آخر الأخبار"),
        "convert 5 miles to km" to Everyday.Convert("convert 5 miles to km"),
        "5 pounds in kg" to Everyday.Convert("5 pounds in kg"),
        "كم كيلو في ١٠ أميال" to Everyday.Convert("كم كيلو في 10 اميال"),
        "what's the weather" to Everyday.Weather(null, "what's the weather"),
        "what's the weather in Paris tomorrow" to Everyday.Weather("Paris", "what's the weather in paris tomorrow"),
        "do i need an umbrella today" to Everyday.Weather(null, "do i need an umbrella today", about = "rain"),
        "will it rain tomorrow" to Everyday.Weather(null, "will it rain tomorrow", about = "rain"),
        "do I need a jacket tonight" to Everyday.Weather(null, "do i need a jacket tonight", about = "cold"),
        "should i wear sunscreen" to Everyday.Weather(null, "should i wear sunscreen", about = "sun"),
        "هل احتاج جاكيت اليوم" to Everyday.Weather(null, "هل احتاج جاكيت اليوم", about = "cold"),
        "بتمطر بكرة" to Everyday.Weather(null, "بتمطر بكره", about = "rain"),
        "كيف الطقس بكرة" to Everyday.Weather(null, "كيف الطقس بكره"),
        "كيف الجو في جدة اليوم" to Everyday.Weather("جدة", "كيف الجو في جده اليوم"),
        "weather" to Intent.Navigate(AuraDestination.Weather),
    )

    @Test
    fun notificationsAndMessages() = check(
        "read my notifications" to Everyday.Notifications(null),
        "do I have any notifications from WhatsApp" to Everyday.Notifications("whatsapp"),
        "اقرأ إشعاراتي" to Everyday.Notifications(null),
        "clear all my notifications" to Everyday.ClearNotifications(null),
        "clear instagram notifications" to Everyday.ClearNotifications("instagram"),
        "امسح الاشعارات" to Everyday.ClearNotifications(null),
        "notifications" to Intent.Navigate(AuraDestination.Notifications),
        "reply to Khaled yes I'm coming" to Everyday.Reply("Khaled", "yes I'm coming"),
        "reply to Khaled that I'll be late" to Everyday.Reply("Khaled", "I'll be late"),
        "reply to Khaled" to Everyday.Reply("Khaled", null),
        "رد على خالد ايوه جاي" to Everyday.Reply("خالد", "ايوه جاي"),
        "tell Sara I'm running late" to Intent.Message("Sara", "I'm running late"),
        "tell mom that dinner is ready" to Intent.Message("mom", "dinner is ready"),
        "tell sara on whatsapp that I'm here" to Intent.Message("sara", "I'm here", "whatsapp"),
        "قولي لسارة اني جاي" to Intent.Message("سارة", "جاي"),
        // No word between the name and the message: the planner finds where the name ends.
        "ممكن تقولي لسارة تجيب خبز معها" to Intent.Message("سارة تجيب خبز معها", null),
        "tell Omar the meeting moved to 4" to Intent.Message("Omar", "the meeting moved to 4"),
        "text Lina hello" to Intent.Message("Lina hello", null),
        "whatsapp Khaled where are you" to Intent.Message("Khaled where are you", null, "whatsapp"),
        "ارسل لسارة احمد انا في الطريق" to Intent.Message("سارة احمد انا في الطريق", null),
        "reply I'm on my way" to Everyday.Reply(null, "I'm on my way"),
        "ok reply sounds good" to Everyday.Reply(null, "sounds good"),
        "reply Sara on my way" to Everyday.Reply(null, "Sara on my way"),
        "reply" to Everyday.Reply(null, null),
        "رد تمام" to Everyday.Reply(null, "تمام"),
        "رد على سارة انا جاي" to Everyday.Reply("سارة", "انا جاي"),
        "رد اني جاي" to Everyday.Reply(null, "جاي"),
        "read my messages" to Everyday.ReadMessages(null),
        "any new messages from Sara" to Everyday.ReadMessages("Sara"),
        "what did Sara say" to Everyday.ReadMessages("Sara"),
        "وش قالت سارة" to Everyday.ReadMessages("سارة"),
        "show my messages" to Intent.Navigate(AuraDestination.Messages),
        "افتح الرسائل" to Intent.Navigate(AuraDestination.Messages),
        "did I miss any calls" to Everyday.MissedCalls,
        "who called me" to Everyday.MissedCalls,
        "مين اتصل فيني" to Everyday.MissedCalls,
    )

    @Test
    fun calendarCameraAndBriefing() = check(
        "what's on my calendar tomorrow" to Everyday.Agenda("what's on my calendar tomorrow"),
        "do I have any meetings today" to Everyday.Agenda("do i have any meetings today"),
        "am i free on friday" to Everyday.Agenda("am i free on friday"),
        "وش عندي بكرة" to Everyday.Agenda("وش عندي بكره"),
        "when is my dentist appointment" to Everyday.Agenda(null, about = "dentist"),
        "when's my next meeting" to Everyday.Agenda(null, next = true),
        "متى موعدي الجاي" to Everyday.Agenda(null, next = true),
        "add dentist to my calendar tomorrow at 10" to Everyday.AddEvent("dentist", "tomorrow at 10"),
        "schedule a meeting with Omar on monday at 3" to Everyday.AddEvent("meeting with Omar on monday at 3"),
        "أضف موعد الأسنان بكرة الساعة ١٠" to Everyday.AddEvent("موعد الأسنان بكرة الساعة ١٠"),
        "calendar" to Intent.Navigate(AuraDestination.Calendar),
        "take a selfie" to Everyday.TakePhoto(selfie = true),
        "take a photo" to Everyday.TakePhoto(),
        "record a video" to Everyday.TakePhoto(video = true),
        "صور فيديو" to Everyday.TakePhoto(video = true),
        "brief me" to Everyday.Briefing(),
        "how does my day look" to Everyday.Briefing(),
        "what did I miss" to Everyday.Briefing(missed = true),
        "وش فاتني" to Everyday.Briefing(missed = true),
        "لخص لي يومي" to Everyday.Briefing(),
    )

    /** The same command to a man, to a woman, and asked politely. */
    @Test
    fun arabicVerbForms() = check(
        "وقفي الأغنية" to Everyday.Media(MediaCommand.Pause),
        "ممكن توقف الأغنية" to Everyday.Media(MediaCommand.Pause),
        "ابغاك ترفعي الصوت" to Everyday.Volume(VolumeStream.Media, change = 15),
        "ممكن تقرأ إشعاراتي" to Everyday.Notifications(null),
        "طيب سجلي ملاحظة: رمز الباب ٤٤٧١" to Everyday.AddNote("رمز الباب ٤٤٧١"),
        "ممكن تذكريني بالدواء بعد ساعة" to Everyday.Remind("بالدواء بعد ساعة"),
        "تقدري تضيفي موعد الأسنان بكرة الساعة ١٠" to Everyday.AddEvent("موعد الأسنان بكرة الساعة ١٠"),
        "طفي الواي فاي" to Everyday.Switch(DeviceSwitch.Wifi, false),
        "ممكن تطفي البلوتوث" to Everyday.Switch(DeviceSwitch.Bluetooth, false),
        "افتحلي واتساب" to Intent.OpenApp("واتساب"),
    )

    @Test
    fun calls() = check(
        "call mom" to Intent.Call("mom"),
        "call mom on speaker" to Intent.Call("mom", speaker = true),
        "call Omar and put it on speaker" to Intent.Call("omar", speaker = true),
        "اتصل على خالد على السبيكر" to Intent.Call("خالد", speaker = true),
    )

    @Test
    fun severalAtOnce() {
        assertEquals(listOf(Everyday.Media(MediaCommand.Pause), Everyday.Ringer(RingerMode.Vibrate)), parser.parse("pause the music and put the phone on vibrate").intents)
        assertEquals(listOf(Everyday.Switch(DeviceSwitch.Wifi, false), Everyday.Switch(DeviceSwitch.Bluetooth, false)), parser.parse("turn off wifi and turn off bluetooth").intents)
        assertEquals(listOf(Everyday.Volume(VolumeStream.Media, change = -15), Intent.Tool(QuickToolId.Flashlight, false)), parser.parse("وطي الصوت وبعدين طفي الكشاف").intents)
        assertEquals(
            listOf(Everyday.Switch(DeviceSwitch.Wifi, false), Everyday.Volume(VolumeStream.Media, change = 15), Intent.OpenApp("spotify")),
            parser.parse("turn off wifi and turn up the volume and open Spotify").intents,
        )
        // "و" is written onto the next word.
        assertEquals(listOf(Intent.OpenApp("الكاميرا"), Everyday.Volume(VolumeStream.Media, change = -15)), parser.parse("افتحي الكاميرا ووطي الصوت").intents)
        assertEquals(2, parser.parse("what's the weather and what's on my calendar today").intents.size)
        assertEquals(listOf(Intent.Message("sara", "I'm late"), Everyday.Remind("to call her at 5")), parser.parse("text sara saying I'm late and remind me to call her at 5").intents)
        // One request that only looks like two.
        assertEquals(listOf(Intent.Message("sara", "bring bread and call me")), parser.parse("text sara saying bring bread and call me").intents)
        assertEquals(listOf(Everyday.Remind("to buy bread and call the bank tomorrow")), parser.parse("remind me to buy bread and call the bank tomorrow").intents)
        assertEquals(listOf(Everyday.AddNote("open the shop at 9 and close at 5")), parser.parse("note that open the shop at 9 and close at 5").intents)
    }

    @Test
    fun otherThingsStayOut() {
        for (said in listOf("tell me a joke", "write me a poem about the sea", "what is the capital of Peru", "50%", "why is the sky blue", "احكي لي نكتة", "tell a joke", "tell me a story", "what is the capital of France and what's the weather there")) {
            assertTrue(parser.parse(said).single is Intent.Unknown, "\"$said\" was taken for ${parser.parse(said).single}")
        }
    }
}
