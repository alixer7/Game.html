using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// The light of all lamps of a track, seen from above: one picture over the whole place. It costs a phone a single look into a
    /// texture, however many lanterns there are. Its fourth channel holds the height of the ground that is lit, so that a lamp in a
    /// court does not shine through to the roof above it.
    /// </summary>
    public sealed class GlowMap
    {
        public const int N = 512;
        /// <summary>Linear brightness of a full channel. The channels hold square roots, which gives the dark parts finer steps.</summary>
        public const float Bright = 5;

        /// <summary>Red, green, blue, height; rows from low to high z.</summary>
        public readonly byte[] Pixels = new byte[N * N * 4];
        /// <summary>For the shaders: x and z of the corner, one divided by the size, brightness; then the lowest height and the range of heights.</summary>
        public F4 Rect, Span;

        /// <summary>Null when there is nothing to see: no lamps, or only the floodlights that the sun of the night stands for.</summary>
        public static GlowMap Bake(TrackData d, Func<double, double, double> land)
        {
            var lamps = new List<Lamp>(); foreach (var l in d.Lamps) if (l.Range < 200) lamps.Add(l); if (lamps.Count == 0) return null;
            double x0 = 1e9, z0 = 1e9, x1 = -1e9, z1 = -1e9; foreach (var l in lamps) { x0 = Math.Min(x0, l.P.x - l.Range); x1 = Math.Max(x1, l.P.x + l.Range); z0 = Math.Min(z0, l.P.z - l.Range); z1 = Math.Max(z1, l.P.z + l.Range); }
            double size = Math.Max(x1 - x0, z1 - z0) + 8, cell = size / N; x0 = (x0 + x1 - size) * 0.5; z0 = (z0 + z1 - size) * 0.5;
            var c = new float[N * N * 3]; var h = new float[N * N]; for (int i = 0; i < h.Length; i++) h[i] = float.NaN; float low = 1e9f, high = -1e9f;
            // Strips of the picture are lit side by side. In each of them the lamps come in the same order, and nothing passes from one to the next.
            const int Strip = 8; var lows = new float[N / Strip]; var highs = new float[N / Strip];
            Rows.Run(N / Strip, strip =>
            {
              float lo = 1e9f, hi = -1e9f; var floor = new Floor(d, land, N * Strip);
              foreach (var l in lamps)
              {
                int i0 = Math.Max(1, (int)((l.P.x - l.Range - x0) / cell)), i1 = Math.Min(N - 2, (int)((l.P.x + l.Range - x0) / cell)), j0 = Math.Max(1, (int)((l.P.z - l.Range - z0) / cell)), j1 = Math.Min(N - 2, (int)((l.P.z + l.Range - z0) / cell)); double rr = l.Range * l.Range, soft = rr * 0.09, edge = DM.Cos(Math.Min(l.Cone, 179) * DM.DEG);
                for (int j = Math.Max(j0, strip * Strip); j <= Math.Min(j1, strip * Strip + Strip - 1); j++) for (int i = i0; i <= i1; i++)
                {
                    double x = x0 + (i + 0.5) * cell, z = z0 + (j + 0.5) * cell, dx = l.P.x - x, dz = l.P.z - z; if (dx * dx + dz * dz >= rr) continue;
                    double y = floor.At((j - strip * Strip) * N + i, x, z, l.Foot), dy = l.P.y - y, r2 = dx * dx + dz * dz + dy * dy; if (dy < 0.3 || r2 >= rr) continue;
                    double r = Math.Sqrt(r2), w = 1 - DM.Sq(r2 / rr), e = w * w * (0.3 + 0.7 * dy / r) * soft / (r2 + soft); if (l.Cone < 180) { double k = -(dx * l.Dir.x + dy * l.Dir.y + dz * l.Dir.z) / r; if (k <= edge) continue; e *= DM.Smooth((k - edge) / Math.Max(0.05, (1 - edge) * 0.5)); }
                    float a = (float)e, m = a * Math.Max(l.Colour.x, Math.Max(l.Colour.y, l.Colour.z)); if (m < 0.0008f) continue; int q = j * N + i, p = q * 3; float had = Math.Max(c[p], Math.Max(c[p + 1], c[p + 2]));
                    if (!float.IsNaN(h[q]) && Math.Abs(h[q] - y) > 3) { if (had >= m) continue; c[p] = c[p + 1] = c[p + 2] = 0; h[q] = float.NaN; }
                    if (float.IsNaN(h[q])) { h[q] = (float)y; lo = Math.Min(lo, h[q]); hi = Math.Max(hi, h[q]); }
                    c[p] += l.Colour.x * a; c[p + 1] += l.Colour.y * a; c[p + 2] += l.Colour.z * a;
                }
              }
              lows[strip] = lo; highs[strip] = hi;
            });
            for (int k = 0; k < lows.Length; k++) { low = Math.Min(low, lows[k]); high = Math.Max(high, highs[k]); }
            if (high < low) return null; float range = Math.Max(1, high - low); var g = new GlowMap { Rect = new F4((float)x0, (float)z0, (float)(1 / size), Bright), Span = new F4(low, range, 0, 0) };
            // unlit cells take the height of a lit neighbour, so that the picture can be read between its cells
            var spread = (float[])h.Clone(); for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++) { int q = j * N + i; if (!float.IsNaN(h[q])) continue; for (int b = -1; b <= 1 && float.IsNaN(spread[q]); b++) for (int a = -1; a <= 1; a++) if (!float.IsNaN(h[q + b * N + a])) { spread[q] = h[q + b * N + a]; break; } }
            for (int q = 0; q < N * N; q++) { for (int k = 0; k < 3; k++) g.Pixels[q * 4 + k] = (byte)Math.Min(255, Math.Sqrt(c[q * 3 + k] / Bright) * 255 + 0.5); g.Pixels[q * 4 + 3] = float.IsNaN(spread[q]) ? (byte)0 : (byte)(DM.Clamp01((spread[q] - low) / range) * 255 + 0.5); }
            return g;
        }

        /// <summary>Heights of the ground under a strip of the picture. Many lamps shine on the same place, so the last answer is kept.</summary>
        private sealed class Floor
        {
            private readonly TrackData _d; private readonly Func<double, double, double> _land; private readonly Sheet[] _on; private readonly double[] _y; private readonly bool[] _outside;
            public Floor(TrackData d, Func<double, double, double> land, int cells) { _d = d; _land = land; _on = new Sheet[cells]; _y = new double[cells]; _outside = new bool[cells]; }

            /// <summary>foot: height at which the lamp stands, not a number when it stands on the land itself.</summary>
            public double At(int cell, double x, double z, double foot)
            {
                var g = _d.Ground;
                if (_outside[cell] || g == null || !g.Covers(x, z)) { if (!double.IsNaN(foot)) return foot; if (!_outside[cell]) { _outside[cell] = true; _y[cell] = _land(x, z); } return _y[cell]; }
                var on = double.IsNaN(foot) ? g.Top(x, z) : g.Near(x, z, foot); if (_on[cell] != on) { _on[cell] = on; _y[cell] = g.Height(on, x, z); } return _y[cell];
            }
        }
    }
}
