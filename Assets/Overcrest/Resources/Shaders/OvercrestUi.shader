// All interface shapes, text and icons in one draw call. Edges are computed from distances, so they are sharp at any size.
Shader "Overcrest/Ui"
{
    Properties
    {
        [HideInInspector] [NoScaleOffset] _MainTex ("Font", 2D) = "white" {}
        [HideInInspector] _Params ("Atlas size, unused, colours to linear", Vector) = (1024, 0, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Pass
        {
            Name "Default" // no light mode: an overlay canvas draws the pass directly
            Cull Off ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Params; float4 _MainTex_ST;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float3 positionOS : POSITION; float4 uv : TEXCOORD0; float4 aux : TEXCOORD1; float4 tint : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 a : TEXCOORD0; nointerpolation float4 b : TEXCOORD1; half4 c : TEXCOORD2; };

            half3 Linear(half3 c) { return lerp(c / 12.92, pow(max((c + 0.055) / 1.055, 0.0001), 2.4), step(0.04045, c)); }

            Varyings vert(Attributes i)
            {
                Varyings o; o.positionCS = mul(unity_MatrixVP, mul(unity_ObjectToWorld, float4(i.positionOS, 1.0))); // the matrices that a canvas sets
                o.a = i.uv; o.b = i.aux; o.c = i.tint; o.c.rgb = lerp(o.c.rgb, Linear(o.c.rgb), _Params.z); return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half cover;
                if (i.b.w < 0.5)
                {
                    float2 q = abs(i.a.xy) - i.a.zw + i.b.x; float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - i.b.x;
                    float px = max(fwidth(i.a.y), fwidth(i.a.x)) * 0.75 + 1e-4;
                    if (i.b.y > 0.0) d = abs(d + i.b.y * 0.5) - i.b.y * 0.5;
                    cover = i.b.z > 0.0 ? smoothstep(1.0, 0.0, saturate((d + i.b.z) / (2.0 * i.b.z))) : saturate(0.5 - d / px);
                }
                else if (i.b.w < 1.5)
                {
                    // distance in atlas pixels, then in screen pixels
                    float s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, i.a.xy, 0).r; float2 g = fwidth(i.a.xy) * _Params.x; float per = max(length(g) * 0.7071, 1e-4);
                    float d = (s - 0.5) * 2.0 * i.b.z; cover = i.b.y > 0.0 ? smoothstep(-i.b.y, i.b.y, (s - 0.5) + i.b.x) : saturate(d / per + 0.5);
                }
                else
                {
                    float r = length(i.a.xy), px = max(fwidth(i.a.x), fwidth(i.a.y)) * 0.75 + 1e-4; float an = atan2(i.a.x, i.a.y) - i.a.z; an = abs(an - 6.2831853 * round(an / 6.2831853)) - i.a.w;
                    cover = saturate(0.5 - (abs(r - i.b.x) - i.b.y) / px) * saturate(0.5 - an * r / px);
                }
                half a = i.c.a * cover; return half4(i.c.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
