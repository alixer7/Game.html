Shader "Overcrest/Cloud"
{
    // The top of a sea of clouds. Light wraps around the billows and shines through their edges.
    Properties
    {
        _Color ("Lit colour", Vector) = (0.9, 0.9, 0.9, 1)
        _Shade ("Shaded tint", Vector) = (0.7, 0.78, 0.9, 1)
        _Look ("Wrap, translucency, drift (m/s), detail", Vector) = (0.55, 1.2, 2, 0.6)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color, _Shade, _Look;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 light : TEXCOORD2; half4 fog : TEXCOORD3; half4 color : COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS);
                o.positionWS.y += sin(_OcWorld.x * 0.21 + o.positionWS.x * 0.013) * cos(_OcWorld.x * 0.17 + o.positionWS.z * 0.011) * 2.2;
                o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.color = i.color; OcVertexLight(i.light, o.normalWS, o.light); o.fog = OcFog(o.positionWS); return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                float3 p = i.positionWS, e = _WorldSpaceCameraPos - p; float dist = length(e); half3 v = e / dist; float d = _OcWorld.x * _Look.z;
                half4 a = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, (p.xz + float2(d, d * 0.4)) * 0.0061), b = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, (p.zx + float2(-d, d * 0.7)) * 0.023);
                half3 n = normalize(i.normalWS + half3(a.r - 0.5 + (b.g - 0.5) * 0.6, 0, a.g - 0.5 + (b.r - 0.5) * 0.6) * _Look.w);
                half3 l = _MainLightPosition.xyz; half sun = i.light.a;
                half wrap = saturate((dot(n, l) + _Look.x) / (1 + _Look.x)); wrap *= wrap;
                half through = pow(saturate(dot(-v, l) * 0.5 + 0.5), 5) * _Look.y * (0.35 + 0.65 * saturate(1 - n.y + a.b * 0.5));
                half hollow = i.color.r; // valleys between the billows
                half3 c = _Color.rgb * (_MainLightColor.rgb * (wrap * lerp(0.35, 1, sun) + through) * lerp(1, 0.55, hollow) + lerp(i.light.rgb, i.light.rgb * _Shade.rgb, hollow) * 1.05);
                return half4(OcApplyFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
