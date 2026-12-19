package com.aura.app

import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.unit.dp
import com.aura.app.shell.AuraNavBar
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.config.NavigationPrefs
import com.aura.core.model.theme.BuiltInThemes
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode

/** The navigation bar of every built-in theme, with Home and with Library selected. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class NavBarGalleryTest(private val themeId: String) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun params(): List<Array<Any>> = BuiltInThemes.all().map { arrayOf<Any>(it.id) }
    }

    @get:Rule val compose = createComposeRule()

    @Test fun render() {
        val theme = requireNotNull(BuiltInThemes.byId(themeId))
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(theme, systemDark = themeId != BuiltInThemes.PEARL && themeId != BuiltInThemes.ORGANIC) {
                AuraBackground(Modifier.fillMaxWidth().height(260.dp)) {
                    Column(Modifier.padding(top = 24.dp)) {
                        Box(Modifier.height(116.dp)) { AuraNavBar(AuraDestination.Home, {}, theme.nav, NavigationPrefs()) }
                        Box(Modifier.height(116.dp)) { AuraNavBar(AuraDestination.Library, {}, theme.nav, NavigationPrefs(showLabels = false)) }
                    }
                }
            }
        }
        repeat(16) { Snapshot.sendApplyNotifications(); compose.mainClock.advanceTimeBy(50) }
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/nav-${themeId.substringAfter('.')}.png")
    }
}
