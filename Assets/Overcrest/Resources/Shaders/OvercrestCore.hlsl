// Shared lighting for every Overcrest surface.
//
// Static geometry carries baked light in its vertices: sky and bounce irradiance in rgb, sun visibility in a. Close to the
// camera the sun term comes from the real time shadow map, further away from the bake, so shadows reach the horizon for
// free. Reflections come from a prefiltered sky and are dimmed where the bake says the sky is hidden.
#ifndef OVERCREST_CORE_INCLUDED
#define OVERCREST_CORE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURECUBE(_OcSky); SAMPLER(sampler_OcSky);
TEXTURE2D(_OcNoise); SAMPLER(sampler_OcNoise);
TEXTURE2D(_OcGlowMap); SAMPLER(sampler_OcGlowMap);

float4 _OcSkyParams;   // x highest mip, y reflection scale, z ambient scale, w bake present
float4 _OcFog;         // x density per metre, y height falloff, z base height, w maximum
float4 _OcFogTint;     // rgb colour, a share of tint against sky colour
float4 _OcFogSun;      // rgb glow around the sun, a sharpness
float4 _OcAmbSky;      // used when nothing is baked
float4 _OcAmbGround;
float4 _OcAccent;      // the track's signature colour, linear
float4 _OcAccent2;
float4 _OcWorld;       // x seconds, y lights on (night), z wetness, w snow
float4 _OcLampAt;      // headlights of the player: xyz position between them, w brightness, 0 by day
float4 _OcLampAhead;   // xyz direction, w reach in metres
float4 _OcLampSide;    // xyz to the right, w half the distance between the lamps
float4 _OcGlowRect;    // lanterns of the place seen from above: x and z of the corner, one divided by the size, w brightness, 0 without any
float4 _OcGlowSpan;    // x lowest height that they light, y range of heights

struct OcSurface
{
    half3 albedo;
    half metallic;
    half rough;
    half3 normal;
    half occlusion;
    half3 emission;
    half specular;   // dielectric reflectance scale, 1 = 4 %
};

float OcHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
half OcLuma(half3 c) { return dot(c, half3(0.2126, 0.7152, 0.0722)); }

// Line of half width w around 0 for a signed distance d, antialiased by the pixel footprint. Where it is thinner than a pixel
// it is spread over two of them with less strength, or it would break into dashes.
half OcLine(float d, float w) { float f = max(fwidth(d), 1e-4); return saturate((max(w, 0.5 * f) - abs(d)) / f + 0.5) * saturate(w * 2 / f); }
half OcStep(float d) { float f = max(fwidth(d), 1e-4); return saturate(d / f + 0.5); }
// Square wave with period 1 and duty 0.5 that fades to its average before it can shimmer.
half OcStripes(float x) { float f = max(fwidth(x), 1e-4); float t = abs(frac(x) - 0.5) - 0.25; return lerp(saturate(t / f + 0.5), 0.5, saturate(f * 2.0 - 0.4)); }

half3 OcNormal(half4 t, half scale) { half2 n = (t.xy * 2 - 1) * scale; return half3(n, sqrt(saturate(1 - dot(n, n)))); }

half3 OcToWorld(half3 nts, half3 n, half4 t)
{
    half3 b = cross(n, t.xyz) * t.w;
    return normalize(t.xyz * nts.x + b * nts.y + n * nts.z);
}

// ---------------------------------------------------------------- baked light

void OcVertexLight(half4 light, float3 n, out half4 o)
{
    half3 fallback = lerp(_OcAmbGround.rgb, _OcAmbSky.rgb, saturate(n.y * 0.5 + 0.5));
    o.rgb = lerp(fallback, light.rgb * light.rgb * 4.0, _OcSkyParams.w) * _OcSkyParams.z;
    o.a = lerp(1, light.a, _OcSkyParams.w);
}

// With multisampling, a triangle that covers only a corner of a pixel hands over values from beyond its own edge, and at
// grazing angles from far beyond: single pixels then glow like the sun. Called first in every fragment program.
void OcTame(inout half4 light, inout half4 fog, inout half4 colour)
{
    light = half4(clamp(light.rgb, 0, 4), saturate(light.a));
    fog = half4(clamp(fog.rgb, 0, 12), saturate(fog.a));
    colour = saturate(colour);
}

half OcSun(float3 p, half baked)
{
#if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    half rt = MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
    half fade = max(GetMainLightShadowFade(p), 1 - _MainLightShadowParams.x); // strength 0 = no real time shadows at all (night)
    return lerp(rt, baked, fade);
#else
    return baked;
#endif
}

// ---------------------------------------------------------------- shading

half3 OcSkyLod(half3 d, half lod) { return SAMPLE_TEXTURECUBE_LOD(_OcSky, sampler_OcSky, d, lod).rgb; }

half OcSpecular(half3 n, half3 l, half3 v, half r)
{
    // Sharp highlights need more than 16 bits, as in URP itself.
    float3 h = normalize(float3(l) + float3(v));
    float nh = saturate(dot(float3(n), h)), lh = saturate(dot(float3(l), h));
    float a = max(float(r) * r, 0.002), a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.00001;
    return min(a2 / (d * d * max(0.1, lh * lh) * (a * 4.0 + 2.0)), 60.0);
}

half3 OcEnvBrdf(half3 f0, half r, half nv)
{
    half4 c = r * half4(-1, -0.0275, -0.572, 0.022) + half4(1, 0.0425, 1.04, -0.04);
    half a = min(c.x * c.x, exp2(-9.28 * nv)) * c.x + c.y;
    half2 ab = half2(-1.04, 1.04) * a + c.zw;
    return f0 * ab.x + ab.y;
}

// light: rgb irradiance / pi convention folded in (albedo * rgb = radiance), a = sun visibility after shadows.
half3 OcShade(OcSurface s, half3 v, half4 light)
{
    half3 l = _MainLightPosition.xyz, sun = _MainLightColor.rgb;
    half nl = saturate(dot(s.normal, l)), nv = saturate(abs(dot(s.normal, v)) + 1e-3);
    half3 f0 = lerp(0.04 * s.specular, s.albedo, s.metallic);
    half3 diff = s.albedo * (1 - s.metallic);
    half3 direct = (diff + f0 * OcSpecular(s.normal, l, v, s.rough)) * sun * (nl * light.a);
    half3 amb = light.rgb * s.occlusion;
    half3 r = reflect(-v, s.normal);
    half horizon = saturate(1 + 1.6 * r.y); // reflections from below the horizon come from the ground, not the sky
    half open = saturate(OcLuma(light.rgb) / max(OcLuma(_OcAmbSky.rgb * _OcSkyParams.z), 1e-3) * 1.25 + 0.05);
    half3 env = OcSkyLod(r, s.rough * (1.7 - 0.7 * s.rough) * _OcSkyParams.x) * _OcSkyParams.y;
    env = lerp(amb * 0.8, env, open * open * horizon) * s.occlusion;
    return direct + diff * amb + env * OcEnvBrdf(f0, s.rough, nv) + s.emission;
}

// What the lanterns of the place give at a point (up: how much the surface looks up). One picture holds the light of all of
// them; it only counts near the ground for which it was made.
half3 OcGlow(float3 p, half up)
{
    half3 c = 0;
    UNITY_BRANCH if (_OcGlowRect.w > 0.001)
    {
        half4 g = SAMPLE_TEXTURE2D_LOD(_OcGlowMap, sampler_OcGlowMap, (p.xz - _OcGlowRect.xy) * _OcGlowRect.z, 0);
        float above = p.y - (_OcGlowSpan.x + g.a * _OcGlowSpan.y);
        c = g.rgb * g.rgb * (_OcGlowRect.w * saturate(1.75 - abs(above - 1.0) * 0.3) * (0.6 + 0.4 * up));
    }
    return c;
}

// Headlights: a wide, flat beam that fades with distance. Surfaces seen at a shallow angle get more than their physical
// share, or the road would stay black beyond a few metres.
half3 OcLamps(OcSurface s, float3 p)
{
    half3 c = 0;
    UNITY_BRANCH if (_OcLampAt.w > 0.001)
    {
        float3 d = p - _OcLampAt.xyz; float z = max(dot(d, _OcLampAhead.xyz), 0.05);
        half x = max(abs(dot(d, _OcLampSide.xyz)) - _OcLampSide.w, 0) / z, y = dot(d, cross(_OcLampAhead.xyz, _OcLampSide.xyz)) / z;
        half beam = 1 / (1 + x * x * 9); beam *= beam / (1 + (y > 0 ? 130 : 5) * y * y);
        half fall = saturate(1 - z / _OcLampAhead.w); fall *= fall * saturate(z * 0.22);
        half nl = dot(s.normal, normalize(-d));
        c = (s.albedo * (1 - s.metallic) * 0.8 + 0.055) * half3(1.0, 0.96, 0.88) * (beam * fall * _OcLampAt.w * 2.4 * saturate(nl * 16 + 0.15) * (0.62 + 0.38 * saturate(nl)));
    }
    return c + (s.albedo * (1 - s.metallic) + 0.02) * OcGlow(p, s.normal.y);
}

// ---------------------------------------------------------------- air

// rgb = colour to add, a = what is left of the surface.
half4 OcFog(float3 p)
{
    float3 d = p - _WorldSpaceCameraPos; float len = max(length(d), 1e-3); d /= len;
    float k = _OcFog.y * d.y * len;
    float h = exp(-_OcFog.y * max(_WorldSpaceCameraPos.y - _OcFog.z, -40.0));
    float integral = abs(k) > 1e-3 ? (1 - exp(-k)) / k : 1.0 - 0.5 * k;
    half a = min(1 - exp(-_OcFog.x * len * h * integral), _OcFog.w);
    half3 sky = OcSkyLod(normalize(half3(d.x, max(d.y, 0.0) * 0.5 + 0.03, d.z)), _OcSkyParams.x * 0.62);
    half g = pow(saturate(dot(d, _MainLightPosition.xyz)), _OcFogSun.a);
    half3 c = lerp(sky, _OcFogTint.rgb, _OcFogTint.a) + _OcFogSun.rgb * g;
    return half4(c * a, 1 - a);
}

half3 OcApplyFog(half3 c, half4 f) { return c * f.a + f.rgb; }

#endif
