package com.aura.core.design.shape

import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.CutCornerShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Matrix
import androidx.compose.ui.graphics.Outline
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.aura.core.model.theme.ShapeSpec
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sign
import kotlin.math.sin

/** Converts a model shape to a Compose [Shape]. [phase] animates organic shapes (seconds). */
fun ShapeSpec.toShape(phase: Float = 0f): Shape = when (this) {
    is ShapeSpec.Rounded -> if (smoothing <= 0.01f && topStart == null && topEnd == null && bottomEnd == null && bottomStart == null) {
        RoundedCornerShape(radius.dp)
    } else SmoothRoundedShape(radius, topStart, topEnd, bottomEnd, bottomStart, smoothing)
    ShapeSpec.Circle -> CircleShape
    ShapeSpec.Ellipse -> EllipseShape
    ShapeSpec.Capsule -> RoundedCornerShape(50)
    is ShapeSpec.Polygon -> PolygonShape(sides.coerceIn(3, 16), rounding.coerceIn(0f, 1f), rotation)
    is ShapeSpec.Star -> StarShape(points.coerceIn(3, 24), innerRatio.coerceIn(0.2f, 0.95f), rounding.coerceIn(0f, 1f), rotation)
    is ShapeSpec.Blob -> BlobShape(seed, lobes.coerceIn(3, 12), wobble.coerceIn(0f, 0.4f), if (animate) phase else 0f)
    is ShapeSpec.Cut -> CutCornerShape(cut.dp)
    is ShapeSpec.Squircle -> SquircleShape(exponent.coerceIn(2f, 12f))
    is ShapeSpec.Path -> SvgPathShape(svg)
}

object EllipseShape : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline =
        Outline.Generic(Path().apply { addOval(Rect(Offset.Zero, size)) })
}

/**
 * Rounded rectangle with "continuous" corners: with smoothing > 0 each corner curve starts further
 * along the edges and eases in, avoiding the visible kink of circular corners.
 */
class SmoothRoundedShape(
    private val radius: Float,
    private val topStart: Float? = null,
    private val topEnd: Float? = null,
    private val bottomEnd: Float? = null,
    private val bottomStart: Float? = null,
    private val smoothing: Float = 0.6f,
) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val ltr = layoutDirection == LayoutDirection.Ltr
        fun px(v: Float?) = with(density) { (v ?: radius).dp.toPx() }
        val tl = px(if (ltr) topStart else topEnd)
        val tr = px(if (ltr) topEnd else topStart)
        val br = px(if (ltr) bottomEnd else bottomStart)
        val bl = px(if (ltr) bottomStart else bottomEnd)
        return Outline.Generic(smoothRoundRect(size, tl, tr, br, bl, smoothing))
    }

    override fun equals(other: Any?) = other is SmoothRoundedShape && other.radius == radius && other.topStart == topStart &&
        other.topEnd == topEnd && other.bottomEnd == bottomEnd && other.bottomStart == bottomStart && other.smoothing == smoothing
    override fun hashCode() = listOf(radius, topStart, topEnd, bottomEnd, bottomStart, smoothing).hashCode()

    companion object {
        fun smoothRoundRect(size: Size, tl0: Float, tr0: Float, br0: Float, bl0: Float, smoothing: Float): Path {
            val w = size.width; val h = size.height
            val s = smoothing.coerceIn(0f, 1f)
            val limit = min(w, h) / 2f
            // Corner extent along each edge grows with smoothing but never beyond half the side.
            fun ext(r: Float) = min(r * (1f + 0.55f * s), limit)
            fun k(r: Float, e: Float) = if (e <= 0f) 0f else (0.5523f * r + (e - r) * 0.62f) / e
            val tl = ext(tl0); val tr = ext(tr0); val br = ext(br0); val bl = ext(bl0)
            val ktl = k(min(tl0, limit), tl); val ktr = k(min(tr0, limit), tr); val kbr = k(min(br0, limit), br); val kbl = k(min(bl0, limit), bl)
            return Path().apply {
                moveTo(tl, 0f)
                lineTo(w - tr, 0f)
                cubicTo(w - tr + tr * ktr, 0f, w, tr - tr * ktr, w, tr)
                lineTo(w, h - br)
                cubicTo(w, h - br + br * kbr, w - br + br * kbr, h, w - br, h)
                lineTo(bl, h)
                cubicTo(bl - bl * kbl, h, 0f, h - bl + bl * kbl, 0f, h - bl)
                lineTo(0f, tl)
                cubicTo(0f, tl - tl * ktl, tl - tl * ktl, 0f, tl, 0f)
                close()
            }
        }
    }
}

/** Corner-rounded path through polygon vertices (rounding 0 = sharp, 1 = maximally round). */
internal fun roundedPolygon(points: List<Offset>, rounding: Float): Path {
    val n = points.size
    val t = (rounding * 0.5f).coerceIn(0f, 0.5f)
    return Path().apply {
        for (i in 0 until n) {
            val p = points[(i - 1 + n) % n]; val v = points[i]; val q = points[(i + 1) % n]
            val a = Offset(v.x + (p.x - v.x) * t, v.y + (p.y - v.y) * t)
            val b = Offset(v.x + (q.x - v.x) * t, v.y + (q.y - v.y) * t)
            if (i == 0) moveTo(a.x, a.y) else lineTo(a.x, a.y)
            quadraticTo(v.x, v.y, b.x, b.y)
        }
        close()
    }
}

class PolygonShape(private val sides: Int, private val rounding: Float, private val rotation: Float) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val cx = size.width / 2f; val cy = size.height / 2f
        val pts = (0 until sides).map { i ->
            val a = (rotation / 180f * PI + i * 2 * PI / sides - PI / 2).toFloat()
            Offset(cx + cos(a) * cx, cy + sin(a) * cy)
        }
        return Outline.Generic(roundedPolygon(pts, rounding))
    }
    override fun equals(other: Any?) = other is PolygonShape && other.sides == sides && other.rounding == rounding && other.rotation == rotation
    override fun hashCode() = listOf(sides, rounding, rotation).hashCode()
}

class StarShape(private val points: Int, private val inner: Float, private val rounding: Float, private val rotation: Float) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val cx = size.width / 2f; val cy = size.height / 2f
        val pts = (0 until points * 2).map { i ->
            val r = if (i % 2 == 0) 1f else inner
            val a = (rotation / 180f * PI + i * PI / points - PI / 2).toFloat()
            Offset(cx + cos(a) * cx * r, cy + sin(a) * cy * r)
        }
        return Outline.Generic(roundedPolygon(pts, rounding))
    }
    override fun equals(other: Any?) = other is StarShape && other.points == points && other.inner == inner && other.rounding == rounding && other.rotation == rotation
    override fun hashCode() = listOf(points, inner, rounding, rotation).hashCode()
}

/** Organic blob: a seeded sum of harmonics around a circle, smoothed with Catmull-Rom curves. */
class BlobShape(private val seed: Int, private val lobes: Int, private val wobble: Float, private val phase: Float) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline =
        Outline.Generic(path(size, seed, lobes, wobble, phase))

    override fun equals(other: Any?) = other is BlobShape && other.seed == seed && other.lobes == lobes && other.wobble == wobble && other.phase == phase
    override fun hashCode() = listOf(seed, lobes, wobble, phase).hashCode()

    companion object {
        fun radiusAt(angle: Float, seed: Int, lobes: Int, wobble: Float, phase: Float): Float {
            var r = 1f
            val rnd = java.util.Random(seed.toLong())
            for (h in 1..3) {
                val freq = lobes * h / 2f + h
                val ph = rnd.nextFloat() * 6.283f
                val speed = 0.2f + rnd.nextFloat() * 0.35f
                r += wobble / h * sin(freq * angle + ph + phase * speed)
            }
            return r
        }

        fun path(size: Size, seed: Int, lobes: Int, wobble: Float, phase: Float): Path {
            val n = lobes * 4
            val cx = size.width / 2f; val cy = size.height / 2f
            val norm = 1f / (1f + wobble * 1.83f)
            val pts = (0 until n).map { i ->
                val a = (i * 2 * PI / n).toFloat()
                val r = radiusAt(a, seed, lobes, wobble, phase) * norm
                Offset(cx + cos(a) * cx * r, cy + sin(a) * cy * r)
            }
            return Path().apply {
                moveTo(pts[0].x, pts[0].y)
                for (i in 0 until n) {
                    val p0 = pts[(i - 1 + n) % n]; val p1 = pts[i]; val p2 = pts[(i + 1) % n]; val p3 = pts[(i + 2) % n]
                    cubicTo(
                        p1.x + (p2.x - p0.x) / 6f, p1.y + (p2.y - p0.y) / 6f,
                        p2.x - (p3.x - p1.x) / 6f, p2.y - (p3.y - p1.y) / 6f,
                        p2.x, p2.y,
                    )
                }
                close()
            }
        }
    }
}

/** Superellipse |x|^n + |y|^n = 1. n = 2 is an ellipse, larger values approach a rectangle. */
class SquircleShape(private val exponent: Float) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val cx = size.width / 2f; val cy = size.height / 2f
        val e = 2f / exponent
        val steps = 96
        val path = Path()
        for (i in 0..steps) {
            val t = (i * 2 * PI / steps)
            val c = cos(t).toFloat(); val s = sin(t).toFloat()
            val x = cx + cx * sign(c) * abs(c).pow(e)
            val y = cy + cy * sign(s) * abs(s).pow(e)
            if (i == 0) path.moveTo(x, y) else path.lineTo(x, y)
        }
        path.close()
        return Outline.Generic(path)
    }
    override fun equals(other: Any?) = other is SquircleShape && other.exponent == exponent
    override fun hashCode() = exponent.hashCode()
}

/** Custom outline from SVG path data authored in a 0..1 unit square. Invalid data falls back to a rectangle. */
class SvgPathShape(private val svg: String) : Shape {
    private val unitPath: Path? by lazy { runCatching { PathParser().parsePathString(svg).toPath() }.getOrNull() }
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val src = unitPath ?: return Outline.Rectangle(Rect(Offset.Zero, size))
        val p = Path().apply { addPath(src) }
        p.transform(Matrix().apply { scale(max(size.width, 1f), max(size.height, 1f)) })
        return Outline.Generic(p)
    }
    override fun equals(other: Any?) = other is SvgPathShape && other.svg == svg
    override fun hashCode() = svg.hashCode()
}
