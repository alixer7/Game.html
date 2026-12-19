package com.aura.core.model.theme

import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.SceneSpec

/**
 * Moving from one theme to another. A theme is a look (palette, lighting, materials, motion,
 * shapes, menu and navigation style) plus a home composition. The user's own content in that
 * composition (widgets, app tiles, hosted Android widgets, interactive elements and groups)
 * belongs to the user, so by default it is kept and only the new theme's art (backgrounds,
 * artwork, lights, effects) replaces the old art, page by page.
 */
object ThemeSwitch {
    private val ART = setOf(LayerKind.Background, LayerKind.Artwork, LayerKind.Light, LayerKind.Effect)

    fun isArt(layer: LayerSpec): Boolean = layer.kind in ART

    /**
     * The theme to apply when the user picks [next] while [current] is in use. With
     * [keepLayout] the result has [next]'s look and art with [current]'s pages and content; without
     * it, [next] is applied as it is (its own sample layout).
     */
    fun apply(current: ThemeSpec, next: ThemeSpec, keepLayout: Boolean): ThemeSpec =
        if (!keepLayout) next else next.copy(scene = mergeScenes(art = next.scene, content = current.scene))

    /**
     * Pages and content from [content], art from [art]. Extra content pages reuse the art of
     * [art]'s last page, so every page keeps a background.
     */
    fun mergeScenes(art: SceneSpec, content: SceneSpec): SceneSpec {
        val pages = content.pages.mapIndexed { i, page ->
            val artPage = art.pages[i.coerceAtMost(art.pages.lastIndex)]
            mergePage(artPage, page)
        }
        return SceneSpec(pages, homePage = content.homePage.coerceIn(0, pages.lastIndex))
    }

    private fun mergePage(artPage: PageSpec, contentPage: PageSpec): PageSpec {
        val ids = HashSet<String>()
        val userLayers = contentPage.layers.filterNot(::isArt)
        userLayers.forEach { ids += it.id }
        // Art layer ids from another theme could clash with the user's ids: keep both, renamed.
        val artLayers = artPage.layers.filter(::isArt).map { layer ->
            if (ids.add(layer.id)) layer else layer.copy(id = uniqueId(layer.id, ids)).also { ids += it.id }
        }
        return contentPage.copy(layers = artLayers + userLayers, parallax = artPage.parallax)
    }

    private fun uniqueId(base: String, taken: Set<String>): String {
        var n = 2
        while ("$base-$n" in taken) n++
        return "$base-$n"
    }
}
