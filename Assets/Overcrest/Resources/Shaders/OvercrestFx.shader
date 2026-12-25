// Particles, tyre marks, flames, light on the road. Premultiplied: alpha 0 adds light, alpha 1 covers.
Shader "Overcrest/Fx"
{
    Properties { [NoScaleOffset] _MainTex ("Sprites", 2D) = "white" {} _Params ("Near fade, depth bias", Vector) = (1, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite Off Offset -1, -1
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "OvercrestCore.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Params; float4 _MainTex_ST;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float4 tint : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 c : TEXCOORD1; half3 fog : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o; o.positionCS = TransformWorldToHClip(i.positionOS); o.uv = i.uv; half4 f = OcFog(i.positionOS); half near = lerp(1, saturate((length(i.positionOS - _WorldSpaceCameraPos) - 0.5) * 0.7), _Params.x);
                o.c = half4(i.tint.rgb * f.a, i.tint.a) * near; o.fog = f.rgb * i.tint.a * near; return o;
            }

            half4 frag(Varyings i) : SV_Target { half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv); return half4((i.c.rgb * t.rgb + i.fog) * t.a, i.c.a * t.a); }
            ENDHLSL
        }
    }
}
