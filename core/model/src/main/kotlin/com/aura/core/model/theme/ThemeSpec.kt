package com.aura.core.model.theme

import com.aura.core.model.scene.SceneSpec
import kotlinx.serialization.Serializable

enum class NavBarStyle { FloatingPill, Docked, Minimal, Orbital }

enum class NavIndicator { Glow, Pill, Dot, Underline }

@Serializable
data class NavStyleSpec(
    val style: NavBarStyle = NavBarStyle.FloatingPill,
    val indicator: NavIndicator = NavIndicator.Glow,
    val material: String = MaterialRoles.NAV,
    val height: Float = 68f,
    val cornerRadius: Float = 34f,
    val iconScale: Float = 1f,
)

/** Visual presentation of the home long-press menu (which items appear is a user preference). */
enum class MenuStyle { Orbit, Bloom, Stack, Arc, Bubbles, List }

@Serializable
data class MenuStyleSpec(
    val style: MenuStyle = MenuStyle.Bloom,
    val material: String = MaterialRoles.MENU,
    val animationSpeed: Float = 1f,
    val scale: Float = 1f,
    val dimBackdrop: Float = 0.25f,
    val showLabels: Boolean = true,
)

enum class CardArtStyle { Artwork, Glass, Minimal, Poster }

/**
 * A complete visual configuration: palettes, lighting, materials, motion, typography, shapes, the
 * page compositions and component styles. Saved, duplicated, exported and imported as one unit.
 */
@Serializable
data class ThemeSpec(
    val id: String,
    val name: String,
    val description: String = "",
    val author: String = "Aura",
    val builtIn: Boolean = false,
    /** Id of the theme this one was derived from (for "restore original"). */
    val baseId: String? = null,
    val revision: Int = 1,
    val mode: ModePreference = ModePreference.System,
    val light: Palette,
    val dark: Palette,
    val lighting: LightingSpec = LightingSpec(),
    val materials: Map<String, MaterialSpec> = emptyMap(),
    val motion: MotionSpec = MotionSpec(),
    val typography: TypographySpec = TypographySpec(),
    val shapes: ShapeDefaults = ShapeDefaults(),
    val scene: SceneSpec,
    val menu: MenuStyleSpec = MenuStyleSpec(),
    val nav: NavStyleSpec = NavStyleSpec(),
    val cardArt: CardArtStyle = CardArtStyle.Artwork,
    /** Show the system wallpaper behind Aura's layers instead of the theme's own backgrounds. */
    val useSystemWallpaper: Boolean = false,
) {
    fun palette(mode: ThemeMode): Palette = if (mode == ThemeMode.Dark) dark else light

    fun resolveMode(systemDark: Boolean): ThemeMode = when (mode) {
        ModePreference.Light -> ThemeMode.Light
        ModePreference.Dark -> ThemeMode.Dark
        ModePreference.System -> if (systemDark) ThemeMode.Dark else ThemeMode.Light
    }

    /** Material for a role, falling back to the card material, then to the default material. */
    fun material(role: String?): MaterialSpec =
        materials[role ?: MaterialRoles.CARD] ?: materials[MaterialRoles.CARD] ?: MaterialSpec()
}
