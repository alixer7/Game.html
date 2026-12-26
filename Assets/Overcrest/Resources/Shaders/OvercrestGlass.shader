Shader "Overcrest/Glass"
{
    Properties
    {
        _Color ("Tint", Vector) = (0.2, 0.4, 0.45, 0.2)
        _Look ("Reflection, edge, unused, unused", Vector) = (1, 0.3, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color, _Look;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; half4 light : TEXCOORD3; half4 fog : TEXCOORD4; half4 color : COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv; o.color = i.color; OcVertexLight(i.light, o.normalWS, o.light); o.fog = OcFog(o.positionWS); return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                half3 n = normalize(i.normalWS), v = normalize(_WorldSpaceCameraPos - i.positionWS); half nv = saturate(dot(n, v));
                half f = 0.04 + 0.96 * pow(1 - nv, 5);
                half3 r = OcSkyLod(reflect(-v, n), 0.6) * _OcSkyParams.y;
                half3 spec = OcSpecular(n, _MainLightPosition.xyz, v, 0.09) * 0.04 * _MainLightColor.rgb * i.light.a * saturate(dot(n, _MainLightPosition.xyz));
                half a = _Color.a * i.color.a; half seam = OcLine((abs(frac(i.uv.x / 4.0) - 0.5) - 0.5) * 4.0, 0.02);
                half3 c = _Color.rgb * i.color.rgb * i.light.rgb * a + r * f * _Look.x + spec + seam * _Look.y * i.light.rgb;
                a = saturate(a + f * 0.8 + seam * 0.4);
                return half4(c * i.fog.a + i.fog.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
