package com.aura.core.model.theme

import com.aura.core.model.scene.LayerKind
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class ThemeSwitchTest {
    private val aurora = BuiltInThemes.aurora()
    private val pearl = BuiltInThemes.pearl()

    @Test fun keepingTheLayoutKeepsTheUsersContentAndTakesTheNewArt() {
        val result = ThemeSwitch.apply(current = aurora, next = pearl, keepLayout = true)
        assertEquals(pearl.id, result.id)
        assertEquals(pearl.light, result.light, "the look is the new theme's")
        assertEquals(aurora.scene.pages.size, result.scene.pages.size, "the user's pages stay")
        result.scene.pages.forEachIndexed { i, page ->
            val userContent = aurora.scene.pages[i].layers.filterNot(ThemeSwitch::isArt)
            assertEquals(userContent, page.layers.filterNot(ThemeSwitch::isArt), "page $i keeps the user's widgets and apps unchanged")
            val art = pearl.scene.pages[i.coerceAtMost(pearl.scene.pages.lastIndex)].layers.filter(ThemeSwitch::isArt)
            assertEquals(art.map { it.kind to it.content }, page.layers.filter(ThemeSwitch::isArt).map { it.kind to it.content }, "page $i has the new art")
            assertEquals(page.layers.size, page.layers.map { it.id }.toSet().size, "layer ids stay unique")
        }
    }

    @Test fun replacingTheLayoutAppliesTheThemeAsDesigned() {
        assertEquals(pearl, ThemeSwitch.apply(current = aurora, next = pearl, keepLayout = false))
    }

    @Test fun extraPagesBorrowTheLastArtPageAndHomePageIsKept() {
        val base = aurora.scene.pages.first()
        val many = aurora.copy(scene = aurora.scene.copy(pages = List(4) { base.copy(id = "p$it", name = "Page $it") }, homePage = 3))
        val result = ThemeSwitch.apply(current = many, next = pearl, keepLayout = true)
        assertEquals(4, result.scene.pages.size)
        assertEquals(3, result.scene.homePage)
        assertTrue(result.scene.pages.all { p -> p.layers.any { it.kind == LayerKind.Background || it.kind == LayerKind.Artwork } }, "every page keeps a background")
    }
}
