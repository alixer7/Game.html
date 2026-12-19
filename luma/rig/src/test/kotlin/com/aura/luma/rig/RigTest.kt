package com.aura.luma.rig

import com.aura.core.graphics.VFill
import com.aura.core.graphics.VPaint
import com.aura.core.graphics.VPath
import com.aura.core.graphics.VectorCanvas
import kotlin.math.abs
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** Canvas that validates every coordinate and counts draw calls. */
private class CheckingCanvas : VectorCanvas {
    var draws = 0
    var depth = 0
    var maxDepth = 0

    private fun check(v: Float, what: String) = assertTrue(v.isFinite(), "non-finite $what")

    override fun save() { depth++; maxDepth = maxOf(maxDepth, depth) }
    override fun restore() { depth--; assertTrue(depth >= 0, "unbalanced restore") }
    override fun translate(dx: Float, dy: Float) { check(dx, "dx"); check(dy, "dy") }
    override fun rotate(degrees: Float) = check(degrees, "rotation")
    override fun scale(sx: Float, sy: Float) { check(sx, "sx"); check(sy, "sy") }
    override fun drawPath(path: VPath, paint: VPaint) {
        draws++
        check(paint.alpha, "alpha")
        check(paint.blur, "blur")
        for (c in path.commands) when (c) {
            is VPath.MoveTo -> { check(c.x, "x"); check(c.y, "y") }
            is VPath.LineTo -> { check(c.x, "x"); check(c.y, "y") }
            is VPath.QuadTo -> listOf(c.x1, c.y1, c.x, c.y).forEach { check(it, "quad") }
            is VPath.CubicTo -> listOf(c.x1, c.y1, c.x2, c.y2, c.x, c.y).forEach { check(it, "cubic") }
            VPath.Close -> Unit
        }
        when (val f = paint.fill) {
            is VFill.Linear -> assertEquals(f.colors.size, f.stops.size)
            is VFill.Radial -> { assertEquals(f.colors.size, f.stops.size); assertTrue(f.radius > 0f) }
            is VFill.Solid -> Unit
        }
    }
}

class SpringTest {
    @Test
    fun springsConvergeAtAnyFrameRate() {
        for (fps in listOf(30, 60, 120, 10)) {
            val pos = FloatArray(Channel.COUNT)
            val vel = FloatArray(Channel.COUNT)
            val target = FloatArray(Channel.COUNT) { 1f }
            repeat(fps * 6) { SpringSolver.step(pos, vel, target, 1f / fps) }
            pos.forEachIndexed { i, v -> assertEquals(1f, v, 0.01f, "channel ${Channel.entries[i]} at $fps fps") }
        }
    }

    @Test
    fun hugeFrameGapsStayStable() {
        val pos = FloatArray(Channel.COUNT)
        val vel = FloatArray(Channel.COUNT)
        val target = FloatArray(Channel.COUNT) { 100f }
        repeat(200) { SpringSolver.step(pos, vel, target, 5f) }
        assertTrue(pos.all { it.isFinite() && abs(it - 100f) < 1f })
    }
}

class AnimatorTest {
    private val crisp = setOf(Channel.EYE_OPEN_L, Channel.EYE_OPEN_R) // blinks are intentionally instant

    @Test
    fun expressionChangesAreContinuous() {
        for (e in Expression.entries) {
            val a = LumaAnimator()
            a.snap()
            var prev = a.update(1f / 60f).values.copyOf()
            a.setMood(e)
            repeat(120) {
                val now = a.update(1f / 60f).values
                for (c in Channel.entries) {
                    if (c in crisp) continue
                    val limit = if (c.name.contains("ROT") || c.name.contains("TILT") || c == Channel.BODY_LEAN) 9f else 0.25f
                    assertTrue(abs(now[c.ordinal] - prev[c.ordinal]) <= limit, "$e: $c jumped ${prev[c.ordinal]} → ${now[c.ordinal]}")
                }
                prev = now.copyOf()
            }
        }
    }

    @Test
    fun everyExpressionAndClipRendersCleanly() {
        val style = listOf(LumaStyle(darkBackground = true), LumaStyle(darkBackground = false, groundShadow = true), LumaStyle(blur = false))
        for (e in Expression.entries) for (s in style) {
            val a = LumaAnimator()
            a.setMood(e)
            a.snap()
            val c = CheckingCanvas()
            LumaPainter.paint(c, a.update(0.016f), s)
            assertTrue(c.draws > 25, "$e drew only ${c.draws}")
            assertEquals(0, c.depth)
        }
        for (clip in Clips.all) {
            val a = LumaAnimator()
            a.snap()
            a.play(clip)
            var t = 0f
            while (t < clip.duration + 0.5f) {
                val c = CheckingCanvas()
                LumaPainter.paint(c, a.update(1f / 30f), LumaStyle())
                assertEquals(0, c.depth)
                t += 1f / 30f
            }
        }
    }

    @Test
    fun spinNeverUnwindsBackwards() {
        val a = LumaAnimator()
        a.snap()
        a.play(Clips.Celebrate)
        var prev = a.update(1f / 60f)[Channel.BODY_ROT]
        repeat(60 * 4) {
            val now = a.update(1f / 60f)[Channel.BODY_ROT]
            // Angles are periodic: a full turn removed from the spring state is not a jump.
            val delta = ((now - prev + 540f) % 360f) - 180f
            assertTrue(delta > -12f, "body rotation went backwards: $prev → $now")
            prev = now
        }
        assertTrue(abs(prev) < 15f, "rotation should settle near upright, was $prev")
    }

    @Test
    fun blinksHappenAndRecover() {
        val a = LumaAnimator()
        a.snap()
        var minOpen = 1f
        repeat(60 * 10) { minOpen = minOf(minOpen, a.update(1f / 60f)[Channel.EYE_OPEN_L]) }
        assertTrue(minOpen < 0.25f, "no blink in 10 s")
        repeat(30) { a.update(1f / 60f) }
        // Eyes are open most of the time.
        var open = 0
        repeat(600) { if (a.update(1f / 60f)[Channel.EYE_OPEN_L] > 0.8f) open++ }
        assertTrue(open > 520)
    }

    @Test
    fun deterministicForSameSeed() {
        val a = LumaAnimator(kotlin.random.Random(3))
        val b = LumaAnimator(kotlin.random.Random(3))
        repeat(300) {
            val pa = a.update(1f / 60f).values
            val pb = b.update(1f / 60f).values
            assertTrue(pa.contentEquals(pb))
        }
    }

    @Test
    fun pointingRaisesTheCorrectHand() {
        val a = LumaAnimator()
        a.pointAt(-1f, -0.4f)
        repeat(120) { a.update(1f / 60f) }
        assertTrue(a.pose[Channel.HAND_L_POINT] > 0.9f)
        assertTrue(a.pose[Channel.HAND_R_POINT] < 0.1f)
        assertTrue(a.pose[Channel.HAND_L_X] < -0.6f)
        assertTrue(a.pose[Channel.PUPIL_X] < -0.5f, "eyes follow the pointing direction")
    }

    @Test
    fun hiddenCollapsesToNothing() {
        val a = LumaAnimator()
        a.snap()
        a.hidden = true
        repeat(120) { a.update(1f / 60f) }
        assertTrue(a.pose[Channel.BODY_ALPHA] < 0.02f)
        val c = CheckingCanvas()
        LumaPainter.paint(c, a.pose)
        assertTrue(c.draws <= 1, "hidden Luma should not draw")
    }
}

class LipSyncTest {
    @Test
    fun englishWordsMapToPlausibleVisemes() {
        assertEquals(listOf(Viseme.MBP, Viseme.A, Viseme.MBP), LipSync.englishWord("map").map { it.first })
        assertEquals(Viseme.TH, LipSync.englishWord("the").first().first)
        assertEquals(listOf(Viseme.K, Viseme.E, Viseme.L, Viseme.L, Viseme.O), LipSync.englishWord("hello").map { it.first })
        assertEquals(listOf(Viseme.MBP, Viseme.A, Viseme.K), LipSync.englishWord("make").map { it.first })
    }

    @Test
    fun arabicTextProducesVisemesWithImpliedVowels() {
        val v = LipSync.arabicWord("مرحبا").map { it.first }
        assertEquals(Viseme.MBP, v.first())
        assertTrue(Viseme.A in v)
        assertTrue(v.count { it == Viseme.MBP } >= 2)
        val vocalised = LipSync.arabicWord("كَتَبَ").map { it.first }
        assertEquals(listOf(Viseme.K, Viseme.A, Viseme.L, Viseme.A, Viseme.MBP, Viseme.A), vocalised)
    }

    @Test
    fun timelineScalesWithRateAndResyncs() {
        val text = "Hello! Your battery is getting warm, so I paused the sync."
        val normal = LipSync.build(text, 1f)
        val fast = LipSync.build(text, 2f)
        assertTrue(normal.duration > 2f && normal.duration < 8f, "duration ${normal.duration}")
        assertEquals(normal.duration / 2f, fast.duration, 0.01f)
        val idx = text.indexOf("battery")
        val t = normal.timeOfChar(idx)
        assertTrue(t > 0.4f && t < normal.duration)
        assertTrue(normal.timeOfChar(text.indexOf("sync")) > t)
        // Mouth closes on "battery"'s b and opens wide on vowels somewhere in the line.
        var maxOpen = 0f
        var x = 0f
        while (x < normal.duration) { maxOpen = maxOf(maxOpen, normal.sample(x).open); x += 0.01f }
        assertTrue(maxOpen > 0.6f)
        assertEquals(0f, normal.sample(normal.duration + 1f).open)
    }

    @Test
    fun arabicSentenceBuilds() {
        val track = LipSync.build("مرحباً، أنا لوما. كيف أساعدك اليوم؟")
        assertTrue(LipSync.isArabic("أنا"))
        assertTrue(track.size > 15)
        assertTrue(track.duration in 1.5f..8f)
    }
}

class ControllerTest {
    private fun LumaController.run(seconds: Float, fps: Int = 60) {
        repeat((seconds * fps).toInt()) { update(1f / fps) }
    }

    @Test
    fun appearsIdlesAndHides() {
        val c = LumaController()
        assertEquals(LumaState.Hidden, c.state)
        c.handle(LumaEvent.Show)
        assertEquals(LumaState.Appearing, c.state)
        c.run(0.4f)
        assertTrue(c.animator.pose[Channel.BODY_SCALE] > 0.5f)
        c.run(1f)
        assertEquals(LumaState.Idle, c.state)
        c.handle(LumaEvent.Hide)
        assertEquals(LumaState.Disappearing, c.state)
        c.run(1f)
        assertEquals(LumaState.Hidden, c.state)
        assertTrue(c.animator.pose[Channel.BODY_ALPHA] < 0.05f)
    }

    @Test
    fun speechFlowsWithAndWithoutVoice() {
        val c = LumaController()
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.Speak("Hi there, I'm Luma.", Expression.Happy, voiced = false))
        assertEquals(LumaState.Speaking, c.state)
        var moved = false
        repeat(30) { c.update(1f / 60f); if (c.animator.pose[Channel.MOUTH_OPEN] > 0.2f) moved = true }
        assertTrue(moved, "mouth should move while speaking")
        c.run(4f)
        assertEquals(LumaState.Idle, c.state, "text-only speech ends on its own")

        c.handle(LumaEvent.Speak("Let me check that.", voiced = true))
        c.run(3f)
        assertEquals(LumaState.Speaking, c.state, "voiced speech waits for the engine")
        c.handle(LumaEvent.SpeechAt(4))
        c.handle(LumaEvent.SpeechDone)
        assertEquals(LumaState.Idle, c.state)
    }

    @Test
    fun speechWhileHiddenIsQueued() {
        val c = LumaController()
        c.handle(LumaEvent.Speak("Battery is low.", Expression.Concerned, voiced = false))
        assertEquals(LumaState.Hidden, c.state)
        c.handle(LumaEvent.Show)
        c.run(1.2f)
        assertEquals(LumaState.Speaking, c.state)
    }

    @Test
    fun tasksCelebrateOrDroop() {
        val c = LumaController()
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.TaskStart("Organise downloads"))
        assertEquals(LumaState.Working, c.state)
        c.handle(LumaEvent.TaskEnd(success = true))
        assertEquals(LumaState.Celebrating, c.state)
        c.run(3f)
        assertEquals(LumaState.Idle, c.state)
        c.handle(LumaEvent.TaskStart())
        c.handle(LumaEvent.TaskEnd(success = false))
        assertEquals(LumaState.Failing, c.state)
        c.run(3f)
        assertEquals(LumaState.Idle, c.state)
    }

    @Test
    fun dozesOffAndWakesOnTap() {
        val c = LumaController()
        c.sleepAfterSeconds = 5f
        c.handle(LumaEvent.Show)
        c.run(7f)
        assertEquals(LumaState.Sleeping, c.state)
        c.run(2f)
        assertTrue(c.animator.pose[Channel.EYE_OPEN_L] < 0.1f, "eyes closed while asleep")
        c.handle(LumaEvent.Tap())
        assertEquals(LumaState.Waking, c.state)
        c.run(2.5f)
        assertEquals(LumaState.Idle, c.state)
    }

    @Test
    fun warningsAndNotificationsTimeOut() {
        val c = LumaController()
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.Warn(critical = true))
        assertEquals(LumaState.Warning, c.state)
        c.run(6f)
        assertEquals(LumaState.Idle, c.state)
        c.handle(LumaEvent.Notify(urgent = true))
        assertEquals(LumaState.Notifying, c.state)
        c.handle(LumaEvent.NotifyDone)
        assertEquals(LumaState.Idle, c.state)
    }

    @Test
    fun dragAddsSecondaryMotionAndSettles() {
        val c = LumaController()
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.DragStart)
        assertEquals(LumaState.Dragged, c.state)
        c.handle(LumaEvent.DragMove(4f, 0f))
        c.run(0.5f)
        assertTrue(c.animator.pose[Channel.BODY_LEAN] > 3f, "leans into the drag")
        assertTrue(c.animator.pose[Channel.TAIL_SWAY] < 0f, "tail trails behind")
        c.handle(LumaEvent.DragEnd)
        assertEquals(LumaState.Idle, c.state)
        c.run(2f)
        assertTrue(abs(c.animator.pose[Channel.BODY_LEAN]) < 3f)
    }

    @Test
    fun listenThinkSpeakConversation() {
        val states = mutableListOf<LumaState>()
        val c = LumaController()
        c.listener = { _, to -> states += to }
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.ListenStart)
        c.run(1f)
        c.handle(LumaEvent.ListenEnd)
        c.run(0.5f)
        c.handle(LumaEvent.Speak("Opening the camera.", voiced = false))
        c.run(3f)
        assertEquals(listOf(LumaState.Appearing, LumaState.Idle, LumaState.Listening, LumaState.Thinking, LumaState.Speaking, LumaState.Idle), states)
    }

    @Test
    fun cancelledListeningAndSilentThinkingSettle() {
        val c = LumaController()
        c.handle(LumaEvent.Show)
        c.run(1.5f)
        c.handle(LumaEvent.ListenStart)
        c.run(0.5f)
        c.handle(LumaEvent.ListenCancel)
        assertEquals(LumaState.Idle, c.state)
        c.handle(LumaEvent.ThinkStart)
        c.run(0.5f)
        // Only the state they belong to is ended.
        c.handle(LumaEvent.ListenCancel)
        assertEquals(LumaState.Thinking, c.state)
        c.handle(LumaEvent.ThinkEnd)
        assertEquals(LumaState.Idle, c.state)
        c.handle(LumaEvent.TaskStart())
        c.handle(LumaEvent.ThinkStart)
        c.handle(LumaEvent.ThinkEnd)
        assertEquals(LumaState.Working, c.state, "a running task keeps her working")
    }
}
