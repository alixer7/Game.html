package com.aura.luma.rig

/**
 * Spring characteristics per body part. Floppy parts (fins, tail) use low damping so they overshoot
 * and trail behind the body, giving natural secondary motion; the mouth is fast for lip-sync.
 */
enum class SpringGroup(val stiffness: Float, val damping: Float) {
    Body(140f, 0.62f),
    Face(280f, 0.82f),
    Eyes(700f, 0.95f),
    Mouth(1100f, 0.9f),
    Fins(95f, 0.42f),
    Hands(170f, 0.6f),
    Tail(70f, 0.45f),
    Halo(60f, 0.8f),
    Color(36f, 1f),
    Effects(55f, 1f),
}

/**
 * Animatable parameters of Luma's rig. Units are character units (body height ≈ 1) for positions,
 * degrees for rotations and 0..1 for most intensities.
 */
enum class Channel(val group: SpringGroup, val neutral: Float) {
    // Body
    BODY_X(SpringGroup.Body, 0f),
    BODY_Y(SpringGroup.Body, 0f),
    BODY_ROT(SpringGroup.Body, 0f),
    BODY_SQUASH(SpringGroup.Body, 0f),
    BODY_SCALE(SpringGroup.Body, 1f),
    BODY_ALPHA(SpringGroup.Effects, 1f),
    BODY_LEAN(SpringGroup.Body, 0f),

    // Face (features slide within the body to read as head turns)
    HEAD_X(SpringGroup.Face, 0f),
    HEAD_Y(SpringGroup.Face, 0f),
    HEAD_TILT(SpringGroup.Face, 0f),

    // Eyes
    EYE_OPEN_L(SpringGroup.Eyes, 1f),
    EYE_OPEN_R(SpringGroup.Eyes, 1f),
    EYE_SMILE(SpringGroup.Face, 0f),
    EYE_SCALE(SpringGroup.Face, 1f),
    PUPIL_X(SpringGroup.Eyes, 0f),
    PUPIL_Y(SpringGroup.Eyes, 0f),
    PUPIL_SIZE(SpringGroup.Face, 1f),
    EYE_SPARKLE(SpringGroup.Face, 1f),

    // Brows
    BROW_L_Y(SpringGroup.Face, 0f),
    BROW_R_Y(SpringGroup.Face, 0f),
    BROW_L_ROT(SpringGroup.Face, 0f),
    BROW_R_ROT(SpringGroup.Face, 0f),
    BROW_ALPHA(SpringGroup.Face, 0.55f),

    // Mouth
    MOUTH_OPEN(SpringGroup.Mouth, 0f),
    MOUTH_WIDTH(SpringGroup.Mouth, 1f),
    MOUTH_CURVE(SpringGroup.Face, 0.35f),
    MOUTH_ROUND(SpringGroup.Mouth, 0f),
    MOUTH_X(SpringGroup.Face, 0f),

    // Petal fins (ears)
    FIN_L_ROT(SpringGroup.Fins, 0f),
    FIN_R_ROT(SpringGroup.Fins, 0f),
    FIN_L_LEN(SpringGroup.Fins, 1f),
    FIN_R_LEN(SpringGroup.Fins, 1f),
    FIN_GLOW(SpringGroup.Color, 0.6f),

    // Floating hands
    HAND_L_X(SpringGroup.Hands, -0.6f),
    HAND_L_Y(SpringGroup.Hands, 0.16f),
    HAND_L_ROT(SpringGroup.Hands, 0f),
    HAND_L_POINT(SpringGroup.Hands, 0f),
    HAND_L_SCALE(SpringGroup.Hands, 1f),
    HAND_R_X(SpringGroup.Hands, 0.6f),
    HAND_R_Y(SpringGroup.Hands, 0.16f),
    HAND_R_ROT(SpringGroup.Hands, 0f),
    HAND_R_POINT(SpringGroup.Hands, 0f),
    HAND_R_SCALE(SpringGroup.Hands, 1f),

    // Tail wisp
    TAIL_SWAY(SpringGroup.Tail, 0f),
    TAIL_LEN(SpringGroup.Tail, 1f),

    // Halo ribbon
    HALO_TILT(SpringGroup.Halo, -12f),
    HALO_SCALE(SpringGroup.Halo, 1f),
    HALO_ALPHA(SpringGroup.Color, 0.85f),

    // Heart core colour and light
    CORE_R(SpringGroup.Color, 0.20f),
    CORE_G(SpringGroup.Color, 0.90f),
    CORE_B(SpringGroup.Color, 0.96f),
    CORE_INTENSITY(SpringGroup.Color, 0.7f),
    CORE_SCALE(SpringGroup.Face, 1f),
    GLOW(SpringGroup.Color, 0.6f),
    BLUSH(SpringGroup.Color, 0.35f),

    // Expressive effects
    FX_SPARKLE(SpringGroup.Effects, 0f),
    FX_QUESTION(SpringGroup.Effects, 0f),
    FX_EXCLAIM(SpringGroup.Effects, 0f),
    FX_SWEAT(SpringGroup.Effects, 0f),
    FX_TEAR(SpringGroup.Effects, 0f),
    FX_ZZZ(SpringGroup.Effects, 0f),
    FX_THINK(SpringGroup.Effects, 0f),
    FX_CARD(SpringGroup.Effects, 0f),
    FX_PANEL(SpringGroup.Effects, 0f),
    FX_WAVES(SpringGroup.Effects, 0f),
    FX_HEART(SpringGroup.Effects, 0f),
    ;

    companion object {
        val COUNT = entries.size
        fun neutralValues(): FloatArray = FloatArray(COUNT) { entries[it].neutral }
    }
}

/** An immutable-by-convention snapshot of every channel plus clock-driven values. */
class LumaPose(
    val values: FloatArray = Channel.neutralValues(),
    /** Seconds since the animator started; drives continuous effects (halo spark, sparkles). */
    var time: Float = 0f,
    /** Angle of the halo spark in degrees (continuous, not spring driven). */
    var haloAngle: Float = 0f,
) {
    operator fun get(c: Channel): Float = values[c.ordinal]
    operator fun set(c: Channel, v: Float) {
        values[c.ordinal] = v
    }

    fun copy(): LumaPose = LumaPose(values.copyOf(), time, haloAngle)

    companion object {
        fun neutral() = LumaPose()
    }
}

/**
 * Damped spring integrated with semi-implicit Euler in fixed sub-steps (stable at any frame rate).
 */
internal object SpringSolver {
    private const val MAX_STEP = 1f / 240f

    fun step(position: FloatArray, velocity: FloatArray, target: FloatArray, dt: Float, stiffnessScale: Float = 1f) {
        if (dt <= 0f) return
        var remaining = dt.coerceAtMost(0.1f)
        while (remaining > 1e-6f) {
            val h = minOf(remaining, MAX_STEP)
            for (i in position.indices) {
                val g = Channel.entries[i].group
                val k = g.stiffness * stiffnessScale
                val c = 2f * g.damping * kotlin.math.sqrt(k)
                val a = -k * (position[i] - target[i]) - c * velocity[i]
                velocity[i] += a * h
                position[i] += velocity[i] * h
            }
            remaining -= h
        }
    }
}
