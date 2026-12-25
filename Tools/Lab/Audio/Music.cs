using System;
using System.Collections.Generic;
using System.Linq;
using Overcrest.Core;
using static Overcrest.Lab.Audio.Dsp;

namespace Overcrest.Lab.Audio
{
    /// <summary>A small studio: instruments that write into a loop, a kick that ducks the rest, echo, room and a master chain.</summary>
    public sealed class Studio
    {
        public readonly int N; public readonly double Beat; public readonly Rng R; readonly double _bpm;
        readonly float[] _l, _r, _dl, _dr, _room, _el, _er; readonly float[] _duck;

        public Studio(double bpm, int bars, int seed) { _bpm = bpm; Beat = 60 / bpm * Rate; N = (int)Math.Round(bars * 4 * Beat); Beat = N / (bars * 4.0); R = new Rng(seed); _l = new float[N]; _r = new float[N]; _dl = new float[N]; _dr = new float[N]; _room = new float[N]; _el = new float[N]; _er = new float[N]; _duck = new float[N]; Array.Fill(_duck, 1f); }

        /// <summary>Writes one sample of an instrument: straight, to the room and to the echo.</summary>
        void Put(int i, double l, double r, double room, double echo) { i %= N; _l[i] += (float)l; _r[i] += (float)r; if (room > 0) _room[i] += (float)((l + r) * 0.5 * room); if (echo > 0) { _el[i] += (float)(l * echo); _er[i] += (float)(r * echo); } }

        // ---------------------------------------------------------------- drums

        public void Kick(double beat, double vel = 1)
        {
            int s = (int)(beat * Beat); double p = 0; int len = (int)(0.42 * Rate); for (int i = 0; i < len; i++) { double t = i / (double)Rate, f = 47 + 150 * Math.Exp(-t / 0.018) + 40 * Math.Exp(-t / 0.07); p += Tau * f / Rate; double v = Math.Sin(p) * Math.Exp(-t / 0.13) * Math.Min(1, t / 0.0012) + 0.30 * Math.Exp(-t / 0.0025) * (R.Next() * 2 - 1); v = Math.Tanh(v * 1.9) * 0.62 * vel; int q = (s + i) % N; _dl[q] += (float)v; _dr[q] += (float)v; }
            int d = (int)(Beat * 0.95); for (int i = 0; i < d; i++) { double u = i / (double)d, k = 1 - 0.78 * vel * Math.Pow(1 - u, 2.2) * Math.Min(1, i / 60.0); int q = (s + i) % N; _duck[q] = Math.Min(_duck[q], (float)k); }
        }

        public void Clap(double beat, double vel = 1)
        {
            int s = (int)(beat * Beat); var hp = Biquad.High(850); var bp = Biquad.Peak(1700, 0.8, 7); var hp2 = Biquad.High(850); var bp2 = Biquad.Peak(1900, 0.8, 7); int len = (int)(0.30 * Rate); for (int i = 0; i < len; i++) { double t = i / (double)Rate, e = Math.Exp(-t / 0.075) * 0.55; foreach (double o in new[] { 0, 0.011, 0.021 }) if (t >= o) e = Math.Max(e, Math.Exp(-(t - o) / 0.006)); double body = Math.Sin(Tau * 205 * t) * Math.Exp(-t / 0.045) * 0.5; double l = bp.Run(hp.Run(R.Next() * 2 - 1)) * e, r = bp2.Run(hp2.Run(R.Next() * 2 - 1)) * e; int q = (s + i) % N; _dl[q] += (float)((l * 0.26 + body * 0.3) * vel); _dr[q] += (float)((r * 0.26 + body * 0.3) * vel); _room[q] += (float)((l + r) * 0.07 * vel); }
        }

        public void Hat(double beat, double vel, double decay, double pan = 0.15) { int s = (int)(beat * Beat); var hp = Biquad.High(7200); var pk = Biquad.Peak(9800, 1.2, 5); int len = (int)(decay * 7 * Rate); double[] f = { 3170, 4210, 5390, 6640, 7930, 9280 }; double l = Math.Cos((pan + 1) * Math.PI / 4), r = Math.Sin((pan + 1) * Math.PI / 4); for (int i = 0; i < len; i++) { double t = i / (double)Rate, m = 0; foreach (double g in f) m += Math.Sign(Math.Sin(Tau * g * t)); double v = pk.Run(hp.Run((R.Next() * 2 - 1) * 0.8 + m * 0.11)) * Math.Exp(-t / decay) * Math.Min(1, t / 0.0006) * vel * 0.20; int q = (s + i) % N; _dl[q] += (float)(v * l); _dr[q] += (float)(v * r); } }
        public void Crash(double beat, double vel = 1) { int s = (int)(beat * Beat); for (int c = 0; c < 2; c++) { var hp = Biquad.High(3800); var sh = Biquad.Peak(6500, 0.7, 4); int len = (int)(2.6 * Rate); var to = c == 0 ? _dl : _dr; for (int i = 0; i < len; i++) { double t = i / (double)Rate, v = sh.Run(hp.Run(R.Next() * 2 - 1)) * (Math.Exp(-t / 0.7) * 0.7 + Math.Exp(-t / 0.05) * 0.5) * 0.085 * vel; to[(s + i) % N] += (float)v; _room[(s + i) % N] += (float)(v * 0.15); } } }
        /// <summary>Noise that climbs for some beats and leads into the next part.</summary>
        public void Riser(double beat, double beats, double vel = 1) { int s = (int)(beat * Beat), len = (int)(beats * Beat); for (int c = 0; c < 2; c++) { var f = new Svf(); var to = c == 0 ? _l : _r; for (int i = 0; i < len; i++) { double u = i / (double)len; f.Run(R.Next() * 2 - 1, 280 * Math.Pow(30, u), 2.2); double v = f.Band * u * u * 0.085 * vel; to[(s + i) % N] += (float)v; _room[(s + i) % N] += (float)(v * 0.3); } } }
        public void Roll(double beat, double beats) { int n = (int)(beats * 4); for (int i = 0; i < n; i++) { double u = i / (double)n; Clap(beat + i / 4.0, 0.20 + 0.55 * u); if (u > 0.5) Clap(beat + (i + 0.5) / 4.0, 0.15 + 0.5 * u); } }

        // ---------------------------------------------------------------- instruments

        /// <summary>A wall of detuned saws for chords. Slow attack makes it a pad.</summary>
        public void Saws(double beat, double beats, double note, double vel, double attack, double release, double cut, double sweep, double room, int voices = 5, double width = 0.9)
        {
            int s = (int)(beat * Beat), hold = (int)(beats * Beat), len = hold + (int)(release * 4 * Rate); double f = Pitch(note); var w = new Wave[voices]; var g = new double[voices]; var pan = new double[voices];
            for (int k = 0; k < voices; k++) { double x = voices == 1 ? 0 : k / (voices - 1.0) * 2 - 1; w[k].Phase = R.Next(); g[k] = f * Math.Pow(2, x * 0.13 / 12 + (R.Next() - 0.5) * 0.02 / 12); pan[k] = (k % 2 == 0 ? x : -x) * width; }
            var fl = new Svf(); var fr = new Svf(); double amp = vel * 0.11 / Math.Sqrt(voices); for (int i = 0; i < len; i++) { double t = i / (double)Rate, e = Math.Min(1, t / attack); if (i > hold) e *= Math.Exp(-(i - hold) / (release * Rate)); double l = 0, r = 0; for (int k = 0; k < voices; k++) { double v = w[k].Saw(g[k]); l += v * (1 - pan[k]) * 0.5; r += v * (1 + pan[k]) * 0.5; } double c = Math.Min(16000, cut + sweep * Math.Exp(-t / 0.35)); Put(s + i, fl.Run(l, c, 0.8) * e * amp * 2, fr.Run(r, c, 0.8) * e * amp * 2, room, 0); }
        }

        public void Bass(double beat, double beats, double note, double vel, double cut)
        {
            int s = (int)(beat * Beat), hold = (int)(beats * Beat), len = hold + (int)(0.05 * Rate); double f = Pitch(note), sub = 0; var a = new Wave { Phase = 0.1 }; var b = new Wave { Phase = 0.4 }; var fl = new Svf(); for (int i = 0; i < len; i++) { double t = i / (double)Rate, e = Math.Min(1, t / 0.004) * (0.75 + 0.25 * Math.Exp(-t / 0.08)); if (i > hold) e *= 1 - (i - hold) / (double)(len - hold); sub += Tau * f / Rate; double v = a.Saw(f) * 0.6 + b.Pulse(f * 1.004, 0.42) * 0.35; v = fl.Run(v, cut * (0.35 + 1.5 * Math.Exp(-t / 0.09)), 1.3); v = Math.Tanh((v + Math.Sin(sub) * 0.75) * 1.5) * e * vel * 0.23; Put(s + i, v, v, 0, 0); }
        }

        public void Sub(double beat, double beats, double note, double vel) { int s = (int)(beat * Beat), hold = (int)(beats * Beat), len = hold + (int)(0.12 * Rate); double f = Pitch(note), p = 0; for (int i = 0; i < len; i++) { double t = i / (double)Rate, e = Math.Min(1, t / 0.03); if (i > hold) e *= 1 - (i - hold) / (double)(len - hold); p += Tau * f / Rate; double v = (Math.Sin(p) + 0.22 * Math.Sin(2 * p) + 0.08 * Math.Sin(3 * p)) * e * vel * 0.24; Put(s + i, v, v, 0, 0); } }

        /// <summary>Short bright notes for arpeggios.</summary>
        public void Pluck(double beat, double note, double vel, double cut, double decay, double pan, double room, double echo)
        {
            int s = (int)(beat * Beat), len = (int)(decay * 6 * Rate); double f = Pitch(note); var a = new Wave { Phase = R.Next() }; var b = new Wave { Phase = R.Next() }; var fl = new Svf(); double l = Math.Cos((pan + 1) * Math.PI / 4), r = Math.Sin((pan + 1) * Math.PI / 4); for (int i = 0; i < len; i++) { double t = i / (double)Rate, e = Math.Min(1, t / 0.002) * Math.Exp(-t / decay); double v = a.Saw(f * 1.003) * 0.5 + b.Pulse(f * 0.997, 0.5) * 0.4; v = fl.Run(v, 180 + cut * Math.Exp(-t / (decay * 0.55)), 1.6) * e * vel * 0.20; Put(s + i, v * l, v * r, room, echo); }
        }

        /// <summary>A soft struck tone, half bell, half electric piano.</summary>
        public void Keys(double beat, double note, double vel, double decay, double pan, double room, double echo) { int s = (int)(beat * Beat), len = (int)(decay * 5 * Rate); double f = Pitch(note), l = Math.Cos((pan + 1) * Math.PI / 4), r = Math.Sin((pan + 1) * Math.PI / 4); for (int i = 0; i < len; i++) { double t = i / (double)Rate, m = 1.15 * Math.Exp(-t / (decay * 0.3)) * Math.Sin(Tau * f * 2 * t) + 0.25 * Math.Exp(-t / 0.03) * Math.Sin(Tau * f * 7 * t); double v = Math.Sin(Tau * f * t + m) * Math.Exp(-t / decay) * Math.Min(1, t / 0.003) * vel * 0.16; Put(s + i, v * l, v * r, room, echo); } }

        /// <summary>The singing voice of a melody. Notes glide into each other.</summary>
        public void Lead(double beat, IEnumerable<(double beats, double note)> tune, double vel, double cut, double room, double echo)
        {
            var notes = tune.ToArray(); double at = beat, f = 0; var w = new Wave[4]; for (int k = 0; k < 4; k++) w[k].Phase = R.Next(); var fl = new Svf(); var fr = new Svf(); double env = 0;
            foreach (var (beats, note) in notes)
            {
                int s = (int)(at * Beat), len = (int)((at + beats) * Beat) - s; at += beats; if (note <= 0) { for (int i = 0; i < len; i++) env *= 0.9994; continue; } double goal = Pitch(note); if (f == 0) f = goal;
                for (int i = 0; i < len; i++)
                {
                    double t = i / (double)Rate; f += (goal - f) * (1 - Math.Exp(-1 / (0.016 * Rate))); double vib = 1 + 0.0055 * Smooth((t - 0.22) / 0.3) * Math.Sin(Tau * 5.4 * (s + i) / Rate), g = f * vib; double end = Clamp01((len - i) / (0.02 * Rate)); double target = 0.45 + 0.55 * end; env += (target * (0.82 + 0.18 * Math.Exp(-t / 0.12)) - env) * (1 - Math.Exp(-1 / (0.006 * Rate)));
                    double a = w[0].Saw(g * 1.0035), b = w[1].Saw(g * 0.9965), c = w[2].Pulse(g, 0.5), d = w[3].Saw(g * 0.5); double q = cut * (0.55 + 0.45 * env) + 900 * Math.Exp(-t / 0.05); double l = fl.Run(a * 0.55 + c * 0.32 + d * 0.22, q, 1.1), r = fr.Run(b * 0.55 + c * 0.32 + d * 0.22, q, 1.1); Put(s + i, l * env * vel * 0.13, r * env * vel * 0.13, room, echo);
                }
            }
        }

        // ---------------------------------------------------------------- master

        /// <summary>Echo, room, ducking and the final chain. Runs around the loop twice so that tails cross its end.</summary>
        public double[][] Mix(double echoBeats, double roomSize, double roomSeconds)
        {
            int d = (int)(echoBeats * Beat); var bl = new double[d]; var br = new double[d]; int p = 0; double ll = 0, lr = 0; var room = new Room(roomSize, roomSeconds, 0.42, 0.022); var hpRoom = Biquad.High(240); var o = new[] { new double[N], new double[N] };
            var hl = Biquad.High(34); var hr = Biquad.High(34); var sl = Biquad.Shelf(5200, 3.5); var sr = Biquad.Shelf(5200, 3.5); var ml = Biquad.Peak(2300, 0.55, 4); var mr = Biquad.Peak(2300, 0.55, 4); var bl2 = Biquad.Peak(85, 0.7, -3); var br2 = Biquad.Peak(85, 0.7, -3); double level = 0;
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < N; i++)
            {
                double xl = _el[i], xr = _er[i], yl = bl[p], yr = br[p]; ll += (yl - ll) * 0.36; lr += (yr - lr) * 0.36; bl[p] = (xl + xr) * 0.5 + lr * 0.46; br[p] = ll * 0.92; p = (p + 1) % d;
                room.Run(hpRoom.Run(_room[i] + (yl + yr) * 0.10), out double rl, out double rr); double k = _duck[i], l = (_l[i] + yl * 0.8 + rl) * k + _dl[i], r = (_r[i] + yr * 0.8 + rr) * k + _dr[i];
                l = bl2.Run(ml.Run(sl.Run(hl.Run(l)))); r = br2.Run(mr.Run(sr.Run(hr.Run(r)))); double e = Math.Max(Math.Abs(l), Math.Abs(r)); level += (e - level) * (e > level ? 0.004 : 0.00012); double gain = level > 0.34 ? Math.Pow(0.34 / level, 0.45) : 1; if (pass == 1) { o[0][i] = Math.Tanh(l * gain * 1.35); o[1][i] = Math.Tanh(r * gain * 1.35); }
            }
            return o;
        }
    }

    /// <summary>The two pieces of the game. Both share one tune in D minor, so going from the menu into a race feels like one song opening up.</summary>
    public static class Music
    {
        // chords: bass note, then the voices above it
        static readonly double[] Dm = { 38, 62, 65, 69, 72 }, Bb = { 34, 62, 65, 70, 72 }, F = { 41, 60, 65, 69, 72 }, C = { 36, 60, 64, 67, 74 }, FA = { 33, 60, 65, 69, 72 }, A7 = { 33, 61, 64, 67, 69 }, Gm = { 31, 58, 62, 65, 69 };

        // the tune over Bb C Dm Dm Bb C F/A A
        static readonly (double, double)[] Tune =
        {
            (1.5, 77), (0.5, 74), (1, 77), (1, 79), (1.5, 79), (0.5, 76), (1, 79), (1, 81), (3, 81), (1, 77), (1, 74), (1, 77), (1, 81), (1, 84),
            (1.5, 86), (0.5, 84), (1, 82), (1, 81), (1.5, 79), (0.5, 81), (1, 82), (1, 79), (2, 81), (2, 84), (2, 81), (1, 79), (1, 76)
        };
        static readonly int[] Steps = { 0, 2, 1, 3, 2, 4, 3, 2, 0, 3, 2, 4, 1, 3, 2, 4 };

        static double Tone(double[] chord, int i) { int n = chord.Length - 1; return chord[1 + i % n] + 12 * (i / n); }

        public static double[][] Race()
        {
            var s = new Studio(128, 64, 77); var calm = new[] { Dm, Dm, Bb, Bb, F, F, C, C }; var bright = new[] { Bb, C, Dm, Dm, Bb, C, FA, A7 }; var low = new[] { Gm, Gm, Bb, Bb, FA, FA, C, C };
            for (int bar = 0; bar < 64; bar++)
            {
                double b = bar * 4; int part = bar < 16 ? 0 : bar < 32 ? 1 : bar < 40 ? 2 : bar < 56 ? 3 : 4; double[] ch = part == 2 ? low[bar % 8] : part == 1 || part == 3 ? bright[bar % 8] : calm[bar % 8]; bool drums = part != 2; double into = part == 0 ? bar / 16.0 : part == 4 ? 1 - (bar - 56) / 8.0 : 1;
                // drums
                if (drums) for (int k = 0; k < 4; k++) if (!(bar == 31 && k > 1) && !(bar == 63 && k == 3)) s.Kick(b + k);
                if (drums && (part == 1 || part == 3 || bar % 16 >= 8 && part == 0 || part == 4)) { s.Clap(b + 1, 0.9); s.Clap(b + 3, 0.9); }
                if (drums && !(part == 0 && bar < 4)) for (int k = 0; k < 16; k++) { double v = k % 4 == 2 ? 0 : k % 2 == 0 ? 0.42 : 0.26 + 0.10 * s.R.Next(); if (v > 0) s.Hat(b + k / 4.0 + (k % 2) * 0.012, v * (part == 0 ? 0.8 : 1), 0.022, k % 4 == 1 ? -0.25 : 0.25); }
                if (drums && bar % 16 >= (part == 0 ? 8 : 0)) for (int k = 0; k < 4; k++) s.Hat(b + k + 0.5, 0.75, part == 3 ? 0.11 : 0.075, 0.1);
                if (bar == 0 || bar == 16 || bar == 24 || bar == 40 || bar == 48 || bar == 56) s.Crash(b, bar == 24 || bar == 48 ? 0.6 : 1);
                if (bar == 15 || bar == 55) s.Roll(b + 3, 1); if (bar == 12) s.Riser(b, 16, 0.7); if (bar == 36) { s.Riser(b, 16, 1.2); } if (bar == 38) s.Roll(b, 8); if (bar == 60) s.Riser(b, 16, 0.6);
                // bass: silent on the kick, two notes behind it
                if (drums) for (int k = 0; k < 16; k++) { int q = k % 4; if (q == 0) continue; double oct = part == 3 && (k == 7 || k == 14) || part == 1 && k == 14 ? 12 : 0; s.Bass(b + k / 4.0, 0.21, ch[0] + oct, q == 1 ? 0.62 : q == 2 ? 1 : 0.85, 420 + 520 * into + (part == 3 ? 250 : 0)); }
                else { s.Sub(b, 4, ch[0] + (ch[0] < 34 ? 12 : 0), 0.75); }
                // arpeggio
                double open = part == 0 ? 500 + 3300 * into * into : part == 2 ? 900 + 3600 * ((bar - 32) / 8.0) : part == 4 ? 700 + 3000 * into : 3800; for (int k = 0; k < 16; k++) { double v = (k % 4 == 0 ? 0.95 : k % 2 == 0 ? 0.75 : 0.6) * (part == 1 || part == 3 ? 0.62 : 0.85); s.Pluck(b + k / 4.0, Tone(ch, Steps[k]) + (part == 3 && k % 8 > 4 ? 12 : 0), v, open, 0.10 + 0.05 * into, k % 2 == 0 ? -0.45 : 0.45, 0.16, 0.34); }
                // chords
                if (part == 1 || part == 3) { double[] hits = part == 3 ? new[] { 0, 0.75, 1.5, 2.5, 3.25 } : new[] { 0.0, 1.5, 3.0 }; for (int h = 0; h < hits.Length; h++) { double len = (h + 1 < hits.Length ? hits[h + 1] : 4) - hits[h]; for (int k = 1; k < ch.Length; k++) s.Saws(b + hits[h], len * 0.86, ch[k], 0.62, 0.006, 0.10, part == 3 ? 4200 : 2800, 3600, 0.22); } }
                if (part == 2 || part == 0 && bar >= 8 || part == 4) for (int k = 1; k < ch.Length; k++) s.Saws(b, 4, ch[k], part == 2 ? 0.62 : 0.36, part == 2 ? 0.5 : 0.25, 0.35, part == 2 ? 700 + 260 * (bar - 32) : 900, 0, 0.35, 5, 1);
            }
            for (int i = 0; i < 2; i++) { s.Lead((16 + i * 8) * 4, i == 0 ? Tune.Select(x => (x.Item1, x.Item2 - 12)) : Tune, i == 0 ? 0.95 : 1.05, 3800, 0.22, 0.26); s.Lead((40 + i * 8) * 4, Tune, 1.2, 5600, 0.24, 0.30); }
            for (int i = 0; i < 2; i++) { double at = (48 + i * 0) * 4; if (i == 0) s.Lead(at, Tune.Select(x => (x.Item1, x.Item2 + (x.Item2 > 81 ? -5 : -9) % 12 - 0)).Select(x => (x.Item1, Fit(x.Item2))), 0.42, 2600, 0.24, 0.20); }
            { double at = 32 * 4; foreach (var (beats, note) in Tune) { s.Keys(at, note, 0.95, 0.55, 0.12, 0.42, 0.40); at += beats; } }
            return s.Mix(0.75, 1.25, 2.3);
        }

        /// <summary>Moves a second voice onto the scale of D minor.</summary>
        static double Fit(double note) { int[] scale = { 0, 2, 4, 5, 7, 9, 10 }; double best = note, miss = 99; for (int o = 3; o < 8; o++) foreach (int k in scale) { double c = o * 12 + k; if (Math.Abs(c - note) < miss) { miss = Math.Abs(c - note); best = c; } } return best; }

        public static double[][] Menu()
        {
            var s = new Studio(96, 32, 78); var ch = new[] { Dm, Bb, F, C, Gm, Bb, FA, A7 };
            for (int bar = 0; bar < 32; bar++)
            {
                double b = bar * 4; double[] c = ch[bar / 2 % 8]; bool beat = bar >= 8 && bar < 28; double lift = Smooth(bar / 10.0) * (1 - 0.6 * Smooth((bar - 26) / 6.0));
                if (bar % 2 == 0) { for (int k = 1; k < c.Length; k++) s.Saws(b, 8, c[k], 0.62, 0.9, 0.9, 620 + 700 * lift, 0, 0.55, 5, 1); s.Sub(b, 7.6, c[0] + (c[0] < 34 ? 12 : 0), 0.62); }
                for (int k = 0; k < 8; k++) if ((bar * 8 + k) % 3 != 1) s.Pluck(b + k / 2.0, Tone(c, Steps[k * 2 % 16]) + (k == 5 ? 12 : 0), 0.45 + 0.25 * lift, 500 + 1300 * lift, 0.22, k % 2 == 0 ? -0.6 : 0.6, 0.45, 0.50);
                if (beat) { s.Kick(b, 0.62); s.Kick(b + 2.5, 0.42); s.Clap(b + 2, 0.32); for (int k = 0; k < 8; k++) s.Hat(b + k / 2.0 + (k % 2) * 0.03, k % 2 == 1 ? 0.34 : 0.20, 0.03, 0.3); }
            }
            // the tune, told slowly
            double at = 8 * 4; foreach (var (beats, note) in Tune) { s.Keys(at, note, 0.80, 0.9, 0.1, 0.55, 0.45); at += beats; } at = 16 * 4; foreach (var (beats, note) in Tune) { s.Keys(at, note, 0.85, 0.9, 0.1, 0.55, 0.45); if (beats >= 1.5) s.Keys(at + 0.5, note - 12, 0.35, 0.8, -0.4, 0.5, 0.4); at += beats; }
            return s.Mix(0.75, 1.5, 3.4);
        }
    }
}
