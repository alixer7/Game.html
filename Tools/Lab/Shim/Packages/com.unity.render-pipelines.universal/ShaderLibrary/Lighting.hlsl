// Stand-in for URP's Lighting.hlsl and Shadows.hlsl: main light and cascaded shadow sampling with URP's names and signatures.
#ifndef SHIM_LIGHTING
#define SHIM_LIGHTING
#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
#define MAIN_LIGHT_CALCULATE_SHADOWS
#endif
float4 _MainLightPosition; float4 _MainLightColor;
float4 _ShimSplits; // cascade far distances (spheres around the camera)
float4 _ShimSphere0; float4 _ShimSphere1; float4 _ShimSphere2;
float4x4 _ShimShadow0; float4x4 _ShimShadow1; float4x4 _ShimShadow2;
float4 _MainLightShadowParams; // x strength, z scale, w bias of the distance fade
float4 _ShimShadowSize; // atlas texel size
Texture2D _MainLightShadowmapTexture; SamplerComparisonState sampler_MainLightShadowmapTexture;
float3 _LightDirection;
float4 TransformWorldToShadowCoord(float3 p)
{
    float3 a = p - _ShimSphere0.xyz, b = p - _ShimSphere1.xyz;
    if (dot(a, a) < _ShimSphere0.w) return float4(mul(_ShimShadow0, float4(p, 1)).xyz, 0);
    if (dot(b, b) < _ShimSphere1.w) return float4(mul(_ShimShadow1, float4(p, 1)).xyz, 1);
    return float4(mul(_ShimShadow2, float4(p, 1)).xyz, 2);
}
half MainLightRealtimeShadow(float4 c)
{
    if (c.z <= 0 || c.z >= 1) return 1;
    float s = 0; float2 t = _ShimShadowSize.xy;
#ifdef OC_PHONE
    // four filtered taps, turned a little so that they do not line up with the texels
    s += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_MainLightShadowmapTexture, c.xy + float2(0.95, 0.35) * t, c.z);
    s += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_MainLightShadowmapTexture, c.xy + float2(-0.35, 0.95) * t, c.z);
    s += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_MainLightShadowmapTexture, c.xy + float2(-0.95, -0.35) * t, c.z);
    s += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_MainLightShadowmapTexture, c.xy + float2(0.35, -0.95) * t, c.z);
    return s * 0.25;
#endif
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) s += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_MainLightShadowmapTexture, c.xy + float2(x, y) * t * 1.1, c.z);
    return s / 9.0;
}
half GetMainLightShadowFade(float3 p) { float3 v = p - _WorldSpaceCameraPos; float d = dot(v, v); float f = saturate(d * _MainLightShadowParams.z + _MainLightShadowParams.w); return f * f; }
float4 _ShadowBias; // depth and normal offset in metres, negative, as in URP
float3 ApplyShadowBias(float3 p, float3 n, float3 l) { return p + l * _ShadowBias.x + n * ((1.0 - saturate(dot(l, n))) * _ShadowBias.y); }
#endif
