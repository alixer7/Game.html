package com.aura.core.design

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onRoot
import androidx.compose.ui.unit.dp
import com.aura.core.design.charts.BarSegment
import com.aura.core.design.charts.ChartSeries
import com.aura.core.design.charts.LineChart
import com.aura.core.design.charts.StackedBar
import com.aura.core.design.components.AuraBackground
import com.aura.core.design.components.AuraButton
import com.aura.core.design.components.AuraButtonStyle
import com.aura.core.design.components.AuraCard
import com.aura.core.design.components.AuraChip
import com.aura.core.design.components.AuraSearchBar
import com.aura.core.design.components.AuraSegmented
import com.aura.core.design.components.AuraSlider
import com.aura.core.design.components.AuraToggle
import com.aura.core.design.components.IconBadge
import com.aura.core.design.components.LinearMeter
import com.aura.core.design.components.ProgressRing
import com.aura.core.design.components.StatusPill
import com.aura.core.design.icons.AuraIcons
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.scene.SceneRenderer
import com.aura.core.design.theme.Aura
import com.aura.core.design.theme.AuraTheme
import com.aura.core.model.config.PerformanceProfile
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.MaterialRoles
import com.aura.core.model.theme.ThemeSpec
import com.github.takahirom.roborazzi.captureRoboImage
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.math.sin

/**
 * Renders every built-in theme through the real compositor, materials and components with the
 * platform's native graphics (Robolectric native mode), and saves the frames for review.
 */
@RunWith(ParameterizedRobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "w384dp-h832dp-xhdpi")
class ThemeGalleryTest(private val themeId: String, private val dark: Boolean) {
    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}-dark={1}")
        fun params(): List<Array<Any>> = BuiltInThemes.all().flatMap { listOf(arrayOf<Any>(it.id, false), arrayOf<Any>(it.id, true)) }
    }

    @get:Rule val compose = createComposeRule()

    private val spec: ThemeSpec get() = requireNotNull(BuiltInThemes.byId(themeId))
    private val suffix get() = if (dark) "dark" else "light"

    private fun render(name: String, content: @Composable () -> Unit) {
        compose.mainClock.autoAdvance = false
        compose.setContent {
            AuraTheme(spec, systemDark = dark, quality = RenderQuality.forProfile(PerformanceProfile.Ultra), reduceMotion = false) { content() }
        }
        // Artwork and the frosted backdrop are rendered off the main thread; let them land.
        repeat(60) {
            compose.mainClock.advanceTimeBy(64)
            Thread.sleep(30)
        }
        compose.onRoot().captureRoboImage("build/outputs/roborazzi/$name.png")
    }

    @Test
    fun home() = render("home-$themeId-$suffix") {
        AuraBackground(Modifier.fillMaxSize()) {
            SceneRenderer(spec.scene.pages[spec.scene.homePage], Modifier.fillMaxSize(), dayPhase = if (dark) 0.92f else 0.45f)
        }
    }

    @Test
    fun components() = render("components-$themeId-$suffix") {
        val c = Aura.colors
        AuraBackground(Modifier.fillMaxSize()) {
            Column(Modifier.fillMaxSize().padding(20.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
                Spacer(Modifier.height(18.dp))
                Text(spec.name, style = Aura.typography.display)
                AuraSearchBar("", {}, placeholder = "Search apps, files, contacts")
                AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.WIDGET) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        ProgressRing(0.68f, size = 84.dp, color = c.cyan, secondColor = c.violet) { Text("68%", style = Aura.typography.title) }
                        Spacer(Modifier.width(16.dp))
                        Column(Modifier.weight(1f)) {
                            Text("Battery", style = Aura.typography.title)
                            Text("Charging · 31.4 °C", style = Aura.typography.bodySmall.copy(color = c.onSurfaceMuted))
                            Spacer(Modifier.height(8.dp))
                            LinearMeter(0.68f, color = c.emerald, secondColor = c.cyan)
                        }
                    }
                }
                AuraCard(Modifier.fillMaxWidth().height(150.dp), role = MaterialRoles.CARD) {
                    Column {
                        Text("CPU", style = Aura.typography.title)
                        val v = FloatArray(40) { i -> if (i in 14..16) Float.NaN else (40f + 25f * sin(i / 4f) + (i % 5) * 3f) }
                        LineChart(listOf(ChartSeries(v, c.primary)), Modifier.fillMaxWidth().height(100.dp), yMax = 100f)
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    AuraChip("Cards", true, {}, icon = AuraIcons.ViewCards)
                    AuraChip("List", false, {}, icon = AuraIcons.ViewList)
                    StatusPill("Granted", c.success, icon = AuraIcons.Check)
                }
                AuraSegmented(listOf("Economy", "Balanced", "Ultra"), 2, {})
                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconBadge(AuraIcons.Wifi, c.blue)
                    Spacer(Modifier.width(12.dp))
                    AuraSlider(0.6f, {}, Modifier.weight(1f))
                    Spacer(Modifier.width(12.dp))
                    AuraToggle(true, {})
                }
                AuraCard(Modifier.fillMaxWidth(), role = MaterialRoles.PANEL) {
                    StackedBar(
                        listOf(BarSegment(42f, c.cyan, "Media"), BarSegment(23f, c.violet, "Apps"), BarSegment(12f, c.rose, "Documents"), BarSegment(8f, c.warm, "Other")),
                        total = 128f, valueLabel = { "${it.toInt()} GB" },
                    )
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    AuraButton("Allow", {}, icon = AuraIcons.Shield)
                    AuraButton("Later", {}, style = AuraButtonStyle.Tonal)
                }
            }
        }
    }
}
