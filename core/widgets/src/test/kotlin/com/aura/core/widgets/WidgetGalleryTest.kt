package com.aura.core.widgets

import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onRoot
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ThemeSpec
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode

/** Renders every page of every built-in theme with live widgets fed by fixed sample data. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class WidgetGalleryTest(private val themeId: String, private val dark: Boolean) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-dark={1}")
        fun params(): List<Array<Any>> = BuiltInThemes.all().flatMap { listOf(arrayOf<Any>(it.id, false), arrayOf<Any>(it.id, true)) }
    }

    @get:Rule val compose = createComposeRule()
    private val spec: ThemeSpec get() = requireNotNull(BuiltInThemes.byId(themeId))

    @Test
    fun pages() {
        val env = FakeWidgetEnvironment()
        val mode = if (dark) "dark" else "light"
        val page = mutableIntStateOf(0)
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(spec, systemDark = dark, quality = RenderQuality.forProfile(PerformanceProfile.Ultra), reduceMotion = false) {
                CompositionLocalProvider(LocalWidgetEnvironment provides env) {
                    AuraBackground(Modifier.fillMaxSize()) {
                        SceneRenderer(spec.scene.pages[page.intValue], Modifier.fillMaxSize(), AuraSceneContent(null), dayPhase = if (dark) 0.92f else 0.45f)
                    }
                }
            }
        }
        for (i in spec.scene.pages.indices) {
            page.intValue = i
            // Artwork and the frosted backdrop are rendered off the main thread; let them land.
            repeat(60) {
                compose.mainClock.advanceTimeBy(64)
                Thread.sleep(30)
            }
            compose.onRoot().captureRoboImage("build/outputs/roborazzi/widgets-$themeId-p$i-$mode.png")
        }
    }
}
