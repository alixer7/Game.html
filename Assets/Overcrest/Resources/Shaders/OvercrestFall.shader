Shader "Overcrest/Fall"
{
    // Falling water. uv = metres across and down, aux = share of the way down, share across, 1 = foam lying on a pool.
    Properties
    {
        _Body ("Colour of the clear water at the lip, opacity", Vector) = (0.16, 0.42, 0.44, 0.62)
        _Foam ("Foam colour, amount", Vector) = (0.88, 0.94, 0.97, 1)
        _Look ("Tiling across (1/m), along (1/m), speed (m/s), ragged edge", Vector) = (0.075, 0.0125, 13, 0.12)
        _WaveMap ("Wave normal, height", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-150" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Body, _Foam, _Look;
            float4 _WaveMap_ST;
            CBUFFER_END
            TEXTURE2D(_WaveMap); SAMPLER(sampler_WaveMap);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 uv : TEXCOORD1; half4 light : TEXCOORD2; half4 fog : TEXCOORD3; half4 aux : TEXCOORD4; half3 normal : TEXCOORD5; };

            Varyings Vert(Attributes i)
            {
                Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS); float t = _OcWorld.x * _Look.z;
                // falling water runs faster the deeper it has fallen; on a pool it slows down
                o.uv = float4(i.uv.x * _Look.x, (i.uv.y - t) * _Look.y, i.uv.x * _Look.x * 2.3 + 0.37, (i.uv.y * 0.8 - t * 1.31) * _Look.y * 1.7);
                o.aux = i.aux; o.normal = TransformObjectToWorldNormal(i.normalOS); OcVertexLight(i.light, o.normal, o.light); o.fog = OcFog(o.positionWS); return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 none = 1; OcTame(i.light, i.fog, none);
                half down = i.aux.x, side = min(i.aux.y, 1 - i.aux.y), pool = i.aux.z;
                // ropes of water, thinner ones that run faster over them, and the torn edge between
                half rope = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv.xy).r, thread = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv.zw).b, lace = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, i.uv.zw * float2(2.7, 1.6)).g;
                half2 slope = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, i.uv.zw * 1.7).xy - 0.5;
                half foam = smoothstep(0.40, 1.05, rope * 0.42 + thread * 0.38 + lace * 0.22 + down * 0.38 - 0.06);
                foam = max(foam, saturate(1 - abs(down - 0.015) * 26) * (0.35 + 0.5 * lace));
                half3 e = _WorldSpaceCameraPos - i.positionWS; half3 v = normalize(e); half3 n = i.normal; n *= dot(n, v) < 0 ? -1 : 1; n = normalize(n + half3(rope - thread, slope.y * 0.6, lace - rope) * 0.55 + half3(slope.x, 0, slope.y));
                half sun = i.light.a, lit = saturate(dot(n, _MainLightPosition.xyz) * 0.55 + 0.45);
                half3 day = i.light.rgb + _MainLightColor.rgb * (sun * lit * lit * 0.62);
                half f = 0.03 + 0.55 * pow(1 - saturate(dot(n, v)), 4); half3 sky = OcSkyLod(reflect(-v, n), 2.5) * _OcSkyParams.y;
                half3 glint = OcSpecular(n, _MainLightPosition.xyz, v, 0.22) * 0.02 * _MainLightColor.rgb * sun;
                half3 c = lerp(_Body.rgb * day * (0.55 + 0.9 * rope) + sky * f + glint, _Foam.rgb * day * (0.62 + 0.38 * thread), foam * _Foam.a);
                // ragged at the sides, torn towards the bottom, and thinning out where it lies on a pool
                half edge = saturate((side - lace * _Look.w * 0.5) * 16), torn = saturate(1.35 - down * 0.75 + (rope + lace) * 0.45 - 0.35);
                half k = lerp(saturate(_Body.a + foam * 0.5 + f) * torn, saturate((rope * 0.6 + lace * 0.7 - 0.25 - down) * 1.8), pool);
                k = saturate(k) * edge; return half4((c * i.fog.a + i.fog.rgb) * k, k);
            }
            ENDHLSL
        }
    }
}
