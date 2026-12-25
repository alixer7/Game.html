Shader "Overcrest/Sky"
{
    // Panorama with the sun drawn on top, so it stays sharp and bright enough to bloom.
    Properties
    {
        _MainTex ("Panorama", 2D) = "black" {}
        _Exposure ("Scale, rotation, lowest v, highest v", Vector) = (1, 0, 0, 1)
        _SunDisc ("Sun colour, size", Vector) = (1, 1, 1, 0.01)
        _Ground ("Below the horizon", Vector) = (0.3, 0.35, 0.4, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+450" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Exposure, _SunDisc, _Ground;
            float4 _MainTex_ST;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o; o.dir = i.positionOS;
                // drawn after everything solid, pinned to the far plane
                o.positionCS = TransformWorldToHClip(_WorldSpaceCameraPos + i.positionOS * (_ProjectionParams.z * 0.5));
            #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 0.0000005;
            #else
                o.positionCS.z = o.positionCS.w * 0.9999995;
            #endif
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float u = atan2(d.x, d.z) * (0.5 / PI) + _Exposure.y, w = asin(clamp(d.y, -1, 1)) / PI + 0.5;
                float vv = saturate((w - _Exposure.z) / (_Exposure.w - _Exposure.z));
                half3 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(u, vv), 0).rgb; c = c * c * _Exposure.x; // stored as square root
                float g = saturate(dot(d, _MainLightPosition.xyz)); // the edge of the sun needs more than 16 bits
                c += _SunDisc.rgb * (saturate((g - (1 - _SunDisc.w)) / (_SunDisc.w * 0.25)) * 30.0 + pow(g, 900.0) * 1.2 + pow(g, 60.0) * 0.10);
                half4 f = OcFog(_WorldSpaceCameraPos + d * 9000.0);
                c = lerp(c, _Ground.rgb, saturate(-d.y * 14.0) * _Ground.a);
                half haze = saturate(1 - abs(d.y) * 7.0); haze *= haze;
                c = lerp(c, f.rgb / max(1 - f.a, 1e-3), haze * _OcFog.w * 0.85);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
