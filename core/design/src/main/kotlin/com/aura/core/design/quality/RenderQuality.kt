package com.aura.core.design.quality

import androidx.compose.runtime.Immutable
import com.aura.core.artwork.ArtQuality
import com.aura.core.model.config.PerformancePrefs
import com.aura.core.model.config.PerformanceProfile

enum class AmbientLevel { Off, Low, Full }

/** Mirrors `PowerManager.THERMAL_STATUS_*` without depending on Android. */
enum class ThermalLevel { None, Light, Moderate, Severe, Critical, Emergency, Shutdown }

/**
 * What the renderer is allowed to spend, derived from the user's performance profile, the device's
 * thermal state, battery saver and the API level. Every expensive visual feature checks this.
 */
@Immutable
data class RenderQuality(
    val profile: PerformanceProfile,
    val blur: Boolean,
    val shaders: Boolean,
    val parallax: Boolean,
    val ambient: AmbientLevel,
    /** Particle density multiplier (0 = none). */
    val particles: Float,
    /** Preferred refresh rate; 0 = let the system adapt. */
    val maxFps: Int,
    val art: ArtQuality,
    /** True when heat or battery saver lowered the profile the user chose. */
    val downgraded: Boolean = false,
) {
    companion object {
        fun forProfile(profile: PerformanceProfile, api: Int = 36): RenderQuality = when (profile) {
            PerformanceProfile.Economy -> RenderQuality(profile, blur = false, shaders = false, parallax = false, ambient = AmbientLevel.Off, particles = 0f, maxFps = 60, art = ArtQuality.Low)
            PerformanceProfile.Balanced -> RenderQuality(profile, blur = api >= 31, shaders = api >= 33, parallax = true, ambient = AmbientLevel.Low, particles = 0.5f, maxFps = 0, art = ArtQuality.Medium)
            PerformanceProfile.Ultra -> RenderQuality(profile, blur = api >= 31, shaders = api >= 33, parallax = true, ambient = AmbientLevel.Full, particles = 1f, maxFps = 120, art = ArtQuality.High)
        }

        val Default = forProfile(PerformanceProfile.Balanced)

        fun effectiveProfile(chosen: PerformanceProfile, thermalAware: Boolean, thermal: ThermalLevel, powerSave: Boolean): PerformanceProfile {
            var p = chosen
            if (thermalAware) {
                p = when {
                    thermal >= ThermalLevel.Severe -> PerformanceProfile.Economy
                    thermal == ThermalLevel.Moderate -> PerformanceProfile.entries[(p.ordinal - 1).coerceAtLeast(0)]
                    else -> p
                }
            }
            if (powerSave && p == PerformanceProfile.Ultra) p = PerformanceProfile.Balanced
            return p
        }

        fun resolve(prefs: PerformancePrefs, thermal: ThermalLevel, powerSave: Boolean, api: Int): RenderQuality {
            val p = effectiveProfile(prefs.profile, prefs.thermalAware, thermal, powerSave)
            val base = forProfile(p, api)
            return base.copy(
                blur = (prefs.blurOverride ?: base.blur) && api >= 31,
                shaders = (prefs.shaderOverride ?: base.shaders) && api >= 33,
                parallax = prefs.parallaxOverride ?: base.parallax,
                downgraded = p != prefs.profile,
            )
        }
    }
}
