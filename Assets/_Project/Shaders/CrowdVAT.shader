// Far crowd soldiers (render tiers 2 and 3): GPU-instanced mesh animated by a Vertex Animation Texture.
// Per instance (MaterialPropertyBlock arrays from InstancedCrowdRenderer): _AnimClip (clip key / 2), _AnimFrame (0..1).
// Clip table: row offset and frame count per clip key (0..12) packed in vectors (persisted with the material).
// Lighting: main light (with shadows) + spherical harmonics ambient + fog. No shadow casting (far LOD).
Shader "Attrition/CrowdVAT"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        [NoScaleOffset] _VATPos ("VAT positions (RGBAHalf)", 2D) = "black" {}
        [NoScaleOffset] _VATNrm ("VAT normals (RGBAHalf)", 2D) = "black" {}
        _VATSize ("VAT size (w, h, 1/w, 1/h)", Vector) = (1, 1, 1, 1)
        _ClipRowA ("Clip rows 0-3", Vector) = (0, 0, 0, 0)
        _ClipRowB ("Clip rows 4-7", Vector) = (0, 0, 0, 0)
        _ClipRowC ("Clip rows 8-11", Vector) = (0, 0, 0, 0)
        _ClipRowD ("Clip rows 12", Vector) = (0, 0, 0, 0)
        _ClipLenA ("Clip frames 0-3", Vector) = (1, 1, 1, 1)
        _ClipLenB ("Clip frames 4-7", Vector) = (1, 1, 1, 1)
        _ClipLenC ("Clip frames 8-11", Vector) = (1, 1, 1, 1)
        _ClipLenD ("Clip frames 12", Vector) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 100

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_VATPos); TEXTURE2D(_VATNrm); SAMPLER(sampler_PointClamp);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float4 _VATSize;
            float4 _ClipRowA, _ClipRowB, _ClipRowC, _ClipRowD;
            float4 _ClipLenA, _ClipLenB, _ClipLenC, _ClipLenD;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(CrowdProps)
            UNITY_DEFINE_INSTANCED_PROP(float, _AnimFrame)
            UNITY_DEFINE_INSTANCED_PROP(float, _AnimClip)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TeamTint)
        UNITY_INSTANCING_BUFFER_END(CrowdProps)

        float Pick(float4 a, float4 b, float4 c, float4 d, int i)
        {
            float4 v = i < 4 ? a : (i < 8 ? b : (i < 12 ? c : d));
            int k = i & 3;
            return k == 0 ? v.x : (k == 1 ? v.y : (k == 2 ? v.z : v.w));
        }

        void SampleVAT(float vertexIndex, out float3 position, out float3 normal)
        {
            float clip = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _AnimClip);
            float t = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _AnimFrame);
            int ci = clamp((int)round(clip * 2.0), 0, 12);
            float row0 = Pick(_ClipRowA, _ClipRowB, _ClipRowC, _ClipRowD, ci);
            float n = max(Pick(_ClipLenA, _ClipLenB, _ClipLenC, _ClipLenD, ci), 1.0);
            float f = frac(t) * n;
            float f0 = floor(f);
            float f1 = fmod(f0 + 1.0, n);
            float w = f - f0;
            float u = (vertexIndex + 0.5) * _VATSize.z;
            float v0 = (row0 + f0 + 0.5) * _VATSize.w;
            float v1 = (row0 + f1 + 0.5) * _VATSize.w;
            position = lerp(SAMPLE_TEXTURE2D_LOD(_VATPos, sampler_PointClamp, float2(u, v0), 0).xyz,
                            SAMPLE_TEXTURE2D_LOD(_VATPos, sampler_PointClamp, float2(u, v1), 0).xyz, w);
            normal = normalize(lerp(SAMPLE_TEXTURE2D_LOD(_VATNrm, sampler_PointClamp, float2(u, v0), 0).xyz,
                                    SAMPLE_TEXTURE2D_LOD(_VATNrm, sampler_PointClamp, float2(u, v1), 0).xyz, w) + 1e-5);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 index : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; float fog : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 p, n;
                SampleVAT(v.index.x, p, n);
                VertexPositionInputs pi = GetVertexPositionInputs(p);
                o.positionCS = pi.positionCS;
                o.positionWS = pi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(n);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(pi.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 n = normalize(i.normalWS);
                half ndl = saturate(dot(n, l.direction));
                half3 col = albedo.rgb * (l.color * ndl * l.shadowAttenuation * l.distanceAttenuation + SampleSH(n));
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float2 index : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p, n;
                SampleVAT(v.index.x, p, n);
                o.positionCS = TransformObjectToHClip(p);
                return o;
            }
            half frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
