using System;
using System.Runtime.CompilerServices;

namespace Overcrest.Core
{
    /// <summary>
    /// Double precision vector. Same convention as Unity: left handed, +X right, +Y up, +Z forward.
    /// Doubles are used by the simulation because Mono evaluates float expressions at a different internal
    /// precision than IL2CPP; with doubles both backends produce the same trajectory.
    /// </summary>
    [Serializable]
    public struct V3 : IEquatable<V3>
    {
        public double x, y, z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }

        public static readonly V3 Zero = new V3(0, 0, 0);
        public static readonly V3 One = new V3(1, 1, 1);
        public static readonly V3 Up = new V3(0, 1, 0);
        public static readonly V3 Right = new V3(1, 0, 0);
        public static readonly V3 Forward = new V3(0, 0, 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator +(in V3 a, in V3 b) { return new V3(a.x + b.x, a.y + b.y, a.z + b.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator -(in V3 a, in V3 b) { return new V3(a.x - b.x, a.y - b.y, a.z - b.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator -(in V3 a) { return new V3(-a.x, -a.y, -a.z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(in V3 a, double k) { return new V3(a.x * k, a.y * k, a.z * k); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(double k, in V3 a) { return new V3(a.x * k, a.y * k, a.z * k); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator /(in V3 a, double k) { double i = 1.0 / k; return new V3(a.x * i, a.y * i, a.z * i); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Dot(in V3 a, in V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 Cross(in V3 a, in V3 b) { return new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 Scale(in V3 a, in V3 b) { return new V3(a.x * b.x, a.y * b.y, a.z * b.z); }

        public double LengthSq { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return x * x + y * y + z * z; } }
        public double Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Math.Sqrt(x * x + y * y + z * z); } }

        public V3 Normalized
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                double l = Math.Sqrt(x * x + y * y + z * z);
                if (l < 1e-12) return new V3(0, 0, 0);
                l = 1.0 / l;
                return new V3(x * l, y * l, z * l);
            }
        }

        public static V3 Lerp(in V3 a, in V3 b, double t) { return new V3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }
        public static double Distance(in V3 a, in V3 b) { return (a - b).Length; }
        public static V3 Min(in V3 a, in V3 b) { return new V3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z)); }
        public static V3 Max(in V3 a, in V3 b) { return new V3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z)); }

        /// <summary>Component of v perpendicular to unit vector n.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 Reject(in V3 v, in V3 n) { double d = Dot(v, n); return new V3(v.x - n.x * d, v.y - n.y * d, v.z - n.z * d); }

        /// <summary>Rotates v about unit axis by angle (radians) with the same handedness as Unity's AngleAxis.</summary>
        public static V3 RotateAbout(in V3 v, in V3 axis, double angle)
        {
            DM.SinCos(angle, out double s, out double c);
            return v * c + Cross(axis, v) * s + axis * (Dot(axis, v) * (1 - c));
        }

        /// <summary>Hermite interpolation with tangents expressed per unit of t.</summary>
        public static V3 Hermite(in V3 p0, in V3 m0, in V3 p1, in V3 m1, double t)
        {
            double t2 = t * t, t3 = t2 * t;
            return p0 * (2 * t3 - 3 * t2 + 1) + m0 * (t3 - 2 * t2 + t) + p1 * (-2 * t3 + 3 * t2) + m1 * (t3 - t2);
        }

        public bool Equals(V3 o) { return x == o.x && y == o.y && z == o.z; }
        public override bool Equals(object obj) { return obj is V3 && Equals((V3)obj); }
        public override int GetHashCode() { return x.GetHashCode() ^ (y.GetHashCode() * 397) ^ (z.GetHashCode() * 7919); }
        public override string ToString()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", x, y, z);
        }
    }

    /// <summary>Single precision vector used for render data.</summary>
    [Serializable]
    public struct F3
    {
        public float x, y, z;
        public F3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public F3(in V3 v) { x = (float)v.x; y = (float)v.y; z = (float)v.z; }
        public static implicit operator F3(in V3 v) { return new F3((float)v.x, (float)v.y, (float)v.z); }
        public static implicit operator V3(in F3 v) { return new V3(v.x, v.y, v.z); }
        public static F3 operator +(in F3 a, in F3 b) { return new F3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static F3 operator -(in F3 a, in F3 b) { return new F3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static F3 operator *(in F3 a, float k) { return new F3(a.x * k, a.y * k, a.z * k); }
        public static F3 Lerp(in F3 a, in F3 b, float t) { return new F3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }
        public static float Dot(in F3 a, in F3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        public float Length { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public F3 Normalized { get { float l = Length; return l < 1e-9f ? new F3(0, 0, 0) : new F3(x / l, y / l, z / l); } }
    }

    [Serializable]
    public struct F2
    {
        public float x, y;
        public F2(float x, float y) { this.x = x; this.y = y; }
        public F2(double x, double y) { this.x = (float)x; this.y = (float)y; }
        public static F2 operator +(in F2 a, in F2 b) { return new F2(a.x + b.x, a.y + b.y); }
        public static F2 operator -(in F2 a, in F2 b) { return new F2(a.x - b.x, a.y - b.y); }
        public static F2 operator *(in F2 a, float k) { return new F2(a.x * k, a.y * k); }
        public float Length { get { return (float)Math.Sqrt(x * x + y * y); } }
    }

    [Serializable]
    public struct F4
    {
        public float x, y, z, w;
        public F4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public F4(in F3 v, float w) { x = v.x; y = v.y; z = v.z; this.w = w; }
        public static F4 Lerp(in F4 a, in F4 b, float t)
        {
            return new F4(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t);
        }
    }

    /// <summary>8 bit per channel colour, laid out like UnityEngine.Color32.</summary>
    [Serializable]
    public struct C32
    {
        public byte r, g, b, a;
        public C32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static C32 From(double r, double g, double b, double a)
        {
            return new C32(ToByte(r), ToByte(g), ToByte(b), ToByte(a));
        }
        public static C32 Lerp(C32 a, C32 b, float t) { return new C32((byte)(a.r + (b.r - a.r) * t + 0.5f), (byte)(a.g + (b.g - a.g) * t + 0.5f), (byte)(a.b + (b.b - a.b) * t + 0.5f), (byte)(a.a + (b.a - a.a) * t + 0.5f)); }
        public static byte ToByte(double v) { return (byte)(DM.Clamp01(v) * 255.0 + 0.5); }
    }
}
