// Stand-in for the parts of URP's Core.hlsl that this project uses, so its shaders can be compiled and drawn without Unity.
// Only the lab uses this file; inside Unity the real package is included.
#ifndef SHIM_CORE
#define SHIM_CORE
#define OC_OFFLINE 1
#define UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION 0
#ifdef OC_PHONE
#define half min16float
#define half2 min16float2
#define half3 min16float3
#define half4 min16float4
#define half3x3 min16float3x3
#else
#define half float
#define half2 float2
#define half3 float3
#define half4 float4
#define half3x3 float3x3
#endif
#define real float
#define real3 float3
#define real4 float4
#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
#define UNITY_BRANCH [branch]
#define TEXTURE2D(t) Texture2D t
#define TEXTURECUBE(t) TextureCube t
#define TEXTURE2D_SHADOW(t) Texture2D t
#define SAMPLER(s) SamplerState s
#define SAMPLER_CMP(s) SamplerComparisonState s
#define SAMPLE_TEXTURE2D(t, s, uv) t.Sample(s, uv)
#define SAMPLE_TEXTURE2D_BIAS(t, s, uv, b) t.SampleBias(s, uv, b)
#define SAMPLE_TEXTURE2D_LOD(t, s, uv, l) t.SampleLevel(s, uv, l)
#define SAMPLE_TEXTURE2D_GRAD(t, s, uv, dx, dy) t.SampleGrad(s, uv, dx, dy)
#define SAMPLE_TEXTURECUBE_LOD(t, s, d, l) t.SampleLevel(s, d, l)
#define UNITY_VERTEX_INPUT_INSTANCE_ID
#define UNITY_VERTEX_OUTPUT_STEREO
#define UNITY_SETUP_INSTANCE_ID(i)
#define UNITY_TRANSFER_INSTANCE_ID(a, b)
#define UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o)
#define UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i)
#define UNITY_NEAR_CLIP_VALUE (-1.0)
#define UNITY_RAW_FAR_CLIP_VALUE (1.0)
#define PI 3.14159265359
#define TWO_PI 6.28318530718
#define HALF_PI 1.57079632679
float4 _Time; float3 _WorldSpaceCameraPos; float4 _ScreenParams; float4 _ProjectionParams;
float4x4 unity_MatrixVP; float4x4 unity_MatrixV;
#define UNITY_MATRIX_VP unity_MatrixVP
#define UNITY_MATRIX_V unity_MatrixV
cbuffer UnityPerDraw { float4x4 unity_ObjectToWorld; float4x4 unity_WorldToObject; };
#define UNITY_MATRIX_M unity_ObjectToWorld
#define UNITY_MATRIX_I_M unity_WorldToObject
float3 TransformObjectToWorld(float3 p) { return mul(unity_ObjectToWorld, float4(p, 1)).xyz; }
float4 TransformWorldToHClip(float3 p) { return mul(unity_MatrixVP, float4(p, 1)); }
float4 TransformObjectToHClip(float3 p) { return TransformWorldToHClip(TransformObjectToWorld(p)); }
float3 TransformObjectToWorldDir(float3 d) { return normalize(mul((float3x3)unity_ObjectToWorld, d)); }
float3 TransformObjectToWorldNormal(float3 n) { return normalize(mul(n, (float3x3)unity_WorldToObject)); }
float3 GetCameraPositionWS() { return _WorldSpaceCameraPos; }
float3 SafeNormalize(float3 v) { return v * rsqrt(max(1.175494351e-38, dot(v, v))); }
float Pow4(float x) { return (x * x) * (x * x); }
#endif
