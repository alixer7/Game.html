package com.aura.luma.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.absoluteOffset
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.AbsoluteAlignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.aura.core.assistant.AssistantOutput
import com.aura.core.assistant.plan.Action
import com.aura.core.assistant.proactive.Presentation
import com.aura.core.assistant.proactive.ProactiveDecision
import com.aura.core.assistant.proactive.Severity
import com.aura.core.assistant.reply.Emotion
import com.aura.core.assistant.reply.Phrase
import com.aura.core.assistant.text.Lang
import com.aura.core.model.config.AppVisibility
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** The user's visibility settings for floating Luma, applied to what is in front. */
class FloatingRulesTest {
    private val on = LumaPrefs(floating = true)
    private val app = FrontApp("com.example.reader")

    @Test fun sheFloatsOnlyWhenSwitchedOnAndNeverOverAura() {
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(LumaPrefs(floating = false), app, tuckedByUser = false))
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(on.copy(enabled = false), app, tuckedByUser = false))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(on, app, tuckedByUser = false))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(on, FrontApp(), tuckedByUser = false), "without the accessibility service the app is unknown")
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(on, app.copy(aura = true), tuckedByUser = false), "Aura has her page and widget")
    }

    @Test fun fullScreenAndGamesFollowTheirSwitches() {
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(on, app.copy(fullscreen = true), tuckedByUser = false))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(on.copy(hideInFullscreen = false), app.copy(fullscreen = true), tuckedByUser = false))
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(on, app.copy(isGame = true), tuckedByUser = false))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(on.copy(hideInGames = false), app.copy(isGame = true), tuckedByUser = false))
    }

    @Test fun perAppRulesAndTheUsersTuck() {
        val rules = on.copy(appRules = mapOf("com.example.reader" to AppVisibility.Minimized, "com.example.bank" to AppVisibility.Hidden, "com.example.chat" to AppVisibility.Show))
        assertEquals(FloatingMode.Minimized, FloatingRules.mode(rules, app, tuckedByUser = false))
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(rules, FrontApp("com.example.bank"), tuckedByUser = false))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(rules, FrontApp("com.example.chat"), tuckedByUser = false))
        assertEquals(FloatingMode.Minimized, FloatingRules.mode(rules, FrontApp("com.example.chat"), tuckedByUser = true), "a tuck lasts until the user brings her back")
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(rules, FrontApp("com.example.bank"), tuckedByUser = true), "a hidden rule wins over the tuck")
    }

    @Test fun anExplicitShowOutranksTheFullScreenAndGameSwitches() {
        val rules = on.copy(appRules = mapOf("com.example.game" to AppVisibility.Show, "com.example.video" to AppVisibility.Minimized))
        assertEquals(FloatingMode.Shown, FloatingRules.mode(rules, FrontApp("com.example.game", fullscreen = true, isGame = true), tuckedByUser = false))
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(rules, FrontApp("com.example.video", fullscreen = true), tuckedByUser = false), "only Show lifts the full-screen switch")
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(rules, FrontApp("com.example.other", isGame = true), tuckedByUser = false))
        assertEquals(FloatingMode.Hidden, FloatingRules.mode(rules, FrontApp("com.example.game", aura = true), tuckedByUser = false), "never over Aura")
    }

    @Test fun bubblesRespectTheMode() {
        val news = Bubble(1, "Sara: on my way", Severity.Info)
        val warning = Bubble(2, "Battery at 9%", Severity.High)
        val approval = Bubble(3, "Call Sara?", null, approval = true)
        assertTrue(listOf(news, warning, approval).none { FloatingRules.showsBubble(FloatingMode.Hidden, it) }, "nothing interrupts a game or a video")
        assertTrue(listOf(news, warning, approval).all { FloatingRules.showsBubble(FloatingMode.Shown, it) })
        assertFalse(FloatingRules.showsBubble(FloatingMode.Minimized, news))
        assertTrue(FloatingRules.showsBubble(FloatingMode.Minimized, warning))
        assertTrue(FloatingRules.showsBubble(FloatingMode.Minimized, approval))
        assertTrue(FloatingRules.bubbleMillis(approval) > FloatingRules.bubbleMillis(warning))
        assertTrue(FloatingRules.bubbleMillis(warning) > FloatingRules.bubbleMillis(news))
    }

    @Test fun sheDocksWhereSheIsLetGoUnlessThrown() {
        assertEquals(EdgeSide.Left, FloatingRules.dockSide(centerX = 300f, screenWidth = 1080f, velocityX = 0f, flingVelocity = 2000f))
        assertEquals(EdgeSide.Right, FloatingRules.dockSide(centerX = 700f, screenWidth = 1080f, velocityX = 0f, flingVelocity = 2000f))
        assertEquals(EdgeSide.Right, FloatingRules.dockSide(centerX = 300f, screenWidth = 1080f, velocityX = 3000f, flingVelocity = 2000f))
        assertEquals(EdgeSide.Left, FloatingRules.dockSide(centerX = 700f, screenWidth = 1080f, velocityX = -2500f, flingVelocity = 2000f))
    }

    @Test fun sheRestsWithinTheScreenCarriedALittleByAFling() {
        assertEquals(0.5f, FloatingRules.restY(centerY = 1000f, velocityY = 0f, top = 100f, bottom = 1900f, screenHeight = 2000f))
        assertEquals(0.56f, FloatingRules.restY(centerY = 1000f, velocityY = 1000f, top = 100f, bottom = 1900f, screenHeight = 2000f), 0.001f)
        assertEquals(0.95f, FloatingRules.restY(centerY = 1800f, velocityY = 9000f, top = 100f, bottom = 1900f, screenHeight = 2000f))
        assertEquals(0.05f, FloatingRules.restY(centerY = 20f, velocityY = 0f, top = 100f, bottom = 1900f, screenHeight = 2000f))
    }
}

/** The floating figure, bubble and chat with the real character, theme and cards. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class FloatingLumaUiTest {
    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    private val events = mutableListOf<String>()

    @Composable
    private fun Figure(session: LumaSession, tucked: Boolean = false) = Box(Modifier.fillMaxSize()) {
        FloatingFigure(
            session, tucked = tucked, side = EdgeSide.Right,
            onTap = { events += "tap" },
            onLongPress = { events += "long" },
            onDragStart = { events += "start" },
            onDrag = { dx, dy -> events.removeAll { it.startsWith("drag") }; events += "drag:${dx.toInt()},${dy.toInt()}" },
            onDragEnd = { _, _ -> events += "end" },
            modifier = Modifier.align(AbsoluteAlignment.CenterRight).size(FloatingFigureSize),
        )
    }

    @Test fun aTapOpensAndADragMovesHer() {
        val h = LumaHarness(compose).also { harness = it }
        h.startWith(BuiltInThemes.OBSIDIAN) { Figure(h.session) }
        val figure = compose.onNodeWithContentDescription("Luma", substring = true)
        figure.performTouchInput { down(center); up() }
        h.settle()
        assertEquals(listOf("tap"), events)

        events.clear()
        figure.performTouchInput {
            down(center)
            repeat(6) { moveBy(Offset(-30f, 10f)) }
            up()
        }
        h.settle()
        assertEquals("start", events.first())
        assertEquals("drag:-180,60", events.single { it.startsWith("drag") }, "the travel is reported in screen pixels")
        assertEquals("end", events.last())
        assertFalse("tap" in events, "a drag is not a tap")
    }

    @Test fun holdingHerTucksHerAway() {
        val h = LumaHarness(compose).also { harness = it }
        h.startWith(BuiltInThemes.PEARL) { Figure(h.session) }
        val figure = compose.onNodeWithContentDescription("Luma", substring = true)
        figure.performTouchInput { down(center) }
        h.settle(900)
        figure.performTouchInput { up() }
        h.settle()
        assertEquals(listOf("long"), events)
    }

    @Test fun unseenMessagesAreAnnounced() {
        val h = LumaHarness(compose).also { harness = it }
        h.startWith(BuiltInThemes.OBSIDIAN) { Figure(h.session, tucked = true) }
        val notice = ProactiveDecision("battery", Severity.High, Phrase("battery_low"), Emotion.Concerned, Presentation.Bubble)
        h.session.onOutput(AssistantOutput.Proactive(notice, "Battery is at 9%."))
        h.settle()
        compose.onNodeWithContentDescription("1 new message from Luma", substring = true).assertExists()
        compose.onNodeWithContentDescription("tucked away", substring = true).assertExists()
    }

    @Test fun aBubbleOpensTheChatOrGoesAway() {
        val h = LumaHarness(compose).also { harness = it }
        var bubble by mutableStateOf<Bubble?>(Bubble(7, "Call Sara (+1 555 123 4567)?", null, approval = true))
        var hidden = false
        h.startWith(BuiltInThemes.AURORA) {
            Box(Modifier.fillMaxSize()) {
                FloatingBubbleCard(bubble, EdgeSide.Right, onOpen = { events += "open:${it.itemId}" }, onDismiss = { bubble = null }, onHidden = { hidden = true })
            }
        }
        compose.onNodeWithText("Review").performClick()
        h.settle()
        assertEquals(listOf("open:7"), events)
        assertFalse(hidden)
        compose.onNodeWithContentDescription("Dismiss").performClick()
        h.settle(800)
        assertTrue(hidden, "the window can go once the bubble has faded out")
    }

    @Test fun theChatSendsAndHandsOver() {
        val h = LumaHarness(compose).also { harness = it }
        h.startWith(BuiltInThemes.CRYSTAL) {
            FloatingChatPanel(h.session, onClose = { events += "close" }, onOpenPage = { events += "page" }, modifier = Modifier.width(360.dp).height(460.dp))
        }
        compose.onNodeWithText("Ask Luma…").performTextInput("open camera")
        h.settle()
        compose.onNodeWithContentDescription("Send").performClick()
        h.settle()
        assertEquals(listOf("submit:open camera"), h.brain.calls)
        compose.onNodeWithContentDescription("Open Luma's page").performClick()
        compose.onNodeWithContentDescription("Close chat").performClick()
        h.settle()
        assertEquals(listOf("page", "close"), events)
    }
}

// ---- Gallery --------------------------------------------------------------------------------- //

private val ScreenWidth = 384.dp
private val ScreenHeight = 832.dp
private val FigureY = ScreenHeight * 0.62f - FloatingFigureSize / 2

/** Floating Luma over a neutral stand-in for another app, laid out as the overlay places her. */
@Composable
private fun FloatingScene(session: LumaSession, dark: Boolean, bubble: Bubble?, chat: Boolean, tucked: Boolean) {
    Box(Modifier.fillMaxSize().background(if (dark) Color(0xFF101114) else Color(0xFFF3F4F6))) {
        OtherApp(dark)
        val tuck = if (tucked) FloatingFigureSize * 0.55f else 0.dp
        FloatingFigure(
            session, tucked = tucked, side = EdgeSide.Right, onTap = {}, onLongPress = {}, onDragStart = {}, onDrag = { _, _ -> }, onDragEnd = { _, _ -> },
            modifier = Modifier.align(AbsoluteAlignment.TopRight).absoluteOffset(x = tuck - 4.dp, y = FigureY).size(FloatingFigureSize),
        )
        if (bubble != null) {
            FloatingBubbleCard(
                bubble, EdgeSide.Right, onOpen = {}, onDismiss = {}, onHidden = {},
                modifier = Modifier.align(AbsoluteAlignment.TopRight).absoluteOffset(x = -(FloatingFigureSize + 6.dp), y = FigureY + 7.dp),
            )
        }
        if (chat) {
            val height: Dp = FigureY - 8.dp - 36.dp
            FloatingChatPanel(
                session, onClose = {}, onOpenPage = {},
                modifier = Modifier.align(AbsoluteAlignment.TopRight).absoluteOffset(x = -12.dp, y = 36.dp).width(ScreenWidth - 24.dp).height(height),
            )
        }
    }
}

/** Grey blocks where another app's content would be. */
@Composable
private fun OtherApp(dark: Boolean) {
    val block = if (dark) Color(0xFF23252B) else Color(0xFFE2E5EA)
    Column(Modifier.fillMaxSize().padding(horizontal = 18.dp, vertical = 40.dp)) {
        Box(Modifier.fillMaxWidth(0.5f).height(22.dp).clip(RoundedCornerShape(8.dp)).background(block))
        Spacer(Modifier.height(24.dp))
        repeat(6) {
            Box(Modifier.fillMaxWidth().height(96.dp).clip(RoundedCornerShape(18.dp)).background(block))
            Spacer(Modifier.height(14.dp))
        }
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class FloatingGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("notice", BuiltInThemes.OBSIDIAN),
            arrayOf("approval", BuiltInThemes.PEARL),
            arrayOf("chat", BuiltInThemes.AURORA),
            arrayOf("tucked", BuiltInThemes.CRYSTAL),
        )
    }

    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    @Test fun render() {
        val h = LumaHarness(compose).also { harness = it }
        val dark = themeId != BuiltInThemes.PEARL
        val bubble = when (name) {
            "notice" -> Bubble(1, "Your phone is getting warm (41\u00A0°C). Economy mode would help it cool down.", Severity.Medium)
            "approval" -> Bubble(2, "Send \"I'm on my way\" to Sara?", null, approval = true)
            else -> null
        }
        if (name == "chat") {
            h.session.send("Text Sara I'm on my way")
            h.say("Here's the message. It goes out once you approve it.", Emotion.Happy)
            h.approval("r1", Action.SendMessage("+15551234567", "Sara", "I'm on my way"), "Send \"I'm on my way\" to Sara?", voice = true)
        }
        if (name == "tucked") {
            val notice = ProactiveDecision("memory", Severity.Low, Phrase("memory"), Emotion.Neutral, Presentation.Badge, suggestion = Action.SetPerformance(PerformanceProfile.Economy))
            h.session.onOutput(AssistantOutput.Proactive(notice, "Memory is filling up."))
        }
        h.startWith(themeId) { FloatingScene(h.session, dark, bubble, chat = name == "chat", tucked = name == "tucked") }
        h.settle(1_200)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/luma-floating-$name-${themeId.substringAfter('.')}.png")
    }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class FloatingArabicGalleryTest {
    @get:Rule val compose = createComposeRule()
    private var harness: LumaHarness? = null
    @After fun tearDown() { harness?.close() }

    @Test fun chat() {
        val h = LumaHarness(compose).also { harness = it }
        h.session.send("كم البطارية؟")
        h.say("البطارية 64٪ وتشحن — حوالي 35 دقيقة حتى الامتلاء.", Emotion.Happy, Lang.Ar)
        h.startWith(BuiltInThemes.OBSIDIAN, rtl = true) { FloatingScene(h.session, dark = true, bubble = null, chat = true, tucked = false) }
        h.settle(1_200)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/luma-floating-ar-chat.png")
    }

    @Test fun bubble() {
        val h = LumaHarness(compose).also { harness = it }
        val bubble = Bubble(1, "البطارية 9٪. هل أفعّل وضع التوفير؟", Severity.High)
        h.startWith(BuiltInThemes.AURORA, rtl = true) { FloatingScene(h.session, dark = true, bubble = bubble, chat = false, tucked = false) }
        h.settle(1_200)
        h.drain()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/luma-floating-ar-bubble.png")
    }
}
