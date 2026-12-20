package com.aura.core.data

import com.aura.core.model.action.AuraAction
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.theme.ThemeSpec

/**
 * Makes a theme from outside Aura (an imported file) safe to apply: it bounds sizes so a file can't
 * exhaust memory or stall rendering, and removes references that only make sense on the device that
 * exported it or that could act without the user's intent.
 *
 *  - At most [MAX_PAGES] pages and [MAX_LAYERS] layers per page; text is length-limited.
 *  - Hosted Android widgets are removed (their ids belong to the exporting device's widget host).
 *  - Image layers may only reference `content:` or `android.resource:` URIs; others become empty.
 *  - Links may only open `http`/`https` URLs; assistant prompts embedded in taps are dropped, so a
 *    theme can open Luma but never speak for the user.
 *  - Numeric properties are clamped to the ranges the renderer supports.
 */
object ThemeSanitizer {
    const val MAX_PAGES = 12
    const val MAX_LAYERS = 120
    private const val MAX_TEXT = 400
    private const val MAX_NAME = 80

    data class Report(val removedLayers: Int, val changedValues: Int) {
        val clean: Boolean get() = removedLayers == 0 && changedValues == 0
    }

    /**
     * What leaves the device when a theme is exported: hosted Android widgets are removed (their
     * ids belong to this device's widget host) and pictures are emptied (they are copies in Aura's
     * private storage, or picker grants that do not travel). Image layers stay, so the composition
     * is kept and the receiver can choose their own picture. Everything else is kept as it is.
     */
    fun shareable(theme: ThemeSpec): ThemeSpec {
        fun page(p: PageSpec) = p.copy(
            layers = p.layers.mapNotNull { l ->
                when (val c = l.content) {
                    is LayerContent.AppWidget -> null
                    is LayerContent.Image -> if (c.uri.startsWith("android.resource://")) l else l.copy(content = c.copy(uri = ""))
                    else -> l
                }
            },
        )
        return theme.copy(scene = theme.scene.copy(pages = theme.scene.pages.map(::page)))
    }

    fun sanitize(theme: ThemeSpec): Pair<ThemeSpec, Report> {
        var removed = 0
        var changed = 0
        fun <T> track(before: T, after: T): T { if (before != after) changed++; return after }

        fun action(a: AuraAction?): AuraAction? = when (a) {
            is AuraAction.OpenUrl -> if (a.url.startsWith("https://", true) || a.url.startsWith("http://", true)) a.copy(url = a.url.take(2048)) else track(a, null)
            is AuraAction.AskLuma -> track(a, AuraAction.AskLuma())
            is AuraAction.Dial -> track(a, a.copy(number = a.number.filter { it.isDigit() || it in "+*#" }.take(32)))
            else -> a
        }

        fun layer(l: LayerSpec): LayerSpec? {
            val content = when (val c = l.content) {
                is LayerContent.AppWidget -> { removed++; return null }
                is LayerContent.Image -> {
                    val ok = c.uri.startsWith("content://") || c.uri.startsWith("android.resource://")
                    if (ok) c.copy(blur = c.blur.coerceIn(0f, 80f), dim = c.dim.coerceIn(0f, 1f)) else track(c, c.copy(uri = ""))
                }
                is LayerContent.Text -> c.copy(text = track(c.text, c.text.take(MAX_TEXT)))
                is LayerContent.Effect -> c.copy(density = track(c.density, c.density.coerceIn(0f, 3f)), speed = track(c.speed, c.speed.coerceIn(0f, 4f)))
                is LayerContent.Light -> c.copy(intensity = track(c.intensity, c.intensity.coerceIn(0f, 2f)))
                is LayerContent.Artwork -> c.copy(
                    params = c.params.entries.take(32).associate { (k, v) -> k.take(32) to (if (v.isFinite()) v else track(v, 0f)) },
                    regions = c.regions.take(24).mapNotNull { r -> action(r.action)?.let { r.copy(action = it, label = r.label.take(MAX_NAME)) } },
                )
                else -> c
            }
            return l.copy(
                id = l.id.take(MAX_NAME),
                name = l.name.take(MAX_NAME),
                opacity = track(l.opacity, l.opacity.coerceIn(0f, 1f)),
                depth = track(l.depth, l.depth.coerceIn(-1000f, 1000f)),
                parallax = track(l.parallax, l.parallax.coerceIn(-2f, 2f)),
                rotation = track(l.rotation, l.rotation.coerceIn(-360f, 360f)),
                content = content,
                interaction = l.interaction.copy(tap = action(l.interaction.tap), longPress = action(l.interaction.longPress)),
            )
        }

        fun page(p: PageSpec): PageSpec {
            if (p.layers.size > MAX_LAYERS) removed += p.layers.size - MAX_LAYERS
            return p.copy(
                id = p.id.take(MAX_NAME),
                name = p.name.take(MAX_NAME),
                designHeight = track(p.designHeight, p.designHeight.coerceIn(1f, 4f)),
                layers = p.layers.take(MAX_LAYERS).mapNotNull(::layer),
            )
        }

        val pages = theme.scene.pages.take(MAX_PAGES).map(::page)
        if (theme.scene.pages.size > MAX_PAGES) removed += theme.scene.pages.drop(MAX_PAGES).sumOf { it.layers.size }
        val out = theme.copy(
            name = theme.name.take(MAX_NAME).ifBlank { "Imported theme" },
            description = theme.description.take(MAX_TEXT),
            author = theme.author.take(MAX_NAME),
            scene = theme.scene.copy(pages = pages, homePage = theme.scene.homePage.coerceIn(0, pages.size - 1)),
        )
        return out to Report(removed, changed)
    }
}
