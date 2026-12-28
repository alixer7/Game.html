Shader "Overcrest/Terrain"
{
    // Land and loose rock. Vertex colour chooses the ground: r and g fade in the second and third layer, b forces rock, a makes
    // the ground look like the verge of the road. Steep faces turn to rock by themselves. uv = world xz in metres, aux.x =
    // height above the water.
    Properties
    {
        _LayerA ("Ground", 2D) = "white" {}
        _LayerB ("Second ground", 2D) = "white" {}
        _LayerC ("Third ground", 2D) = "white" {}
        _Rock ("Rock", 2D) = "white" {}
        _NormalA ("Ground normal, roughness", 2D) = "bump" {}
        _NormalR ("Rock normal, roughness", 2D) = "bump" {}
        _TintA ("Ground tint", Vector) = (1, 1, 1, 1)
        _TintB ("Second tint", Vector) = (1, 1, 1, 1)
        _TintC ("Third tint", Vector) = (1, 1, 1, 1)
        _TintR ("Rock tint", Vector) = (1, 1, 1, 1)
        _Tile ("Tiling (1/m): A, B, C, rock", Vector) = (0.12, 0.12, 0.12, 0.06)
        _Slope ("Rock from slope, to slope, normal strength, strata", Vector) = (0.25, 0.42, 1, 0)
        _Strata ("Strata colour, height scale", Vector) = (0.6, 0.4, 0.3, 0.06)
        _Verge ("Verge colour, which layer has its texture", Vector) = (0.6, 0.6, 0.5, 0)
        _Verge2 ("Verge second colour", Vector) = (0.2, 0.2, 0.1, 1)
        _VergeMix ("Verge texture colour share, variation", Vector) = (1, 0.3, 0, 0)
        _Snow ("Snow line: height, softness, how much higher it lies outside, distance where outside begins. In a city: metres from street to street, width of a street", Vector) = (70, 12, 0, 600)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
        HLSLINCLUDE
        #include "OvercrestCore.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _TintA, _TintB, _TintC, _TintR, _Tile, _Slope, _Strata, _Verge, _Verge2, _VergeMix, _Snow;
        float4 _LayerA_ST, _LayerB_ST, _LayerC_ST, _Rock_ST, _NormalA_ST, _NormalR_ST;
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
            #pragma multi_compile_local _LAND_PLAIN _LAND_SNOW _LAND_ALPINE _LAND_TOWN

            TEXTURE2D(_LayerA); SAMPLER(sampler_LayerA);
            TEXTURE2D(_LayerB); SAMPLER(sampler_LayerB);
            TEXTURE2D(_LayerC); SAMPLER(sampler_LayerC);
            TEXTURE2D(_Rock); SAMPLER(sampler_Rock);
            TEXTURE2D(_NormalA); SAMPLER(sampler_NormalA);
            TEXTURE2D(_NormalR); SAMPLER(sampler_NormalR);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float wet : TEXCOORD2; half4 light : TEXCOORD3; half4 fog : TEXCOORD4; half4 color : COLOR; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.wet = i.aux.x; o.color = i.color;
                OcVertexLight(i.light, o.normalWS, o.light); o.fog = OcFog(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                half3 n = normalize(i.normalWS); float3 p = i.positionWS; float3 toEye = _WorldSpaceCameraPos - p; float dist = length(toEye); half3 v = toEye / dist;
                half4 macro = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, p.xz * 0.0043), mid = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, p.xz * 0.031);
                half far = saturate(dist * 0.006 - 0.25), slope = 1 - n.y; half2 side = abs(n.xz) + 1e-3; side = side * side; side /= side.x + side.y;
                // The noise that frays all borders comes from above, on steep faces from the side: it would run down them in stripes. Larger shapes take over with distance.
                float2 wall = side.x > side.y ? p.zy : p.xy; half steep = saturate(slope * 5.0 - 0.6);
                half4 fray = lerp(mid, SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, wall * 0.023 + 0.5), steep);
                macro = lerp(macro, SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, wall * 0.0053 + 0.27), steep);
                fray = 0.5 + (fray - 0.5) * (1 - 0.7 * far) + (macro - 0.5) * (0.8 * far);

                // Steep faces take their ground from the side as well. The change lies where both projections stretch it equally.
                float2 g = slope + (fray.a - 0.5) * 0.08 > 0.29 ? wall : p.xz;
                half3 a = SAMPLE_TEXTURE2D(_LayerA, sampler_LayerA, g * _Tile.x).rgb, raw = a;
                half3 aw = SAMPLE_TEXTURE2D(_LayerA, sampler_LayerA, (g.yx * 0.83 + g * float2(0.55, -0.55)) * _Tile.x * 0.19).rgb;
                a = lerp(a, aw, 0.3 + 0.35 * far) * _TintA.rgb; a = lerp(a, OcLuma(a) * _TintA.rgb * half3(1.04, 1.03, 0.9), 0.3 * far);
                half3 b = SAMPLE_TEXTURE2D(_LayerB, sampler_LayerB, (g * 0.9 + g.yx * float2(0.44, -0.44)) * _Tile.y).rgb; raw = lerp(raw, b, _Verge.w); b = lerp(b, aw * 0.5 + b * 0.5, far * 0.7) * _TintB.rgb;
                half3 c = SAMPLE_TEXTURE2D_BIAS(_LayerC, sampler_LayerC, g * _Tile.z, far * 5).rgb * _TintC.rgb; c *= lerp(1, 0.55 + OcLuma(aw) * 1.6, far); // far away only its colour is left: the tile would show
                // Height of each texture pushes the border around, so grounds interlock instead of cross fading.
                half wb = saturate((i.color.r * 1.5 + (fray.g - 0.5) * 0.9 + (OcLuma(b) - OcLuma(a)) * 1.2 - 0.38) * 2.6 + 0.1) * step(0.02, i.color.r);
                half wc = saturate((i.color.g * 1.5 + (fray.r - 0.5) * 0.7 + (OcLuma(c) - OcLuma(a)) * 0.8 - 0.38) * 2.6 + 0.1) * step(0.02, i.color.g);
            #if defined(_LAND_TOWN)
                // Streets on a grid with pavements between them: sharp edges, a kerb stone, slabs, dashes along the middle, stripes where people cross. r says where the grid is.
                float2 axis = _Snow.x * 0.5 - abs(frac(p.xz / _Snow.x) - 0.5) * _Snow.x; bool north = axis.x < axis.y; float lat = north ? axis.x : axis.y, other = north ? axis.y : axis.x, run = north ? p.z : p.x, hw = _Snow.y * 0.5;
                half grid = step(0.5, i.color.r), walk = OcStep(lat - hw), stone = walk * OcStep(hw + 0.42 - lat); float2 slab = abs(frac(p.xz * 0.4167) - 0.5) * 2.4;
                b *= (1 - 0.35 * (1 - far) * OcLine(1.2 - max(slab.x, slab.y), 0.03)) * (0.86 + 0.28 * OcHash(floor(p.xz * 0.4167)) * (1 - far)); b = lerp(b, _TintB.rgb * 0.34, stone * 0.7);
                half worn = 0.55 + 0.45 * saturate(fray.g * 1.6 - 0.2), white = OcLine(lat, 0.09) * step(0.5, frac(run * 0.1)) * OcStep(other - hw - 6);
                white = max(white, OcStep(other - hw - 1) * OcStep(hw + 4.6 - other) * OcStep(hw - 0.7 - lat) * OcStep(abs(frac(lat * 0.77) - 0.5) - 0.25)); a = lerp(a, _TintB.rgb * 0.42, white * worn * 0.75);
                wb = grid * walk; c = OcLuma(c) * _TintC.rgb;
            #endif
                half3 ground = lerp(lerp(a, b, wb), c, wc);
                // The road shader draws the verge itself. Beside it the land wears the same colours and turns wild over a few metres.
                half3 verge = lerp(_Verge.rgb * (0.5 + OcLuma(raw) * 1.2), raw * _Verge.rgb * 2.0, _VergeMix.x); verge = lerp(verge, verge * (raw * 1.6 + 0.35), 0.45);
                verge = lerp(verge, _Verge2.rgb * (0.5 + OcLuma(raw)), saturate(macro.g * 1.1 - 0.15) * _VergeMix.y * 0.8) * (1.12 + (macro.r - 0.5) * _VergeMix.y);
                ground = lerp(ground, verge, smoothstep(0.25, 0.75, i.color.a + (fray.r - 0.5) * 0.5));
                half4 na = SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, g * _Tile.x);
                half2 gn = (na.xy * 2 - 1) * _Slope.z;

                // Rock is projected from the two sides that matter for a steep face.
                // From 288 metres on neither the small pattern nor its bumps are left: the same samples then draw the gullies and spurs of a whole mountain.
                float2 ux = p.zy * _Tile.w * (dist > 288 ? 0.0617 : 1), uz = p.xy * _Tile.w * (dist > 288 ? 0.0617 : 1); half off = saturate(dist * 0.0022 - 0.6336);
                half3 r = SAMPLE_TEXTURE2D(_Rock, sampler_Rock, ux).rgb * side.x + SAMPLE_TEXTURE2D(_Rock, sampler_Rock, uz).rgb * side.y;
                half3 r2 = SAMPLE_TEXTURE2D(_Rock, sampler_Rock, wall * _Tile.w * 0.23 + 0.37).rgb;
                r = lerp(lerp(r, r * (r2 * 1.5 + 0.3), 0.6), lerp(r2, r * (0.72 + 0.56 * macro.g), off), saturate(far * 1.6)) * _TintR.rgb;
                half band = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, float2(p.y * _Strata.w + macro.r * 0.12, 0.37 + macro.g * 0.04)).r;
                r = lerp(r, r * lerp(_Strata.rgb, half3(1.12, 1.1, 1.06), smoothstep(0.32, 0.66, band)), _Slope.w);
            #if defined(_LAND_TOWN)
                // Slopes are cast concrete: panels with joints, none quite like the next, and streaks where rain runs down.
                float2 cast = float2(wall.x / 6, p.y / 1.7), edge = (0.5 - abs(frac(cast) - 0.5)) * float2(6, 1.7); half streak = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, float2(wall.x * 0.11, p.y * 0.006)).g;
                r = OcLuma(r) * _TintR.rgb; r *= (0.84 + 0.32 * OcHash(floor(cast))) * (1 - 0.5 * OcLine(min(edge.x, edge.y), 0.05) * (1 - far)) * (0.62 + 0.62 * streak);
            #endif
                half4 nx = SAMPLE_TEXTURE2D(_NormalR, sampler_NormalR, ux), nz = SAMPLE_TEXTURE2D(_NormalR, sampler_NormalR, uz);

                half wr = saturate((max(slope, i.color.b * 0.9) + (fray.b - 0.5) * 0.16 + (OcLuma(r) - 0.3) * 0.12 - _Slope.x) / ((_Slope.y - _Slope.x) * (1 + 0.5 * far)));
                half top = saturate((n.y - 0.62) * 4.0 + (mid.r - 0.5)); wr *= 1 - top * (1 - i.color.b * 0.35) * step(0.5, i.color.b); // boulders wear the ground on top
            #if defined(_LAND_SNOW)
                wr *= 1 - wc * 0.9; // ice stays ice on a steep face
            #endif

                OcSurface s; s.metallic = 0; s.emission = 0; s.specular = 1;
                s.albedo = lerp(ground, r, wr) * (0.82 + 0.36 * macro.b);
                half fade = saturate(1.15 - dist * 0.004);
                half3 nn = n + half3(gn.x, 0, gn.y) * (1 - wr) * fade;
                half2 a1 = (nx.xy * 2 - 1) * wr * side.x * (fade + off * 0.9) * 1.15, a2 = (nz.xy * 2 - 1) * wr * side.y * (fade + off * 0.9) * 1.15;
                nn += half3(a2.x, a1.y + a2.y, a1.x);
                s.normal = normalize(nn);
                s.rough = lerp(lerp(0.78, 1.0, na.b), 0.72 + 0.25 * nx.b, wr);
                s.occlusion = lerp(1, saturate(OcLuma(r) / max(OcLuma(_TintR.rgb), 0.05) * 1.2 + 0.35), wr * 0.6);
            #if defined(_LAND_SNOW)
                // Snow fills every ledge that is flat enough and scatters light through its skin.
                half cover = saturate((s.normal.y - 0.70 + (fray.g - 0.5) * 0.35 + (macro.r - 0.5) * 0.2) * 5.0) * wr; s.albedo = lerp(s.albedo, half3(0.72, 0.76, 0.82), cover); s.rough = lerp(s.rough, 0.65, cover * 0.6);
                half white = saturate(1 - wr + cover); s.emission = white * half3(0.02, 0.035, 0.055) * _MainLightColor.rgb * i.light.a * 0.5;
                float2 cell = floor(p.xz * 22.0); half h0 = OcHash(cell); s.emission += step(0.985, h0) * white * _MainLightColor.rgb * i.light.a * saturate(1 - dist * 0.03) * pow(saturate(dot(reflect(-v, normalize(n + (OcHash(cell + 3.1) - 0.5) * 0.9)), _MainLightPosition.xyz)), 12) * 2.5;
            #endif
            #if defined(_LAND_ALPINE)
                // Above the snow line everything flat enough is white; the line itself wanders with the shape of the ground.
                float over = (p.y - _Snow.x - _Snow.z * smoothstep(_Snow.w, _Snow.w * 1.5, length(p.xz))) / _Snow.y + (macro.r - 0.5) * 1.6 + (fray.g - 0.5) * 1.1;
                half lies = saturate(over * 1.5 + 0.5) * saturate((s.normal.y - 0.66 + (fray.g - 0.5) * 0.30 + (macro.r - 0.5) * 0.2) * 5.0); s.albedo = lerp(s.albedo, half3(0.74, 0.78, 0.84), lies); s.rough = lerp(s.rough, 0.7, lies * 0.7); s.occlusion = lerp(s.occlusion, 1, lies);
                s.emission = lies * half3(0.02, 0.035, 0.055) * _MainLightColor.rgb * i.light.a * 0.5;
            #endif
                half damp = saturate(1.1 - i.wet * 0.8 + (mid.r - 0.5) * 0.8) * step(i.wet, 40); s.albedo *= 1 - 0.45 * damp; s.rough = lerp(s.rough, 0.35, damp * 0.7);
                half4 light = half4(i.light.rgb, OcSun(p, i.light.a));
                return half4(OcApplyFog(OcShade(s, v, light) + OcLamps(s, p), i.fog), 1);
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
