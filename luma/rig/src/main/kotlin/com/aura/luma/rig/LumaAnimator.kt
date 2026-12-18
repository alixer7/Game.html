package com.aura.luma.rig

import com.aura.luma.rig.Channel.*
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.random.Random

/**
 * Turns high-level intent (mood, activity, gestures, gaze, speech) into a smoothly animated [LumaPose].
 *
 * Pipeline per frame:
 *  1. Targets = neutral → mood (weighted) → activity → gesture clips → gaze/pointing → lip-sync →
 *     procedural target motion (fin flutter, tail sway, drag secondary motion).
 *  2. Per-channel damped springs follow the targets (interruptible, frame-rate independent).
 *  3. Output layers that must stay crisp are applied on top: breathing, hover, blinking.
 *
 * Deterministic for a given [random], which keeps rendering tests and exported artwork stable.
 */
class LumaAnimator(private val random: Random = Random(7)) {

    /** Output pose (read by renderers). */
    val pose = LumaPose()
    private val position = Channel.neutralValues()
    private val velocity = FloatArray(Channel.COUNT)
    private val target = FloatArray(Channel.COUNT)
    private val neutral = Channel.neutralValues()

    // ---- Settings (from the assistant / motion preferences) -------------------------------- //
    /** Global animation speed multiplier. */
    var speed = 1f
    /** Amplitude of procedural motion (breathing, hover, flutter); lower for calmer behaviour. */
    var motionScale = 1f
    /** Accessibility: limits large body motion (hops, spins, bobbing). */
    var reducedMotion = false
    /** Hover bob; off when docked. */
    var floating = true
    /** Speaking energy: mouth amplitude, head emphasis, gesture size. */
    var energy = 1f
    var eyeTracking = true

    // ---- Intent ---------------------------------------------------------------------------- //
    var mood: Expression = Expression.Neutral
        private set
    var moodIntensity = 1f
        private set
    var activity: Expression? = null
    /** When true Luma shrinks/fades away (springs supply the motion). */
    var hidden = false

    private var clock = 0f
    val time: Float get() = clock

    private var hasLook = false
    private var lookX = 0f
    private var lookY = 0f
    private var saccadeX = 0f
    private var saccadeY = 0f
    private var nextSaccade = 1.2f

    private var pointing = false
    private var pointDx = 0f
    private var pointDy = 0f

    private var nextBlink = 1.8f
    private var blinkStart = -10f

    private var extVx = 0f
    private var extVy = 0f

    private var speech: VisemeTrack? = null
    private var speechClock = 0f
    var speaking = false
        private set

    private class ActiveClip(val clip: Clip, val start: Float, val speed: Float, val weight: Float) {
        var stopAt = Float.NaN
        val wrap: List<Pair<Channel, Track>> = clip.additive.filter { (c, tr) -> c == BODY_ROT && abs(tr.keys.last().v) >= 359f }.toList()
    }

    private val clips = ArrayList<ActiveClip>()

    // ---- API --------------------------------------------------------------------------------- //

    fun setMood(expression: Expression, intensity: Float = 1f) {
        mood = expression
        moodIntensity = intensity.coerceIn(0f, 1.2f)
    }

    fun play(clip: Clip, speed: Float = 1f, weight: Float = 1f) {
        clips.removeAll { it.clip === clip && it.wrap.isEmpty() }
        clips += ActiveClip(clip, clock, speed, weight)
    }

    fun stop(clip: Clip) {
        clips.forEach { if (it.clip === clip && it.stopAt.isNaN()) it.stopAt = clock }
    }

    fun stopAllClips() {
        clips.forEach { if (it.stopAt.isNaN()) it.stopAt = clock }
    }

    fun isPlaying(clip: Clip): Boolean = clips.any { it.clip === clip && it.stopAt.isNaN() }

    val activeClipNames: List<String> get() = clips.filter { it.stopAt.isNaN() }.map { it.clip.name }

    /** Gaze target in character units relative to the body centre (e.g. a touch point). */
    fun lookAt(x: Float, y: Float) {
        hasLook = true
        lookX = x
        lookY = y
    }

    fun clearLook() {
        hasLook = false
    }

    /** Looks straight at the user for a moment (used when appearing or greeting). */
    fun snapGaze() {
        saccadeX = 0f
        saccadeY = 0f
        nextSaccade = clock + 1.6f
    }

    /** Points a hand towards a direction (character units), e.g. at an interface element. */
    fun pointAt(dx: Float, dy: Float) {
        pointing = true
        pointDx = dx
        pointDy = dy
    }

    fun stopPointing() {
        pointing = false
    }

    /** On-screen velocity of Luma's window in character units / second (drives secondary motion). */
    fun setExternalVelocity(vx: Float, vy: Float) {
        extVx = vx.coerceIn(-12f, 12f)
        extVy = vy.coerceIn(-12f, 12f)
    }

    fun startSpeech(track: VisemeTrack) {
        speech = track
        speechClock = 0f
        speaking = true
    }

    fun syncSpeech(charIndex: Int) {
        val s = speech ?: return
        val t = s.timeOfChar(charIndex)
        if (abs(t - speechClock) > 0.06f) speechClock = t
    }

    fun endSpeech() {
        speech = null
        speaking = false
    }

    val speechEstimateFinished: Boolean get() = speech?.let { speechClock >= it.duration } ?: true

    /** Jumps every spring to its current target (used for still renders and when re-showing). */
    fun snap() {
        computeTargets()
        target.copyInto(position)
        velocity.fill(0f)
        writeOutput(0f)
    }

    /** Collapses Luma instantly (scale and alpha 0) so a following show pops in from nothing. */
    fun collapse() {
        position[BODY_SCALE.ordinal] = 0f
        position[BODY_ALPHA.ordinal] = 0f
        velocity[BODY_SCALE.ordinal] = 0f
        velocity[BODY_ALPHA.ordinal] = 0f
    }

    /** True when the springs are effectively at rest (renderers may lower the frame rate). */
    fun isSettled(epsilon: Float = 0.002f): Boolean {
        for (i in position.indices) if (abs(velocity[i]) > epsilon * 10f || abs(position[i] - target[i]) > epsilon) return false
        return clips.isEmpty() && !speaking
    }

    fun update(deltaSeconds: Float): LumaPose {
        val dt = deltaSeconds.coerceIn(0f, 0.1f) * speed
        clock += dt
        if (speaking) speechClock += dt
        scheduleIdleEyes()
        computeTargets()
        SpringSolver.step(position, velocity, target, dt)
        finishClips()
        writeOutput(dt)
        return pose
    }

    // ---- Internals ----------------------------------------------------------------------------- //

    private fun scheduleIdleEyes() {
        if (clock >= nextSaccade) {
            if (random.nextFloat() < 0.55f) {
                saccadeX = 0f
                saccadeY = 0f
            } else {
                saccadeX = random.nextFloat() * 1.1f - 0.55f
                saccadeY = random.nextFloat() * 0.7f - 0.4f
            }
            nextSaccade = clock + 0.7f + random.nextFloat() * 2.6f
        }
        if (clock >= nextBlink) {
            blinkStart = clock
            nextBlink = clock + if (random.nextFloat() < 0.16f) 0.32f else 2.3f + random.nextFloat() * 3.8f
        }
    }

    private fun lerp(a: Float, b: Float, t: Float) = a + (b - a) * t

    private fun computeTargets() {
        neutral.copyInto(target)
        val moodTargets = mood.targets()
        for ((c, v) in moodTargets) target[c.ordinal] = lerp(neutral[c.ordinal], v, moodIntensity)
        activity?.let { act ->
            val moodful = mood != Expression.Neutral
            for ((c, v) in act.targets()) {
                if (moodful && c in MOOD_DOMINANT && c in moodTargets) {
                    target[c.ordinal] = lerp(target[c.ordinal], v, 0.3f)
                } else {
                    target[c.ordinal] = v
                }
            }
        }
        if (hidden) {
            target[BODY_SCALE.ordinal] = 0f
            target[BODY_ALPHA.ordinal] = 0f
        }

        val bigMotion = if (reducedMotion) 0.25f else 1f
        for (ac in clips) {
            val clip = ac.clip
            val lt0 = (clock - ac.start) * ac.speed
            val lt = if (clip.loop) lt0 % clip.duration else min(lt0, clip.duration)
            val w = envelope(ac, lt0) * ac.weight
            for ((c, tr) in clip.absolute) target[c.ordinal] = lerp(target[c.ordinal], tr.sample(lt), w)
            for ((c, tr) in clip.additive) {
                val isWrap = ac.wrap.any { it.first == c }
                val k = if (c == BODY_X || c == BODY_Y || c == BODY_ROT) bigMotion else 1f
                target[c.ordinal] += tr.sample(lt) * (if (isWrap) 1f else w) * k
            }
        }

        // Gaze: pointing > explicit look target > idle saccades blended with the expression.
        val (gx, gy, gw) = when {
            pointing -> Triple(pointDx, pointDy, 1f)
            hasLook && eyeTracking -> Triple(lookX, lookY + 0.15f, 1f)
            else -> Triple(saccadeX, saccadeY, 0.55f)
        }
        val dist = sqrt(gx * gx + gy * gy)
        if (dist > 1e-3f) {
            val amount = if (gw >= 1f) min(1f, dist / 0.55f) else 1f
            val px = if (gw >= 1f) gx / dist * amount else gx
            val py = if (gw >= 1f) gy / dist * amount else gy
            target[PUPIL_X.ordinal] = lerp(target[PUPIL_X.ordinal], px.coerceIn(-1f, 1f), gw)
            target[PUPIL_Y.ordinal] = lerp(target[PUPIL_Y.ordinal], py.coerceIn(-1f, 1f), gw)
            if (gw >= 1f) {
                target[HEAD_X.ordinal] += px * 0.035f
                target[HEAD_Y.ordinal] += py * 0.022f
                target[BODY_LEAN.ordinal] += px * 4f * bigMotion
            }
        }

        if (pointing) {
            val d = sqrt(pointDx * pointDx + pointDy * pointDy).coerceAtLeast(1e-3f)
            val nx = pointDx / d
            val ny = pointDy / d
            val right = pointDx >= 0f
            val side = if (right) 1f else -1f
            val ang = atan2(ny, abs(nx)) * 180f / PI.toFloat()
            target[(if (right) HAND_R_X else HAND_L_X).ordinal] = nx * 0.64f + side * 0.1f
            target[(if (right) HAND_R_Y else HAND_L_Y).ordinal] = ny * 0.5f + 0.02f
            target[(if (right) HAND_R_ROT else HAND_L_ROT).ordinal] = ang
            target[(if (right) HAND_R_POINT else HAND_L_POINT).ordinal] = 1f
        }

        if (speaking) {
            val s = speech
            val shape = if (s != null && speechClock < s.duration) s.sample(speechClock) else babble(clock)
            val amp = 0.78f + 0.28f * energy
            val sadDamp = if (mood == Expression.Sad || mood == Expression.Sleepy) 0.75f else 1f
            target[MOUTH_OPEN.ordinal] = shape.open * amp * sadDamp
            target[MOUTH_WIDTH.ordinal] = shape.width * sqrt(target[MOUTH_WIDTH.ordinal].coerceAtLeast(0.3f))
            target[MOUTH_ROUND.ordinal] = shape.round
            target[HEAD_Y.ordinal] += 0.012f * shape.open * energy
            target[BODY_SQUASH.ordinal] += 0.012f * shape.open * energy
        }

        // Procedural motion through the springs (so appendages keep their lag and overshoot).
        val m = motionScale
        val t = clock
        target[FIN_L_ROT.ordinal] += m * (3.2f * sin(t * 3.3f) + extVx * 4f - extVy * 3f)
        target[FIN_R_ROT.ordinal] += m * (3.2f * sin(t * 3.3f + 1.3f) - extVx * 4f - extVy * 3f)
        target[TAIL_SWAY.ordinal] += m * (0.28f * sin(t * 2.4f) - extVx * 0.18f)
        target[TAIL_LEN.ordinal] += m * (0.03f * sin(t * 1.7f) + abs(extVy) * 0.04f)
        target[HAND_L_Y.ordinal] += m * 0.014f * sin(t * 2.8f + 0.5f)
        target[HAND_R_Y.ordinal] += m * 0.014f * sin(t * 2.8f + 2.1f)
        target[HALO_TILT.ordinal] += m * 3f * sin(t * 0.9f)
        target[BODY_LEAN.ordinal] += (extVx * 2.2f).coerceIn(-18f, 18f) * bigMotion
        target[BODY_X.ordinal] += (-extVx * 0.012f).coerceIn(-0.08f, 0.08f)
        target[BODY_SQUASH.ordinal] += (abs(extVy) * 0.012f - abs(extVx) * 0.004f).coerceIn(-0.05f, 0.08f)
    }

    private fun envelope(ac: ActiveClip, lt: Float): Float {
        val clip = ac.clip
        var w = if (clip.fadeIn > 0f) (lt / clip.fadeIn).coerceIn(0f, 1f) else 1f
        if (!clip.loop && clip.fadeOut > 0f) w = min(w, ((clip.duration - lt) / clip.fadeOut).coerceIn(0f, 1f))
        if (!ac.stopAt.isNaN()) w = min(w, 1f - ((clock - ac.stopAt) / clip.fadeOut.coerceAtLeast(0.01f)).coerceIn(0f, 1f))
        return w * w * (3f - 2f * w)
    }

    private fun finishClips() {
        val it = clips.iterator()
        while (it.hasNext()) {
            val ac = it.next()
            val lt = (clock - ac.start) * ac.speed
            val ended = !ac.clip.loop && lt >= ac.clip.duration
            val faded = !ac.stopAt.isNaN() && clock - ac.stopAt >= ac.clip.fadeOut && (ac.wrap.isEmpty() || lt >= ac.clip.duration)
            if (ended || faded) {
                // Full turns are removed from the spring state so the body never unwinds backwards.
                for ((c, tr) in ac.wrap) position[c.ordinal] -= tr.keys.last().v
                it.remove()
            }
        }
    }

    /** Generic talking motion for when the estimate ran out before the voice finished. */
    private fun babble(t: Float): MouthShape {
        val k = (sin(t * 17f) * 0.5f + 0.5f) * (sin(t * 5.3f + 1f) * 0.35f + 0.65f)
        return MouthShape(0.15f + 0.5f * k, 1f + 0.12f * sin(t * 7f), 0.25f * (sin(t * 3.1f) * 0.5f + 0.5f))
    }

    private fun writeOutput(dt: Float) {
        val out = pose.values
        position.copyInto(out)
        val m = motionScale * (if (reducedMotion) 0.35f else 1f)
        val t = clock
        val asleep = mood == Expression.Asleep || activity == Expression.Asleep
        // Breathing (slower and deeper when asleep) and hover bob.
        val breathRate = if (asleep) 1.3f else 1.85f
        out[BODY_SQUASH.ordinal] += m * (if (asleep) 0.028f else 0.016f) * sin(t * breathRate)
        if (floating) out[BODY_Y.ordinal] += m * (if (asleep) -0.012f else -0.026f) * (0.5f + 0.5f * sin(t * (if (asleep) 1.1f else 2.15f)))
        // Blink: applied after the springs so it stays snappy.
        val bt = t - blinkStart
        if (bt in 0f..0.24f) {
            val f = when {
                bt < 0.07f -> 1f - bt / 0.07f
                bt < 0.10f -> 0f
                else -> ((bt - 0.10f) / 0.14f).coerceIn(0f, 1f)
            }
            for (c in arrayOf(EYE_OPEN_L, EYE_OPEN_R)) {
                if (target[c.ordinal] > 0.3f) out[c.ordinal] *= f
            }
        }
        out[BODY_ALPHA.ordinal] = out[BODY_ALPHA.ordinal].coerceIn(0f, 1f)
        out[BODY_SCALE.ordinal] = out[BODY_SCALE.ordinal].coerceAtLeast(0f)
        out[EYE_OPEN_L.ordinal] = out[EYE_OPEN_L.ordinal].coerceAtLeast(0f)
        out[EYE_OPEN_R.ordinal] = out[EYE_OPEN_R.ordinal].coerceAtLeast(0f)
        out[MOUTH_OPEN.ordinal] = out[MOUTH_OPEN.ordinal].coerceAtLeast(0f)
        for (c in FX_CHANNELS) out[c.ordinal] = out[c.ordinal].coerceIn(0f, 1.5f)
        pose.time = t
        pose.haloAngle = (pose.haloAngle + dt * (55f + 45f * energy)) % 360f
    }

    private companion object {
        val MOOD_DOMINANT = setOf(CORE_R, CORE_G, CORE_B, CORE_INTENSITY, MOUTH_CURVE, BLUSH, BROW_L_ROT, BROW_R_ROT, BROW_L_Y, BROW_R_Y, EYE_SMILE)
        val FX_CHANNELS = arrayOf(FX_SPARKLE, FX_QUESTION, FX_EXCLAIM, FX_SWEAT, FX_TEAR, FX_ZZZ, FX_THINK, FX_CARD, FX_PANEL, FX_WAVES, FX_HEART, BLUSH, GLOW)
    }
}
