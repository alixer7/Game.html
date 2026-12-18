package com.aura.luma.rig

import com.aura.luma.rig.Channel.*

/** Emotional / functional base poses. Each is a partial target layered over the neutral pose. */
enum class Expression {
    Neutral, Happy, Excited, Concerned, Warning, Surprised, Curious, Confused, Sad,
    Sleepy, Asleep, Thinking, Listening, Speaking, Focused, Proud, Sheepish, Shy, Presenting, Love;

    fun targets(): Map<Channel, Float> = ExpressionLibrary.targets(this)
}

/** Heart-core colours: Luma's mood light. */
object CoreColors {
    val Calm = floatArrayOf(0.20f, 0.90f, 0.96f)
    val Joy = floatArrayOf(1.00f, 0.50f, 0.74f)
    val Gold = floatArrayOf(1.00f, 0.80f, 0.36f)
    val Amber = floatArrayOf(1.00f, 0.66f, 0.26f)
    val Alert = floatArrayOf(1.00f, 0.42f, 0.24f)
    val Think = floatArrayOf(0.66f, 0.46f, 1.00f)
    val Listen = floatArrayOf(0.32f, 0.72f, 1.00f)
    val Blue = floatArrayOf(0.36f, 0.50f, 1.00f)
    val Sleep = floatArrayOf(0.42f, 0.50f, 0.86f)
    val Success = floatArrayOf(0.24f, 0.95f, 0.62f)
    val Lilac = floatArrayOf(0.78f, 0.62f, 1.00f)
}

internal object ExpressionLibrary {
    private fun core(c: FloatArray, intensity: Float) = mapOf(CORE_R to c[0], CORE_G to c[1], CORE_B to c[2], CORE_INTENSITY to intensity)

    private val table: Map<Expression, Map<Channel, Float>> = mapOf(
        Expression.Neutral to emptyMap(),
        Expression.Happy to mapOf(
            EYE_SMILE to 0.85f, MOUTH_CURVE to 0.95f, MOUTH_OPEN to 0.32f, MOUTH_WIDTH to 1.15f, BLUSH to 0.75f,
            FIN_L_ROT to -6f, FIN_R_ROT to -6f, GLOW to 0.8f, BODY_SQUASH to -0.02f,
        ) + core(CoreColors.Joy, 0.85f),
        Expression.Excited to mapOf(
            EYE_SCALE to 1.12f, EYE_SPARKLE to 1.6f, MOUTH_OPEN to 0.62f, MOUTH_CURVE to 1f, MOUTH_WIDTH to 1.2f,
            FIN_L_ROT to -14f, FIN_R_ROT to -14f, FIN_GLOW to 1f, BLUSH to 0.8f, GLOW to 1f, FX_SPARKLE to 0.55f,
            HAND_L_Y to -0.12f, HAND_R_Y to -0.12f, HAND_L_X to -0.64f, HAND_R_X to 0.64f, BROW_L_Y to -0.03f, BROW_R_Y to -0.03f,
        ) + core(CoreColors.Gold, 1f),
        Expression.Concerned to mapOf(
            BROW_L_ROT to 18f, BROW_R_ROT to 18f, BROW_L_Y to -0.015f, BROW_R_Y to -0.015f, BROW_ALPHA to 0.9f,
            MOUTH_CURVE to -0.35f, MOUTH_WIDTH to 0.85f, EYE_OPEN_L to 0.92f, EYE_OPEN_R to 0.92f, PUPIL_SIZE to 0.9f,
            FIN_L_ROT to 20f, FIN_R_ROT to 20f, FX_SWEAT to 0.8f, BLUSH to 0.12f, HAND_L_Y to 0.2f, HAND_R_Y to 0.2f,
        ) + core(CoreColors.Amber, 0.8f),
        Expression.Warning to mapOf(
            BROW_L_ROT to -10f, BROW_R_ROT to -10f, BROW_ALPHA to 0.95f, EYE_OPEN_L to 1.1f, EYE_OPEN_R to 1.1f, PUPIL_SIZE to 0.85f,
            MOUTH_OPEN to 0.3f, MOUTH_ROUND to 0.45f, MOUTH_CURVE to -0.2f, FIN_L_ROT to -16f, FIN_R_ROT to -16f, FIN_GLOW to 1f,
            GLOW to 0.95f, FX_EXCLAIM to 1f, BLUSH to 0.1f,
        ) + core(CoreColors.Alert, 1f),
        Expression.Surprised to mapOf(
            EYE_SCALE to 1.2f, PUPIL_SIZE to 0.72f, BROW_L_Y to -0.055f, BROW_R_Y to -0.055f, BROW_ALPHA to 0.9f,
            MOUTH_OPEN to 0.72f, MOUTH_ROUND to 1f, FIN_L_ROT to -18f, FIN_R_ROT to -18f, FX_EXCLAIM to 0.55f, BODY_SQUASH to 0.05f,
            HAND_L_Y to 0.02f, HAND_R_Y to 0.02f, HAND_L_X to -0.66f, HAND_R_X to 0.66f,
        ) + core(CoreColors.Calm, 0.95f),
        Expression.Curious to mapOf(
            HEAD_TILT to 12f, HEAD_X to 0.02f, EYE_OPEN_L to 1.05f, EYE_OPEN_R to 0.82f, BROW_L_Y to -0.035f, BROW_L_ROT to -8f,
            MOUTH_CURVE to 0.15f, MOUTH_ROUND to 0.35f, MOUTH_OPEN to 0.12f, FIN_L_ROT to -12f, FIN_R_ROT to 8f, PUPIL_X to 0.25f,
        ) + core(CoreColors.Listen, 0.8f),
        Expression.Confused to mapOf(
            HEAD_TILT to -14f, BROW_L_ROT to 16f, BROW_R_ROT to -6f, BROW_R_Y to -0.03f, BROW_ALPHA to 0.85f,
            MOUTH_CURVE to -0.12f, MOUTH_X to 0.025f, MOUTH_WIDTH to 0.8f, EYE_OPEN_R to 0.8f, FX_QUESTION to 1f,
            FIN_L_ROT to 14f, FIN_R_ROT to -6f, PUPIL_X to -0.3f, PUPIL_Y to -0.3f,
        ) + core(CoreColors.Lilac, 0.75f),
        Expression.Sad to mapOf(
            EYE_OPEN_L to 0.74f, EYE_OPEN_R to 0.74f, PUPIL_Y to 0.35f, BROW_L_ROT to 26f, BROW_R_ROT to 26f, BROW_ALPHA to 0.9f,
            MOUTH_CURVE to -0.75f, MOUTH_WIDTH to 0.8f, FIN_L_ROT to 36f, FIN_R_ROT to 36f, HAND_L_Y to 0.27f, HAND_R_Y to 0.27f,
            HAND_L_X to -0.54f, HAND_R_X to 0.54f, GLOW to 0.35f, FX_TEAR to 0.7f, BLUSH to 0.1f, TAIL_LEN to 0.85f, BODY_SQUASH to -0.03f,
        ) + core(CoreColors.Blue, 0.4f),
        Expression.Sleepy to mapOf(
            EYE_OPEN_L to 0.56f, EYE_OPEN_R to 0.52f, MOUTH_CURVE to 0.1f, BROW_L_Y to 0.012f, BROW_R_Y to 0.012f,
            FIN_L_ROT to 18f, FIN_R_ROT to 18f, GLOW to 0.4f, HALO_ALPHA to 0.55f,
        ) + core(CoreColors.Sleep, 0.45f),
        Expression.Asleep to mapOf(
            EYE_OPEN_L to 0f, EYE_OPEN_R to 0f, MOUTH_OPEN to 0.14f, MOUTH_ROUND to 0.8f, FIN_L_ROT to 30f, FIN_R_ROT to 30f,
            FX_ZZZ to 1f, GLOW to 0.28f, BODY_Y to 0.05f, HALO_ALPHA to 0.35f, HAND_L_Y to 0.24f, HAND_R_Y to 0.24f, BLUSH to 0.5f,
        ) + core(CoreColors.Sleep, 0.3f),
        Expression.Thinking to mapOf(
            PUPIL_X to 0.45f, PUPIL_Y to -0.6f, BROW_R_Y to -0.03f, BROW_L_ROT to 6f, MOUTH_CURVE to 0f, MOUTH_X to 0.02f,
            MOUTH_WIDTH to 0.8f, HAND_R_X to 0.25f, HAND_R_Y to 0.12f, HAND_R_ROT to -25f, FX_THINK to 1f, HEAD_TILT to 6f,
            FIN_L_ROT to -4f, FIN_R_ROT to 10f,
        ) + core(CoreColors.Think, 0.9f),
        Expression.Listening to mapOf(
            FIN_L_ROT to -12f, FIN_R_ROT to -12f, FIN_GLOW to 0.95f, EYE_OPEN_L to 1.05f, EYE_OPEN_R to 1.05f, PUPIL_SIZE to 1.1f,
            MOUTH_CURVE to 0.3f, FX_WAVES to 1f, BODY_SQUASH to -0.02f, HEAD_Y to 0.01f,
        ) + core(CoreColors.Listen, 0.95f),
        Expression.Speaking to mapOf(EYE_SPARKLE to 1.2f, FIN_GLOW to 0.8f, MOUTH_CURVE to 0.45f, BLUSH to 0.45f) + core(CoreColors.Calm, 0.85f),
        Expression.Focused to mapOf(
            EYE_OPEN_L to 0.86f, EYE_OPEN_R to 0.86f, PUPIL_Y to 0.4f, BROW_L_ROT to -6f, BROW_R_ROT to -6f, BROW_L_Y to 0.01f, BROW_R_Y to 0.01f,
            MOUTH_CURVE to 0.15f, MOUTH_WIDTH to 0.85f, FX_PANEL to 1f, HAND_L_X to -0.2f, HAND_L_Y to 0.36f, HAND_R_X to 0.2f, HAND_R_Y to 0.36f,
            HAND_L_ROT to 10f, HAND_R_ROT to 10f,
        ) + core(CoreColors.Calm, 1f),
        Expression.Proud to mapOf(
            EYE_SMILE to 1f, MOUTH_OPEN to 0.6f, MOUTH_CURVE to 1f, MOUTH_WIDTH to 1.2f, BLUSH to 0.85f, FX_SPARKLE to 1f,
            HAND_L_X to -0.62f, HAND_L_Y to -0.32f, HAND_R_X to 0.62f, HAND_R_Y to -0.32f, HAND_L_ROT to -30f, HAND_R_ROT to -30f,
            FIN_L_ROT to -16f, FIN_R_ROT to -16f, FIN_GLOW to 1f, GLOW to 1.1f,
        ) + core(CoreColors.Gold, 1f),
        Expression.Sheepish to mapOf(
            EYE_OPEN_L to 0.8f, EYE_OPEN_R to 0.8f, EYE_SMILE to 0.3f, BROW_L_ROT to 16f, BROW_R_ROT to 16f, MOUTH_CURVE to -0.15f,
            MOUTH_WIDTH to 0.72f, MOUTH_X to 0.02f, HAND_R_X to 0.42f, HAND_R_Y to -0.4f, HAND_R_ROT to -60f, FX_SWEAT to 0.65f,
            FIN_L_ROT to 22f, FIN_R_ROT to 22f, BLUSH to 0.6f,
        ) + core(CoreColors.Amber, 0.55f),
        Expression.Shy to mapOf(
            EYE_SMILE to 0.9f, BLUSH to 1f, MOUTH_CURVE to 0.7f, MOUTH_WIDTH to 0.8f, HEAD_TILT to 8f, FIN_L_ROT to 10f, FIN_R_ROT to 10f,
            HAND_L_X to -0.3f, HAND_L_Y to 0.3f, HAND_R_X to 0.3f, HAND_R_Y to 0.3f,
        ) + core(CoreColors.Joy, 0.8f),
        Expression.Presenting to mapOf(
            EYE_SMILE to 0.3f, MOUTH_CURVE to 0.7f, MOUTH_OPEN to 0.15f, PUPIL_Y to 0.2f, FX_CARD to 1f, BLUSH to 0.5f,
            HAND_L_X to -0.26f, HAND_L_Y to 0.38f, HAND_R_X to 0.26f, HAND_R_Y to 0.38f, HAND_L_ROT to 20f, HAND_R_ROT to 20f,
        ) + core(CoreColors.Calm, 0.95f),
        Expression.Love to mapOf(
            EYE_SMILE to 1f, BLUSH to 1f, MOUTH_CURVE to 0.9f, MOUTH_OPEN to 0.2f, FX_HEART to 1f, HEAD_TILT to -6f,
            HAND_L_X to -0.36f, HAND_L_Y to 0.22f, HAND_R_X to 0.36f, HAND_R_Y to 0.22f,
        ) + core(CoreColors.Joy, 1f),
    )

    fun targets(e: Expression): Map<Channel, Float> = table.getValue(e)

    /** Full target array for an expression (neutral values for unspecified channels). */
    fun targetArray(e: Expression): FloatArray {
        val arr = Channel.neutralValues()
        targets(e).forEach { (c, v) -> arr[c.ordinal] = v }
        return arr
    }
}
