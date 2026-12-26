Shader "Overcrest/Glow"
{
    // Light strips, pads and screens: surfaces that emit more than they reflect.
    Properties
    {
        _Color ("Colour", Vector) = (1, 1, 1, 1)
        _Color2 ("Second colour", Vector) = (0, 0, 0, 1)
        _MainTex ("Picture", 2D) = "white" {}
        _Power ("Intensity, pulse, speed, night boost", Vector) = (2, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _GLOW_STRIP _GLOW_PAD _GLOW_SCREEN
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color, _Color2, _Power;
            float4 _MainTex_ST;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float4 aux : TEXCOORD3; half4 light : TEXCOORD4; half4 fog : TEXCOORD5; half4 color : COLOR; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv; o.aux = i.aux; o.color = i.color;
                OcVertexLight(i.light, o.normalWS, o.light); o.fog = OcFog(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                half3 c; half power = _Power.x * (1 + _Power.w * _OcWorld.y);
            #if defined(_GLOW_PAD)
                // chevrons that run in driving direction; aux.xy = position inside the pad -1..1, aux.z = length in metres
                float x = i.aux.x, y = i.aux.y; half rim = max(OcStep(abs(x) - 0.93), OcStep(abs(y) - 0.95));
                float ph = frac((y * i.aux.z * 0.5 + abs(x) * -1.4) * 0.42 - _OcWorld.x * _Power.z);
                half ch = saturate((0.5 - abs(ph - 0.5) - 0.24) / max(fwidth(ph), 0.01)) * saturate(1 - fwidth(ph) * 1.4);
                half inside = 1 - rim;
                c = i.color.rgb * (0.10 + inside * ch * (0.65 + 0.35 * y) * 1.6 + rim * 1.1) * power;
                half3 body = half3(0.02, 0.022, 0.026) * (i.light.rgb + _MainLightColor.rgb * i.light.a * saturate(_MainLightPosition.y));
                c += body;
            #elif defined(_GLOW_SCREEN)
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float2 dots = frac(i.aux.xy * i.aux.zw) - 0.5; half fine = saturate(fwidth(i.aux.x * i.aux.z) * 1.6);
                half led = lerp(saturate(1.15 - dot(dots, dots) * 4.2), 0.62, fine);
                c = t.rgb * i.color.rgb * led * power + 0.012;
            #else
                half pulse = 1 + _Power.y * (saturate(sin(i.uv.x * 0.06 - _OcWorld.x * _Power.z)) - 0.3);
                half3 v = normalize(_WorldSpaceCameraPos - i.positionWS); half core = 0.7 + 0.3 * saturate(dot(v, normalize(i.normalWS)));
                c = _Color.rgb * i.color.rgb * power * pulse * core;
            #endif
                return half4(OcApplyFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
