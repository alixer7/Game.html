package com.aura.core.model.theme

import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.Rect
import kotlin.test.Test
import kotlin.test.assertTrue

/**
 * Built-in compositions must fit the reference device (Galaxy S24 Ultra, 384 × 832 dp) inside the
 * launcher shell: below the search bar, above the navigation bar and page indicator. That leaves
 * about 1.56 page widths of height, so every page is authored for at most [REFERENCE_HEIGHT] and
 * no two widgets may overlap at its design height (shorter screens scale the page down instead).
 */
class BuiltInLayoutTest {
    private fun live(page: PageSpec) = page.layers.filter { (it.kind == LayerKind.Widget || it.kind == LayerKind.Interactive) && !it.frame.coversPage }

    private fun overlaps(a: Rect, b: Rect) = a.left < b.right - EPS && b.left < a.right - EPS && a.top < b.bottom - EPS && b.top < a.bottom - EPS

    @Test
    fun pagesFitTheReferenceDevice() {
        val problems = mutableListOf<String>()
        for (theme in BuiltInThemes.all()) for (page in theme.scene.pages) {
            if (page.designHeight > REFERENCE_HEIGHT + EPS) problems += "${page.id}: design height ${page.designHeight} > $REFERENCE_HEIGHT"
            val rects = live(page).map { it.id to it.frame.toRect(page.designHeight) }
            for ((id, r) in rects) {
                if (r.top < -EPS || r.bottom > page.designHeight + EPS) problems += "$id: outside the page (${r.top}..${r.bottom} of ${page.designHeight})"
            }
            for (i in rects.indices) for (j in i + 1 until rects.size) {
                if (overlaps(rects[i].second, rects[j].second)) problems += "${rects[i].first} overlaps ${rects[j].first}"
            }
        }
        assertTrue(problems.isEmpty(), problems.joinToString("\n"))
    }

    private companion object {
        const val REFERENCE_HEIGHT = 1.56f
        const val EPS = 0.001f
    }
}
