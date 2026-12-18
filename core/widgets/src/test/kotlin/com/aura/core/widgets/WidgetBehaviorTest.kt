package com.aura.core.widgets

import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performSemanticsAction
import androidx.compose.ui.test.performTextInput
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.printToString
import androidx.compose.ui.unit.dp
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.monitor.CoreSnapshot
import com.aura.core.monitor.CpuSnapshot
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import kotlin.test.assertEquals
import kotlin.test.assertTrue

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class WidgetBehaviorTest {
    @get:Rule val compose = createComposeRule()

    private fun show(env: WidgetEnvironment, content: @Composable () -> Unit) {
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(BuiltInThemes.pearl(), systemDark = false, reduceMotion = true) {
                CompositionLocalProvider(LocalWidgetEnvironment provides env) { Box(Modifier.size(360.dp, 240.dp)) { content() } }
            }
        }
        compose.mainClock.advanceTimeBy(500)
        compose.waitForIdle()
    }

    /** Delivers state writes made by input handlers, then lets the UI catch up. */
    private fun settle() {
        androidx.compose.runtime.snapshots.Snapshot.sendApplyNotifications()
        compose.mainClock.advanceTimeBy(300)
    }

    private fun layer(id: String, spec: WidgetSpec) = LayerSpec(id = id, name = id, kind = com.aura.core.model.scene.LayerKind.Widget, material = "widget", content = LayerContent.Widget(spec))

    @Test
    fun dockLaunchesTheTappedApp() {
        val env = FakeWidgetEnvironment()
        val spec = WidgetSpec(WidgetType.AppDock)
        show(env) { AppDockWidget(spec, layer("dock", spec)) }
        compose.onNodeWithContentDescription("Mail").performClick()
        compose.mainClock.advanceTimeBy(300)
        assertEquals(listOf("com.example.mail"), env.launched)
    }

    @Test
    fun noteIsEditedInPlaceAndSavedToTheWidgetOptions() {
        val env = FakeWidgetEnvironment()
        val spec = WidgetSpec(WidgetType.Notes)
        show(env) { NotesWidget(spec, layer("note-1", spec)) }
        compose.onNodeWithText("Tap to write a note").performClick()
        settle()
        compose.onNode(androidx.compose.ui.test.hasSetTextAction()).performTextInput("Buy oat milk")
        compose.onNodeWithText("Done").performClick()
        settle()
        assertEquals("Buy oat milk", env.savedOptions["note-1"]?.get("text"))
    }

    @Test
    fun notificationsAskForAccessInsteadOfShowingNothing() {
        val env = FakeWidgetEnvironment(grantAll = false)
        val spec = WidgetSpec(WidgetType.Notifications)
        show(env) { NotificationsWidget(spec, null) }
        compose.onNodeWithText("Allow notification access to see notifications here.").assertIsDisplayed()
        compose.onNodeWithText("Allow").assertIsDisplayed()
    }

    @Test
    fun cpuWidgetNeverInventsALoadValue() {
        val env = FakeWidgetEnvironment()
        val snap = env.performance.value!!
        // No load source and no frequency readings: the widget must say so.
        env.performance.value = snap.copy(cpu = CpuSnapshot(null, List(8) { CoreSnapshot(it, null, null, null, null, true) }, null, null))
        val spec = WidgetSpec(WidgetType.Performance, variant = "ring", options = mapOf("graph" to "cpu"))
        show(env) { PerformanceWidget(spec, null) }
        compose.onNodeWithText("CPU load needs Shizuku on this device").assertIsDisplayed()
        assertTrue(compose.onAllNodes(androidx.compose.ui.test.hasText("%", substring = true)).fetchSemanticsNodes().isEmpty())
    }

    @Test
    fun cpuWidgetLabelsFrequencyAsFrequencyWhenLoadIsUnavailable() {
        val env = FakeWidgetEnvironment()
        val snap = env.performance.value!!
        env.performance.value = snap.copy(cpu = CpuSnapshot(null, List(4) { CoreSnapshot(it, null, 1500f, 300f, 3000f, true) }, null, com.aura.core.monitor.Source.Sysfs))
        val spec = WidgetSpec(WidgetType.Performance, variant = "ring", options = mapOf("graph" to "cpu"))
        show(env) { PerformanceWidget(spec, null) }
        compose.onNodeWithText("CPU frequency").assertIsDisplayed()
        compose.onNodeWithText("1,500 MHz").assertIsDisplayed()
    }
}
