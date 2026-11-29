// Headless-only shim of the Unity.Mathematics subset used by Attrition.Core.
// It is NOT compiled inside Unity (the real com.unity.mathematics package is used there).
// Semantics mirror Unity.Mathematics for the members implemented here.
using System.Runtime.CompilerServices;

namespace Unity.Mathematics
{
    public struct float2
    {
        public float x, y;
        public float2(float x, float y) { this.x = x; this.y = y; }
        public float2(float v) { x = v; y = v; }
        public static readonly float2 zero = default;
        public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y);
        public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y);
        public static float2 operator -(float2 a) => new float2(-a.x, -a.y);
        public static float2 operator *(float2 a, float2 b) => new float2(a.x * b.x, a.y * b.y);
        public static float2 operator *(float2 a, float s) => new float2(a.x * s, a.y * s);
        public static float2 operator *(float s, float2 a) => new float2(a.x * s, a.y * s);
        public static float2 operator /(float2 a, float s) => new float2(a.x / s, a.y / s);
        public static float2 operator /(float2 a, float2 b) => new float2(a.x / b.x, a.y / b.y);
        public static float2 operator +(float2 a, float s) => new float2(a.x + s, a.y + s);
        public static float2 operator -(float2 a, float s) => new float2(a.x - s, a.y - s);
        public static float2 operator -(float s, float2 a) => new float2(s - a.x, s - a.y);
        public float2 yx => new float2(y, x);
        public override string ToString() => $"({x:F2}, {y:F2})";
    }

    public struct float3
    {
        public float x, y, z;
        public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float3(float2 xy, float z) { x = xy.x; y = xy.y; this.z = z; }
        public float3(float v) { x = v; y = v; z = v; }
        public static readonly float3 zero = default;
        public float2 xz => new float2(x, z);
        public float2 xy => new float2(x, y);
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static float3 operator *(float3 a, float s) => new float3(a.x * s, a.y * s, a.z * s);
        public static float3 operator *(float s, float3 a) => new float3(a.x * s, a.y * s, a.z * s);
        public static float3 operator /(float3 a, float s) => new float3(a.x / s, a.y / s, a.z / s);
        public static float3 operator +(float3 a, float s) => new float3(a.x + s, a.y + s, a.z + s);
        public static float3 operator -(float3 a, float s) => new float3(a.x - s, a.y - s, a.z - s);
        public override string ToString() => $"({x:F2}, {y:F2}, {z:F2})";
    }

    public struct int2
    {
        public int x, y;
        public int2(int x, int y) { this.x = x; this.y = y; }
        public static int2 operator +(int2 a, int2 b) => new int2(a.x + b.x, a.y + b.y);
        public static int2 operator -(int2 a, int2 b) => new int2(a.x - b.x, a.y - b.y);
        public override string ToString() => $"({x}, {y})";
    }

    public static class math
    {
        public const float EPSILON = 1.1920928955078125e-7f;
        public const float INFINITY = float.PositiveInfinity;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float dot(float2 a, float2 b) => a.x * b.x + a.y * b.y;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float3 cross(float3 a, float3 b) => new float3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float lengthsq(float2 a) => dot(a, a);
        public static float lengthsq(float3 a) => dot(a, a);
        public static float length(float2 a) => (float)System.Math.Sqrt(dot(a, a));
        public static float length(float3 a) => (float)System.Math.Sqrt(dot(a, a));
        public static float distance(float2 a, float2 b) => length(a - b);
        public static float distance(float3 a, float3 b) => length(a - b);
        public static float distancesq(float2 a, float2 b) => lengthsq(a - b);
        public static float distancesq(float3 a, float3 b) => lengthsq(a - b);
        public static float2 normalize(float2 a) => a * rsqrt(dot(a, a));
        public static float3 normalize(float3 a) => a * rsqrt(dot(a, a));
        public static float2 normalizesafe(float2 a, float2 defaultValue = default)
        { float l = dot(a, a); return l > 1.17549435e-38f ? a * rsqrt(l) : defaultValue; }
        public static float3 normalizesafe(float3 a, float3 defaultValue = default)
        { float l = dot(a, a); return l > 1.17549435e-38f ? a * rsqrt(l) : defaultValue; }
        public static float rsqrt(float x) => 1f / (float)System.Math.Sqrt(x);
        public static float sqrt(float x) => (float)System.Math.Sqrt(x);
        public static float abs(float x) => System.Math.Abs(x);
        public static int abs(int x) => System.Math.Abs(x);
        public static float min(float a, float b) => a < b ? a : b;
        public static float max(float a, float b) => a > b ? a : b;
        public static int min(int a, int b) => a < b ? a : b;
        public static int max(int a, int b) => a > b ? a : b;
        public static uint min(uint a, uint b) => a < b ? a : b;
        public static uint max(uint a, uint b) => a > b ? a : b;
        public static float2 min(float2 a, float2 b) => new float2(min(a.x, b.x), min(a.y, b.y));
        public static float2 max(float2 a, float2 b) => new float2(max(a.x, b.x), max(a.y, b.y));
        public static float3 min(float3 a, float3 b) => new float3(min(a.x, b.x), min(a.y, b.y), min(a.z, b.z));
        public static float3 max(float3 a, float3 b) => new float3(max(a.x, b.x), max(a.y, b.y), max(a.z, b.z));
        public static float clamp(float x, float a, float b) => max(a, min(b, x));
        public static int clamp(int x, int a, int b) => max(a, min(b, x));
        public static float saturate(float x) => clamp(x, 0f, 1f);
        public static float lerp(float a, float b, float t) => a + t * (b - a);
        public static float2 lerp(float2 a, float2 b, float t) => a + t * (b - a);
        public static float3 lerp(float3 a, float3 b, float t) => a + t * (b - a);
        public static float unlerp(float a, float b, float x) => (x - a) / (b - a);
        public static float remap(float a, float b, float c, float d, float x) => lerp(c, d, unlerp(a, b, x));
        public static float smoothstep(float a, float b, float x) { var t = saturate((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        public static float sin(float x) => (float)System.Math.Sin(x);
        public static float cos(float x) => (float)System.Math.Cos(x);
        public static float tan(float x) => (float)System.Math.Tan(x);
        public static float atan(float x) => (float)System.Math.Atan(x);
        public static float atan2(float y, float x) => (float)System.Math.Atan2(y, x);
        public static float acos(float x) => (float)System.Math.Acos(x);
        public static float asin(float x) => (float)System.Math.Asin(x);
        public static float exp(float x) => (float)System.Math.Exp(x);
        public static float log(float x) => (float)System.Math.Log(x);
        public static float pow(float x, float y) => (float)System.Math.Pow(x, y);
        public static float floor(float x) => (float)System.Math.Floor(x);
        public static float ceil(float x) => (float)System.Math.Ceiling(x);
        public static float round(float x) => (float)System.Math.Round(x, System.MidpointRounding.ToEven);
        public static float frac(float x) => x - floor(x);
        public static float sign(float x) => x > 0f ? 1f : (x < 0f ? -1f : 0f);
        public static float select(float a, float b, bool c) => c ? b : a;
        public static int select(int a, int b, bool c) => c ? b : a;
        public static float3 select(float3 a, float3 b, bool c) => c ? b : a;
        public static float radians(float d) => d * 0.0174532925199432957692369076848861f;
        public static float degrees(float r) => r * 57.295779513082320876798154814105f;
        public static bool isfinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        public static bool isnan(float x) => float.IsNaN(x);
        public static float csum(float3 v) => v.x + v.y + v.z;
        public static uint hash(int2 v) => (uint)(v.x * 0x5F3759DF) ^ (uint)(v.y * 0x2C1B3C6D) ^ 0x9E3779B9u;
    }

    /// <summary>Same xorshift32 generator family as Unity.Mathematics.Random.</summary>
    public struct Random
    {
        public uint state;
        public Random(uint seed) { state = seed; if (state == 0) throw new System.ArgumentException("seed must be non-zero"); NextState(); }
        public void InitState(uint seed = 0x6E624EB7u) { state = seed; NextState(); }
        uint NextState() { uint t = state; state ^= state << 13; state ^= state >> 17; state ^= state << 5; return t; }
        public uint NextUInt() => NextState() - 1u;
        public uint NextUInt(uint max) => (uint)(((ulong)NextState() * max) >> 32);
        public int NextInt() => (int)NextState() ^ -2147483648;
        public int NextInt(int max) => (int)(((ulong)NextState() * (ulong)max) >> 32);
        public int NextInt(int min, int max) { uint range = (uint)(max - min); return (int)(((ulong)NextState() * range) >> 32) + min; }
        public float NextFloat() => (NextState() >> 9) * (1f / 8388608f);
        public float NextFloat(float max) => NextFloat() * max;
        public float NextFloat(float min, float max) => NextFloat() * (max - min) + min;
        public bool NextBool() => (NextState() & 1) == 1;
        public float2 NextFloat2Direction() { float a = NextFloat() * 6.2831853f; return new float2(math.cos(a), math.sin(a)); }
    }
}
