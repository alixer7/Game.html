using System;
using Overcrest.Core;
using static Overcrest.Lab.Audio.Dsp;

namespace Overcrest.Lab.Audio
{
    /// <summary>
    /// The people in the stands. A few dozen voices speak, call and cheer one by one, thousands more are a murmur behind them,
    /// hands clap, and everything is heard through the space between the stands.
    /// </summary>
    public sealed class Crowd
    {
        readonly int _n; readonly Rng _r; readonly bool _loop; readonly double[] _l, _k;

        // First three resonances of a mouth that says ah, eh, oh, oo, ee, uh.
        static readonly double[][] Vowels = { new[] { 780, 1220, 2600.0 }, new[] { 560, 1780, 2500.0 }, new[] { 470, 880, 2500.0 }, new[] { 340, 780, 2300.0 }, new[] { 310, 2150, 2900.0 }, new[] { 620, 1200, 2450.0 } };

        Crowd(int n, int seed, bool loop) { _n = n; _r = new Rng(seed); _loop = loop; _l = new double[n]; _k = new double[n]; }

        void Put(int i, double v, double l, double k) { if (_loop) i = ((i % _n) + _n) % _n; else if (i >= _n || i < 0) return; _l[i] += v * l; _k[i] += v * k; }

        /// <summary>One open sound of a voice whose pitch runs f0 - f1 - f2 and whose mouth moves from one vowel to another.</summary>
        void Voice(double at, double length, double f0, double f1, double f2, int from, int to, double amp, double pan, double breath, double soft = 0.03)
        {
            int s = (int)(at * Rate), len = (int)(length * Rate); var w = new Wave { Phase = _r.Next() }; var a = new Svf(); var b = new Svf(); var c = new Svf(); double low = 0, shake = 4.5 + 1.5 * _r.Next(), turn = _r.Next() * Tau, size = f1 > 170 && f1 < 330 ? 1.12 : 1, l = Math.Cos((pan + 1) * Math.PI / 4), k = Math.Sin((pan + 1) * Math.PI / 4); var u0 = Vowels[from]; var u1 = Vowels[to];
            for (int i = 0; i < len; i++)
            {
                double t = i / (double)Rate, u = i / (double)len, f = (u < 0.35 ? Lerp(f0, f1, Smooth(u / 0.35)) : Lerp(f1, f2, Smooth((u - 0.35) / 0.65))) * (1 + 0.012 * Math.Sin(Tau * shake * t + turn)), m = Smooth(u * 1.4) * size, x = w.Saw(f) + breath * (_r.Next() * 2 - 1); low += (x - low) * 0.22;
                a.Run(low, Lerp(u0[0], u1[0], m), 7); b.Run(low, Lerp(u0[1], u1[1], m), 9); c.Run(low, Lerp(u0[2], u1[2], m), 9); double env = Math.Min(1, t / soft) * Smooth((1 - u) * length / 0.07);
                Put(s + i, amp * env * (a.Band + 0.55 * b.Band + 0.22 * c.Band), l, k);
            }
        }

        /// <summary>Somebody talking: phrases of a few syllables with a breath in between, for the whole length of the recording.</summary>
        void Talk(double amp)
        {
            double end = _n / (double)Rate, t = _r.Next() * 1.5, pan = _r.Range(-1.0, 1.0), f = _r.Chance(0.5) ? _r.Range(95, 150) : _r.Range(170, 260);
            while (t < end - 0.4) { int k = _r.Range(4, 13); double tune = _r.Range(0.95, 1.2); for (int i = 0; i < k && t < end - 0.3; i++) { double len = _r.Range(0.10, 0.24), p = f * tune * _r.Range(0.92, 1.12); Voice(t, len, p * 1.04, p, p * 0.94, _r.Range(0, 6), _r.Range(0, 6), amp * _r.Range(0.5, 1.0), pan, 0.12, 0.02); t += len + _r.Range(0.01, 0.06); tune *= 0.985; } t += _r.Range(0.3, 1.3); }
        }

        /// <summary>A shout: yeah, woo or oh, long and high.</summary>
        void Shout(double at, double amp, double length)
        {
            double f = _r.Chance(0.6) ? _r.Range(210, 330) : _r.Range(340, 560), pan = _r.Range(-1.0, 1.0); int kind = _r.Range(0, 3);
            if (kind == 0) Voice(at, length, f * 0.82, f * 1.05, f * 0.78, 1, 0, amp, pan, 0.25, 0.05); else if (kind == 1) Voice(at, length, f * 0.8, f * 1.45, f * 1.15, 3, 3, amp * 1.3, pan, 0.15, 0.07); else Voice(at, length, f * 0.95, f, f * 0.85, 0, 2, amp, pan, 0.25, 0.05);
        }

        /// <summary>Two hands. The palm decides the tone.</summary>
        void Clap(double at, double amp, double top)
        {
            int s = (int)(at * Rate); double f = _r.Range(750, 1.0 * top), pan = _r.Range(-1.0, 1.0), l = Math.Cos((pan + 1) * Math.PI / 4), k = Math.Sin((pan + 1) * Math.PI / 4), fall = _r.Range(0.0022, 0.0055); var q = Biquad.Pass(f, _r.Range(1.1, 2.4)); int len = (int)(fall * 7 * Rate);
            for (int i = 0; i < len; i++) { double t = i / (double)Rate; Put(s + i, amp * q.Run((_r.Next() * 2 - 1) * Math.Min(1, t / 0.0004) * Math.Exp(-t / fall)), l, k); }
        }

        /// <summary>A big drum on the far side.</summary>
        void Drum(double at, double amp) { int s = (int)(at * Rate); double p = 0; for (int i = 0; i < Rate / 2; i++) { double t = i / (double)Rate; p += Tau * (62 + 46 * Math.Exp(-t / 0.03)) / Rate; double v = amp * Math.Min(1, t / 0.002) * Math.Exp(-t / 0.11) * (Math.Sin(p) + 0.25 * (_r.Next() * 2 - 1) * Math.Exp(-t / 0.012)); Put(s + i, v, 0.8, 0.6); } }

        /// <summary>Everybody else: a murmur, or a roar when it is told to be one.</summary>
        void Many(double amp, double centre, Func<double, double> move)
        {
            int m = 1; while (m < _n) m <<= 1; for (int c = 0; c < 2; c++) { var x = Noise(m, _r, f => Hump(f, centre, 0.75) + 0.42 * Hump(f, centre * 2.3, 0.6) + 0.10 * Hump(f, centre * 5, 0.7)); for (int i = 0; i < _n; i++) { double v = x[i] * amp * move(i / (double)_n); if (c == 0) _l[i] += v; else _k[i] += v; } }
        }

        double[][] Space(double seconds, double damp, double wet)
        {
            var a = new Room(2.6, seconds, damp, 0.045); var o = new[] { new double[_n], new double[_n] }; for (int round = _loop ? 0 : 1; round < 2; round++) for (int i = 0; i < _n; i++) { a.Run((_l[i] + _k[i]) * 0.5, out double l, out double k); if (round == 1) { o[0][i] = _l[i] + l * wet; o[1][i] = _k[i] + k * wet; } } return o;
        }

        /// <summary>The stadium while a race is on, as a loop. Every theme has its own hour and mood.</summary>
        public static double[][] Stand(int theme, int n)
        {
            var c = new Crowd(n, 400 + theme, true); var r = c._r; double end = n / (double)Rate; int mood = theme - Theme.ArenaFirst;
            int talk = new[] { 64, 70, 46, 54 }[mood], shouts = new[] { 34, 12, 62, 20 }[mood], claps = new[] { 3600, 900, 4200, 2000 }[mood]; double murmur = new[] { 0.50, 0.55, 0.62, 0.50 }[mood], top = mood == 3 ? 1150 : 2300;
            for (int i = 0; i < talk; i++) c.Talk(0.16 * r.Range(0.4, 1.0)); double w0 = r.Next(), w1 = (w0 + 0.45 + 0.15 * r.Next()) % 1;
            // Cheering comes in two waves a round, clapping follows it.
            double Wave(double u) { double a = Math.Abs(Math.IEEERemainder(u - w0, 1)), b = Math.Abs(Math.IEEERemainder(u - w1, 1)); return Math.Exp(-a * a / 0.010) + 0.6 * Math.Exp(-b * b / 0.006); }
            for (int i = 0; i < shouts; i++) { double u = r.Next(); for (int k = 0; k < 6 && r.Next() > 0.25 + Wave(u); k++) u = r.Next(); c.Shout(u * end, 0.20 * r.Range(0.35, 1.0), r.Range(0.5, 1.5)); }
            for (int i = 0; i < claps; i++) { double u = r.Next(); for (int k = 0; k < 6 && r.Next() > 0.12 + Wave((u + 0.97) % 1); k++) u = r.Next(); c.Clap(u * end, 0.55 * r.Range(0.2, 1.0), top); }
            if (mood == 2) for (int bar = 0; bar < 6; bar++) foreach (double b in new[] { 0, 0.25, 0.5, 0.625, 0.75 }) c.Drum((bar + b) / 6 * end, 0.55 * (b == 0 ? 1 : 0.75));
            c.Many(murmur, 430, u => 0.55 + 0.45 * Wave(u)); c.Many(murmur * 0.7, 620, Wave); return c.Space(mood == 3 ? 1.9 : 2.6, mood == 3 ? 0.30 : 0.42, 1.1);
        }

        /// <summary>A roar of joy, for the end of a race.</summary>
        public static double[] Cheer()
        {
            int n = (int)(3.4 * Rate); var c = new Crowd(n, 477, false); var r = c._r; for (int i = 0; i < 64; i++) c.Shout(0.02 + 0.5 * r.Next() * r.Next() + (i % 5 == 0 ? r.Range(0.3, 1.2) : 0), 0.26 * r.Range(0.4, 1.0), r.Range(0.9, 2.0)); for (int i = 0; i < 2600; i++) { double t = 0.25 + 3.0 * r.Next(); c.Clap(t, 0.5 * r.Range(0.2, 1.0) * Smooth((3.4 - t) / 1.6), 2300); }
            double Rise(double u) => Smooth(u / 0.10) * Math.Pow(1 - u, 1.3); c.Many(1.5, 640, Rise); c.Many(0.8, 1150, Rise); var o = c.Space(2.2, 0.42, 1.0); var x = new double[n]; for (int i = 0; i < n; i++) x[i] = (o[0][i] + o[1][i]) * 0.5 * Smooth((n - i) / (0.8 * Rate)); return Scale(x, 0.80 / Peak(x));
        }
    }
}
