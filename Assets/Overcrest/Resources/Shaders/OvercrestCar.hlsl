// Shared by the car, its decals and ghosts.
#ifndef OVERCREST_CAR_INCLUDED
#define OVERCREST_CAR_INCLUDED
#include "OvercrestCore.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _Paint; float4 _Paint2; float4 _Paint3; float4 _Look; float4 _Lights; float4 _AmbSky; float4 _AmbGround; float4 _Ghost; float4 _MainTex_ST;
CBUFFER_END
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float4 aux : TEXCOORD1; half4 color : COLOR; };
struct Varyings
{
    float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; half4 aux : TEXCOORD4; half4 color : COLOR; float3 local : TEXCOORD5; half3 normalOS : TEXCOORD6; half4 light : TEXCOORD7;
};

Varyings vert(Attributes i)
{
    Varyings o; o.positionWS = TransformObjectToWorld(i.positionOS); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w);
    o.uv = i.uv; o.aux = i.aux;
#if defined(_CAR_DECAL)
    if (i.aux.y > 0.5) o.uv.x += (i.aux.y < 1.5 ? floor(_Look.z / 10.0) : fmod(_Look.z, 10.0)) * 102.0 / 1024.0; // race number
#endif
    o.color = i.color; o.local = i.positionOS; o.normalOS = i.normalOS;
    o.light.rgb = lerp(_AmbGround.rgb, _AmbSky.rgb, saturate(o.normalWS.y * 0.5 + 0.5)) * i.color.a; o.light.a = _AmbSky.a;
    return o;
}

// Colour of the paint at a place on the car. kind: 0 body, 1 wing and mirrors, 2 end plates, 3 fin.
half3 Livery(float3 p, half3 n, half kind, out half trim)
{
    float y = p.y + 0.5011; half3 c = _Paint.rgb; trim = 0; float ax = abs(p.x);
    // dark lower body behind a rising line, with an accent edge
    float l = y - (0.30 + 0.085 * smoothstep(-1.9, 1.6, -p.z) + 0.05 * sin(p.z * 1.1 + 0.4)); half side = smoothstep(0.62, 0.80, ax);
    half low = 1 - OcStep(l); half edge = OcStep(l) * (1 - OcStep(l - 0.028));
    // twin stripes over nose, roof and tail
    float s = ax - 0.055; half stripe = OcStep(s) * (1 - OcStep(ax - 0.125)); half top = smoothstep(0.35, 0.6, n.y);
    // slash across the rear arch and the front fender
    float d = p.z * 0.80 + y * 0.62; half slash = OcStep(d + 0.62) * (1 - OcStep(d + 0.50)) + OcStep(d + 0.44) * (1 - OcStep(d + 0.40)); slash += OcStep(d - 1.52) * (1 - OcStep(d - 1.60)); slash *= step(0.55, ax);
    half3 b = lerp(c, _Paint3.rgb, saturate(stripe * top)); b = lerp(b, _Paint2.rgb, low * step(kind, 0.5)); b = lerp(b, _Paint3.rgb, saturate(edge * step(0.55, ax) + slash) * step(kind, 0.5));
    b = kind > 2.5 ? _Paint2.rgb : kind > 1.5 ? _Paint3.rgb : kind > 0.5 ? _Paint2.rgb : b; return b;
}

half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
{
    half3 v = normalize(_WorldSpaceCameraPos - i.positionWS); half3 n = normalize(i.normalWS); half ao = i.color.a;
    half sun = OcSun(i.positionWS, i.light.a) * saturate(i.light.a); half4 light = half4(i.light.rgb, sun); half4 fog = OcFog(i.positionWS);
    OcSurface s; s.metallic = 0; s.occlusion = 1; s.emission = 0; s.specular = 1; s.normal = n; s.rough = 0.5; s.albedo = 0.5;
#if defined(_CAR_PAINT) || defined(_CAR_DECAL)
    half trim; s.albedo = Livery(i.local, i.normalOS, i.aux.x, trim); s.rough = _Look.y;
    #if defined(_CAR_DECAL)
        half ink = i.aux.x; half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a; s.albedo = ink > 2.5 ? half3(0.012, 0.012, 0.014) : ink > 1.5 ? _Paint3.rgb : ink > 0.5 ? half3(0.8, 0.8, 0.8) : OcLuma(_Paint.rgb) > 0.18 ? _Paint2.rgb : half3(0.8, 0.8, 0.8);
    #endif
    // metal flake under a clear coat: the base lobe is broad and glitters, the coat is a mirror
    half3 l = _MainLightPosition.xyz; float3 cell = floor(i.local * 260.0); half h = OcHash(cell.xy + cell.z * 7.31), g = OcHash(cell.yz + cell.x * 3.17); half near = saturate(1.6 - fwidth(i.local.x + i.local.y + i.local.z) * 260.0 * 0.35);
    half3 fn = normalize(n + (half3(h, g, OcHash(cell.xz + 11.7)) - 0.5) * 0.5 * near); half glint = pow(saturate(dot(fn, normalize(l + v))), 40) * near * _Look.x;
    half nl = saturate(dot(n, l)), nv = saturate(dot(n, v)); half3 base = s.albedo * (light.rgb + _MainLightColor.rgb * nl * sun * lerp(1, 0.75, _Look.x));
    half3 sheen = s.albedo * _Look.x * (OcSpecular(n, l, v, 0.42) * nl * sun * _MainLightColor.rgb * 0.5 + glint * nl * sun * _MainLightColor.rgb * 3 + OcSkyLod(reflect(-v, n), 0.55 * _OcSkyParams.x) * _OcSkyParams.y * ao * 0.35);
    half3 r = reflect(-v, n); half f = 0.04 + 0.96 * pow(1 - nv, 5); half horizon = saturate(r.y * 5 + 0.55); half3 env = lerp(_AmbGround.rgb * 0.7, OcSkyLod(r, 0.35) * _OcSkyParams.y, horizon) * lerp(ao, 1, 0.35);
    half3 c = (base + sheen) * (1 - f) + env * f * 1.15 + OcSpecular(n, l, v, 0.07) * nl * sun * _MainLightColor.rgb * 0.04;
    #if defined(_CAR_DECAL)
        return half4(OcApplyFog(c, fog), alpha);
    #endif
    return half4(OcApplyFog(c, fog), 1);
#elif defined(_CAR_TRIM)
    s.albedo = i.color.rgb * i.color.rgb; s.metallic = i.aux.x; s.rough = i.aux.y; half kind = i.aux.z; s.specular = lerp(1.0, 0.35, saturate(s.rough * 2.0 - 0.7)); // rubber and matt plastic hold their own shadow
    if (kind > 0.5 && kind < 1.5)
    {
        float2 w = i.uv * 90.0; half blur = saturate(max(fwidth(w.x), fwidth(w.y)) * 1.4 - 0.3); float2 q = floor(w); half over = fmod(abs(q.x + q.y), 4.0) < 1.5 ? 1 : 0; half2 b = frac(w) - 0.5; half3 wn = over > 0.5 ? half3(b.x * 0.45, 0, 1) : half3(0, b.y * 0.45, 1);
        s.normal = OcToWorld(normalize(lerp(wn, half3(0, 0, 1), blur)), n, i.tangentWS); s.albedo *= lerp(over > 0.5 ? 1.5 : 0.8, 1.1, blur);
    }
    else if (kind > 1.5 && kind < 2.5)
    {
        // tread blocks: two grooves around the tyre and angled cuts
        float a = i.uv.x, b = i.uv.y; half g = max(OcLine(abs(b - 0.145) - 0.045, 0.006), 0); float cut = frac(a * 14.0 + abs(b - 0.145) * 9.0); half fw = fwidth(a) * 14.0; half c1 = saturate((0.10 - abs(cut - 0.5)) / max(fw, 0.02) + 0.5) * saturate(1.5 - fw * 2) * step(0.052, abs(b - 0.145)); s.albedo *= 1 - 0.75 * saturate(g + c1); s.occlusion = 1 - 0.6 * saturate(g + c1);
    }
    else if (kind > 2.5) { float2 w = i.uv * float2(75.0, 75.0); half blur = saturate(max(fwidth(w.x), fwidth(w.y)) * 1.2 - 0.3); w.x += floor(w.y) * 0.5; half2 b = abs(frac(w) - 0.5); half hole = saturate((0.36 - max(b.x, b.y)) * 12); s.albedo *= lerp(1 - hole * 0.95, 0.4, blur); s.occlusion = lerp(1 - hole * 0.9, 0.5, blur); }
    if (i.aux.w > 0.5 && i.aux.w < 1.5) s.albedo = _Paint3.rgb;
    if (i.aux.w > 1.5) s.emission = half3(3.0, 0.55, 0.08) * _Look.w * _Look.w * 3 * saturate(1.15 - abs(length(i.local.yz) - 0.145) * 16);
    return half4(OcApplyFog(OcShade(s, v, light), fog), 1);
#elif defined(_CAR_GLASS)
    half3 r = reflect(-v, n); half nv = saturate(dot(n, v)), f = 0.045 + 0.955 * pow(1 - nv, 5); half horizon = saturate(r.y * 5 + 0.55); half3 env = lerp(_AmbGround.rgb * 0.6, OcSkyLod(r, 0.2) * _OcSkyParams.y, horizon);
    half3 l = _MainLightPosition.xyz; half band = smoothstep(0.545, 0.575, i.local.y + 0.05 * i.local.z);
    half3 c = half3(0.006, 0.008, 0.011) + light.rgb * 0.012 + env * (f * 1.1 + 0.05) + OcSpecular(n, l, v, 0.05) * saturate(dot(n, l)) * sun * _MainLightColor.rgb * 0.05; c = lerp(c, _Paint3.rgb * light.rgb * 0.0 + c, band);
    return half4(OcApplyFog(c, fog), 1);
#else
    half k = i.aux.x; half3 c = k < 0.5 ? half3(5.5, 6.0, 7.0) * _Lights.x : k < 1.5 ? half3(4.2, 0.10, 0.05) * _Lights.y : k < 2.5 ? half3(0.35, 0.02, 0.02) + half3(9.0, 0.35, 0.12) * _Lights.z : half3(0.02, 0.015, 0.015) + lerp(half3(7, 2.2, 0.5), half3(3, 5, 12), saturate(_Lights.w - 1)) * saturate(_Lights.w);
    half face = 0.55 + 0.45 * saturate(dot(n, v)); return half4(OcApplyFog(c * face + light.rgb * 0.04, fog), 1);
#endif
}
#endif
