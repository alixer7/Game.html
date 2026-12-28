Shader "Overcrest/Foliage"
{
    // Leaves, needles, fronds and grass on cut-out cards. The mesh supplies normals that point away from the crown, so a
    // handful of flat cards shades like a volume. aux: x sway, y phase, z how open to the sky the leaf is.
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Color ("Tint", Vector) = (1, 1, 1, 1)
        _Look ("Cutoff, translucency, sway (m), snow", Vector) = (0.42, 0.8, 0.12, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        HLSLINCLUDE
        #include "OvercrestCore.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Color, _Look, _MainTex_ST;
        CBUFFER_END
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

        float3 OcSway(float3 p, float4 aux)
        {
            float t = _OcWorld.x, a = aux.y * 6.283 + p.x * 0.06 + p.z * 0.045;
            float gust = 0.6 + 0.4 * sin(t * 0.37 + p.x * 0.011 + p.z * 0.017);
            return p + aux.x * _Look.z * gust * float3(sin(t * 1.35 + a) + 0.35 * sin(t * 4.1 + a * 2.3), 0.25 * sin(t * 2.2 + a), 0.6 * cos(t * 1.12 + a * 1.3));
        }

        // Distant mip maps average leaves with gaps; lifting alpha by the mip level keeps crowns from thinning out.
        half OcCut(float2 uv, half a)
        {
            float2 dx = ddx(uv) * float2(2048, 1024), dy = ddy(uv) * float2(2048, 1024);
            float lod = max(0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
            return a * (1 + min(lod, 5) * 0.28);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; half open : TEXCOORD3; half4 light : TEXCOORD4; half4 fog : TEXCOORD5; half4 color : COLOR; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = OcSway(TransformObjectToWorld(i.positionOS), i.aux);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv; o.color = i.color; o.open = i.aux.z;
                OcVertexLight(i.light, o.normalWS, o.light);
                o.fog = OcFog(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half a = OcCut(i.uv, t.a); a = (a - _Look.x) / max(fwidth(a), 0.001) + 0.5;
                clip(a - 0.2);
                half3 n = normalize(i.normalWS), v = normalize(_WorldSpaceCameraPos - i.positionWS), l = _MainLightPosition.xyz;
                half3 base = t.rgb * _Color.rgb * i.color.rgb;
                half snow = saturate((n.y - 0.15) * 1.6 + (t.g - 0.35) * 0.8) * _Look.w * i.color.a; base = lerp(base, half3(0.72, 0.76, 0.82), snow);
                half sun = OcSun(i.positionWS, i.light.a), nl = dot(n, l);
                half wrap = saturate(nl * 0.62 + 0.38); wrap *= wrap;
                half back = pow(saturate(dot(-v, l)), 3) * saturate(0.5 - nl * 0.6) * _Look.y * (1 - snow);
                half3 lit = base * _MainLightColor.rgb * sun * (wrap * lerp(0.55, 1, i.open) + back * half3(1.15, 1.2, 0.55));
                half3 amb = base * (i.light.rgb * lerp(0.35, 1, i.open) + OcGlow(i.positionWS, n.y));
                return half4(OcApplyFog(lit + amb, i.fog), saturate(a));
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #ifndef OC_OFFLINE
            float3 _LightDirection;
            #endif
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o; float3 p = OcSway(TransformObjectToWorld(i.positionOS), i.aux);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, _LightDirection, _LightDirection)); o.uv = i.uv;
            #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
            #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
            #endif
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { clip(OcCut(i.uv, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a) - _Look.x); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes i) { Varyings o; o.positionCS = TransformWorldToHClip(OcSway(TransformObjectToWorld(i.positionOS), i.aux)); o.uv = i.uv; return o; }
            half4 Frag(Varyings i) : SV_Target { clip(OcCut(i.uv, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a) - _Look.x); return 0; }
            ENDHLSL
        }
    }
}
