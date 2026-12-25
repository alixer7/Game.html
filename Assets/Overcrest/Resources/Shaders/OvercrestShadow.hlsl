// Shadow and depth passes shared by the opaque shaders.
#ifndef OVERCREST_SHADOW_INCLUDED
#define OVERCREST_SHADOW_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#ifndef OC_OFFLINE
float3 _LightDirection;
#endif

struct OcShadowIn { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
struct OcShadowOut { float4 positionCS : SV_POSITION; };

OcShadowOut OcShadowVert(OcShadowIn i)
{
    OcShadowOut o;
    float3 p = TransformObjectToWorld(i.positionOS), n = TransformObjectToWorldNormal(i.normalOS);
    o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
#if UNITY_REVERSED_Z
    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
#else
    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
#endif
    return o;
}
half4 OcShadowFrag(OcShadowOut i) : SV_Target { return 0; }

OcShadowOut OcDepthVert(OcShadowIn i) { OcShadowOut o; o.positionCS = TransformObjectToHClip(i.positionOS); return o; }
half4 OcDepthFrag(OcShadowOut i) : SV_Target { return 0; }
#endif
