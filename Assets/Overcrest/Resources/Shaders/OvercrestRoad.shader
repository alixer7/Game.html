Shader "Overcrest/Road"
{
    // Every drivable surface. Texture coordinates are metres: u across the road, v along it. aux holds the distance to the
    // left and right lane edge, the lane width and how much rubber the racing line has left here.
    Properties
    {
        _Color ("Base colour", Vector) = (0.1, 0.1, 0.1, 1)
        _Color2 ("Second colour", Vector) = (0.2, 0.2, 0.2, 1)
        _Paint ("Paint colour", Vector) = (0.8, 0.8, 0.8, 1)
        _ColorMap ("Colour and height", 2D) = "white" {}
        _DetailMap ("Normal, roughness, occlusion", 2D) = "bump" {}
        _Scale ("Tiling (1/m), normal, roughness min, max", Vector) = (0.25, 1, 0.5, 0.9)
        _Mix ("Texture colour share, macro variation, wear, sparkle", Vector) = (1, 0.3, 0.5, 0)
        _Strata ("Layers in steep loose ground: colour, strength", Vector) = (1, 1, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "OvercrestCore.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Color, _Color2, _Paint, _Scale, _Mix, _Strata;
        float4 _ColorMap_ST, _DetailMap_ST;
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
            #pragma multi_compile_local _SURF_ASPHALT _SURF_WET _SURF_LOOSE _SURF_ICE _SURF_POLYMER _SURF_MAG _SURF_BANK _SURF_PLATE

            TEXTURE2D(_ColorMap); SAMPLER(sampler_ColorMap);
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; float4 aux : TEXCOORD4; half4 light : TEXCOORD5; half4 fog : TEXCOORD6; half4 color : TEXCOORD7; };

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
                float2 uv = i.uv * _Scale.x;
                half4 col = SAMPLE_TEXTURE2D(_ColorMap, sampler_ColorMap, uv);
                half4 det = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, uv);
                half4 macro = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv * float2(0.031, 0.017));
                half4 streak = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv * float2(0.22, 0.0061));
                half edge = min(i.aux.x, i.aux.y);
                half wear = i.aux.w * saturate(0.35 + streak.r * 1.1) * _Mix.z;
                half pix = fwidth(i.uv.x) + fwidth(i.uv.y);

                OcSurface s;
                s.metallic = 0; s.specular = 1; s.emission = 0; s.occlusion = 1;
                half3 nts = OcNormal(det, _Scale.y);
                s.rough = lerp(_Scale.z, _Scale.w, det.b);
                half var = (macro.r - 0.5) * _Mix.y;

            #if defined(_SURF_ASPHALT) || defined(_SURF_WET)
                half grain = OcLuma(col.rgb);
                half3 base = _Color.rgb * (0.35 + grain * 1.25) * (1 + var * 0.8);
                // the aggregate shows through where the binder has worn off, in long strips along the road
                base = lerp(base, _Color2.rgb * (0.35 + 1.25 * grain), saturate(streak.b * 1.7 - 0.55) * 0.55);
                // rubber laid down on the racing line
                base *= 1 - 0.55 * wear; s.rough -= 0.16 * wear;
                // expansion joints across the slab and a fine seam along the paving lanes
                float js = abs(frac(i.uv.y / 18.0 + 0.5) - 0.5) * 18.0;
                half joint = OcLine(js, 0.022), seam = OcLine(abs(i.uv.x) - i.aux.z * 0.25, 0.012) * 0.6;
                base *= 1 - 0.45 * max(joint, seam);
                // paint: edge line, ticks that read as speed
                half worn = saturate(1.25 - macro.b * 0.9 - wear);
                half line0 = OcLine(edge - 0.42, 0.085);
                float tk = abs(frac(i.uv.y / 6.0) - 0.5) * 6.0;
                half tick = OcLine(tk, 0.12) * OcStep(edge - 0.62) * OcStep(1.35 - edge);
                half paint = max(line0, tick * 0.85) * worn * step(3.0, i.aux.z);
                base = lerp(base, _Paint.rgb * (0.75 + 0.3 * grain), paint * 0.92);
                s.rough = lerp(s.rough, 0.42, paint); nts = lerp(nts, half3(0, 0, 1), paint * 0.6);
              #if defined(_SURF_WET)
                half pud = saturate((macro.r * 0.7 + SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv * 0.09).g * 0.5 - 0.44) * 5.0 + i.aux.w * 0.25);
                base *= lerp(0.62, 0.34, pud);
                float t = _OcWorld.x;
                half2 rip = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv * 0.11 + float2(t * 0.021, t * 0.033)).xy + SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv * 0.13 - float2(t * 0.027, t * 0.019)).xy - 1;
                nts = lerp(half3(nts.xy * 0.6, nts.z), half3(rip * 0.05, 1), pud);
                s.rough = lerp(0.34, 0.045, pud); s.specular = lerp(1.0, 0.75, pud); s.occlusion = 1;
              #endif
                s.albedo = base;

            #elif defined(_SURF_LOOSE)
                half3 base = lerp(_Color.rgb * (0.5 + OcLuma(col.rgb) * 1.2), col.rgb * _Color.rgb * 2.0, _Mix.x);
                half4 col2 = SAMPLE_TEXTURE2D(_ColorMap, sampler_ColorMap, uv.yx * 0.37 + 0.21);
                base = lerp(base, base * (col2.rgb * 1.6 + 0.35), 0.45);
                base = lerp(base, _Color2.rgb * (0.5 + OcLuma(col.rgb)), saturate(macro.g * 1.1 - 0.15) * _Mix.y * 0.8);
                // ruts: packed, darker and smoother where cars run
                half rut = saturate(wear * 1.5) * (0.6 + 0.4 * streak.g);
                base *= 1 - 0.34 * rut; s.rough = saturate(s.rough - 0.12 * rut);
                nts.xy += (streak.rg - 0.5) * half2(1.2, 0.1) * (0.25 + rut) * 0.6; nts.xy *= 1 - 0.35 * rut; nts = normalize(nts);
                // Steep faces show the layers of the rock below: level lines that make the shape of a slope readable.
                half cliff = smoothstep(0.86, 0.62, n.y) * _Strata.a, layer = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, float2(i.positionWS.y * 0.085 + macro.r * 0.10, 0.37 + macro.g * 0.05)).r;
                base = lerp(base, base * lerp(_Strata.rgb, half3(1.55, 1.40, 1.20), smoothstep(0.34, 0.62, layer)), cliff);
                // loose material gathers at the sides
                half bank = saturate(1 - edge * 0.7); base *= 1 + 0.12 * bank;
                // Kept ground of an arena: mowing bands across the road (_Color2.a), chalk along its edges (_Paint.a). Both read as speed.
                half blades = OcLuma(col.rgb), mow = (OcStripes(i.uv.y / 12.0) - 0.5) * _Color2.a; base *= 1 + mow * (0.42 - 0.3 * rut);
                base = lerp(base, base * half3(1.75, 1.15, 0.95), rut * 0.7 * _Color2.a);
                half chalk = OcLine(edge - 0.5, 0.075) * saturate(1.5 - macro.b * 1.1 - rut) * _Paint.a; base = lerp(base, _Paint.rgb * (0.72 + 0.5 * blades), chalk * 0.9);
                s.albedo = base * (1 + var);
                half sp = step(0.988, OcHash(floor(i.uv * 55.0))) * saturate(1 - pix * 26.0) * _Mix.w;
                s.emission = sp * _MainLightColor.rgb * i.light.a * pow(saturate(dot(reflect(-v, normalize(n + (OcHash(floor(i.uv * 55.0) + 7.7) - 0.5))), _MainLightPosition.xyz)), 8) * 1.5;

            #elif defined(_SURF_ICE)
                // clear ice over a darker body: a parallax shifted crack layer below a polished skin
                half3 vt = half3(dot(v, i.tangentWS.xyz), dot(v, cross(n, i.tangentWS.xyz) * i.tangentWS.w), dot(v, n));
                float2 off = -vt.xy / max(vt.z, 0.25) * 0.05;
                half deep = SAMPLE_TEXTURE2D(_ColorMap, sampler_ColorMap, uv + off).r, deeper = SAMPLE_TEXTURE2D(_ColorMap, sampler_ColorMap, uv * 0.43 + off * 2.2 + 0.3).r;
                half crack = saturate(deep * 1.3 - 0.35);
                half3 base = lerp(_Color.rgb, _Color2.rgb, saturate(deeper * 0.9 + macro.r * 0.5 - 0.25));
                base = lerp(base, half3(0.72, 0.86, 0.92), crack * 0.55);
                half scr = saturate(wear * streak.g * 1.8); base = lerp(base, half3(0.75, 0.85, 0.9), scr * 0.5);
                half frost = saturate(1 - edge * 0.55) + saturate(macro.g * 2.2 - 1.35); base = lerp(base, half3(0.78, 0.86, 0.92), saturate(frost) * 0.7);
                s.rough = saturate(0.06 + scr * 0.35 + saturate(frost) * 0.5 + crack * 0.08); nts = OcNormal(det, _Scale.y * (0.25 + saturate(frost)));
                s.albedo = base; s.specular = 1.1; s.occlusion = 1;

            #elif defined(_SURF_POLYMER)
                // moulded mats with a glossy skin: two tones in wide arrows that point where the road goes, studs that show up close
                float2 g = i.uv / 3.0, c = (abs(frac(g) - 0.5) - 0.5) * 3.0; half gap = max(OcLine(c.x, 0.02), OcLine(c.y, 0.02));
                half arrow = OcStripes((i.uv.y - abs(i.uv.x) * 0.8) / 14.0);
                float2 q = (frac(i.uv * 2.0) - 0.5) * 0.5; float r = length(q); half stud = saturate((0.115 - r) / max(pix, 0.004) + 0.5) * saturate(1.4 - pix * 14.0), ring = OcLine(r - 0.115, 0.014) * saturate(1.4 - pix * 14.0);
                half3 base = lerp(_Color.rgb, _Color2.rgb, arrow) * (1 + var * 0.5) * (1 + 0.10 * stud - 0.35 * ring);
                base = lerp(base, _Paint.rgb, OcLine(edge - 0.35, 0.14)); base *= 1 - gap * 0.5; base *= 1 - 0.45 * wear;
                s.rough = 0.22 + det.b * 0.16 + 0.16 * wear + 0.08 * stud; nts = half3(nts.xy * 0.35, 1);
                s.albedo = base; s.specular = 1.2; s.occlusion = 1 - gap * 0.4;

            #elif defined(_SURF_BANK)
                // painted slope: aux = metres from the lane, metres to the rim, length, and how much this is the outside of a bend
                half grain = OcLuma(col.rgb);
                half3 base = _Color.rgb * (0.50 + grain * 0.95) * (1 + var * 0.5);
                float js = abs(frac(i.uv.y / 12.0) - 0.5) * 12.0; half seam = OcLine(js, 0.02);
                half t = i.aux.x / max(i.aux.z, 0.5), tall = smoothstep(6.5, 9.0, i.aux.z);
                // Tall walls are dark panels with one painted stripe at riding height; low banks are painted all over.
                float2 pg = float2(i.aux.x / 2.4, i.uv.y / 6.0), pc = (abs(frac(pg) - 0.5) - 0.5) * float2(2.4, 6.0); half ph = OcHash(floor(pg) + 0.71), pblur = saturate(max(fwidth(pg.x), fwidth(pg.y)) * 1.5 - 0.4);
                half3 panel = half3(0.080, 0.085, 0.096) * (0.6 + grain * 0.8) * lerp(0.8 + 0.4 * ph, 1, pblur) * (1 - 0.55 * max(OcLine(pc.x, 0.018), OcLine(pc.y, 0.018)));
                half stripe = OcStep(i.aux.x - i.aux.z * 0.42) * OcStep(i.aux.z * 0.64 - i.aux.x);
                base = lerp(base, lerp(panel, base, stripe), tall); seam *= 1 - tall;
                float along = (i.uv.y + abs(i.aux.x - i.aux.z * 0.53) * 1.15) / 14.0; half mark = OcStep((abs(frac(along) - 0.5) - 0.40) * 14.0) * OcStep(i.aux.x - i.aux.z * 0.42 - 0.35) * OcStep(i.aux.z * 0.64 - 0.35 - i.aux.x) * tall;
                base = lerp(base, _Paint.rgb * (0.7 + 0.35 * grain), mark * 0.9);
                base = lerp(base, _Color2.rgb * (0.5 + grain * 0.95), OcStep(0.45 - i.aux.y));            // darker band below the rim
                base = lerp(base, _Paint.rgb * (0.7 + 0.35 * grain), OcLine(i.aux.y - 0.55, 0.05));
                // arrows along the outside of a bend, pointing where the road goes
                float run = (i.uv.y + abs(t * 2 - 1) * i.aux.z * 0.55) / 7.0; half arrow = OcStep((abs(frac(run) - 0.5) - 0.32) * 7.0);
                arrow *= OcStep(i.aux.x - 0.35) * OcStep(i.aux.y - 0.75) * smoothstep(0.16, 0.30, i.aux.w) * (1 - tall);
                base = lerp(base, _Paint.rgb * (0.7 + 0.35 * grain), arrow * 0.92);
                half scuff = saturate(streak.g * 1.6 - 0.75) * _Mix.z; base = lerp(base, half3(0.05, 0.05, 0.055), scuff * 0.45);
                base *= 1 - 0.5 * seam; s.rough = lerp(_Scale.z, _Scale.w, det.b) + 0.15 * scuff; s.albedo = base;

            #elif defined(_SURF_PLATE)
                // platform tiles, four metres square, framed in the colour of the track
                float2 g = i.uv / 4.0, id = floor(g), c = (abs(frac(g) - 0.5) - 0.5) * 4.0; half chk = abs(frac((id.x + id.y) * 0.5) * 2.0);
                if (_Mix.w > 0.5)
                {
                    // _Mix.w = 1: tops of basalt columns instead, hexagons of the same size
                    const float2 q = float2(1, 1.7320508); float4 hc = floor(float4(g, g - float2(0.5, 1)) / q.xyxy) + 0.5, ho = float4(g - hc.xy * q, g - (hc.zw + 0.5) * q); bool a = dot(ho.xy, ho.xy) < dot(ho.zw, ho.zw);
                    float2 o = a ? ho.xy : ho.zw, e = abs(o); id = a ? hc.xy * 2.0 : hc.zw * 2.0 + 0.5; c = (max(dot(e, q * 0.5), e.x) - 0.5) * 4.0; chk = OcHash(id + 4.1);
                }
                half h0 = OcHash(id + 0.37), grain = OcLuma(col.rgb), seam = max(OcLine(c.x, 0.016), OcLine(c.y, 0.016)), blur = saturate(max(fwidth(i.uv.x), fwidth(i.uv.y)) * 0.375 - 0.4), inner = OcLine(max(c.x, c.y) + 0.24, 0.014);
                half3 base = _Color.rgb * (0.62 + grain * 0.75) * (1 + var * 0.5) * lerp((0.80 + 0.30 * chk) * (0.92 + 0.16 * h0), 1, blur) * (1 - 0.3 * inner);
                // rubber on the racing line, bolts in the corners of every tile
                base *= 1 - 0.35 * wear; float2 q = c + 0.22; half bolt = saturate((0.05 - length(q)) / max(fwidth(i.uv.x) + fwidth(i.uv.y), 0.004) + 0.5) * saturate(1.5 - pix * 18.0); base *= 1 - 0.55 * bolt;
                half frame = OcStep(0.62 - edge); base = lerp(base, _Color2.rgb * (0.6 + grain * 0.7), frame); base = lerp(base, _Paint.rgb, OcLine(edge - 0.74, 0.06) * 0.9);
                base *= 1 - 0.6 * seam; s.occlusion = 1 - 0.3 * seam; s.rough = lerp(_Scale.z, _Scale.w, det.b) - 0.10 * wear + ((h0 - 0.5) * 0.08 + (0.5 - chk) * 0.14) * (1 - blur); s.albedo = base;

            #else // _SURF_MAG
                // field plates: dark metal with light running along the coils
                float2 g = i.uv / float2(2.0, 3.0); float2 c = abs(frac(g) - 0.5);
                half plate = saturate((max(c.x * 2.0, c.y * 3.0) - 0.96) / max(fwidth(i.uv.x) + fwidth(i.uv.y), 0.02) * 0.5);
                half3 base = _Color.rgb * (0.8 + OcLuma(col.rgb) * 0.5) * (1 + var);
                half coil = OcLine((abs(frac(i.uv.x / 2.0) - 0.5) - 0.5) * 2.0, 0.045);
                half run = saturate(sin(i.uv.y * 0.42 - _OcWorld.x * 7.0) * 1.4 - 0.2);
                run = lerp(run, 0.36, saturate(fwidth(i.uv.y) * 0.5 - 0.3)); // an even glow where the pulses get shorter than a few pixels
                s.metallic = 0.85; s.rough = 0.3 + det.b * 0.25; base = lerp(base, _Paint.rgb * 0.5, OcLine(edge - 0.3, 0.1));
                s.albedo = base * (1 - 0.6 * plate); s.occlusion = 1 - 0.4 * plate;
                s.emission = _Color2.rgb * coil * (0.35 + 1.4 * run);
            #endif

                // Uneven road shows its shape like a map: lines of equal height and a light cap on every crest. color.r counts down
                // from 1 at road level to 0 at the full height, color.g is 1 for humps and 0 for dips, color.b the steepness, which
                // turns a difference in height into a distance on the road.
                float lift = 1 - i.color.r, near = (abs(frac(lift * 4.0 + 0.5) - 0.5) * 0.25) / max(i.color.b * 0.5, 0.004);
                half level = OcLine(near, 0.055) * step(0.12, lift) * step(lift, 0.88) * saturate(1.3 - fwidth(lift) * 9.0), cap = OcStep(lift - 0.93);
                cap *= 0.12 + 0.88 * OcStripes((i.uv.x + i.uv.y) / 1.5);
                s.albedo = lerp(s.albedo, lerp(_OcAccent.rgb * 0.8, half3(0.72, 0.73, 0.74), i.color.g), max(level, cap * 0.7) * 0.8);

                s.normal = OcToWorld(nts, n, i.tangentWS);
                s.rough = clamp(s.rough, 0.04, 1);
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
