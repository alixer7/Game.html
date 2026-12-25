using System;
using Overcrest.Core;

namespace Overcrest.Lab.Audio
{
    /// <summary>Building blocks for sound: noise with a chosen spectrum, filters, oscillators, reverb. Everything can run in a circle, so loops have no seam.</summary>
    public static class Dsp
    {
        public const int Rate = 44100;
        public const double Tau = Math.PI * 2;

        public static double Db(double d) => Math.Pow(10, d / 20);
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        public static double Smooth(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
        public static double Pitch(double note) => 440 * Math.Pow(2, (note - 69) / 12);

        /// <summary>In-place FFT, length a power of two.</summary>
        public static void Fft(double[] re, double[] im, bool inverse)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
            for (int len = 2; len <= n; len <<= 1)
            {
                double a = Tau / len * (inverse ? 1 : -1); int half = len / 2; var c = new double[half]; var s = new double[half]; for (int k = 0; k < half; k++) { c[k] = Math.Cos(a * k); s[k] = Math.Sin(a * k); }
                for (int i = 0; i < n; i += len) for (int k = 0; k < half; k++) { int p = i + k, q = p + half; double x = re[q] * c[k] - im[q] * s[k], y = re[q] * s[k] + im[q] * c[k]; re[q] = re[p] - x; im[q] = im[p] - y; re[p] += x; im[p] += y; }
            }
            if (inverse) for (int i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
        }

        /// <summary>Noise whose spectrum follows a curve over the frequency in Hz, with an average level of 1. It repeats without a seam.</summary>
        public static double[] Noise(int n, Rng r, Func<double, double> curve)
        {
            if ((n & (n - 1)) != 0) throw new ArgumentException("length must be a power of two"); var re = new double[n]; var im = new double[n];
            for (int k = 1; k < n / 2; k++) { double f = k * (double)Rate / n, a = curve(f) * Math.Sqrt(-Math.Log(1 - r.Next() * 0.999999)), p = r.Next() * Tau; re[k] = a * Math.Cos(p); im[k] = a * Math.Sin(p); re[n - k] = re[k]; im[n - k] = -im[k]; }
            Fft(re, im, true); return Level(re, 1);
        }

        /// <summary>Slow random movement between 0 and 1 (averaging one half) that repeats without a seam.</summary>
        public static double[] Drift(int n, Rng r, double lowest, double highest) { var x = Noise(n, r, f => f >= lowest && f <= highest ? 1 / Math.Sqrt(f) : 0); for (int i = 0; i < n; i++) x[i] = 0.5 + 0.5 * Math.Tanh(x[i] * 0.8); return x; }

        /// <summary>A hump on a logarithmic frequency axis, width in octaves.</summary>
        public static double Hump(double f, double centre, double octaves) { double x = Math.Log2(f / centre) / octaves; return Math.Exp(-x * x); }
        public static double Band(double f, double low, double high, double order = 2) => 1 / Math.Sqrt((1 + Math.Pow(low / f, 2 * order)) * (1 + Math.Pow(f / high, 2 * order)));

        public static double Rms(double[] x) { double s = 0; foreach (double v in x) s += v * v; return Math.Sqrt(s / x.Length); }
        public static double Peak(double[] x) { double p = 0; foreach (double v in x) p = Math.Max(p, Math.Abs(v)); return p; }
        public static double[] Level(double[] x, double rms) { double k = rms / Math.Max(1e-12, Rms(x)); for (int i = 0; i < x.Length; i++) x[i] *= k; return x; }
        public static double[] Scale(double[] x, double k) { for (int i = 0; i < x.Length; i++) x[i] *= k; return x; }
        public static double[] Add(double[] a, double[] b, double k = 1) { for (int i = 0; i < b.Length && i < a.Length; i++) a[i] += b[i] * k; return a; }

        /// <summary>Adds a short decaying resonance, wrapping around the end.</summary>
        public static void Ping(double[] x, double at, double f, double decay, double amp, double phase = 0)
        {
            int n = x.Length, s = (int)at, len = (int)(decay * 7 * Rate); double w = Tau * f / Rate, d = Math.Exp(-1 / (decay * Rate)), e = amp; for (int i = 0; i < len; i++, e *= d) { double rise = Math.Min(1, (i + 1) / 6.0); x[(s + i) % n] += e * rise * Math.Sin(w * i + phase); }
        }

        /// <summary>Runs a filter twice around a loop and keeps the second round, so that its start knows its end.</summary>
        public static double[] Around(double[] x, Func<double, double> f) { var y = new double[x.Length]; foreach (double v in x) f(v); for (int i = 0; i < x.Length; i++) y[i] = f(x[i]); return y; }
        public static double[] Through(double[] x, Func<double, double> f) { var y = new double[x.Length]; for (int i = 0; i < x.Length; i++) y[i] = f(x[i]); return y; }
    }

    /// <summary>Second order filter, coefficients after Robert Bristow-Johnson.</summary>
    public sealed class Biquad
    {
        double _b0, _b1, _b2, _a1, _a2, _z1, _z2;
        Biquad Set(double b0, double b1, double b2, double a0, double a1, double a2) { _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0; return this; }
        static void Prepare(double f, double q, out double c, out double al) { double w = Dsp.Tau * Math.Min(f, Dsp.Rate * 0.48) / Dsp.Rate; c = Math.Cos(w); al = Math.Sin(w) / (2 * q); }
        public static Biquad Low(double f, double q = 0.707) { Prepare(f, q, out double c, out double a); return new Biquad().Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a); }
        public static Biquad High(double f, double q = 0.707) { Prepare(f, q, out double c, out double a); return new Biquad().Set((1 + c) / 2, -1 - c, (1 + c) / 2, 1 + a, -2 * c, 1 - a); }
        public static Biquad Pass(double f, double q) { Prepare(f, q, out double c, out double a); return new Biquad().Set(a, 0, -a, 1 + a, -2 * c, 1 - a); }
        public static Biquad Peak(double f, double q, double db) { Prepare(f, q, out double c, out double a); double g = Math.Pow(10, db / 40); return new Biquad().Set(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g); }
        public static Biquad Shelf(double f, double db)
        {
            Prepare(f, 0.707, out double c, out double a); double g = Math.Pow(10, db / 40), r = 2 * Math.Sqrt(g) * a; return new Biquad().Set(g * (g + 1 + (g - 1) * c + r), -2 * g * (g - 1 + (g + 1) * c), g * (g + 1 + (g - 1) * c - r), g + 1 - (g - 1) * c + r, 2 * (g - 1 - (g + 1) * c), g + 1 - (g - 1) * c - r);
        }
        public double Run(double x) { double y = _b0 * x + _z1; _z1 = _b1 * x - _a1 * y + _z2; _z2 = _b2 * x - _a2 * y; return y; }
    }

    /// <summary>State variable filter whose frequency may move with every sample.</summary>
    public struct Svf
    {
        double _a, _b;
        public double Low, Band, High;
        public double Run(double x, double f, double q) { double g = Math.Tan(Math.PI * Math.Min(f, 20000) / Dsp.Rate), k = 1 / q, h = 1 / (1 + g * (g + k)); High = (x - (g + k) * _a - _b) * h; Band = g * High + _a; _a = g * High + Band; Low = g * Band + _b; _b = g * Band + Low; return Low; }
    }

    /// <summary>Saw and square waves without the hiss of plain digital ones.</summary>
    public struct Wave
    {
        public double Phase;
        static double Blep(double t, double d) { if (t < d) { t /= d; return t + t - t * t - 1; } if (t > 1 - d) { t = (t - 1) / d; return t * t + t + t + 1; } return 0; }
        public double Saw(double f) { double d = f / Dsp.Rate; Phase += d; if (Phase >= 1) Phase -= 1; return 2 * Phase - 1 - Blep(Phase, d); }
        public double Pulse(double f, double width) { double d = f / Dsp.Rate; Phase += d; if (Phase >= 1) Phase -= 1; double t = Phase + 1 - width; if (t >= 1) t -= 1; return (Phase < width ? 1 : -1) + Blep(Phase, d) - Blep(t, d) + 1 - 2 * width; }
    }

    /// <summary>A room: eight delay lines that feed each other through a Householder matrix.</summary>
    public sealed class Room
    {
        static readonly int[] Lengths = { 1493, 1787, 2131, 2503, 2939, 3391, 3907, 4481 };
        readonly double[][] _line = new double[8][]; readonly double[] _low = new double[8], _gain = new double[8]; readonly double _damp; int _t; readonly double[] _pre; int _p;
        public Room(double size, double seconds, double damp, double preDelay)
        {
            _damp = damp; _pre = new double[Math.Max(1, (int)(preDelay * Dsp.Rate))]; for (int i = 0; i < 8; i++) { _line[i] = new double[Math.Max(16, (int)(Lengths[i] * size))]; _gain[i] = Math.Pow(10, -3.0 * _line[i].Length / (seconds * Dsp.Rate)); }
        }
        public void Run(double x, out double left, out double right)
        {
            double y = _pre[_p]; _pre[_p] = x; _p = (_p + 1) % _pre.Length; double sum = 0; left = right = 0; Span<double> o = stackalloc double[8];
            for (int i = 0; i < 8; i++) { double v = _line[i][_t % _line[i].Length]; _low[i] += (v - _low[i]) * _damp; o[i] = _low[i] * _gain[i]; sum += o[i]; if ((i & 1) == 0) left += (i & 2) == 0 ? o[i] : -o[i]; else right += (i & 2) == 0 ? o[i] : -o[i]; }
            for (int i = 0; i < 8; i++) _line[i][_t % _line[i].Length] = y + o[i] - sum * 0.25; _t++; if (_t == int.MaxValue) _t = 0; left *= 0.5; right *= 0.5;
        }
    }
}
