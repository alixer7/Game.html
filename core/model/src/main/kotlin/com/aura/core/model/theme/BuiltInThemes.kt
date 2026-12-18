package com.aura.core.model.theme

import com.aura.core.model.action.AuraAction
import com.aura.core.model.action.AuraDestination
import com.aura.core.model.color.ArgbColor
import com.aura.core.model.scene.Anchor
import com.aura.core.model.scene.AnimationKind
import com.aura.core.model.scene.EffectKind
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.InteractionSpec
import com.aura.core.model.scene.InteractiveRegion
import com.aura.core.model.scene.LayerAnimation
import com.aura.core.model.scene.LayerBlend
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.PressFeedback
import com.aura.core.model.scene.SceneSpec
import com.aura.core.model.scene.WidgetSpec
import com.aura.core.model.scene.WidgetType

/**
 * The six built-in themes. Each one is a different composition — page structure, layer stack,
 * materials, lighting, motion feel, shapes, menu and navigation styles — not just a recolour.
 * All artwork is procedural (named painters in `:core:design`), so themes need no bitmap assets.
 */
object BuiltInThemes {
    const val PEARL = "aura.pearl"
    const val OBSIDIAN = "aura.obsidian"
    const val AURORA = "aura.aurora"
    const val ORGANIC = "aura.organic"
    const val CRYSTAL = "aura.crystal"
    const val LIVING_WORLD = "aura.living_world"

    fun all(): List<ThemeSpec> = listOf(pearl(), obsidian(), aurora(), organic(), crystal(), livingWorld())

    fun byId(id: String): ThemeSpec? = when (id) {
        PEARL -> pearl()
        OBSIDIAN -> obsidian()
        AURORA -> aurora()
        ORGANIC -> organic()
        CRYSTAL -> crystal()
        LIVING_WORLD -> livingWorld()
        else -> null
    }

    fun default(): ThemeSpec = aurora()

    // ------------------------------------------------------------------------------------------
    // Layout helpers (page-width units; standard 6% margins and a 4% gutter)
    // ------------------------------------------------------------------------------------------

    private const val M = 0.06f
    private const val FULL = 0.88f
    private const val HALF = 0.42f
    private const val RIGHT = M + HALF + 0.04f

    private fun rgb(hex: Long) = ArgbColor.rgb(hex)
    private fun argb(hex: Long) = ArgbColor.argb(hex)

    private fun widget(
        id: String, type: WidgetType, frame: Frame, depth: Float = 10f,
        material: String? = MaterialRoles.WIDGET, variant: String = "default",
        options: Map<String, String> = emptyMap(), shape: ShapeSpec? = null, accent: ColorRef? = null,
        rotation: Float = 0f, parallax: Float = 0f, animation: LayerAnimation = LayerAnimation(),
        name: String = type.name,
    ) = LayerSpec(
        id = id, name = name, kind = LayerKind.Widget, frame = frame, depth = depth, rotation = rotation,
        material = material, clip = shape, parallax = parallax, animation = animation,
        content = LayerContent.Widget(WidgetSpec(type, variant, options, shape, accent)),
        interaction = InteractionSpec(tap = AuraAction.Expand, feedback = PressFeedback.Scale),
    )

    private fun art(
        id: String, painter: String, depth: Float, colors: List<ColorRef> = emptyList(),
        params: Map<String, Float> = emptyMap(), frame: Frame = Frame.FullPage, parallax: Float = 0f,
        animation: LayerAnimation = LayerAnimation(), blend: LayerBlend = LayerBlend.Normal,
        opacity: Float = 1f, seed: Int = 0, regions: List<InteractiveRegion> = emptyList(),
        rotation: Float = 0f, name: String = painter, clip: ShapeSpec? = null, material: String? = null,
    ) = LayerSpec(
        id = id, name = name, kind = if (depth <= -95f) LayerKind.Background else LayerKind.Artwork,
        frame = frame, depth = depth, parallax = parallax, animation = animation, blend = blend,
        opacity = opacity, rotation = rotation, clip = clip, material = material,
        content = LayerContent.Artwork(painter, params, colors, seed, regions),
        interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
    )

    private fun gradientBg(id: String, gradient: GradientSpec) = LayerSpec(
        id = id, name = "Background", kind = LayerKind.Background, depth = -100f,
        content = LayerContent.Gradient(gradient), interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
    )

    private fun effect(id: String, kind: EffectKind, color: ColorRef, depth: Float, density: Float = 1f, speed: Float = 1f, frame: Frame = Frame.FullPage, parallax: Float = 0.1f) = LayerSpec(
        id = id, name = kind.name, kind = LayerKind.Effect, frame = frame, depth = depth, parallax = parallax,
        content = LayerContent.Effect(kind, density, color, speed),
        interaction = InteractionSpec(feedback = PressFeedback.None, haptic = false),
    )

    private fun anim(kind: AnimationKind, amplitude: Float = 1f, period: Float = 10f, phase: Float = 0f) =
        LayerAnimation(kind, amplitude, period, phase)

    private fun glass(
        opacity: Float, blur: Float, tintStrength: Float, reflection: Float, highlight: Float,
        border: BorderSpec, glow: GlowSpec = GlowSpec(), shadow: ShadowSpec = ShadowSpec(), refraction: Float = 0f,
        roughness: Float = 0.1f, kind: MaterialKind = MaterialKind.FrostedGlass, tint: ColorRef = ColorRef.Surface,
    ) = MaterialSpec(kind, opacity, blur, tint, tintStrength, reflection, roughness, refraction, highlight, border, shadow, glow)

    private fun materials(card: MaterialSpec, overrides: Map<String, MaterialSpec> = emptyMap()): Map<String, MaterialSpec> {
        val base = MaterialRoles.ALL.associateWith { card }
        return base + overrides
    }

    // ------------------------------------------------------------------------------------------
    // Aura Pearl — refined white and pearl surfaces with subtle neon illumination
    // ------------------------------------------------------------------------------------------

    fun pearl(): ThemeSpec {
        val light = Palette(
            background = rgb(0xFBFAFD), backgroundAlt = rgb(0xF0ECF8), surface = rgb(0xFFFFFF), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x1B1A23), onSurface = rgb(0x1E1D27), onSurfaceMuted = rgb(0x6C687A), outline = argb(0x1F1B1A23),
            neon = NeonSet(rgb(0x00B8CF), rgb(0x3A6BFF), rgb(0x8B5CF6), rgb(0x12B886), rgb(0xEE4B8E), rgb(0xFF9F43)),
            primary = NeonRole.Cyan, secondary = NeonRole.Violet, tertiary = NeonRole.Rose,
        )
        val dark = Palette(
            background = rgb(0x111016), backgroundAlt = rgb(0x1A1824), surface = rgb(0x1D1C26), surfaceElevated = rgb(0x262533),
            onBackground = rgb(0xF5F3FB), onSurface = rgb(0xF1EFF8), onSurfaceMuted = rgb(0xA19DB2), outline = argb(0x29FFFFFF),
            neon = NeonSet(rgb(0x4FE3F2), rgb(0x6B8FFF), rgb(0xB18CFF), rgb(0x3FE0AE), rgb(0xFF6FB0), rgb(0xFFB866)),
        )
        val pearlCard = MaterialSpec(
            kind = MaterialKind.Pearl, opacity = 0.92f, blur = 0f, tint = ColorRef.Surface, tintStrength = 0.9f,
            reflection = 0.6f, roughness = 0.04f, highlight = 0.75f,
            border = BorderSpec(1f, "#FFFFFFFF".c, lit = true, opacity = 0.9f),
            shadow = ShadowSpec(18f, "#242D2A40".c, offsetY = 8f, softness = 1.5f),
            glow = GlowSpec(true, "primary@0.6".c, radius = 22f, intensity = 0.22f),
        )
        val bg = { id: String -> gradientBg(id, GradientSpec.linear(100f, "background".c, "backgroundAlt".c)) }
        val today = PageSpec(
            id = "pearl.today", name = "Today",
            layers = listOf(
                bg("pearl.bg"),
                art("pearl.silk", "pearl.silk", -90f, listOf("cyan@0.35".c, "violet@0.3".c, "rose@0.22".c), mapOf("waves" to 4f, "sheen" to 0.8f), parallax = 0.12f, animation = anim(AnimationKind.Drift, 0.6f, 26f)),
                art("pearl.orbs", "pearl.orbs", -80f, listOf("cyan@0.5".c, "violet@0.45".c, "rose@0.4".c), mapOf("count" to 7f), parallax = 0.3f, animation = anim(AnimationKind.Float, 1f, 12f), seed = 4),
                widget("pearl.clock", WidgetType.Clock, Frame(M, 0.07f, FULL, 0.42f), material = null, variant = "pearl", options = mapOf("style" to "stacked", "date" to "true")),
                widget("pearl.weather", WidgetType.Weather, Frame(M, 0.55f, HALF, 0.44f), variant = "soft"),
                widget("pearl.battery", WidgetType.Battery, Frame(RIGHT, 0.55f, HALF, 0.44f), variant = "ring"),
                widget("pearl.media", WidgetType.Media, Frame(M, 0.4f, FULL, 0.33f, Anchor.Bottom), variant = "pearl"),
                widget("pearl.assistant", WidgetType.Assistant, Frame(M, 0.06f, FULL, 0.28f, Anchor.Bottom), variant = "card"),
            ),
        )
        val flow = PageSpec(
            id = "pearl.flow", name = "Flow",
            layers = listOf(
                bg("pearl.flow.bg"),
                art("pearl.flow.silk", "pearl.silk", -90f, listOf("violet@0.3".c, "blue@0.25".c, "cyan@0.25".c), mapOf("waves" to 3f, "sheen" to 0.6f), parallax = 0.12f, animation = anim(AnimationKind.Drift, 0.5f, 30f), seed = 9),
                widget("pearl.agenda", WidgetType.Agenda, Frame(M, 0.07f, FULL, 0.5f)),
                widget("pearl.notes", WidgetType.Notes, Frame(M, 0.62f, HALF, 0.44f)),
                widget("pearl.storage", WidgetType.Storage, Frame(RIGHT, 0.62f, HALF, 0.44f), variant = "ring"),
                widget("pearl.contacts", WidgetType.Contacts, Frame(M, 0.42f, FULL, 0.28f, Anchor.Bottom)),
                widget("pearl.files", WidgetType.RecentFiles, Frame(M, 0.06f, FULL, 0.32f, Anchor.Bottom)),
            ),
        )
        return ThemeSpec(
            id = PEARL, name = "Aura Pearl", description = "Refined white and pearl surfaces with subtle neon illumination.",
            builtIn = true, mode = ModePreference.Light, light = light, dark = dark,
            lighting = LightingSpec(
                glow = 0.55f, ambient = 0.7f, edgeLight = 0.8f, reflection = 0.7f, shadow = 0.35f, bleed = 0.35f, saturation = 0.9f,
                ambientLights = listOf(
                    AmbientLight("cyan".c, 0.15f, 0.2f, 0.7f, 0.22f), AmbientLight("rose".c, 0.9f, 1.4f, 0.8f, 0.18f),
                    AmbientLight("violet".c, 0.6f, 0.8f, 0.6f, 0.12f),
                ),
            ),
            materials = materials(
                pearlCard,
                mapOf(
                    MaterialRoles.NAV to glass(0.74f, 30f, 0.72f, 0.4f, 0.6f, BorderSpec(1f, "#FFFFFFFF".c, opacity = 0.85f), shadow = ShadowSpec(16f, "#1F2D2A40".c, 6f)),
                    MaterialRoles.CHIP to pearlCard.copy(kind = MaterialKind.Ceramic, glow = GlowSpec(), shadow = ShadowSpec(6f, "#1A2D2A40".c, 2f)),
                    MaterialRoles.EDGE to glass(0.8f, 28f, 0.8f, 0.5f, 0.6f, BorderSpec(1f, "#FFFFFFFF".c)),
                    MaterialRoles.ACCENT to pearlCard.copy(kind = MaterialKind.Illuminated, tint = ColorRef.Primary, tintStrength = 0.9f),
                    MaterialRoles.INPUT to pearlCard.copy(kind = MaterialKind.Ceramic, glow = GlowSpec()),
                ),
            ),
            motion = MotionSpec(speed = 1f, intensity = 0.9f, stiffness = 320f, damping = 0.86f, transition = TransitionStyle.Depth, appLaunch = AppLaunchStyle.ScaleFromCard),
            typography = TypographySpec(FontChoice.System, FontChoice.Display, clockWeight = 200, headingWeight = 600),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(30f, smoothing = 0.8f), widget = ShapeSpec.Rounded(34f, smoothing = 0.8f)),
            scene = SceneSpec(listOf(today, flow)),
            menu = MenuStyleSpec(MenuStyle.Bloom, dimBackdrop = 0.12f),
            nav = NavStyleSpec(NavBarStyle.FloatingPill, NavIndicator.Glow),
            cardArt = CardArtStyle.Minimal,
        )
    }

    // ------------------------------------------------------------------------------------------
    // Aura Obsidian — deep AMOLED black with elegant luminous accents
    // ------------------------------------------------------------------------------------------

    fun obsidian(): ThemeSpec {
        val dark = Palette(
            background = rgb(0x000000), backgroundAlt = rgb(0x05050A), surface = rgb(0x0B0B10), surfaceElevated = rgb(0x121219),
            onBackground = rgb(0xF5F5FA), onSurface = rgb(0xEDEDF5), onSurfaceMuted = rgb(0x8A8A9C), outline = argb(0x1FFFFFFF),
            neon = NeonSet(rgb(0x22E4F0), rgb(0x4D7CFF), rgb(0xA26BFF), rgb(0x2EE6A6), rgb(0xFF4FA3), rgb(0xFFB347)),
            primary = NeonRole.Cyan, secondary = NeonRole.Violet, tertiary = NeonRole.Blue,
        )
        val light = Palette(
            background = rgb(0xF3F3F6), backgroundAlt = rgb(0xE9E9EF), surface = rgb(0xFFFFFF), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x0B0B10), onSurface = rgb(0x111117), onSurfaceMuted = rgb(0x5E5E6E), outline = argb(0x1F000000),
            neon = NeonSet(rgb(0x00A9C0), rgb(0x2F5BFF), rgb(0x7A45F0), rgb(0x0EA474), rgb(0xE23C8A), rgb(0xF08A1C)),
            primary = NeonRole.Cyan, secondary = NeonRole.Violet, tertiary = NeonRole.Blue,
        )
        val matte = MaterialSpec(
            kind = MaterialKind.Matte, opacity = 1f, blur = 0f, tint = ColorRef.Surface, tintStrength = 1f,
            reflection = 0.12f, roughness = 0.22f, highlight = 0.12f,
            border = BorderSpec(1.2f, "primary@0.75".c, lit = true, opacity = 0.85f),
            shadow = ShadowSpec(0f, "#00000000".c, 0f),
            glow = GlowSpec(true, "primary".c, radius = 16f, intensity = 0.32f),
        )
        val core = PageSpec(
            id = "obsidian.core", name = "Core",
            layers = listOf(
                LayerSpec(id = "obsidian.bg", name = "Black", kind = LayerKind.Background, depth = -100f, content = LayerContent.Solid("background".c)),
                art("obsidian.lines", "obsidian.lightlines", -90f, listOf("cyan".c, "violet".c, "blue".c), mapOf("lines" to 7f, "angle" to -24f, "intensity" to 0.55f), parallax = 0.18f, animation = anim(AnimationKind.Shimmer, 1f, 9f)),
                art("obsidian.horizon", "obsidian.horizon", -85f, listOf("violet".c, "cyan".c), mapOf("height" to 0.22f), frame = Frame(0f, 0f, 1f, 0.9f, Anchor.Bottom), parallax = 0.08f, animation = anim(AnimationKind.Breathe, 0.5f, 14f)),
                widget("obsidian.clock", WidgetType.Clock, Frame(M, 0.12f, FULL, 0.36f), material = null, variant = "neon-thin", options = mapOf("style" to "digital", "date" to "true")),
                widget("obsidian.perf", WidgetType.Performance, Frame(M, 0.56f, HALF, 0.42f), variant = "ring", options = mapOf("graph" to "cpu")),
                widget("obsidian.battery", WidgetType.Battery, Frame(RIGHT, 0.56f, HALF, 0.42f), variant = "neon-bar"),
                widget("obsidian.notifications", WidgetType.Notifications, Frame(M, 0.44f, FULL, 0.42f, Anchor.Bottom), variant = "stack"),
                widget("obsidian.media", WidgetType.Media, Frame(M, 0.06f, FULL, 0.32f, Anchor.Bottom), variant = "waveform"),
            ),
        )
        val grid = PageSpec(
            id = "obsidian.grid", name = "Grid",
            layers = listOf(
                LayerSpec(id = "obsidian.grid.bg", name = "Black", kind = LayerKind.Background, depth = -100f, content = LayerContent.Solid("background".c)),
                art("obsidian.grid.lines", "obsidian.lightlines", -90f, listOf("violet".c, "rose".c), mapOf("lines" to 4f, "angle" to 18f, "intensity" to 0.4f), parallax = 0.18f, animation = anim(AnimationKind.Shimmer, 1f, 12f), seed = 5),
                widget("obsidian.toggles", WidgetType.QuickToggles, Frame(M, 0.1f, FULL, 0.22f)),
                widget("obsidian.agenda", WidgetType.Agenda, Frame(M, 0.37f, FULL, 0.46f)),
                widget("obsidian.memory", WidgetType.Performance, Frame(M, 0.88f, HALF, 0.42f), variant = "graph", options = mapOf("graph" to "memory")),
                widget("obsidian.network", WidgetType.Performance, Frame(RIGHT, 0.88f, HALF, 0.42f), variant = "graph", options = mapOf("graph" to "network")),
                widget("obsidian.contacts", WidgetType.Contacts, Frame(M, 0.06f, FULL, 0.28f, Anchor.Bottom)),
            ),
        )
        return ThemeSpec(
            id = OBSIDIAN, name = "Aura Obsidian", description = "Deep AMOLED black with elegant luminous accents.",
            builtIn = true, mode = ModePreference.Dark, light = light, dark = dark,
            lighting = LightingSpec(
                glow = 1.1f, ambient = 0.6f, edgeLight = 1.3f, reflection = 0.3f, shadow = 0f, bleed = 0.7f, lightAngle = -90f,
                ambientLights = listOf(AmbientLight("violet".c, 0.85f, 0.15f, 0.7f, 0.3f), AmbientLight("cyan".c, 0.1f, 1.6f, 0.6f, 0.22f)),
            ),
            materials = materials(
                matte,
                mapOf(
                    MaterialRoles.NAV to matte.copy(kind = MaterialKind.Transparent, opacity = 0.0f, border = BorderSpec(0f), glow = GlowSpec()),
                    MaterialRoles.WIDGET to matte.copy(border = BorderSpec(1f, "secondary@0.7".c, lit = true, opacity = 0.8f), glow = GlowSpec(true, "secondary".c, 14f, 0.28f)),
                    MaterialRoles.MENU to matte.copy(kind = MaterialKind.Illuminated, glow = GlowSpec(true, "primary".c, 20f, 0.45f)),
                    MaterialRoles.ACCENT to matte.copy(kind = MaterialKind.Illuminated, tint = ColorRef.Primary, tintStrength = 0.25f),
                    MaterialRoles.CHIP to matte.copy(border = BorderSpec(1f, "outline".c, lit = false), glow = GlowSpec()),
                ),
            ),
            motion = MotionSpec(speed = 1.15f, intensity = 0.8f, stiffness = 650f, damping = 0.9f, transition = TransitionStyle.Zoom, appLaunch = AppLaunchStyle.ClipReveal, easing = EasingKind.Decelerate),
            typography = TypographySpec(FontChoice.System, FontChoice.Condensed, clockWeight = 100, headingWeight = 500, letterSpacing = 0.01f),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(22f, smoothing = 0.3f), widget = ShapeSpec.Rounded(24f, smoothing = 0.3f), button = ShapeSpec.Rounded(14f), chip = ShapeSpec.Rounded(12f)),
            scene = SceneSpec(listOf(core, grid)),
            menu = MenuStyleSpec(MenuStyle.Orbit, dimBackdrop = 0.55f),
            nav = NavStyleSpec(NavBarStyle.Minimal, NavIndicator.Underline, height = 60f),
            cardArt = CardArtStyle.Poster,
        )
    }

    // ------------------------------------------------------------------------------------------
    // Aura Aurora — multilayered aurora colours, gradients and lighting
    // ------------------------------------------------------------------------------------------

    fun aurora(): ThemeSpec {
        val dark = Palette(
            background = rgb(0x040814), backgroundAlt = rgb(0x0B0626), surface = rgb(0x101530), surfaceElevated = rgb(0x161C3A),
            onBackground = rgb(0xF2F6FF), onSurface = rgb(0xEFF3FF), onSurfaceMuted = rgb(0x97A3C7), outline = argb(0x26FFFFFF),
            neon = NeonSet(rgb(0x3EF0E0), rgb(0x4C8DFF), rgb(0xB06CFF), rgb(0x39F5A0), rgb(0xFF5CB8), rgb(0xFFC15E)),
            primary = NeonRole.Emerald, secondary = NeonRole.Violet, tertiary = NeonRole.Cyan,
        )
        val light = Palette(
            background = rgb(0xF4F6FF), backgroundAlt = rgb(0xEDE6FF), surface = rgb(0xFFFFFF), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x111633), onSurface = rgb(0x141936), onSurfaceMuted = rgb(0x5D6488), outline = argb(0x1F111633),
            neon = NeonSet(rgb(0x00B5A8), rgb(0x3366F0), rgb(0x8A4BEA), rgb(0x0FAE70), rgb(0xE0408F), rgb(0xF0A020)),
            primary = NeonRole.Emerald, secondary = NeonRole.Violet, tertiary = NeonRole.Cyan,
        )
        val frosted = glass(
            opacity = 0.42f, blur = 30f, tintStrength = 0.55f, reflection = 0.45f, highlight = 0.5f,
            border = BorderSpec(1f, "onSurface@0.32".c, lit = true, opacity = 0.7f),
            glow = GlowSpec(true, "primary@0.8".c, radius = 24f, intensity = 0.28f),
            shadow = ShadowSpec(14f, "#59000010".c, 6f), refraction = 0.1f, roughness = 0.12f,
        )
        val aurora = PageSpec(
            id = "aurora.sky", name = "Aurora",
            layers = listOf(
                gradientBg("aurora.bg", GradientSpec.linear(90f, "background".c, "backgroundAlt".c)),
                art("aurora.stars", "sky.stars", -96f, listOf("onBackground".c), mapOf("density" to 0.8f), parallax = 0.04f, animation = anim(AnimationKind.Shimmer, 1f, 6f)),
                art("aurora.back", "aurora.ribbons", -90f, listOf("emerald".c, "cyan".c, "violet".c), mapOf("ribbons" to 3f, "height" to 0.55f), parallax = 0.16f, animation = anim(AnimationKind.Drift, 1f, 22f), seed = 3, blend = LayerBlend.Plus),
                widget("aurora.clock", WidgetType.Clock, Frame(M, 0.1f, FULL, 0.4f), depth = 0f, material = null, variant = "aurora", options = mapOf("style" to "digital", "date" to "true")),
                art("aurora.front", "aurora.ribbons", 5f, listOf("violet".c, "rose".c), mapOf("ribbons" to 2f, "height" to 0.35f), frame = Frame(0f, 0f, 1f, 1.05f), parallax = 0.32f, animation = anim(AnimationKind.Drift, 1f, 17f, 0.4f), opacity = 0.55f, seed = 11, blend = LayerBlend.Screen),
                widget("aurora.weather", WidgetType.Weather, Frame(M, 0.62f, HALF, 0.44f), variant = "animated"),
                widget("aurora.category", WidgetType.AppCategory, Frame(RIGHT, 0.62f, HALF, 0.44f), variant = "orbs", options = mapOf("category" to "social")),
                widget("aurora.media", WidgetType.Media, Frame(M, 0.42f, FULL, 0.33f, Anchor.Bottom), variant = "waveform"),
                widget("aurora.dock", WidgetType.AppDock, Frame(M, 0.08f, FULL, 0.2f, Anchor.Bottom), variant = "glow"),
                effect("aurora.sparkles", EffectKind.Sparkles, "cyan@0.7".c, depth = 12f, density = 0.35f),
            ),
        )
        val constellation = PageSpec(
            id = "aurora.constellation", name = "Constellation",
            layers = listOf(
                gradientBg("aurora.c.bg", GradientSpec.linear(70f, "backgroundAlt".c, "background".c)),
                art("aurora.c.stars", "sky.stars", -96f, listOf("onBackground".c), mapOf("density" to 1.2f, "constellations" to 1f), parallax = 0.05f, animation = anim(AnimationKind.Shimmer, 1f, 7f), seed = 21),
                art("aurora.c.ribbon", "aurora.ribbons", -90f, listOf("cyan".c, "blue".c, "violet".c), mapOf("ribbons" to 2f, "height" to 0.4f), parallax = 0.2f, animation = anim(AnimationKind.Drift, 1f, 25f), seed = 17, blend = LayerBlend.Plus),
                widget("aurora.agenda", WidgetType.Agenda, Frame(M, 0.08f, FULL, 0.48f)),
                widget("aurora.photos", WidgetType.Photos, Frame(M, 0.62f, FULL, 0.5f), variant = "carousel"),
                widget("aurora.contacts", WidgetType.Contacts, Frame(M, 0.38f, FULL, 0.28f, Anchor.Bottom)),
                widget("aurora.luma", WidgetType.Assistant, Frame(M, 0.06f, FULL, 0.27f, Anchor.Bottom), variant = "compact"),
            ),
        )
        return ThemeSpec(
            id = AURORA, name = "Aura Aurora", description = "Multilayered aurora ribbons, gradients and living light.",
            builtIn = true, mode = ModePreference.Dark, light = light, dark = dark,
            lighting = LightingSpec(
                glow = 1f, ambient = 1.3f, edgeLight = 0.9f, reflection = 0.5f, shadow = 0.3f, bleed = 0.8f,
                ambientLights = listOf(
                    AmbientLight("emerald".c, 0.2f, 0.3f, 0.75f, 0.32f), AmbientLight("violet".c, 0.85f, 0.55f, 0.8f, 0.3f),
                    AmbientLight("rose".c, 0.5f, 1.55f, 0.7f, 0.2f),
                ),
            ),
            materials = materials(
                frosted,
                mapOf(
                    MaterialRoles.NAV to frosted.copy(opacity = 0.5f, glow = GlowSpec(true, "secondary".c, 26f, 0.3f)),
                    MaterialRoles.ACCENT to frosted.copy(kind = MaterialKind.Illuminated, tint = ColorRef.Primary, tintStrength = 0.4f),
                    MaterialRoles.MENU to frosted.copy(kind = MaterialKind.LiquidGlass, refraction = 0.3f),
                ),
            ),
            motion = MotionSpec(speed = 0.95f, intensity = 1.1f, stiffness = 260f, damping = 0.78f, transition = TransitionStyle.Liquid, appLaunch = AppLaunchStyle.Depth, parallaxStrength = 1.3f),
            typography = TypographySpec(FontChoice.System, FontChoice.Display, clockWeight = 300),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(32f, smoothing = 0.9f), widget = ShapeSpec.Rounded(34f, smoothing = 0.9f)),
            scene = SceneSpec(listOf(aurora, constellation)),
            menu = MenuStyleSpec(MenuStyle.Arc, dimBackdrop = 0.35f),
            nav = NavStyleSpec(NavBarStyle.FloatingPill, NavIndicator.Pill),
            cardArt = CardArtStyle.Artwork,
        )
    }

    // ------------------------------------------------------------------------------------------
    // Aura Organic — fluid shapes, soft materials, artistic compositions
    // ------------------------------------------------------------------------------------------

    fun organic(): ThemeSpec {
        val light = Palette(
            background = rgb(0xF7F3EC), backgroundAlt = rgb(0xEEE7F2), surface = rgb(0xFBF8F3), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x2A2420), onSurface = rgb(0x2B2622), onSurfaceMuted = rgb(0x7B7068), outline = argb(0x1A2A2420),
            neon = NeonSet(rgb(0x2FB7B7), rgb(0x5B8CFF), rgb(0x9C78EC), rgb(0x34BE8E), rgb(0xFF7A9C), rgb(0xFFA65C)),
            primary = NeonRole.Emerald, secondary = NeonRole.Warm, tertiary = NeonRole.Rose,
        )
        val dark = Palette(
            background = rgb(0x17141A), backgroundAlt = rgb(0x201A25), surface = rgb(0x241F29), surfaceElevated = rgb(0x2D2733),
            onBackground = rgb(0xF6F0EA), onSurface = rgb(0xF3ECE6), onSurfaceMuted = rgb(0xAEA39B), outline = argb(0x24FFFFFF),
            neon = NeonSet(rgb(0x5FD8D8), rgb(0x7EA4FF), rgb(0xB79BFF), rgb(0x5EDDB0), rgb(0xFF92B0), rgb(0xFFB77A)),
            primary = NeonRole.Emerald, secondary = NeonRole.Warm, tertiary = NeonRole.Rose,
        )
        val ceramic = MaterialSpec(
            kind = MaterialKind.Ceramic, opacity = 0.93f, blur = 0f, tint = ColorRef.Surface, tintStrength = 0.92f,
            reflection = 0.2f, roughness = 0.35f, highlight = 0.55f,
            border = BorderSpec(0f),
            shadow = ShadowSpec(22f, "#262A1E14".c, offsetY = 10f, softness = 1.8f),
            glow = GlowSpec(),
        )
        val garden = PageSpec(
            id = "organic.garden", name = "Garden",
            layers = listOf(
                gradientBg("organic.bg", GradientSpec.radial(0.35f, 0.3f, 1.1f, "background".c, "backgroundAlt".c)),
                art("organic.blobs", "organic.blobs", -90f, listOf("emerald@0.45".c, "warm@0.42".c, "violet@0.32".c, "rose@0.3".c), mapOf("count" to 5f, "softness" to 0.85f), parallax = 0.2f, animation = anim(AnimationKind.Breathe, 1f, 16f)),
                art("organic.grain", "noise.grain", -80f, opacity = 0.07f, blend = LayerBlend.Multiply),
                widget("organic.clock", WidgetType.Clock, Frame(0.18f, 0.07f, 0.64f, 0.64f), variant = "orbit", options = mapOf("style" to "orbit"), shape = ShapeSpec.Circle),
                widget("organic.weather", WidgetType.Weather, Frame(M, 0.78f, 0.5f, 0.36f), variant = "pebble", shape = ShapeSpec.Ellipse),
                widget("organic.notes", WidgetType.Notes, Frame(0.6f, 0.74f, 0.34f, 0.4f), variant = "pebble", shape = ShapeSpec.Blob(seed = 5, lobes = 5, wobble = 0.1f)),
                widget("organic.photos", WidgetType.Photos, Frame(M, 0.34f, FULL, 0.38f, Anchor.Bottom), variant = "stack", shape = ShapeSpec.Rounded(44f, smoothing = 1f)),
                widget("organic.dock", WidgetType.AppDock, Frame(M, 0.08f, FULL, 0.2f, Anchor.Bottom), material = null, variant = "pebbles"),
            ),
        )
        val pebbles = PageSpec(
            id = "organic.pebbles", name = "Pebbles",
            layers = listOf(
                gradientBg("organic.p.bg", GradientSpec.radial(0.7f, 0.8f, 1.2f, "backgroundAlt".c, "background".c)),
                art("organic.p.blobs", "organic.blobs", -90f, listOf("cyan@0.35".c, "rose@0.32".c, "warm@0.35".c), mapOf("count" to 4f, "softness" to 0.9f), parallax = 0.2f, animation = anim(AnimationKind.Breathe, 1f, 18f), seed = 12),
                widget("organic.agenda", WidgetType.Agenda, Frame(M, 0.08f, FULL, 0.5f), shape = ShapeSpec.Rounded(44f, smoothing = 1f)),
                widget("organic.timer", WidgetType.Timer, Frame(M, 0.64f, HALF, HALF), shape = ShapeSpec.Circle),
                widget("organic.battery", WidgetType.Battery, Frame(RIGHT, 0.64f, HALF, HALF), variant = "drop", shape = ShapeSpec.Blob(seed = 9, lobes = 6, wobble = 0.08f)),
                widget("organic.contacts", WidgetType.Contacts, Frame(M, 0.08f, FULL, 0.3f, Anchor.Bottom), variant = "pebbles", shape = ShapeSpec.Capsule),
            ),
        )
        return ThemeSpec(
            id = ORGANIC, name = "Aura Organic", description = "Fluid shapes, soft ceramic materials and artistic compositions.",
            builtIn = true, mode = ModePreference.Light, light = light, dark = dark,
            lighting = LightingSpec(
                glow = 0.4f, ambient = 1f, edgeLight = 0.4f, reflection = 0.25f, shadow = 0.6f, bleed = 0.6f, saturation = 0.85f,
                ambientLights = listOf(AmbientLight("emerald".c, 0.1f, 0.15f, 0.7f, 0.2f), AmbientLight("warm".c, 0.9f, 1.2f, 0.8f, 0.2f)),
            ),
            materials = materials(
                ceramic,
                mapOf(
                    MaterialRoles.NAV to ceramic.copy(opacity = 0.96f, shadow = ShadowSpec(18f, "#212A1E14".c, 8f, 1.6f)),
                    MaterialRoles.MENU to ceramic.copy(kind = MaterialKind.Pearl, reflection = 0.4f),
                    MaterialRoles.ACCENT to ceramic.copy(kind = MaterialKind.Illuminated, tint = ColorRef.Primary, tintStrength = 0.85f),
                ),
            ),
            motion = MotionSpec(speed = 0.9f, intensity = 1.25f, stiffness = 220f, damping = 0.62f, transition = TransitionStyle.Morph, appLaunch = AppLaunchStyle.Zoom),
            typography = TypographySpec(FontChoice.Rounded, FontChoice.Rounded, clockWeight = 500, headingWeight = 650),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(36f, smoothing = 1f), widget = ShapeSpec.Rounded(40f, smoothing = 1f), icon = ShapeSpec.Blob(seed = 3, lobes = 6, wobble = 0.06f, animate = false)),
            scene = SceneSpec(listOf(garden, pebbles)),
            menu = MenuStyleSpec(MenuStyle.Bubbles, dimBackdrop = 0.15f),
            nav = NavStyleSpec(NavBarStyle.Docked, NavIndicator.Dot, height = 72f, cornerRadius = 36f),
            cardArt = CardArtStyle.Artwork,
        )
    }

    // ------------------------------------------------------------------------------------------
    // Aura Crystal — transparent, layered glass-inspired surfaces
    // ------------------------------------------------------------------------------------------

    fun crystal(): ThemeSpec {
        val dark = Palette(
            background = rgb(0x0A1020), backgroundAlt = rgb(0x152040), surface = rgb(0x1A2440), surfaceElevated = rgb(0x223052),
            onBackground = rgb(0xF0F6FF), onSurface = rgb(0xEAF2FF), onSurfaceMuted = rgb(0x93A4C4), outline = argb(0x33FFFFFF),
            neon = NeonSet(rgb(0x7DF9FF), rgb(0x5A9BFF), rgb(0xC08CFF), rgb(0x64FFD0), rgb(0xFF8AD8), rgb(0xFFD27A)),
            primary = NeonRole.Cyan, secondary = NeonRole.Blue, tertiary = NeonRole.Violet,
        )
        val light = Palette(
            background = rgb(0xEEF4FB), backgroundAlt = rgb(0xDDE8F7), surface = rgb(0xFFFFFF), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x0F1A2E), onSurface = rgb(0x101B30), onSurfaceMuted = rgb(0x52627E), outline = argb(0x24102040),
            neon = NeonSet(rgb(0x00B4D0), rgb(0x2F74F0), rgb(0x8C5CF0), rgb(0x10B98C), rgb(0xE24FA8), rgb(0xE8A93A)),
            primary = NeonRole.Cyan, secondary = NeonRole.Blue, tertiary = NeonRole.Violet,
        )
        val liquid = glass(
            opacity = 0.2f, blur = 18f, tintStrength = 0.3f, reflection = 0.85f, highlight = 0.85f,
            border = BorderSpec(1.2f, "#FFFFFFFF".c, lit = true, opacity = 0.65f),
            glow = GlowSpec(true, "primary@0.7".c, radius = 20f, intensity = 0.22f),
            shadow = ShadowSpec(12f, "#40000818".c, 6f), refraction = 0.55f, roughness = 0f, kind = MaterialKind.LiquidGlass,
        )
        val transparent = liquid.copy(kind = MaterialKind.Transparent, opacity = 0.12f, blur = 10f, refraction = 0.35f, reflection = 0.7f)
        val holo = liquid.copy(kind = MaterialKind.Holographic, opacity = 0.3f, reflection = 0.9f)
        val prism = PageSpec(
            id = "crystal.prism", name = "Prism",
            layers = listOf(
                gradientBg("crystal.bg", GradientSpec.linear(120f, "background".c, "backgroundAlt".c)),
                art("crystal.rays", "crystal.rays", -92f, listOf("cyan@0.5".c, "violet@0.4".c), mapOf("rays" to 5f), parallax = 0.06f, animation = anim(AnimationKind.Shimmer, 0.6f, 11f), blend = LayerBlend.Plus),
                art("crystal.prisms", "crystal.prisms", -88f, listOf("cyan".c, "violet".c, "blue".c, "rose".c), mapOf("count" to 6f, "dispersion" to 0.8f), parallax = 0.26f, animation = anim(AnimationKind.Sway, 0.6f, 20f)),
                art("crystal.slab", "crystal.slab", 4f, listOf("cyan@0.35".c, "violet@0.3".c), frame = Frame(0.1f, 0.05f, 0.82f, 0.46f), rotation = 6f, parallax = 0.12f, opacity = 0.75f, name = "Glass slab", clip = ShapeSpec.Rounded(28f), material = "panel"),
                widget("crystal.clock", WidgetType.Clock, Frame(M, 0.1f, FULL, 0.38f), depth = 10f, rotation = -3f, variant = "crystal", options = mapOf("style" to "digital", "date" to "true")),
                widget("crystal.calendar", WidgetType.Calendar, Frame(M, 0.6f, HALF, 0.44f), depth = 12f, rotation = 2f),
                widget("crystal.storage", WidgetType.Storage, Frame(RIGHT, 0.6f, HALF, 0.44f), depth = 12f, variant = "facet", shape = ShapeSpec.Polygon(6, 0.18f, 30f)),
                widget("crystal.perf", WidgetType.Performance, Frame(M, 0.42f, FULL, 0.33f, Anchor.Bottom), depth = 12f, variant = "graph", options = mapOf("graph" to "cpu"), shape = ShapeSpec.Cut(16f)),
                widget("crystal.media", WidgetType.Media, Frame(M, 0.06f, FULL, 0.32f, Anchor.Bottom), depth = 12f, variant = "glass"),
            ),
        )
        val facets = PageSpec(
            id = "crystal.facets", name = "Facets",
            layers = listOf(
                gradientBg("crystal.f.bg", GradientSpec.linear(60f, "backgroundAlt".c, "background".c)),
                art("crystal.f.prisms", "crystal.prisms", -88f, listOf("violet".c, "cyan".c, "emerald".c), mapOf("count" to 4f, "dispersion" to 1f), parallax = 0.26f, animation = anim(AnimationKind.Sway, 0.6f, 24f), seed = 8),
                widget("crystal.agenda", WidgetType.Agenda, Frame(M, 0.08f, FULL, 0.48f)),
                widget("crystal.photos", WidgetType.Photos, Frame(M, 0.62f, FULL, 0.5f), variant = "carousel", rotation = -1.5f),
                widget("crystal.toggles", WidgetType.QuickToggles, Frame(M, 0.38f, FULL, 0.22f, Anchor.Bottom)),
                widget("crystal.files", WidgetType.RecentFiles, Frame(M, 0.06f, FULL, 0.28f, Anchor.Bottom)),
            ),
        )
        return ThemeSpec(
            id = CRYSTAL, name = "Aura Crystal", description = "Transparent, layered glass with refraction and dispersion.",
            builtIn = true, mode = ModePreference.Dark, light = light, dark = dark,
            lighting = LightingSpec(
                glow = 0.9f, ambient = 0.9f, edgeLight = 1.4f, reflection = 0.9f, shadow = 0.25f, bleed = 0.5f, lightAngle = -50f,
                ambientLights = listOf(AmbientLight("cyan".c, 0.3f, 0.1f, 0.8f, 0.28f), AmbientLight("violet".c, 0.8f, 1.5f, 0.7f, 0.24f)),
            ),
            materials = materials(
                liquid,
                mapOf(
                    MaterialRoles.WIDGET to transparent,
                    MaterialRoles.MENU to holo,
                    MaterialRoles.ACCENT to holo.copy(kind = MaterialKind.Iridescent),
                    MaterialRoles.PANEL to transparent.copy(opacity = 0.16f),
                ),
            ),
            motion = MotionSpec(speed = 1.05f, intensity = 1f, stiffness = 480f, damping = 0.84f, transition = TransitionStyle.Zoom, appLaunch = AppLaunchStyle.Depth),
            typography = TypographySpec(FontChoice.System, FontChoice.Display, clockWeight = 100, letterSpacing = 0.02f),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(26f, smoothing = 0.5f), widget = ShapeSpec.Rounded(28f, smoothing = 0.5f)),
            scene = SceneSpec(listOf(prism, facets)),
            menu = MenuStyleSpec(MenuStyle.Stack, dimBackdrop = 0.3f),
            nav = NavStyleSpec(NavBarStyle.Orbital, NavIndicator.Glow),
            cardArt = CardArtStyle.Glass,
        )
    }

    // ------------------------------------------------------------------------------------------
    // Aura Living World — interactive, multilayer environmental artwork following the time of day
    // ------------------------------------------------------------------------------------------

    fun livingWorld(): ThemeSpec {
        val light = Palette(
            background = rgb(0xE8F2FF), backgroundAlt = rgb(0xFDF1E2), surface = rgb(0xFFFFFF), surfaceElevated = rgb(0xFFFFFF),
            onBackground = rgb(0x13202E), onSurface = rgb(0x152230), onSurfaceMuted = rgb(0x546577), outline = argb(0x22132030),
            neon = NeonSet(rgb(0x19B5C8), rgb(0x3C78F0), rgb(0x8E62E8), rgb(0x2BAE7C), rgb(0xE8608E), rgb(0xF59A3C)),
            primary = NeonRole.Warm, secondary = NeonRole.Cyan, tertiary = NeonRole.Emerald,
        )
        val dark = Palette(
            background = rgb(0x060B1A), backgroundAlt = rgb(0x0F1830), surface = rgb(0x141E36), surfaceElevated = rgb(0x1B2744),
            onBackground = rgb(0xEAF2FF), onSurface = rgb(0xE6EEFC), onSurfaceMuted = rgb(0x98A8C4), outline = argb(0x29FFFFFF),
            neon = NeonSet(rgb(0x58E6F2), rgb(0x6E9BFF), rgb(0xB495FF), rgb(0x5CE6B0), rgb(0xFF86B4), rgb(0xFFBE6E)),
            primary = NeonRole.Warm, secondary = NeonRole.Cyan, tertiary = NeonRole.Emerald,
        )
        val frosted = glass(
            opacity = 0.36f, blur = 26f, tintStrength = 0.5f, reflection = 0.4f, highlight = 0.5f,
            border = BorderSpec(1f, "#FFFFFFFF".c, lit = true, opacity = 0.42f),
            shadow = ShadowSpec(16f, "#33000814".c, 6f, 1.3f), roughness = 0.08f,
        )
        val worldLayers = { prefix: String, seed: Int, mountains: Float ->
            listOf(
                art("$prefix.sky", "world.sky", -100f, parallax = 0.02f, seed = seed),
                art("$prefix.stars", "world.stars", -98f, listOf("#FFFFFFFF".c), mapOf("density" to 1f), parallax = 0.04f, animation = anim(AnimationKind.Shimmer, 1f, 5f), seed = seed),
                art(
                    "$prefix.celestial", "world.celestial", -96f, frame = Frame(0f, 0f, 1f, 0.9f), parallax = 0.06f, seed = seed,
                    regions = listOf(InteractiveRegion("sky", 0.55f, 0.05f, 0.4f, 0.4f, AuraAction.Navigate(AuraDestination.Weather), "Weather")),
                ),
                art("$prefix.clouds", "world.clouds", -94f, listOf("#FFFFFFFF".c), mapOf("count" to 5f), frame = Frame(0f, 0.02f, 1f, 0.8f), parallax = 0.1f, animation = anim(AnimationKind.Drift, 1f, 60f), seed = seed),
                art("$prefix.far", "world.mountains", -92f, params = mapOf("layer" to 0f, "ridge" to mountains), frame = Frame(0f, 0f, 1f, 0.95f, Anchor.Bottom), parallax = 0.14f, seed = seed),
                art("$prefix.mid", "world.mountains", -90f, params = mapOf("layer" to 1f, "ridge" to mountains * 0.8f), frame = Frame(0f, 0f, 1f, 0.75f, Anchor.Bottom), parallax = 0.22f, seed = seed + 1),
                art("$prefix.lake", "world.lake", -88f, frame = Frame(0f, 0f, 1f, 0.42f, Anchor.Bottom), parallax = 0.3f, seed = seed),
                art(
                    "$prefix.forest", "world.forest", -86f, frame = Frame(0f, 0f, 1f, 0.5f, Anchor.Bottom), parallax = 0.45f, seed = seed,
                    regions = listOf(InteractiveRegion("cabin", 0.62f, 0.38f, 0.2f, 0.25f, AuraAction.AskLuma(), "Luma")),
                ),
                effect("$prefix.fireflies", EffectKind.Fireflies, "warm".c, depth = -84f, density = 0.6f, speed = 0.6f, frame = Frame(0f, 0f, 1f, 0.6f, Anchor.Bottom), parallax = 0.5f),
            )
        }
        val valley = PageSpec(
            id = "world.valley", name = "Valley",
            layers = worldLayers("world.v", 1, 1f) + listOf(
                widget("world.clock", WidgetType.Clock, Frame(M, 0.1f, FULL, 0.32f), material = null, variant = "world", options = mapOf("style" to "stacked", "date" to "true")),
                widget("world.weather", WidgetType.Weather, Frame(M, 0.48f, HALF, 0.3f), variant = "chip"),
                widget("world.media", WidgetType.Media, Frame(RIGHT, 0.48f, HALF, 0.3f), variant = "chip"),
            ),
        )
        val shore = PageSpec(
            id = "world.shore", name = "Shore",
            layers = worldLayers("world.s", 7, 0.55f) + listOf(
                widget("world.greeting", WidgetType.Greeting, Frame(M, 0.1f, FULL, 0.22f), material = null, variant = "world"),
                widget("world.agenda", WidgetType.Agenda, Frame(M, 0.36f, FULL, 0.42f)),
                widget("world.notes", WidgetType.Notes, Frame(M, 0.84f, HALF, 0.36f)),
                widget("world.contacts", WidgetType.Contacts, Frame(RIGHT, 0.84f, HALF, 0.36f), variant = "orbs"),
            ),
        )
        return ThemeSpec(
            id = LIVING_WORLD, name = "Aura Living World", description = "An interactive, multilayer landscape that follows the time of day.",
            builtIn = true, mode = ModePreference.System, light = light, dark = dark,
            lighting = LightingSpec(glow = 0.8f, ambient = 1f, edgeLight = 0.7f, reflection = 0.4f, shadow = 0.4f, bleed = 0.5f, timeOfDay = true),
            materials = materials(frosted, mapOf(MaterialRoles.ACCENT to frosted.copy(kind = MaterialKind.Illuminated, tint = ColorRef.Primary, tintStrength = 0.5f))),
            motion = MotionSpec(speed = 0.95f, intensity = 1f, stiffness = 300f, damping = 0.85f, transition = TransitionStyle.Depth, appLaunch = AppLaunchStyle.ScaleFromCard, parallaxStrength = 1.5f),
            typography = TypographySpec(FontChoice.Rounded, FontChoice.Serif, clockWeight = 300, headingWeight = 600),
            shapes = ShapeDefaults(card = ShapeSpec.Rounded(28f, smoothing = 0.7f), widget = ShapeSpec.Rounded(30f, smoothing = 0.7f)),
            scene = SceneSpec(listOf(valley, shore)),
            menu = MenuStyleSpec(MenuStyle.Orbit, dimBackdrop = 0.25f),
            nav = NavStyleSpec(NavBarStyle.FloatingPill, NavIndicator.Dot),
            cardArt = CardArtStyle.Artwork,
        )
    }
}
