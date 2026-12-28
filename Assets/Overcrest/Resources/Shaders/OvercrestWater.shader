Shader "Overcrest/Water"
{
    // Sea and harbour basin. aux.x is the depth below each vertex: it sets colour, clearness and where the surf runs.
    Properties
    {
        _Shallow ("Shallow colour, 1 = sea with surf, 0 = basin", Vector) = (0.05, 0.42, 0.42, 1)
        _Deep ("Deep colour", Vector) = (0.01, 0.07, 0.14, 1)
        _Waves ("Tiling (1/m), speed, strength, clearness (1/m)", Vector) = (0.02, 0.02, 0.5, 0.55)
        _Foam ("Foam colour, amount", Vector) = (0.85, 0.9, 0.92, 1)
        _Shore ("What stands around: its height as a sine, how much it darkens the mirror", Vector) = (0.001, 0, 0, 0)
        _WaveMap ("Wave normal, height", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-200" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "OvercrestCore.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Shallow, _Deep, _Waves, _Foam, _Shore;
            float4 _WaveMap_ST;
            CBUFFER_END
            TEXTURE2D(_WaveMap); SAMPLER(sampler_WaveMap);

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 aux : TEXCOORD1; float4 light : TEXCOORD2; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float depth : TEXCOORD1; half4 light : TEXCOORD2; half4 fog : TEXCOORD3; half4 color : COLOR; };

            Varyings Vert(Attributes i)
            {
                Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.depth = i.aux.x; o.color = i.color; OcVertexLight(i.light, float3(0, 1, 0), o.light); o.fog = OcFog(o.positionWS); return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                OcTame(i.light, i.fog, i.color);
                float3 p = i.positionWS, e = _WorldSpaceCameraPos - p; float dist = length(e); half3 v = e / dist; float t = _OcWorld.x * _Waves.y;
                half3 w0 = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, p.xz * _Waves.x + float2(t, t * 0.35)).xyz;
                half3 w1 = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, p.zx * _Waves.x * 2.7 + float2(-t * 1.3, t * 0.9)).xyz;
                half3 w2 = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, p.xz * _Waves.x * 0.19 + float2(t * 0.2, -t * 0.16)).xyz;
                half2 slope = ((w0.xy - 0.5) * 1.2 + (w1.yx - 0.5) * 0.8 + (w2.xy - 0.5) * 1.1) * 2 * _Waves.z;
                half calm = 1 / (1 + dist * 0.0035); half3 n = normalize(half3(slope.x * calm, 1, slope.y * calm));
                half nv = saturate(dot(n, v)); half f = 0.02 + 0.98 * pow(1 - nv, 5) * (0.55 + 0.45 * calm);
                half3 r = reflect(-v, n); r.y = abs(r.y); half3 sky = OcSkyLod(r, 1.2 + 1.6 * (1 - calm)) * _OcSkyParams.y;
                // Near the horizon a basin mirrors its banks and the houses behind them, not the sky.
                sky *= 1 - _Shore.y * saturate(1.5 - r.y / _Shore.x);
                half sun = i.light.a; half3 l = _MainLightPosition.xyz;
                half3 glint = OcSpecular(n, l, v, 0.11 + 0.10 * (1 - calm)) * 0.02 * _MainLightColor.rgb * sun * saturate(l.y * 6);
                half depth = max(i.depth + (w2.z - 0.5) * 0.5, 0);
                half k = 1 - exp(-depth * 0.21);
                // sunlight that comes back out of the crests
                half crest = saturate(w0.z * 0.7 + w2.z * 0.6 - 0.55);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, k) * (i.light.rgb + _MainLightColor.rgb * sun * saturate(l.y) * 0.55) * (1 + crest * 0.35 * calm);
                half a = 1 - exp(-depth * _Waves.w);
                // On the floor of a basin the sun draws a net.
                half net = 1 - saturate(abs(w0.z - w1.z) * 9); body += _Shallow.rgb * _MainLightColor.rgb * (net * net * sun * calm * calm * (1 - _Shallow.a) * 0.55);
                // surf: two lines of foam that walk up the beach
                half band = saturate(1 - depth * 0.75); half run = frac(depth * 0.55 + _OcWorld.x * 0.11 + w2.z * 0.35);
                half lace = SAMPLE_TEXTURE2D(_OcNoise, sampler_OcNoise, p.xz * 0.11 + slope * 0.05).g;
                half foam = saturate((saturate(1 - abs(run - 0.5) * 5.0) * 0.75 + band * band * 1.1 + lace - 1.0) * 2.6) * saturate(1.5 - depth * 0.42) * _Foam.a;
                // Far away the surf is narrower than a pixel: there it fades to its average instead of breaking into dots.
                foam *= saturate(0.6 / max(fwidth(i.depth), 0.01));
                foam += saturate(crest * 2.0 + lace * 1.2 - 1.85) * 0.55 * saturate(depth * 0.2) * calm * calm * _Foam.a;
                foam = lerp(saturate(1 - depth * 0.8) * (0.25 + lace * 0.45) * _Foam.a, foam, _Shallow.a);
                half3 fc = _Foam.rgb * (i.light.rgb + _MainLightColor.rgb * sun * saturate(l.y + 0.1));
                half3 c = body * a * (1 - f) + sky * f * saturate(a * 1.6 + 0.2) + glint;
                a = saturate(max(a, f)); c = lerp(c, fc, saturate(foam)); a = saturate(a + foam);
                return half4(c * i.fog.a + i.fog.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
