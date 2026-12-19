package com.aura.feature.comms

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.hasSetTextAction
import androidx.compose.ui.test.junit4.ComposeContentTestRule
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.comms.ActiveCall
import com.aura.core.comms.AudioRoute
import com.aura.core.comms.CallAudio
import com.aura.core.comms.CallCommand
import com.aura.core.comms.CallState
import com.aura.core.comms.ContactDraft
import com.aura.core.comms.ContactPhone
import com.aura.core.comms.PhoneKind
import com.aura.core.data.ConfigStore
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.CommsPrefs
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.captureRoboImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertTrue

private fun ComposeContentTestRule.settle(ms: Long = 400) {
    repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); mainClock.advanceTimeBy(50) }
}

/** A Phone & Messages screen over the in-memory phone. */
private class CommsHarness(private val compose: ComposeContentTestRule, private val tmp: TemporaryFolder, private val scope: CoroutineScope) {
    lateinit var host: FakeCommsHost
    lateinit var controller: CommsController

    fun start(themeId: String, prefs: CommsPrefs = CommsPrefs(), full: Boolean = true, argument: String? = null, photos: Boolean = true, rtl: Boolean = false): CommsController {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        host = FakeCommsHost(full, drawPhotos = photos)
        val store = ConfigStore(tmp.newFolder("config"), scope, defaults = { AuraConfig(theme = theme, comms = prefs) })
        controller = CommsController(store, host, scope)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                // Library test manifests do not declare supportsRtl, so right-to-left is set explicitly.
                CompositionLocalProvider(LocalCommsHost provides host, LocalLayoutDirection provides if (rtl) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                    AuraBackground(Modifier.fillMaxSize()) { CommsScreen(controller, Modifier.fillMaxSize(), bottomInset = 80.dp, argument = argument) }
                }
            }
        }
        settleIo()
        return controller
    }

    /** Lets loads on background dispatchers finish while the UI clock advances. */
    fun settleIo(rounds: Int = 6) = repeat(rounds) { Thread.sleep(40); compose.settle(200) }
}

@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class CommsScreenTest {
    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun callHistoryAndDialPadPlaceACallOnlyWhenCallIsPressed() {
        val h = CommsHarness(compose, tmp, scope)
        h.start(BuiltInThemes.OBSIDIAN)
        compose.onNodeWithText("Ben Carter").assertExists()
        compose.onNodeWithContentDescription("Dial pad").performClick(); h.settleIo(3)
        listOf("5", "5", "5", "0").forEach { compose.onNodeWithContentDescription(it).performClick() }
        h.settleIo(2)
        assertEquals("5550", h.controller.dial.value)
        assertTrue(h.host.placedCalls.isEmpty())
        compose.onNodeWithContentDescription("Call").performClick(); h.settleIo(2)
        assertEquals(listOf("5550"), h.host.placedCalls)
    }

    @Test fun aConversationOpensAndSendsWhatWasTyped() {
        val h = CommsHarness(compose, tmp, scope)
        h.start(BuiltInThemes.PEARL)
        compose.onNodeWithText("Messages").performClick(); h.settleIo(3)
        compose.onNodeWithText("Amira Haddad").performClick(); h.settleIo()
        compose.onNodeWithText("The installation is glowing ✨").assertExists()
        compose.onNode(hasSetTextAction()).performTextInput("See you there")
        h.settleIo(2)
        compose.onNodeWithContentDescription("Send").performClick(); h.settleIo()
        assertEquals("See you there", h.host.sent.single().second)
        assertEquals(listOf("+971501234567"), h.host.sent.single().first)
    }

    @Test fun withoutPermissionItAsksInsteadOfReading() {
        val h = CommsHarness(compose, tmp, scope)
        h.start(BuiltInThemes.PEARL, full = false)
        compose.onNodeWithText("Show your call history").assertExists()
        compose.onNodeWithText("Allow").performClick()
        assertEquals(listOf(CommsNeed.CallLog), h.host.requests)
    }

    @Test fun deletingAContactAsksFirst() {
        val h = CommsHarness(compose, tmp, scope)
        h.start(BuiltInThemes.OBSIDIAN, argument = "contact:5"); h.settleIo()
        compose.onAllNodesWithText("Emma Rossi").onFirst().assertExists()
        compose.onNodeWithContentDescription("More options").performClick(); h.settleIo(2)
        compose.onNodeWithText("Delete contact").performClick(); h.settleIo(2)
        assertTrue(h.host.contactList.any { it.id == 5L }, "nothing is deleted before confirming")
        compose.onNodeWithText("Delete").performClick(); h.settleIo()
        assertTrue(h.host.contactList.none { it.id == 5L })
    }
}

@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class CommsGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("calls", BuiltInThemes.OBSIDIAN),
            arrayOf("dialpad", BuiltInThemes.AURORA),
            arrayOf("messages", BuiltInThemes.PEARL),
            arrayOf("thread", BuiltInThemes.CRYSTAL),
            arrayOf("new-message", BuiltInThemes.ORGANIC),
            arrayOf("contacts", BuiltInThemes.ORGANIC),
            arrayOf("favorites", BuiltInThemes.LIVING_WORLD),
            arrayOf("contact", BuiltInThemes.OBSIDIAN),
            arrayOf("contact-edit", BuiltInThemes.PEARL),
            arrayOf("call-detail", BuiltInThemes.AURORA),
            arrayOf("no-access", BuiltInThemes.PEARL),
        )
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun render() {
        val h = CommsHarness(compose, tmp, scope)
        when (name) {
            "calls" -> h.start(themeId)
            "dialpad" -> h.start(themeId, argument = "dialer:0501")
            "messages" -> h.start(themeId, argument = "messages")
            "thread" -> h.start(themeId, argument = "thread:10")
            "new-message" -> {
                val c = h.start(themeId, argument = "messages")
                c.newMessage(listOf("+14155550123"), "Dinner at 8? I booked the place by the river")
            }
            "contacts" -> h.start(themeId, argument = "contacts")
            "favorites" -> h.start(themeId, argument = "favorites")
            "contact" -> h.start(themeId, argument = "contact:1")
            "contact-edit" -> {
                val c = h.start(themeId, argument = "contacts")
                c.push(CommsPage.ContactEdit(ContactDraft(name = "Nora Lane", phones = listOf(ContactPhone("+15551230000"), ContactPhone("+15559870000", PhoneKind.Work)), organization = "Lighthouse Labs")))
            }
            "call-detail" -> {
                val c = h.start(themeId)
                c.openCallDetail("+14155550123")
            }
            "no-access" -> h.start(themeId, full = false, argument = "messages")
        }
        h.settleIo(4)
        compose.settle(800)
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/comms-$name-${themeId.substringAfter('.')}.png")
    }
}

/** Arabic, right-to-left: tabs, rows, bubbles and the dial pad's Arabic letters mirror correctly. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "ar-w384dp-h832dp-xhdpi")
class CommsArabicGalleryTest(private val name: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = listOf(arrayOf("calls"), arrayOf("dialpad"), arrayOf("thread"))
    }

    @get:Rule val compose = createComposeRule()
    @get:Rule val tmp = TemporaryFolder()
    private val scope = CoroutineScope(SupervisorJob())
    @After fun tearDown() = scope.cancel()

    @Test fun render() {
        val h = CommsHarness(compose, tmp, scope)
        when (name) {
            "calls" -> h.start(BuiltInThemes.AURORA, rtl = true)
            "dialpad" -> h.start(BuiltInThemes.OBSIDIAN, argument = "dialer:", rtl = true)
            "thread" -> h.start(BuiltInThemes.PEARL, argument = "thread:10", rtl = true)
        }
        h.settleIo(4)
        compose.settle(800)
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/comms-ar-$name.png")
    }
}

/** The call screen in its main states. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class InCallGalleryTest(private val name: String, private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-{1}")
        fun params(): List<Array<Any>> = listOf(
            arrayOf("ringing", BuiltInThemes.OBSIDIAN),
            arrayOf("active", BuiltInThemes.AURORA),
            arrayOf("held", BuiltInThemes.PEARL),
        )
    }

    @get:Rule val compose = createComposeRule()

    @Test fun render() {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        val host = FakeCommsHost(drawPhotos = true)
        val now = System.currentTimeMillis()
        host.callsState.value = when (name) {
            "ringing" -> listOf(ActiveCall("1", "+971501234567", "Amira Haddad", "photo://1", CallState.Ringing))
            "active" -> listOf(ActiveCall("1", "+14155550123", "Ben Carter", null, CallState.Active, connectedAt = now - 192_000, canHold = true))
            else -> listOf(
                ActiveCall("2", "+33612345678", "Chloé Martin", "photo://3", CallState.Active, connectedAt = now - 45_000, canHold = true, canSwap = true),
                ActiveCall("1", "+14155550123", "Ben Carter", null, CallState.Holding, connectedAt = now - 400_000, canHold = true),
            )
        }
        host.audioState.value = CallAudio(muted = name == "active", route = if (name == "held") AudioRoute.Speaker else AudioRoute.Earpiece)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL, quality = RenderQuality.forProfile(PerformanceProfile.Balanced), reduceMotion = false) {
                CompositionLocalProvider(LocalCommsHost provides host) {
                    val calls by host.calls.collectAsState()
                    val audio by host.audio.collectAsState()
                    InCallScreen(calls, audio, host::callCommand, onAddCall = {}, Modifier.fillMaxSize())
                }
            }
        }
        repeat(4) { Thread.sleep(40); compose.settle(200) }
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/incall-$name-${themeId.substringAfter('.')}.png")
        if (name == "ringing") {
            compose.onNodeWithContentDescription("Answer").performClick()
            assertEquals<Pair<String?, CallCommand>>("1" to CallCommand.Answer, host.commands.single())
        }
    }
}

