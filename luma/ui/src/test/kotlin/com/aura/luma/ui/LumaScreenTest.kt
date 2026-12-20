package com.aura.luma.ui

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.unit.LayoutDirection
import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.auth.ApprovalRequest
import com.aura.core.assistant.exec.ActionResult
import com.aura.core.assistant.exec.TaskEvent
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.plan.Actions
import com.aura.core.assistant.plan.PlannedStep
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactiveDecision
import com.aura.core.assistant.proactive.Severity
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.text.Lang
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.RenderWork
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.captureRoboImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class FakeLumaHost(mic: Boolean = true, private val granted: Set<String> = emptySet()) : LumaHost {
    val requests = mutableListOf<String>()
    override val microphoneGranted: StateFlow<Boolean> = MutableStateFlow(mic)
    override fun requestMicrophone() { requests += "microphone" }
    override fun requestCapability(capability: String) { requests += capability }
    override fun hasCapability(capability: String) = capability in granted
    override fun openSettings() { requests += "settings" }
}

/** Luma with a scripted brain, rendered with the real theme, character and cards. */
internal class LumaHarness(private val compose: ComposeContentTestRule) {
    val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    val brain = FakeBrain()
    val host = FakeLumaHost()
    val session = LumaSession(scope, LumaPuppet(), SpeechOutput.None, FakeEars(), { LumaPrefs() }).also { it.brain = brain }

    /** Luma's page. */
    fun start(themeId: String, rtl: Boolean = false, argument: String? = null) = startWith(themeId, rtl) {
        AuraBackground(Modifier.fillMaxSize()) { LumaScreen(session, Modifier.fillMaxSize(), argument = argument, onBack = {}) }
    }

    /** Any of Luma's surfaces, in the theme [themeId]. */
    fun startWith(themeId: String, rtl: Boolean = false, content: @Composable () -> Unit) {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        val dark = themeId != BuiltInThemes.PEARL
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = dark, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(
                    LocalLumaHost provides host,
                    LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr,
                    content = content,
                )
            }
        }
        settle(1_600)
    }

    fun settle(ms: Long = 400) {
        repeat((ms / 50).toInt()) {
            Snapshot.sendApplyNotifications()
            compose.mainClock.advanceTimeBy(50)
            Thread.sleep(4)
        }
    }

    fun drain(maxRounds: Int = 300) {
        var quiet = 0
        repeat(maxRounds) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(20)
            quiet = if (RenderWork.pending == 0) quiet + 1 else 0
            if (quiet >= 8) return
        }
    }

    fun say(text: String, emotion: Emotion = Emotion.Neutral, lang: Lang = Lang.En) = session.onOutput(AssistantOutput.Say(text, lang, emotion, speak = false))

    fun approval(id: String, action: Action, text: String, voice: Boolean) {
        val now = System.currentTimeMillis()
        val request = ApprovalRequest(id, action, Actions.fingerprint(action), Phrase("confirm_generic"), voice, now, now + 95_000)
        session.onOutput(AssistantOutput.ApprovalNeeded(request, text, voice))
    }

    fun close() = scope.cancel()
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LumaScreenTest {
    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    @Test fun suggestionsAreSentAsRequests() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("How's my battery?").performClick()
        h.settle()
        assertEquals(listOf("submit:How's my battery?"), h.brain.calls)
    }

    @Test fun anAskArgumentIsSentOnOpen() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN, argument = "ask:Open camera")
        assertEquals(listOf("submit:Open camera"), h.brain.calls)
    }

    @Test fun approvingACardCallsTheAssistant() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN)
        h.session.send("Text Sara I'm on my way")
        h.approval("r1", Action.SendMessage("+15551234567", "Sara", "I'm on my way"), "Send \"I'm on my way\" to Sara?", voice = true)
        h.settle()
        compose.onNodeWithText("Approve").performClick()
        h.settle()
        assertEquals(listOf("submit:Text Sara I'm on my way", "approve:r1"), h.brain.calls)
    }

    @Test fun permissionCardsAskTheHost() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN)
        val step = PlannedStep(Action.ShowContact(4, "Sara"))
        h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t", listOf(step))))
        h.session.onOutput(
            AssistantOutput.Task(
                TaskEvent.StepFailed("t", 0, step, ActionResult.Failed(com.aura.core.assistant.exec.FailReason.PermissionMissing, capability = "contacts.read")),
            ),
        )
        h.settle()
        compose.onNodeWithText("Allow").performClick()
        h.settle()
        assertTrue("contacts.read" in h.host.requests)
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class LumaGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("welcome", BuiltInThemes.PEARL),
            arrayOf("welcome", BuiltInThemes.AURORA),
            arrayOf("conversation", BuiltInThemes.OBSIDIAN),
            arrayOf("conversation", BuiltInThemes.PEARL),
            arrayOf("task", BuiltInThemes.CRYSTAL),
        )
    }

    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    @Test fun render() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(themeId)
        when (name) {
            "conversation" -> {
                h.session.send("How's my battery?")
                h.say("Battery is at 64% and charging — about 35 minutes to full.", Emotion.Happy)
                val warm = ProactiveDecision(
                    "hot", Severity.Medium, Phrase("hot"), Emotion.Concerned, Presentation.Bubble,
                    suggestion = Action.SetPerformance(PerformanceProfile.Economy),
                )
                h.session.onOutput(AssistantOutput.Proactive(warm, "Your phone is getting warm (41\u00A0°C). Economy mode would help it cool down."))
                h.session.send("Text Sara I'm on my way")
                h.approval("r1", Action.SendMessage("+15551234567", "Sara", "I'm on my way"), "Send \"I'm on my way\" to Sara?", voice = true)
            }
            "task" -> {
                h.session.send("Open camera, then set a timer for 10 minutes")
                val steps = listOf(PlannedStep(Action.OpenApp("com.android.camera", "Camera")), PlannedStep(Action.SetTimer(600)))
                h.session.onOutput(AssistantOutput.Task(TaskEvent.Started("t", steps)))
                h.session.onOutput(AssistantOutput.Task(TaskEvent.StepStarted("t", 0, steps[0])))
                h.session.onOutput(AssistantOutput.Task(TaskEvent.StepDone("t", 0, steps[0], ActionResult.Done())))
                h.session.onOutput(AssistantOutput.Task(TaskEvent.StepStarted("t", 1, steps[1])))
                h.say("Opening Camera.", Emotion.Happy)
                h.session.send("Delete screenshots from yesterday")
                h.approval(
                    "r2", Action.DeleteFiles((1..12).map { "/storage/emulated/0/Pictures/Screenshots/Screenshot_$it.png" }, 48_000_000, "screenshots"),
                    "Delete 12 screenshots (45.8 MB)? They'll be moved to the trash where possible.", voice = false,
                )
            }
        }
        h.settle(1_200)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/luma-$name-${themeId.substringAfter('.')}.png")
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class LumaArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("welcome"), arrayOf("conversation"))
    }

    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    @Test fun render() {
        val h = LumaHarness(compose).also { harness = it }
        h.start(BuiltInThemes.OBSIDIAN, rtl = true)
        if (name == "conversation") {
            h.session.send("كم البطارية؟")
            h.say("البطارية 64٪ وتشحن — حوالي 35 دقيقة حتى الامتلاء.", Emotion.Happy, Lang.Ar)
            h.session.send("اتصل بسارة")
            h.say("أيّهم: سارة علي أو سارة عمر؟", Emotion.Curious, Lang.Ar)
            h.session.onOutput(AssistantOutput.Options("أيّهم: سارة علي أو سارة عمر؟", listOf("سارة علي", "سارة عمر")))
        }
        h.settle(1_200)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/luma-ar-$name.png")
    }
}
