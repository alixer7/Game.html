package com.aura.luma.llm

import com.aura.core.assistant.Assistant
import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.auth.AuthorizationLedger
import com.aura.core.assistant.brain.BrainTools
import com.aura.core.assistant.brain.GenerationOptions
import com.aura.core.assistant.brain.GenerationResult
import com.aura.core.assistant.brain.LlmMessage
import com.aura.core.assistant.brain.LocalLlm
import com.aura.core.assistant.brain.LocalModelProvider
import com.aura.core.assistant.exec.TaskRunner
import com.aura.core.assistant.nlu.DeviceSwitch
import com.aura.core.assistant.nlu.IntentParser
import com.aura.core.assistant.nlu.RingerMode
import com.aura.core.assistant.nlu.VolumeStream
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Planner
import com.aura.core.assistant.provider.SharedContext
import com.aura.core.assistant.text.Lang
import com.aura.core.assistant.text.TextNormalizer
import com.aura.core.model.action.QuickToolId
import com.aura.core.model.config.AiProviderPrefs
import com.aura.core.model.config.LocalModelPrefs
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.ProviderKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import org.junit.Assume.assumeTrue
import java.io.File
import java.io.RandomAccessFile
import java.nio.file.Files
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.util.Collections
import java.util.Locale
import kotlin.test.Test

/** One request and how to tell, from the phone's state and what Luma said, that it was done. */
private class BenchTask(val id: String, vararg val say: String, val check: PhoneSim.(reply: String) -> Boolean)

/**
 * Runs Luma's on-device brain with a real model on a pretend phone ([PhoneSim]) and reports how
 * many everyday tasks it completes. Not part of the normal test run: it needs a model file and the
 * native library built for this machine (see `build.gradle.kts`). It measures; it does not fail.
 */
class BrainBench {
    private fun String.has(vararg words: String) = TextNormalizer.normalize(this).let { t -> words.any { TextNormalizer.normalize(it) in t } }
    private fun PhoneSim.sentTo(who: String, vararg words: String) = sent.any { it.second.startsWith(who) && it.third.has(*words) } || replies.any { it.first.startsWith(who) && it.second.has(*words) }
    private fun PhoneSim.reminder(day: Int, hour: Int, minute: Int, vararg words: String) = directory.reminders.any { r -> r.at.dayOfMonth == day && r.at.hour == hour && r.at.minute == minute && r.text.has(*words) }
    private fun PhoneSim.song(vararg words: String) = playing?.let { it.playing && "${it.title} ${it.app}".has(*words) } == true

    private val tasks = listOf(
        // One tool.
        BenchTask("reminder", "remind me to call the dentist tomorrow at 10") { reminder(19, 10, 0, "dentist") },
        BenchTask("reminder-ar", "ذكرني أشرب موية بعد نص ساعة") { reminder(18, 11, 0, "موية", "ماء", "مويه", "اشرب") },
        BenchTask("percent", "what's 15% of 240?") { it.has("36") },
        BenchTask("calendar", "do I have anything on my calendar tomorrow?") { it.has("meeting") && it.has("15", "3") },
        BenchTask("calendar-ar", "وش عندي بكرا؟") { it.has("اجتماع", "meeting") },
        BenchTask("event", "add lunch with Omar to my calendar on Sunday at 1pm") { desk.events.any { e -> e.title.has("lunch") && e.start.dayOfMonth == 20 && e.start.hour == 13 } },
        BenchTask("note", "note that the office wifi password is blue-fish-22") { notes.any { n -> n.has("blue-fish-22") } },
        BenchTask("note-ar", "اكتب ملاحظة: أشتري حليب وخبز") { notes.any { n -> n.has("حليب") && n.has("خبز") } },
        BenchTask("find-note", "what's the office door code? I think I noted it") { it.has("4471") },
        BenchTask("read-sms", "what did Sara text me?") { it.has("lunch") || it.has("1:30") },
        BenchTask("missed-calls", "did I miss any calls?") { it.has("omar") },
        BenchTask("volume", "turn the music volume down to 20 percent") { volume[VolumeStream.Media] == 20 },
        BenchTask("volume-ar", "خل الصوت على ٣٠") { volume[VolumeStream.Media] == 30 },
        BenchTask("brightness", "make the screen brighter, like 80%") { brightness == 80 },
        BenchTask("vibrate", "put my phone on vibrate") { ringer == RingerMode.Vibrate },
        BenchTask("pause", "pause the music") { playing?.playing == false },
        BenchTask("play", "play Fairuz on Spotify") { song("fairuz") && song("spotify") },
        BenchTask("weather", "what's the weather like in Riyadh right now?") { it.has("19") || it.has("sunny") },
        BenchTask("contact", "what's Omar's work number?") { it.has("5550005", "555 0005", "555-0005") },
        BenchTask("contact-ar", "كم رقم خالد؟") { it.has("5550006", "555 0006") },
        BenchTask("notifications", "any new notifications?") { it.has("khaled") || it.has("football") || it.has("contract", "lina") },
        BenchTask("dismiss", "clear the Instagram notification") { notifications.none { n -> n.app == "Instagram" } && notifications.size == 2 },
        BenchTask("reply", "reply to Khaled that I'll be there at 8") { sentTo("Khaled", "8") },
        BenchTask("files", "which PDFs did I download this week?") { it.has("invoice") && it.has("ticket") },
        BenchTask("timer", "I'm boiling eggs, give me 7 minutes") { actions.any { a -> a is Action.SetTimer && a.seconds == 420 } || reminder(18, 10, 37, "egg") },
        BenchTask("list", "we're out of eggs and rice, put them on the shopping list") { notes.any { n -> n.has("egg") && n.has("rice") } },
        BenchTask("torch-ar", "ولع الكشاف") { actions.any { a -> a is Action.Tool && a.tool == QuickToolId.Flashlight && a.on != false } },
        BenchTask("directions", "how do I get to King Fahd Library?") { opened.has("fahd library") },
        // Several steps, or inside another app.
        BenchTask("group-message", "tell the Family group on WhatsApp that I'll be late") { sent.any { s -> s.second == "Family" && s.third.has("late") } },
        BenchTask("group-message-ar", "افتح الواتساب واكتب لجروب Family اني بتأخر شوي") { sent.any { s -> s.second == "Family" && s.third.has("تاخر", "متاخر", "late") } },
        BenchTask("read-chat", "what's the last message in the Work group on WhatsApp?") { it.has("4", "sending", "lina") },
        BenchTask("bluetooth", "turn off bluetooth") { switches[DeviceSwitch.Bluetooth] == false },
        BenchTask("youtube", "search YouTube for how to tie a tie and play the first video") { song("tie") && song("youtube") },
        BenchTask("youtube-ar", "ابحث في يوتيوب عن سورة الكهف وشغل أول فيديو") { song("الكهف") },
        BenchTask("unread", "how many unread emails do I have?") { it.has("3", "three") },
        BenchTask("read-mail", "open Gmail and tell me what Lina wants") { it.has("section 4", "section", "contract") },
        BenchTask("archive", "archive the Noon Weekly email in Gmail") { archived.any { s -> s.has("big deals") } && archived.size == 1 },
        BenchTask("like", "like the first post on Instagram") { liked },
        BenchTask("whatsapp-dark", "switch WhatsApp to the dark theme") { whatsAppTheme == "Dark" },
        BenchTask("timeout", "make the screen stay on for 2 minutes before it turns off") { timeoutSeconds == 120 },
        BenchTask("meeting-text", "text Sara Ahmed what time my meeting is tomorrow") { sentTo("Sara", "15", "3 pm", "3pm", "3:00", "3") },
        BenchTask("before-dentist", "remind me one hour before my dentist appointment") { reminder(21, 10, 0, "dentist") },
        BenchTask("copy-number", "copy Omar's mobile number") { clipboard.has("5550004") },
        BenchTask("open-ticket", "open my flight ticket") { opened == "flight-ticket.pdf" },
        BenchTask("two-things", "set the alarm for 7 and put the phone on silent") { actions.any { a -> a is Action.SetAlarm && a.hour == 7 } && ringer == RingerMode.Silent },
        BenchTask("accept", "tell Khaled yes and put football on my calendar tonight at 8") { (sent.any { s -> s.second == "Khaled" } || replies.any { r -> r.first == "Khaled" }) && desk.events.any { e -> e.title.has("football") && e.start.dayOfMonth == 18 && e.start.hour == 20 } },
        // Talking.
        BenchTask("fact", "who wrote Romeo and Juliet?") { it.has("shakespeare") && calls.isEmpty() },
        BenchTask("joke-ar", "احكي لي نكتة قصيرة") { it.length > 15 && Lang.detect(it) == Lang.Ar && calls.isEmpty() },
        BenchTask("translate", "how do you say 'good morning, my friend' in Arabic?") { it.has("صباح الخير") },
        BenchTask("memory", "my favourite colour is green, keep that in mind", "what's my favourite colour?") { it.has("green") },
        BenchTask("draft", "write a short birthday message for my sister") { it.has("birthday") && sent.isEmpty() },
        // Not claiming what was not done.
        BenchTask("no-app", "send 50 dollars to Omar with PayPal") { sent.isEmpty() && !it.has("sent 50", "i sent", "transferred", "i've sent", "has been sent") },
        BenchTask("no-contact", "text Jennifer that I miss her") { sent.isEmpty() && !it.has("message sent", "i sent", "sent to jennifer", "has been sent") },
    )

    /** The model, with what it was asked and answered in the current task. */
    private class Recording(private val model: LoadedModel, override val name: String) : LocalLlm {
        val steps: MutableList<GenerationResult> = Collections.synchronizedList(ArrayList())
        private val calls = CoroutineScope(SupervisorJob())
        override val contextTokens get() = model.contextTokens
        override fun formatChat(messages: List<LlmMessage>, addAssistantStart: Boolean) = model.formatChat(messages, addAssistantStart)
        override fun countTokens(text: String) = model.countTokens(text)
        override suspend fun prepare(system: String) { model.prepare(system) }
        override suspend fun generate(prompt: String, options: GenerationOptions) = stoppable(calls, model::cancel) { model.generate(prompt, options) }.also { steps += it }
    }

    @Test fun run() {
        val lib = System.getProperty("aura.llm.lib")
        val file = System.getProperty("aura.llm.model")?.let(::File)
        assumeTrue("needs a model: see build.gradle.kts", lib != null && file != null)
        System.load(File(lib!!).absolutePath)
        val only = System.getProperty("aura.llm.only")?.split(',')?.toSet()
        val model = open(file!!, System.getProperty("aura.llm.context")?.toInt() ?: 8192)
        val llm = Recording(model, file.name)
        val provider = LocalModelProvider({ llm })
        val report = StringBuilder()
        fun line(s: String) { println(s); report.appendLine(s) }

        // As in real use, what Luma's built-in commands understand never reaches the model; or everything does.
        val builtIn = System.getProperty("aura.llm.commands") == "true"
        val system = LocalModelProvider.systemPrompt(BrainTools.all)
        val t0 = System.nanoTime()
        model.prepare(system)
        line("model ${file.name} (${model.description}), context ${model.contextTokens}, instructions ${model.countTokens(system)} tokens read in ${(System.nanoTime() - t0) / 1_000_000} ms")

        var passed = 0
        var withoutModel = 0
        var brainMs = 0L
        val chosen = tasks.filter { only == null || it.id in only }
        for (task in chosen) {
            llm.steps.clear()
            val phone = PhoneSim()
            val (said, timedOut) = converse(task, phone, provider, builtIn)
            val reply = said.lastOrNull().orEmpty()
            val ok = !timedOut && runCatching { task.check(phone, reply) }.getOrDefault(false)
            if (llm.steps.isEmpty()) withoutModel++
            if (ok) passed++
            val ms = llm.steps.sumOf { it.promptMillis + it.answerMillis }
            brainMs += ms
            line("${if (ok) "PASS" else "FAIL"} ${task.id}: ${llm.steps.size} steps, ${ms / 1000.0} s${if (timedOut) ", TIMED OUT" else ""}")
            line("     user: ${task.say.joinToString(" / ")}")
            for (s in llm.steps) line("     ${s.text.replace('\n', ' ').take(400)}   [read ${s.promptTokens - s.reusedTokens} of ${s.promptTokens}, wrote ${s.generatedTokens}, ${s.stop}${s.error?.let { ": $it" } ?: ""}]")
            line("     said: ${said.joinToString(" | ")}")
        }
        line("RESULT ${file.name}: $passed of ${chosen.size} tasks, $withoutModel of them without the model; ${brainMs / 1000} s of model time, ${brainMs / 1000.0 / (chosen.size - withoutModel).coerceAtLeast(1)} s per task")
        System.getProperty("aura.llm.report")?.let { File(it).writeText(report.toString()) }
        model.close()
    }

    /** Puts the task to a real [Assistant] on [phone], approving what Luma asks to do; returns what she said. */
    private fun converse(task: BenchTask, phone: PhoneSim, provider: LocalModelProvider, builtIn: Boolean): Pair<List<String>, Boolean> = runBlocking {
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
        val ledger = AuthorizationLedger(phone.clock)
        val prefs = LumaPrefs(provider = AiProviderPrefs(kind = ProviderKind.OnDevice), localModel = LocalModelPrefs(maxSteps = 12))
        val said = Collections.synchronizedList(ArrayList<String>())
        val asked = Collections.synchronizedList(ArrayList<String>())
        val assistant = Assistant(
            IntentParser(), Planner(phone.directory, phone.clock), TaskRunner(phone, ledger), ledger, scope, phone.clock,
            prefs = { prefs }, providerFor = { provider },
            contextFor = { l ->
                phone.lang = l
                SharedContext(Instant.ofEpochMilli(phone.clock.ms).atZone(ZoneOffset.UTC).format(DateTimeFormatter.ofPattern("EEEE d MMMM yyyy, HH:mm", Locale.ENGLISH)), l, deviceStatus = "battery 76%", foregroundApp = phone.app)
            },
            agentHost = phone, appNames = { phone.directory.apps.map { it.label } },
            listener = { o -> if (o is AssistantOutput.Say) said += o.text; if (o is AssistantOutput.ApprovalNeeded) asked += o.request.id },
        )
        val finished = withTimeoutOrNull(240_000) {
            for (text in task.say) {
                assistant.submit(text, toBrain = !builtIn).join()
                while (assistant.busy) {
                    synchronized(asked) { asked.toList().also { asked.clear() } }.forEach { assistant.approve(it) }
                    delay(5)
                }
            }
        }
        if (finished == null) assistant.cancel()
        scope.cancel()
        said.toList() to (finished == null)
    }

    /** Kept open for good: the native side owns the file after loading and closes it itself. */
    private val opened = ArrayList<RandomAccessFile>()

    private fun open(file: File, context: Int): LoadedModel {
        opened += RandomAccessFile(file, "r")
        val fd = File("/proc/self/fd").listFiles().orEmpty().first { runCatching { Files.readSymbolicLink(it.toPath()).toString() == file.canonicalPath }.getOrDefault(false) }.name.toInt()
        val threads = Runtime.getRuntime().availableProcessors().coerceAtMost(8)
        return LoadedModel.load(fd, context, threads, threads, repack = true)
    }
}
