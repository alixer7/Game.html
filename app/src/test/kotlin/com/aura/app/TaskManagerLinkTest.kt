package com.aura.app

import android.content.Context
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.test.junit4.createEmptyComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import androidx.test.core.app.ActivityScenario
import androidx.test.core.app.ApplicationProvider
import com.aura.core.model.action.AuraDestination
import com.aura.core.system.AuraLinks
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals

/**
 * An alert notification's link opens the real Task Manager (with the real Android host) on the
 * page it names, and Back walks out of it again.
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class TaskManagerLinkTest {
    @get:Rule val compose = createEmptyComposeRule()

    private fun settle(ms: Long = 600) {
        repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }
    }

    @Test fun anAlertLinkOpensTheTaskManagerOnTheNamedPage() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val link = AuraLinks.intent(context, AuraDestination.TaskManager, "performance:memory")
        // The manifest routes the link to the launcher activity.
        assertEquals(MainActivity::class.java.name, context.packageManager.resolveActivity(link, 0)?.activityInfo?.name)

        ActivityScenario.launch<MainActivity>(link.setClass(context, MainActivity::class.java)).use { scenario ->
            compose.mainClock.autoAdvance = false
            settle(1500)
            // A fresh install shows the welcome tour above everything; the page waits beneath it.
            compose.onNodeWithText("Skip").performClick()
            settle(1500)
            compose.onNodeWithText("Memory").assertExists()
            compose.onNodeWithText("Live").assertExists()
            compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-taskmanager-memory.png")

            compose.onAllNodesWithContentDescription("Back").onFirst().performClick()
            settle(1200)
            compose.onNodeWithText("Task Manager").assertExists()
            compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-taskmanager.png")

            scenario.onActivity { it.onBackPressedDispatcher.onBackPressed() }
            settle(1200)
            compose.onNodeWithText("Task Manager").assertDoesNotExist()
            compose.onNodeWithText("Search apps, people and files").assertExists()
        }
    }
}
