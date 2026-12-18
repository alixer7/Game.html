package com.aura.core.design.theme

import android.provider.Settings
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.Stable
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.platform.LocalContext
import com.aura.core.artwork.ArtPalette
import com.aura.core.design.motion.AuraMotion
import com.aura.core.design.motion.LocalAmbientTime
import com.aura.core.design.motion.rememberAmbientTime
import com.aura.core.design.quality.AmbientLevel
import com.aura.core.model.theme.MotionCategory
import com.aura.core.design.quality.RenderQuality
import com.aura.core.design.shape.toShape
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.LightingSpec
import com.aura.core.model.theme.MaterialSpec
import com.aura.core.model.theme.Palette
import com.aura.core.model.theme.ShapeSpec
import com.aura.core.model.theme.ThemeMode
import com.aura.core.model.theme.ThemeSpec

/** A palette resolved to Compose colours (neon roles carry the Lighting Studio adjustments). */
@Immutable
data class AuraColors(
    val isDark: Boolean,
    val background: Color,
    val backgroundAlt: Color,
    val surface: Color,
    val surfaceElevated: Color,
    val onBackground: Color,
    val onSurface: Color,
    val onSurfaceMuted: Color,
    val outline: Color,
    val primary: Color,
    val secondary: Color,
    val tertiary: Color,
    val cyan: Color,
    val blue: Color,
    val violet: Color,
    val emerald: Color,
    val rose: Color,
    val warm: Color,
    val success: Color,
    val warning: Color,
    val danger: Color,
) {
    val neon: List<Color> get() = listOf(cyan, blue, violet, emerald, rose, warm)

    /** Readable content colour on top of [color]. */
    fun contentOn(color: Color): Color = if (color.luminance() > 0.42f) Color(0xFF0A0B10) else Color.White

    companion object {
        fun from(palette: Palette, lighting: LightingSpec): AuraColors {
            fun r(role: ColorRole) = Color(palette.resolve(ColorRef.of(role), lighting).argb)
            return AuraColors(
                isDark = palette.isDark,
                background = r(ColorRole.Background), backgroundAlt = r(ColorRole.BackgroundAlt),
                surface = r(ColorRole.Surface), surfaceElevated = r(ColorRole.SurfaceElevated),
                onBackground = r(ColorRole.OnBackground), onSurface = r(ColorRole.OnSurface),
                onSurfaceMuted = r(ColorRole.OnSurfaceMuted), outline = r(ColorRole.Outline),
                primary = r(ColorRole.Primary), secondary = r(ColorRole.Secondary), tertiary = r(ColorRole.Tertiary),
                cyan = r(ColorRole.Cyan), blue = r(ColorRole.Blue), violet = r(ColorRole.Violet),
                emerald = r(ColorRole.Emerald), rose = r(ColorRole.Rose), warm = r(ColorRole.Warm),
                success = r(ColorRole.Success), warning = r(ColorRole.Warning), danger = r(ColorRole.Danger),
            )
        }
    }
}

/** Everything a composable needs to draw in the current theme. */
@Stable
class AuraThemeState(
    val spec: ThemeSpec,
    val mode: ThemeMode,
    val palette: Palette,
    val colors: AuraColors,
    val quality: RenderQuality,
    val motion: AuraMotion,
    val typography: AuraTypography,
) {
    val lighting: LightingSpec get() = spec.lighting
    val isDark: Boolean get() = colors.isDark

    fun color(ref: ColorRef): Color = Color(palette.resolve(ref, spec.lighting).argb)
    fun argb(ref: ColorRef): Int = palette.resolve(ref, spec.lighting).argb
    fun material(role: String?): MaterialSpec = spec.material(role)

    val cardShape: Shape by lazy { spec.shapes.card.toShape() }
    val widgetShape: Shape by lazy { spec.shapes.widget.toShape() }
    val buttonShape: Shape by lazy { spec.shapes.button.toShape() }
    val chipShape: Shape by lazy { spec.shapes.chip.toShape() }
    val sheetShape: Shape by lazy { spec.shapes.sheet.toShape() }
    val dialogShape: Shape by lazy { spec.shapes.dialog.toShape() }
    val iconShape: Shape by lazy { spec.shapes.icon.toShape() }
    fun shape(s: ShapeSpec?): Shape = s?.toShape() ?: cardShape

    val artPalette: ArtPalette by lazy {
        ArtPalette(palette.background.argb, palette.surface.argb, palette.onBackground.argb, palette.neon.all().map { it.argb }, palette.isDark)
    }
}

val LocalAuraTheme = staticCompositionLocalOf<AuraThemeState> { error("AuraTheme is not provided") }

/** Shorthand accessors for the current theme. */
object Aura {
    val theme: AuraThemeState @Composable @ReadOnlyComposable get() = LocalAuraTheme.current
    val colors: AuraColors @Composable @ReadOnlyComposable get() = LocalAuraTheme.current.colors
    val typography: AuraTypography @Composable @ReadOnlyComposable get() = LocalAuraTheme.current.typography
    val motion: AuraMotion @Composable @ReadOnlyComposable get() = LocalAuraTheme.current.motion
    val quality: RenderQuality @Composable @ReadOnlyComposable get() = LocalAuraTheme.current.quality
}

/** True when the system asks for no animations (developer option or accessibility "remove animations"). */
@Composable
fun systemAnimatorScale(): Float {
    val context = LocalContext.current
    return remember(context) {
        runCatching { Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) }.getOrDefault(1f)
    }
}

@Composable
fun AuraTheme(
    spec: ThemeSpec,
    systemDark: Boolean = isSystemInDarkTheme(),
    quality: RenderQuality = RenderQuality.Default,
    reduceMotion: Boolean? = null,
    content: @Composable () -> Unit,
) {
    val animatorScale = systemAnimatorScale()
    val state = remember(spec, systemDark, quality, reduceMotion, animatorScale) {
        val mode = spec.resolveMode(systemDark)
        val palette = spec.palette(mode)
        val colors = AuraColors.from(palette, spec.lighting)
        val reduce = when (spec.motion.reduceMotion) {
            com.aura.core.model.theme.ReduceMotionMode.On -> true
            com.aura.core.model.theme.ReduceMotionMode.Off -> false
            com.aura.core.model.theme.ReduceMotionMode.FollowSystem -> reduceMotion ?: (animatorScale == 0f)
        }
        AuraThemeState(
            spec = spec, mode = mode, palette = palette, colors = colors, quality = quality,
            motion = AuraMotion(spec.motion, reduce, if (animatorScale <= 0f) 1f else animatorScale),
            typography = AuraTypography.from(spec.typography, colors),
        )
    }
    val c = state.colors
    val scheme = if (c.isDark) {
        darkColorScheme(
            primary = c.primary, onPrimary = c.contentOn(c.primary), secondary = c.secondary, onSecondary = c.contentOn(c.secondary),
            tertiary = c.tertiary, background = c.background, onBackground = c.onBackground, surface = c.surface, onSurface = c.onSurface,
            surfaceVariant = c.surfaceElevated, onSurfaceVariant = c.onSurfaceMuted, outline = c.outline, error = c.danger,
            surfaceContainer = c.surfaceElevated, surfaceContainerHigh = c.surfaceElevated, surfaceContainerHighest = c.surfaceElevated,
        )
    } else {
        lightColorScheme(
            primary = c.primary, onPrimary = c.contentOn(c.primary), secondary = c.secondary, onSecondary = c.contentOn(c.secondary),
            tertiary = c.tertiary, background = c.background, onBackground = c.onBackground, surface = c.surface, onSurface = c.onSurface,
            surfaceVariant = c.surfaceElevated, onSurfaceVariant = c.onSurfaceMuted, outline = c.outline, error = c.danger,
            surfaceContainer = c.surfaceElevated, surfaceContainerHigh = c.surfaceElevated, surfaceContainerHighest = c.surfaceElevated,
        )
    }
    // One ambient clock per themed tree; it stops when the host pauses or motion is reduced.
    val ambient = rememberAmbientTime(if (state.motion.enabled(MotionCategory.Ambient)) quality.ambient else AmbientLevel.Off)
    CompositionLocalProvider(LocalAuraTheme provides state, LocalAmbientTime provides ambient) {
        MaterialTheme(colorScheme = scheme, typography = state.typography.material3()) {
            CompositionLocalProvider(
                androidx.compose.foundation.text.selection.LocalTextSelectionColors provides androidx.compose.foundation.text.selection.TextSelectionColors(c.primary, c.primary.copy(alpha = 0.35f)),
                content = content,
            )
        }
    }
}
