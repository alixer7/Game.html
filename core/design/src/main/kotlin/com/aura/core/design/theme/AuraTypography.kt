package com.aura.core.design.theme

import android.graphics.Typeface
import androidx.compose.runtime.Immutable
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import com.aura.core.model.theme.FontChoice
import com.aura.core.model.theme.TypographySpec

@Immutable
data class AuraTypography(
    val display: TextStyle,
    val headline: TextStyle,
    val title: TextStyle,
    val body: TextStyle,
    val bodySmall: TextStyle,
    val label: TextStyle,
    val caption: TextStyle,
    val clock: TextStyle,
    val mono: TextStyle,
) {
    fun material3(): androidx.compose.material3.Typography = androidx.compose.material3.Typography(
        displayLarge = display, displayMedium = display.copy(fontSize = display.fontSize * 0.85f), displaySmall = headline,
        headlineLarge = headline, headlineMedium = headline.copy(fontSize = headline.fontSize * 0.9f), headlineSmall = title,
        titleLarge = title, titleMedium = title.copy(fontSize = title.fontSize * 0.88f), titleSmall = label,
        bodyLarge = body, bodyMedium = bodySmall, bodySmall = caption,
        labelLarge = label, labelMedium = label.copy(fontSize = label.fontSize * 0.92f), labelSmall = caption,
    )

    companion object {
        fun family(choice: FontChoice): FontFamily = when (choice) {
            FontChoice.System -> FontFamily.Default
            FontChoice.Rounded -> AuraFonts.rounded
            FontChoice.Serif -> FontFamily.Serif
            FontChoice.Mono -> FontFamily.Monospace
            FontChoice.Condensed -> FontFamily(Typeface.create("sans-serif-condensed", Typeface.NORMAL))
            FontChoice.Display -> AuraFonts.display
        }

        fun from(spec: TypographySpec, colors: AuraColors): AuraTypography {
            val s = spec.scale.coerceIn(0.8f, 1.4f)
            val body = family(spec.family)
            val heading = FontWeight(spec.headingWeight.coerceIn(100, 900))
            val regular = FontWeight(spec.bodyWeight.coerceIn(100, 900))
            val ls = spec.letterSpacing.coerceIn(-0.05f, 0.2f).em
            fun st(size: Float, weight: FontWeight, family: FontFamily = body, line: Float = 1.25f, color: androidx.compose.ui.graphics.Color = colors.onBackground) =
                TextStyle(fontFamily = family, fontWeight = weight, fontSize = (size * s).sp, lineHeight = (size * s * line).sp, letterSpacing = ls, color = color)
            return AuraTypography(
                display = st(40f, FontWeight(spec.clockWeight.coerceIn(100, 900)), family(spec.clockFamily), 1.1f),
                headline = st(28f, heading, line = 1.15f),
                title = st(19f, heading),
                body = st(16f, regular, line = 1.4f),
                bodySmall = st(14f, regular, line = 1.4f),
                label = st(13.5f, FontWeight.Medium),
                caption = st(12f, regular, color = colors.onSurfaceMuted),
                clock = st(72f, FontWeight(spec.clockWeight.coerceIn(100, 900)), family(spec.clockFamily), 1f),
                mono = st(13f, regular, FontFamily.Monospace),
            )
        }
    }
}
