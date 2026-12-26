using System;
using System.Collections.Generic;
using Overcrest.Core;
using static Overcrest.Lab.Audio.Dsp;

namespace Overcrest.Lab.Audio
{
    /// <summary>Every sound of the car, the ground, the places and the screens, computed from nothing.</summary>
    public static class Effects
    {
        const int Short = 1 << 17, Long = 1 << 18, Place = 1 << 19;

        // ---------------------------------------------------------------- engine

        const double RedLine = 9000;

        /// <summary>
        /// A flat-plane V8 at a steady speed. Each cylinder sends a pressure pulse into the pipe of its bank, the pipes ring,
        /// the end of the exhaust rounds the peaks off, and the intake adds air. No two strokes are quite the same.
        /// </summary>
        public static double[] Engine(double share, int seed, double seconds = 3)
        {
            var r = new Rng(seed); double cycle = RedLine * share / 120, fire = cycle * 8; int cycles = (int)Math.Round(cycle * seconds), n = (int)Math.Round(Rate * cycles / cycle); double per = n / (double)cycles; double hot = Clamp01((share - 0.25) / 0.7);
            var bank = new[] { new double[n], new double[n] }; var intake = new double[n]; var strength = new double[8]; for (int i = 0; i < 8; i++) strength[i] = 1 + (r.Next() - 0.5) * 0.34;
            double fall = 0.00034 + 0.075 / fire, rise = 0.00007 + 0.010 / fire; double wander = r.Next() * Tau;
            for (int c = 0; c < cycles; c++) for (int k = 0; k < 8; k++)
            {
                double sway = 0.004 * Math.Sin(Tau * 3 * c / cycles + wander) * per, at = (c + k / 8.0) * per + sway + (r.Next() - 0.5) * 0.010 * per / 8 + n, amp = strength[k] * (1 + (r.Next() - 0.5) * 0.16); int s = (int)Math.Ceiling(at), len = (int)(fall * 9 * Rate); var x = bank[k & 1];
                for (int i = 0; i < len; i++) { double t = (s + i - at) / Rate; x[(s + i) % n] += amp * (Math.Exp(-t / fall) - Math.Exp(-t / rise)); }
                // the valve that opens a little later draws air
                double open = at + per / 8 * 0.45; int si = (int)open, li = (int)(per / 8 * 1.3); for (int i = 0; i < li; i++) { double u = i / (double)li; intake[(si + i) % n] += Math.Sin(Math.PI * u) * Math.Sin(Math.PI * u) * amp; }
            }
            var sum = new double[n];
            for (int b = 0; b < 2; b++)
            {
                int d1 = b == 0 ? 158 : 141, d2 = b == 0 ? 67 : 61; var l1 = new double[d1]; var l2 = new double[d2]; int p1 = 0, p2 = 0; double lp1 = 0, lp2 = 0, dc = 0;
                Func<double, double> pipe = v => { dc += (v - dc) * 0.0012; v -= dc; double a = l1[p1]; lp1 += (a - lp1) * 0.42; double y = v - 0.62 * lp1; l1[p1] = y; p1 = (p1 + 1) % d1; double c = l2[p2]; lp2 += (c - lp2) * 0.55; double z = y - 0.38 * lp2; l2[p2] = z; p2 = (p2 + 1) % d2; return z; };
                Add(sum, Around(bank[b], pipe), b == 0 ? 1 : 0.74);
            }
            Level(sum, 0.42 + 0.10 * hot); for (int i = 0; i < n; i++) { double v = sum[i] + 0.16; sum[i] = Math.Tanh(v * (2.3 - 0.6 * hot)); }
            // air through the throttle: hiss that breathes with the strokes
            double na = 0, nb = 0; var air = new double[n]; Func<double, double> hiss = v => { double w = r.Next() * 2 - 1; na += (w - na) * 0.34; nb += (na - nb) * 0.030; return (na - nb) * v; }; air = Level(Around(intake, hiss), 1);
            var tone = Level(sum, 1); for (int i = 0; i < n; i++) tone[i] += air[i] * (0.10 + 0.10 * hot);
            var chain = new[] { Biquad.High(48), Biquad.Peak(300, 0.8, 1.5 + 4 * hot), Biquad.Peak(620, 1.1, 3.5), Biquad.Peak(1250, 1.2, 4 - 4.5 * hot), Biquad.Peak(2600, 1.1, 6), Biquad.Shelf(5600, -5), Biquad.Low(9500) };
            return Around(tone, v => { foreach (var f in chain) v = f.Run(v); return v; });
        }

        /// <summary>Gears and generator: a cluster of clean tones with the ripple of the shaft.</summary>
        public static double[] Whine()
        {
            int n = Short; var x = new double[n]; double Fit(double f) => Math.Round(f * n / Rate) * Rate / n; double[] part = { 1, 2, 3, 4.03, 5.5, 7.02 }, amp = { 0.55, 1, 0.42, 0.24, 0.16, 0.07 }; double shaft = Fit(41);
            for (int k = 0; k < part.Length; k++) { double f = Fit(610 * part[k]), g = Fit(610 * part[k] * 1.0035); for (int i = 0; i < n; i++) { double t = i / (double)Rate, w = 1 + 0.16 * Math.Sin(Tau * shaft * t + k); x[i] += amp[k] * w * (Math.Sin(Tau * f * t + k * 1.7) + 0.6 * Math.Sin(Tau * g * t + k * 0.6)); } }
            return x;
        }

        // ---------------------------------------------------------------- wind and ground

        public static double[] Wind() { var r = new Rng(11); int n = Long; var low = Noise(n, r, f => Band(f, 45, 420) / Math.Pow(f, 0.55)); var mid = Noise(n, r, f => Hump(f, 720, 1.1)); var high = Noise(n, r, f => Band(f, 1800, 6500)); var a = Drift(n, r, 0.3, 4); var b = Drift(n, r, 0.5, 7); var x = new double[n]; for (int i = 0; i < n; i++) x[i] = low[i] * (0.75 + 0.4 * a[i]) + mid[i] * (0.32 + 0.5 * b[i]) + high[i] * 0.13 * (0.6 + 0.8 * a[i]); return x; }

        /// <summary>Rubber that sticks and slips: a few unsteady tones over the scrub of the tread.</summary>
        public static double[] Squeal()
        {
            var r = new Rng(12); int n = Short; var x = new double[n]; var scrub = Noise(n, r, f => Hump(f, 1150, 0.9) + 0.35 * Band(f, 200, 700)); double[] f0 = { 645, 872, 1090, 1322 }, amp = { 0.8, 1, 0.7, 0.4 };
            for (int k = 0; k < 4; k++) { var bend = Noise(n, r, f => f < 45 ? 1 / (1 + f / 9) : 0); var loud = Drift(n, r, 2, 38); double f = Math.Round(f0[k] * n / Rate), p = r.Next() * Tau; double phase = p; for (int i = 0; i < n; i++) { phase += Tau * (f / n + bend[i] * 0.022 * f0[k] / Rate); double w = Math.Sin(phase) + 0.45 * Math.Sin(2 * phase + 0.7) + 0.22 * Math.Sin(3 * phase + 1.9); x[i] += amp[k] * w * (0.15 + loud[i] * loud[i] * 1.5); } }
            Level(x, 1); for (int i = 0; i < n; i++) x[i] += scrub[i] * 0.62; return x;
        }

        static void Grains(double[] x, Rng r, double perSecond, double low, double high, double shortest, double longest, double amp) { int count = (int)(perSecond * x.Length / Rate); for (int i = 0; i < count; i++) { double u = r.Next(), a = amp * Math.Pow(r.Next(), 3.2) * 3; Ping(x, r.Next() * x.Length, low * Math.Pow(high / low, u), Lerp(longest, shortest, u) * (0.6 + 0.8 * r.Next()), a, r.Next() * Tau); } }

        public static double[] Gravel() { var r = new Rng(13); int n = Short; var x = new double[n]; Grains(x, r, 1500, 520, 5200, 0.0006, 0.0030, 1); Level(x, 1); var low = Noise(n, r, f => Band(f, 40, 210)); var mid = Noise(n, r, f => Band(f, 300, 2600) / Math.Pow(f, 0.4)); var a = Drift(n, r, 3, 25); for (int i = 0; i < n; i++) x[i] = x[i] * 0.85 + low[i] * (0.45 + 0.5 * a[i]) + mid[i] * 0.40; return x; }
        public static double[] Powder() { var r = new Rng(14); int n = Short; var x = new double[n]; Grains(x, r, 420, 260, 1500, 0.002, 0.007, 1); Level(x, 0.55); var soft = Noise(n, r, f => Band(f, 180, 1900) / Math.Pow(f, 0.35)); var hiss = Noise(n, r, f => Band(f, 3000, 8000)); var a = Drift(n, r, 2, 18); for (int i = 0; i < n; i++) x[i] += soft[i] * (0.55 + 0.7 * a[i]) + hiss[i] * 0.16 * a[i]; return x; }
        public static double[] Water() { var r = new Rng(15); int n = Short; var x = new double[n]; Grains(x, r, 260, 900, 3800, 0.002, 0.006, 1); Level(x, 0.28); var spray = Noise(n, r, f => Band(f, 900, 9000) / Math.Pow(f, 0.25)); var low = Noise(n, r, f => Band(f, 90, 500)); var a = Drift(n, r, 1.5, 14); for (int i = 0; i < n; i++) x[i] += spray[i] * (0.55 + 0.6 * a[i]) + low[i] * 0.35; return x; }

        /// <summary>Bodywork along a wall: a noisy push into many stiff resonances that do not belong together.</summary>
        public static double[] Scrape()
        {
            var r = new Rng(16); int n = Short; var push = Noise(n, r, f => Band(f, 300, 9000)); var rough = Drift(n, r, 12, 90); for (int i = 0; i < n; i++) push[i] *= 0.2 + 1.6 * rough[i] * rough[i];
            var x = new double[n]; for (int k = 0; k < 16; k++) { double f = 480 * Math.Pow(14, k / 15.0) * (0.94 + 0.12 * r.Next()); var b = Biquad.Pass(f, 16 + 20 * r.Next()); Add(x, Level(Around(push, b.Run), 1), (0.5 + r.Next()) / (1 + k * 0.10)); }
            Level(x, 1); var grind = Noise(n, r, f => Band(f, 120, 1400) / Math.Pow(f, 0.3)); for (int i = 0; i < n; i++) x[i] = Math.Tanh((x[i] * 0.75 + push[i] * 0.45 + grind[i] * (0.3 + 0.6 * rough[i])) * 0.8); return x;
        }

        /// <summary>The afterburner: a deep roar whose pressure peaks crackle.</summary>
        public static double[] Flame() { var r = new Rng(17); int n = Short; var x = Noise(n, r, f => Band(f, 38, 260) + 0.30 * Band(f, 260, 1500)); var hiss = Noise(n, r, f => Band(f, 1500, 7000) / Math.Pow(f, 0.3)); var a = Drift(n, r, 4, 30); for (int i = 0; i < n; i++) { double v = x[i] * (0.85 + 0.35 * a[i]); v = Math.Tanh(v * 0.9 + 0.25 * v * v); x[i] = v + hiss[i] * 0.17 * (0.5 + Math.Max(0, v)); } var hp = Biquad.High(34); return Around(x, hp.Run); }

        // ---------------------------------------------------------------- places, in stereo

        /// <summary>The stands, and a little of the air above them: wind in winter, crickets when the sun is low.</summary>
        static double[][] Stadium(int theme)
        {
            int n = Place; var o = Crowd.Stand(theme, n); double k = 1 / Math.Max(Rms(o[0]), Rms(o[1])); foreach (var c in o) Scale(c, k); var r = new Rng(700 + theme); var slow = Drift(n, r, 0.08, 0.5);
            for (int c = 0; c < 2; c++) { var x = Noise(n, r, f => theme == 9 ? Band(f, 70, 420) + 0.5 * Hump(f, 620, 0.3) : Band(f, 60, 700) / Math.Pow(f, 0.5)); for (int i = 0; i < n; i++) o[c][i] += x[i] * (theme == 9 ? 0.45 : 0.22) * (0.4 + 0.6 * slow[i]); }
            if (theme == 7) for (int c = 0; c < 2; c++) { var x = Noise(n, r, f => Hump(f, 4600 * (1 + 0.03 * c), 0.05)); double beat = Math.Round(19 * n / (double)Rate); for (int i = 0; i < n; i++) { double p = Math.Max(0, Math.Sin(Tau * beat * i / n + c)); o[c][i] += x[i] * p * p * 0.05; } }
            return o;
        }

        public static double[][] Ambience(int theme)
        {
            if (theme >= Theme.ArenaFirst) return Stadium(theme);
            var r = new Rng(100 + theme); int n = Place; double seconds = n / (double)Rate; var o = new[] { new double[n], new double[n] };
            // the same slow movement on both sides, different noise
            void Layer(Func<double, double> curve, double level, double[] move, double least = 0.2) { for (int c = 0; c < 2; c++) { var x = Noise(n, r, curve); for (int i = 0; i < n; i++) o[c][i] += x[i] * level * (least + (1 - least) * (move == null ? 1 : move[i])); } }
            void Place2(double[] x, double pan, double level) { double l = Math.Cos((pan + 1) * Math.PI / 4), k = Math.Sin((pan + 1) * Math.PI / 4); Add(o[0], x, l * level); Add(o[1], x, k * level); }
            void Birds(int count, double low, double high, double level) { for (int b = 0; b < count; b++) { var x = new double[n]; double at = r.Next() * n, f = Lerp(low, high, r.Next()), gap = 0.09 + r.Next() * 0.12, turn = r.Next() < 0.5 ? 1 : -1; int notes = 2 + (int)(r.Next() * 4); for (int k = 0; k < notes; k++) { int len = (int)(Rate * (0.05 + r.Next() * 0.07)), s = (int)(at + k * gap * Rate); double ph = 0, f1 = f * (1 + 0.10 * (r.Next() - 0.5)); for (int i = 0; i < len; i++) { double u = i / (double)len, env = Math.Sin(Math.PI * u); ph += Tau * f1 * (1 + turn * 0.16 * (u - 0.5) + 0.02 * Math.Sin(Tau * u * 5)) / Rate; x[(s + i) % n] += env * env * Math.Sin(ph); } } Place2(x, r.Next() * 1.6 - 0.8, level * (0.4 + 0.6 * r.Next())); } }
            void Insects(double f, double rate, double level) { var a = Drift(n, r, 0.1, 0.5); double cyc = Math.Round(rate * seconds); for (int c = 0; c < 2; c++) { var x = Noise(n, r, q => Hump(q, f * (1 + 0.03 * c), 0.045)); for (int i = 0; i < n; i++) { double p = Math.Max(0, Math.Sin(Tau * cyc * i / n + c)); o[c][i] += x[i] * p * p * a[i] * level; } } }
            double[] Swell(double count, double shift) { var x = new double[n]; for (int i = 0; i < n; i++) { double u = (count * i / n + shift) % 1; x[i] = u < 0.28 ? Smooth(u / 0.28) : Math.Pow(1 - (u - 0.28) / 0.72, 1.7); } return x; }
            var slow = Drift(n, r, 0.08, 0.45); var other = Drift(n, r, 0.08, 0.6); var quick = Drift(n, r, 0.3, 2.2);
            switch (theme)
            {
                case 0: Layer(f => Band(f, 90, 900) / Math.Pow(f, 0.5), 0.9, Swell(2, 0.1), 0.12); Layer(f => Band(f, 900, 5200) / Math.Pow(f, 0.4), 0.42, Swell(2, 0.04), 0.04); Layer(f => Band(f, 70, 480), 0.35, slow); Birds(5, 2600, 4300, 0.16); Insects(4700, 21, 0.10); break;
                case 1: Layer(f => Band(f, 60, 380) / Math.Pow(f, 0.3), 0.8, slow); Layer(f => Hump(f, 420, 0.5), 0.35, other, 0.02); Layer(f => Hump(f, 760, 0.35), 0.16, quick, 0); Insects(5600, 47, 0.16); break;
                case 2: Layer(f => Band(f, 80, 500) / Math.Pow(f, 0.3), 0.8, slow); Layer(f => Hump(f, 560, 0.16), 0.34, other, 0); Layer(f => Hump(f, 910, 0.12), 0.20, quick, 0); Layer(f => Hump(f, 1330, 0.10), 0.10, slow, 0); Layer(f => Band(f, 3000, 9000), 0.10, quick); break;
                case 3:
                    Layer(f => Band(f, 50, 260) / Math.Pow(f, 0.2), 0.8, slow, 0.6); Layer(f => Band(f, 260, 1400) / Math.Pow(f, 0.6), 0.30, other, 0.4); Layer(f => Hump(f, 520, 0.6), 0.28, quick, 0);
                    foreach (var (f, a) in new[] { (100.0, 0.05), (150.0, 0.03), (200.0, 0.02) }) { double c = Math.Round(f * seconds); for (int i = 0; i < n; i++) { double v = a * Math.Sin(Tau * c * i / n); o[0][i] += v; o[1][i] += v; } }
                    { var x = new double[n]; int s = (int)(n * 0.46), len = (int)(Rate * 2.6); for (int i = 0; i < len; i++) { double u = i / (double)len, t = i / (double)Rate, env = Smooth(u / 0.12) * Smooth((1 - u) / 0.35), v = 0; for (int h = 1; h < 7; h++) v += (Math.Sin(Tau * 98 * h * t) + 0.8 * Math.Sin(Tau * 123.4 * h * t)) / (h * h); x[s + i] = env * v; } Place2(x, -0.45, 0.11); }
                    break;
                case 4: Layer(f => Band(f, 70, 520) / Math.Pow(f, 0.4), 0.9, slow); Layer(f => Hump(f, 640, 0.7), 0.40, other, 0.1); Layer(f => Band(f, 1600, 7000) / Math.Pow(f, 0.5), 0.17, quick); break;
                default: Layer(f => Band(f, 55, 300) / Math.Pow(f, 0.2), 0.8, slow, 0.55); Layer(f => Band(f, 300, 1800) / Math.Pow(f, 0.7), 0.34, other, 0.25); Insects(4300, 17, 0.14); Insects(5100, 29, 0.07); break;
            }
            return o;
        }

        // ---------------------------------------------------------------- single sounds

        sealed class Sheet
        {
            public readonly double[] X; public readonly Rng R; public Sheet(double seconds, int seed) { X = new double[(int)(seconds * Rate)]; R = new Rng(seed); }
            int At(double t) => (int)(t * Rate);

            /// <summary>A tone that may glide, with harmonics that fade faster the higher they are.</summary>
            public Sheet Tone(double at, double f0, double f1, double attack, double decay, double amp, double glide = 0.05, params double[] parts)
            {
                if (parts.Length == 0) parts = new[] { 1.0 }; int s = At(at); double p = 0; for (int i = s; i < X.Length; i++) { double t = (i - s) / (double)Rate, f = f1 + (f0 - f1) * Math.Exp(-t / glide); p += Tau * f / Rate; double v = 0; for (int k = 0; k < parts.Length; k++) v += parts[k] * Math.Sin(p * (k + 1)) * Math.Exp(-t * k * 0.55 / decay); X[i] += amp * v * Math.Min(1, t / attack) * Math.Exp(-t / decay); }
                return this;
            }

            /// <summary>A struck bell: one tone bent by another, the bend dying away first.</summary>
            public Sheet Bell(double at, double f, double decay, double amp, double ratio = 3.5, double bend = 2.2) { int s = At(at); for (int i = s; i < X.Length; i++) { double t = (i - s) / (double)Rate, m = bend * Math.Exp(-t / (decay * 0.35)) * Math.Sin(Tau * f * ratio * t); X[i] += amp * Math.Min(1, t / 0.0015) * Math.Exp(-t / decay) * (Math.Sin(Tau * f * t + m) + 0.28 * Math.Sin(Tau * f * 2.001 * t) * Math.Exp(-t / (decay * 0.5))); } return this; }

            /// <summary>Noise through a band that moves from one frequency to another.</summary>
            public Sheet Air(double at, double length, double f0, double f1, double q, double amp, Func<double, double> env) { int s = At(at), len = At(length); var f = new Svf(); for (int i = 0; i < len && s + i < X.Length; i++) { double u = i / (double)len; f.Run(R.Next() * 2 - 1, f0 * Math.Pow(f1 / f0, u), q); X[s + i] += amp * f.Band * env(u); } return this; }
            public Sheet Burst(double at, double decay, double low, double high, double amp) { int s = At(at); var h = Biquad.High(low); var l = Biquad.Low(high); for (int i = s; i < X.Length; i++) { double t = (i - s) / (double)Rate, e = Math.Min(1, t / 0.0008) * Math.Exp(-t / decay); if (e < 1e-5 && t > decay) break; X[i] += amp * e * l.Run(h.Run(R.Next() * 2 - 1)); } return this; }
            public Sheet Metal(double at, int count, double low, double high, double decay, double amp) { for (int k = 0; k < count; k++) { double f = low * Math.Pow(high / low, R.Next()), d = decay * Math.Pow(low / f, 0.5) * (0.5 + R.Next()), a = amp * (0.4 + 0.6 * R.Next()), p = R.Next() * Tau; int s = At(at + R.Next() * 0.004); for (int i = s; i < X.Length; i++) { double t = (i - s) / (double)Rate; double e = Math.Exp(-t / d); if (e < 1e-4) break; X[i] += a * e * Math.Min(1, t / 0.0007) * Math.Sin(Tau * f * t + p); } } return this; }
            public Sheet Debris(double at, double length, double rate, double low, double high, double amp) { int c = (int)(rate * length); for (int k = 0; k < c; k++) { double u = Math.Pow(R.Next(), 1.6); int s = At(at + u * length); double f = low * Math.Pow(high / low, R.Next()), d = 0.0015 + 0.005 * R.Next(), a = amp * Math.Pow(R.Next(), 2) * (1 - u); for (int i = s; i < X.Length && i < s + d * 7 * Rate; i++) { double t = (i - s) / (double)Rate; X[i] += a * Math.Exp(-t / d) * Math.Sin(Tau * f * t); } } return this; }
            public Sheet Saw(double at, double f0, double f1, double length, double cut0, double cut1, double amp) { int s = At(at), len = At(length); var w = new[] { new Wave(), new Wave { Phase = 0.3 }, new Wave { Phase = 0.6 } }; var f = new Svf(); for (int i = 0; i < len && s + i < X.Length; i++) { double u = i / (double)len, q = f0 * Math.Pow(f1 / f0, u), v = w[0].Saw(q) + w[1].Saw(q * 1.007) + w[2].Saw(q * 0.994); X[s + i] += amp * f.Run(v, cut0 * Math.Pow(cut1 / cut0, u), 0.9) * Smooth(u / 0.04) * Smooth((1 - u) / 0.45); } return this; }
            public Sheet Shape(double drive) { for (int i = 0; i < X.Length; i++) X[i] = Math.Tanh(X[i] * drive) / Math.Tanh(drive); return this; }
            public Sheet Space(double size, double seconds, double wet) { var room = new Room(size, seconds, 0.45, 0.006); for (int i = 0; i < X.Length; i++) { room.Run(X[i], out double l, out double r); X[i] += (l + r) * 0.5 * wet; } return this; }
            public double[] Done(double peak) { int n = X.Length, fade = Math.Min(n / 4, At(0.03)); for (int i = 0; i < fade; i++) X[n - 1 - i] *= i / (double)fade; for (int i = 0; i < 12; i++) X[i] *= i / 12.0; return Scale(X, peak / Peak(X)); }
        }

        static Sheet New(double seconds, int seed) => new Sheet(seconds, seed);
        const double D5 = 587.33, F5 = 698.46, A4 = 440, A5 = 880, C6 = 1046.5, D6 = 1174.66, F6 = 1396.9, A6 = 1760, D7 = 2349.3;

        public static double[] Hit(Hit h)
        {
            switch (h)
            {
                case Core.Hit.Beep: return New(0.34, 1).Tone(0, A4, A4, 0.002, 0.075, 1, 0.05, 1, 0.30, 0.22, 0.08).Tone(0, A4 / 2, A4 / 2, 0.002, 0.06, 0.4).Space(0.5, 0.5, 0.25).Done(0.62);
                case Core.Hit.Go: return New(0.95, 2).Tone(0, A5, A5, 0.002, 0.22, 1, 0.05, 1, 0.32, 0.18, 0.08).Tone(0, D6, D6, 0.002, 0.20, 0.55, 0.05, 1, 0.2).Tone(0, A4, A4, 0.002, 0.16, 0.5).Burst(0, 0.03, 1500, 9000, 0.25).Space(0.7, 0.9, 0.35).Done(0.72);
                case Core.Hit.Checkpoint: return New(0.85, 3).Bell(0, D5 * 2, 0.16, 0.8, 2, 1.3).Bell(0.075, A5 * 2, 0.26, 1, 2, 1.4).Tone(0, D5, D5, 0.002, 0.10, 0.4).Tone(0.075, A5, A5, 0.002, 0.16, 0.45).Space(0.6, 0.8, 0.30).Done(0.66);
                case Core.Hit.CheckpointLate: return New(0.75, 4).Bell(0, A5, 0.14, 0.8, 1, 0.9).Bell(0.085, F5, 0.24, 1, 1, 0.9).Tone(0.085, F5 / 2, F5 / 2, 0.003, 0.14, 0.5).Space(0.6, 0.7, 0.28).Done(0.58);
                case Core.Hit.Finish:
                    { var s = New(2.4, 5); double[] chord = { F5 / 2, A4, C6 / 2, F5, A5, C6, F6 }; for (int i = 0; i < chord.Length; i++) s.Bell(i * 0.045, chord[i], 0.75, 0.55, 2, 1.6).Tone(i * 0.045, chord[i], chord[i], 0.01, 0.6, 0.25, 0.05, 1, 0.4, 0.2); return s.Tone(0, 110, 55, 0.002, 0.24, 0.9, 0.04).Burst(0, 0.22, 3000, 12000, 0.35).Air(0, 1.4, 5000, 9000, 0.8, 0.25, u => (1 - u) * (1 - u)).Space(1.1, 2.0, 0.55).Shape(1.2).Done(0.66); }
                case Core.Hit.Medal:
                    { var s = New(2.1, 6); double[] f = { D6, F6, A6, D7 }; for (int i = 0; i < 4; i++) s.Bell(0.10 + i * 0.07, f[i], 0.55, 0.8 - i * 0.1, 3.5, 1.5); for (int i = 0; i < 16; i++) s.Bell(0.35 + s.R.Next() * 0.8, f[(int)(s.R.Next() * 3.99)] * 2, 0.10, 0.10 * s.R.Next(), 2, 0.6); return s.Metal(0.10, 8, 2200, 7800, 0.35, 0.05).Space(0.9, 1.6, 0.5).Done(0.70); }
                case Core.Hit.Record:
                    { var s = New(1.9, 7); double[] f = { D5, F5, A5, D6, A6 }; for (int i = 0; i < f.Length; i++) s.Saw(i * 0.085, f[i], f[i], i == 4 ? 0.8 : 0.22, 4200, 700, 0.35).Bell(i * 0.085, f[i], 0.30, 0.5, 2, 1.2); return s.Space(0.9, 1.4, 0.45).Done(0.74); }
                case Core.Hit.Knock: return New(0.42, 8).Tone(0, 260, 105, 0.001, 0.040, 0.55, 0.015).Burst(0, 0.020, 350, 2800, 2.4).Metal(0.002, 9, 420, 2600, 0.030, 0.22).Debris(0.02, 0.18, 110, 900, 4200, 0.30).Shape(1.6).Space(0.35, 0.35, 0.18).Done(0.82);
                case Core.Hit.Crash: return New(1.35, 9).Tone(0, 190, 58, 0.001, 0.13, 0.85, 0.03).Burst(0, 0.050, 300, 6500, 3.0).Burst(0.01, 0.20, 500, 3600, 1.1).Metal(0, 20, 480, 5600, 0.17, 0.20).Debris(0.05, 0.9, 190, 900, 7000, 0.50).Shape(1.9).Space(0.8, 0.9, 0.3).Done(0.95);
                case Core.Hit.Land: return New(0.55, 10).Tone(0, 170, 62, 0.002, 0.070, 0.75, 0.03).Burst(0, 0.032, 220, 1700, 2.4).Air(0.010, 0.13, 1900, 900, 1.2, 1.1, u => (1 - u) * (1 - u)).Debris(0.03, 0.2, 70, 600, 3000, 0.22).Shape(1.5).Space(0.35, 0.3, 0.12).Done(0.88);
                case Core.Hit.Shift: return New(0.26, 11).Burst(0, 0.010, 700, 5200, 2.0).Tone(0, 300, 140, 0.001, 0.024, 0.55, 0.012).Metal(0, 6, 1100, 4200, 0.014, 0.24).Burst(0.034, 0.026, 260, 2100, 1.7).Shape(1.4).Done(0.70);
                case Core.Hit.Boost: return New(1.15, 12).Air(0, 0.95, 420, 5200, 1.2, 1.9, u => Smooth(u / 0.06) * Math.Pow(1 - u, 1.4)).Saw(0, 110, 440, 0.75, 700, 5200, 0.30).Tone(0, 170, 58, 0.002, 0.12, 0.8, 0.04).Burst(0, 0.025, 1200, 7000, 0.6).Shape(1.3).Space(0.7, 0.7, 0.22).Done(0.86);
                case Core.Hit.Super: return New(1.75, 13).Air(0, 1.5, 260, 6400, 1.1, 2.0, u => Smooth(u / 0.05) * Math.Pow(1 - u, 1.2)).Air(0.05, 1.2, 900, 9000, 1.6, 1.2, u => Smooth(u / 0.1) * (1 - u) * (1 - u)).Saw(0, 69, 554, 1.15, 420, 5200, 0.30).Saw(0.03, 104, 831, 1.05, 620, 6000, 0.22).Tone(0, 180, 46, 0.002, 0.22, 1.1, 0.05).Burst(0, 0.04, 900, 8000, 0.8).Shape(1.6).Space(0.9, 1.0, 0.28).Done(0.94);
                case Core.Hit.Respawn: return New(0.80, 14).Air(0, 0.26, 700, 5200, 1.2, 1.0, u => u * u * u).Bell(0.25, A5, 0.17, 0.75, 2, 1.0).Bell(0.25, D6, 0.15, 0.45, 2, 0.8).Space(0.6, 0.6, 0.35).Done(0.62);
                case Core.Hit.Restart: return New(0.36, 15).Air(0, 0.17, 4200, 900, 1.6, 0.8, u => Math.Sin(Math.PI * u)).Tone(0.02, 1250, 520, 0.004, 0.045, 0.45, 0.04).Tone(0.13, A5, A5, 0.002, 0.045, 0.6, 0.05, 1, 0.25).Space(0.4, 0.3, 0.2).Done(0.52);
                case Core.Hit.Click: return New(0.11, 16).Tone(0, 2300, 1650, 0.0008, 0.010, 1, 0.006, 1, 0.3).Burst(0, 0.0025, 2500, 9000, 0.55).Done(0.46);
                case Core.Hit.Back: return New(0.13, 17).Tone(0, 1250, 860, 0.0008, 0.015, 1, 0.010, 1, 0.3).Burst(0, 0.0025, 1500, 6000, 0.4).Done(0.46);
                case Core.Hit.Cheer: return Crowd.Cheer();
                default: return New(0.06, 18).Tone(0, 2900, 2600, 0.0005, 0.005, 1, 0.005).Done(0.34);
            }
        }

        /// <summary>All loops with the level they are mastered to (average, in decibels below full scale).</summary>
        public static IEnumerable<(string name, double[] data, double level)> Loops()
        {
            yield return ("LoopEngineLow", Engine(Sound.Base[0], 1), -13.5); yield return ("LoopEngineMid", Engine(Sound.Base[1], 2), -13.5); yield return ("LoopEngineHigh", Engine(Sound.Base[2], 3), -14); yield return ("LoopWhine", Whine(), -15);
            yield return ("LoopWind", Wind(), -16); yield return ("LoopSqueal", Squeal(), -16); yield return ("LoopGravel", Gravel(), -15); yield return ("LoopPowder", Powder(), -16); yield return ("LoopWater", Water(), -17); yield return ("LoopScrape", Scrape(), -14); yield return ("LoopFlame", Flame(), -13);
        }
    }
}
