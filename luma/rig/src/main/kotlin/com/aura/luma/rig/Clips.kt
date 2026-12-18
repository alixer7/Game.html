package com.aura.luma.rig

import com.aura.luma.rig.Channel.*
import kotlin.math.PI
import kotlin.math.sin

enum class Ease { Linear, InOut, Out, In, Step }

data class Key(val t: Float, val v: Float, val ease: Ease = Ease.InOut)

/** Piecewise curve over time; each segment uses the easing of its end key. */
class Track(keys: List<Key>) {
    val keys: List<Key> = keys.sortedBy { it.t }

    fun sample(t: Float): Float {
        val k = keys
        if (t <= k.first().t) return k.first().v
        if (t >= k.last().t) return k.last().v
        val i = k.indexOfLast { it.t <= t }
        val a = k[i]; val b = k[i + 1]
        val u = ((t - a.t) / (b.t - a.t)).coerceIn(0f, 1f)
        val e = when (b.ease) {
            Ease.Linear -> u
            Ease.InOut -> u * u * (3f - 2f * u)
            Ease.Out -> 1f - (1f - u) * (1f - u)
            Ease.In -> u * u
            Ease.Step -> if (u < 1f) 0f else 1f
        }
        return a.v + (b.v - a.v) * e
    }

    companion object {
        fun of(vararg pairs: Pair<Float, Float>) = Track(pairs.map { Key(it.first, it.second) })

        /** Sine oscillation sampled into keys (cheap, deterministic). */
        fun oscillate(duration: Float, cycles: Float, amplitude: Float, offset: Float = 0f, settle: Boolean = true): Track {
            val n = (cycles * 8).toInt().coerceAtLeast(8)
            val keys = (0..n).map { i ->
                val t = duration * i / n
                val env = if (settle) sin(PI.toFloat() * i / n).let { if (it < 0f) 0f else it } else 1f
                Key(t, offset + amplitude * env * sin(2f * PI.toFloat() * cycles * i / n), Ease.Linear)
            }
            return Track(keys)
        }
    }
}

/**
 * A gesture: per-channel tracks that either replace the expression target (absolute) or add to it
 * (additive). The animator feeds the blended result into the springs, so clips stay smooth and
 * interruptible.
 */
class Clip(
    val name: String,
    val duration: Float,
    val absolute: Map<Channel, Track> = emptyMap(),
    val additive: Map<Channel, Track> = emptyMap(),
    val loop: Boolean = false,
    val fadeIn: Float = 0.12f,
    val fadeOut: Float = 0.22f,
)

object Clips {
    private fun t(vararg p: Pair<Float, Float>) = Track.of(*p)

    val Wave = Clip(
        "wave", 1.7f,
        absolute = mapOf(
            HAND_R_X to t(0f to 0.62f), HAND_R_Y to t(0f to -0.38f), HAND_R_POINT to t(0f to 0f),
            HAND_R_ROT to Track.oscillate(1.5f, 3f, 28f, offset = -10f, settle = false), FIN_R_ROT to t(0f to -12f),
            EYE_SMILE to t(0f to 0.6f), MOUTH_CURVE to t(0f to 0.9f), MOUTH_OPEN to t(0f to 0.3f),
        ),
        additive = mapOf(BODY_ROT to t(0f to 0f, 0.3f to -5f, 1.4f to -5f, 1.7f to 0f)),
    )

    val Nod = Clip("nod", 0.85f, additive = mapOf(HEAD_Y to Track.oscillate(0.85f, 2f, 0.03f), BODY_ROT to Track.oscillate(0.85f, 2f, 1.5f)))

    val ShakeHead = Clip("shake", 0.95f, additive = mapOf(HEAD_X to Track.oscillate(0.95f, 2.5f, 0.035f), PUPIL_X to Track.oscillate(0.95f, 2.5f, 0.4f)))

    val Hop = Clip(
        "hop", 0.8f,
        additive = mapOf(
            BODY_Y to t(0f to 0f, 0.12f to 0.03f, 0.38f to -0.22f, 0.62f to 0.02f, 0.8f to 0f),
            BODY_SQUASH to t(0f to 0f, 0.12f to -0.08f, 0.3f to 0.1f, 0.62f to -0.1f, 0.8f to 0f),
        ),
    )

    val Celebrate = Clip(
        "celebrate", 2.2f,
        absolute = mapOf(
            HAND_L_X to t(0f to -0.66f), HAND_L_Y to t(0f to -0.34f), HAND_R_X to t(0f to 0.66f), HAND_R_Y to t(0f to -0.34f),
            FX_SPARKLE to t(0f to 1f, 1.8f to 1f, 2.2f to 0f), EYE_SMILE to t(0f to 1f), MOUTH_OPEN to t(0f to 0.6f), MOUTH_CURVE to t(0f to 1f),
        ),
        additive = mapOf(
            BODY_Y to t(0f to 0f, 0.15f to 0.04f, 0.5f to -0.26f, 0.85f to 0.02f, 1.05f to 0f, 1.25f to -0.1f, 1.5f to 0f),
            BODY_SQUASH to t(0f to 0f, 0.15f to -0.09f, 0.35f to 0.12f, 0.85f to -0.1f, 1.05f to 0f),
            BODY_ROT to t(0f to 0f, 0.3f to 0f, 0.95f to 360f, 2.2f to 360f),
        ),
        fadeOut = 0.3f,
    )

    val Droop = Clip(
        "droop", 1.6f,
        absolute = mapOf(MOUTH_OPEN to t(0f to 0f, 0.4f to 0.28f, 0.9f to 0f), MOUTH_ROUND to t(0f to 0.6f), FIN_L_ROT to t(0f to 38f), FIN_R_ROT to t(0f to 38f)),
        additive = mapOf(BODY_Y to t(0f to 0f, 0.5f to 0.08f, 1.6f to 0.06f), BODY_SQUASH to t(0f to 0f, 0.5f to -0.08f, 1.6f to -0.04f)),
    )

    /** Rising pop-in with a sparkle burst; the springs supply the scale overshoot. */
    val Appear = Clip(
        "appear", 1.1f,
        absolute = mapOf(FX_SPARKLE to t(0f to 1f, 0.75f to 1f, 1.1f to 0f), EYE_SMILE to t(0f to 0.7f), MOUTH_CURVE to t(0f to 1f)),
        additive = mapOf(BODY_Y to t(0f to 0.16f, 0.55f to -0.035f, 1.1f to 0f)),
        fadeIn = 0.01f, fadeOut = 0.3f,
    )

    val Vanish = Clip(
        "vanish", 0.55f,
        absolute = mapOf(BODY_SCALE to t(0f to 1f, 0.15f to 1.14f, 0.55f to 0f), BODY_ALPHA to t(0f to 1f, 0.35f to 1f, 0.55f to 0f), FX_SPARKLE to t(0f to 1f)),
        fadeIn = 0.01f, fadeOut = 0.01f,
    )

    val Wake = Clip(
        "wake", 1.8f,
        absolute = mapOf(
            EYE_OPEN_L to t(0f to 0f, 0.9f to 0.1f, 1.3f to 0.5f, 1.8f to 1f), EYE_OPEN_R to t(0f to 0f, 0.95f to 0.1f, 1.35f to 0.5f, 1.8f to 1f),
            MOUTH_OPEN to t(0f to 0f, 0.35f to 0.85f, 0.95f to 0.85f, 1.25f to 0f), MOUTH_ROUND to t(0f to 0.7f),
            HAND_L_X to t(0f to -0.6f, 0.4f to -0.72f, 1.2f to -0.72f, 1.6f to -0.6f), HAND_L_Y to t(0f to 0.2f, 0.4f to -0.4f, 1.2f to -0.4f, 1.6f to 0.16f),
            HAND_R_X to t(0f to 0.6f, 0.4f to 0.72f, 1.2f to 0.72f, 1.6f to 0.6f), HAND_R_Y to t(0f to 0.2f, 0.4f to -0.4f, 1.2f to -0.4f, 1.6f to 0.16f),
            FIN_L_ROT to t(0f to 30f, 0.5f to -18f, 1.6f to 0f), FIN_R_ROT to t(0f to 30f, 0.5f to -18f, 1.6f to 0f),
        ),
        additive = mapOf(BODY_SQUASH to t(0f to 0f, 0.45f to 0.15f, 1.1f to 0.1f, 1.4f to -0.05f, 1.8f to 0f)),
    )

    val Yawn = Clip(
        "yawn", 1.4f,
        absolute = mapOf(MOUTH_OPEN to t(0f to 0f, 0.35f to 0.8f, 0.9f to 0.8f, 1.3f to 0.1f), MOUTH_ROUND to t(0f to 0.7f), EYE_OPEN_L to t(0f to 0.4f, 0.4f to 0.1f, 1f to 0.1f, 1.4f to 0.35f), EYE_OPEN_R to t(0f to 0.4f, 0.4f to 0.1f, 1f to 0.1f, 1.4f to 0.35f)),
        additive = mapOf(BODY_SQUASH to t(0f to 0f, 0.4f to 0.08f, 1f to 0.06f, 1.4f to 0f)),
    )

    val Giggle = Clip(
        "giggle", 0.95f,
        absolute = mapOf(EYE_SMILE to t(0f to 1f, 0.8f to 1f, 0.95f to 0.6f), BLUSH to t(0f to 1f), MOUTH_OPEN to t(0f to 0.45f, 0.18f to 0.15f, 0.32f to 0.45f, 0.5f to 0.15f, 0.7f to 0.4f, 0.95f to 0.1f), MOUTH_CURVE to t(0f to 1f)),
        additive = mapOf(
            BODY_SQUASH to t(0f to 0f, 0.08f to -0.13f, 0.2f to 0.08f, 0.34f to -0.04f, 0.5f to 0f),
            BODY_ROT to Track.oscillate(0.95f, 3f, 3f),
        ),
    )

    val Settle = Clip("settle", 0.55f, additive = mapOf(BODY_SQUASH to t(0f to 0f, 0.1f to -0.15f, 0.26f to 0.07f, 0.42f to -0.02f, 0.55f to 0f)))

    val Shiver = Clip("shiver", 0.7f, additive = mapOf(BODY_X to Track.oscillate(0.7f, 8f, 0.018f), FIN_L_ROT to Track.oscillate(0.7f, 8f, 4f), FIN_R_ROT to Track.oscillate(0.7f, 8f, -4f)))

    val LookAround = Clip(
        "look_around", 2.6f,
        absolute = mapOf(PUPIL_X to t(0f to 0f, 0.4f to -0.85f, 1.1f to -0.85f, 1.5f to 0.85f, 2.2f to 0.85f, 2.6f to 0f), PUPIL_Y to t(0f to 0f, 0.4f to -0.1f, 2.6f to 0f)),
        additive = mapOf(HEAD_X to t(0f to 0f, 0.4f to -0.03f, 1.1f to -0.03f, 1.5f to 0.03f, 2.2f to 0.03f, 2.6f to 0f), FIN_L_ROT to t(0f to 0f, 0.4f to -10f, 1.5f to 6f, 2.6f to 0f), FIN_R_ROT to t(0f to 0f, 0.4f to 6f, 1.5f to -10f, 2.6f to 0f)),
    )

    val Stretch = Clip(
        "stretch", 1.6f,
        absolute = mapOf(
            HAND_L_X to t(0f to -0.6f, 0.4f to -0.4f, 1.1f to -0.4f, 1.6f to -0.6f), HAND_L_Y to t(0f to 0.16f, 0.4f to -0.62f, 1.1f to -0.62f, 1.6f to 0.16f),
            HAND_R_X to t(0f to 0.6f, 0.4f to 0.4f, 1.1f to 0.4f, 1.6f to 0.6f), HAND_R_Y to t(0f to 0.16f, 0.4f to -0.62f, 1.1f to -0.62f, 1.6f to 0.16f),
            EYE_SMILE to t(0f to 0f, 0.4f to 0.9f, 1.1f to 0.9f, 1.6f to 0f),
        ),
        additive = mapOf(BODY_SQUASH to t(0f to 0f, 0.45f to 0.12f, 1.1f to 0.1f, 1.6f to 0f)),
    )

    val FinTwitch = Clip("fin_twitch", 0.6f, additive = mapOf(FIN_L_ROT to t(0f to 0f, 0.1f to -16f, 0.25f to 6f, 0.6f to 0f), FIN_R_ROT to t(0f to 0f, 0.18f to -14f, 0.33f to 5f, 0.6f to 0f)))

    val Typing = Clip(
        "typing", 0.6f, loop = true,
        additive = mapOf(HAND_L_Y to Track.oscillate(0.6f, 2f, 0.025f, settle = false), HAND_R_Y to Track.oscillate(0.6f, 2f, -0.025f, settle = false)),
    )

    val TalkGestures = Clip(
        "talk_gestures", 3.2f, loop = true,
        additive = mapOf(
            HAND_R_Y to t(0f to 0f, 0.5f to -0.12f, 1.1f to -0.06f, 1.6f to 0f, 3.2f to 0f), HAND_R_X to t(0f to 0f, 0.5f to -0.06f, 1.6f to 0f, 3.2f to 0f),
            HAND_R_ROT to t(0f to 0f, 0.5f to -20f, 1.6f to 0f, 3.2f to 0f), HAND_L_Y to t(0f to 0f, 1.7f to 0f, 2.2f to -0.1f, 2.9f to 0f, 3.2f to 0f),
            HEAD_TILT to t(0f to 0f, 0.8f to 3f, 1.8f to -2f, 2.8f to 2f, 3.2f to 0f),
        ),
    )

    val PresentCard = Clip(
        "present", 0.9f,
        absolute = mapOf(FX_CARD to t(0f to 0f, 0.5f to 1f)),
        additive = mapOf(BODY_Y to t(0f to 0f, 0.3f to -0.05f, 0.9f to 0f)),
    )

    val Spin = Clip("spin", 1f, additive = mapOf(BODY_ROT to t(0f to 0f, 0.8f to 360f, 1f to 360f)))

    val all: List<Clip> = listOf(Appear, Wave, Nod, ShakeHead, Hop, Celebrate, Droop, Vanish, Wake, Yawn, Giggle, Settle, Shiver, LookAround, Stretch, FinTwitch, Typing, TalkGestures, PresentCard, Spin)

    fun byName(name: String): Clip? = all.firstOrNull { it.name == name }
}
