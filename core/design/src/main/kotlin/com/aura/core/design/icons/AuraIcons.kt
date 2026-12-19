package com.aura.core.design.icons

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.addPathNodes
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/** Builder for Aura's line icons: 24×24 grid, 1.75 stroke, round caps; tinted at draw time. */
class IconScope internal constructor(private val b: ImageVector.Builder) {
    fun path(d: String, fill: Boolean = false, width: Float = 1.75f) {
        b.addPath(
            pathData = addPathNodes(d),
            fill = if (fill) SolidColor(Color.Black) else null,
            stroke = if (fill) null else SolidColor(Color.Black),
            strokeLineWidth = width,
            strokeLineCap = StrokeCap.Round,
            strokeLineJoin = StrokeJoin.Round,
        )
    }
    fun circle(cx: Float, cy: Float, r: Float, fill: Boolean = false) = path("M${cx - r} ${cy}a$r $r 0 1 0 ${2 * r} 0a$r $r 0 1 0 ${-2 * r} 0", fill)
    fun line(x1: Float, y1: Float, x2: Float, y2: Float) = path("M$x1 ${y1}L$x2 $y2")
    fun rrect(x: Float, y: Float, w: Float, h: Float, r: Float, fill: Boolean = false) {
        val iw = w - 2 * r; val ih = h - 2 * r
        path("M${x + r} ${y}h${iw}a$r $r 0 0 1 $r ${r}v${ih}a$r $r 0 0 1 ${-r} ${r}h${-iw}a$r $r 0 0 1 ${-r} ${-r}v${-ih}a$r $r 0 0 1 $r ${-r}z", fill)
    }
    fun polygon(points: List<Pair<Float, Float>>, fill: Boolean = false) =
        path(points.mapIndexed { i, (x, y) -> (if (i == 0) "M" else "L") + "$x $y" }.joinToString("") + "z", fill)
}

private fun icon(name: String, autoMirror: Boolean = false, block: IconScope.() -> Unit): ImageVector {
    val b = ImageVector.Builder(name = name, defaultWidth = 24.dp, defaultHeight = 24.dp, viewportWidth = 24f, viewportHeight = 24f, autoMirror = autoMirror)
    IconScope(b).block()
    return b.build()
}

private fun radial(n: Int, cx: Float, cy: Float, r: (Int) -> Float, offset: Double = -PI / 2): List<Pair<Float, Float>> =
    (0 until n).map { i -> val a = offset + i * 2 * PI / n; (cx + cos(a) * r(i)).toFloat() to (cy + sin(a) * r(i)).toFloat() }

/** Gear outline with [teeth] flat-topped teeth. */
private fun gearPoints(teeth: Int, outer: Float, inner: Float): List<Pair<Float, Float>> {
    val pts = ArrayList<Pair<Float, Float>>()
    val step = 2 * PI / teeth
    for (i in 0 until teeth) {
        val a = i * step - PI / 2
        val w = step * 0.22
        fun p(ang: Double, r: Float) = (12 + cos(ang) * r).toFloat() to (12 + sin(ang) * r).toFloat()
        pts += p(a - step / 2 + w * 0.6, inner); pts += p(a - w, outer); pts += p(a + w, outer); pts += p(a + step / 2 - w * 0.6, inner)
    }
    return pts
}

object AuraIcons {
    val Home = icon("home") { path("M3.5 10.5 12 3.8l8.5 6.7"); path("M5.8 9v10.2a.8.8 0 0 0 .8.8h3.4v-5.5h4v5.5h3.4a.8.8 0 0 0 .8-.8V9") }
    val Apps = icon("apps") { rrect(3.5f, 3.5f, 7f, 7f, 2f); rrect(13.5f, 3.5f, 7f, 7f, 2f); rrect(3.5f, 13.5f, 7f, 7f, 2f); circle(17f, 17f, 3.5f) }
    val Folder = icon("folder") { path("M3.5 7.2c0-1 .8-1.7 1.7-1.7h4.1l2 2.1h7.5c1 0 1.7.8 1.7 1.7v8.5c0 1-.8 1.7-1.7 1.7H5.2c-1 0-1.7-.8-1.7-1.7z") }
    val Phone = icon("phone", true) { path("M5 4.5c0-.6.4-1 1-1h2.6c.4 0 .8.3.9.7l.9 3.3c.1.4 0 .8-.3 1L8.7 9.7a11.5 11.5 0 0 0 5.6 5.6l1.2-1.4c.3-.3.7-.4 1-.3l3.3.9c.4.1.7.5.7.9V18c0 .6-.4 1-1 1h-1C11.3 19 5 12.7 5 5z") }
    val Settings = icon("settings") { polygon(gearPoints(8, 9.2f, 7.1f)); circle(12f, 12f, 3f) }
    val Search = icon("search") { circle(10.5f, 10.5f, 6f); line(15f, 15f, 20f, 20f) }
    val Close = icon("close") { line(6f, 6f, 18f, 18f); line(18f, 6f, 6f, 18f) }
    val Window = icon("window") { rrect(5f, 5f, 14f, 14f, 2.5f) }
    val Minimize = icon("minimize") { line(6f, 17.5f, 18f, 17.5f) }
    val Pin = icon("pin") { path("M9 3.5h6l-1 5 3 3V13H7v-1.5l3-3z"); line(12f, 13f, 12f, 20.5f) }
    val Star = icon("star") { polygon(radial(10, 12f, 12.5f, { if (it % 2 == 0) 9f else 3.9f })) }
    val StarFilled = icon("star_filled") { polygon(radial(10, 12f, 12.5f, { if (it % 2 == 0) 9f else 3.9f }), fill = true) }
    val Trash = icon("trash") { path("M4.5 6.5h15"); path("M9.5 6.5V4.8c0-.7.5-1.3 1.3-1.3h2.4c.8 0 1.3.6 1.3 1.3v1.7"); path("M6.5 6.5l.8 12c.1.9.8 1.5 1.7 1.5h6c.9 0 1.6-.6 1.7-1.5l.8-12"); line(10f, 10.5f, 10f, 16.5f); line(14f, 10.5f, 14f, 16.5f) }
    val Share = icon("share") { circle(18f, 5.5f, 2.5f); circle(6f, 12f, 2.5f); circle(18f, 18.5f, 2.5f); line(8.2f, 10.8f, 15.8f, 6.7f); line(8.2f, 13.2f, 15.8f, 17.3f) }
    val Copy = icon("copy") { rrect(8.5f, 8.5f, 11.5f, 11.5f, 2f); path("M15.5 8.5V5.5c0-1.1-.9-2-2-2h-8c-1.1 0-2 .9-2 2v8c0 1.1.9 2 2 2h3") }
    val Cut = icon("cut") { circle(6.5f, 17.5f, 2.8f); circle(17.5f, 17.5f, 2.8f); line(8.5f, 15.5f, 18f, 4f); line(15.5f, 15.5f, 6f, 4f) }
    val Paste = icon("paste") { rrect(5f, 4.5f, 14f, 16f, 2f); rrect(9f, 3f, 6f, 3.5f, 1.2f) }
    val Edit = icon("edit") { path("M4.5 19.5l1-4.2L15.8 5a2 2 0 0 1 2.8 0l.4.4a2 2 0 0 1 0 2.8L8.7 18.5z"); line(13.5f, 7.3f, 16.7f, 10.5f) }
    val Sort = icon("sort") { path("M7 4v16M3.5 16.5 7 20l3.5-3.5"); path("M17 20V4M13.5 7.5 17 4l3.5 3.5") }
    val Filter = icon("filter") { path("M4 5h16l-6.2 7.3v5.2l-3.6 2v-7.2z") }
    val Back = icon("back", true) { path("M19.5 12h-15M10.5 6l-6 6 6 6") }
    val ChevronRight = icon("chevron_right", true) { path("M9.5 5.5 16 12l-6.5 6.5") }
    val ChevronLeft = icon("chevron_left", true) { path("M14.5 5.5 8 12l6.5 6.5") }
    val ChevronDown = icon("chevron_down") { path("M5.5 9.5 12 16l6.5-6.5") }
    val ChevronUp = icon("chevron_up") { path("M5.5 14.5 12 8l6.5 6.5") }
    val More = icon("more") { circle(12f, 5.5f, 1.4f, true); circle(12f, 12f, 1.4f, true); circle(12f, 18.5f, 1.4f, true) }
    val Plus = icon("plus") { line(12f, 5f, 12f, 19f); line(5f, 12f, 19f, 12f) }
    val Minus = icon("minus") { line(5f, 12f, 19f, 12f) }
    val Check = icon("check") { path("M4.5 12.5 9.5 17.5 19.5 6.5") }
    val Info = icon("info") { circle(12f, 12f, 8.5f); line(12f, 11f, 12f, 16.5f); circle(12f, 7.8f, 1f, true) }
    val Warning = icon("warning") { path("M10.3 4.9c.8-1.3 2.6-1.3 3.4 0l7 12.1c.8 1.3-.2 3-1.7 3h-14c-1.5 0-2.5-1.7-1.7-3z"); line(12f, 9.5f, 12f, 13.5f); circle(12f, 16.6f, 1f, true) }
    val Lock = icon("lock") { rrect(5f, 10.5f, 14f, 10f, 2.5f); path("M8 10.5V7.5a4 4 0 0 1 8 0v3") }
    val Unlock = icon("unlock") { rrect(5f, 10.5f, 14f, 10f, 2.5f); path("M8 10.5V7.5a4 4 0 0 1 7.6-1.7") }
    val Layers = icon("layers") { path("M12 3.5 20.5 8 12 12.5 3.5 8z"); path("M3.5 12 12 16.5 20.5 12"); path("M3.5 16 12 20.5 20.5 16") }
    val Palette = icon("palette") { path("M12 3.5a8.5 8.5 0 1 0 0 17c1.1 0 1.8-.9 1.5-1.9-.4-1.3.6-2.6 2-2.6h1.6c2 0 3.4-1.6 3.4-3.6C20.5 7.6 16.7 3.5 12 3.5z"); circle(7.8f, 11f, 1.2f, true); circle(10.5f, 7.5f, 1.2f, true); circle(15f, 7.8f, 1.2f, true) }
    val Bulb = icon("bulb") { path("M9 17.5h6M9.8 20.5h4.4"); path("M12 3.5a6 6 0 0 0-3.6 10.8c.6.5 1 1.2 1 2V17h5.2v-.7c0-.8.4-1.5 1-2A6 6 0 0 0 12 3.5z") }
    val Shapes = icon("shapes") { circle(8f, 8f, 4.5f); rrect(12.5f, 12.5f, 8f, 8f, 1.5f); path("M16.5 3.5l4 6.5h-8z") }
    val Motion = icon("motion") { path("M3 12c2-5 4-5 6 0s4 5 6 0 4-5 6 0") }
    val Image = icon("image") { rrect(3.5f, 4.5f, 17f, 15f, 2.5f); circle(9f, 9.5f, 1.8f); path("M3.5 17l5-5 4 4 3-3 5 5") }
    val Widgets = icon("widgets") { rrect(3.5f, 3.5f, 7f, 7f, 2f); rrect(3.5f, 13.5f, 7f, 7f, 2f); rrect(13.5f, 13.5f, 7f, 7f, 2f); path("M17 3.5v7M13.5 7h7") }
    val Hand = icon("hand") { path("M9 11V5.8a1.5 1.5 0 0 1 3 0V10m0-.5V4.8a1.5 1.5 0 0 1 3 0V10m0-3.7a1.5 1.5 0 0 1 3 0V14c0 3.6-2.6 6.5-6 6.5-2 0-3.5-.9-4.6-2.4L5 14.3a1.5 1.5 0 0 1 2.3-1.9L9 14") }
    val Spark = icon("spark") { path("M12 3.5c.6 3.7 1.8 5 5.5 5.6-3.7.6-4.9 1.9-5.5 5.6-.6-3.7-1.8-5-5.5-5.6 3.7-.6 4.9-1.9 5.5-5.6z"); path("M18 14.5c.3 1.6.9 2.2 2.5 2.5-1.6.3-2.2.9-2.5 2.5-.3-1.6-.9-2.2-2.5-2.5 1.6-.3 2.2-.9 2.5-2.5z") }
    val Refresh = icon("refresh") { path("M19.5 12a7.5 7.5 0 1 1-2.2-5.3"); path("M19.5 4.5v4h-4") }
    val Eye = icon("eye") { path("M2.5 12s3.5-6.5 9.5-6.5S21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z"); circle(12f, 12f, 3f) }
    val EyeOff = icon("eye_off") { path("M4 4l16 16"); path("M9.9 5.8A9.8 9.8 0 0 1 12 5.5c6 0 9.5 6.5 9.5 6.5a17 17 0 0 1-2.6 3.4M6.6 7.3A16.8 16.8 0 0 0 2.5 12S6 18.5 12 18.5a9 9 0 0 0 4.4-1.1"); path("M9.9 9.9a3 3 0 0 0 4.2 4.2") }
    val Battery = icon("battery") { rrect(3f, 7f, 16f, 10f, 2.5f); path("M21 10.5v3") }
    val Cpu = icon("cpu") { rrect(6.5f, 6.5f, 11f, 11f, 2f); rrect(9.5f, 9.5f, 5f, 5f, 1f); path("M9.5 3.5v3M14.5 3.5v3M9.5 17.5v3M14.5 17.5v3M3.5 9.5h3M3.5 14.5h3M17.5 9.5h3M17.5 14.5h3") }
    val Memory = icon("memory") { rrect(3f, 7f, 18f, 9f, 1.5f); path("M6.5 16v2.5M10 16v2.5M14 16v2.5M17.5 16v2.5"); rrect(6f, 9.5f, 3f, 4f, .5f); rrect(10.5f, 9.5f, 3f, 4f, .5f); rrect(15f, 9.5f, 3f, 4f, .5f) }
    val Storage = icon("storage") { path("M4.5 6.5c0-1.7 3.4-3 7.5-3s7.5 1.3 7.5 3-3.4 3-7.5 3-7.5-1.3-7.5-3z"); path("M4.5 6.5v11c0 1.7 3.4 3 7.5 3s7.5-1.3 7.5-3v-11"); path("M4.5 12c0 1.7 3.4 3 7.5 3s7.5-1.3 7.5-3") }
    val Network = icon("network") { path("M8 20V5M4.5 8.5 8 5l3.5 3.5"); path("M16 4v15M12.5 15.5 16 19l3.5-3.5") }
    val Wifi = icon("wifi") { path("M2.5 9a14 14 0 0 1 19 0"); path("M5.5 12.5a9.5 9.5 0 0 1 13 0"); path("M8.6 16a5 5 0 0 1 6.8 0"); circle(12f, 19f, 1.1f, true) }
    val Thermometer = icon("thermometer") { path("M10 13.5V5.5a2 2 0 0 1 4 0v8a4 4 0 1 1-4 0z"); line(12f, 9f, 12f, 16f) }
    val Mic = icon("mic") { rrect(9f, 3.5f, 6f, 11f, 3f); path("M5.5 11.5a6.5 6.5 0 0 0 13 0"); line(12f, 18f, 12f, 20.5f) }
    val MicOff = icon("mic_off") { rrect(9f, 3.5f, 6f, 11f, 3f); line(4f, 4f, 20f, 20f); path("M5.5 11.5a6.5 6.5 0 0 0 11 4.7"); line(12f, 18f, 12f, 20.5f) }
    val Send = icon("send", true) { path("M4 12 20 4.5 13.5 20l-2.2-6.3z"); line(11.3f, 13.7f, 20f, 4.5f) }
    val Message = icon("message") { path("M6.5 4.5h11a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H11l-4.5 3.5v-3.5a2 2 0 0 1-2-2v-8a2 2 0 0 1 2-2z") }
    val Mail = icon("mail") { rrect(3.5f, 5.5f, 17f, 13f, 2.2f); path("M4.5 7.5l7.5 5.5 7.5-5.5") }
    val Person = icon("person") { circle(12f, 8f, 3.8f); path("M4.5 20c.8-3.8 3.8-6 7.5-6s6.7 2.2 7.5 6") }
    val PersonAdd = icon("person_add") { circle(10f, 8f, 3.6f); path("M3 20c.7-3.6 3.6-5.7 7-5.7 1.6 0 3.1.5 4.3 1.3"); path("M18 13.5v6M15 16.5h6") }
    val People = icon("people") { circle(9f, 8.5f, 3.3f); path("M2.8 19.5c.7-3.2 3.2-5 6.2-5s5.5 1.8 6.2 5"); circle(17f, 8f, 2.6f); path("M16.5 13.3c2.5 0 4.2 1.6 4.7 4.2") }
    val Contacts = icon("contacts") { rrect(5f, 3.5f, 13.5f, 17f, 2f); circle(11.75f, 10f, 2.5f); path("M8 16.5c.5-2 2-3 3.75-3s3.25 1 3.75 3"); path("M18.5 7.5H20M18.5 12H20M18.5 16.5H20") }
    val CallEnd = icon("call_end") { path("M3.5 14.5c4.7-4.6 12.3-4.6 17 0l-1.6 2.6-3.3-1.2-.4-2.5a11 11 0 0 0-6.4 0l-.4 2.5-3.3 1.2z") }
    val Dialpad = icon("dialpad") { for (r in 0..2) for (c in 0..2) circle(7f + c * 5f, 5f + r * 5f, 1.3f, true); circle(12f, 20f, 1.3f, true) }
    val Backspace = icon("backspace", true) { path("M8.5 5.5h10c1.1 0 2 .9 2 2v9c0 1.1-.9 2-2 2h-10L3.5 12z"); path("M11.5 9.5l5 5M16.5 9.5l-5 5") }
    val Play = icon("play") { path("M8 5.5v13l10.5-6.5z", fill = true) }
    val Pause = icon("pause") { rrect(7f, 5f, 3.5f, 14f, 1f, true); rrect(13.5f, 5f, 3.5f, 14f, 1f, true) }
    val Next = icon("next") { path("M6 6v12l8.5-6z", fill = true); line(17.5f, 6f, 17.5f, 18f) }
    val Previous = icon("previous") { path("M18 6v12l-8.5-6z", fill = true); line(6.5f, 6f, 6.5f, 18f) }
    val Sun = icon("sun") { circle(12f, 12f, 4f); radial(8, 12f, 12f, { 6.6f }).zip(radial(8, 12f, 12f, { 8.9f })).forEach { (a, b) -> line(a.first, a.second, b.first, b.second) } }
    val Moon = icon("moon") { path("M19.5 14.5A8 8 0 0 1 9.5 4.5a8 8 0 1 0 10 10z") }
    val Cloud = icon("cloud") { path("M7 18.5h10a4 4 0 0 0 .6-8 5.5 5.5 0 0 0-10.6 1.2A3.4 3.4 0 0 0 7 18.5z") }
    val Rain = icon("rain") { path("M7 14.5h10a4 4 0 0 0 .6-8 5.5 5.5 0 0 0-10.6 1.2A3.4 3.4 0 0 0 7 14.5z"); line(9f, 17f, 8f, 20f); line(13f, 17f, 12f, 20f); line(17f, 17f, 16f, 20f) }
    val Snow = icon("snow") { path("M7 14.5h10a4 4 0 0 0 .6-8 5.5 5.5 0 0 0-10.6 1.2A3.4 3.4 0 0 0 7 14.5z"); circle(8.5f, 18.5f, .9f, true); circle(12f, 20f, .9f, true); circle(15.5f, 18.5f, .9f, true) }
    val Storm = icon("storm") { path("M7 14.5h10a4 4 0 0 0 .6-8 5.5 5.5 0 0 0-10.6 1.2A3.4 3.4 0 0 0 7 14.5z"); path("M12.5 15.5 10.5 19h3l-2 3") }
    val Fog = icon("fog") { path("M7 12.5h10a4 4 0 0 0 .6-8 5.5 5.5 0 0 0-10.6 1.2A3.4 3.4 0 0 0 7 12.5z"); line(5f, 16f, 19f, 16f); line(7f, 19.5f, 17f, 19.5f) }
    val Bolt = icon("bolt") { path("M13 3 5.5 13.5H12l-1 7.5 7.5-10.5H12z") }
    val Pulse = icon("pulse") { path("M3 12h4l2.5-6 4 12 2.5-6H21") }
    val Briefcase = icon("briefcase") { rrect(3.5f, 7.5f, 17f, 12f, 2.5f); path("M9 7.5V5.8c0-.7.6-1.3 1.3-1.3h3.4c.7 0 1.3.6 1.3 1.3v1.7"); path("M3.5 12.5h17") }
    val ViewGrid = icon("view_grid") { rrect(4f, 4f, 7f, 7f, 1.5f); rrect(13f, 4f, 7f, 7f, 1.5f); rrect(4f, 13f, 7f, 7f, 1.5f); rrect(13f, 13f, 7f, 7f, 1.5f) }
    val ViewList = icon("view_list") { line(9f, 6.5f, 20f, 6.5f); line(9f, 12f, 20f, 12f); line(9f, 17.5f, 20f, 17.5f); circle(5f, 6.5f, 1.1f, true); circle(5f, 12f, 1.1f, true); circle(5f, 17.5f, 1.1f, true) }
    val ViewCards = icon("view_cards") { rrect(3.5f, 4f, 17f, 7f, 2f); rrect(3.5f, 13f, 17f, 7f, 2f) }
    val Clock = icon("clock") { circle(12f, 12f, 8.5f); path("M12 7.5V12l3 2") }
    val Calendar = icon("calendar") { rrect(3.5f, 5f, 17f, 15.5f, 2.5f); path("M3.5 10h17M8 3v4M16 3v4") }
    val Timer = icon("timer") { circle(12f, 13.5f, 7f); path("M12 10v3.5l2 1.5"); path("M9.5 3.5h5"); line(18.5f, 6f, 17.2f, 7.3f) }
    val Note = icon("note") { path("M5.5 4.5h13a1 1 0 0 1 1 1V14l-5.5 5.5H5.5a1 1 0 0 1-1-1v-13a1 1 0 0 1 1-1z"); path("M19.5 14H15a1 1 0 0 0-1 1v4.5"); line(8f, 9f, 16f, 9f); line(8f, 12.5f, 12.5f, 12.5f) }
    val Bell = icon("bell") { path("M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 1.5h-15z"); path("M10 20.5a2.2 2.2 0 0 0 4 0") }
    val Shield = icon("shield") { path("M12 3.5 19 6v5.5c0 4.3-3 7.7-7 9-4-1.3-7-4.7-7-9V6z"); path("M9 12l2 2 4-4") }
    val Download = icon("download") { path("M12 4v11M7.5 10.5 12 15l4.5-4.5"); path("M4.5 19.5h15") }
    val Upload = icon("upload") { path("M12 15V4M7.5 8.5 12 4l4.5 4.5"); path("M4.5 19.5h15") }
    val Archive = icon("archive") { rrect(3.5f, 4f, 17f, 4.5f, 1.2f); path("M5 8.5v10a1.5 1.5 0 0 0 1.5 1.5h11a1.5 1.5 0 0 0 1.5-1.5v-10"); path("M10 12.5h4") }
    val Music = icon("music") { path("M9 18V6l10-2v12"); circle(6.5f, 18f, 2.5f); circle(16.5f, 16f, 2.5f) }
    val Video = icon("video") { rrect(3.5f, 6f, 12.5f, 12f, 2.5f); path("M16 10.5l4.5-2.5v8l-4.5-2.5z") }
    val Document = icon("document") { path("M6.5 3.5h7l4.5 4.5v11a1.5 1.5 0 0 1-1.5 1.5h-10A1.5 1.5 0 0 1 5 19V5a1.5 1.5 0 0 1 1.5-1.5z"); path("M13.5 3.5V8H18"); line(8.5f, 12.5f, 15.5f, 12.5f); line(8.5f, 16f, 13.5f, 16f) }
    val Package = icon("package") { path("M12 3.5 20 7.5v9L12 20.5 4 16.5v-9z"); path("M4 7.5 12 11.5 20 7.5M12 11.5v9") }
    val Flashlight = icon("flashlight") { path("M8 3.5h8v3l-2 3.5v10.5h-4V10L8 6.5z"); line(12f, 13f, 12f, 15f) }
    val Screenshot = icon("screenshot") { path("M4 8V5.5A1.5 1.5 0 0 1 5.5 4H8M16 4h2.5A1.5 1.5 0 0 1 20 5.5V8M20 16v2.5a1.5 1.5 0 0 1-1.5 1.5H16M8 20H5.5A1.5 1.5 0 0 1 4 18.5V16"); circle(12f, 12f, 3f) }
    val Power = icon("power") { path("M12 3.5v8"); path("M7.2 6.2a7.5 7.5 0 1 0 9.6 0") }
    val External = icon("external", true) { path("M14 4.5h5.5V10"); path("M19.5 4.5 11 13"); path("M18 14v4.5a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 4 18.5v-11A1.5 1.5 0 0 1 5.5 6H10") }
    val Drag = icon("drag") { for (r in 0..2) { circle(9f, 6f + r * 6f, 1.3f, true); circle(15f, 6f + r * 6f, 1.3f, true) } }
    val Undo = icon("undo", true) { path("M9 5 4.5 9.5 9 14"); path("M4.5 9.5H14a5.5 5.5 0 0 1 0 11h-3") }
    val Redo = icon("redo", true) { path("M15 5l4.5 4.5L15 14"); path("M19.5 9.5H10a5.5 5.5 0 0 0 0 11h3") }
    val Group = icon("group") { rrect(3.5f, 3.5f, 10f, 10f, 2f); rrect(10.5f, 10.5f, 10f, 10f, 2f) }
    val Align = icon("align") { line(12f, 3.5f, 12f, 20.5f); rrect(6f, 6f, 12f, 4.5f, 1.2f); rrect(8f, 13.5f, 8f, 4.5f, 1.2f) }
    val Globe = icon("globe") { circle(12f, 12f, 8.5f); path("M3.5 12h17"); path("M12 3.5c2.5 2.3 3.6 5.2 3.6 8.5s-1.1 6.2-3.6 8.5c-2.5-2.3-3.6-5.2-3.6-8.5S9.5 5.8 12 3.5z") }
    val Luma = icon("luma") { path("M12 5c3.9 0 6.5 3 6.5 6.8 0 4.2-3 7.7-6.5 7.7s-6.5-3.5-6.5-7.7C5.5 8 8.1 5 12 5z"); circle(10f, 11.5f, 1f, true); circle(14f, 11.5f, 1f, true); path("M8.2 3.4c2.4-.9 5.2-.9 7.6 0"); path("M5.6 13 3.6 14.6M18.4 13l2 1.6") }
    val Block = icon("block") { circle(12f, 12f, 8.5f); line(6f, 6f, 18f, 18f) }
    val Speaker = icon("speaker") { path("M4.5 9.5h3l4.5-4v13l-4.5-4h-3z"); path("M15.5 9a4 4 0 0 1 0 6"); path("M18 6.5a7.5 7.5 0 0 1 0 11") }
    val Hold = icon("hold") { circle(12f, 12f, 8.5f); line(10f, 9f, 10f, 15f); line(14f, 9f, 14f, 15f) }
    val CallIncoming = icon("call_incoming", true) { line(17.5f, 6.5f, 7f, 17f); path("M7 10.5V17h6.5") }
    val CallOutgoing = icon("call_outgoing", true) { line(6.5f, 17.5f, 17f, 7f); path("M10.5 7H17v6.5") }
    val CallMissed = icon("call_missed", true) { path("M4.5 8.5l7.5 7.5 7.5-7.5"); path("M4.5 13V8.5H9") }
    val Bluetooth = icon("bluetooth") { path("M7 7.5l10 9-5 4.5V3l5 4.5-10 9") }
    val Merge = icon("merge") { path("M7 4.5v3.5c0 3 5 4 5 7.5v4"); path("M17 4.5v3.5c0 3-5 4-5 7.5"); path("M9.5 17l2.5 2.5 2.5-2.5") }
    val Swap = icon("swap") { path("M5.5 8.5h12l-3.5-3.5"); path("M18.5 15.5h-12l3.5 3.5") }
    val Voicemail = icon("voicemail") { circle(7f, 12f, 3.5f); circle(17f, 12f, 3.5f); line(7f, 15.5f, 17f, 15.5f) }
    val Heart = icon("heart") { path("M12 19.5S4 15 4 9.3A4.2 4.2 0 0 1 12 7.2a4.2 4.2 0 0 1 8 2.1c0 5.7-8 10.2-8 10.2z") }
    val History = icon("history") { path("M4.5 12a7.5 7.5 0 1 0 2.2-5.3"); path("M4.5 4.5v4h4"); path("M12 8v4l2.5 1.5") }
    val Tune = icon("tune") { path("M4 7h9M17 7h3"); circle(15f, 7f, 2f); path("M4 17h3M11 17h9"); circle(9f, 17f, 2f); path("M4 12h12"); circle(18f, 12f, 2f) }
    val SdCard = icon("sd_card") { path("M8 3.5h8.5A1.5 1.5 0 0 1 18 5v14a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 6 19V5.5z"); path("M10 7v2.5M13 7v2.5M16 7v2.5") }
    val Split = icon("split") { rrect(4f, 3.5f, 16f, 17f, 2.5f); line(4f, 12f, 20f, 12f) }
    val Recents = icon("recents") { rrect(4.5f, 7f, 15f, 13f, 2.5f); path("M7 4.5h10") }
    val Nfc = icon("nfc") { path("M6 8.5a8 8 0 0 1 0 7M9.5 6.5a11 11 0 0 1 0 11M13 4.5a14 14 0 0 1 0 15") }
    val Dnd = icon("dnd") { circle(12f, 12f, 8.5f); line(8f, 12f, 16f, 12f) }
    val Key = icon("key") { circle(8f, 12f, 4f); path("M12 12h8.5M17 12v3M20 12v2") }
    val Attach = icon("attach") { path("M19.5 11.5l-7.6 7.6a4.9 4.9 0 0 1-7-7l8-8a3.3 3.3 0 0 1 4.6 4.6l-7.8 7.9a1.6 1.6 0 0 1-2.3-2.3l7.1-7.1") }
    val Camera = icon("camera") { rrect(3.5f, 6.5f, 17f, 13f, 2.5f); path("M8.5 6.5l1.5-2.5h4l1.5 2.5"); circle(12f, 13f, 3.5f) }
    val Expand = icon("expand") { path("M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5") }
    val Text = icon("text") { path("M5 6V4.5h14V6M12 4.5v15M9 19.5h6") }
    val Particles = icon("particles") { circle(6f, 7f, 1.2f, true); circle(17f, 5f, 1f, true); circle(12f, 12f, 1.6f, true); circle(7f, 18f, 1f, true); circle(18f, 16f, 1.4f, true) }
    val Gauge = icon("gauge") { path("M4.5 17a8.5 8.5 0 1 1 15 0"); path("M12 13l4-5"); circle(12f, 13f, 1.3f, true) }
    val Library = icon("library") { path("M4.5 4.5h3v15h-3zM10 4.5h3v15h-3z"); path("M15.5 5.2l2.9-.8 3.9 14.5-2.9.8z") }
    val Sliders = Tune
    val Fire = icon("fire") { path("M12 20.5c-3.6 0-6-2.4-6-5.7 0-3.6 3-5.4 3.6-9.3 2.4 1.5 3.6 3.7 3.4 6 1-.6 1.8-1.7 2-3 1.9 1.6 3 3.9 3 6.3 0 3.3-2.4 5.7-6 5.7z") }
    val Leaf = icon("leaf") { path("M5 19c0-8 5-13.5 14.5-14-.3 9.6-5.8 14.5-13.8 14.5"); path("M5 19c3-3.5 6-6 9-8") }
    val Sim = icon("sim") { path("M7.5 3.5h7L18 7v12.5a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 6 19.5V5a1.5 1.5 0 0 1 1.5-1.5z"); rrect(8.5f, 11f, 7f, 6.5f, 1f) }
    val Quote = icon("quote") { path("M9.5 7.5c-2.6.6-4 2.5-4 5.3V17h4v-4h-2.3"); path("M18.5 7.5c-2.6.6-4 2.5-4 5.3V17h4v-4h-2.3") }

    private val byKey: Map<String, ImageVector> by lazy {
        mapOf(
            "home" to Home, "apps" to Apps, "library" to Library, "folder" to Folder, "files" to Folder, "phone" to Phone, "comms" to Phone,
            "settings" to Settings, "search" to Search, "close" to Close, "window" to Window, "minimize" to Minimize, "pin" to Pin,
            "star" to Star, "trash" to Trash, "share" to Share, "copy" to Copy, "cut" to Cut, "paste" to Paste, "edit" to Edit,
            "sort" to Sort, "filter" to Filter, "plus" to Plus, "check" to Check, "info" to Info, "warning" to Warning,
            "lock" to Lock, "layers" to Layers, "palette" to Palette, "bulb" to Bulb, "light" to Bulb, "shapes" to Shapes,
            "motion" to Motion, "image" to Image, "wallpaper" to Image, "widgets" to Widgets, "hand" to Hand, "spark" to Spark,
            "refresh" to Refresh, "eye" to Eye, "battery" to Battery, "cpu" to Cpu, "memory" to Memory, "storage" to Storage,
            "network" to Network, "wifi" to Wifi, "thermometer" to Thermometer, "mic" to Mic, "send" to Send, "message" to Message,
            "person" to Person, "people" to People, "contacts" to Contacts, "dialpad" to Dialpad, "play" to Play, "pause" to Pause,
            "sun" to Sun, "moon" to Moon, "cloud" to Cloud, "rain" to Rain, "snow" to Snow, "bolt" to Bolt, "pulse" to Pulse,
            "briefcase" to Briefcase, "clock" to Clock, "calendar" to Calendar, "timer" to Timer, "note" to Note, "notes" to Note,
            "bell" to Bell, "shield" to Shield, "archive" to Archive, "music" to Music, "video" to Video, "document" to Document,
            "package" to Package, "flashlight" to Flashlight, "screenshot" to Screenshot, "power" to Power, "luma" to Luma,
            "heart" to Heart, "history" to History, "tune" to Tune, "split" to Split, "recents" to Recents, "globe" to Globe,
            "camera" to Camera, "text" to Text, "particles" to Particles, "gauge" to Gauge, "fire" to Fire, "leaf" to Leaf,
            "game" to Spark, "grid" to ViewGrid, "list" to ViewList, "cards" to ViewCards, "dnd" to Dnd, "nfc" to Nfc,
            "key" to Key, "quote" to Quote, "speaker" to Speaker, "storm" to Storm, "fog" to Fog,
        )
    }

    /** Icon for a name used in configuration files; unknown names fall back to the spark. */
    fun named(name: String?): ImageVector = byKey[name?.lowercase()] ?: Spark

    val names: Set<String> get() = byKey.keys
}
