// A rival from an earlier run: a hologram that is clear at its outline and never hides the road.
Shader "Overcrest/CarGhost"
{
    Properties { _Paint ("Paint", Vector) = (1, 1, 1, 1) _Paint3 ("Accent", Vector) = (1, 0.4, 0.1, 1) _Ghost ("Strength", Vector) = (1, 1, 1, 1) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "OvercrestCore.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Paint; float4 _Paint3; float4 _Ghost;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float h : TEXCOORD2; };

            Varyings vert(Attributes i) { Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.h = i.positionOS.y; return o; }

            half4 frag(Varyings i) : SV_Target
            {
                half3 v = normalize(_WorldSpaceCameraPos - i.positionWS); half rim = pow(max(1 - abs(dot(normalize(i.normalWS), v)), 0.001), 2.2); half scan = 0.75 + 0.25 * OcStripes(i.h * 14.0);
                half base = OcLuma(_OcAmbSky.rgb) * 1.3 + 0.10; half3 c = lerp(_Paint.rgb * 0.5 + 0.2, _Paint3.rgb + 0.15, rim) * (0.35 + 1.5 * rim) * base * scan; half a = saturate(0.16 + 0.62 * rim) * _Ghost.x;
                half4 fog = OcFog(i.positionWS); return half4((c * fog.a + fog.rgb) * a, a);
            }
            ENDHLSL
        }
    }
}
