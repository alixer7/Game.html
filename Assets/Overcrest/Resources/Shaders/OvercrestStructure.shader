Shader "Overcrest/Structure"
{
    // Barriers, slabs, girders, pylons and buildings. Texture coordinates are metres, patterns are drawn in the shader so
    // they stay crisp at any distance and need no texture memory.
    Properties
    {
        _Color ("Base colour", Color) = (0.6, 0.6, 0.6, 1)
        _Color2 ("Second colour", Color) = (0.1, 0.1, 0.1, 1)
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
            #pragma multi_compile_local _PAT_PLAIN _PAT_PANEL _PAT_CURB _PAT_HAZARD _PAT_FACADE _PAT_PRINT

            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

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
                // curtain wall: glass bays with mullions, a few lit at night
                float2 g = i.uv / float2(1.6, 3.4); float2 c = frac(g); float2 id = floor(g);
                half mull = max(OcLine((c.x - 0.5) * 1.6 - sign(c.x - 0.5) * 0.8, 0.05), OcLine((c.y - 0.5) * 3.4 - sign(c.y - 0.5) * 1.7, 0.32));
                half h0 = OcHash(id + i.color.rg * 91.0), lit = step(0.62, h0) * _OcWorld.y;
                half3 glass = _Color2.rgb * (0.7 + 0.6 * h0);
                base = lerp(glass, _Color.rgb * i.color.rgb, mull); s.metallic = 0; s.specular = lerp(2.2, 1, mull);
                s.rough = lerp(0.06 + 0.05 * h0, 0.6, mull); nts = lerp(half3((h0 - 0.5) * 0.03, (OcHash(id + 3.3) - 0.5) * 0.03, 1), nts, mull);
                s.emission = lit * (1 - mull) * lerp(half3(1.0, 0.62, 0.32), half3(0.65, 0.82, 1.0), step(0.86, h0)) * (0.5 + h0) * 0.9; dirt *= mull;
            #elif defined(_PAT_PRINT)
                // printed sheets and crowds: uv addresses the sign atlas, aux.xy carries metres for the detail
                base *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb; nts = half3(0, 0, 1); s.rough = 0.62; dirt = 0;
            #endif
                base = lerp(base, base * half3(0.5, 0.46, 0.42), dirt); s.rough = saturate(s.rough + dirt * 0.25);
                s.albedo = base;
                s.normal = OcToWorld(normalize(nts), n, i.tangentWS);
                half4 light = half4(i.light.rgb, OcSun(i.positionWS, i.light.a));
                return half4(OcApplyFog(OcShade(s, v, light), i.fog), 1);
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
