package com.aura.app

import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.assertIsSelected
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.test.performClick
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode

/** Starts the real activity with the real [AuraApp] graph and walks the five destinations. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class SmokeTest {
    @get:Rule val compose = createAndroidComposeRule<MainActivity>()

    private fun tab(label: String) = compose.onNode(hasText(label) and SemanticsMatcher.expectValue(SemanticsProperties.Role, Role.Tab))

    private fun settle(ms: Long = 600) {
        repeat((ms / 50).toInt()) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }
    }

    /** A fresh install opens on the welcome tour; skipping it reveals the shell underneath. */
    private fun skipOnboarding() {
        compose.onNodeWithText("Welcome to Aura").assertIsDisplayed()
        compose.onNodeWithText("Skip").performClick()
        settle(1200)
        compose.onNodeWithText("Welcome to Aura").assertDoesNotExist()
    }

    @Test fun launchesHomeAndMovesBetweenTheFiveDestinations() {
        // Aura's ambient clock animates while resumed, so the test drives time.
        compose.mainClock.autoAdvance = false
        settle(1500)
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-onboarding.png")
        skipOnboarding()
        tab("Home").assertIsSelected()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-home.png")

        tab("Library").performClick()
        settle(1200)
        tab("Library").assertIsSelected()
        compose.onNodeWithText("Search your apps").assertIsDisplayed()

        tab("Phone").performClick()
        settle(1200)
        tab("Phone").assertIsSelected()
        compose.onNodeWithText("Show your call history").assertIsDisplayed()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-phone.png")

        tab("Settings").performClick()
        settle(1200)
        tab("Settings").assertIsSelected()
        compose.onNodeWithText("Search settings").assertIsDisplayed()
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/shell-settings.png")

        tab("Home").performClick()
        settle(1200)
        tab("Home").assertIsSelected()
    }

    @Test fun backReturnsToHomeAndStaysThere() {
        compose.mainClock.autoAdvance = false
        settle(1500)
        skipOnboarding()
        tab("Files").performClick()
        settle(800)
        compose.activityRule.scenario.onActivity { it.onBackPressedDispatcher.onBackPressed() }
        settle(800)
        tab("Home").assertIsSelected()
        compose.activityRule.scenario.onActivity { it.onBackPressedDispatcher.onBackPressed() }
        settle(400)
        tab("Home").assertIsSelected()
        compose.onNodeWithText("Search apps, people and files").assertExists()
    }
}
