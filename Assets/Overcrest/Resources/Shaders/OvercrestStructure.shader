Shader "Overcrest/Structure"
{
    // Barriers, slabs, girders, pylons and buildings. Texture coordinates are metres, patterns are drawn in the shader so
    // they stay crisp at any distance and need no texture memory.
    Properties
    {
        _Color ("Base colour", Vector) = (0.6, 0.6, 0.6, 1)
        _Color2 ("Second colour", Vector) = (0.1, 0.1, 0.1, 1)
        _DetailMap ("Normal, roughness, occlusion", 2D) = "bump" {}
        _MainTex ("Print", 2D) = "white" {}
        _Scale ("Tiling (1/m), normal, roughness min, max", Vector) = (0.5, 0.5, 0.4, 0.8)
        _Look ("Metallic, seam spacing, dirt, clear coat", Vector) = (0, 3, 0.4, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "OvercrestCore.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Color, _Color2, _Scale, _Look;
        float4 _DetailMap_ST, _MainTex_ST;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_local _PAT_PLAIN _PAT_PANEL _PAT_CURB _PAT_HAZARD _PAT_FACADE _PAT_PRINT _PAT_CORR _PAT_STREET _PAT_CROWD _PAT_LAWN _PAT_BASALT

            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float DOT2(float2 v) { return dot(v, v); }

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; float4 aux : TEXCOORD4; half4 light : TEXCOORD5; half4 fog : TEXCOORD6; half4 color : COLOR; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w);
                o.uv = i.uv; o.aux = i.aux; o.color = i.color;
                OcVertexLight(i.light, o.normalWS, o.light);
                o.fog = OcFog(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                half3 n = normalize(i.normalWS), v = normalize(_WorldSpaceCameraPos - i.positionWS);
                half4 det = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv * _Scale.x);
                half4 grime = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv * float2(0.043, 0.11));
                OcSurface s;
                s.metallic = _Look.x; s.specular = 1; s.emission = 0; s.occlusion = 1;
                s.rough = lerp(_Scale.z, _Scale.w, det.b);
                half3 nts = OcNormal(det, _Scale.y);
                half3 base = _Color.rgb * i.color.rgb;
                half dirt = saturate(grime.g * 1.5 - 0.45) * _Look.z;

            #if defined(_PAT_PANEL)
                // cladding: a seam every few metres with a bevel that catches light
                float d = (abs(frac(i.uv.x / _Look.y) - 0.5) - 0.5) * _Look.y;
                half seam = OcLine(d, 0.014), soft = saturate(1 + d / 0.05);
                base *= 1 - 0.72 * seam; nts.x += soft * soft * 0.5 * (frac(i.uv.x / _Look.y) < 0.5 ? -1 : 1) * saturate(1 - fwidth(i.uv.x) * 12);
                half tone = OcHash(floor(float2(i.uv.x / _Look.y, 3.1))); base *= 0.95 + 0.1 * tone;
                s.rough += (tone - 0.5) * 0.08;
            #elif defined(_PAT_CURB)
                half k = OcStripes(i.uv.x / 4.0);
                base = lerp(_Color.rgb, _Color2.rgb, k);
                half scuff = saturate(grime.r * 1.8 - 0.8); base = lerp(base, half3(0.06, 0.06, 0.065), scuff * 0.45);
                // sawtooth ribs
                nts.x += (abs(frac(i.uv.x * 2.0) - 0.5) - 0.25) * 1.1 * saturate(1 - fwidth(i.uv.x) * 5);
            #elif defined(_PAT_HAZARD)
                half k = OcStripes((i.uv.x + i.uv.y) / 1.1);
                base = lerp(_Color.rgb, _Color2.rgb, k) * i.color.rgb;
                half chip = saturate(grime.b * 2.2 - 1.45); base = lerp(base, half3(0.2, 0.2, 0.21), chip * 0.7); s.rough += chip * 0.2;
            #elif defined(_PAT_FACADE)
                UNITY_BRANCH if (_Look.w > 0.5)
                {
                    // a palace: tall windows with round heads between pilasters, a cornice above every storey, light behind most of the panes
                    float2 g = i.uv / float2(4.2, 6.2), id = floor(g), q = (frac(g) - float2(0.5, 0)) * float2(4.2, 6.2); half2 fw = fwidth(i.uv); half blur = saturate(max(fw.x, fw.y) * 0.8 - 0.25), h0 = OcHash(id);
                    float d = max(q.y > 3.7 ? length(float2(q.x, q.y - 3.7)) - 1.15 : abs(q.x) - 1.15, 0.9 - q.y);
                    half pane = 1 - OcStep(d), frame = OcStep(d) * (1 - OcStep(d - 0.26)), pilaster = OcStep(abs(q.x) - 1.70), cornice = OcStep(q.y - 5.45), shade = OcStep(q.y - 5.1) * (1 - cornice);
                    half bars = max(OcLine(q.x, 0.05), max(OcLine(q.y - 2.2, 0.05), OcLine(q.y - 3.7, 0.06))); half relief = lerp(saturate(frame + pilaster + cornice), 0.45, blur);
                    pane = lerp(pane * (1 - bars), 0.30, blur); shade = lerp(shade, 0.06, blur); h0 = lerp(h0, 0.5, blur);
                    half lit = lerp(step(0.16, h0), 0.84, blur) * _OcWorld.y;
                    base = lerp(_Color.rgb * i.color.rgb * (0.80 + 0.30 * relief) * (1 - 0.45 * shade), _Color2.rgb, pane); s.metallic = 0; s.specular = lerp(1, 2.2, pane); s.rough = lerp(0.6, 0.08, pane); dirt *= 1 - pane;
                    nts.x += (OcLine(abs(q.x) - 1.66, 0.09) - OcLine(d - 0.29, 0.07) * step(q.y, 3.7)) * sign(q.x) * -0.9 * (1 - blur); nts = lerp(nts, half3(0, 0, 1), pane);
                    s.emission = pane * lit * half3(1.0, 0.62, 0.28) * (0.45 + 0.75 * h0) * lerp(1.15 - 0.16 * (float)q.y, 0.8, blur);
                }
                else
                {
                // curtain wall: glass bays with mullions, a few lit at night. Everything fades to its average before it can shimmer.
                float2 g = i.uv / float2(1.6, 3.4); float2 c = frac(g); float2 id = floor(g); half2 fw = fwidth(g); half blur = saturate(max(fw.x, fw.y) * 1.3 - 0.35);
                half mull = max(OcLine((c.x - 0.5) * 1.6 - sign(c.x - 0.5) * 0.8, 0.05), OcLine((c.y - 0.5) * 3.4 - sign(c.y - 0.5) * 1.7, 0.32)); mull = lerp(mull, 0.26, blur);
                // Whole numbers only: an interpolated seed differs from pixel to pixel in the last bits, and the windows turn into noise.
                float2 house = floor(i.color.rg * 255.0 + 0.5); half h0 = OcHash(id + house * 0.31), wing = OcHash(floor(g / float2(5, 3)) + house * 0.17); half far = saturate(max(fw.x / 5, fw.y / 3) * 1.6 - 0.35); wing = lerp(wing * wing, 0.33, far);
                half lit = step(0.90 - 0.55 * wing, h0); lit = lerp(lit, 0.05 + 0.26 * wing, blur) * _OcWorld.y; h0 = lerp(h0, 0.62, blur);
                half3 glass = _Color2.rgb * (0.7 + 0.6 * h0);
                base = lerp(glass, _Color.rgb * i.color.rgb, mull); s.metallic = 0; s.specular = lerp(2.2, 1, mull);
                s.rough = lerp(0.06 + 0.05 * h0, 0.6, mull); nts = lerp(half3((h0 - 0.5) * 0.03, (OcHash(id + 3.3) - 0.5) * 0.03, 1), nts, mull);
                half3 lamp = lerp(half3(1.0, 0.60, 0.30), half3(0.62, 0.80, 1.0), lerp(step(0.86, h0), 0.18, blur)); half drape = lerp(0.55 + 0.45 * saturate(c.y * 1.4), 0.8, blur);
                s.emission = lit * (1 - mull) * lamp * (0.35 + h0 * 0.9) * drape * 0.85; dirt *= mull;
                }
            #elif defined(_PAT_CORR)
                // pressed steel sheet of containers and sheds
                float w = i.uv.x / _Look.y; half keep = saturate(1.2 - fwidth(w) * 2.4); half wave = abs(frac(w) - 0.5) * 2; half face = smoothstep(0.30, 0.42, wave) - smoothstep(0.58, 0.70, wave);
                nts.x += (frac(w) < 0.5 ? 1 : -1) * face * 0.9 * keep; base *= lerp(0.92, lerp(0.8, 1.04, smoothstep(0.3, 0.7, wave)), keep);
                half rust = saturate(grime.b * 2.4 - 1.55) * _Look.z; base = lerp(base, half3(0.16, 0.07, 0.035), rust * 0.8); s.rough += rust * 0.3;
            #elif defined(_PAT_STREET)
                // city streets far below: blocks, lanes, lamp light and traffic. uv = world position in metres.
                float2 q = i.uv / _Look.y, cell = floor(q); float2 m = (frac(q) - 0.5) * _Look.y; float2 a = abs(m); float hw = _Look.w * 0.5; half road = saturate(OcStep(a.x - (_Look.y * 0.5 - hw)) + OcStep(a.y - (_Look.y * 0.5 - hw)));
                base = lerp(_Color2.rgb * (0.7 + 0.6 * OcHash(floor(i.uv / 7.0))), _Color.rgb, road);
                float2 d = _Look.y * 0.5 - a; half alongZ = d.x < d.y ? 1 : 0; float lat = alongZ > 0.5 ? d.x * (m.x < 0 ? 1 : -1) : d.y * (m.y < 0 ? 1 : -1), run = alongZ > 0.5 ? i.uv.y : i.uv.x;
                base += road * 0.35 * OcLine(lat, 0.12); half pole = exp(-DOT2(float2(abs(lat) - hw + 1.0, (frac(run / 28.0) - 0.5) * 28.0)) / 40.0); s.emission = half3(1.0, 0.62, 0.32) * pole * 0.28 * _OcWorld.y;
                float side = lat < 0 ? 1 : -1, lane = abs(lat) < hw * 0.55 ? 0 : 1, vel = side * (9 + lane * 4), u = (run - vel * _OcWorld.x) / 24.0; half h1 = OcHash(float2(floor(u), lane * 7 + side * 3 + floor(alongZ > 0.5 ? q.x + 0.5 : q.y + 0.5) * 13.7 + alongZ * 91)); float du = (frac(u) - 0.5) * 24.0, dl = abs(lat) - hw * (0.28 + 0.5 * lane);
                half car = step(0.45, h1) * road * saturate(1.6 - fwidth(run) * 0.35); s.emission += car * _OcWorld.y * (exp(-(du * du * 0.5 + dl * dl * 1.6)) * lerp(half3(3.2, 0.25, 0.12), half3(3.0, 2.8, 2.4), step(0, side)) + exp(-(DOT2(float2(du - 5 * sign(vel), dl)) * 0.07)) * 0.16 * half3(1, 0.95, 0.85));
            #elif defined(_PAT_CROWD)
                // full stands: one picture of 25.6 m by 16 rows. Alpha marks clothes in the colours of the stand.
                float2 q = i.uv / float2(25.6, 12.8); half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, q); half3 fan = i.color.rgb;
                base = lerp(t.rgb, t.rgb * fan * 1.15, t.a) * _Color.rgb; nts = half3(0, 0, 1); s.rough = 0.9; s.specular = 0.4; dirt = 0;
                // Camera flashes. The grid they live on coarsens with distance, so a flash is never smaller than a pixel.
                float2 seat = q * float2(40, 16), fs = max(fwidth(seat.x), fwidth(seat.y)); float big = exp2(max(0, ceil(log2(fs.x * 1.4)))); float2 id = floor(seat / big); float beat = floor(_OcWorld.x * 7 + OcHash(id + 3.7) * 9);
                half flash = step(1 - 0.00016 * _Look.w * min(big * big, 60), OcHash(id * 0.37 + frac(beat * 0.0713) * 41.0)); s.emission = flash * half3(5.0, 5.2, 5.6);
            #elif defined(_PAT_LAWN)
                // mown lawn: rings that follow the bowl (aux.y counts metres from its wall), dry patches. uv = world position in metres.
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv * 0.21), far = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv * 0.034); half v0 = OcLuma(t.rgb), v1 = OcLuma(far.rgb);
                half mow = (OcStripes(i.aux.y / 22.0) - 0.5) * 0.36;
                base = lerp(_Color.rgb, _Color2.rgb, saturate(i.color.g * 0.8 + (v1 - 0.2) * 1.2 - 0.3)) * (0.35 + v0 * 2.6) * (0.75 + v1 * 1.1) * (1 + mow * (1 - i.color.r));
                base = lerp(base, half3(0.17, 0.145, 0.105) * (0.4 + v0 * 2.6), saturate(i.color.r * 1.7 - 0.55 + (v0 - 0.25))); s.rough = 0.92; s.specular = 0.5; dirt = 0;
            #elif defined(_PAT_BASALT)
                // columns of cooled lava: each a prism with a broad face and two that turn away, cracked across at its own heights, moss in the joints
                float w = i.uv.x / _Look.y, c0 = floor(w), f = w - c0; half near = saturate(1.25 - fwidth(w) * 2.2), h0 = OcHash(float2(c0, 1.7)), h1 = OcHash(float2(c0, 5.3));
                half turn = (OcStep((f - 0.75) * _Look.y) - OcStep((0.25 - f) * _Look.y)) * near; float tall = 1.3 + 2.4 * h0, y = i.uv.y / tall + h1 * 9.0; half k0 = OcHash(float2(floor(y), c0 + 3.1));
                half joint = OcLine((abs(f - 0.5) - 0.5) * _Look.y, 0.07) * near, crack = OcLine((abs(frac(y) - 0.5) - 0.5) * tall, 0.035) * near;
                nts.x += turn * 1.25; nts = normalize(nts); base *= (0.66 + 0.68 * lerp(0.5, h0, near)) * (0.86 + 0.28 * lerp(0.5, k0, near)) * (1 - 0.72 * joint) * (1 - 0.5 * crack);
                base = lerp(base, _Color2.rgb * (0.6 + 0.8 * det.b), saturate(grime.r * 2.2 - 1.15) * (0.25 + 0.55 * joint)); s.occlusion = 1 - 0.55 * joint; s.rough += (k0 - 0.5) * 0.14 * near;
            #elif defined(_PAT_PRINT)
                // printed sheets and crowds: uv addresses the sign atlas, aux.xy carries metres for the detail
                base *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb; nts = half3(0, 0, 1); s.rough = 0.62; dirt = 0;
            #endif
                base = lerp(base, base * half3(0.5, 0.46, 0.42), dirt); s.rough = saturate(s.rough + dirt * 0.25);
                s.albedo = base;
                s.normal = OcToWorld(normalize(nts), n, i.tangentWS);
                half4 light = half4(i.light.rgb, OcSun(i.positionWS, i.light.a));
                return half4(OcApplyFog(OcShade(s, v, light) + OcLamps(s, i.positionWS), i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex OcShadowVert
            #pragma fragment OcShadowFrag
            #include "OvercrestShadow.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex OcDepthVert
            #pragma fragment OcDepthFrag
            #include "OvercrestShadow.hlsl"
            ENDHLSL
        }
    }
}
