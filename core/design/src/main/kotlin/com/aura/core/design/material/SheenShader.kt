package com.aura.core.design.material

import android.graphics.RuntimeShader
import android.os.Build
import androidx.annotation.RequiresApi
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb

/**
 * AGSL sheen for holographic, iridescent and liquid-glass materials: interfering colour bands that
 * shift with time and device tilt, strongest towards the edges (a cheap Fresnel term). API 33+;
 * older devices and Economy mode use gradient approximations instead.
 */
@RequiresApi(Build.VERSION_CODES.TIRAMISU)
class SheenShader {
    val shader = RuntimeShader(SOURCE)

    fun update(width: Float, height: Float, time: Float, tiltX: Float, tiltY: Float, c1: Color, c2: Color, c3: Color, strength: Float, mode: Float) {
        shader.setFloatUniform("size", width.coerceAtLeast(1f), height.coerceAtLeast(1f))
        shader.setFloatUniform("time", time)
        shader.setFloatUniform("tilt", tiltX, tiltY)
        shader.setColorUniform("c1", c1.toArgb())
        shader.setColorUniform("c2", c2.toArgb())
        shader.setColorUniform("c3", c3.toArgb())
        shader.setFloatUniform("strength", strength.coerceIn(0f, 1f))
        shader.setFloatUniform("mode", mode)
    }

    companion object {
        /** mode 0 = holographic bands, 1 = iridescent flow, 2 = liquid rim light. */
        private const val SOURCE = """
            uniform float2 size;
            uniform float time;
            uniform float2 tilt;
            layout(color) uniform half4 c1;
            layout(color) uniform half4 c2;
            layout(color) uniform half4 c3;
            uniform float strength;
            uniform float mode;

            half4 main(float2 p) {
                float2 uv = p / size;
                float2 q = uv - 0.5;
                float edge = clamp(length(q * float2(1.0, size.y / size.x * 0.5 + 0.5)) * 1.6, 0.0, 1.0);
                float fres = pow(edge, 1.6);
                half4 col;
                float a;
                if (mode < 0.5) {
                    float b1 = sin((uv.x * 5.0 + uv.y * 3.0) + time * 0.6 + tilt.x * 3.0) * 0.5 + 0.5;
                    float b2 = sin((uv.y * 6.0 - uv.x * 2.0) - time * 0.45 + tilt.y * 3.0) * 0.5 + 0.5;
                    col = mix(mix(c1, c2, b1), c3, b2 * 0.7);
                    a = 0.35 + 0.65 * fres;
                } else if (mode < 1.5) {
                    float f = sin(uv.x * 2.2 + uv.y * 1.7 + time * 0.25 + tilt.x * 2.0) * 0.5 + 0.5;
                    float g = cos(uv.y * 2.6 - time * 0.2 + tilt.y * 2.0) * 0.5 + 0.5;
                    col = mix(mix(c1, c2, f), c3, g * 0.5);
                    a = 0.5 + 0.5 * fres;
                } else {
                    float rim = smoothstep(0.55, 1.0, edge);
                    float side = clamp(0.5 - q.x * 0.8 - q.y * 1.2 + tilt.x * 0.3, 0.0, 1.0);
                    col = mix(c2, c1, side);
                    a = rim * (0.4 + 0.6 * side);
                }
                return half4(col.rgb, 1.0) * half(a * strength);
            }
        """
    }
}
