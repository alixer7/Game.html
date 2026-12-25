using System;
using System.Runtime.CompilerServices;

namespace Overcrest.Core
{
    /// <summary>
    /// Deterministic scalar maths. The platform C runtimes (Bionic, glibc, MSVC) return different last bits for
    /// sin/cos/atan/exp, which would make a replay recorded on one device drift on another. Everything the
    /// simulation uses goes through these implementations, which rely only on IEEE add/mul/div/sqrt.
    /// </summary>
    public static class DM
    {
        public const double PI = 3.14159265358979323846;
        public const double TAU = 6.28318530717958647693;
        public const double HALF_PI = 1.57079632679489661923;
        public const double DEG = 0.01745329251994329577;
        public const double RAD2DEG = 57.2957795130823208768;

        private const double PIO2_HI = 1.57079632673412561417e+00;
        private const double PIO2_LO = 6.07710050650619224932e-11;
        private const double INV_PIO2 = 6.36619772367581382433e-01;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double KSin(double x)
        {
            double z = x * x;
            return x + x * z * (-1.66666666666666324348e-01 + z * (8.33333333332248946124e-03 + z * (-1.98412698298579493134e-04
                   + z * (2.75573137070700676789e-06 + z * (-2.50507602534068634195e-08 + z * 1.58969099521155010221e-10)))));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double KCos(double x)
        {
            double z = x * x;
            return 1.0 - 0.5 * z + z * z * (4.16666666666666019037e-02 + z * (-1.38888888888741095749e-03 + z * (2.48015872894767294178e-05
                   + z * (-2.75573143513906633035e-07 + z * (2.08757232129817482790e-09 + z * -1.13596475577881948265e-11)))));
        }

        public static void SinCos(double a, out double s, out double c)
        {
            double kf = Math.Floor(a * INV_PIO2 + 0.5);
            double r = (a - kf * PIO2_HI) - kf * PIO2_LO;
            double ks = KSin(r), kc = KCos(r);
            long k = (long)kf;
            switch ((int)(k & 3))
            {
                case 0: s = ks; c = kc; break;
                case 1: s = kc; c = -ks; break;
                case 2: s = -ks; c = -kc; break;
                default: s = -kc; c = ks; break;
            }
        }

        public static double Sin(double a) { SinCos(a, out double s, out _); return s; }
        public static double Cos(double a) { SinCos(a, out _, out double c); return c; }
        public static double Tan(double a) { SinCos(a, out double s, out double c); return s / c; }

        public static double Atan(double x)
        {
            double sign = 1.0;
            if (x < 0) { sign = -1.0; x = -x; }
            double y;
            if (x > 2.41421356237309504880) { y = HALF_PI; x = -1.0 / x; }
            else if (x > 0.66) { y = 0.78539816339744830962; x = (x - 1.0) / (x + 1.0); }
            else y = 0.0;
            double z = x * x;
            double p = ((((-8.750608600031904122785E-1 * z - 1.615753718733365076637E1) * z - 7.500855792314704667340E1) * z
                         - 1.228866684490136173410E2) * z - 6.485021904942025371773E1);
            double q = ((((z + 2.485846490142306297962E1) * z + 1.650270098316988542046E2) * z + 4.328810604912902668951E2) * z
                        + 4.853903996359136964868E2) * z + 1.945506571482613964425E2;
            z = z * p / q;
            z = x * z + x;
            return sign * (y + z);
        }

        public static double Atan2(double y, double x)
        {
            if (x > 0) return Atan(y / x);
            if (x < 0) return y >= 0 ? Atan(y / x) + PI : Atan(y / x) - PI;
            if (y > 0) return HALF_PI;
            if (y < 0) return -HALF_PI;
            return 0;
        }

        public static double Asin(double x)
        {
            if (x >= 1) return HALF_PI;
            if (x <= -1) return -HALF_PI;
            return Atan2(x, Math.Sqrt((1 - x) * (1 + x)));
        }

        public static double Acos(double x) { return HALF_PI - Asin(x); }

        public static double Exp(double x)
        {
            if (x < -700) return 0;
            if (x > 700) x = 700;
            double k = Math.Floor(x * 1.44269504088896340736 + 0.5);
            double r = (x - k * 6.93147180369123816490e-01) - k * 1.90821492927058770002e-10;
            // Taylor to 13th order on |r| <= ln2/2: error below 1e-17.
            double t = 1.0;
            for (int i = 13; i >= 1; i--) t = 1.0 + t * r / i;
            long bits = ((long)k + 1023L) << 52;
            return t * BitConverter.Int64BitsToDouble(bits);
        }

        public static double Log(double x)
        {
            if (x <= 0) return -700;
            long bits = BitConverter.DoubleToInt64Bits(x);
            int e = (int)((bits >> 52) & 0x7FF) - 1023;
            double m = BitConverter.Int64BitsToDouble((bits & 0xFFFFFFFFFFFFFL) | 0x3FF0000000000000L);
            if (m > 1.41421356237309504880) { m *= 0.5; e++; }
            double f = (m - 1) / (m + 1);
            double z = f * f;
            double s = 0;
            for (int i = 21; i >= 1; i -= 2) s = s * z + 1.0 / i;
            return 2 * f * s + e * 0.69314718055994530942;
        }

        public static double Pow(double x, double y) { return x <= 0 ? 0 : Exp(Log(x) * y); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double InvLerp(double a, double b, double v) { return a == b ? (v < a ? 0 : 1) : Clamp01((v - a) / (b - a)); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Remap(double v, double a, double b, double c, double d) { return c + (d - c) * InvLerp(a, b, v); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Frac(double v) { return v - Math.Floor(v); }
        public static double Smooth(double t) { t = Clamp01(t); return t * t * (3 - 2 * t); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Smoother(double t) { t = Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SmoothStep(double a, double b, double v) { return Smooth(InvLerp(a, b, v)); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Sq(double v) { return v * v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Sign(double v) { return v < 0 ? -1 : (v > 0 ? 1 : 0); }

        public static double MoveTowards(double a, double b, double maxDelta)
        {
            double d = b - a;
            if (d > maxDelta) return a + maxDelta;
            if (d < -maxDelta) return a - maxDelta;
            return b;
        }

        /// <summary>Fraction of the remaining error removed in dt for an exponential filter with the given rate (1/s).</summary>
        public static double Damp(double rate, double dt) { return 1.0 - Exp(-rate * dt); }

        public static double WrapPi(double a)
        {
            a = a - Math.Floor((a + PI) / TAU) * TAU;
            return a;
        }

        public static double WrapDeg(double a) { return a - Math.Floor((a + 180.0) / 360.0) * 360.0; }

        public static double DeltaAngle(double from, double to) { return WrapPi(to - from); }
    }

    /// <summary>Piecewise linear lookup table with ascending x. Used for every speed dependent handling curve.</summary>
    [Serializable]
    public sealed class Curve
    {
        public double[] X;
        public double[] Y;

        public Curve(params double[] xy)
        {
            int n = xy.Length / 2;
            X = new double[n];
            Y = new double[n];
            for (int i = 0; i < n; i++) { X[i] = xy[i * 2]; Y[i] = xy[i * 2 + 1]; }
        }

        public double Eval(double x)
        {
            int n = X.Length;
            if (x <= X[0]) return Y[0];
            for (int i = 1; i < n; i++)
            {
                if (x <= X[i])
                {
                    double t = (x - X[i - 1]) / (X[i] - X[i - 1]);
                    return Y[i - 1] + (Y[i] - Y[i - 1]) * t;
                }
            }
            return Y[n - 1];
        }

        public Curve Scaled(double k)
        {
            var c = new Curve();
            c.X = (double[])X.Clone();
            c.Y = new double[Y.Length];
            for (int i = 0; i < Y.Length; i++) c.Y[i] = Y[i] * k;
            return c;
        }
    }

    /// <summary>Small deterministic PRNG (xorshift*). Used for scenery and effects, never for the simulation.</summary>
    public sealed class Rng
    {
        private ulong _s;
        public Rng(int seed)
        {
            _s = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
            if (_s == 0) _s = 1;
            NextU(); NextU();
        }

        public uint NextU()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return (uint)((_s * 0x2545F4914F6CDD1DUL) >> 32);
        }

        public double Next() { return NextU() * (1.0 / 4294967296.0); }
        public float NextF() { return (float)Next(); }
        public double Range(double a, double b) { return a + (b - a) * Next(); }
        public float Range(float a, float b) { return a + (b - a) * NextF(); }
        public int Range(int a, int b) { return b <= a ? a : a + (int)(NextU() % (uint)(b - a)); }
        public bool Chance(double p) { return Next() < p; }
        public double Gauss()
        {
            double s = 0;
            for (int i = 0; i < 6; i++) s += Next();
            return (s - 3.0) * 1.41421356;
        }
    }
}
