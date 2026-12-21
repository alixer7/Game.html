package com.aura.core.model

import com.aura.core.model.color.ArgbColor
import com.aura.core.model.color.ColorMath
import com.aura.core.model.config.AuraConfig
import com.aura.core.model.config.ConfigCodec
import com.aura.core.model.config.ConfigMigrations
import com.aura.core.model.config.DecodeResult
import com.aura.core.model.config.EdgeSide
import com.aura.core.model.config.JsonMigration
import com.aura.core.model.config.LumaPrefs
import com.aura.core.model.edit.EditHistory
import com.aura.core.model.scene.Anchor
import com.aura.core.model.scene.Frame
import com.aura.core.model.scene.LayerContent
import com.aura.core.model.scene.LayerKind
import com.aura.core.model.scene.LayerSpec
import com.aura.core.model.scene.PageSpec
import com.aura.core.model.scene.Rect
import com.aura.core.model.scene.SceneOps
import com.aura.core.model.theme.BuiltInThemes
import com.aura.core.model.theme.ColorRef
import com.aura.core.model.theme.ColorRole
import com.aura.core.model.theme.ThemeMode
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs

class ColorTest {
    @Test fun hexRoundTrip() {
        val c = ArgbColor.parse("#80FF4FA3")
        assertEquals("#80FF4FA3", c.toHex())
        assertEquals(0x80, c.alpha)
        assertEquals(ArgbColor.parse("#FFFFFF"), ArgbColor.White)
        assertEquals(ArgbColor.parse("#fff"), ArgbColor.White)
    }

    @Test fun oklchRoundTripPreservesColour() {
        listOf(0xFF22E4F0.toInt(), 0xFF9B5CFF.toInt(), 0xFF000000.toInt(), 0xFFFFFFFF.toInt(), 0xFFFFB347.toInt()).forEach { argb ->
            val c = ArgbColor(argb)
            val back = c.toOklch().toArgb()
            assertTrue("$c -> $back", abs(c.red - back.red) <= 1 && abs(c.green - back.green) <= 1 && abs(c.blue - back.blue) <= 1)
        }
    }

    @Test fun contrastAndOnColor() {
        assertEquals(21f, ColorMath.contrastRatio(ArgbColor.Black, ArgbColor.White), 0.05f)
        assertEquals(ArgbColor.White, ColorMath.onColor(ArgbColor.rgb(0x101530)))
        assertEquals(ArgbColor.Black, ColorMath.onColor(ArgbColor.rgb(0xFBFAFD)))
    }

    @Test fun saturationAdjustKeepsHue() {
        val c = ArgbColor.rgb(0x22E4F0)
        val desat = ColorMath.adjust(c, 0.3f, 1f)
        assertTrue(desat.toOklch().c < c.toOklch().c)
        assertEquals(c.toOklch().h, desat.toOklch().h, 3f)
    }

    @Test fun colorRefEncoding() {
        assertEquals("cyan", ColorRef.parse("cyan").encode())
        assertEquals("violet@0.35", ColorRef.parse("violet@0.35").encode())
        assertEquals(ColorRole.OnSurfaceMuted, ColorRef.parse("onSurfaceMuted").role)
        assertEquals("#80FFFFFF", ColorRef.parse("#80FFFFFF").encode())
    }
}

class ThemeAndConfigTest {
    @Test fun sixDistinctBuiltInThemes() {
        val themes = BuiltInThemes.all()
        assertEquals(6, themes.size)
        assertEquals(6, themes.map { it.id }.toSet().size)
        // Distinct compositions, not recolours: painters, menu styles and materials differ.
        val painterSets = themes.map { t -> t.scene.pages.flatMap { p -> p.layers.mapNotNull { (it.content as? LayerContent.Artwork)?.painter } }.toSet() }
        assertEquals(6, painterSets.toSet().size)
        assertTrue(themes.map { it.menu.style }.toSet().size >= 5)
        assertTrue(themes.map { it.material("card").kind }.toSet().size >= 5)
        themes.forEach { t ->
            assertTrue("${t.id} needs >= 2 pages", t.scene.pages.size >= 2)
            t.scene.pages.forEach { p -> assertEquals("unique layer ids in ${p.id}", p.layers.size, p.layers.map { it.id }.toSet().size) }
        }
    }

    @Test fun everyThemeRoundTripsThroughJson() {
        BuiltInThemes.all().forEach { theme ->
            val text = ConfigCodec.encodeTheme(theme)
            val back = ConfigCodec.decodeTheme(text).getOrThrow()
            assertEquals(theme, back)
        }
    }

    @Test fun configRoundTrip() {
        val cfg = AuraConfig(theme = BuiltInThemes.livingWorld(), luma = LumaPrefs(floating = true, batteryLowPercent = 20))
        val decoded = ConfigCodec.decode(ConfigCodec.encode(cfg)) as DecodeResult.Success
        assertEquals(cfg, decoded.config)
        assertFalse(decoded.migrated)
    }

    @Test fun unknownFieldsAndEnumValuesAreTolerated() {
        val text = ConfigCodec.encode(AuraConfig()).replaceFirst("{", "{\n  \"futureFeature\": {\"x\": 1},")
            .replace("\"interruption\": \"Balanced\"", "\"interruption\": \"Telepathic\"")
        val decoded = ConfigCodec.decode(text) as DecodeResult.Success
        assertEquals(LumaPrefs().interruption, decoded.config.luma.interruption)
    }

    @Test fun unversionedFileIsMigrated() {
        val legacy = """{"assistant": {"floating": true, "batteryLowPercent": 25}, "edge": {"enabled": true}}"""
        val decoded = ConfigCodec.decode(legacy) as DecodeResult.Success
        assertEquals(0, decoded.fromVersion)
        assertTrue(decoded.migrated)
        assertTrue(decoded.config.luma.floating)
        assertEquals(25, decoded.config.luma.batteryLowPercent)
        assertTrue(decoded.config.edgePanel.enabled)
        assertEquals(ConfigCodec.CURRENT_SCHEMA, decoded.config.schemaVersion)
    }

    @Test fun version1FilesTurnTheEdgePanelOn() {
        val v1 = """{"schemaVersion": 1, "edgePanel": {"enabled": false, "side": "Left"}, "general": {"haptics": false}}"""
        val decoded = ConfigCodec.decode(v1) as DecodeResult.Success
        assertEquals(1, decoded.fromVersion)
        assertTrue(decoded.migrated)
        assertTrue(decoded.config.edgePanel.enabled)
        assertEquals(EdgeSide.Left, decoded.config.edgePanel.side)
        assertFalse(decoded.config.general.haptics)
        // A file without the section gets one.
        val bare = ConfigCodec.decode("""{"schemaVersion": 1}""") as DecodeResult.Success
        assertTrue(bare.config.edgePanel.enabled)
        // From version 2 on, switching it off sticks.
        val v2 = ConfigCodec.decode("""{"schemaVersion": 2, "edgePanel": {"enabled": false}}""") as DecodeResult.Success
        assertFalse(v2.config.edgePanel.enabled)
    }

    @Test fun migrationChainRunsInOrder() {
        val trail = mutableListOf<Int>()
        val chain = ConfigMigrations(
            mapOf(
                0 to JsonMigration { trail += 0; JsonObject(it + ("a" to JsonPrimitive(1))) },
                1 to JsonMigration { trail += 1; JsonObject(it + ("b" to JsonPrimitive(2))) },
            ),
        )
        val out = chain.migrate(JsonObject(emptyMap()), 0, 2)
        assertEquals(listOf(0, 1), trail)
        assertEquals(JsonPrimitive(2), out["schemaVersion"])
        assertEquals(setOf("a", "b", "schemaVersion"), out.jsonObject.keys)
    }

    @Test fun corruptFileReportsFailure() {
        assertTrue(ConfigCodec.decode("{not json") is DecodeResult.Failure)
    }

    @Test fun paletteResolvesRolesAndAlpha() {
        val theme = BuiltInThemes.aurora()
        val p = theme.palette(ThemeMode.Dark)
        val c = p.resolve(ColorRef.parse("primary@0.5"))
        assertEquals(p.neon.emerald.withAlpha(0.5f), c)
        assertTrue(theme.palette(ThemeMode.Light).background.luminance() > p.background.luminance())
    }
}

class EditHistoryTest {
    @Test fun undoRedoWithCoalescing() {
        val h = EditHistory(0)
        h.push(1, "a", nowMs = 1000)
        h.push(2, "drag", coalesceKey = "drag:x", nowMs = 2000)
        h.push(3, "drag", coalesceKey = "drag:x", nowMs = 2100)
        h.push(4, "drag", coalesceKey = "drag:x", nowMs = 2200)
        assertEquals(4, h.current)
        assertEquals(1, h.undo())
        assertEquals(0, h.undo())
        assertEquals(null, h.undo())
        assertEquals(1, h.redo())
        assertEquals(4, h.redo())
        assertFalse(h.canRedo)
    }

    @Test fun newEditClearsRedoAndSealBreaksCoalescing() {
        val h = EditHistory("a")
        h.push("b", "x", "k", nowMs = 0)
        h.seal()
        h.push("c", "x", "k", nowMs = 10)
        assertEquals("b", h.undo())
        h.push("d", "y", nowMs = 20)
        assertFalse(h.canRedo)
        assertEquals("b", h.undo())
    }

    @Test fun limitDropsOldest() {
        val h = EditHistory(0, limit = 3)
        (1..10).forEach { h.push(it, "e$it", nowMs = it * 10_000L) }
        assertEquals(3, h.size)
    }

    @Test fun rewriteChangesEveryStateWithoutAddingSteps() {
        val h = EditHistory("a1")
        h.push("b1", "x", nowMs = 0)
        h.push("c1", "y", nowMs = 10_000)
        h.undo()
        h.rewrite { it.replace('1', '2') }
        assertEquals("b2", h.current)
        assertEquals(1, h.size)
        assertEquals("c2", h.redo())
        assertEquals("b2", h.undo())
        assertEquals("a2", h.undo())
    }
}

class SceneOpsTest {
    private fun layer(id: String, x: Float, y: Float, w: Float = 0.2f, h: Float = 0.2f, depth: Float = 0f, anchor: Anchor = Anchor.Top) =
        LayerSpec(id = id, kind = LayerKind.Widget, frame = Frame(x, y, w, h, anchor), depth = depth, content = LayerContent.Solid(ColorRef.Primary))

    private val ph = 2f

    @Test fun moveRespectsLocksAndBottomAnchors() {
        val page = PageSpec("p", "P", listOf(layer("a", 0.1f, 0.1f), layer("b", 0.1f, 0.1f, anchor = Anchor.Bottom), layer("c", 0.5f, 0.5f).copy(locked = true)))
        val moved = SceneOps.move(page, setOf("a", "b", "c"), 0.1f, 0.2f)
        assertEquals(0.3f, moved.layer("a")!!.frame.y, 1e-4f)
        // Bottom-anchored y is measured upwards, so moving down decreases y.
        assertEquals(-0.1f, moved.layer("b")!!.frame.y, 1e-4f)
        assertEquals(page.layer("c"), moved.layer("c"))
        // Absolute positions moved equally.
        assertEquals(page.layer("b")!!.frame.top(ph) + 0.2f, moved.layer("b")!!.frame.top(ph), 1e-4f)
    }

    @Test fun reorderingAndDepth() {
        val page = PageSpec("p", "P", listOf(layer("a", 0f, 0f, depth = 0f), layer("b", 0f, 0f, depth = 1f), layer("c", 0f, 0f, depth = 2f)))
        assertEquals(listOf("b", "c", "a"), SceneOps.bringToFront(page, "a").drawOrder().map { it.id })
        assertEquals(listOf("c", "a", "b"), SceneOps.sendToBack(page, "c").drawOrder().map { it.id })
        assertEquals(listOf("b", "a", "c"), SceneOps.bringForward(page, "a").drawOrder().map { it.id })
        assertEquals(listOf("a", "c", "b"), SceneOps.reorder(page, "b", 2).drawOrder().map { it.id })
    }

    @Test fun groupAndUngroup() {
        val page = PageSpec("p", "P", listOf(layer("a", 0.1f, 0.1f), layer("b", 0.5f, 0.6f)))
        val grouped = SceneOps.group(page, setOf("a", "b"), "g", ph)
        val g = grouped.layer("g")!!
        assertEquals(Rect(0.1f, 0.1f, 0.7f, 0.8f), g.frame.toRect(ph))
        val moved = SceneOps.move(grouped, setOf("g"), 0.05f, 0f)
        assertEquals(0.15f, moved.layer("a")!!.frame.x, 1e-4f)
        val ungrouped = SceneOps.ungroup(moved, "g")
        assertEquals(null, ungrouped.layer("g"))
        assertTrue(ungrouped.layers.all { it.groupId == null })
        assertEquals(1, SceneOps.removeLayers(grouped, setOf("g")).layers.size.let { if (it == 0) 1 else 0 })
    }

    @Test fun alignAndDistribute() {
        val page = PageSpec("p", "P", listOf(layer("a", 0.1f, 0.1f), layer("b", 0.3f, 0.5f), layer("c", 0.7f, 0.9f)))
        val left = SceneOps.align(page, setOf("a", "b", "c"), SceneOps.Align.Start, ph)
        assertTrue(left.layers.all { abs(it.frame.x - 0.1f) < 1e-4f })
        val shifted = SceneOps.updateLayer(page, "b", { it.copy(frame = it.frame.copy(x = 0.2f)) })
        val dist = SceneOps.distribute(shifted, setOf("a", "b", "c"), horizontal = true, pageHeight = ph)
        assertEquals(0.4f, dist.layer("b")!!.frame.x, 1e-4f)
    }

    @Test fun resizeClampsAndKeepsAspect() {
        val page = PageSpec("p", "P", listOf(layer("a", 0.1f, 0.1f, 0.4f, 0.2f)))
        val r = SceneOps.resize(page, "a", SceneOps.Handle.BottomEnd, -0.5f, 0f, ph)
        assertEquals(0.06f, r.layer("a")!!.frame.width, 1e-4f)
        val k = SceneOps.resize(page, "a", SceneOps.Handle.End, 0.2f, 0f, ph, keepAspect = true)
        assertEquals(0.6f, k.layer("a")!!.frame.width, 1e-4f)
        assertEquals(0.3f, k.layer("a")!!.frame.height, 1e-4f)
    }

    @Test fun snappingFindsPageCentreAndNeighbours() {
        val moving = Rect(0.395f, 0.2f, 0.595f, 0.4f) // centre at 0.495 -> snaps to 0.5
        val res = SceneOps.snap(moving, listOf(Rect(0.1f, 0.405f, 0.3f, 0.6f)), ph)
        assertEquals(0.5f, res.rect.centerX, 1e-4f)
        assertEquals(0.405f, res.rect.bottom, 1e-4f)
        assertEquals(2, res.guides.size)
        assertNotEquals(moving, res.rect)
    }

    @Test fun rotationSnapsNearRightAngles() {
        val page = PageSpec("p", "P", listOf(layer("a", 0f, 0f)))
        assertEquals(90f, SceneOps.rotate(page, "a", 88.5f, snap = 15f).layer("a")!!.rotation, 1e-4f)
        assertEquals(-170f, SceneOps.rotate(page, "a", 190f).layer("a")!!.rotation, 1e-4f)
    }
}
